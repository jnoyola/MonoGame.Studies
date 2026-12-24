using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// One decal this frame: a box projected straight down onto whatever surfaces it contains, tinting their
/// albedo by a mask from the <see cref="DecalAtlas"/>.
/// </summary>
/// <param name="Position">Centre of the box (usually on the surface).</param>
/// <param name="Yaw">Rotation about world up, in radians, by the right-hand rule like <see cref="Matrix.CreateRotationY"/>
/// (counterclockwise seen from above), so a decal and a model given the same yaw line up.</param>
/// <param name="Size">Width (X) and length (Z) of the box.</param>
/// <param name="Depth">Height of the box: surfaces within half of it above or below the centre receive the decal.</param>
/// <param name="Mask">Atlas slot (<see cref="DecalAtlas.Slot"/>).</param>
/// <param name="Color">Albedo (rgb) and opacity (a).</param>
/// <param name="Erosion">Mask threshold: 0 shows the whole mask, 1 none of it (gradient-mask erosion, as for particles).</param>
/// <param name="EdgeHardness">Width of the erosion edge: 1 = hard cut, lower = softer.</param>
/// <param name="Emission">Light emitted (HDR rgb, may exceed 1) where the mask is above <paramref name="GlowErosion"/>; zero = none.</param>
/// <param name="GlowErosion">Mask threshold of the glowing part (e.g. only the hot centre of a scorch).</param>
/// <param name="GlowSoftness">Width of the glow's edge in mask units: small = a crisp hot spot, larger = a gradient into the soot.</param>
/// <param name="MaskDensity">How much opacity follows the mask: 0 = flat, 1 = dense where it is bright, thin where faint.</param>
public readonly record struct Decal(
    Vector3 Position, float Yaw, Vector2 Size, float Depth, int Mask, Vector4 Color, float Erosion, float EdgeHardness,
    Vector3 Emission = default, float GlowErosion = 1f, float GlowSoftness = 0.1f, float MaskDensity = 0f);

/// <summary>
/// A frame's decals, shaded forward through clusters (<see cref="ClusterBins"/>, the same grid as the
/// lights): each decal is listed in every cluster its box's bounding sphere touches, and every surface
/// shader that receives decals (ground, lit models) evaluates only its own cluster's, in the order they
/// were added. Cf. Godot 4's Decal node and id's clustered forward decals (Sousa and Geffroy, Doom 2016).
/// The decal data goes to the shaders as a float texture written by drawing into a render target
/// (<see cref="GpuDataWriter"/>). Effects add their decals each frame. This is the CPU half, one per
/// RenderPacket, binned and queued on the game thread; <see cref="DecalTextures"/> puts it on the GPU on the
/// render thread. No per-frame allocation.
/// </summary>
public sealed class DecalList(DecalAtlas atlas)
{
    /// <summary>Decals a frame can hold.</summary>
    public const int Capacity = 1024;

    /// <summary>Matches MAX_CLUSTER_DECALS in Decals.fxh: decals a pixel evaluates at most.</summary>
    public const int MaxDecalsPerCluster = 32;

    // Each decal's data, one row per value (DataRows rows): see Decals.fxh.
    internal const int DataRows = 6;

    /// <summary>Quads a frame's decal data and clusters take at most.</summary>
    internal const int MaxQuads = Capacity * DataRows + ClusterBins.MaxQuads;

    private readonly Vector4[] _data = new Vector4[Capacity * DataRows];
    private readonly Vector4[] _spheres = new Vector4[Capacity];

    internal ClusterBins Bins { get; } = new(MaxDecalsPerCluster);
    internal GpuDataStaging Staging { get; } = new(MaxQuads);

    /// <summary>The end of the decal data's quads in <see cref="Staging"/> (the clusters follow).</summary>
    internal int DataEnd { get; private set; }

    public int Count { get; private set; }

    /// <summary>Decals dropped this frame because the list was full (first come, first kept).</summary>
    public int Dropped { get; private set; }

    public void Clear()
    {
        Count = 0;
        Dropped = 0;
    }

    public void Add(in Decal decal)
    {
        if (decal.Color.W <= 0f && decal.Emission == Vector3.Zero)
            return;
        if (Count == Capacity)
        {
            ++Dropped;
            return;
        }
        var i = Count++;
        var (sin, cos) = MathF.SinCos(decal.Yaw);
        // Row 0: centre, 1 / half depth. Row 1: the shader takes world offsets into the decal's frame, the
        // inverse (transpose) of CreateRotationY(Yaw), then 1 / half width and length. Row 2: atlas rect.
        // Row 3: colour. Row 4: erosion, edge hardness, glow softness, mask density. Row 5: emission, glow erosion.
        _data[i] = new Vector4(decal.Position, 2f / MathF.Max(decal.Depth, 1e-3f));
        _data[Capacity + i] = new Vector4(cos, -sin, 2f / MathF.Max(decal.Size.X, 1e-3f), 2f / MathF.Max(decal.Size.Y, 1e-3f));
        _data[Capacity * 2 + i] = atlas.Rect(decal.Mask);
        _data[Capacity * 3 + i] = decal.Color;
        _data[Capacity * 4 + i] = new Vector4(decal.Erosion, decal.EdgeHardness, MathF.Max(decal.GlowSoftness, 1e-3f), decal.MaskDensity);
        _data[Capacity * 5 + i] = new Vector4(decal.Emission, decal.GlowErosion);
        // The box's bounding sphere, for binning.
        _spheres[i] = new Vector4(decal.Position, 0.5f * new Vector3(decal.Size.X, decal.Depth, decal.Size.Y).Length());
    }

    /// <summary>
    /// Bins the decals into the clusters of the view and queues their data for the GPU; call once a frame,
    /// after the decals are added. CPU only.
    /// </summary>
    public void Prepare(Matrix view, Matrix projection, int width, int height)
    {
        Bins.Bin(_spheres.AsSpan(0, Count), view, projection, width, height);
        Staging.Begin();
        for (int row = 0; row < DataRows; ++row)
        {
            for (int i = 0; i < Count; ++i)
                Staging.Write(i, row, Capacity, DataRows, _data[row * Capacity + i]);
        }
        DataEnd = Staging.QuadCount;
        Bins.Write(Staging);
    }
}

/// <summary>
/// The GPU half of <see cref="DecalList"/>: the decal and cluster textures the surface shaders read, written
/// from a prepared list, and the atlas. Render thread only.
/// </summary>
public sealed class DecalTextures : IDisposable
{
    private readonly GpuDataWriter _writer = new(DecalList.MaxQuads);
    private readonly ClusterTargets _clusters = new(DecalList.Capacity, "DecalClusterTexture", "DecalIndexTexture");
    private RenderTarget2D? _dataTarget;
    private DecalAtlas? _atlas;
    private GraphicsDevice? _device;

    public void Initialize(DecalAtlas atlas, GraphicsDevice device, Effect dataWrite)
    {
        _atlas = atlas;
        _device = device;
        _writer.Initialize(device, dataWrite);
        _clusters.Initialize(device);
        _dataTarget = ClusterBins.DataTarget(device, DecalList.Capacity, DecalList.DataRows, SurfaceFormat.Vector4);
    }

    /// <summary>
    /// Writes a prepared frame's decals and clusters to the GPU; once a frame, before drawing, and before
    /// binding the frame's render targets.
    /// </summary>
    public void Upload(DecalList decals)
    {
        var device = _device ?? throw new InvalidOperationException("Initialize first.");
        _writer.Upload(decals.Staging);
        using var state = new DataWriteState(device);
        _writer.Draw(_dataTarget!, 0, decals.DataEnd, clear: false);
        _clusters.Draw(_writer, decals.Bins);
    }

    /// <summary>Sets the decal textures, atlas and cluster grid on an effect that declares them (Decals.fxh).</summary>
    public void Apply(Effect effect)
    {
        if (_atlas?.Texture is null)
            return;
        _clusters.Apply(effect);
        effect.Parameters["DecalDataTexture"]?.SetValue(_dataTarget);
        effect.Parameters["DecalDataTexel"]?.SetValue(1f / DecalList.Capacity);
        effect.Parameters["DecalAtlas"]?.SetValue(_atlas.Texture);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _clusters.Dispose();
        _dataTarget?.Dispose();
    }
}

/// <summary>
/// Every decal mask packed into one mipmapped texture, so a surface shader samples any decal from a
/// single sampler (cf. Godot's decal atlas, Doom's decal atlas). Masks register by content path before
/// load (<see cref="Slot"/>) and are packed at load into <see cref="SlotSize"/> squares on a grid; each
/// slot is a power-of-two-aligned square, so box-filtered mips never mix neighbouring masks. The red
/// channel is the mask.
/// </summary>
public sealed class DecalAtlas : IDisposable
{
    public const int SlotSize = 256;
    private const int SlotsPerRow = 4;
    private const int MaxSlots = SlotsPerRow * SlotsPerRow;

    private readonly List<string> _assets = [];

    public Texture2D? Texture { get; private set; }

    /// <summary>The slot of a mask, registering it on first use (before <see cref="Build"/>; allocates).</summary>
    public int Slot(string asset)
    {
        var slot = _assets.IndexOf(asset);
        if (slot >= 0)
            return slot;
        if (Texture is not null)
            throw new InvalidOperationException($"Decal mask '{asset}' registered after the atlas was built.");
        if (_assets.Count == MaxSlots)
            throw new InvalidOperationException($"Out of decal atlas slots ({MaxSlots}).");
        _assets.Add(asset);
        return _assets.Count - 1;
    }

    /// <summary>Atlas uv offset (xy) and scale (zw) of a slot.</summary>
    public Vector4 Rect(int slot)
    {
        const float scale = 1f / SlotsPerRow;
        return new Vector4(slot % SlotsPerRow * scale, slot / SlotsPerRow * scale, scale, scale);
    }

    /// <summary>Loads every registered mask, resamples it to the slot size and builds the mips (load time only).</summary>
    public void Build(GraphicsDevice device, Func<string, Texture2D> load)
    {
        const int size = SlotSize * SlotsPerRow;
        var levels = 1 + (int)Math.Log2(SlotSize);   // down to 1 texel per slot
        var atlas = new byte[size * size];
        for (int slot = 0; slot < _assets.Count; ++slot)
        {
            var mask = load(_assets[slot]);
            var pixels = new Color[mask.Width * mask.Height];
            mask.GetData(pixels);
            int ox = slot % SlotsPerRow * SlotSize, oy = slot / SlotsPerRow * SlotSize;
            for (int y = 0; y < SlotSize; ++y)
            for (int x = 0; x < SlotSize; ++x)
                atlas[(oy + y) * size + ox + x] = SampleRed(pixels, mask.Width, mask.Height, (x + 0.5f) / SlotSize, (y + 0.5f) / SlotSize);
        }

        Texture = new Texture2D(device, size, size, mipmap: true, SurfaceFormat.Color);
        var level = atlas;
        var levelSize = size;
        for (int mip = 0; mip < levels; ++mip)
        {
            var data = new Color[levelSize * levelSize];
            for (int i = 0; i < data.Length; ++i)
                data[i] = new Color(level[i], (byte)0, (byte)0, (byte)255);
            Texture.SetData(mip, null, data, 0, data.Length);
            if (mip + 1 == levels)
                break;
            var next = new byte[levelSize / 2 * (levelSize / 2)];
            for (int y = 0; y < levelSize / 2; ++y)
            for (int x = 0; x < levelSize / 2; ++x)
            {
                var i = 2 * y * levelSize + 2 * x;
                next[y * (levelSize / 2) + x] = (byte)((level[i] + level[i + 1] + level[i + levelSize] + level[i + levelSize + 1] + 2) / 4);
            }
            level = next;
            levelSize /= 2;
        }
    }

    /// <summary>Bilinear sample of the red channel at uv (0..1), for resampling masks of any size.</summary>
    private static byte SampleRed(Color[] pixels, int width, int height, float u, float v)
    {
        float x = u * width - 0.5f, y = v * height - 0.5f;
        int x0 = Math.Clamp((int)MathF.Floor(x), 0, width - 1), y0 = Math.Clamp((int)MathF.Floor(y), 0, height - 1);
        int x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        float fx = Math.Clamp(x - x0, 0f, 1f), fy = Math.Clamp(y - y0, 0f, 1f);
        float top = pixels[y0 * width + x0].R * (1 - fx) + pixels[y0 * width + x1].R * fx;
        float bottom = pixels[y1 * width + x0].R * (1 - fx) + pixels[y1 * width + x1].R * fx;
        return (byte)MathF.Round(top * (1 - fy) + bottom * fy);
    }

    public void Dispose() => Texture?.Dispose();
}

using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Effects;

/// <summary>
/// Draws a frame's flame-shader quads (<see cref="FlameList"/>) instanced: each flame's transform and
/// shader settings are one per-instance vertex, so every flame sharing a mask texture is one draw, in place
/// of a draw and a set of shader constants per flame. The flames are opaque (alpha-clipped, depth-written),
/// so grouping them out of order changes nothing. Per-instance material data is how instanced renderers
/// vary a shared material per copy (Unity's per-instance properties, Unreal's per-instance custom data).
/// No per-frame allocation.
/// </summary>
public sealed class FireEffect2 : IDisposable
{
    private readonly Effect _effect;
    private readonly EffectParameter _maskTextureParameter;
    private readonly EffectParameter _viewProjectionParameter;
    private readonly FlameInstance[] _staging;   // the frame's flames, grouped by mask
    private readonly bool[] _grouped;
    private readonly Texture2D?[] _groupMask;
    private readonly int[] _groupStart;
    private readonly int[] _groupCount;
    private readonly DynamicVertexBuffer _instanceBuffer;
    private readonly VertexBufferBinding[] _bindings = new VertexBufferBinding[2];

    public FireEffect2(ContentManager content, GraphicsDevice device, int capacity)
    {
        _effect = content.Load<Effect>("Effects/FireBillboardEffect2");
        _effect.CurrentTechnique = _effect.Techniques["FireBillboardHeat"];
        _maskTextureParameter = _effect.Parameters["MaskTexture"];
        _viewProjectionParameter = _effect.Parameters["ViewProjection"];
        capacity = Math.Max(capacity, 1);
        _staging = new FlameInstance[capacity];
        _grouped = new bool[capacity];
        _groupMask = new Texture2D?[capacity];
        _groupStart = new int[capacity];
        _groupCount = new int[capacity];
        _instanceBuffer = new DynamicVertexBuffer(device, FlameInstance.Declaration, capacity, BufferUsage.WriteOnly);
    }

    /// <summary>
    /// Draws the recorded flames seen through <paramref name="viewProjection"/>: one instanced draw per
    /// mask. Grouping is O(flames × masks); scenes use a handful of masks.
    /// </summary>
    public void Draw(QuadMesh quad, FlameList flames, Matrix viewProjection)
    {
        var count = Math.Min(flames.Count, _staging.Length);
        if (count == 0)
            return;
        Array.Clear(_grouped, 0, count);
        int written = 0, groups = 0;
        for (int i = 0; i < count; ++i)
        {
            if (_grouped[i])
                continue;
            var mask = flames.Mask(i);
            _groupMask[groups] = mask;
            _groupStart[groups] = written;
            for (int j = i; j < count; ++j)
            {
                if (_grouped[j] || flames.Mask(j) != mask)
                    continue;
                _staging[written++] = flames[j];
                _grouped[j] = true;
            }
            _groupCount[groups] = written - _groupStart[groups];
            ++groups;
        }
        _instanceBuffer.SetData(_staging, 0, written, SetDataOptions.Discard);

        var device = _effect.GraphicsDevice;
        var previousBlend = device.BlendState;
        var previousDepth = device.DepthStencilState;
        var previousRasterizer = device.RasterizerState;
        device.BlendState = BlendState.NonPremultiplied;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        _viewProjectionParameter.SetValue(viewProjection);
        for (int g = 0; g < groups; ++g)
        {
            _maskTextureParameter.SetValue(_groupMask[g]);
            device.SamplerStates[0] = SamplerState.LinearClamp;   // the mask is authored for bilinear filtering
            _bindings[1] = new VertexBufferBinding(_instanceBuffer, _groupStart[g], 1);
            quad.DrawInstanced(_effect, _bindings, _groupCount[g]);
        }
        device.BlendState = previousBlend;
        device.DepthStencilState = previousDepth;
        device.RasterizerState = previousRasterizer;
    }

    public void Dispose() => _instanceBuffer.Dispose();
}

/// <summary>
/// One flame-shader quad as the simulation left it this frame, as FireBillboardEffect2.fx reads it per
/// instance: the render thread draws it without reading the effect that made it (a render proxy's
/// per-frame data, as a Niagara or Unreal primitive hands its dynamic data to the render thread).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct FlameInstance : IVertexType
{
    /// <summary>The world transform: the affine matrix's first three columns (the fourth is 0, 0, 0, 1).</summary>
    public Vector4 World0, World1, World2;
    public float Time, Steps, NoiseScaleX, NoiseScaleY;
    public Vector3 ColorBase;
    public float NoiseScaleT;
    public Vector3 ColorScale;
    public float NoiseScale1;
    public Vector2 WarpStrength;
    public float WarpScale, WarpSpeed;
    public float NoiseScale2, HeatTurbulence, HeatMix, WarpRadial;
    public float WarpSwirl, Unused0, Unused1, Unused2;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(48, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 4),
        new VertexElement(64, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 5),
        new VertexElement(80, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 6),
        new VertexElement(96, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 7),
        new VertexElement(112, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 8),
        new VertexElement(128, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 9));

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;

    public void SetWorld(in Matrix w)
    {
        World0 = new Vector4(w.M11, w.M21, w.M31, w.M41);
        World1 = new Vector4(w.M12, w.M22, w.M32, w.M42);
        World2 = new Vector4(w.M13, w.M23, w.M33, w.M43);
    }
}

/// <summary>A frame's flames to draw and their masks; allocated once, at its capacity.</summary>
public sealed class FlameList(int capacity)
{
    private readonly FlameInstance[] _items = new FlameInstance[capacity];
    private readonly Texture2D[] _masks = new Texture2D[capacity];

    public int Count { get; private set; }

    public int Capacity => _items.Length;

    public ref readonly FlameInstance this[int index] => ref _items[index];

    /// <summary>The mask texture of flame <paramref name="index"/>.</summary>
    public Texture2D Mask(int index) => _masks[index];

    public void Clear() => Count = 0;

    /// <summary>The next record to fill, with <paramref name="mask"/>, or false when the list is full (the flame is dropped).</summary>
    public bool TryAdd(Texture2D mask, out int index)
    {
        index = Count;
        if (Count == _items.Length)
            return false;
        _masks[index] = mask;
        ++Count;
        return true;
    }

    public ref FlameInstance At(int index) => ref _items[index];
}

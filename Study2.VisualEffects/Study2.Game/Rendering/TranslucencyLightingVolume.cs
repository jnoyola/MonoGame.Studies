using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// The point lights on translucent particles, through a lighting volume rather than per pixel: each frame
/// the lights are drawn into a 64-cubed grid of cells over the lit particles, and a particle pixel takes
/// its light from four filtered reads of the grid instead of looping over its cluster's lights. Under the
/// overdraw of smoke that loop was the costliest work on the GPU. This is Unreal's translucency lighting
/// volume (64 cells a side by default, an ambient and a directional texture, lights injected on the GPU,
/// sampled by translucent materials per pixel or per vertex). Two differences: Unreal's two cascades are
/// cubes placed by distance from the camera, while this one grid is fitted to the lit particles' bounds, so
/// its cells are spent where they are read, from a showcase to a crowd seen from afar; and its slices are
/// tiled into a 2D render target, since MonoGame on OpenGL has no 3D render targets. Cell sizes are powers
/// of two and the corner snaps to whole cells, so the grid stays put while the bounds move (Unreal snaps its
/// cascades for the same reason) and lighting doesn't shimmer. See TranslucencyVolume.fxh. No per-frame
/// allocation.
/// </summary>
public sealed class TranslucencyLightingVolume : IDisposable
{
    /// <summary>Cells a side (VOLUME_DIM in TranslucencyVolume.fxh).</summary>
    public const int Dim = 64;
    private const int Tiles = 8;                 // slices to a row of the atlas
    private const int Atlas = Dim * Tiles;       // the atlas's side in texels
    private const float MinCellSize = 1f / 8f;   // the finest cell, in world units

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Instance(Vector4 positionRadius, Vector4 colorSlice) : IVertexType
    {
        public Vector4 PositionRadius = positionRadius;
        public Vector4 ColorSlice = colorSlice;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private static readonly BlendState Add = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.One,
        AlphaDestinationBlend = Blend.One,
    };

    // One instance per light per slice it reaches: sized for the worst case (every light across every
    // slice, 2 MB here and on the GPU) so no light is ever dropped. The 1000-effect crowd peaks near a
    // quarter of it (~320 lights over ~48 slices each).
    private readonly Instance[] _instances = new Instance[PointLightList.Capacity * Dim];
    private int _instanceCount;
    private DynamicVertexBuffer? _instanceBuffer;
    private VertexBuffer? _corners;
    private IndexBuffer? _indices;
    private readonly VertexBufferBinding[] _bindings = new VertexBufferBinding[2];
    private RenderTarget2D? _light, _direction;
    private Effect? _effect;
    private GraphicsDevice? _device;
    private Vector3 _min;
    private Vector3 _cellSize = Vector3.One;

    public void Initialize(GraphicsDevice device, Effect lightingVolume)
    {
        _device = device;
        _effect = lightingVolume;
        _light = new RenderTarget2D(device, Atlas, Atlas, false, SurfaceFormat.HalfVector4, DepthFormat.None);
        _direction = new RenderTarget2D(device, Atlas, Atlas, false, SurfaceFormat.HalfVector4, DepthFormat.None);
        _instanceBuffer = new DynamicVertexBuffer(device, Instance.Declaration, _instances.Length, BufferUsage.WriteOnly);
        _corners = new VertexBuffer(device, CornerDeclaration, 4, BufferUsage.WriteOnly);
        _corners.SetData(new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) });
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, 6, BufferUsage.WriteOnly);
        _indices.SetData(new short[] { 0, 1, 2, 2, 1, 3 });
        _bindings[0] = new VertexBufferBinding(_corners);
        _bindings[1] = new VertexBufferBinding(_instanceBuffer, 0, 1);
    }

    private static readonly VertexDeclaration CornerDeclaration =
        new(new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0));

    /// <summary>
    /// Places the grid over <paramref name="boundsMin"/>..<paramref name="boundsMax"/> (the lit particles,
    /// padded by the caller) and draws <paramref name="lights"/> into it. Binds render targets, so call it
    /// before binding the frame's own. With empty bounds the volume is cleared and left in place.
    /// </summary>
    public void Build(PointLightList lights, Vector3 boundsMin, Vector3 boundsMax)
    {
        var device = _device ?? throw new InvalidOperationException("Initialize first.");
        _instanceCount = 0;
        if (boundsMin.X <= boundsMax.X)
        {
            Place(boundsMin, boundsMax);
            var positionRadius = lights.PositionRadius;
            var colors = lights.Colors;
            var max = _min + _cellSize * Dim;
            for (int i = 0; i < positionRadius.Length; ++i)
            {
                var light = positionRadius[i];
                var r = light.W;
                if (light.X + r < _min.X || light.X - r > max.X || light.Y + r < _min.Y || light.Y - r > max.Y ||
                    light.Z + r < _min.Z || light.Z - r > max.Z)
                    continue;
                // The slices whose cell centres the sphere reaches.
                var s0 = Math.Max((int)MathF.Ceiling((light.Y - r - _min.Y) / _cellSize.Y - 0.5f), 0);
                var s1 = Math.Min((int)MathF.Floor((light.Y + r - _min.Y) / _cellSize.Y - 0.5f), Dim - 1);
                var color = colors[i];
                for (int s = s0; s <= s1; ++s)
                    _instances[_instanceCount++] = new Instance(light, new Vector4(color.X, color.Y, color.Z, s));
            }
        }

        if (_instanceCount > 0)
            _instanceBuffer!.SetData(_instances, 0, _instanceCount, SetDataOptions.Discard);
        var blend = device.BlendState;
        var depth = device.DepthStencilState;
        var rasterizer = device.RasterizerState;
        device.BlendState = Add;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _effect!.Parameters["VolumeMin"].SetValue(_min);
        _effect.Parameters["VolumeCellSize"].SetValue(_cellSize);
        // One target at a time: with both bound (MRT), MonoGame on DesktopGL blended only the second.
        Inject(device, _light!, _effect.Techniques["LightingVolumeLight"]);
        Inject(device, _direction!, _effect.Techniques["LightingVolumeDirection"]);
        device.BlendState = blend;
        device.DepthStencilState = depth;
        device.RasterizerState = rasterizer;
        device.SetRenderTarget(null);
    }

    /// <summary>Clears <paramref name="target"/> and adds every light-slice instance into it.</summary>
    private void Inject(GraphicsDevice device, RenderTarget2D target, EffectTechnique technique)
    {
        device.SetRenderTarget(target);
        device.Clear(ClearOptions.Target, Vector4.Zero, 1f, 0);
        if (_instanceCount == 0)
            return;
        _effect!.CurrentTechnique = technique;
        device.SetVertexBuffers(_bindings);
        device.Indices = _indices;
        foreach (var pass in technique.Passes)
        {
            pass.Apply();
            device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, 2, _instanceCount);
        }
    }

    /// <summary>
    /// The grid over the bounds: on each axis the smallest power-of-two cell that fits the extent in
    /// Dim - 1 cells, and the corner snapped down to a whole cell, so the grid covers the bounds and moves
    /// only in whole cells.
    /// </summary>
    private void Place(Vector3 boundsMin, Vector3 boundsMax)
    {
        var extent = boundsMax - boundsMin;
        _cellSize = new Vector3(CellSize(extent.X), CellSize(extent.Y), CellSize(extent.Z));
        _min = new Vector3(
            MathF.Floor(boundsMin.X / _cellSize.X) * _cellSize.X,
            MathF.Floor(boundsMin.Y / _cellSize.Y) * _cellSize.Y,
            MathF.Floor(boundsMin.Z / _cellSize.Z) * _cellSize.Z);
    }

    private static float CellSize(float extent)
    {
        var size = MinCellSize;
        while (size * (Dim - 1) < extent)
            size *= 2f;
        return size;
    }

    /// <summary>Sets the volume on an effect that samples it (VOLUME_SAMPLING in TranslucencyVolume.fxh).</summary>
    public void Apply(Effect effect)
    {
        effect.Parameters["VolumeMin"]?.SetValue(_min);
        effect.Parameters["VolumeInvCellSize"]?.SetValue(new Vector3(1f / _cellSize.X, 1f / _cellSize.Y, 1f / _cellSize.Z));
        effect.Parameters["VolumeLightTexture"]?.SetValue(_light);
        effect.Parameters["VolumeDirectionTexture"]?.SetValue(_direction);
    }

    public void Dispose()
    {
        _light?.Dispose();
        _direction?.Dispose();
        _instanceBuffer?.Dispose();
        _corners?.Dispose();
        _indices?.Dispose();
    }
}

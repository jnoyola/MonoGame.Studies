using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <param name="Position">World position.</param>
/// <param name="Color">RGB times intensity (may exceed 1).</param>
/// <param name="Radius">Distance at which the light reaches zero.</param>
public readonly record struct PointLight(Vector3 Position, Vector3 Color, float Radius);

/// <summary>
/// A frame's point lights, shaded forward through clusters (<see cref="ClusterBins"/>): each light is
/// listed in every cluster its sphere touches, and a pixel evaluates only its own cluster's lights, so a
/// scene can hold hundreds of lights while each pixel pays for the few near it. The light data goes to the
/// shaders as a float texture written by drawing into a render target (<see cref="GpuDataWriter"/>), which
/// doesn't make the CPU wait for the GPU the way texture uploads do on OpenGL. Falloff is Unreal's windowed
/// inverse square (Karis, SIGGRAPH 2013), in LightingFunctions.fxh, which reaches exactly zero at the
/// radius, so leaving a light out of clusters beyond it changes nothing. This is the CPU half, one per
/// RenderPacket: effects add their lights and <see cref="Prepare"/> bins and queues them on the game thread;
/// <see cref="PointLightTextures"/> puts them on the GPU on the render thread. No per-frame allocation.
/// </summary>
public sealed class PointLightList
{
    /// <summary>Lights a frame can hold.</summary>
    public const int Capacity = 1024;

    /// <summary>Matches MAX_CLUSTER_LIGHTS in Lighting.fxh: lights a pixel evaluates at most.</summary>
    public const int MaxLightsPerCluster = 32;

    /// <summary>Quads a frame's light data and clusters take at most.</summary>
    internal const int MaxQuads = Capacity * 2 + ClusterBins.MaxQuads;

    private readonly Vector4[] _positionRadius = new Vector4[Capacity];
    private readonly Vector4[] _color = new Vector4[Capacity];

    internal ClusterBins Bins { get; } = new(MaxLightsPerCluster);
    internal GpuDataStaging Staging { get; } = new(MaxQuads);

    /// <summary>The end of the light data's quads in <see cref="Staging"/> (the clusters follow).</summary>
    internal int LightsEnd { get; private set; }

    public int Count { get; private set; }

    /// <summary>This frame's lights: xyz position, w radius.</summary>
    public ReadOnlySpan<Vector4> PositionRadius => _positionRadius.AsSpan(0, Count);

    /// <summary>This frame's lights' colours times intensity (xyz).</summary>
    public ReadOnlySpan<Vector4> Colors => _color.AsSpan(0, Count);

    /// <summary>Lights dropped this frame because the list was full.</summary>
    public int Dropped { get; private set; }

    /// <summary>Cluster entries dropped this frame: a cluster over <see cref="MaxLightsPerCluster"/>, or the index lists full.</summary>
    public int ClusterOverflow => Bins.Overflow;

    public void Clear()
    {
        Count = 0;
        Dropped = 0;
    }

    public void Add(in PointLight light)
    {
        if (Count == Capacity)
        {
            ++Dropped;
            return;
        }
        var i = Count++;
        _positionRadius[i] = new Vector4(light.Position, MathF.Max(light.Radius, 1e-3f));
        _color[i] = new Vector4(light.Color, 0f);
    }

    /// <summary>
    /// Bins the lights into the clusters of a view of <paramref name="width"/> by <paramref name="height"/>
    /// pixels and queues their data for the GPU; call once a frame, after the lights are added. CPU only.
    /// </summary>
    public void Prepare(Matrix view, Matrix projection, int width, int height)
    {
        Bins.Bin(_positionRadius.AsSpan(0, Count), view, projection, width, height);
        Staging.Begin();
        for (int i = 0; i < Count; ++i)
        {
            Staging.Write(i, 0, Capacity, 2, _positionRadius[i]);
            Staging.Write(i, 1, Capacity, 2, _color[i]);
        }
        LightsEnd = Staging.QuadCount;
        Bins.Write(Staging);
    }
}

/// <summary>
/// The GPU half of <see cref="PointLightList"/>: the light and cluster textures the shaders read, written
/// from a prepared list. Render thread only.
/// </summary>
public sealed class PointLightTextures : IDisposable
{
    private readonly GpuDataWriter _writer = new(PointLightList.MaxQuads);
    private readonly ClusterTargets _clusters = new(PointLightList.Capacity, "ClusterTexture", "ClusterIndexTexture");
    private RenderTarget2D? _lightTarget;     // row 0: xyz position, w radius; row 1: rgb colour
    private GraphicsDevice? _device;

    public void Initialize(GraphicsDevice device, Effect dataWrite)
    {
        _device = device;
        _writer.Initialize(device, dataWrite);
        _clusters.Initialize(device);
        _lightTarget = ClusterBins.DataTarget(device, PointLightList.Capacity, 2, SurfaceFormat.Vector4);
    }

    /// <summary>
    /// Writes a prepared frame's lights and clusters to the GPU; once a frame, before drawing. It binds
    /// render targets, so call it before binding the frame's own.
    /// </summary>
    public void Upload(PointLightList lights)
    {
        var device = _device ?? throw new InvalidOperationException("Initialize first.");
        _writer.Upload(lights.Staging);
        using var state = new DataWriteState(device);
        _writer.Draw(_lightTarget!, 0, lights.LightsEnd, clear: false);
        _clusters.Draw(_writer, lights.Bins);
    }

    /// <summary>Sets the light textures and cluster grid on an effect that declares them (LIGHTING_PARAMETERS).</summary>
    public void Apply(Effect effect)
    {
        _clusters.Apply(effect);
        effect.Parameters["ClusterLightTexture"]?.SetValue(_lightTarget);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _clusters.Dispose();
        _lightTarget?.Dispose();
    }
}

/// <summary>The render state for writing data targets, and the caller's put back after (and no target bound).</summary>
public readonly ref struct DataWriteState
{
    private readonly GraphicsDevice _device;
    private readonly BlendState _blend;
    private readonly DepthStencilState _depth;
    private readonly RasterizerState _rasterizer;

    public DataWriteState(GraphicsDevice device)
    {
        _device = device;
        _blend = device.BlendState;
        _depth = device.DepthStencilState;
        _rasterizer = device.RasterizerState;
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
    }

    public void Dispose()
    {
        _device.SetRenderTarget(null);
        _device.BlendState = _blend;
        _device.DepthStencilState = _depth;
        _device.RasterizerState = _rasterizer;
    }
}

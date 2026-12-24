using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct DataVertex(Vector2 position, Vector4 value) : IVertexType
{
    public Vector2 Position = position;   // clip space
    public Vector4 Value = value;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
        new VertexElement(8, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0));

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>
/// A frame's data writes for <see cref="GpuDataWriter"/>, queued on the CPU: each value becomes a one-texel
/// quad. The CPU half of the writer, so a frame's writes can be queued on the game thread while the render
/// thread draws the last frame's (see RenderPacket); touches no GPU resource.
/// </summary>
public sealed class GpuDataStaging(int maxQuads)
{
    internal readonly DataVertex[] Vertices = new DataVertex[maxQuads * 4];
    private int _quads;

    public int MaxQuads => maxQuads;

    /// <summary>Quads written so far this frame: mark a target's range with it before and after writing.</summary>
    public int QuadCount => _quads;

    /// <summary>Starts a frame's writes.</summary>
    public void Begin() => _quads = 0;

    /// <summary>
    /// Queues <paramref name="value"/> for texel (<paramref name="x"/>, <paramref name="y"/>) of a target
    /// <paramref name="width"/> by <paramref name="height"/>; false when the frame's quads are used up.
    /// </summary>
    public bool Write(int x, int y, int width, int height, Vector4 value)
    {
        if (_quads == maxQuads)
            return false;
        var x0 = x * 2f / width - 1f;
        var x1 = (x + 1) * 2f / width - 1f;
        var y0 = 1f - y * 2f / height;          // row 0 at the top, as the shaders read it
        var y1 = 1f - (y + 1) * 2f / height;
        var v = _quads++ * 4;
        Vertices[v + 0] = new DataVertex(new Vector2(x0, y0), value);
        Vertices[v + 1] = new DataVertex(new Vector2(x1, y0), value);
        Vertices[v + 2] = new DataVertex(new Vector2(x0, y1), value);
        Vertices[v + 3] = new DataVertex(new Vector2(x1, y1), value);
        return true;
    }
}

/// <summary>
/// Writes per-frame data into float render targets, for shaders to read as textures: each value is a
/// one-texel quad (queued in a <see cref="GpuDataStaging"/>), all of a frame's quads go up in one vertex
/// upload, and each target is drawn with its range of them (DataWrite.fx passes the value through). This
/// replaces <c>Texture2D.SetData</c> for data that changes every frame: on desktop OpenGL MonoGame follows
/// every texture upload with <c>GL.Finish</c>, which waits for the GPU to finish all queued work, while
/// drawing into a render target doesn't wait. Writing data by rendering it is the standard route where an
/// API lacks buffer textures or unsynchronized uploads (data textures written by draws, as GPU particle
/// systems on OpenGL ES 2 and WebGL 1 do). See docs/monogame-findings.md in the AgentTools repo. Render
/// thread only.
/// </summary>
public sealed class GpuDataWriter(int maxQuads) : IDisposable
{
    private DynamicVertexBuffer? _vertices;
    private IndexBuffer? _indices;
    private Effect? _effect;

    public void Initialize(GraphicsDevice device, Effect dataWrite)
    {
        _effect = dataWrite;
        _vertices = new DynamicVertexBuffer(device, DataVertex.Declaration, maxQuads * 4, BufferUsage.WriteOnly);
        var indices = new int[maxQuads * 6];
        for (int q = 0; q < maxQuads; ++q)
        {
            var v = q * 4;
            indices[q * 6 + 0] = v;
            indices[q * 6 + 1] = v + 1;
            indices[q * 6 + 2] = v + 2;
            indices[q * 6 + 3] = v + 2;
            indices[q * 6 + 4] = v + 1;
            indices[q * 6 + 5] = v + 3;
        }
        _indices = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);   // once, at load
    }

    /// <summary>Uploads a frame's queued quads, once, discarding the last frame's.</summary>
    public void Upload(GpuDataStaging staging)
    {
        if (staging.MaxQuads > maxQuads)
            throw new ArgumentException("The staging holds more quads than the writer.", nameof(staging));
        if (staging.QuadCount > 0)
            _vertices!.SetData(staging.Vertices, 0, staging.QuadCount * 4, SetDataOptions.Discard);
    }

    /// <summary>
    /// Draws uploaded quads [<paramref name="first"/>, <paramref name="end"/>) into <paramref name="target"/>,
    /// after clearing it to zero if asked. Leaves the target bound; the caller restores its own.
    /// </summary>
    public void Draw(RenderTarget2D target, int first, int end, bool clear)
    {
        var device = target.GraphicsDevice;
        device.SetRenderTarget(target);
        if (clear)
            device.Clear(ClearOptions.Target, Vector4.Zero, 1f, 0);
        if (end <= first)
            return;
        device.SetVertexBuffer(_vertices);
        device.Indices = _indices;
        foreach (var pass in _effect!.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, first * 4, 0, (end - first) * 2);
        }
    }

    public void Dispose()
    {
        _vertices?.Dispose();
        _indices?.Dispose();
    }
}

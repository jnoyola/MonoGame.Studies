using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Terrain;

/// <summary>
/// Puts a built node on the GPU. Its maps go up as vertices, one per texel, drawn into three render
/// targets at once: MonoGame's Texture2D.SetData waits for the GPU to finish everything on desktop OpenGL,
/// a hitch each time a node streams in, and drawing doesn't (Study 2's DESIGN_performance.md, "Per-frame
/// data written by drawing"). Mipmaps come with it.
/// </summary>
public sealed class NodeUploader : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly VertexBuffer _corners;
    private readonly DynamicVertexBuffer _texels;
    private readonly IndexBuffer _indices;
    private readonly VertexBufferBinding[] _streams;

    public NodeUploader(GraphicsDevice device, Effect mapWrite)
    {
        const int size = NodeLayout.MapSize;
        _device = device;
        _effect = mapWrite;
        var corners = new VertexPosition[size * size];
        for (int z = 0; z < size; ++z)
        {
            for (int x = 0; x < size; ++x)
            {
                // At texel centres, except the outermost, which reach the edge so that they are filled too.
                var u = x == 0 ? 0f : x == size - 1 ? size : x + 0.5f;
                var v = z == 0 ? 0f : z == size - 1 ? size : z + 0.5f;
                corners[z * size + x] = new VertexPosition(new Vector3(u / size * 2f - 1f, 1f - v / size * 2f, 0f));
            }
        }
        _corners = new VertexBuffer(device, VertexPosition.VertexDeclaration, corners.Length, BufferUsage.WriteOnly);
        _corners.SetData(corners);
        _texels = new DynamicVertexBuffer(device, NodeTexel.Declaration, corners.Length, BufferUsage.WriteOnly);
        var indices = new ushort[(size - 1) * (size - 1) * 6];
        var n = 0;
        for (int z = 0; z < size - 1; ++z)
        {
            for (int x = 0; x < size - 1; ++x)
            {
                var a = z * size + x;
                indices[n++] = (ushort)a;
                indices[n++] = (ushort)(a + 1);
                indices[n++] = (ushort)(a + size + 1);
                indices[n++] = (ushort)a;
                indices[n++] = (ushort)(a + size + 1);
                indices[n++] = (ushort)(a + size);
            }
        }
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);
        _streams = [new VertexBufferBinding(_corners), new VertexBufferBinding(_texels)];
    }

    /// <summary>Leaves the slot's targets bound; the caller restores its own.</summary>
    public void Upload(NodeBuild build, NodeSlot slot)
    {
        slot.Mesh.SetData(build.Mesh, 0, build.Mesh.Length, SetDataOptions.Discard);
        _texels.SetData(build.Texels, 0, build.Texels.Length, SetDataOptions.Discard);
        _device.SetRenderTargets(slot.Targets);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffers(_streams);
        _device.Indices = _indices;
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _indices.IndexCount / 3);
    }

    public void Dispose()
    {
        _corners.Dispose();
        _texels.Dispose();
        _indices.Dispose();
    }
}

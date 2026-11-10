using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game;

public class QuadMesh(HeadsUpDisplay hud) : IDisposable
{
    const int PrimitiveCount = 2;

    private VertexBuffer? _vertexBuffer;
    private IndexBuffer? _indexBuffer;

    public void Initialize(GraphicsDevice graphicsDevice)
    {
        VertexPosition[] vertices = 
        [
            new VertexPosition(new Vector3(-0.5f, 0.5f, 0)),
            new VertexPosition(new Vector3(0.5f, 0.5f, 0)),
            new VertexPosition(new Vector3(-0.5f, -0.5f, 0)),
            new VertexPosition(new Vector3(0.5f, -0.5f, 0)),
        ];
        _vertexBuffer = new VertexBuffer(graphicsDevice, typeof(VertexPosition), vertices.Length, BufferUsage.WriteOnly);
        _vertexBuffer.SetData(vertices);

        short[] indices = [0, 2, 1, 3];
        _indexBuffer = new IndexBuffer(graphicsDevice, typeof(short), indices.Length, BufferUsage.WriteOnly);
        _indexBuffer.SetData(indices);
    }

    public void Dispose()
    {
        _vertexBuffer?.Dispose();
        _indexBuffer?.Dispose();
        GC.SuppressFinalize(this);
    }

    public void Draw(Effect effect)
    {
        Debug.Assert(_vertexBuffer is not null);
        Debug.Assert(_indexBuffer is not null);

        _vertexBuffer.GraphicsDevice.SetVertexBuffer(_vertexBuffer);
        _indexBuffer.GraphicsDevice.Indices = _indexBuffer;

        for (int effectPassIndex = 0; effectPassIndex < effect.CurrentTechnique.Passes.Count; ++effectPassIndex)
        {
            effect.CurrentTechnique.Passes[effectPassIndex].Apply();
            effect.GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleStrip, 0, 0, PrimitiveCount);
            hud.CountPolygons(PrimitiveCount);
        }
    }

    public void DrawInstanced(Effect effect, VertexBufferBinding[] vertexBuffers, int instanceCount, int geometryVertexBufferIndex = 0)
    {
        Debug.Assert(_vertexBuffer is not null);
        Debug.Assert(_indexBuffer is not null);

        vertexBuffers[geometryVertexBufferIndex] = new VertexBufferBinding(_vertexBuffer);
        _vertexBuffer.GraphicsDevice.SetVertexBuffers(vertexBuffers);
        _indexBuffer.GraphicsDevice.Indices = _indexBuffer;

        for (int effectPassIndex = 0; effectPassIndex < effect.CurrentTechnique.Passes.Count; ++effectPassIndex)
        {
            effect.CurrentTechnique.Passes[effectPassIndex].Apply();
            effect.GraphicsDevice.DrawInstancedPrimitives(PrimitiveType.TriangleStrip, 0, 0, PrimitiveCount, instanceCount);
            hud.CountPolygons(PrimitiveCount * instanceCount);
        }
    }
}

using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game;

/// <summary>Reference lines on the ground, a unit apart (scale <see cref="WorldMatrix"/> for wider spacing), centred on the origin.</summary>
public class Grid(uint width, uint depth, Color? color = null) : IDisposable
{
    private BasicEffect? _effect;
    private VertexPositionColor[]? _vertices;

    public Matrix WorldMatrix { get; set; } = Matrix.Identity;

    /// <summary>The grid's effect, for settings such as fog; null before <see cref="Initialize"/>.</summary>
    public BasicEffect? Effect => _effect;

    public void Initialize(GraphicsDevice graphicsDevice)
    {
        _effect = new BasicEffect(graphicsDevice)
        {
            VertexColorEnabled = true
        };

        var vertexColor = color ?? Color.Black;
        _vertices = new VertexPositionColor[(width + 1 + depth + 1) * 2];
        var halfWidth = width * 0.5f;
        var halfDepth = depth * 0.5f;
        var v = 0;
        for (int i = 0; i <= width; ++i)
        {
            _vertices[v++] = new VertexPositionColor(new Vector3(-halfWidth + i, 0, -halfDepth), vertexColor);
            _vertices[v++] = new VertexPositionColor(new Vector3(-halfWidth + i, 0, halfDepth), vertexColor);
        }
        for (int i = 0; i <= depth; ++i)
        {
            _vertices[v++] = new VertexPositionColor(new Vector3(-halfWidth, 0, -halfDepth + i), vertexColor);
            _vertices[v++] = new VertexPositionColor(new Vector3(halfWidth, 0, -halfDepth + i), vertexColor);
        }
    }

    public void Dispose()
    {
        _effect?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Draws the lines with <paramref name="effect"/>'s current technique (one that places them with a
    /// <c>World</c> parameter, such as the deferred path's G-buffer grid), its other parameters already set.
    /// </summary>
    public void DrawWith(Effect effect)
    {
        Debug.Assert(_vertices is not null);
        effect.Parameters["World"].SetValue(WorldMatrix);
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            effect.GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, _vertices, 0, _vertices.Length / 2);
        }
    }

    public void Draw(Matrix cameraView, Matrix cameraProjection)
    {
        Debug.Assert(_effect is not null);
        Debug.Assert(_vertices is not null);

        _effect.World = WorldMatrix;
        _effect.View = cameraView;
        _effect.Projection = cameraProjection;

        for (int effectPassIndex = 0; effectPassIndex < _effect.CurrentTechnique.Passes.Count; ++effectPassIndex)
        {
            _effect.CurrentTechnique.Passes[effectPassIndex].Apply();
            _effect.GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, _vertices, 0, _vertices.Length / 2);
        }
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study3.ContentFramework.Models;
using Model = Study3.ContentFramework.Models.Model;

namespace Study3.Game.Rendering;

/// <summary>Draws a skinned, vertex-coloured model with its pose's skinning matrices.</summary>
public sealed class SkinnedModelRenderer(GraphicsDevice device, Model model, SkinnedVertexColoredEffect effect)
{
    public void Draw(Matrix world, Matrix view, Matrix projection, Matrix[] skinning)
    {
        effect.Bones = skinning;
        effect.World = world;
        effect.WorldInverseTranspose = Matrix.Transpose(Matrix.Invert(world));
        effect.WorldViewProj = world * view * projection;
        for (int m = 0; m < model.Meshes.Length; ++m)
        {
            var mesh = model.Meshes[m];
            device.SetVertexBuffer(mesh.VertexBuffer);
            device.Indices = mesh.IndexBuffer;
            for (int p = 0; p < effect.CurrentTechnique.Passes.Count; ++p)
            {
                effect.CurrentTechnique.Passes[p].Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.PrimitiveCount);
            }
        }
    }
}

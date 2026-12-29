using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Model = Study6.ContentFramework.Models.Model;

namespace Study6.Game.Rendering;

/// <summary>Draws a skinned, vertex-coloured model with its pose's skinning matrices, and its shadow.</summary>
public sealed class SkinnedModelRenderer(GraphicsDevice device, Model model, SceneEffect effect)
{
    private readonly EffectTechnique _whole = effect.Technique("Skinned"), _fading = effect.Technique("SkinnedFading"), _shadow = effect.Technique("SkinnedShadow");
    private readonly EffectParameter? _bones = effect["Bones"], _world = effect["World"], _fade = effect["Fade"], _viewport = effect["ViewportSize"];

    /// <param name="fade">1 draws every pixel; below, a dithered share of them.</param>
    public void Draw(SceneFrame frame, Matrix world, Matrix[] skinning, float fade)
    {
        effect.Begin(frame);
        _fade?.SetValue(fade);
        _viewport?.SetValue(frame.Viewport);
        Draw(fade < 1f ? _fading : _whole, frame.Eye, world, skinning);
    }

    public void DrawShadow(SceneFrame frame, Matrix cascade, Matrix world, Matrix[] skinning)
    {
        effect.BeginShadow(frame, cascade);
        Draw(_shadow, frame.Eye, world, skinning);
    }

    private void Draw(EffectTechnique technique, Vector3 eye, Matrix world, Matrix[] skinning)
    {
        world.Translation -= eye;
        _bones?.SetValue(skinning);
        _world?.SetValue(world);
        effect.Effect.CurrentTechnique = technique;
        foreach (var mesh in model.Meshes)
        {
            device.SetVertexBuffer(mesh.VertexBuffer);
            device.Indices = mesh.IndexBuffer;
            technique.Passes[0].Apply();
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.PrimitiveCount);
        }
    }
}

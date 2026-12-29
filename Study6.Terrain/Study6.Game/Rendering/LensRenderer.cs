using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>Takes the scene to the screen: grades it and smooths its edges.</summary>
public sealed class LensRenderer
{
    private readonly GraphicsDevice _device;
    private readonly VertexBuffer _screen;
    private readonly EffectTechnique _grade, _smooth;
    private readonly SceneEffect _effect;

    public LensRenderer(GraphicsDevice device, ContentManager content, VertexBuffer screen)
    {
        _device = device;
        _screen = screen;
        _effect = new SceneEffect(content.Load<Effect>("Effects/Lens"));
        _grade = _effect.Technique("Grade");
        _smooth = _effect.Technique("Smooth");
    }

    public void Draw(SceneTargets targets, Texture2D scene, SceneFrame frame)
    {
        _device.SetRenderTarget(targets.Graded);
        _effect.Begin(frame);
        Fill(_grade, scene);

        _device.SetRenderTarget(null);
        _effect["Pixel"]?.SetValue(new Vector2(1f / targets.Graded.Width, 1f / targets.Graded.Height));
        Fill(_smooth, targets.Graded);
    }

    private void Fill(EffectTechnique technique, Texture2D scene)
    {
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _effect["Scene"]?.SetValue(scene);
        _effect.Effect.CurrentTechnique = technique;
        _device.SetVertexBuffer(_screen);
        technique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, 1);
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>Takes the scene to the screen: grades it, puts under water whatever part of the lens is, and smooths its edges.</summary>
public sealed class LensRenderer
{
    private static readonly DepthStencilState AllDepth = new() { DepthBufferFunction = CompareFunction.Always };
    private readonly GraphicsDevice _device;
    private readonly VertexBuffer _screen;
    private readonly EffectTechnique _begin, _dry, _wet, _smooth;
    public readonly SceneEffect Effect;

    public LensRenderer(GraphicsDevice device, ContentManager content, VertexBuffer screen)
    {
        _device = device;
        _screen = screen;
        Effect = new SceneEffect(content.Load<Effect>("Effects/Lens"));
        _begin = Effect.Technique("Begin");
        _dry = Effect.Technique("Dry");
        _wet = Effect.Technique("Wet");
        _smooth = Effect.Technique("Smooth");
    }

    /// <summary>
    /// Goes on in a second target that begins as the scene, for water to be drawn into while it reads the first.
    /// Cheaper than copying the scene aside and going back: no target is loaded again, nor its depth.
    /// </summary>
    public void BeginWater(SceneTargets targets, SceneFrame frame)
    {
        _device.SetRenderTarget(targets.Watered);
        _device.Clear(ClearOptions.DepthBuffer, Color.Black, 1f, 0);
        var m = frame.Projection;
        Effect["ToDepth"]?.SetValue(new Vector4(1f / m.M11, 1f / m.M22, -m.M33, m.M43));
        Fill(_begin, targets.Scene, AllDepth);
    }

    /// <param name="scene">The finished scene: with water over it, or without.</param>
    public void Draw(SceneTargets targets, Texture2D scene, SceneFrame frame, in CameraWater water)
    {
        _device.SetRenderTarget(targets.Graded);
        Effect.Begin(frame);
        if (water.Near)
        {
            Effect["InverseViewProjection"]?.SetValue(Matrix.Invert(frame.ViewProjection));
            Effect["Lens"]?.SetValue(new Vector4(frame.Forward, frame.Near));
            Effect["Waterline"]?.SetValue(new Vector4(water.Level - frame.Eye.Y, water.Lean.X, water.Lean.Y, 0f));
        }
        Fill(water.Near ? _wet : _dry, scene);

        _device.SetRenderTarget(null);
        Effect["Pixel"]?.SetValue(new Vector2(1f / targets.Graded.Width, 1f / targets.Graded.Height));
        Fill(_smooth, targets.Graded);
    }

    private void Fill(EffectTechnique technique, Texture2D scene, DepthStencilState? depth = null)
    {
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = depth ?? DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        Effect["Scene"]?.SetValue(scene);
        Effect.Effect.CurrentTechnique = technique;
        _device.SetVertexBuffer(_screen);
        technique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, 1);
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }
}

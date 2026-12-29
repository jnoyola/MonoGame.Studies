using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>
/// Where the scene is drawn before the screen: its light in half floats, graded at the end. Not multisampled: MonoGame's OpenGL targets are 8 bits a channel when they are, whatever format is asked for.
/// </summary>
public sealed class SceneTargets(GraphicsDevice device) : IDisposable
{
    public RenderTarget2D Scene { get; private set; } = null!;
    /// <summary>In the screen's colours, its edges still to be smoothed.</summary>
    public RenderTarget2D Graded { get; private set; } = null!;

    /// <summary>Makes the scene's target the current one, at the size of the screen.</summary>
    public void Begin()
    {
        int width = device.PresentationParameters.BackBufferWidth, height = device.PresentationParameters.BackBufferHeight;
        if (Scene is null || Scene.Width != width || Scene.Height != height)
        {
            Dispose();
            Scene = new RenderTarget2D(device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
            Graded = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(Scene);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
    }

    public void Dispose()
    {
        Scene?.Dispose();
        Graded?.Dispose();
    }
}

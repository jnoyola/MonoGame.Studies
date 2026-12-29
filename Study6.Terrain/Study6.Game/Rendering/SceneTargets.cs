using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>
/// Where the scene is drawn before the screen: its light in half floats, with the distance to each pixel in
/// alpha, which is how water knows what is behind it (MonoGame's own depth buffer can't be read). Not
/// multisampled: MonoGame's OpenGL targets are 8 bits a channel when they are, whatever format is asked for.
/// </summary>
public sealed class SceneTargets(GraphicsDevice device) : IDisposable
{
    /// <summary>What shares the scene's targets but isn't solid (dust, spray): it leaves the distances alone.</summary>
    public static readonly BlendState Airy = new()
    {
        ColorSourceBlend = Blend.One,
        AlphaSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.InverseSourceAlpha,
        AlphaDestinationBlend = Blend.InverseSourceAlpha,
        ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue,
    };

    public RenderTarget2D Scene { get; private set; } = null!;
    /// <summary>The scene again with water over it, which can so look through at <see cref="Scene"/> while it is drawn.</summary>
    public RenderTarget2D Watered { get; private set; } = null!;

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
            Watered = new RenderTarget2D(device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
            Graded = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(Scene);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
    }

    public void Dispose()
    {
        Scene?.Dispose();
        Watered?.Dispose();
        Graded?.Dispose();
    }
}

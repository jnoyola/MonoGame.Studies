using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

/// <summary>
/// The hero from head to foot in a picture of their own, alive and free to turn, for the equipment to be laid
/// out round. Its colours are the model's; its background is clear.
/// </summary>
public sealed class PaperDoll(GraphicsDevice device, Actor actor)
{
    /// <summary>Width over height.</summary>
    public const float Aspect = 0.72f;
    private const int PictureHeight = 1400;     // about twice what is shown, which smooths the edges without multisampling
    private const float Metres = 2.02f;         // from top to bottom

    private static readonly Matrix View = Matrix.CreateLookAt(new Vector3(0f, 0.95f, -5f), new Vector3(0f, 0.95f, 0f), Vector3.Up);
    private static readonly Matrix Projection = Matrix.CreateOrthographic(Metres * Aspect, Metres, 0.1f, 10f);

    public RenderTarget2D Picture { get; } = new(device, (int)(PictureHeight * Aspect), PictureHeight, false,
        SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
    /// <summary>How far the figure is turned, in radians; 0 faces the player.</summary>
    public float Turn { get; set; }

    // The side that faces the player has to be the side the light falls on.
    private Matrix World => Matrix.CreateRotationY(MathF.PI + 0.3f + Turn);

    /// <summary>Draws the picture again, as the hero stands now.</summary>
    public void Draw()
    {
        device.SetRenderTarget(Picture);
        // Clear, but dark, which is what the half-covered pixels at the edge mix with: a thin outline.
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, new Color(40, 26, 18, 0), 1f, 0);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        actor.Draw(World, View, Projection, device.Viewport);
        device.SetRenderTarget(null);
    }
}

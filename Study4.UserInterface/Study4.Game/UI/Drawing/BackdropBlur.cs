using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.UI;

/// <summary>
/// Draws the scene into a texture, and blurs a small copy of it for glass panels to show. The blur runs
/// only when something on screen is glass. Edges in the scene are smoothed by 4x MSAA. Where it can't be
/// multisampled, its copy to the screen smooths them with FXAA instead.
/// </summary>
public sealed class BackdropBlur : IDisposable
{
    private const int Levels = 4;

    // On macOS (OpenGL), resolving a multisampled target every frame now and then stalled for a quarter of a second.
    private static readonly int Samples = OperatingSystem.IsMacOS() ? 0 : 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectParameter _halfTexel;
    private readonly RenderTarget2D?[] _chain = new RenderTarget2D?[Levels + 1];
    private readonly VertexPositionTexture[] _triangle =
    [
        new(new Vector3(-1f, 1f, 0f), new Vector2(0f, 0f)),
        new(new Vector3(3f, 1f, 0f), new Vector2(2f, 0f)),
        new(new Vector3(-1f, -3f, 0f), new Vector2(0f, 2f)),
    ];

    public BackdropBlur(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _effect = content.Load<Effect>("Effects/Backdrop");
        _halfTexel = _effect.Parameters["HalfTexel"];
    }

    /// <summary>Everything drawn until <see cref="EndScene"/> is the backdrop.</summary>
    public void BeginScene()
    {
        var parameters = _device.PresentationParameters;
        var (width, height) = (parameters.BackBufferWidth, parameters.BackBufferHeight);
        if (_chain[0] is not { } scene || scene.Width != width || scene.Height != height)
        {
            for (int i = 0; i <= Levels; ++i)
            {
                _chain[i]?.Dispose();
                _chain[i] = new RenderTarget2D(_device, Math.Max(1, width >> i), Math.Max(1, height >> i), false,
                    SurfaceFormat.Color, i == 0 ? DepthFormat.Depth24 : DepthFormat.None, i == 0 ? Samples : 0, RenderTargetUsage.DiscardContents);
            }
        }
        _device.SetRenderTarget(_chain[0]);
    }

    /// <summary>Puts the scene on screen, and returns it blurred if asked to.</summary>
    public Texture2D? EndScene(bool blur)
    {
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        if (blur)
        {
            for (int i = 1; i <= Levels; ++i)
                Pass("Down", _chain[i - 1]!, _chain[i]);
            for (int i = Levels - 1; i >= 1; --i)
                Pass("Up", _chain[i + 1]!, _chain[i]);
        }
        Pass(_chain[0]!.MultiSampleCount > 1 ? "Copy" : "Smooth", _chain[0]!, null);
        return blur ? _chain[1] : null;
    }

    private void Pass(string technique, Texture2D source, RenderTarget2D? target)
    {
        _device.SetRenderTarget(target);
        _halfTexel.SetValue(new Vector2(0.5f / source.Width, 0.5f / source.Height));
        _effect.CurrentTechnique = _effect.Techniques[technique];
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.Textures[0] = source;
        _device.DrawUserPrimitives(PrimitiveType.TriangleList, _triangle, 0, 1);
    }

    public void Dispose()
    {
        foreach (var target in _chain)
            target?.Dispose();
    }
}

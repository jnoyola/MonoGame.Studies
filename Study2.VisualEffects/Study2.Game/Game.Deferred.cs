using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game;

/// <summary>
/// The deferred lighting path, switchable against the clustered forward path (L) for comparison. The
/// opaque surfaces (ground, grid, logs, target posts) write a G-buffer: albedo after decals, normal, their
/// distance from the camera, and their emission straight into the scene. One full-screen pass then adds
/// albedo times light (the scene light and the clustered point lights, the same functions the forward
/// shaders use). Opaque mesh particles and everything translucent stay forward, as translucency does in
/// every deferred engine. Cf. Unity URP's Deferred rendering path beside Forward and Forward+; Unreal's
/// deferred renderer, with translucency forward-lit.
/// </summary>
public partial class Game
{
    // The lighting pass adds onto the scene, which holds the surfaces' emission.
    private static readonly BlendState AddLight = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One,
    };

    private Effect? _groundEffect;
    private Effect? _litModelEffect;
    private Effect? _deferredLighting;

    /// <summary>Whether the opaque scene is lit deferred rather than forward.</summary>
    public bool Deferred { get; private set; }

    /// <summary>Lights the G-buffer into the scene: one full-screen pass, adding albedo times light.</summary>
    private void LightGBuffer(int width, int height)
    {
        var effect = _deferredLighting!;
        _post.BeginTranslucent();
        GraphicsDevice.BlendState = AddLight;
        Lighting.Apply(effect);
        _lightTextures.Apply(effect);
        effect.Parameters["GBufferAlbedo"].SetValue(_post.GBufferAlbedo);
        effect.Parameters["GBufferNormal"].SetValue(_post.GBufferNormal);
        effect.Parameters["GBufferDistance"].SetValue(_post.SceneDepth);
        effect.Parameters["TargetTexel"].SetValue(new Vector2(1f / width, 1f / height));
        // Each pixel's view ray, from the camera's axes scaled to the field of view.
        var inverse = Matrix.Invert(_drawPacket.View);
        var tanY = MathF.Tan(FieldOfView * 0.5f);
        var tanX = tanY * width / height;
        effect.Parameters["ViewRight"].SetValue(inverse.Right * tanX);
        effect.Parameters["ViewUp"].SetValue(inverse.Up * tanY);
        _post.DrawFullScreen(effect);
    }
}

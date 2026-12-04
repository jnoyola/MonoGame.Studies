using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// The scene's light, shared by every lit material: one directional key light plus hemispheric
/// ambient (sky colour from above, bounce colour from below), and distance fog toward the background.
/// Cf. Unity's directional light + Environment Lighting "Gradient" (sky/equator/ground), Unreal's
/// directional light + sky light. Physical matter is lit by it; emissive effects (fire, magic) ignore it.
/// </summary>
public readonly record struct SceneLighting(
    Vector3 KeyDirection,   // unit vector toward the light
    Vector3 KeyColor,
    Vector3 SkyAmbient,
    Vector3 GroundAmbient,
    Color Background,       // clear colour and fog colour
    float FogStart,
    float FogEnd)
{
    /// <summary>
    /// A warm key from the upper left, a cool sky fill and a warm bounce, so forms show a lit side and
    /// a shadow side, against the slate-grey backdrop of the studies.
    /// </summary>
    public static readonly SceneLighting Default = new(
        KeyDirection: Vector3.Normalize(new Vector3(-0.75f, 0.85f, 0.35f)),
        KeyColor: new Vector3(0.66f, 0.58f, 0.48f),
        SkyAmbient: new Vector3(0.54f, 0.55f, 0.68f),
        GroundAmbient: new Vector3(0.50f, 0.44f, 0.42f),
        Background: Color.SlateGray,
        FogStart: 40f,
        FogEnd: 120f);

    /// <summary>Light reaching a surface with normal <paramref name="normal"/> (matches SceneLight in LightingFunctions.fxh).</summary>
    public Vector3 LightAt(Vector3 normal)
    {
        var ambient = Vector3.Lerp(GroundAmbient, SkyAmbient, normal.Y * 0.5f + 0.5f);
        return ambient + KeyColor * MathF.Max(0f, Vector3.Dot(normal, KeyDirection));
    }

    /// <summary>
    /// The albedo that this light shades to <paramref name="litColor"/> on a surface facing
    /// <paramref name="normal"/>: e.g. a floor that meets the background colour at the horizon.
    /// </summary>
    public Vector3 AlbedoFor(Color litColor, Vector3 normal)
    {
        var light = LightAt(normal);
        var target = litColor.ToVector3();
        return Vector3.Clamp(new Vector3(target.X / light.X, target.Y / light.Y, target.Z / light.Z), Vector3.Zero, Vector3.One);
    }

    /// <summary>Sets whichever of the lighting parameters the effect declares.</summary>
    public void Apply(Effect effect)
    {
        effect.Parameters["KeyDirection"]?.SetValue(KeyDirection);
        effect.Parameters["KeyColor"]?.SetValue(KeyColor);
        effect.Parameters["SkyAmbient"]?.SetValue(SkyAmbient);
        effect.Parameters["GroundAmbient"]?.SetValue(GroundAmbient);
        effect.Parameters["FogColor"]?.SetValue(Background.ToVector3());
        effect.Parameters["FogRange"]?.SetValue(new Vector2(FogStart, FogEnd));
    }

    /// <summary>The scene's distance fog on an unlit BasicEffect (reference lines such as the grid), so it
    /// fades into the background at the same distance as the lit surfaces.</summary>
    public void ApplyFog(BasicEffect effect)
    {
        effect.FogEnabled = true;
        effect.FogColor = Background.ToVector3();
        effect.FogStart = FogStart;
        effect.FogEnd = FogEnd;
    }
}

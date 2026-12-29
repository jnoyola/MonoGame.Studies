using Microsoft.Xna.Framework;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>The colours of light and air at an hour of the day, in linear light, from a world's own.</summary>
public struct Atmosphere
{
    /// <summary>Toward the sun, or the moon at night.</summary>
    public Vector3 SunDirection;
    public Vector3 SunColor, SkyAmbient, GroundAmbient, SkyTop, SkyHorizon;

    public static Atmosphere At(float hour, WorldRecipe recipe, VisualStyle style)
    {
        var angle = (hour - 6f) / 12f * MathF.PI;
        var sun = Vector3.Normalize(new Vector3(MathF.Cos(angle), MathF.Sin(angle) * 1.05f, 0.42f));
        var height = sun.Y;
        var day = Noise.SmoothStep(-0.12f, 0.22f, height);
        var warmth = (1f - Noise.SmoothStep(0.04f, 0.5f, height)) * Noise.SmoothStep(-0.25f, -0.02f, height);

        var top = Linear(style.Recolor(recipe.SkyTop));
        var horizon = Linear(style.Recolor(recipe.SkyHorizon));
        var glow = new Vector3(1f, 0.42f, 0.16f);
        var result = new Atmosphere
        {
            SkyTop = Vector3.Lerp(new Vector3(0.006f, 0.011f, 0.03f), Vector3.Lerp(top, top * new Vector3(0.9f, 0.75f, 0.95f), warmth), day),
            SkyHorizon = Vector3.Lerp(new Vector3(0.02f, 0.032f, 0.065f), Vector3.Lerp(horizon, glow * 0.75f, warmth * 0.6f), day),
        };
        if (height > -0.03f)
        {
            result.SunDirection = sun;
            result.SunColor = Vector3.Lerp(Linear(style.Recolor(recipe.Sun)), glow, warmth * 0.75f) * 2f * Noise.SmoothStep(-0.03f, 0.18f, height);
        }
        else
        {
            result.SunDirection = Vector3.Normalize(new Vector3(-sun.X, MathF.Max(0.25f, -sun.Y), sun.Z));
            result.SunColor = new Vector3(0.16f, 0.22f, 0.38f) * Noise.SmoothStep(0.03f, 0.2f, -height);
        }
        // The sky's own light; the ground returns a little of the sun's.
        result.SkyAmbient = (result.SkyTop * 0.55f + result.SkyHorizon * 0.45f) * 1.15f + new Vector3(0.018f, 0.026f, 0.046f) * (1f - day);
        result.GroundAmbient = result.SkyHorizon * 0.18f + result.SunColor * 0.045f + result.SkyTop * 0.1f;
        return result;
    }

    public static Vector3 Linear(Color color)
    {
        var c = color.ToVector3();
        return new Vector3(Channel(c.X), Channel(c.Y), Channel(c.Z));
        static float Channel(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
    }
}

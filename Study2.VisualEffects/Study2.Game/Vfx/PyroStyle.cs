using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// The shared language of the incandescent ("pyro") fires: burning puffs that glow by temperature
/// (<see cref="ParticleEmitter.Incandescence"/>) and cool into soft lit smoke. One palette and one set
/// of smoke albedos, so every incandescent fire burns and smokes the same way. The toon fires keep
/// their stepped heat bands (SpellDefinitions).
/// </summary>
internal static class PyroStyle
{
    /// <summary>Temperature ramp, coolest to hottest: deep red, orange, yellow, pale. Darker at the
    /// cool end than the toon palette, so cooling fire dims into its smoke.</summary>
    public static readonly HeatPalette Palette = new(
        new Color(190, 40, 14), new Color(255, 108, 30), new Color(255, 186, 70), new Color(255, 238, 190));

    // Smoke albedo (lit): warm soot near the fire, cooling to a light grey as it thins.
    public static readonly Color Soot = new(104, 94, 90);
    public static readonly Color Smoke = new(128, 126, 132);
    public static readonly Color ThinSmoke = new(150, 148, 156);

    /// <summary>Edge softness of smoke puffs: wispy, not cotton balls.</summary>
    public const float SmokeEdge = 0.4f;

    /// <summary>Height-to-normal strength of smoke lumps (soft; dust would be lumpier).</summary>
    public const float SmokeBump = 1.6f;

    /// <summary>
    /// Soft lit gas: a billowy mask (four variants, so puffs never repeat a silhouette) lit by the scene
    /// with height-to-normal so each lump catches the light, soft eroding edges, overlapping translucency
    /// that builds density, and normals shared with a volume so the cloud shades as one mass. Cf. lit,
    /// normal-mapped smoke flipbooks in Unity and Unreal.
    /// </summary>
    public static ParticleEmitter SoftSmoke(ParticleEmitter e)
    {
        e.Lit = true;
        e.HeatBands = false;
        e.SingleLayer = false;
        e.TextureAsset = "Masks/smoke_masks";
        e.TextureVariants = 4;
        e.MaskBump = SmokeBump;
        e.EdgeHardness = SmokeEdge;
        e.NoiseStrength = 0.45f;           // per-particle variation on top of the shared mask
        e.NoiseScale = 3.0f;
        e.Erosion = new FloatCurve(0.02f, new FloatCurve.Key(0.4f, 0.12f), 0.85f);
        e.RotationRandomness = MathHelper.TwoPi;
        // Shade the cloud as one mass around the emitter, keeping half of each puff's own form.
        e.VolumeNormalShape = VolumeNormalShape.Sphere;
        e.VolumeNormalRadius = 2.5f;
        e.VolumeNormalAmount = 0.5f;
        return e;
    }

    /// <summary>Soot to grey over life; overlapping puffs build the density, so each stays translucent.
    /// <paramref name="fadeIn"/>: start transparent, for smoke born where it must not pop in.</summary>
    public static ColorCurve SmokeColor(byte peakAlpha, bool fadeIn = false) => new(
        new Color(Soot, fadeIn ? (byte)0 : peakAlpha),
        new ColorCurve.Key(fadeIn ? 0.2f : 0.15f, new Color(Smoke, peakAlpha)),
        new ColorCurve.Key(0.55f, new Color(ThinSmoke, (byte)(peakAlpha * 0.85f))),
        new Color(ThinSmoke, (byte)0));
}

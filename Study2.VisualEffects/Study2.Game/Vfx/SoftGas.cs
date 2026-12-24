using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// Soft lit gas for physical matter (dust, cold mist): solids are faceted meshes, gases are soft lit
/// sprites. Shared by the effects so they speak one language; the fires' smoke is the same treatment,
/// softer (<see cref="PyroStyle.SoftSmoke"/>).
/// </summary>
internal static class SoftGas
{
    /// <summary>Edge softness of dust puffs.</summary>
    public const float DustEdge = 0.47f;

    /// <summary>Height-to-normal strength: dust is lumpier than smoke.</summary>
    private const float DustBump = 2.6f;

    /// <summary>
    /// A billowy mask lit by the scene with height-to-normal so each lump catches the light, soft
    /// eroding edges, overlapping translucency that builds density, and a soft contact with the
    /// ground. Cf. lit, normal-mapped smoke flipbooks in Unity and Unreal.
    /// </summary>
    public static ParticleEmitter Dust(ParticleEmitter e, float edgeHardness)
    {
        e.Lit = true;
        e.HeatBands = false;
        e.SingleLayer = false;
        e.TextureAsset = "Masks/smoke_masks";
        e.TextureVariants = 4;                                      // a different silhouette per puff
        e.MaskBump = DustBump;
        e.EdgeHardness = edgeHardness;
        e.NoiseStrength = 0.45f;           // per-particle variation on top of the shared mask
        e.NoiseScale = 3.0f;
        e.Erosion = new FloatCurve(0.02f, new FloatCurve.Key(0.4f, 0.12f), 0.85f);
        e.RotationRandomness = MathHelper.TwoPi;
        e.SoftDistance = 0.5f;
        // Shade the cloud as one mass around the effect, keeping half of each puff's own form.
        e.VolumeNormalShape = VolumeNormalShape.Sphere;
        e.VolumeNormalRadius = 2.5f;
        e.VolumeNormalAmount = 0.5f;
        return e;
    }
}

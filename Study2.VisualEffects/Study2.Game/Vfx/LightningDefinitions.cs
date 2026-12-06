using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>Authored lightning effects, as data that <see cref="ChainLightningEffect"/> runs.</summary>
public static class LightningDefinitions
{
    // A white-hot core in a violet-blue glow.
    private static readonly Color BoltCore = new(238, 242, 255);
    private static readonly Color BoltGlow = new(120, 125, 255);

    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    /// <summary>Energy, not matter: unlit and additive at this HDR intensity (blooms above 1).</summary>
    private static ParticleEmitter Light(ParticleEmitter e, float emissive)
    {
        e.Emissive = emissive;
        e.HeatBands = false;
        e.Lit = false;
        return e;
    }

    /// <summary>One strike's ribbon: laid whole, so every point is born together and they fade as one.</summary>
    private static ParticleEmitter Arc(float width, ColorCurve color, float edgeHardness, float lifetime, int sortOrder) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 0f,
        Speed = 0f,
        Size = new Vector2Curve(new Vector2(width, width), new Vector2(width * 0.6f, width * 0.6f)),
        Color = color,
        EdgeHardness = edgeHardness,
        Lifetime = lifetime,
        EmissionRate = 0,
        SortOrder = sortOrder,
        OrientationMode = ParticleOrientationMode.CameraFacing,
        Ribbon = new RibbonSettings
        {
            Strips = 16,             // up to 3 strikes alive per link, across the chain's links
            PointsPerStrip = 65,     // 2^6 + 1: six halvings
            Subdivisions = 1,        // straight between points: the corners stay sharp
            WidthAlongStrip = new FloatCurve(0.5f, new FloatCurve.Key(0.15f, 1f), new FloatCurve.Key(0.85f, 1f), 0.5f),
        },
    };

    /// <summary>
    /// Chain Lightning: a jagged bolt leaps from the caster to the first target, then on to each next one,
    /// every link flickering as it re-strikes in a new shape, with a flash, sparks and light at each target.
    /// </summary>
    public static ChainLightningDefinition ChainLightning() => new()
    {
        Name = "Chain Lightning",
        HopDelay = 0.12f,
        LinkDuration = 0.3f,
        RestrikeInterval = 0.06f,
        Levels = 6,
        Jaggedness = 0.15f,
        Roughness = 0.55f,
        Arcs =
        [
            // Core: thin and white-hot.
            Light(Arc(0.07f, new ColorCurve(BoltCore, new ColorCurve.Key(0.5f, BoltCore), WithAlpha(BoltGlow, 0)), edgeHardness: 0.5f, lifetime: 0.09f, sortOrder: 2), emissive: 3f),
            // Glow: wide and faint around it.
            Light(Arc(0.45f, new ColorCurve(WithAlpha(BoltGlow, 110), WithAlpha(BoltGlow, 0)), edgeHardness: 0.02f, lifetime: 0.09f, sortOrder: 1), emissive: 1.2f),
        ],
        ImpactLight = new EffectLightDefinition
        {
            Color = new Vector3(0.55f, 0.6f, 1.0f) * 2.5f,
            Radius = 4f,
            Lifetime = 0.35f,
            Intensity = new FloatCurve(1f, new FloatCurve.Key(0.3f, 0.6f), 0f),
            Flicker = 0.5f,
            FlickerFrequency = 30f,
        },
        Impact =
        [
            // Flash: a soft glow with no edge, so it reads as light rather than a disc.
            new BurstLayer(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(0.5f, 0.5f), new Vector2(1.1f, 1.1f)),
                Color = new ColorCurve(BoltCore, new ColorCurve.Key(0.3f, WithAlpha(BoltGlow, 150)), WithAlpha(BoltGlow, 0)),
                EdgeHardness = 0f,
                Lifetime = 0.15f,
                EmissionRate = 0,
                SortOrder = 7,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, emissive: 2.5f), Count: 1),

            // Crackle: a few thin streaks bursting out in random directions, breaking up the round flash.
            new BurstLayer(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(0.9f, 0.08f), new Vector2(1.4f, 0.02f)),
                SizeScaleRandomness = 0.4f,
                Color = new ColorCurve(BoltCore, new ColorCurve.Key(0.5f, BoltGlow), WithAlpha(BoltGlow, 0)),
                EdgeHardness = 0.5f,
                Lifetime = 0.13f,
                LifetimeRandomness = 0.3f,
                EmissionRate = 0,
                SortOrder = 8,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, emissive: 3f), Count: 6),

            // Sparks thrown off the target.
            new BurstLayer(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                ShapeRadius = 0.15f,
                Speed = new FloatCurve(7f, new FloatCurve.Key(0.3f, 1.5f), 0.3f),
                SpeedRandomness = 3f,
                WorldAcceleration = new Vector3(0f, -6f, 0f),
                Size = new Vector2Curve(new Vector2(0.06f, 0.06f), new Vector2(0.02f, 0.02f)),
                SizeScaleRandomness = 0.5f,
                Color = new ColorCurve(BoltCore, new ColorCurve.Key(0.4f, BoltGlow), WithAlpha(BoltGlow, 0)),
                EdgeHardness = 0.5f,
                Lifetime = 0.35f,
                LifetimeRandomness = 0.2f,
                EmissionRate = 0,
                SortOrder = 6,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, emissive: 3f), Count: 14),
        ],
    };
}

using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Vfx;

namespace Study2.Game.Spells;

/// <summary>
/// Authored spell effects, as data. A new spell of the same family is a new definition, not new
/// code: vary scale (power), speed/timing and silhouette so each reads as a distinct ability.
/// </summary>
public static class SpellDefinitions
{
    // Flame band colours (same as the fireball flame shader's bands): red, orange, yellow, pale.
    private static readonly HeatPalette FirePalette = new(
        new Color(242, 67, 36), new Color(255, 131, 62), new Color(255, 203, 93), new Color(255, 255, 129));

    private static readonly HeatPalette FlashPalette = new(
        new Color(255, 203, 93), new Color(255, 255, 129), new Color(255, 250, 225), new Color(255, 255, 255));

    /// <summary>
    /// Big fireball: eased flight, large banded head, thin delicate smoke ribbon, and a spherical
    /// ("D&D") impact that blossoms outward, then rolls up into smoke.
    /// </summary>
    public static ProjectileDefinition Fireball()
    {
        const float NearlyFullSphere = 5.0f; // ±143° from up: no puffs driven straight into the ground

        return new ProjectileDefinition
        {
            Name = "Fireball",
            FlightTime = 0.5f,
            EaseExponent = 1.6f,
            Flame = new FlameSettings { Scale = new Vector2(2.0f, 3.5f) },
            Trail =
            [
                new TrailEmitter(TrailSmoke(), EmissionRate: 400f, OffsetBehindHead: 0.75f),
                new TrailEmitter(TrailSparks(), EmissionRate: 240f, OffsetBehindHead: 1.2f / 3.5f),
            ],
            Impact =
            [
                // Core: banded puffs fly outward in every direction, halt, cool from the inside out, erode.
                new BurstLayer(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Up,
                    Spread = NearlyFullSphere,
                    Speed = new FloatCurve(16f, new FloatCurve.Key(0.3f, 2.5f), 0.3f), // flies outward, then halts
                    SpeedRandomness = 3f,                      // similar speeds: reads as a round ball
                    Drag = 7f,
                    WorldAcceleration = new Vector3(0f, 1.5f, 0f),
                    Size = new Vector2Curve(                   // born small: grows by puffs travelling out, not swelling
                        new Vector2(0.35f, 0.35f),
                        new Vector2Curve.Key(0.3f, new Vector2(1.3f, 1.3f)),
                        new Vector2(2.2f, 2.2f)),
                    SizeRandomness = new Vector2(0.8f, 0.8f),
                    RotationRandomness = MathHelper.Pi,
                    Color = new Color(255, 255, 255, 255),     // opaque; RGB comes from the heat bands
                    EdgeHardness = 0.95f,
                    SingleLayer = true,
                    NoiseStrength = 0.8f,
                    NoiseScale = 2.0f,
                    Erosion = new FloatCurve(0.05f, new FloatCurve.Key(0.5f, 0.15f), 0.9f),
                    HeatBands = true,
                    HeatPalette = FirePalette,
                    Heat = new FloatCurve(1.8f, new FloatCurve.Key(0.25f, 1.0f), 0.15f), // opens pale yellow, cools to red
                    Lifetime = 0.55f,
                    LifetimeRandomness = 0.25f,
                    EmissionRate = 0,
                    SortOrder = 2,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }, Count: 26, BurstAim.Up, InheritsVelocity: false),

                // Sparks: thin streaks in every direction, arcing under gravity.
                new BurstLayer(ImpactSparks(spread: NearlyFullSphere, inheritance: 0f, speedScale: 1f, sizeScale: 1f),
                    Count: 55, BurstAim.Up, InheritsVelocity: false),

                // Smoke: trail language, upper hemisphere (hot smoke rolls up and out), erodes to wisps.
                new BurstLayer(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Up,
                    Spread = MathHelper.Pi,
                    Speed = new FloatCurve(2.5f, new FloatCurve.Key(0.3f, 0.6f), 0.2f),
                    SpeedRandomness = 1f,
                    Drag = 7f,
                    WorldAcceleration = new Vector3(0f, 2f, 0f),
                    TurbulenceStrength = 10f,
                    TurbulenceFrequency = 0.4f,
                    TurbulenceScrollSpeed = 0.5f,
                    Size = new Vector2Curve(
                        new Vector2(0.5f, 0.5f),
                        new Vector2Curve.Key(0.25f, new Vector2(2.6f, 2.6f)),
                        new Vector2(3.9f, 3.9f)),
                    SizeRandomness = new Vector2(0.65f, 0.65f),
                    RotationRandomness = MathHelper.Pi,
                    Color = new ColorCurve(
                        new Color(84, 66, 62, 150),
                        new ColorCurve.Key(0.15f, new Color(58, 60, 74, 150)),
                        new ColorCurve.Key(0.55f, new Color(62, 66, 82, 140)),
                        new Color(66, 70, 86, 0)),
                    EdgeHardness = 0.95f,
                    SingleLayer = true,
                    NoiseStrength = 0.8f,
                    NoiseScale = 2.5f,
                    Erosion = new FloatCurve(0.08f, new FloatCurve.Key(0.3f, 0.15f), new FloatCurve.Key(0.6f, 0.35f), 0.8f),
                    Lifetime = 1.8f,
                    LifetimeRandomness = 0.5f,
                    EmissionRate = 0,
                    SortOrder = 0,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }, Count: 14, BurstAim.Up, InheritsVelocity: false),

                new BurstLayer(Embers(sizeScale: 1f), Count: 16, BurstAim.Up, InheritsVelocity: false),

                // Flash: round, 3 frames, on top.
                new BurstLayer(Flash(new Vector2(3.0f, 3.0f), new Vector2(3.6f, 3.6f), ParticleOrientationMode.CameraFacing),
                    Count: 1, BurstAim.Up, InheritsVelocity: false),
            ],
        };
    }

    // ---------------------------------------------------------------- shared layers

    /// <summary>Thin, delicate smoke ribbon: single layer, erodes to wisps, fades.</summary>
    private static ParticleEmitter TrailSmoke() => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Backward,
        Spread = 1.1f,
        Speed = new FloatCurve(1.2f, new FloatCurve.Key(0.3f, 0.5f), 0.3f), // gentle outward push: young puffs stay together
        SpeedRandomness = 1f,
        VelocityInheritanceFactor = 0.3f,
        Drag = 8f,
        WorldAcceleration = new Vector3(0f, 1.5f, 0f),
        TurbulenceStrength = 15f,
        TurbulenceFrequency = 0.4f,
        TurbulenceScrollSpeed = 0.5f,
        Size = new Vector2Curve(
            new Vector2(0.16f, 0.16f),
            new Vector2Curve.Key(0.11f, new Vector2(0.48f, 0.48f)),
            new Vector2Curve.Key(0.45f, new Vector2(1.2f, 1.2f)),
            new Vector2(1.85f, 1.85f)),
        SizeRandomness = new Vector2(0.24f, 0.24f),
        RotationRandomness = MathHelper.Pi,
        Color = new ColorCurve(
            new Color(84, 66, 62, 150),
            new ColorCurve.Key(0.12f, new Color(58, 60, 74, 150)),
            new ColorCurve.Key(0.5f, new Color(62, 66, 82, 140)),
            new Color(66, 70, 86, 0)),
        EdgeHardness = 0.95f,
        SingleLayer = true,
        NoiseStrength = 0.8f,
        NoiseScale = 2.5f,
        Erosion = new FloatCurve(0.04f, new FloatCurve.Key(0.25f, 0.10f), new FloatCurve.Key(0.55f, 0.35f), 0.8f),
        Lifetime = 1.6f,
        LifetimeRandomness = 0.4f,
        EmissionRate = 0,
        OrientationMode = ParticleOrientationMode.CameraFacing,
    };

    /// <summary>Trail sparks: bright at birth, front-loaded, short-lived streaks.</summary>
    private static ParticleEmitter TrailSparks() => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Backward,
        Spread = 1.2f,
        Speed = new FloatCurve(9f, 2f),
        SpeedRandomness = 4f,
        VelocityInheritanceFactor = 0.45f,
        Drag = 6f,
        Size = new Vector2Curve(
            new Vector2(0.32f, 0.09f),
            new Vector2Curve.Key(0.6f, new Vector2(0.24f, 0.06f)),
            new Vector2(0.14f, 0.02f)),
        SizeRandomness = new Vector2(0.08f, 0.02f),
        Color = new ColorCurve(
            new Color(255, 250, 230, 255),
            new ColorCurve.Key(0.4f, new Color(255, 220, 120, 255)),
            new ColorCurve.Key(0.8f, new Color(255, 140, 60, 255)),
            new Color(255, 90, 40, 0)),
        ColorRandomness = new Color(0, 15, 10, 0),
        EdgeHardness = 0.85f,
        Lifetime = 0.25f,
        LifetimeRandomness = 0.2f,
        EmissionRate = 0,
        SortOrder = 3,
        OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
    };

    private static ParticleEmitter ImpactSparks(float spread, float inheritance, float speedScale, float sizeScale) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = spread,
        Speed = new FloatCurve(23f * speedScale, 4.5f * speedScale),
        SpeedRandomness = 9f * speedScale,
        VelocityInheritanceFactor = inheritance,
        Drag = 6f,
        WorldAcceleration = new Vector3(0f, -10f, 0f),
        Size = new Vector2Curve(new Vector2(0.35f, 0.05f) * sizeScale, new Vector2(0.15f, 0.02f) * sizeScale),
        SizeRandomness = new Vector2(0.1f, 0.01f) * sizeScale,
        Color = new ColorCurve(
            new Color(255, 250, 220, 255),
            new ColorCurve.Key(0.5f, new Color(255, 200, 90, 255)),
            new Color(255, 110, 50, 0)),
        EdgeHardness = 0.85f,
        Lifetime = 0.4f,
        LifetimeRandomness = 0.15f,
        EmissionRate = 0,
        SortOrder = 3,
        OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
    };

    private static ParticleEmitter Embers(float sizeScale) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 2.8f,
        Speed = new FloatCurve(4f, 0.5f),
        SpeedRandomness = 2f,
        Drag = 3f,
        WorldAcceleration = new Vector3(0f, 1.5f, 0f),
        TurbulenceStrength = 8f,
        TurbulenceFrequency = 0.6f,
        TurbulenceScrollSpeed = 0.5f,
        Size = new Vector2Curve(new Vector2(0.09f, 0.09f) * sizeScale, new Vector2(0.05f, 0.05f) * sizeScale),
        SizeRandomness = new Vector2(0.03f, 0.03f) * sizeScale,
        Color = new ColorCurve(
            new Color(255, 220, 120, 255),
            new ColorCurve.Key(0.5f, new Color(255, 140, 60, 255)),
            new Color(230, 80, 40, 0)),
        EdgeHardness = 0.8f,
        Lifetime = 1.1f,
        LifetimeRandomness = 0.5f,
        EmissionRate = 0,
        SortOrder = 1,
        OrientationMode = ParticleOrientationMode.CameraFacing,
    };

    /// <summary>Opaque, spiky, heat-banded flash for ~3 frames, drawn on top.</summary>
    private static ParticleEmitter Flash(Vector2 startSize, Vector2 endSize, ParticleOrientationMode orientation) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 0f,
        Speed = 0f,
        Size = new Vector2Curve(startSize, endSize),
        Color = new Color(255, 255, 255, 255),
        EdgeHardness = 0.95f,
        NoiseStrength = 0.9f,
        NoiseScale = 3f,
        Erosion = new FloatCurve(0.02f, 0.25f),
        HeatBands = true,
        HeatPalette = FlashPalette,
        Heat = new FloatCurve(1.6f, 1.0f),
        Lifetime = 0.05f,
        EmissionRate = 0,
        SortOrder = 4,
        OrientationMode = orientation,
    };
}

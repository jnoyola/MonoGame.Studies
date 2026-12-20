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

    // Both fireballs light what they pass, then flash at the impact: a brief light of about 2-3x the
    // explosion's radius, fading as the fire core cools.
    private static readonly EffectLightDefinition FireballFlightLight = new()
    {
        Color = new Vector3(1.0f, 0.42f, 0.12f) * 1.4f,
        Radius = 6f,
        Flicker = 0.15f,
        FlickerFrequency = 12f,
    };
    private static readonly EffectLightDefinition FireballImpactLight = new()
    {
        Color = new Vector3(1.0f, 0.45f, 0.15f) * 2.6f,
        Radius = 9f,
        Lifetime = 0.7f,
        Intensity = new FloatCurve(1f, new FloatCurve.Key(0.15f, 0.7f), new FloatCurve.Key(0.5f, 0.2f), 0f),
    };

    /// <summary>
    /// The scorch a fireball leaves: soot burnt into the ground below the blast, glowing at first where
    /// it burnt hottest, then cooling into the centre (the glow erodes inward faster than the soot) and
    /// fading from its ragged edge in. Projected down from the blast point, which is above the ground.
    /// Cf. scorch decals spawned by explosions, the case Niagara's decal renderer and Unity VFX Graph's
    /// Output Decal are built for; the glow is decal emission (Godot Decal emission, Unreal decal emissive).
    /// </summary>
    private static DecalLayer Scorch(string mask, float size, float edgeHardness, Color soot, float maskDensity, float glow, float glowSoftness) => new()
    {
        Mask = mask,
        Size = new Vector2(size, size),
        Depth = 3f,                                           // reaches the ground from a blast up to ~1.5 u above it
        Color = new ColorCurve(new Color(soot, (byte)225), new ColorCurve.Key(0.75f, new Color(soot, (byte)210)), new Color(soot, (byte)0)),
        // Spreads out from the centre with the blast (~0.35 s; the mask is brightest at the centre, so the
        // streaks and splatter arrive last), holds to ~2.1 s, then fades from its ragged edge in, gone as
        // the next fireball lands (3 s cycle).
        Erosion = new FloatCurve(1f, new FloatCurve.Key(0.125f, 0.03f), new FloatCurve.Key(0.75f, 0.08f), 1f),
        EdgeHardness = edgeHardness,
        MaskDensity = maskDensity,
        EmissionColor = new Vector3(1.0f, 0.32f, 0.07f) * 3f,  // blooms: still hot
        // Still glowing as the blast clears (~1 s), cooled to dark soot by ~1.5 s.
        Emission = new FloatCurve(1f, new FloatCurve.Key(0.3f, 0.6f), new FloatCurve.Key(0.52f, 0f), 0f),
        // The glowing part: the mask above 1 - glow, shrinking into the centre as it cools.
        GlowSoftness = glowSoftness,
        GlowErosion = new FloatCurve(1f - glow, new FloatCurve.Key(0.35f, 1f - 0.55f * glow), 0.95f),
        Lifetime = 2.8f,
    };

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
            FlightLight = FireballFlightLight,
            ImpactLight = FireballImpactLight,
            ImpactDecals = [Scorch("Masks/toon_scorch_mask", size: 5.2f, edgeHardness: 0.95f, soot: new Color(46, 30, 26), maskDensity: 0f, glow: 0.4f, glowSoftness: 0.3f)],   // toon: a flat, hard-edged starburst
            Trail =
            [
                new TrailEmitter(TrailSmokeRibbon(), EmissionRate: 1f, OffsetBehindHead: 0.75f),   // a ribbon: the rate only switches it on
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

    /// <summary>
    /// The fireball as burning matter: the same flight and blossom motion as <see cref="Fireball"/>, but
    /// nothing is painted on. The head, sparks and flash are HDR light that blooms, and the explosion is
    /// one set of burning puffs that cool into their own lit smoke (<see cref="ParticleEmitter.Incandescence"/>),
    /// instead of a fire layer cross-fading with a separate smoke layer.
    /// </summary>
    public static ProjectileDefinition FireballPyro()
    {
        const float NearlyFullSphere = 5.0f;

        return new ProjectileDefinition
        {
            Name = "Fireball (incandescent)",
            FlightTime = 0.5f,
            EaseExponent = 1.6f,
            Flame = null,                                      // the head is light, built from emissive particles
            FlightLight = FireballFlightLight,
            ImpactLight = FireballImpactLight,
            ImpactDecals = [Scorch("Masks/scorch_mask", size: 5.4f, edgeHardness: 0.75f, soot: new Color(22, 17, 15), maskDensity: 0.6f, glow: 0.75f, glowSoftness: 0.25f)],   // burning matter: mottled char, soot streaks, splatter
            Trail =
            [
                new TrailEmitter(SoftTrailSmokeRibbon(), EmissionRate: 1f, OffsetBehindHead: 1.2f),   // a ribbon: the rate only switches it on
                new TrailEmitter(TrailSparks() with { Emissive = 2f }, EmissionRate: 240f, OffsetBehindHead: 0.5f),
                // Head: a soft orange glow left behind in a short, fading comet, around a white-hot core.
                new TrailEmitter(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Backward,
                    Spread = 0.4f,
                    Speed = 0.5f,
                    Size = new Vector2Curve(new Vector2(1.2f, 1.2f), new Vector2(0.45f, 0.45f)),
                    SizeRandomness = new Vector2(0.15f, 0.15f),
                    RotationRandomness = MathHelper.TwoPi,
                    Color = new ColorCurve(
                        new Color(255, 150, 60, 255),
                        new ColorCurve.Key(0.4f, new Color(255, 100, 35, 170)),
                        new Color(220, 60, 20, 0)),
                    EdgeHardness = 0.15f,
                    NoiseStrength = 0.3f,
                    NoiseScale = 2.5f,
                    Emissive = 1.3f,
                    Lifetime = 0.07f,                          // a short comet; a real trail is a ribbon (stage 2.3)
                    LifetimeRandomness = 0.02f,
                    EmissionRate = 0,
                    SortOrder = 3,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }, EmissionRate: 360f, OffsetBehindHead: 0f),
                new TrailEmitter(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Backward,
                    Spread = 0f,
                    Speed = 0f,
                    Size = new Vector2Curve(new Vector2(0.6f, 0.6f), new Vector2(0.3f, 0.3f)),
                    Color = new ColorCurve(new Color(255, 240, 200, 255), new Color(255, 200, 120, 0)),
                    EdgeHardness = 0.3f,
                    Emissive = 2.5f,
                    Lifetime = 0.05f,
                    EmissionRate = 0,
                    SortOrder = 4,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }, EmissionRate: 300f, OffsetBehindHead: 0f),
            ],
            Impact =
            [
                // Burning puffs: the toon fireball's blossom-and-halt motion,
                // then they rise, swell and drift as smoke. Temperature falls fast: fire for ~0.3 s, the
                // rims cooling first, then the same puffs are lit smoke for the rest of their life.
                new BurstLayer(PyroStyle.SoftSmoke(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Up,
                    Spread = NearlyFullSphere,
                    Speed = new FloatCurve(16f, new FloatCurve.Key(0.08f, 1.0f), 0.2f), // flies outward, halts, then drifts
                    SpeedRandomness = 3f,
                    Drag = 7f,
                    WorldAcceleration = new Vector3(0f, 2.2f, 0f),
                    TurbulenceStrength = 8f,
                    TurbulenceFrequency = 0.4f,
                    TurbulenceScrollSpeed = 0.5f,
                    Size = new Vector2Curve(
                        new Vector2(0.9f, 0.9f),               // born overlapping and swell more than they travel: one mass
                        new Vector2Curve.Key(0.08f, new Vector2(2.3f, 2.3f)),
                        new Vector2Curve.Key(0.35f, new Vector2(3.4f, 3.4f)),
                        new Vector2(4.6f, 4.6f)),
                    SizeRandomness = new Vector2(0.8f, 0.8f),
                    RotationSpeedRandomness = 0.8f,            // slow roll: the cloud churns rather than sitting still
                    Color = new ColorCurve(                    // smoke albedo and density; the fire is the glow on top
                        new Color(PyroStyle.Soot, (byte)225),
                        new ColorCurve.Key(0.25f, new Color(PyroStyle.Soot, (byte)180)),
                        new ColorCurve.Key(0.6f, new Color(PyroStyle.Smoke, (byte)115)),
                        new Color(PyroStyle.ThinSmoke, (byte)0)),
                    Lifetime = 2.2f,
                    LifetimeRandomness = 0.5f,
                    EmissionRate = 0,
                    SortOrder = 1,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }) with
                {
                    // Peak HDR ~1.8 at birth: hotter clipped the whole ball to flat white/yellow; this keeps
                    // the white-hot centre to the bloom and shows the orange-to-red gradient.
                    Incandescence = 1.4f,
                    HeatPalette = PyroStyle.Palette,
                    Heat = new FloatCurve(1.05f, new FloatCurve.Key(0.1f, 0.6f), new FloatCurve.Key(0.25f, 0.08f), 0f),
                    EdgeHardness = 0.3f,                       // softer and more broken than the dust: no round puff outlines
                    NoiseStrength = 0.65f,
                    VolumeNormalRadius = 3f,
                    VolumeNormalAmount = 0.7f,                 // shade the cloud as one mass
                    MaskBump = PyroStyle.SmokeBump,
                }, Count: 30, BurstAim.Up, InheritsVelocity: false),

                new BurstLayer(ImpactSparks(spread: NearlyFullSphere, inheritance: 0f, speedScale: 1f, sizeScale: 1f) with { Emissive = 2f },
                    Count: 55, BurstAim.Up, InheritsVelocity: false),

                new BurstLayer(Embers(sizeScale: 1f) with { Emissive = 2f, SortOrder = 2 }, Count: 16, BurstAim.Up, InheritsVelocity: false),

                // Flash: HDR light, not a painted disc; the bloom makes the white-hot centre.
                new BurstLayer(new ParticleEmitter
                {
                    Position = Vector3.Zero,
                    Direction = Vector3.Up,
                    Spread = 0f,
                    Speed = 0f,
                    Size = new Vector2Curve(new Vector2(2.0f, 2.0f), new Vector2(2.8f, 2.8f)),
                    Color = new ColorCurve(new Color(255, 205, 130, 255), new Color(255, 130, 50, 0)), // warm: fire, not a white disc
                    EdgeHardness = 0.25f,
                    NoiseStrength = 0.4f,
                    NoiseScale = 3f,
                    Emissive = 1.8f,
                    Lifetime = 0.08f,
                    EmissionRate = 0,
                    SortOrder = 4,
                    OrientationMode = ParticleOrientationMode.CameraFacing,
                }, Count: 1, BurstAim.Up, InheritsVelocity: false),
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

    /// <summary>
    /// The toon trail smoke as one ribbon instead of a stream of puffs: the same colour, growth, erosion and
    /// hard single-layer edge, the noise pinned along its length so it breaks into the same toon lumps. Its
    /// points take no outward push (random sideways speed would kink the band); they keep the drag, rise
    /// and turbulence, so the band drifts and sways as the smoke did, and the puffs' random sizes, so its
    /// width swells and narrows along it into the same lumpy outline.
    /// </summary>
    private static ParticleEmitter TrailSmokeRibbon() => TrailSmoke() with
    {
        // Gentler and broader than the puffs' turbulence: a ribbon's neighbouring points must move together,
        // or one overtakes the next and the band folds over itself (a dark, twisted sliver).
        TurbulenceStrength = 6f,
        TurbulenceFrequency = 0.25f,
        Spread = 0f,
        Speed = 0f,
        SpeedRandomness = 0f,
        RotationRandomness = 0f,
        LifetimeRandomness = 0f,
        SizeScaleRandomness = 0.7f,   // each point's width ±35%: the band swells and narrows like a row of puffs
        Ribbon = new RibbonSettings
        {
            Strips = 2,              // one in flight, one fading
            PointsPerStrip = 72,     // the ~24 u flight, a point every 0.4 u
            PointSpacing = 0.4f,
            Subdivisions = 3,
            UVMode = RibbonUVMode.TileByDistance,
            TileLength = 1f,
        },
    };

    /// <summary>The toon trail smoke's motion, in the soft lit gas language.</summary>
    private static ParticleEmitter SoftTrailSmoke() => PyroStyle.SoftSmoke(new()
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
        Color = PyroStyle.SmokeColor(peakAlpha: 85),     // ~400/s overlap: modest per-puff alpha or the ribbon turns into a dark tube
        Lifetime = 1.6f,
        LifetimeRandomness = 0.4f,
        EmissionRate = 0,
        OrientationMode = ParticleOrientationMode.CameraFacing,
    }) with { VolumeNormalAmount = 0f };       // the emitter rides the head, so no shared volume: each puff self-shades

    /// <summary>
    /// The incandescent trail smoke as one ribbon: the same lit soft gas as a soft band broken by noise,
    /// each point's width varied as the puffs' sizes were. One layer instead of overlapping
    /// puffs, so its opacity is about what the overlap built (puffs of 85 alpha, several deep).
    /// </summary>
    private static ParticleEmitter SoftTrailSmokeRibbon() => SoftTrailSmoke() with
    {
        // Gentler and broader than the puffs' turbulence: a ribbon's neighbouring points must move together,
        // or one overtakes the next and the band folds over itself (a dark, twisted sliver).
        TurbulenceStrength = 6f,
        TurbulenceFrequency = 0.25f,
        Spread = 0f,
        Speed = 0f,
        SpeedRandomness = 0f,
        RotationRandomness = 0f,
        LifetimeRandomness = 0f,
        // ~1.4x the puffs' size: overlapping puffs spread wider than one, a soft band shows its dense middle.
        Size = new Vector2Curve(
            new Vector2(0.22f, 0.22f),
            new Vector2Curve.Key(0.11f, new Vector2(0.67f, 0.67f)),
            new Vector2Curve.Key(0.45f, new Vector2(1.7f, 1.7f)),
            new Vector2(2.6f, 2.6f)),
        SizeScaleRandomness = 1.0f,     // ±50%: the puffs' lumpy outline
        NoiseStrength = 0.85f,          // the puffs' cottony breakup, which one smooth band lacks
        NoiseScale = 4.5f,
        Color = PyroStyle.SmokeColor(peakAlpha: 170),
        // No mask: the puff mask's empty margins would gap the band; the plain soft band, broken by the
        // noise pinned along it, stays continuous.
        TextureAsset = null,
        TextureVariants = 1,
        MaskBump = 0f,
        Ribbon = new RibbonSettings
        {
            Strips = 2,
            PointsPerStrip = 72,
            PointSpacing = 0.4f,
            Subdivisions = 3,
            UVMode = RibbonUVMode.TileByDistance,
            TileLength = 1f,
        },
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

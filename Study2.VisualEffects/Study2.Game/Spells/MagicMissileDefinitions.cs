using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Vfx;

namespace Study2.Game.Spells;

/// <summary>
/// Magic Missile: a volley of thin, bright threads that hunt for their targets, each drawing a ribbon
/// along its wandering path.
/// </summary>
public static class MagicMissileDefinitions
{
    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    /// <summary>Energy, not matter: unlit and additive at this HDR intensity (blooms above 1).</summary>
    private static ParticleEmitter Light(ParticleEmitter e, float emissive)
    {
        e.Emissive = emissive;
        e.HeatBands = false;
        e.Lit = false;
        return e;
    }

    /// <summary>
    /// Magic Missile's colours: a near-white core at the heads and hits, the colour of the threads, and
    /// the deep colour they cool to as they fray.
    /// </summary>
    public sealed record SeekerPalette(Color Core, Color Thread, Color Deep)
    {
        public static readonly SeekerPalette Blue = new(new Color(225, 240, 255), new Color(70, 150, 255), new Color(40, 70, 230));
        public static readonly SeekerPalette Violet = new(new Color(245, 225, 255), new Color(180, 90, 255), new Color(110, 40, 220));
        public static readonly SeekerPalette Teal = new(new Color(220, 255, 250), new Color(40, 220, 210), new Color(20, 120, 190));
        public static readonly SeekerPalette Gold = new(new Color(255, 248, 215), new Color(255, 180, 50), new Color(220, 80, 20));
        public static readonly SeekerPalette Green = new(new Color(230, 255, 220), new Color(90, 240, 110), new Color(30, 150, 70));
        public static readonly SeekerPalette PaleBlue = new(new Color(235, 245, 255), new Color(150, 190, 235), new Color(80, 110, 170));
        public static readonly SeekerPalette Magenta = new(new Color(255, 225, 250), new Color(200, 60, 170), new Color(110, 25, 100));
        public static readonly SeekerPalette DeepRed = new(new Color(255, 220, 205), new Color(170, 25, 35), new Color(80, 10, 18));
    }

    /// <summary>
    /// Magic Missile: a swarm of thin, bright threads loosed one by one that hunt for their targets, each
    /// wandering its own way (banking, circling, doubling back) until homing wins and it strikes; shared
    /// among several targets in turn. Every thread they draw hangs in the air until the last one lands;
    /// then all of them fray apart and fade together.
    /// </summary>
    public static VolleyDefinition MagicMissile(SeekerPalette? palette = null) => new()
    {
        Name = "Magic Missile",
        Count = 5,
        Interval = 0.25f,                  // loosed one by one, in fan order; each lands when it catches its target
        FanArc = MathHelper.Pi,
        TargetOrder = VolleyTargetOrder.RoundRobin,   // every target struck early: ABCAB
        Projectile = Seeker(palette ?? SeekerPalette.PaleBlue),
    };

    private static ProjectileDefinition Seeker(SeekerPalette palette) => new()
    {
        Name = "Magic Missile seeker",
        FlightTime = 1.1f,
        EaseExponent = 1f,                       // steady speed: every dart flies equally fast, however far it wanders
        Seek = new SeekingPath
        {
            LaunchAngle = MathHelper.ToRadians(40f),
            Speed = 28f,
            TurnRate = 36f,                       // circles of ~1.5 u at full wander
            TurnFrequency = 2.5f,
            VerticalWander = 0.25f,               // weaves mostly side to side, close to level
            HomingStart = 0.3f,
            HomingBase = 0.55f,                    // a leash: roams a few units around the way to the target
            HomingRate = 12f,
            HomingCloseRange = 4f,
            WanderPersistence = 0.25f,            // still weaving a little as it strikes
            MaxHeight = 3f,
        },
        HoldTrailsAfterImpact = true,            // the volley lets every thread go at once
        Flame = null,
        ImpactLight = new EffectLightDefinition
        {
            Color = palette.Thread.ToVector3() * 2f,
            Radius = 3.5f,
            Lifetime = 0.25f,
            Intensity = new FloatCurve(1f, 0f),
        },
        Trail =
        [
            // The thread: a thin bright line that hangs, drifting on the air, for the whole volley, then
            // frays apart (erosion noise pinned along its length, so it breaks into pieces) and fades.
            new TrailEmitter(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Backward,
                Spread = 0f,
                Speed = 0f,
                Drag = 2f,
                TurbulenceStrength = 0.4f,             // barely drifts: the threads hang fixed in space
                TurbulenceFrequency = 0.6f,
                TurbulenceScrollSpeed = 0.5f,
                Size = new Vector2Curve(new Vector2(0.11f, 0.11f), new Vector2(0.06f, 0.06f)),
                // Over the fade, after the volley lets go: cools to the deep colour as it frays.
                Color = new ColorCurve(palette.Thread, new ColorCurve.Key(0.3f, palette.Thread), WithAlpha(palette.Deep, 0)),
                EdgeHardness = 0.4f,
                NoiseStrength = 0.8f,
                NoiseScale = 1f,
                Erosion = new FloatCurve(0f, new FloatCurve.Key(0.3f, 0.1f), 0.85f),
                Lifetime = 0.6f,
                EmissionRate = 0,
                SortOrder = 1,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Ribbon = new RibbonSettings
                {
                    Strips = 2,              // one in flight, one still fraying
                    PointsPerStrip = 320,    // a whole wandering flight (up to ~45 u), a point every 0.15 u
                    PointSpacing = 0.15f,
                    Subdivisions = 2,
                    UVMode = RibbonUVMode.TileByDistance,
                    TileLength = 1.2f,
                    FadeTogether = true,
                    // Tied at both ends (the shared launch point, and the target once it lands): only
                    // the middle drifts.
                    MotionAlongStrip = new FloatCurve(0f, new FloatCurve.Key(0.15f, 1f), new FloatCurve.Key(0.85f, 1f), 0f),
                },
            } with { EmissiveOpacity = 0.8f }, emissive: 1f), EmissionRate: 1f, OffsetBehindHead: 0f),   // a ribbon: the rate only switches it on; covers the ground behind so its colour reads

            // Head: a small white-hot point.
            new TrailEmitter(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Backward,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(0.22f, 0.22f), new Vector2(0.08f, 0.08f)),
                Color = new ColorCurve(palette.Core, WithAlpha(palette.Thread, 0)),
                EdgeHardness = 0.2f,
                Lifetime = 0.04f,
                EmissionRate = 0,
                SortOrder = 3,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, emissive: 3f), EmissionRate: 300f, OffsetBehindHead: 0f),
        ],
        Impact =
        [
            new BurstLayer(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(0.5f, 0.5f), new Vector2(1.4f, 1.4f)),
                Color = new ColorCurve(palette.Core, new ColorCurve.Key(0.3f, palette.Thread), WithAlpha(palette.Deep, 0)),
                EdgeHardness = 0.1f,
                Lifetime = 0.14f,
                EmissionRate = 0,
                SortOrder = 7,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, emissive: 3f), Count: 1),

            new BurstLayer(Light(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 2.6f,
                Speed = new FloatCurve(6f, new FloatCurve.Key(0.3f, 1.5f), 0.3f),
                SpeedRandomness = 2f,
                Size = new Vector2Curve(new Vector2(0.06f, 0.06f), new Vector2(0.02f, 0.02f)),
                SizeScaleRandomness = 0.5f,
                Color = new ColorCurve(palette.Core, new ColorCurve.Key(0.35f, palette.Thread), WithAlpha(palette.Deep, 0)),
                EdgeHardness = 0.5f,
                Lifetime = 0.3f,
                LifetimeRandomness = 0.15f,
                EmissionRate = 0,
                SortOrder = 6,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, emissive: 3f), Count: 8, Aim: BurstAim.Forward),
        ],
    };
}

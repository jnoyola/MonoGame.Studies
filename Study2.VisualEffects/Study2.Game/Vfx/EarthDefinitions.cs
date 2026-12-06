using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// Earth effects. Solids are faceted, lit mesh particles; gases are soft, lit sprites (the split of
/// stylized low-poly games, and of lit mesh debris plus lit dust flipbooks in Unity and Unreal).
/// </summary>
public static class EarthDefinitions
{
    // Airborne layers start a little above the trigger point (the ground).
    private static readonly Vector3 Lift = new(0f, 0.25f, 0f);

    // Albedos for lit matter (desaturated; the scene light supplies warmth and shadow).
    private static readonly Color DustAlbedo = new(214, 200, 176);   // lighter and warmer than the stone, so puffs never read as rocks
    private static readonly Color StoneAlbedo = new(136, 126, 116);

    private const float DustEdge = SoftGas.DustEdge;

    // Beats (s): first jolt at 0, second jolt, eruption.
    public const float SlamJolt2 = 0.2f;
    public const float SlamErupt = 0.42f;
    private const float SlamCrackLife = SlamErupt + 2.4f;   // every crack stage ends at the same moment

    /// <summary>
    /// Earth Slam: a heavy ground impact with no magic, told in three beats. Two jolts break the ground
    /// up first (the crack opens in steps, dust spurts from it, pebbles hop, slabs heave): anticipation
    /// for the eruption. Then a dust shock rolls out from the crack's edge along the ground, slabs and
    /// rocks are thrown up and bounce, and dust settles around the perimeter. The plume stays thin so
    /// the crack remains the clear centre the dust frames. Weight comes from the rocks: a steep, high
    /// launch under strong gravity (a hang, then a fast drop), slow tumbling and a short dead landing.
    /// Cf. ground-slam abilities in action games (Diablo's Seismic Slam and Earthquake, Overwatch's
    /// Earthshatter), and the anticipation and timing principles of Thomas and Johnston, "The Illusion
    /// of Life" (1981).
    /// </summary>
    public static BurstEffectDefinition EarthSlam() => new()
    {
        Name = "Earth Slam",
        Bounds = new BoundingBox(new Vector3(-4f, 0f, -4f), new Vector3(4f, 4.5f, 4f)),
        // The crack is a decal on whatever it lands on. It opens in three steps: three copies of one mask,
        // each revealed further by gradient-mask erosion (1 = hidden; 0.7 shows the inner
        // ~35%, 0.45 ~65%, 0.1 all of it), all ending together, so it reads as one crack tearing outward.
        Decals =
        [
            CrackStage(extent: 0.70f, delay: 0f, growTime: 0.04f),
            CrackStage(extent: 0.45f, delay: SlamJolt2, growTime: 0.04f),
            CrackStage(extent: 0.10f, delay: SlamErupt, growTime: 0.15f),
        ],
        Layers =
        [
            ..Jolt(radius: 0.7f, delay: 0f, strength: 0.8f, dust: 7, pebbles: 6),
            ..Jolt(radius: 1.25f, delay: SlamJolt2, strength: 1.0f, dust: 10, pebbles: 9),

            // Heave: slabs of ground push up and tilt at the second jolt, then are thrown by the
            // eruption (they vanish under its contact pop; the thrown slabs below replace them).
            new BurstLayer(Stone(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = StoneAlbedo,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = 0.3f,
                ShapeRing = true,
                ShapeRadius = 1.0f,
                Speed = new FloatCurve(2.2f, new FloatCurve.Key(0.35f, 0f), 0f),
                Size = new Vector2Curve(new Vector2(0.75f, 0.2f), new Vector2Curve.Key(0.9f, new Vector2(0.75f, 0.2f)), Vector2.Zero),
                SizeScaleRandomness = 0.5f,
                RotationRandomness = 0.5f,          // a slight tilt about a random axis
                RotationSpeedRandomness = 1.5f,
                Lifetime = SlamErupt - SlamJolt2,
                SortOrder = 4,
            }), Count: 7, Delay: SlamJolt2, Offset: new Vector3(0f, -0.06f, 0f)),

            // ---- eruption ----

            // Contact pop: a flattened pale burst on the eruption frame, gone in ~7 frames.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(2.2f, 0.8f), new Vector2(4.4f, 1.4f)),
                Lifetime = 0.12f,
                EmissionRate = 0,
                SortOrder = 5,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = new ColorCurve(WithAlpha(DustAlbedo, 235), WithAlpha(DustAlbedo, 0)),
            }, edgeHardness: 0.7f), Count: 1, Delay: SlamErupt, Offset: Lift),

            // Dust shock: one low, continuous wall of dust rolling out from the crack's edge. Many
            // overlapping, flattened puffs with nearly equal speeds keep a coherent front (scattered
            // speeds break it into separate puffs); it races out, then stalls and billows. Cf. the
            // base surge of a ground explosion.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                EmitFromConeEdge = true,            // horizontal, outward
                ShapeRing = true,
                ShapeRadius = 1.5f,
                Speed = new FloatCurve(11f, new FloatCurve.Key(0.16f, 2f), 0.2f),
                SpeedRandomness = 2.5f,
                Drag = 3f,
                WorldAcceleration = new Vector3(0f, 0.6f, 0f),
                TurbulenceStrength = 1.5f,
                TurbulenceFrequency = 0.4f,
                TurbulenceScrollSpeed = 0.3f,
                Size = new Vector2Curve(
                    new Vector2(0.9f, 0.6f),
                    new Vector2Curve.Key(0.25f, new Vector2(1.9f, 1.25f)),
                    new Vector2(2.6f, 1.8f)),
                SizeRandomness = new Vector2(0.3f, 0.2f),
                Lifetime = 1.3f,
                LifetimeRandomness = 0.4f,
                EmissionRate = 0,
                SortOrder = 1,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = FadeCurve(DustAlbedo, 215, 0.45f, 165),
            }, DustEdge), Count: 72, Delay: SlamErupt, Offset: new Vector3(0f, 0.35f, 0f)),

            // Ground sheet: a soft ring of dust on the ground under the wall, expanding with it, so the
            // shock reads as one band rather than a ring of separate puffs.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(3.2f, 3.2f), new Vector2Curve.Key(0.3f, new Vector2(7.5f, 7.5f)), new Vector2(9f, 9f)),
                Lifetime = 1.1f,
                EmissionRate = 0,
                SortOrder = -1,
                OrientationMode = ParticleOrientationMode.WorldAligned,
                Color = FadeCurve(DustAlbedo, 190, 0.35f, 120),
            }, DustEdge) with
            {
                TextureAsset = "Masks/shock_mask", TextureVariants = 0, MaskBump = 1.5f, SoftDistance = 0f,
                // Show only the ring band (mask > ~0.45), thinning as it fades; the mask's faint tail filled the centre.
                Erosion = new FloatCurve(0.45f, new FloatCurve.Key(0.5f, 0.55f), 0.9f),
            },
                Count: 1, Delay: SlamErupt, Offset: new Vector3(0f, 0.03f, 0f)),

            // Plume: brief and thin, so the crack stays readable.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0.8f,
                Speed = new FloatCurve(9f, new FloatCurve.Key(0.25f, 1.5f), 0.3f),
                SpeedRandomness = 6f,
                Drag = 3f,
                TurbulenceStrength = 5f,
                TurbulenceFrequency = 0.4f,
                TurbulenceScrollSpeed = 0.3f,
                Size = new Vector2Curve(new Vector2(0.5f, 0.5f), new Vector2Curve.Key(0.3f, new Vector2(1.3f, 1.3f)), new Vector2(1.8f, 1.8f)),
                SizeRandomness = new Vector2(0.6f, 0.6f),
                Lifetime = 0.7f,
                LifetimeRandomness = 0.2f,
                EmissionRate = 0,
                SortOrder = 2,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = FadeCurve(DustAlbedo, 200, 0.5f, 160),
            }, DustEdge), Count: 5, Delay: SlamErupt + 0.03f, Offset: Lift),

            // Slabs: flat plates of the broken ground thrown up from around the crack, tumbling and bouncing.
            new BurstLayer(Stone(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = StoneAlbedo,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = 0.6f,
                ShapeRing = true,
                ShapeRadius = 1.0f,
                Speed = 10f,
                SpeedRandomness = 4f,
                WorldAcceleration = new Vector3(0f, -32f, 0f),
                GroundCollision = true,
                Bounce = 0.15f,
                BounceDampen = 0.7f,
                Size = new Vector2Curve(new Vector2(0.75f, 0.2f), new Vector2Curve.Key(0.85f, new Vector2(0.75f, 0.2f)), Vector2.Zero),
                SizeScaleRandomness = 0.5f,
                RotationRandomness = 0.5f,
                RotationSpeedRandomness = 4f,
                Lifetime = 2.2f,
                LifetimeRandomness = 0.4f,
                SortOrder = 4,
            }), Count: 7, Delay: SlamErupt, Offset: new Vector3(0f, 0.1f, 0f)),

            // Rocks: big, heavy chunks (0.58 .. 1.16 u across) erupting from the crack; their mass is what
            // reads as the hit. A steep, high launch with strong gravity, slow tumbling and a short dead
            // thud on landing; fast spin, springy bounces and sideways scatter would all read as light.
            new BurstLayer(Stone(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = StoneAlbedo,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = 0.9f,
                Speed = 13.5f,
                SpeedRandomness = 6f,
                WorldAcceleration = new Vector3(0f, -32f, 0f),
                GroundCollision = true,
                Bounce = 0.2f,
                BounceDampen = 0.6f,
                Size = new Vector2Curve(new Vector2(0.87f, 0.87f), new Vector2Curve.Key(0.8f, new Vector2(0.87f, 0.87f)), Vector2.Zero),
                SizeScaleRandomness = 0.67f,    // 0.67x .. 1.33x
                RotationRandomness = MathHelper.Pi,
                RotationSpeedRandomness = 6f,
                Lifetime = 2.2f,
                LifetimeRandomness = 0.5f,
                SortOrder = 4,
            }), Count: 16, Delay: SlamErupt, Offset: Lift),

            // Grit: small fast streaks, gone before they land.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 1.6f,
                Speed = 13f,
                SpeedRandomness = 8f,
                WorldAcceleration = new Vector3(0f, -30f, 0f),
                Size = new Vector2(0.28f, 0.05f),
                SizeRandomness = new Vector2(0.12f, 0.02f),
                Color = new ColorCurve(new Color(84, 66, 50, 255), new ColorCurve.Key(0.7f, new Color(84, 66, 50, 255)), new Color(84, 66, 50, 0)),
                EdgeHardness = 0.8f,
                Lifetime = 0.55f,
                LifetimeRandomness = 0.2f,
                EmissionRate = 0,
                SortOrder = 3,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, Count: 40, Delay: SlamErupt, Offset: Lift),

            // Settling dust: wide, faint, slow, lingering at the perimeter so it frames the crack.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                EmitFromConeEdge = true,
                ShapeRadius = 3.0f,
                Speed = new FloatCurve(1.2f, 0.2f),
                SpeedRandomness = 0.6f,
                TurbulenceStrength = 2f,
                TurbulenceFrequency = 0.3f,
                TurbulenceScrollSpeed = 0.2f,
                Drag = 2f,
                Size = new Vector2Curve(new Vector2(1.2f, 1.2f), new Vector2(3.2f, 3.2f)),
                SizeRandomness = new Vector2(0.6f, 0.6f),
                Lifetime = 2.4f,
                LifetimeRandomness = 0.6f,
                EmissionRate = 0,
                SortOrder = 0,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = new ColorCurve(WithAlpha(DustAlbedo, 0), new ColorCurve.Key(0.2f, WithAlpha(DustAlbedo, 105)), WithAlpha(DustAlbedo, 0)),
            }, DustEdge * 0.8f), Count: 16, Delay: SlamErupt + 0.2f, Offset: Lift),
        ],
    };

    /// <summary>Faceted, lit stone mesh particle: the debris shades per facet in the scene light.</summary>
    private static ParticleEmitter Stone(ParticleEmitter e)
    {
        e.MeshAsset = "Models/rocks";
        e.Lit = true;
        e.GroundHeight = 0f;
        return e;
    }

    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    /// <summary>Opacity curve for dust: <paramref name="start"/> to <paramref name="keyAlpha"/> at
    /// <paramref name="keyTime"/>, then out to 0.</summary>
    private static ColorCurve FadeCurve(Color albedo, byte start, float keyTime, byte keyAlpha) => new(
        WithAlpha(albedo, start), new ColorCurve.Key(keyTime, WithAlpha(albedo, keyAlpha)), WithAlpha(albedo, 0));

    /// <summary>One step of the crack opening: grows to <paramref name="extent"/> in
    /// <paramref name="growTime"/>, holds, then recedes from the tips with the other stages.</summary>
    private static DecalLayer CrackStage(float extent, float delay, float growTime)
    {
        var life = SlamCrackLife - delay;
        return new DecalLayer
        {
            Mask = "Masks/crack_mask",
            Size = new Vector2(5.2f, 5.2f),
            Color = new Color(34, 26, 24, 245),
            EdgeHardness = 0.97f,
            Erosion = new FloatCurve(1.0f, new FloatCurve.Key(growTime / life, extent), new FloatCurve.Key(1f - 0.75f / life, extent), 1.0f),
            Lifetime = life,
            Delay = delay,
        };
    }

    /// <summary>
    /// A jolt before the eruption: dust spurts from along the crack and pebbles hop and bounce. The
    /// ground breaking up in steps is anticipation for the eruption.
    /// </summary>
    private static BurstLayer[] Jolt(float radius, float delay, float strength, int dust, int pebbles) =>
    [
        new BurstLayer(SoftGas.Dust(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0.7f,
            ShapeRing = true,
            ShapeRadius = radius,
            Speed = new FloatCurve(3.5f * strength, new FloatCurve.Key(0.3f, 0.6f), 0.2f),
            SpeedRandomness = 1.5f,
            Drag = 3f,
            TurbulenceStrength = 2f,
            TurbulenceFrequency = 0.4f,
            TurbulenceScrollSpeed = 0.3f,
            Size = new Vector2Curve(new Vector2(0.35f, 0.3f), new Vector2Curve.Key(0.3f, new Vector2(0.9f, 0.75f)), new Vector2(1.3f, 1.1f)),
            SizeRandomness = new Vector2(0.2f, 0.2f),
            Lifetime = 0.7f,
            LifetimeRandomness = 0.2f,
            EmissionRate = 0,
            SortOrder = 1,
            OrientationMode = ParticleOrientationMode.CameraFacing,
            Color = FadeCurve(DustAlbedo, 200, 0.3f, 150),
        }, DustEdge), Count: dust, Delay: delay, Offset: new Vector3(0f, 0.1f, 0f)),

        new BurstLayer(Stone(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Color = StoneAlbedo,
            EmissionRate = 0,
            Direction = Vector3.Up,
            Spread = 0.8f,
            ShapeRing = true,
            ShapeRadius = radius * 0.8f,
            Speed = 4.5f * strength,
            SpeedRandomness = 2f,
            WorldAcceleration = new Vector3(0f, -26f, 0f),
            GroundCollision = true,
            Bounce = 0.35f,
            BounceDampen = 0.4f,
            Size = new Vector2Curve(new Vector2(0.2f, 0.2f), new Vector2Curve.Key(0.85f, new Vector2(0.2f, 0.2f)), Vector2.Zero),
            SizeScaleRandomness = 0.6f,
            RotationRandomness = MathHelper.Pi,
            RotationSpeedRandomness = 12f,
            Lifetime = 1.8f,
            LifetimeRandomness = 0.4f,
            SortOrder = 4,
        }), Count: pebbles, Delay: delay, Offset: new Vector3(0f, 0.05f, 0f)),
    ];
}

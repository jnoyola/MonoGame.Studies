using System.Linq;
using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// Authored arcane effects, as data that <see cref="BurstEffect"/> runs: violet energy that glows
/// (emissive particles that bloom) and bends the scene behind it (screen-space distortion).
/// </summary>
public static class ArcaneDefinitions
{
    // Ground-level layers start just above the trigger point.
    private static readonly Vector3 Lift = new(0f, 0.25f, 0f);

    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    /// <summary>Energy, not matter: unlit and additive at this HDR intensity (blooms above 1).</summary>
    private static ParticleEmitter Light(ParticleEmitter e, float emissive)
    {
        e.Emissive = emissive;
        e.HeatBands = false;
        e.Lit = false;
        return e;
    }

    // Violet energy that glows, and bends the scene behind it (ParticleEmitter.Distortion,
    // screen-space refraction). Space pinches in as the caster gathers, then snaps back as a
    // refracting shell when they vanish and reappear.
    private static readonly Color ArcaneViolet = new(150, 90, 255);
    private static readonly Color ArcaneMagenta = new(215, 120, 255);
    private static readonly Color ArcaneCore = new(236, 224, 255);
    private static readonly Color Clear = new(255, 255, 255, 255);   // distortion: only alpha (strength) matters

    /// <summary>Blink anticipation: seconds from the cast to the caster vanishing.</summary>
    public const float BlinkVanishTime = 0.22f;
    private static readonly Vector3 BodyCentre = new(0f, 1.0f, 0f);

    private static ParticleEmitter Refraction(ParticleEmitter e, float distortion)
    {
        e.Distortion = distortion;
        e.HeatBands = false;
        e.Lit = false;
        return e;
    }

    // A refracting shell: a soft ring height (shock_mask) growing fast and easing out, so the scene
    // behind it bends along a ring that sweeps outward (a shockwave). EdgeHardness ~1: full strength
    // wherever the ring has height (no erosion).
    private static ParticleEmitter Shockwave(Vector2Curve size, float lifetime, float distortion, ParticleOrientationMode mode) => Refraction(new ParticleEmitter
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 0f,
        Speed = 0f,
        Size = size,
        RotationRandomness = MathHelper.TwoPi,
        TextureAsset = "Masks/shock_mask",
        Color = new ColorCurve(Clear, new ColorCurve.Key(0.3f, Clear), WithAlpha(Clear, 0)),
        EdgeHardness = 0.99f,
        Lifetime = lifetime,
        EmissionRate = 0,
        OrientationMode = mode,
    }, distortion);

    /// <summary>
    /// Arcane Blink, departure: space pinches in around the caster while violet motes rush to them
    /// and their glow brightens (anticipation, <see cref="BlinkVanishTime"/>); then the glow collapses
    /// to a vertical sliver with a flash, a refracting shell snaps outward and leftover motes drift
    /// off. Layers are relative to the caster's feet.
    /// </summary>
    public static BurstLayer[] ArcaneBlinkOut() =>
    [
        // Pinch: a round lens with negative distortion, so the scene is pulled in toward the caster,
        // strengthening until the vanish.
        new BurstLayer(Refraction(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(2.6f, 2.6f), new Vector2Curve.Key(0.8f, new Vector2(2.0f, 2.0f)), new Vector2(1.2f, 1.2f)),
            Color = new ColorCurve(WithAlpha(Clear, 0), new ColorCurve.Key(0.75f, Clear), WithAlpha(Clear, 0)),
            Lifetime = BlinkVanishTime + 0.04f,
            EmissionRate = 0,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, distortion: -0.12f), Count: 1, Offset: BodyCentre),

        // Gathering motes: rushing in to the body from all around.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            EmitFromConeEdge = true,
            ShapeRadius = 1.3f,
            Speed = new FloatCurve(-3.2f, -5.5f),                 // negative: inward
            Size = new Vector2Curve(Vector2.Zero, new Vector2Curve.Key(0.3f, new Vector2(0.08f, 0.08f)), new Vector2(0.04f, 0.04f)),
            Color = new ColorCurve(ArcaneMagenta, ArcaneCore),
            EdgeHardness = 0.5f,
            Lifetime = 0.22f,
            LifetimeRandomness = 0.1f,
            EmissionRate = 0,
            SortOrder = 6,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, emissive: 3f), Count: 3, Offset: BodyCentre, Cycles: 6, Interval: 0.03f),

        // Body glow: brightens over the anticipation, then narrows as the caster vanishes.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(2.2f, 1.3f), new Vector2Curve.Key(0.75f, new Vector2(2.3f, 1.0f)), new Vector2(2.5f, 0.15f)),
            Color = new ColorCurve(WithAlpha(ArcaneViolet, 0), new ColorCurve.Key(0.7f, WithAlpha(ArcaneViolet, 110)), WithAlpha(ArcaneMagenta, 170)),
            EdgeHardness = 0.02f,
            Lifetime = BlinkVanishTime + 0.02f,
            EmissionRate = 0,
            SortOrder = 1,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        }, emissive: 1.6f), Count: 1, Offset: BodyCentre),

        // Collapse: a white-violet sliver the height of the body that thins to nothing (the vanish).
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(2.4f, 0.45f), new Vector2Curve.Key(0.4f, new Vector2(2.8f, 0.12f)), new Vector2(3.0f, 0f)),
            Color = new ColorCurve(ArcaneCore, WithAlpha(ArcaneMagenta, 0)),
            EdgeHardness = 0.3f,
            Lifetime = 0.12f,
            EmissionRate = 0,
            SortOrder = 5,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        }, emissive: 3f), Count: 1, Delay: BlinkVanishTime - 0.02f, Offset: BodyCentre),

        // Flash on the vanish frame.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(0.6f, 0.6f), new Vector2(1.3f, 1.3f)),
            Color = new ColorCurve(ArcaneMagenta, WithAlpha(ArcaneViolet, 0)),
            EdgeHardness = 0.2f,
            Lifetime = 0.12f,
            EmissionRate = 0,
            SortOrder = 7,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, emissive: 2.0f), Count: 1, Delay: BlinkVanishTime, Offset: BodyCentre),

        // Shell: the pinched space snapping back as a refracting ring.
        // Starts outside the flash and a beat after it: refracting the flash itself turns it into a
        // bright ring.
        new BurstLayer(Shockwave(new Vector2Curve(new Vector2(1.6f, 1.6f), new Vector2Curve.Key(0.4f, new Vector2(3.0f, 3.0f)), new Vector2(3.5f, 3.5f)),
            lifetime: 0.4f, distortion: 0.02f, ParticleOrientationMode.CameraFacing), Count: 1, Delay: BlinkVanishTime + 0.05f, Offset: BodyCentre),

        // Leftover motes: thrown off by the vanish, drifting and fading where the caster stood.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            ShapeRadius = 0.3f,
            Speed = new FloatCurve(2.6f, new FloatCurve.Key(0.3f, 0.6f), 0.2f),
            SpeedRandomness = 1.2f,
            TurbulenceStrength = 2f,
            TurbulenceFrequency = 0.8f,
            Size = new Vector2Curve(new Vector2(0.08f, 0.08f), new Vector2(0.02f, 0.02f)),
            SizeScaleRandomness = 0.5f,
            Color = new ColorCurve(ArcaneCore, new ColorCurve.Key(0.4f, ArcaneMagenta), WithAlpha(ArcaneViolet, 0)),
            EdgeHardness = 0.5f,
            Lifetime = 0.8f,
            LifetimeRandomness = 0.3f,
            EmissionRate = 0,
            SortOrder = 6,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, emissive: 2.5f), Count: 18, Delay: BlinkVanishTime, Offset: BodyCentre),
    ];

    /// <summary>
    /// Arcane Blink, arrival: the caster appears as a sliver of light that opens to their width with
    /// a flash, then glows violet and fades (the departure's collapse and glow in reverse). A
    /// refracting shockwave bursts out through the air and ripples across the ground, and sparks fly.
    /// Layers are relative to the arrival point, starting at 0.
    /// </summary>
    public static BurstLayer[] ArcaneBlinkIn() =>
    [
        // Opening and body glow: the departure's collapse and glow played in reverse, with the same
        // sizes and colours and each curve's keys mirrored (t -> 1 - t), at half speed (at the
        // departure's speed it read too fast). A white-violet sliver opens out of nothing,
        // then hands over to the violet glow, which widens back to the body and fades.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(3.0f, 0f), new Vector2Curve.Key(0.6f, new Vector2(2.8f, 0.12f)), new Vector2(2.4f, 0.45f)),
            Color = new ColorCurve(WithAlpha(ArcaneMagenta, 0), ArcaneCore),
            EdgeHardness = 0.3f,
            Lifetime = 2f * 0.12f,
            EmissionRate = 0,
            SortOrder = 5,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        }, emissive: 3f), Count: 1, Offset: BodyCentre),

        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(2.5f, 0.15f), new Vector2Curve.Key(0.25f, new Vector2(2.3f, 1.0f)), new Vector2(2.2f, 1.3f)),
            Color = new ColorCurve(WithAlpha(ArcaneMagenta, 170), new ColorCurve.Key(0.3f, WithAlpha(ArcaneViolet, 110)), WithAlpha(ArcaneViolet, 0)),
            EdgeHardness = 0.02f,
            Lifetime = 2f * (BlinkVanishTime + 0.02f),
            EmissionRate = 0,
            SortOrder = 1,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        }, emissive: 1.6f), Count: 1, Delay: 2f * 0.08f, Offset: BodyCentre),

        // Flash: the departure's flash in reverse, condensing out of a faint violet haze into a
        // bright magenta point and ending as the opening sliver brightens.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = 0f,
            Speed = 0f,
            Size = new Vector2Curve(new Vector2(1.3f, 1.3f), new Vector2(0.6f, 0.6f)),
            Color = new ColorCurve(WithAlpha(ArcaneViolet, 0), ArcaneMagenta),
            EdgeHardness = 0.2f,
            Lifetime = 0.12f,
            EmissionRate = 0,
            SortOrder = 7,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, emissive: 2.0f), Count: 1, Offset: BodyCentre),

        // Shockwave through the air: a refracting shell bursting out from the body.
        new BurstLayer(Shockwave(new Vector2Curve(new Vector2(1.8f, 1.8f), new Vector2Curve.Key(0.35f, new Vector2(3.4f, 3.4f)), new Vector2(4.0f, 4.0f)),
            lifetime: 0.45f, distortion: 0.025f, ParticleOrientationMode.CameraFacing), Count: 1, Delay: 0.05f, Offset: BodyCentre),

        // ... and across the ground: the grid ripples outward under the caster.
        new BurstLayer(Shockwave(new Vector2Curve(new Vector2(0.8f, 0.8f), new Vector2Curve.Key(0.4f, new Vector2(3.0f, 3.0f)), new Vector2(3.6f, 3.6f)),
            lifetime: 0.5f, distortion: 0.015f, ParticleOrientationMode.WorldAligned), Count: 1, Offset: Lift * 0.1f),

        // Sparks flung outward.
        new BurstLayer(Light(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            ShapeRadius = 0.3f,
            Speed = new FloatCurve(5.0f, new FloatCurve.Key(0.3f, 1.2f), 0.3f),
            SpeedRandomness = 1.5f,
            Size = new Vector2Curve(new Vector2(0.09f, 0.09f), new Vector2(0.02f, 0.02f)),
            SizeScaleRandomness = 0.5f,
            Color = new ColorCurve(ArcaneCore, new ColorCurve.Key(0.35f, ArcaneMagenta), WithAlpha(ArcaneViolet, 0)),
            EdgeHardness = 0.5f,
            Lifetime = 0.55f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 0,
            SortOrder = 6,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }, emissive: 3f), Count: 20, Offset: BodyCentre),
    ];

    /// <summary>
    /// Arcane Blink for the showcase: the arrival at the trigger point, the departure
    /// <paramref name="distance"/> along +X from it (to its left on screen from the scene's cameras),
    /// and the arrival a frame after the vanish. A game triggers <see cref="ArcaneBlinkOut"/> at the
    /// caster and <see cref="ArcaneBlinkIn"/> at the destination instead. Cf. teleport/blink abilities
    /// (World of Warcraft's Blink, Dota 2's Blink Dagger).
    /// </summary>
    public static BurstEffectDefinition ArcaneBlink(float distance = 2f) => new()
    {
        Name = "Arcane Blink",
        Bounds = new BoundingBox(new Vector3(-2f, 0f, -1.5f), new Vector3(distance + 1.8f, 3f, 1.5f)),
        Layers =
        [
            .. Shift(ArcaneBlinkOut(), new Vector3(distance, 0f, 0f), 0f),
            .. Shift(ArcaneBlinkIn(), Vector3.Zero, BlinkVanishTime + 1f / 60f),
        ],
    };

    private static IEnumerable<BurstLayer> Shift(BurstLayer[] layers, Vector3 offset, float delay)
        => layers.Select(l => l with { Offset = l.Offset + offset, Delay = l.Delay + delay });
}

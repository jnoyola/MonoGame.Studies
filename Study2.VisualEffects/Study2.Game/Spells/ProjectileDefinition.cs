using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Vfx;

namespace Study2.Game.Spells;

/// <summary>
/// Data describing a projectile spell effect: flight, flame head, trail emitters and impact layers.
/// Instances are plain data (cf. a Niagara system asset or a Unity prefab); <see cref="ProjectileEffect"/>
/// runs one at runtime.
/// </summary>
public sealed class ProjectileDefinition
{
    public required string Name { get; init; }

    /// <summary>
    /// Seconds from launch to impact. A seeking flight lands whenever it reaches its target; for it this
    /// is the nominal time its homing grows over, and sets its steering step (1/128 of it).
    /// </summary>
    public required float FlightTime { get; init; }

    /// <summary>A straight flight's position follows t^EaseExponent (1 = constant speed; >1 eases in). A seeking flight keeps its speed.</summary>
    public float EaseExponent { get; init; } = 1.6f;

    /// <summary>A wandering, homing flight, or null for a straight line from start to target.</summary>
    public SeekingPath? Seek { get; init; }

    /// <summary>
    /// Ribbon trails stay attached at the impact point after the impact (not following a moving target), until <see cref="ProjectileEffect.ReleaseTrails"/>
    /// (e.g. a volley releasing all its trails at once); otherwise they detach on impact.
    /// </summary>
    public bool HoldTrailsAfterImpact { get; init; }

    /// <summary>The mask-driven billboard flame at the head, or null when the head is built from particles.</summary>
    public FlameSettings? Flame { get; init; }

    /// <summary>Emitters that follow the head during flight.</summary>
    public TrailEmitter[] Trail { get; init; } = [];

    /// <summary>Burst layers fired on impact; Forward aims along the flight.</summary>
    public BurstLayer[] Impact { get; init; } = [];

    /// <summary>Decals left at the impact (scorch marks), projected down from the impact point.</summary>
    public DecalLayer[] ImpactDecals { get; init; } = [];

    /// <summary>Light carried by the head in flight (lit from launch to impact), if any.</summary>
    public EffectLightDefinition? FlightLight { get; init; }

    /// <summary>Light flashed at the impact point (should have a lifetime), if any.</summary>
    public EffectLightDefinition? ImpactLight { get; init; }
}

/// <summary>
/// A flight that hunts for its target: the head flies at a steady speed while its heading wanders on
/// smooth noise (turning, circling, doubling back), and a pull toward the target grows over the flight
/// until homing wins. These are Reynolds' wander and seek steering behaviours ("Steering Behaviors For
/// Autonomous Characters", GDC 1999; cf. Unreal's ProjectileMovementComponent homing). It steers live at
/// a fixed step toward wherever the target is now, so it follows a moving target; the wander comes from
/// deterministic noise, so the same variant and target motion fly the same way at any frame rate.
/// </summary>
public sealed record SeekingPath
{
    /// <summary>Angle between the launch direction and the straight line to the target, in radians.</summary>
    public float LaunchAngle { get; init; } = MathHelper.ToRadians(60f);

    /// <summary>Flight speed, in units per second: the same for every projectile, however far it wanders.</summary>
    public float Speed { get; init; } = 20f;

    /// <summary>Fastest the wander turns the heading, in radians per second (higher = tighter circles).</summary>
    public float TurnRate { get; init; } = 12f;

    /// <summary>How often the wander changes its mind, in noise cells per second.</summary>
    public float TurnFrequency { get; init; } = 2f;

    /// <summary>
    /// The wander's turning up and down, relative to side to side (1 = any direction; lower keeps the
    /// flight closer to level, weaving sideways).
    /// </summary>
    public float VerticalWander { get; init; } = 1f;

    /// <summary>Fraction of the flight after which the pull toward the target begins to grow.</summary>
    public float HomingStart { get; init; } = 0.3f;

    /// <summary>
    /// Fraction of the full pull toward the target felt from the launch: a leash that keeps the wander
    /// around the way to the target rather than off into the distance.
    /// </summary>
    public float HomingBase { get; init; } = 0.2f;

    /// <summary>Strength of the pull toward the target once fully grown, in radians per second.</summary>
    public float HomingRate { get; init; } = 14f;

    /// <summary>
    /// Distance within which the pull strengthens (by up to this distance over the distance left), so a
    /// head whose tightest turn is wider than the gap doesn't circle the target forever (the classic
    /// orbiting failure of pure seek steering).
    /// </summary>
    public float HomingCloseRange { get; init; } = 4f;

    /// <summary>Fraction of the wander still turning the head as it strikes (0 = a clean, straight final run).</summary>
    public float WanderPersistence { get; init; } = 0.4f;

    /// <summary>Height above the ground the head steers up from (it never dives into the ground).</summary>
    public float MinHeight { get; init; } = 0.6f;

    /// <summary>Height the head steers back down from.</summary>
    public float MaxHeight { get; init; } = 5f;
}

/// <summary>Settings applied to the mask-driven billboard flame head.</summary>
public sealed class FlameSettings
{
    /// <summary>Quad size: X = width, Y = length (head to tail).</summary>
    public required Vector2 Scale { get; init; }

    /// <summary>Content path of the packed RGB flame mask.</summary>
    public string Mask { get; init; } = "Masks/fireball_mask";

    /// <summary>HSV ramp start and per-band step of the banded flame colour.</summary>
    public Vector3 ColorBase { get; init; } = new(0.025f, 0.85f, 0.95f);
    public Vector3 ColorScale { get; init; } = new(0.08f, -0.20f, 0.50f);

    public float TimeScale { get; init; } = 10f;
    public float HeatTurbulence { get; init; } = 0.4f;
    public Vector2 WarpStrength { get; init; } = new(0.15f, 0f);
    public float WarpScale { get; init; } = 0.35f;
    public float WarpSpeed { get; init; } = 0.3f;
}

/// <param name="Emitter">Template; position, direction and velocity are driven by the projectile.</param>
/// <param name="EmissionRate">Particles per second while in flight.</param>
/// <param name="OffsetBehindHead">Spawn point behind the head, as a fraction of the flame length (in world units when there is no flame).</param>
public sealed record TrailEmitter(ParticleEmitter Emitter, float EmissionRate, float OffsetBehindHead);

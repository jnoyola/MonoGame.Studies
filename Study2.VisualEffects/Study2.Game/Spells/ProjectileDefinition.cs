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

    /// <summary>Seconds from launch to impact.</summary>
    public required float FlightTime { get; init; }

    /// <summary>Position follows t^EaseExponent (1 = constant speed; >1 eases in).</summary>
    public float EaseExponent { get; init; } = 1.6f;

    /// <summary>The mask-driven billboard flame at the head, or null when the head is built from particles.</summary>
    public FlameSettings? Flame { get; init; }

    /// <summary>Emitters that follow the head during flight.</summary>
    public TrailEmitter[] Trail { get; init; } = [];

    /// <summary>Burst layers fired on impact; Forward aims along the flight.</summary>
    public BurstLayer[] Impact { get; init; } = [];

    /// <summary>Light carried by the head in flight (lit from launch to impact), if any.</summary>
    public EffectLightDefinition? FlightLight { get; init; }

    /// <summary>Light flashed at the impact point (should have a lifetime), if any.</summary>
    public EffectLightDefinition? ImpactLight { get; init; }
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

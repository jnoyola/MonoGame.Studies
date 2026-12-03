using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

public struct Particle : IComparable<Particle>
{
    public required readonly short EmitterId { get; init; }

    public required Vector3 Position;
    public required Vector3 Direction;
    public Vector3 InheritedVelocity;
    public Vector3 TurbulenceVelocity;
    public required float Speed;
    public required float SpeedRandomFactor;
    public required float Rotation;
    public required float RotationSpeed;

    public required Vector2 Size;
    public required Vector2 SizeRandomFactor;
    /// <summary>Multiplier on the emitter's Size curve (<see cref="ParticleEmitter.SizeScaleRandomness"/>).</summary>
    public float SizeScale;

    public required Color Color;
    public required short ColorRandomFactorR;
    public required short ColorRandomFactorG;
    public required short ColorRandomFactorB;
    public required short ColorRandomFactorA;

    public float Seed;

    public float Age;
    public required float Lifetime;

    public Vector3 Orientation;
    /// <summary>Stopped on the ground (<see cref="ParticleEmitter.GroundCollision"/>): no longer integrated.</summary>
    public bool Resting;

    /// <summary>
    /// Has bounced (<see cref="ParticleEmitter.Bounce"/>): from then on the particle flies ballistically
    /// with <see cref="BounceVelocity"/> plus world acceleration since <see cref="BounceAge"/>, instead
    /// of its emitted direction, speed curve and inherited velocity.
    /// </summary>
    public bool Bounced;
    public Vector3 BounceVelocity;
    public float BounceAge;
    public float DistanceSquared;

    /// <summary>
    /// Compares particles by <see cref="DistanceSquared"/> (required to be set
    /// externally) for easy sorting by distance from the camera. This allows
    /// particles to be rendered in order for clean transparency layering.
    /// </summary>
    public readonly int CompareTo(Particle other)
    {
        return other.DistanceSquared.CompareTo(DistanceSquared);
    }
}

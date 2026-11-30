using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

public enum ParticleOrientationMode : byte
{
    /// <summary>
    /// Always faces the camera.
    /// Good for round or volumetric particles, e.g. smoke.
    /// </summary>
    CameraFacing = 0,

    /// <summary>
    /// Locked to a specific axis, then rotates to face the camera.
    /// Good for round or volumetric particles that have a direction, e.g. sparks.
    /// </summary>
    CameraFacingAxisLocked = 1,

    /// <summary>
    /// Always faces the camera's viewing angle, instead of directly toward the camera.
    /// Good for flat or planar particles, e.g. floating icons.
    /// </summary>
    ViewAligned = 2,

    /// <summary>
    /// Locked to a specific axis, then rotates to face the camera's viewing angle.
    /// Good for flat or planar particles that have direction, e.g. flames.
    /// </summary>
    ViewAlignedAxisLocked = 3,
}

/// <summary> Four colours for stepped heat bands, from the coolest (outer) to the hottest (core). </summary>
public readonly struct HeatPalette(Color outer, Color mid, Color inner, Color core)
{
    public readonly Color Outer = outer;
    public readonly Color Mid = mid;
    public readonly Color Inner = inner;
    public readonly Color Core = core;
}

public struct ParticleEmitter
{
    public ParticleEmitter()
    {
        IsActive = true;
        EdgeHardness = 1.0f;
        OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked;
    }

    public bool IsActive;

    public ParticleOrientationMode OrientationMode;

    public Matrix World;
    public required Vector3 Position
    {
        get => World.Translation;
        set => World.Translation = value;
    }
    public required Vector3 Direction
    {
        get => World.Right;
        set
        {
            if (value == Vector3.Up)
            {
                World = Matrix.CreateWorld(World.Translation, value, Vector3.Right);
            }
            else
            {
                World = Matrix.CreateWorld(World.Translation, value, Vector3.Up);
            }
        }
    }

    public Vector3 Velocity;

    /// <summary>
    /// When true, game code sets <see cref="Position"/> every frame and the emitter does not
    /// integrate <see cref="Velocity"/> itself (Velocity is then only used for inheritance).
    /// </summary>
    public bool IsPositionDriven;

    /// <summary>
    /// Emitter position at the end of the previous update, used to spread spawns along the
    /// path travelled during a frame. Cleared via <see cref="HasLastPosition"/> on teleport.
    /// </summary>
    public Vector3 LastPosition;
    public bool HasLastPosition;

    /// <summary>Full cone angle (radians) around <see cref="Direction"/>.</summary>
    public required float Spread;
    public float EmissionFrequency;
    public required float EmissionRate
    {
        readonly get => 1f / EmissionFrequency;
        set => EmissionFrequency = 1f / value;
    }
    public float AccumulatedEmissionTime;

    public FloatCurve Speed;
    public float SpeedRandomness;
    public float VelocityInheritanceFactor;
    /// <summary>
    /// Exponential decay rate (1/s) of each particle's inherited velocity. Particles leave with the
    /// emitter, then settle into world space; total forward drift is at most inherited speed / Drag.
    /// </summary>
    public float Drag;
    public Vector3 WorldAcceleration;

    /// <summary>
    /// Turbulence: a spatially coherent noise force sampled at each particle's position
    /// (cf. Unity's Noise module, Niagara's Curl Noise Force). Strength is acceleration (u/s^2),
    /// Frequency is noise cycles per world unit, ScrollSpeed moves the field over time (u/s).
    /// The resulting velocity is damped by <see cref="Drag"/>.
    /// </summary>
    public float TurbulenceStrength;
    public float TurbulenceFrequency;
    public float TurbulenceScrollSpeed;

    public float Rotation;
    public float RotationRandomness;
    public float RotationSpeed;
    public float RotationSpeedRandomness;

    public required Vector2Curve Size;
    public Vector2 SizeRandomness;

    public required ColorCurve Color;
    public Color ColorRandomness;

    /// <summary>
    /// Draw this emitter's particles as one flat layer: each pixel takes only one particle, so
    /// overlaps don't stack alpha into darker knots. Uses the stencil buffer; best with hard edges.
    /// </summary>
    public bool SingleLayer;

    public float EdgeHardness
    {
        get;
        set => field = MathF.Min(value, 0.9999f); // The shader produces NaN if exactly 1.0.
    }
    /// <summary> 0 = plain radial falloff; 1 = edge shape fully modulated by noise. </summary>
    public float NoiseStrength;
    /// <summary> Noise frequency across the particle (UV spans -1..1). </summary>
    public float NoiseScale;
    /// <summary>
    /// Alpha-erosion threshold over normalized age (0 = intact). The shape dissolves from its
    /// weakest (outer/noisy) parts inward with a hard edge set by EdgeHardness.
    /// </summary>
    public FloatCurve Erosion;

    public required float Lifetime;
    public float LifetimeRandomness;

    /// <summary>
    /// Toon fire: colour each particle in stepped bands from <see cref="HeatPalette"/> by how deep
    /// a pixel is inside the (eroded) shape, scaled by <see cref="Heat"/> over normalized age.
    /// Overrides the particle colour's RGB; its alpha still applies.
    /// </summary>
    public bool HeatBands;
    public HeatPalette HeatPalette;
    public FloatCurve Heat;

    /// <summary>
    /// Draw order between emitters (lower first). Within an emitter, particles are sorted by the
    /// emitter's own rules. Cf. Niagara's Sort Order Hint, Unity's renderer sorting order.
    /// </summary>
    public int SortOrder;
}

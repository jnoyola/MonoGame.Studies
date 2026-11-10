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
    public Vector3 WorldAcceleration;

    public float Rotation;
    public float RotationRandomness;
    public float RotationSpeed;
    public float RotationSpeedRandomness;

    public required Vector2Curve Size;
    public Vector2 SizeRandomness;

    public required ColorCurve Color;
    public Color ColorRandomness;

    public float EdgeHardness
    {
        get;
        set => field = MathF.Min(value, 0.9999f); // The shader produces NaN if exactly 1.0.
    }
    public float NoiseStrength;

    public required float Lifetime;
    public float LifetimeRandomness;
}

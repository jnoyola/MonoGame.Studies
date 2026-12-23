using Microsoft.Xna.Framework;

namespace Study3.Game.Cameras;

/// <summary>
/// A third-person follow camera's tuning. Data only. The structure is Unreal's spring arm (a pivot on the
/// character, an arm that shortens against walls, lag) and Cinemachine's third-person follow and
/// recentering; the defaults follow John Nesky's "50 Game Camera Mistakes" (GDC 2014): the player's
/// own look is never smoothed, and the camera stops short of walls rather than passing through them.
/// </summary>
public sealed class FollowCameraSettings
{
    /// <summary>Pivot height above the feet: the shoulders, so the character sits low in frame.</summary>
    public float PivotHeight = 1.5f;
    public float ArmLength = 4.2f;
    public float FieldOfViewDegrees = 55f;
    public float MinPitchDegrees = -55f;   // looking up from below
    public float MaxPitchDegrees = 70f;    // looking down from above
    public float DefaultPitchDegrees = 14f;

    /// <summary>
    /// Extra stick look speed after holding the stick at the edge: fast turns without making aim twitchy
    /// (Apex Legends' look ramp-up, Halo's and Destiny's acceleration).
    /// </summary>
    public float StickEdge = 0.95f;
    /// <summary>Stick look speed at full deflection, degrees per second; pitch turns at a fraction of it.</summary>
    public float StickYawSpeed = 240f;
    public float StickPitchRatio = 0.66f;
    public float StickRampDelay = 0.15f;
    public float StickRampTime = 0.35f;
    public float StickRampMultiplier = 1.7f;

    /// <summary>Smoothing of the pivot across the ground, seconds (Unreal's CameraLagSpeed, as a time).</summary>
    public float HorizontalDamping = 0.05f;
    /// <summary>Smoothing of the pivot's height on the ground: hides the pop of steps and stairs.</summary>
    public float GroundVerticalDamping = 0.12f;
    /// <summary>
    /// The furthest the pivot's height may trail the goal, metres: smoothing hides small pops, but on a long
    /// fall it would let the character slide down the frame, which reads as floaty (Unreal's spring arm caps
    /// its lag the same way, CameraLagMaxDistance).
    /// </summary>
    public float MaxVerticalLag = 0.5f;

    /// <summary>Sphere the arm sweeps against walls; a hit pulls the camera in at once, and it eases back out.</summary>
    public float ProbeRadius = 0.25f;
    public float MinArmLength = 0.5f;
    public float ArmReturnTime = 0.35f;

}

/// <summary>A follow camera's state: its angles, its smoothed pivot and arm, and the result to render with.</summary>
public struct FollowCamera
{
    /// <summary>Radians about +Y; the camera looks along +Z at yaw 0.</summary>
    public float Yaw;
    /// <summary>Radians; positive looks down from above.</summary>
    public float Pitch;
    public Vector3 Pivot;
    public Vector3 PivotVelocity;
    public float Arm;
    public float ArmVelocity;
    public float StickEdgeTime;
    public bool Placed;

    // The result.
    public Vector3 Position;
    public Vector3 Target;
    public Matrix View;

    /// <summary>The flat direction the camera faces: forward for camera-relative movement.</summary>
    public readonly Vector2 Forward => new(MathF.Sin(Yaw), MathF.Cos(Yaw));
}

/// <summary>What the camera follows this frame.</summary>
public struct FollowTarget
{
    public Vector3 Position;
}

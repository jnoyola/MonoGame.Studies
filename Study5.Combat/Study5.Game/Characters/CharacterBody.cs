using Microsoft.Xna.Framework;

namespace Study5.Game.Characters;

/// <summary>What a character asks to do in one simulation step, from input or AI.</summary>
public struct CharacterCommand
{
    /// <summary>Desired direction on the ground plane (X, Z), length 0..1: analog sticks walk slower.</summary>
    public Vector2 Move;
    public bool JumpPressed;
    public bool JumpHeld;
    public bool Sprint;
    public bool Walk;

    /// <summary>
    /// The velocity across the ground is given (<see cref="DrivenVelocity"/>) instead of steered: a lunge, a
    /// dodge or a knockback. It still collides, slides and follows the ground as walking does (Unreal's
    /// root motion sources drive its movement component the same way).
    /// </summary>
    public bool Driven;
    public Vector2 DrivenVelocity;
    /// <summary>Turn to <see cref="FaceYaw"/> instead of toward the movement: an attack's aim, or strafing.</summary>
    public bool Face;
    public float FaceYaw;
    /// <summary>The turn rate while facing; 0 uses the character's own.</summary>
    public float FaceRateDegrees;
}

/// <summary>A character's movement state, advanced by <see cref="CharacterMovementSystem"/> each fixed step.</summary>
public struct CharacterBody
{
    /// <summary>The bottom of the capsule: the feet.</summary>
    public Vector3 Position;
    public Vector3 Velocity;
    /// <summary>The direction the character faces, radians about +Y; 0 faces +Z.</summary>
    public float Yaw;

    public bool IsGrounded;
    public Vector3 GroundNormal;
    /// <summary>Rising from a jump (cleared at the peak or on landing): the jump's own gravity applies.</summary>
    public bool IsJumping;
    public float CoyoteTimer;
    public float JumpBufferTimer;
    /// <summary>The height of the ground last stood on, for cameras that don't follow a jump's arc.</summary>
    public float LastGroundHeight;
    /// <summary>Set for the step in which the character landed, with the speed it hit the ground at.</summary>
    public bool Landed;
    public float LandingSpeed;
    /// <summary>
    /// How far this step moved the body up or down by stepping (up a step, snapping down one, settling onto
    /// an edge) rather than by its velocity: presentation eases it out instead of popping.
    /// </summary>
    public float StepOffset;

    public static CharacterBody At(Vector3 position, float yaw) => new()
    {
        Position = position,
        Yaw = yaw,
        GroundNormal = Vector3.Up,
        LastGroundHeight = position.Y,
    };
}

namespace Study6.Game.Characters;

/// <summary>
/// A character's movement tuning: its capsule, speeds, acceleration, turning and jump. Data only; the
/// defaults start from Unreal's CharacterMovementComponent (ground friction 8, a 45 degree floor angle)
/// and are tightened for an action game, with the jump set by height and time to its peak as designers
/// tune it (Pittman, "Math for Game Programmers: Building a Better Jump", GDC 2016).
/// </summary>
public sealed class CharacterSettings
{
    // Capsule.
    public float Radius = 0.3f;
    public float Height = 1.8f;
    /// <summary>The gap kept from every surface, so the next sweep doesn't start touching (Unity's skin width).</summary>
    public float Skin = 0.01f;

    // Ground.
    /// <summary>Steepest floor the character stands on; steeper is a wall it slides off.</summary>
    public float MaxFloorAngleDegrees = 46f;
    /// <summary>Tallest ledge the character walks up without jumping (stairs, kerbs).</summary>
    public float StepHeight = 0.4f;
    /// <summary>How far down the character stays stuck to the ground while walking (down stairs and slopes).</summary>
    public float GroundSnapDistance = 0.45f;

    // Ledges.
    /// <summary>
    /// Whether the character may leave the ground where it ends (Unreal's Can Walk Off Ledges). Off, every drop
    /// deeper than <see cref="MaxLedgeDrop"/> is an invisible wall it slides along, running or jumping.
    /// </summary>
    public bool CanWalkOffLedges = true;
    /// <summary>With ledges guarded: the drop still allowed, metres; kerbs and low banks.</summary>
    public float MaxLedgeDrop = 1.2f;

    // Speeds, in metres per second.
    public float WalkSpeed = 2.0f;
    public float RunSpeed = 5.5f;
    public float SprintSpeed = 8.0f;

    // Acceleration, in metres per second squared.
    public float GroundAcceleration = 32f;
    public float GroundBraking = 40f;
    /// <summary>
    /// How fast velocity turns toward the input direction without losing speed (Unreal's GroundFriction):
    /// high values change direction crisply, low values drift through turns.
    /// </summary>
    public float GroundFriction = 8f;
    /// <summary>Fraction of the ground acceleration available in the air (Unreal's AirControl).</summary>
    public float AirControl = 0.35f;
    public float AirBraking = 1.5f;

    // Water.
    /// <summary>Water this deep over the feet is swum, not walked; and how much of the body floats under it.</summary>
    public float SwimDepth = 1.3f, FloatDepth = 1.38f;
    public float SwimSpeed = 2.8f;
    /// <summary>How quickly the water brings the body to its speed (1/s), and how hard it pushes it up.</summary>
    public float WaterDrag = 2.6f, Buoyancy = 16f;

    /// <summary>How fast the character turns to face where it moves, in degrees per second (Unreal's RotationRate).</summary>
    public float TurnRateDegrees = 720f;

    // Jump.
    public float JumpHeight = 1.25f;
    public float JumpTimeToApex = 0.38f;
    /// <summary>Gravity multiplier while falling: a faster fall than rise reads as weight (Pittman).</summary>
    public float FallGravityMultiplier = 1.5f;
    /// <summary>Gravity multiplier while rising with the button released: a tap jumps lower than a hold.</summary>
    public float JumpReleaseGravityMultiplier = 2.6f;
    public float TerminalFallSpeed = 30f;
    /// <summary>
    /// Seconds after walking off a ledge in which a jump still works (coyote time), and seconds a jump
    /// pressed just before landing is remembered (jump buffering): both forgive timing the player feels
    /// was right (Pittman; Celeste's and most platformers' input forgiveness).
    /// </summary>
    public float CoyoteTime = 0.1f;
    public float JumpBufferTime = 0.12f;

    public float Gravity => 2f * JumpHeight / (JumpTimeToApex * JumpTimeToApex);
    public float JumpSpeed => 2f * JumpHeight / JumpTimeToApex;
    public float MinFloorNormalY => MathF.Cos(MaxFloorAngleDegrees * MathF.PI / 180f);
}

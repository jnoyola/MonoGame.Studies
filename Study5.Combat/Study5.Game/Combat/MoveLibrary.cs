using Microsoft.Xna.Framework;

namespace Study5.Game.Combat;

/// <summary>
/// The player's moves. Poses are written as (right, up, ahead), the way one thinks of a swing, and
/// angles in degrees with positive twist to the left; a move is its wind-up, the strike through the
/// target, the follow-through and the way back to guard.
/// </summary>
public static class MoveLibrary
{
    private static Vector3 P(float right, float up, float ahead) => new(-right, up, ahead);
    private static Vector3 D(float right, float up, float ahead) => Vector3.Normalize(P(right, up, ahead));

    private static WeaponPose Pose(Vector3 hand, Vector3 blade, float twist = 0f, float lean = 6f, float roll = 0f, float drop = 0.07f,
        float grip = 0f, Vector3? off = null, float spin = 0f, float shift = 0f, float lead = 0.2f, float trail = 0.2f, float width = 0.17f, bool rightLeads = false) => new()
    {
        Hand = hand,
        Blade = blade,
        OffHand = off ?? P(-0.34f, 1.02f, 0.22f),
        Grip = grip,
        Twist = MathHelper.ToRadians(twist),
        Lean = MathHelper.ToRadians(lean),
        Roll = MathHelper.ToRadians(roll),
        Drop = drop,
        Spin = MathHelper.ToRadians(spin),
        Shift = new Vector2(0f, shift),
        LeftFoot = new Vector2(width, rightLeads ? -trail : lead),
        RightFoot = new Vector2(-width, rightLeads ? lead : -trail),
    };

    /// <summary>
    /// A dodge's roll, over <see cref="CombatSettings.DodgeTime"/> and a little past it, as the legs come under
    /// again.
    /// </summary>
    public static readonly ClipTrack Roll = new("roll", (0f, 0.42f), (0.05f, 0.52f), (0.3f, 0.92f), (0.42f, 1.08f), (0.56f, 1.24f));

    // Stances.
    public static readonly WeaponPose Guard = Pose(P(0.2f, 1.02f, 0.38f), D(-0.18f, 0.75f, 0.62f), twist: -14f);
    /// <summary>Standing: a looser guard, the blade up and ahead.</summary>
    public static readonly WeaponPose Rest = Pose(P(0.24f, 0.97f, 0.27f), D(0f, 0.55f, 0.83f));
    /// <summary>Running: the blade up and ahead, a little to the side, clear of the face.</summary>
    public static readonly WeaponPose Carry = Pose(P(0.25f, 1.0f, 0.22f), D(0.08f, 0.66f, 0.74f));
    public static readonly WeaponPose Block = Pose(P(0.24f, 1.18f, 0.42f), D(-0.82f, 0.5f, 0.22f), twist: -4f, lean: 8f, drop: 0.14f, off: P(-0.2f, 1.34f, 0.4f));
    /// <summary>What the simulation holds during a dodge, for the move that comes out of it; what is seen is a roll. Drawn back at the hip, ready for the thrust.</summary>
    public static readonly WeaponPose Dash = Pose(P(0.36f, 1.02f, 0f), D(0.05f, 0.1f, 1f), twist: -10f, lean: 20f, drop: 0.26f, off: P(-0.3f, 1.05f, 0.3f), lead: 0.3f, trail: 0.36f);

    // ------------------------------------------------------------ Attacks

    /// <summary>First: a cut down from the right shoulder.</summary>
    public static readonly MoveDefinition Slash = new()
    {
        Name = "Slash",
        Duration = 0.54f,
        ActiveStart = 0.095f, ActiveEnd = 0.2f,
        LungeStart = 0.03f, LungeEnd = 0.17f, Lunge = 0.7f,
        TurnUntil = 0.1f,
        CancelToAttack = 0.25f, CancelToDodge = 0.2f, CancelToMove = 0.33f,
        Clip = new("slash", (0.075f, 0.42f), (0.2f, 0.64f), (0.33f, 0.72f)),
        Keys =
        [
            new(0.08f, Pose(P(0.42f, 1.62f, -0.06f), D(0.4f, 0.6f, -0.7f), twist: -44f, lean: -3f, roll: -6f), Ease.OutStrong),
            new(0.145f, Pose(P(0.14f, 1.3f, 0.56f), D(0.3f, 0.12f, 0.95f), twist: 0f, lean: 14f, drop: 0.12f, shift: 0.06f, rightLeads: true, lead: 0.32f, trail: 0.3f), Ease.In),
            new(0.2f, Pose(P(-0.36f, 0.94f, 0.34f), D(-0.92f, -0.28f, 0.25f), twist: 38f, lean: 18f, roll: 5f, drop: 0.15f, shift: 0.08f, rightLeads: true, lead: 0.34f, trail: 0.32f), Ease.Linear),
            new(0.33f, Pose(P(-0.44f, 0.88f, 0.12f), D(-0.82f, -0.3f, -0.45f), twist: 47f, lean: 16f, roll: 6f, drop: 0.14f, shift: 0.06f, rightLeads: true, lead: 0.32f, trail: 0.3f), Ease.Out),
            new(0.54f, Guard, Ease.InOut),
        ],
    };

    /// <summary>Second: a backhand, level, left to right.</summary>
    public static readonly MoveDefinition Backhand = new()
    {
        Name = "Backhand",
        Duration = 0.56f,
        ActiveStart = 0.085f, ActiveEnd = 0.2f,
        LungeStart = 0.02f, LungeEnd = 0.16f, Lunge = 0.7f,
        TurnUntil = 0.09f,
        CancelToAttack = 0.26f, CancelToDodge = 0.2f, CancelToMove = 0.35f,
        Clip = new("backhand", (0.065f, 1.02f), (0.2f, 1.25f), (0.34f, 1.38f)),
        Keys =
        [
            new(0.07f, Pose(P(-0.46f, 1.26f, 0.12f), D(-0.72f, 0.2f, -0.6f), twist: 52f, lean: 8f, drop: 0.12f), Ease.Out),
            new(0.14f, Pose(P(0.02f, 1.24f, 0.58f), D(-0.1f, 0.06f, 1f), twist: 6f, lean: 12f, drop: 0.13f, shift: 0.05f, lead: 0.36f, trail: 0.3f), Ease.In),
            new(0.2f, Pose(P(0.5f, 1.2f, 0.26f), D(0.95f, 0.12f, 0.15f), twist: -40f, lean: 8f, roll: -5f, drop: 0.12f, shift: 0.06f, lead: 0.38f, trail: 0.32f), Ease.Linear),
            new(0.34f, Pose(P(0.54f, 1.2f, 0f), D(0.72f, 0.22f, -0.65f), twist: -52f, lean: 5f, roll: -6f, drop: 0.1f, shift: 0.04f, lead: 0.36f, trail: 0.3f), Ease.Out),
            new(0.56f, Guard, Ease.InOut),
        ],
    };

    /// <summary>Third: a full spin.</summary>
    public static readonly MoveDefinition Whirl = new()
    {
        Name = "Whirl",
        Duration = 0.74f,
        ActiveStart = 0.13f, ActiveEnd = 0.34f,
        LungeStart = 0.05f, LungeEnd = 0.28f, Lunge = 0.9f,
        TurnUntil = 0.12f,
        CancelToAttack = 0.48f, CancelToDodge = 0.36f, CancelToMove = 0.52f,
        Keys =
        [
            new(0.12f, Pose(P(0.5f, 1.2f, -0.18f), D(0.62f, 0.12f, -0.75f), twist: -56f, lean: 4f, drop: 0.2f, spin: -14f), Ease.Out),
            new(0.2f, Pose(P(0.46f, 1.18f, 0.34f), D(0.7f, 0.02f, 0.7f), twist: -14f, lean: 12f, drop: 0.2f, spin: 95f, off: P(-0.5f, 1.2f, -0.1f)), Ease.In),
            new(0.33f, Pose(P(0.16f, 1.16f, 0.56f), D(-0.35f, 0f, 0.93f), twist: 26f, lean: 14f, drop: 0.18f, spin: 345f, off: P(-0.5f, 1.2f, -0.1f), rightLeads: true, lead: 0.34f, trail: 0.34f), Ease.Linear),
            new(0.46f, Pose(P(-0.38f, 1.06f, 0.26f), D(-0.94f, -0.1f, 0.05f), twist: 48f, lean: 14f, drop: 0.16f, spin: 360f, rightLeads: true, lead: 0.34f, trail: 0.34f), Ease.Out),
            new(0.74f, Guard with { Spin = MathHelper.TwoPi }, Ease.InOut),
        ],
    };

    /// <summary>An overhead blow that shakes the ground. Hold to charge.</summary>
    public static readonly MoveDefinition Overhead = new()
    {
        Name = "Overhead",
        Duration = 0.92f,
        ActiveStart = 0.27f, ActiveEnd = 0.38f,
        LungeStart = 0.19f, LungeEnd = 0.35f, Lunge = 0.9f,
        TurnUntil = 0.27f,
        CancelToAttack = 0.58f, CancelToDodge = 0.48f, CancelToMove = 0.66f,
        ChargeAt = 0.2f,
        ShockAt = 0.36f, ShockRadius = 2.3f, ShockAhead = 1.5f,
        Heavy = true, OverTheTop = true,
        Clip = new("overhead", (0.08f, 0.45f), (0.2f, 0.78f), (0.27f, 0.93f), (0.355f, 1.12f), (0.58f, 1.5f)),
        Keys =
        [
            new(0.2f, Pose(P(0.14f, 1.84f, -0.12f), D(0.05f, 0.42f, -0.9f), twist: -20f, lean: -14f, drop: 0.02f, grip: 1f, shift: -0.05f), Ease.Out),
            new(0.26f, Pose(default, D(0f, 0.75f, -0.66f), grip: 1f), Ease.Linear),
            new(0.29f, Pose(default, D(0f, 1.0f, -0.1f), grip: 1f), Ease.Linear),
            new(0.32f, Pose(default, D(0f, 0.75f, 0.66f), grip: 1f), Ease.Linear),
            new(0.355f, Pose(default, D(0f, -0.2f, 0.98f), grip: 1f), Ease.Linear),
            new(0.58f, Pose(P(0.02f, 0.74f, 0.6f), D(0f, -0.32f, 0.94f), twist: 12f, lean: 42f, drop: 0.32f, grip: 1f, shift: 0.1f, rightLeads: true, lead: 0.46f, trail: 0.4f), Ease.OutStrong),
            new(0.92f, Guard, Ease.InOut),
        ],
    };

    /// <summary>Out of a dodge: a long thrust.</summary>
    public static readonly MoveDefinition Thrust = new()
    {
        Name = "Thrust",
        Duration = 0.56f,
        ActiveStart = 0.08f, ActiveEnd = 0.21f,
        LungeStart = 0.05f, LungeEnd = 0.2f, Lunge = 2f,
        TurnUntil = 0.09f,
        CancelToAttack = 0.3f, CancelToDodge = 0.24f, CancelToMove = 0.36f,
        Keys =
        [
            new(0.06f, Pose(P(0.36f, 1.2f, -0.12f), D(-0.05f, 0.02f, 1f), twist: -42f, lean: 6f, drop: 0.14f), Ease.Out),
            new(0.13f, Pose(P(0.04f, 1.28f, 0.68f), D(0f, 0f, 1f), twist: 34f, lean: 20f, drop: 0.2f, shift: 0.12f, rightLeads: true, lead: 0.5f, trail: 0.42f), Ease.In),
            new(0.28f, Pose(P(0.04f, 1.26f, 0.68f), D(0f, -0.02f, 1f), twist: 38f, lean: 22f, drop: 0.22f, shift: 0.12f, rightLeads: true, lead: 0.5f, trail: 0.42f), Ease.Out),
            new(0.56f, Guard, Ease.InOut),
        ],
    };

    static MoveLibrary()
    {
        // The chain: any light flows into the next, and any of them into the overhead.
        Slash.NextLight = Backhand;
        Backhand.NextLight = Whirl;
        Whirl.NextLight = Slash;
        Thrust.NextLight = Backhand;
        Overhead.NextLight = Slash;
        foreach (var move in (MoveDefinition[])[Slash, Backhand, Whirl, Thrust, Overhead])
            move.NextHeavy = Overhead;
    }
}

using Microsoft.Xna.Framework;

namespace Study5.Game.Combat;

/// <summary>
/// Every fighter's moves. Poses are written as (right, up, ahead), the way one thinks of a swing, and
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
    /// again; and being struck, over the length of the stagger as 0 to 1.
    /// </summary>
    public static readonly ClipTrack Roll = new("roll", (0f, 0.42f), (0.05f, 0.52f), (0.3f, 0.92f), (0.42f, 1.08f), (0.56f, 1.24f));
    public static readonly ClipTrack Struck = new("hit_reaction", (0f, 0.1f), (0.2f, 0.42f), (0.6f, 0.95f), (0.8f, 1.2f));

    // Stances.
    public static readonly WeaponPose Guard = Pose(P(0.2f, 1.02f, 0.38f), D(-0.18f, 0.75f, 0.62f), twist: -14f);
    public static readonly WeaponPose HeavyGuard = Pose(P(0.26f, 0.98f, 0.26f), D(0.35f, 0.8f, -0.1f), twist: -18f, lean: 10f, drop: 0.1f, grip: 1f, width: 0.22f);
    public static readonly WeaponPose StaffGuard = Pose(P(0.34f, 1.1f, 0.3f), D(0.05f, 1f, 0.12f), twist: -10f, lean: 2f, drop: 0.02f);
    /// <summary>Standing with no one near: a looser guard, the blade up and ahead.</summary>
    public static readonly WeaponPose Rest = Pose(P(0.24f, 0.97f, 0.27f), D(0f, 0.55f, 0.83f));
    /// <summary>Running: the blade up and ahead, a little to the side, clear of the face.</summary>
    public static readonly WeaponPose Carry = Pose(P(0.25f, 1.0f, 0.22f), D(0.08f, 0.66f, 0.74f));
    public static readonly WeaponPose Block = Pose(P(0.24f, 1.18f, 0.42f), D(-0.82f, 0.5f, 0.22f), twist: -4f, lean: 8f, drop: 0.14f, off: P(-0.2f, 1.34f, 0.4f));
    /// <summary>What the simulation holds during a dodge, for the move that comes out of it; what is seen is a roll. Drawn back at the hip, ready for the thrust.</summary>
    public static readonly WeaponPose Dash = Pose(P(0.36f, 1.02f, 0f), D(0.05f, 0.1f, 1f), twist: -10f, lean: 20f, drop: 0.26f, off: P(-0.3f, 1.05f, 0.3f), lead: 0.3f, trail: 0.36f);
    /// <summary>Knocked open: arms thrown wide. The lean comes from the direction of the hit.</summary>
    public static readonly WeaponPose Reeling = Pose(P(0.52f, 1.06f, 0.08f), D(0.75f, 0.3f, -0.4f), twist: -20f, lean: -8f, drop: 0.1f, off: P(-0.5f, 1.15f, 0.1f), lead: 0.24f, trail: 0.26f);

    /// <summary>Run through: folded over the blade, one hand at it, the other forgotten at the side.</summary>
    public static readonly WeaponPose Skewered = Pose(P(0.46f, 0.74f, 0.02f), D(0.62f, -0.45f, -0.55f), lean: 26f, drop: 0.14f, off: P(-0.04f, 1f, 0.34f), shift: -0.06f, lead: 0.1f, trail: 0.3f);

    // ------------------------------------------------------------ The player

    private static readonly HitProfile Light = new() { Damage = 12f, PoiseDamage = 22f, HitStop = 0.06f, Knockback = 3.2f, Stagger = 0.5f, Trauma = 0.22f, EnergyGain = 0.34f };

    /// <summary>First: a cut down from the right shoulder.</summary>
    public static readonly MoveDefinition Slash = new()
    {
        Id = "slash",
        Name = "Slash",
        Duration = 0.54f,
        Hit = Light,
        ActiveStart = 0.095f, ActiveEnd = 0.2f,
        LungeStart = 0.03f, LungeEnd = 0.17f, Lunge = 0.7f, LungeMax = 2.6f,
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
        Id = "backhand",
        Name = "Backhand",
        Duration = 0.56f,
        Hit = Light with { Damage = 13f, Knockback = 3.4f },
        ActiveStart = 0.085f, ActiveEnd = 0.2f,
        LungeStart = 0.02f, LungeEnd = 0.16f, Lunge = 0.7f, LungeMax = 2.6f,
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

    /// <summary>Third: a full spin that clears everyone around.</summary>
    public static readonly MoveDefinition Whirl = new()
    {
        Id = "whirl",
        Name = "Whirl",
        Duration = 0.74f,
        Hit = Light with { Damage = 20f, PoiseDamage = 34f, HitStop = 0.085f, Knockback = 6.5f, Stagger = 0.7f, Trauma = 0.38f, Lift = 3.2f },
        ActiveStart = 0.13f, ActiveEnd = 0.34f, Thickness = 0.24f,
        LungeStart = 0.05f, LungeEnd = 0.28f, Lunge = 0.9f, LungeMax = 2.8f,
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
        Id = "overhead",
        Name = "Overhead",
        Duration = 0.92f,
        Hit = new() { Damage = 32f, PoiseDamage = 70f, HitStop = 0.13f, Knockback = 7f, Stagger = 0.95f, Trauma = 0.6f, Lift = 4.5f, EnergyGain = 0.7f },
        ActiveStart = 0.27f, ActiveEnd = 0.38f, Thickness = 0.24f,
        LungeStart = 0.19f, LungeEnd = 0.35f, Lunge = 0.9f, LungeMax = 2.8f,
        TurnUntil = 0.27f,
        CancelToAttack = 0.58f, CancelToDodge = 0.48f, CancelToMove = 0.66f,
        ChargeAt = 0.2f,
        ShockAt = 0.36f, ShockRadius = 2.3f, ShockAhead = 1.5f,
        Shock = new() { Damage = 10f, PoiseDamage = 30f, HitStop = 0.05f, Knockback = 6f, Stagger = 0.6f, Trauma = 0f, Lift = 4f, Ranged = true },
        OverTheTop = true,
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
        Id = "thrust",
        Name = "Thrust",
        Duration = 0.56f,
        Hit = Light with { Damage = 18f, PoiseDamage = 30f, HitStop = 0.08f, Knockback = 5f, Trauma = 0.32f },
        ActiveStart = 0.08f, ActiveEnd = 0.21f, Thickness = 0.26f,
        LungeStart = 0.05f, LungeEnd = 0.2f, Lunge = 2f, LungeMax = 4.2f, StandOff = 1.45f,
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

    /// <summary>
    /// On someone left open: run through, held a beat, and cut down by a full turn. The fields that find hits
    /// stay empty, as the target is held where the blow will be.
    /// </summary>
    public static readonly MoveDefinition Finisher = new()
    {
        Id = "finisher",
        Name = "Finisher",
        Duration = 1.3f,
        Hit = new() { Damage = 150f, PoiseDamage = 0f, HitStop = 0.13f, Knockback = 10f, Stagger = 1.4f, Trauma = 0.8f, Lift = 5f, EnergyGain = 1f, Unblockable = true, Finishing = true },
        LungeStart = 0.06f, LungeEnd = 0.2f, Lunge = 0f, LungeMax = 3f, StandOff = 1.05f,
        TurnUntil = 0.06f, TurnRateDegrees = 2400f,
        StabAt = 0.19f, BlowAt = 0.83f,
        CancelToAttack = 1.02f, CancelToDodge = 0.98f, CancelToMove = 1.05f,
        Keys =
        [
            new(0.1f, Pose(P(0.36f, 1.08f, -0.2f), D(-0.05f, 0.08f, 1f), twist: -50f, lean: 8f, drop: 0.2f), Ease.OutStrong),
            new(0.19f, Pose(P(0.06f, 1.04f, 0.62f), D(-0.03f, 0.06f, 1f), twist: 26f, lean: 20f, drop: 0.22f, shift: 0.12f, rightLeads: true, lead: 0.46f, trail: 0.44f), Ease.In),
            new(0.52f, Pose(P(0.05f, 0.98f, 0.56f), D(-0.03f, 0.1f, 1f), twist: 32f, lean: 13f, drop: 0.16f, grip: 1f, shift: 0.14f, rightLeads: true, lead: 0.46f, trail: 0.44f), Ease.OutStrong),
            new(0.66f, Pose(P(0.44f, 1.14f, -0.24f), D(0.3f, 0.08f, 0.8f), twist: -58f, lean: 6f, drop: 0.24f, spin: -18f, lead: 0.34f, trail: 0.36f), Ease.In),
            new(0.75f, Pose(P(0.46f, 1.2f, 0.34f), D(0.7f, 0.02f, 0.7f), twist: -14f, lean: 12f, drop: 0.22f, spin: 105f, off: P(-0.5f, 1.2f, -0.1f)), Ease.In),
            new(0.86f, Pose(P(0.16f, 1.22f, 0.56f), D(-0.35f, 0.08f, 0.93f), twist: 26f, lean: 14f, drop: 0.2f, spin: 345f, off: P(-0.5f, 1.2f, -0.1f), rightLeads: true, lead: 0.4f, trail: 0.4f), Ease.Linear),
            new(1.02f, Pose(P(-0.42f, 1.36f, 0.2f), D(-0.85f, 0.4f, -0.2f), twist: 52f, lean: 12f, drop: 0.2f, spin: 360f, rightLeads: true, lead: 0.42f, trail: 0.42f), Ease.Out),
            new(1.3f, Guard with { Spin = MathHelper.TwoPi }, Ease.InOut),
        ],
    };

    /// <summary>A bolt thrown from the free hand.</summary>
    public static readonly MoveDefinition CastBolt = new()
    {
        Id = "cast_bolt",
        Name = "Bolt",
        Duration = 0.46f,
        Hit = new() { Damage = 26f, PoiseDamage = 45f, HitStop = 0.05f, Knockback = 6f, Stagger = 0.7f, Trauma = 0.35f, Lift = 3.5f, Ranged = true },
        Lunge = 0f, LungeMax = 0f, TurnUntil = 0.14f,
        CastAt = 0.12f,
        Shot = new() { Speed = 24f, Homing = 7f, Life = 1.4f, Color = new Vector3(0.35f, 0.8f, 1.6f), FromFreeHand = true },
        CancelToAttack = 0.22f, CancelToDodge = 0.18f, CancelToMove = 0.28f,
        Clip = new("cast_left", (0.06f, 0.52f), (0.12f, 0.86f), (0.16f, 1f), (0.28f, 1.3f)),
        OpenHand = true,
        Keys =
        [
            new(0.09f, Pose(P(0.4f, 1f, 0.05f), D(0.5f, 0.2f, -0.6f), twist: 34f, lean: 0f, off: P(-0.36f, 1.3f, -0.12f)), Ease.Out),
            new(0.15f, Pose(P(0.44f, 1f, -0.05f), D(0.55f, 0.15f, -0.7f), twist: -34f, lean: 10f, off: P(-0.06f, 1.36f, 0.66f), shift: 0.05f), Ease.In),
            new(0.28f, Pose(P(0.44f, 1f, -0.05f), D(0.55f, 0.15f, -0.7f), twist: -36f, lean: 10f, off: P(-0.06f, 1.4f, 0.64f), shift: 0.05f), Ease.Out),
            new(0.46f, Guard, Ease.InOut),
        ],
    };

    /// <summary>The free fist driven into the ground, the sword held clear behind: a wave of force all round.</summary>
    public static readonly MoveDefinition Nova = new()
    {
        Id = "nova",
        Name = "Nova",
        Duration = 0.86f,
        Hit = new() { Damage = 0f, HitStop = 0.1f },
        Lunge = 0f, LungeMax = 0f,
        Armoured = true,
        CancelToAttack = 0.56f, CancelToDodge = 0.5f, CancelToMove = 0.62f,
        ShockAt = 0.3f, ShockAhead = 0f, ShockRadius = 5.2f,
        Shock = new() { Damage = 34f, PoiseDamage = 100f, HitStop = 0.12f, Knockback = 11f, Stagger = 1.1f, Trauma = 0.75f, Lift = 6.5f, Ranged = true, Unblockable = true },
        Clip = new("ground_slam", (0.09f, 1.28f), (0.2f, 1.48f), (0.3f, 1.8f), (0.56f, 2.2f)),
        Keys =
        [
            new(0.1f, Pose(default, D(0.7f, 0.35f, 0.3f)), Ease.OutStrong),
            new(0.3f, Pose(default, D(0.6f, 0.3f, -0.75f)), Ease.In),
            new(0.56f, Pose(default, D(0.55f, 0.38f, -0.75f)), Ease.Out),
            new(0.86f, Guard, Ease.InOut),
        ],
    };

    // ------------------------------------------------------------ Enemies: slower wind-ups, held long enough to read

    public static readonly MoveDefinition RaiderChop = new()
    {
        Id = "raider_chop",
        Name = "Raider chop",
        Duration = 1.3f,
        Hit = new() { Damage = 12f, PoiseDamage = 25f, HitStop = 0.07f, Knockback = 5f, Stagger = 0.4f, Trauma = 0.4f },
        ActiveStart = 0.6f, ActiveEnd = 0.72f, Thickness = 0.14f,
        LungeStart = 0.52f, LungeEnd = 0.68f, Lunge = 1f, LungeMax = 1.7f, StandOff = 1.2f,
        TurnUntil = 0.52f, TurnRateDegrees = 420f,
        TelegraphAt = 0.24f,
        CancelToAttack = 9f, CancelToDodge = 9f, CancelToMove = 9f,
        Keys =
        [
            new(0.34f, Pose(P(0.44f, 1.68f, -0.1f), D(0.35f, 0.65f, -0.65f), twist: -46f, lean: -8f, drop: 0.06f), Ease.Out),
            new(0.56f, Pose(P(0.46f, 1.72f, -0.16f), D(0.35f, 0.5f, -0.78f), twist: -54f, lean: -11f, drop: 0.04f), Ease.Out),
            new(0.64f, Pose(P(0.12f, 1.3f, 0.56f), D(0.2f, 0.1f, 0.97f), twist: 4f, lean: 18f, drop: 0.14f, rightLeads: true, lead: 0.36f, trail: 0.32f), Ease.In),
            new(0.7f, Pose(P(-0.34f, 0.9f, 0.34f), D(-0.88f, -0.35f, 0.3f), twist: 42f, lean: 24f, drop: 0.2f, rightLeads: true, lead: 0.38f, trail: 0.34f), Ease.Linear),
            new(1.0f, Pose(P(-0.38f, 0.86f, 0.22f), D(-0.88f, -0.4f, -0.05f), twist: 46f, lean: 24f, drop: 0.2f, rightLeads: true, lead: 0.38f, trail: 0.34f), Ease.Out),
            new(1.3f, Guard, Ease.InOut),
        ],
    };

    public static readonly MoveDefinition RaiderSweep = new()
    {
        Id = "raider_sweep",
        Name = "Raider sweep",
        Duration = 1.35f,
        Hit = new() { Damage = 10f, PoiseDamage = 25f, HitStop = 0.07f, Knockback = 5f, Stagger = 0.4f, Trauma = 0.35f },
        ActiveStart = 0.7f, ActiveEnd = 0.84f, Thickness = 0.16f,
        LungeStart = 0.58f, LungeEnd = 0.8f, Lunge = 1.5f, LungeMax = 2.6f, StandOff = 1.2f,
        TurnUntil = 0.6f, TurnRateDegrees = 420f,
        TelegraphAt = 0.3f,
        CancelToAttack = 9f, CancelToDodge = 9f, CancelToMove = 9f,
        Keys =
        [
            new(0.4f, Pose(P(-0.44f, 1.2f, 0.08f), D(-0.65f, 0.25f, -0.7f), twist: 54f, lean: 10f, drop: 0.16f), Ease.Out),
            new(0.66f, Pose(P(-0.46f, 1.2f, 0.02f), D(-0.6f, 0.25f, -0.76f), twist: 60f, lean: 12f, drop: 0.2f), Ease.Out),
            new(0.75f, Pose(P(0.02f, 1.18f, 0.58f), D(-0.05f, 0.05f, 1f), twist: 6f, lean: 16f, drop: 0.16f, lead: 0.4f, trail: 0.34f), Ease.In),
            new(0.82f, Pose(P(0.5f, 1.12f, 0.26f), D(0.95f, 0.1f, 0.1f), twist: -40f, lean: 12f, drop: 0.14f, lead: 0.4f, trail: 0.34f), Ease.Linear),
            new(1.05f, Pose(P(0.52f, 1.08f, 0.1f), D(0.85f, 0.1f, -0.45f), twist: -46f, lean: 10f, drop: 0.12f, lead: 0.4f, trail: 0.34f), Ease.Out),
            new(1.35f, Guard, Ease.InOut),
        ],
    };

    /// <summary>The brute's hammer, overhead: unblockable, with a shockwave. Dodge it.</summary>
    public static readonly MoveDefinition BruteSlam = new()
    {
        Id = "brute_slam",
        Name = "Brute slam",
        Duration = 2.1f,
        Hit = new() { Damage = 30f, PoiseDamage = 80f, HitStop = 0.13f, Knockback = 10f, Stagger = 0.9f, Trauma = 0.8f, Unblockable = true },
        ActiveStart = 0.98f, ActiveEnd = 1.1f, Thickness = 0.3f,
        LungeStart = 0.86f, LungeEnd = 1.05f, Lunge = 1.2f, LungeMax = 2.2f, StandOff = 1.7f,
        TurnUntil = 0.84f, TurnRateDegrees = 240f,
        TelegraphAt = 0.4f,
        Armoured = true,
        CancelToAttack = 9f, CancelToDodge = 9f, CancelToMove = 9f,
        ShockAt = 1.08f, ShockAhead = 1.6f, ShockRadius = 2.9f,
        Shock = new() { Damage = 14f, PoiseDamage = 60f, HitStop = 0.06f, Knockback = 8f, Stagger = 0.6f, Trauma = 0.4f, Unblockable = true, Ranged = true },
        OverTheTop = true,
        Clip = new("overhead", (0.3f, 0.35f), (0.55f, 0.6f), (0.94f, 0.84f), (1.02f, 0.98f), (1.08f, 1.12f), (1.65f, 1.66f)),
        Keys =
        [
            new(0.5f, Pose(P(0.16f, 1.8f, -0.06f), D(0.1f, 0.6f, -0.75f), twist: -20f, lean: -12f, drop: 0.04f, grip: 1f, width: 0.24f), Ease.InOut),
            new(0.94f, Pose(P(0.14f, 1.86f, -0.16f), D(0.05f, 0.35f, -0.93f), twist: -24f, lean: -18f, drop: 0f, grip: 1f, width: 0.24f), Ease.Out),
            new(0.99f, Pose(default, D(0f, 0.75f, -0.66f), grip: 1f), Ease.Linear),
            new(1.015f, Pose(default, D(0f, 1.0f, -0.1f), grip: 1f), Ease.Linear),
            new(1.045f, Pose(default, D(0f, 0.7f, 0.7f), grip: 1f), Ease.Linear),
            new(1.08f, Pose(default, D(0f, -0.25f, 0.97f), grip: 1f), Ease.Linear),
            new(1.65f, Pose(P(0.02f, 0.76f, 0.6f), D(0f, -0.4f, 0.92f), lean: 44f, drop: 0.34f, grip: 1f, width: 0.24f, rightLeads: true, lead: 0.46f, trail: 0.4f), Ease.OutStrong),
            new(2.1f, HeavyGuard, Ease.InOut),
        ],
    };

    /// <summary>The brute's level swing: slow, wide, and it can be parried.</summary>
    public static readonly MoveDefinition BruteSwing = new()
    {
        Id = "brute_swing",
        Name = "Brute swing",
        Duration = 1.75f,
        Hit = new() { Damage = 20f, PoiseDamage = 60f, HitStop = 0.1f, Knockback = 9f, Stagger = 0.7f, Trauma = 0.6f },
        ActiveStart = 0.82f, ActiveEnd = 0.98f, Thickness = 0.28f,
        LungeStart = 0.7f, LungeEnd = 0.94f, Lunge = 1.2f, LungeMax = 2.2f, StandOff = 1.6f,
        TurnUntil = 0.72f, TurnRateDegrees = 260f,
        TelegraphAt = 0.36f,
        Armoured = true,
        CancelToAttack = 9f, CancelToDodge = 9f, CancelToMove = 9f,
        Keys =
        [
            new(0.46f, Pose(P(0.5f, 1.2f, -0.12f), D(0.6f, 0.2f, -0.75f), twist: -54f, lean: 6f, drop: 0.14f, width: 0.24f), Ease.InOut),
            new(0.78f, Pose(P(0.48f, 1.24f, -0.2f), D(0.5f, 0.2f, -0.85f), twist: -64f, lean: 4f, drop: 0.16f, width: 0.24f), Ease.Out),
            new(0.88f, Pose(P(0.14f, 1.14f, 0.56f), D(0.25f, 0f, 0.97f), twist: 0f, lean: 18f, drop: 0.2f, width: 0.24f, rightLeads: true, lead: 0.44f, trail: 0.38f), Ease.In),
            new(0.96f, Pose(P(-0.38f, 1.1f, 0.34f), D(-0.95f, 0f, 0.25f), twist: 46f, lean: 20f, drop: 0.2f, width: 0.24f, rightLeads: true, lead: 0.44f, trail: 0.38f), Ease.Linear),
            new(1.3f, Pose(P(-0.44f, 1.06f, 0.1f), D(-0.85f, 0f, -0.5f), twist: 56f, lean: 18f, drop: 0.2f, width: 0.24f, rightLeads: true, lead: 0.44f, trail: 0.38f), Ease.Out),
            new(1.75f, HeavyGuard, Ease.InOut),
        ],
    };

    public static readonly MoveDefinition HexBolt = new()
    {
        Id = "hex_bolt",
        Name = "Hex bolt",
        Duration = 1.4f,
        Hit = new() { Damage = 11f, PoiseDamage = 25f, HitStop = 0.05f, Knockback = 4f, Stagger = 0.35f, Trauma = 0.35f, Ranged = true },
        Lunge = 0f, LungeMax = 0f, TurnUntil = 0.8f, TurnRateDegrees = 360f,
        TelegraphAt = 0.3f, CastAt = 0.86f,
        Shot = new() { Speed = 9.5f, Homing = 0.9f, Life = 3f, Color = new Vector3(0.6f, 1.5f, 0.45f) },
        CancelToAttack = 9f, CancelToDodge = 9f, CancelToMove = 9f,
        Clip = new("cast_right", (0.2f, 0f), (0.8f, 0.58f), (0.88f, 0.92f), (1.1f, 1.3f)),
        Keys =
        [
            new(0.5f, Pose(P(0.26f, 1.52f, 0.1f), D(0.1f, 0.95f, -0.25f), twist: -26f, lean: -8f, drop: 0f, off: P(-0.3f, 1.4f, 0.35f)), Ease.InOut),
            new(0.8f, Pose(P(0.28f, 1.6f, 0f), D(0.1f, 0.85f, -0.5f), twist: -32f, lean: -11f, drop: 0f, off: P(-0.3f, 1.46f, 0.36f)), Ease.Out),
            new(0.88f, Pose(P(0.14f, 1.34f, 0.56f), D(0f, 0.45f, 0.9f), twist: 12f, lean: 14f, drop: 0.1f, off: P(-0.36f, 1.1f, 0f)), Ease.In),
            new(1.1f, Pose(P(0.14f, 1.28f, 0.54f), D(0f, 0.4f, 0.92f), twist: 14f, lean: 14f, drop: 0.1f, off: P(-0.36f, 1.1f, 0f)), Ease.Out),
            new(1.4f, StaffGuard, Ease.InOut),
        ],
    };

    /// <summary>Every move, by ID.</summary>
    public static readonly Definitions<MoveDefinition> Moves = new(
        Slash, Backhand, Whirl, Overhead, Thrust, Finisher, CastBolt, Nova, RaiderChop, RaiderSweep, BruteSlam, BruteSwing, HexBolt);

    static MoveLibrary()
    {
        // The chain: any light flows into the next, and any of them into the overhead.
        Slash.NextLight = Backhand;
        Backhand.NextLight = Whirl;
        Whirl.NextLight = Slash;
        Thrust.NextLight = Backhand;
        Overhead.NextLight = Slash;
        CastBolt.NextLight = Slash;
        Nova.NextLight = Slash;
        Finisher.NextLight = Slash;
        foreach (var move in (MoveDefinition[])[Slash, Backhand, Whirl, Thrust, Overhead, CastBolt, Nova, Finisher])
            move.NextHeavy = Overhead;
    }
}

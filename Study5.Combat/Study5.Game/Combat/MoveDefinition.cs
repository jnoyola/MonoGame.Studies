using Microsoft.Xna.Framework;

namespace Study5.Game.Combat;

/// <summary>What one hit does to whoever it lands on; shared by melee moves, shockwaves and spells.</summary>
public sealed record HitProfile
{
    public float Damage = 10f;
    /// <summary>Taken from the victim's poise; at zero it staggers (Dark Souls' and Monster Hunter's poise).</summary>
    public float PoiseDamage = 20f;
    /// <summary>Seconds both fighters freeze on contact.</summary>
    public float HitStop = 0.06f;
    /// <summary>Speed the victim is pushed at, metres per second, dying away over a few tenths of a second.</summary>
    public float Knockback = 4f;
    /// <summary>Seconds a staggered victim can't act.</summary>
    public float Stagger = 0.45f;
    /// <summary>How hard the camera is shaken, 0 to 1 (trauma).</summary>
    public float Trauma = 0.25f;
    /// <summary>Upward speed a killed victim is thrown with.</summary>
    public float Lift = 2f;
    /// <summary>Can't be blocked or parried: dodge it. Telegraphed in red.</summary>
    public bool Unblockable;
    /// <summary>A spell: no weapon to clash with, so parrying one doesn't stagger its caster.</summary>
    public bool Ranged;
    /// <summary>Energy a fighter who has any gains for landing it.</summary>
    public float EnergyGain;
    /// <summary>A finisher's last blow: the only one that lands on someone held, and it slows time.</summary>
    public bool Finishing;
}

/// <summary>How a cast spell flies; what it does on landing is its move's <see cref="MoveDefinition.Hit"/>.</summary>
public sealed record ShotDefinition
{
    /// <summary>Metres per second, and seconds before it dies out.</summary>
    public required float Speed, Life;
    /// <summary>How fast it turns toward its target, radians per second.</summary>
    public required float Homing;
    public float Radius = 0.22f;
    /// <summary>The light it gives; past 1 it blooms.</summary>
    public required Vector3 Color;
    /// <summary>Thrown from the free hand; else from the weapon.</summary>
    public bool FromFreeHand;
}

/// <summary>
/// An attack, as data: its weapon path, when it hits, how it carries the fighter forward, and when it may
/// be cut short into what. Everything a designer tunes, and no behaviour; players and enemies use the
/// same (Unreal's animation montages with notify windows; Street Fighter's startup, active, recovery).
/// </summary>
public sealed class MoveDefinition : IDefinition
{
    public required string Id { get; init; }
    /// <summary>What it is called, for people: may change, or be shared.</summary>
    public required string Name;
    /// <summary>The weapon's path as written.</summary>
    public required PoseKey[] Keys;
    /// <summary>
    /// The weapon's path as fought with and drawn: the written keys, or what the content build made of them
    /// (<see cref="WeaponPaths"/>).
    /// </summary>
    public PoseKey[] Path { get => field ?? Keys; internal set; }
    /// <summary>
    /// The clip that moves the body, if there is one. Of the written keys, only the weapon's direction and
    /// the grip then count, and where the hands go is read from the clip when the content is built.
    /// </summary>
    public ClipTrack? Clip;
    /// <summary>The free hand is open, to cast with.</summary>
    public bool OpenHand;
    public required float Duration;
    public required HitProfile Hit;

    /// <summary>The seconds between which the weapon hurts. None when the end is 0.</summary>
    public float ActiveStart, ActiveEnd;
    /// <summary>Both hands bring the weapon down over the head, its edge turned to that arc.</summary>
    public bool OverTheTop;
    /// <summary>How far off the weapon's line still counts: hits are more generous than they look.</summary>
    public float Thickness = 0.16f;

    /// <summary>The step into the attack, seconds between which it moves.</summary>
    public float LungeStart, LungeEnd;
    /// <summary>Metres stepped with nothing to aim at, and the most it stretches to reach a target.</summary>
    public float Lunge = 0.6f, LungeMax = 2.2f;
    /// <summary>The distance between the two fighters' centres the lunge aims to end at.</summary>
    public float StandOff = 1.35f;
    /// <summary>The attack turns toward its target until here; after that it is committed.</summary>
    public float TurnUntil = 0.1f;
    public float TurnRateDegrees = 1440f;

    /// <summary>From here a buffered attack follows on, a dodge or block cuts in, and moving does.</summary>
    public float CancelToAttack, CancelToDodge, CancelToMove;
    public MoveDefinition? NextLight, NextHeavy;

    /// <summary>Holding the button pauses the move here, up to a time, for up to a multiple of the damage.</summary>
    public float ChargeAt = -1f, ChargeTime = 0.7f, ChargeDamage = 2.2f;

    /// <summary>A shockwave on the ground: when, how far ahead, how wide, and what it does.</summary>
    public float ShockAt = -1f, ShockAhead = 1.4f, ShockRadius = 2.2f;
    public HitProfile? Shock;

    /// <summary>When the wind-up's warning glint shows; none below 0.</summary>
    public float TelegraphAt = -1f;
    /// <summary>When the spell leaves the hand, none below 0, and the spell.</summary>
    public float CastAt = -1f;
    public ShotDefinition? Shot;
    /// <summary>
    /// A finisher's two beats: when it runs its target through, and when the last blow lands. Its target is
    /// held for it, so it hits by the clock instead of by the blade's path.
    /// </summary>
    public float StabAt = -1f, BlowAt = -1f;
    public bool Finisher => BlowAt >= 0f;
    /// <summary>Hits don't interrupt it, though they still wear its poise down.</summary>
    public bool Armoured;
}

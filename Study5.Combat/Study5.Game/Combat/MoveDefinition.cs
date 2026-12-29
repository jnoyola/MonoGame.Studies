namespace Study5.Game.Combat;

/// <summary>
/// An attack, as data: its weapon path, when it cuts, how it carries the fighter forward, and when it may
/// be cut short into what. Everything a designer tunes, and no behaviour (Unreal's animation montages with
/// notify windows; Street Fighter's startup, active, recovery).
/// </summary>
public sealed class MoveDefinition
{
    public required string Name;
    public required PoseKey[] Keys;
    /// <summary>
    /// The clip that moves the body, if there is one. Of the keys, only the weapon's direction and the grip
    /// then count, and where the hands go is read from the clip at load (<see cref="Presentation.ClipBaker"/>).
    /// </summary>
    public ClipTrack? Clip;
    public required float Duration;

    /// <summary>The seconds between which the weapon cuts.</summary>
    public required float ActiveStart, ActiveEnd;
    /// <summary>A heavy blow, to the ear.</summary>
    public bool Heavy;
    /// <summary>Both hands bring the weapon down over the head, its edge turned to that arc.</summary>
    public bool OverTheTop;

    /// <summary>The step into the attack: seconds between which it moves, and metres.</summary>
    public float LungeStart, LungeEnd;
    public float Lunge = 0.6f;
    /// <summary>The attack turns the way the player pushes until here; after that it is committed.</summary>
    public float TurnUntil = 0.1f;
    public float TurnRateDegrees = 1440f;

    /// <summary>From here a buffered attack follows on, a dodge or block cuts in, and moving does.</summary>
    public float CancelToAttack, CancelToDodge, CancelToMove;
    public MoveDefinition? NextLight, NextHeavy;

    /// <summary>Holding the button pauses the move here, up to a time.</summary>
    public float ChargeAt = -1f, ChargeTime = 0.7f;

    /// <summary>The blow shakes the ground: when, how far ahead and how wide.</summary>
    public float ShockAt = -1f, ShockAhead = 1.4f, ShockRadius = 2.2f;
}

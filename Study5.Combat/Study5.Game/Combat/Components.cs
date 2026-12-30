using System.Runtime.CompilerServices;
using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

// The components of a fighter. The player and every enemy are the same entity with the same components and
// go through the same systems; only who fills in FighterIntent differs (PlayerControls, DemoPlayer or
// EnemyBrainSystem). Movement's own (CharacterBody, CharacterCommand) are Study 3's, unchanged in role.

/// <summary>Killed, and how long ago: out of every fighting system, left to its ragdoll until it fades.</summary>
public struct Dead
{
    public float Age;
}

/// <summary>The body one step earlier: frames draw between the two.</summary>
public struct PreviousBody
{
    public CharacterBody Value;
}

/// <summary>What kind of fighter this is: its shared, read-only data.</summary>
public struct Fighter
{
    public FighterDefinition Definition;
    /// <summary>Fighters only hit those of another side.</summary>
    public Side Side;
}

/// <summary>Whom a fighter fights for. Not who plays it: that is <see cref="PlayerControlled"/>.</summary>
public enum Side : byte { Hero, Enemy }

/// <summary>Marks the fighter the player plays: whose hits build the combo, and whose hurt is the player's.</summary>
public struct PlayerControlled;

/// <summary>What a fighter wants to do this step. Presses are true for one step; the action system buffers them.</summary>
public struct FighterIntent
{
    public bool Light, Heavy, Dodge, Bolt, Nova;
    public bool HeavyHeld, BlockHeld;
    /// <summary>A particular move to start, for brains; the player's come from the buttons and the chain.</summary>
    public MoveDefinition? Move;
    /// <summary>Where the fighter means to go or strike, on the ground (X, Z); zero for no preference.</summary>
    public Vector2 Direction;
    /// <summary>Who it is fighting: faced while moving, and aimed at first.</summary>
    public Entity Target;
    public bool HasTarget;
}

/// <summary>
/// A fighter's own clock. Hit stop freezes it and slow motion scales it, for that fighter alone, so every
/// system just advances by <see cref="Dt"/> (Unreal's CustomTimeDilation is the same idea, per actor).
/// </summary>
public struct LocalClock
{
    public float Freeze;
    /// <summary>This step's time for this fighter: 0 while frozen.</summary>
    public float Dt;
}

/// <summary>Held: caught in someone's finisher, whose <see cref="ActionState.Target"/> it is.</summary>
public enum ActionKind : byte { Free, Attack, Dodge, Block, Stagger, Held }

public enum BufferedPress : byte { None, Light, Heavy, Dodge, Bolt, Nova }

/// <summary>The fighters one swing has already hit, so it hits each once.</summary>
[InlineArray(Capacity)]
public struct HitList
{
    public const int Capacity = 16;
    private Entity _element0;
}

/// <summary>What a fighter is doing: one action at a time, its clock, and the press waiting to follow it.</summary>
public struct ActionState
{
    public ActionKind Kind;
    public MoveDefinition? Move;
    public float Time, PreviousTime;
    /// <summary>The pose the action began from, and the pose now.</summary>
    public WeaponPose From, Pose;
    /// <summary>The pose one step earlier: the blade is swept, and frames drawn, between the two.</summary>
    public WeaponPose PreviousPose;

    public BufferedPress Buffered;
    public float BufferTime;

    /// <summary>Where a dodge set off from: an attack that lands there in time was dodged, not missed.</summary>
    public Vector3 DodgedFrom;
    public Vector2 LungeDirection;
    public float LungeDistance;
    public Entity Target;
    public bool HasTarget;

    public float Charge;
    public bool ChargeReleased;
    public float DamageScale;

    public HitList Hits;
    public int HitCount;
    public bool ShockDone, CastDone, TelegraphDone;

    /// <summary>Stagger: its length. Dodge: whether it has already been rewarded.</summary>
    public float Length;
    public bool Rewarded;

    public bool AlreadyHit(Entity entity)
    {
        for (int i = 0; i < HitCount; ++i)
        {
            if (Hits[i] == entity)
                return true;
        }
        return false;
    }

    public void AddHit(Entity entity)
    {
        if (HitCount < HitList.Capacity)
            Hits[HitCount++] = entity;
    }
}

/// <summary>Health and poise.</summary>
public struct Vitals
{
    public float Health, MaxHealth;
    public float Poise, MaxPoise;
    /// <summary>Seconds since the last hit: poise refills after a pause.</summary>
    public float SinceHit;
    /// <summary>Seconds nothing can hurt this fighter: spawning, or just after being hit.</summary>
    public float Mercy;
    /// <summary>Seconds left in which this fighter, staggered, can be finished: after a parry or when its poise breaks.</summary>
    public float Open;
}

/// <summary>Spell energy, in pips; earned by landing hits.</summary>
public struct Energy
{
    public float Value, Max;
}

/// <summary>The push from the last hit, dying away; added to however else the fighter moves.</summary>
public struct Knockback
{
    public Vector2 Velocity;
}

/// <summary>Whom the player has locked on to; on the player's entity.</summary>
public struct LockOn
{
    public Entity Target;
    public bool Active;
    /// <summary>A look flick that changes target waits for the last to end.</summary>
    public bool Flicked;
}

/// <summary>A spell in flight: an entity of its own.</summary>
public struct Projectile
{
    public Vector3 Position, PreviousPosition, Velocity;
    public Entity Owner, Target;
    public bool HasTarget;
    public Side Side;
    /// <summary>The move that cast it: how it flies, and what it does on landing.</summary>
    public MoveDefinition Move;
    public float Age;

    public readonly ShotDefinition Shot => Move.Shot!;
}

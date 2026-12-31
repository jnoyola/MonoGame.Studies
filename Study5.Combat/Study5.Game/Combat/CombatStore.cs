using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

/// <summary>A weapon, shockwave or spell touched a fighter; <see cref="Systems.DamageSystem"/> decides what comes of it.</summary>
public struct HitEvent
{
    public Entity Attacker, Victim;
    public HitProfile Profile;
    public Vector3 Point;
    /// <summary>The way the victim is pushed, level and unit length.</summary>
    public Vector3 Direction;
    /// <summary>The way the weapon was travelling: sparks and the camera's kick follow it.</summary>
    public Vector3 Swing;
    public float DamageScale;
}

public enum CueKind : byte
{
    Swing, HeavySwing, Hit, HeavyHit, Block, Parry, Kill, Shock, Nova, Dodge, PerfectDodge, Telegraph, TelegraphUnblockable,
    Charged, Cast, BoltHit, Spawn, WaveStart, WaveClear, PlayerDown, NoEnergy, Finisher, FinisherStab,
}

/// <summary>
/// Something happened that the player should see, hear or feel. The simulation only reports it; effects,
/// camera, sound and HUD each decide what to make of it (Unreal's gameplay cues), so any of them can be
/// switched off without touching the fight.
/// </summary>
public struct Cue
{
    public CueKind Kind;
    public Vector3 Position, Direction, Swing;
    /// <summary>Damage dealt, or a size, by kind.</summary>
    public float Amount;
    /// <summary>How hard it should shake the camera, 0 to 1.</summary>
    public float Trauma;
    /// <summary>The fighter it is about: hit, warned of, or acting.</summary>
    public Entity Subject;
    public bool ByPlayer, OnPlayer;
}

/// <summary>The techniques that can be switched off to compare.</summary>
public sealed class CombatSettings
{
    public bool HitStop = true;
    public bool Buffering = true;
    public bool Cancels = true;
    public bool AimAssist = true;
    public bool SlowMotion = true;

    /// <summary>How long an early press waits for its chance (Street Fighter's and Devil May Cry's input buffer).</summary>
    public float BufferTime = 0.28f;

    public float DodgeTime = 0.42f;
    public float DodgeSpeed = 12.5f;
    /// <summary>The dodge can't be hit between these; an attack met in the first part is a perfect dodge.</summary>
    public float DodgeSafeFrom = 0f, DodgeSafeUntil = 0.3f;
    public float PerfectDodgeUntil = 0.26f;

    /// <summary>A block raised this recently is a parry (Sekiro's deflect, about 0.2 s).</summary>
    public float ParryWindow = 0.2f;
    /// <summary>What still gets through a block.</summary>
    public float BlockLeak = 0.15f;
    public float ParriedStagger = 1.5f;
    /// <summary>How near someone open must be to be finished; the move's step covers the distance.</summary>
    public float FinisherReach = 3.6f;

    /// <summary>Seconds the player can't be hurt after being hit, so two enemies can't lock him down.</summary>
    public float PlayerMercy = 0.7f;
}

/// <summary>
/// The fight's data: the Arch world the fighters and spells live in, the queries over it, and the buffers
/// systems hand each other work through. Everything is sized once, so a step allocates nothing. Data only.
/// </summary>
public sealed class CombatStore : IDisposable
{
    public const int MaxFighters = 128;
    private const int MaxHits = 256, MaxCues = 256, MaxShots = 64;

    public readonly World World = World.Create();
    public readonly CombatSettings Settings = new();

    /// <summary>Fighters still fighting.</summary>
    public readonly QueryDescription Living = new QueryDescription()
        .WithAll<Fighter, ActionState, FighterIntent, CharacterBody, CharacterCommand, LocalClock, Vitals>().WithNone<Dead>();
    public readonly QueryDescription Fallen = new QueryDescription().WithAll<Fighter, LocalClock, Dead>();
    public readonly QueryDescription Brains = new QueryDescription()
        .WithAll<EnemyBrain, Fighter, ActionState, FighterIntent, CharacterBody, CharacterCommand, LocalClock, Vitals>().WithNone<Dead>();
    public readonly QueryDescription Projectiles = new QueryDescription().WithAll<Projectile>();

    public Entity Player;

    /// <summary>The living, gathered at the start of each step: systems that compare fighters in pairs read this.</summary>
    public readonly Entity[] Fighters = new Entity[MaxFighters];
    public int FighterCount;

    /// <summary>This step's hits, from <see cref="Systems.HitDetectionSystem"/> and <see cref="Systems.ProjectileSystem"/>.</summary>
    public readonly HitEvent[] Hits = new HitEvent[MaxHits];
    public int HitCount;

    /// <summary>This step's killing blows, from <see cref="Systems.DamageSystem"/>: how each of the fallen is thrown.</summary>
    public readonly HitEvent[] Deaths = new HitEvent[MaxFighters];
    public int DeathCount;

    /// <summary>Spells cast this step: made into entities once no query is running.</summary>
    public readonly Projectile[] Shots = new Projectile[MaxShots];
    public int ShotCount;

    /// <summary>This frame's cues (a frame may run several steps); presentation reads and clears them.</summary>
    public readonly Cue[] Cues = new Cue[MaxCues];
    public int CueCount;
    /// <summary>How many of each cue there have been since the start, for the measurement tools.</summary>
    public readonly int[] Tally = new int[Enum.GetValues<CueKind>().Length];

    /// <summary>Slow motion for everyone, in real seconds left, and its rate.</summary>
    public float SlowTime, SlowRate = 1f;
    /// <summary>Slow motion for the player's enemies alone, in the player's seconds (Bayonetta's Witch Time).</summary>
    public float WitchTime;
    public const float WitchRate = 0.22f;

    /// <summary>Hits landed by the player without a pause or being hit, for the HUD.</summary>
    public int Combo;
    public float SinceCombo;

    public void AddHit(in HitEvent hit)
    {
        if (HitCount < MaxHits)
            Hits[HitCount++] = hit;
    }

    public void AddCue(in Cue cue)
    {
        ++Tally[(int)cue.Kind];
        if (CueCount < MaxCues)
            Cues[CueCount++] = cue;
    }

    public void AddShot(in Projectile shot)
    {
        if (ShotCount < MaxShots)
            Shots[ShotCount++] = shot;
    }

    /// <summary>Slows everything for a moment of real time; the strongest request wins.</summary>
    public void SlowDown(float seconds, float rate)
    {
        if (!Settings.SlowMotion)
            return;
        SlowRate = SlowTime > 0f ? MathF.Min(SlowRate, rate) : rate;
        SlowTime = MathF.Max(SlowTime, seconds);
    }

    public bool IsAlive(Entity entity) => World.IsAlive(entity) && !World.Has<Dead>(entity);

    /// <summary>Whether this is the fighter the player plays, dead or alive.</summary>
    public bool IsPlayer(Entity entity) => World.IsAlive(entity) && World.Has<PlayerControlled>(entity);

    /// <summary>Whether a fighter could be finished now.</summary>
    public bool IsOpen(Entity entity) => IsAlive(entity) && World.Get<ActionState>(entity).Kind == ActionKind.Stagger && World.Get<Vitals>(entity).Open > 0f;

    /// <summary>In the middle of a finisher: nothing can touch them until its last blow is struck.</summary>
    public static bool IsFinishing(in ActionState action) => action is { Kind: ActionKind.Attack, Move.Finisher: true } && action.Time <= action.Move.BlowAt + 0.1f;

    public static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    public static Vector2 Heading(float yaw) => new(MathF.Sin(yaw), MathF.Cos(yaw));
    public static float YawOf(Vector2 direction) => MathF.Atan2(direction.X, direction.Y);

    public void Dispose() => World.Destroy(World);
}

using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

public enum CueKind : byte { Swing, HeavySwing, Shock, Dodge, Charged }

/// <summary>
/// Something happened that the player should see, hear or feel. The simulation only reports it; effects,
/// camera and sound each decide what to make of it (Unreal's gameplay cues), so any of them can be
/// switched off without touching the fight.
/// </summary>
public struct Cue
{
    public CueKind Kind;
    public Vector3 Position;
    /// <summary>A size, by kind.</summary>
    public float Amount;
    /// <summary>How hard it should shake the camera, 0 to 1.</summary>
    public float Trauma;
}

/// <summary>The techniques that can be switched off to compare.</summary>
public sealed class CombatSettings
{
    public bool Buffering = true;
    public bool Cancels = true;

    /// <summary>How long an early press waits for its chance (Street Fighter's and Devil May Cry's input buffer).</summary>
    public float BufferTime = 0.28f;

    public float DodgeTime = 0.42f;
    public float DodgeSpeed = 12.5f;
}

/// <summary>
/// The fight's data: the Arch world the fighters live in, the query over it, and the cues systems report.
/// Everything is sized once, so a step allocates nothing. Data only.
/// </summary>
public sealed class CombatStore : IDisposable
{
    private const int MaxCues = 64;

    public readonly World World = World.Create();
    public readonly CombatSettings Settings = new();

    public readonly QueryDescription Fighters = new QueryDescription()
        .WithAll<Fighter, ActionState, FighterIntent, CharacterBody, PreviousBody, CharacterCommand>();

    public Entity Player;

    /// <summary>This frame's cues (a frame may run several steps); presentation reads and clears them.</summary>
    public readonly Cue[] Cues = new Cue[MaxCues];
    public int CueCount;

    public void AddCue(in Cue cue)
    {
        if (CueCount < MaxCues)
            Cues[CueCount++] = cue;
    }

    public static Vector2 Heading(float yaw) => new(MathF.Sin(yaw), MathF.Cos(yaw));
    public static float YawOf(Vector2 direction) => MathF.Atan2(direction.X, direction.Y);

    public void Dispose() => World.Destroy(World);
}

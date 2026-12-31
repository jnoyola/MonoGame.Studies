using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

/// <summary>The fighters in this study. All share one model; size, colour, weapon and numbers tell them apart.</summary>
public static class Roster
{
    public static readonly FighterDefinition Hero = new()
    {
        Id = "hero",
        Name = "Hero",
        Movement = new CharacterSettings { RunSpeed = 5.8f, SprintSpeed = 8f, GroundAcceleration = 55f, GroundBraking = 60f, GroundFriction = 12f, TurnRateDegrees = 900f },
        Weapon = WeaponKind.Sword,
        WeaponLength = 1.05f,
        Health = 100f,
        Poise = 1f,   // any hit that gets through interrupts the player
        Mass = 3f,
        HurtRadius = 0.32f,
    };

    public static readonly FighterDefinition Raider = new()
    {
        Id = "raider",
        Name = "Raider",
        Movement = new CharacterSettings { WalkSpeed = 1.5f, RunSpeed = 4.2f, GroundAcceleration = 18f, GroundBraking = 26f, TurnRateDegrees = 420f },
        Weapon = WeaponKind.Cleaver,
        WeaponLength = 0.85f,
        Tint = new Vector3(1.0f, 0.42f, 0.34f),
        Glow = new Vector3(3.4f, 1.1f, 0.3f),
        Health = 62f,
        Poise = 20f,
        Moves = [MoveLibrary.RaiderChop, MoveLibrary.RaiderSweep],
        RestMin = 0.8f, RestMax = 2f,
    };

    public static readonly FighterDefinition Brute = new()
    {
        Id = "brute",
        Name = "Brute",
        Movement = new CharacterSettings { Radius = 0.42f, Height = 2.3f, WalkSpeed = 1.3f, RunSpeed = 3.2f, GroundAcceleration = 12f, GroundBraking = 20f, TurnRateDegrees = 260f },
        Weapon = WeaponKind.Hammer,
        WeaponLength = 1.1f,
        Scale = 1.3f,
        Tint = new Vector3(0.5f, 0.46f, 0.66f),
        Glow = new Vector3(3.6f, 0.4f, 0.35f),
        Health = 260f,
        Poise = 130f,
        Mass = 5f,
        HurtRadius = 0.52f,
        Guard = MoveLibrary.HeavyGuard, Rest = MoveLibrary.HeavyGuard, Carry = MoveLibrary.HeavyGuard,
        Moves = [MoveLibrary.BruteSlam, MoveLibrary.BruteSwing],
        AttackRange = 2.5f,
        RingDistance = 5f,
        RestMin = 0.8f, RestMax = 1.8f,
    };

    public static readonly FighterDefinition Hexer = new()
    {
        Id = "hexer",
        Name = "Hexer",
        Movement = new CharacterSettings { WalkSpeed = 1.4f, RunSpeed = 3.8f, GroundAcceleration = 16f, GroundBraking = 24f, TurnRateDegrees = 420f },
        Weapon = WeaponKind.Staff,
        WeaponLength = 0.75f,
        Scale = 0.97f,
        Tint = new Vector3(0.45f, 0.8f, 0.5f),
        Glow = new Vector3(0.9f, 3.2f, 0.7f),
        Health = 44f,
        Poise = 14f,
        Mass = 0.8f,
        Guard = MoveLibrary.StaffGuard, Rest = MoveLibrary.StaffGuard, Carry = MoveLibrary.StaffGuard,
        Moves = [MoveLibrary.HexBolt],
        AttackRange = 13f,
        RingDistance = 8.5f,
        Ranged = true,
        RestMin = 1.8f, RestMax = 3.4f,
    };

    /// <summary>A raider that only stands there, to practise on.</summary>
    public static readonly FighterDefinition Dummy = new()
    {
        Id = "dummy",
        Name = "Dummy",
        Movement = Raider.Movement,
        Weapon = WeaponKind.Cleaver,
        WeaponLength = 0.85f,
        Tint = new Vector3(0.95f, 0.78f, 0.45f),
        Glow = new Vector3(2.6f, 2f, 0.8f),
        Health = 160f,
        Poise = 20f,
    };

    /// <summary>Every fighter, by ID.</summary>
    public static readonly Definitions<FighterDefinition> Fighters = new(Hero, Raider, Brute, Hexer, Dummy);
}

using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

public enum WeaponKind : byte { Sword, Cleaver, Hammer, Staff }

/// <summary>
/// A kind of fighter: its body, what it fights with and how its brain plays. Shared data only; what one
/// fighter is going through is in its components.
/// </summary>
public sealed class FighterDefinition : IDefinition
{
    public required string Id { get; init; }
    /// <summary>What it is called, for people: may change, or be shared.</summary>
    public required string Name;
    public required CharacterSettings Movement;
    public WeaponKind Weapon;
    /// <summary>From the grip to the tip, metres, before <see cref="Scale"/>.</summary>
    public float WeaponLength = 1.0f;
    public float Scale = 1f;
    public Vector3 Tint = Vector3.One;
    /// <summary>The light behind its visor; past 1 it blooms.</summary>
    public Vector3 Glow = new(0.7f, 1.7f, 3.4f);

    public float Health = 100f;
    public float Poise = 30f;
    /// <summary>Its share of the push when two fighters overlap: heavier ones give way less.</summary>
    public float Mass = 1f;
    /// <summary>The body other fighters' weapons hit: wider than the capsule that walks.</summary>
    public float HurtRadius = 0.38f;

    public WeaponPose Guard = MoveLibrary.Guard;
    /// <summary>How the weapon is carried with no fight near, standing and running.</summary>
    public WeaponPose Rest = MoveLibrary.Rest, Carry = MoveLibrary.Carry;

    // Brain (enemies).
    public MoveDefinition[] Moves = [];
    /// <summary>How close it comes before attacking, and where it waits its turn.</summary>
    public float AttackRange = 1.9f;
    public float RingDistance = 4.6f;
    public bool Ranged;
    /// <summary>Seconds it rests after attacking before asking for another turn.</summary>
    public float RestMin = 1.2f, RestMax = 2.6f;
}

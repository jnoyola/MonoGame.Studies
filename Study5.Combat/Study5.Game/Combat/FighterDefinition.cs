using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

/// <summary>A kind of fighter: its body and how it holds its weapon. Shared data only.</summary>
public sealed class FighterDefinition
{
    public required string Name;
    public required CharacterSettings Movement;
    /// <summary>From the grip to the tip, metres, before <see cref="Scale"/>.</summary>
    public float WeaponLength = 1.0f;
    public float Scale = 1f;
    /// <summary>The light behind its visor; past 1 it blooms.</summary>
    public Vector3 Glow = new(0.7f, 1.7f, 3.4f);

    public WeaponPose Guard = MoveLibrary.Guard;
    /// <summary>How the weapon is carried between moves, standing and running.</summary>
    public WeaponPose Rest = MoveLibrary.Rest, Carry = MoveLibrary.Carry;
}

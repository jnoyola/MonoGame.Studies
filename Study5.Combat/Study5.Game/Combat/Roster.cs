using Study5.Game.Characters;

namespace Study5.Game.Combat;

/// <summary>The fighters in this study.</summary>
public static class Roster
{
    public static readonly FighterDefinition Hero = new()
    {
        Name = "Hero",
        Movement = new CharacterSettings { RunSpeed = 5.8f, SprintSpeed = 8f, GroundAcceleration = 55f, GroundBraking = 60f, GroundFriction = 12f, TurnRateDegrees = 900f },
        WeaponLength = 1.05f,
    };
}

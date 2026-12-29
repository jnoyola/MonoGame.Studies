using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat;

// The components of a fighter. PlayerControls fills in the player's FighterIntent; the systems only read
// it, so anything else that fills one in would fight by the same rules. Movement's own components
// (CharacterBody, CharacterCommand) are Study 3's, unchanged in role.

/// <summary>The body one step earlier: frames draw between the two.</summary>
public struct PreviousBody
{
    public CharacterBody Value;
}

/// <summary>What kind of fighter this is: its shared, read-only data.</summary>
public struct Fighter
{
    public FighterDefinition Definition;
}

/// <summary>What a fighter wants to do this step. Presses are true for one step; the action system buffers them.</summary>
public struct FighterIntent
{
    public bool Light, Heavy, Dodge;
    public bool HeavyHeld, BlockHeld;
    /// <summary>Where the fighter means to go or strike, on the ground (X, Z); zero for no preference.</summary>
    public Vector2 Direction;
}

public enum ActionKind : byte { Free, Attack, Dodge, Block }

public enum BufferedPress : byte { None, Light, Heavy, Dodge }

/// <summary>What a fighter is doing: one action at a time, its clock, and the press waiting to follow it.</summary>
public struct ActionState
{
    public ActionKind Kind;
    public MoveDefinition? Move;
    public float Time, PreviousTime;
    /// <summary>The pose the action began from, and the pose now.</summary>
    public WeaponPose From, Pose;
    /// <summary>The pose one step earlier: the trail is laid, and frames drawn, between the two.</summary>
    public WeaponPose PreviousPose;

    public BufferedPress Buffered;
    public float BufferTime;

    public Vector2 LungeDirection;
    public float LungeDistance;

    public float Charge;
    public bool ChargeReleased;
}

using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>A fighter entity's drawn self.</summary>
public struct Visual
{
    public FighterVisual Data;
}

/// <summary>A foot that stays where it stands until it has to step.</summary>
public struct SteppingFoot
{
    public Vector3 From, At;
    public float FromYaw, Yaw;
    /// <summary>0 to 1 through a step; 1 is standing.</summary>
    public float Step;
    public float Duration;
}

/// <summary>An arm's swing with the stride, radians, forward positive: the middle it goes about, where it is, and what it holds, which comes after.</summary>
public struct ArmSwing
{
    public float Middle, Now, Late;
}

/// <summary>
/// Everything a fighter's drawing keeps between frames: its animation, pose, feet and weapon trail.
/// Nothing here feeds back into the fight.
/// </summary>
public sealed class FighterVisual(Model model, FighterDefinition definition)
{
    public readonly FighterDefinition Definition = definition;
    public readonly SkeletonPose Pose = new(model);
    public AnimationState Animation;
    public bool Running;

    /// <summary>How far the arms and trunk follow the weapon pose, and the legs their stepping feet; the rest is the clip's.</summary>
    public float PoseWeight, FootWeight;
    /// <summary>How much of the body the action's clip has, and how far the arms are the clip's too, the weapon only following.</summary>
    public float ClipWeight, Loose;
    /// <summary>How the weapon lies across the fist (<see cref="Grasp.Slant"/>), and 0 to 1 from standing with it to running with it.</summary>
    public float Slant, CarryRun;
    /// <summary>How much the hands hang from the shoulders, 1, or are where a move has them, 0.</summary>
    public float Hang;
    public ArmSwing LeftSwing, RightSwing;
    /// <summary>How far the weapon is turned about its handle in the grip, radians, and how much of that turn a move asks for.</summary>
    public float Turned, Turning;
    /// <summary>Seconds into a roll, which outlasts its dodge a little; negative when not rolling.</summary>
    public float RollTime = -1f;
    /// <summary>The roll's turn from the fighter's facing to where it goes, and whether it is played backward, over the back.</summary>
    public float RollYaw;
    public bool RollsBack;
    /// <summary>The lower body's turn toward where the fighter moves, and whether it runs backward.</summary>
    public float HipYaw;
    public bool Backpedals;
    public SteppingFoot LeftFoot, RightFoot;
    public bool FeetPlaced;
    public float Age;

    public readonly WeaponTrail Trail = new();

    // Results, in the world.
    public Matrix World, Weapon;
}

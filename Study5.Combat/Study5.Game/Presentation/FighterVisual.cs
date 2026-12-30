using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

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
/// Everything a fighter's drawing keeps between frames: its animation, pose, feet, the wobble of the last
/// hit, its ragdoll and weapon trail. Nothing here feeds back into the fight. Pooled, as it holds arrays.
/// </summary>
public sealed class FighterVisual(Model model)
{
    public FighterDefinition Definition = Roster.Hero;
    /// <summary>The player's own fighter: lit, trailed and measured apart from the others.</summary>
    public bool IsPlayer;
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

    // The wobble of a hit: a damped spring that tips the trunk the way it was struck (additive hit
    // reactions, on top of whatever else the body is doing).
    public Vector3 Lean, LeanVelocity;
    public float Twist, TwistVelocity;
    /// <summary>The way the current stagger was struck, in the world.</summary>
    public Vector3 ReelDirection;
    /// <summary>Seconds left of shaking on the spot while hit stop holds it.</summary>
    public float Shudder;

    /// <summary>1 white-hot from a hit, dying to 0, and in what colour.</summary>
    public float Flash;
    public Vector3 FlashColor;
    public float Fade = 1f;
    public float Age;

    public bool Fallen;
    public readonly Ragdoll Ragdoll = new();
    public readonly WeaponTrail Trail = new();

    // Results, in the world.
    public Matrix World, Weapon;
    public Vector3 RenderPosition;

    public void Reset(FighterDefinition definition, bool isPlayer = false)
    {
        Definition = definition;
        IsPlayer = isPlayer;
        Animation = default;
        Running = FeetPlaced = Fallen = Backpedals = false;
        PoseWeight = FootWeight = HipYaw = Twist = TwistVelocity = Shudder = Flash = Age = 0f;
        ClipWeight = Loose = RollYaw = Slant = CarryRun = Hang = Turned = Turning = 0f;
        LeftSwing = RightSwing = default;
        RollTime = -1f;
        Lean = LeanVelocity = ReelDirection = Vector3.Zero;
        Fade = 1f;
        Trail.Clear();
    }

    /// <summary>Strikes the spring: tips the trunk along a direction in the world, for a fighter facing a way.</summary>
    public void Strike(Vector3 direction, float strength, float yaw, float side)
    {
        var local = Vector3.TransformNormal(direction, Matrix.CreateRotationY(-yaw));
        LeanVelocity += new Vector3(local.X, 0f, local.Z) * strength;
        TwistVelocity += side * strength * 0.7f;
    }
}

/// <summary>
/// Gives each fighter in the fight its drawn self: handed out from a pool the first time a fighter is seen,
/// and taken back once its entity is gone. The fight itself doesn't know that it is drawn.
/// </summary>
public sealed class FighterVisuals
{
    private readonly CombatStore _store;
    private readonly Model _model;
    private readonly Stack<FighterVisual> _free = new(CombatStore.MaxFighters);
    private readonly Dictionary<Entity, FighterVisual> _shown = new(CombatStore.MaxFighters);

    public FighterVisuals(CombatStore store, Model model, int count)
    {
        _store = store;
        _model = model;
        for (int i = 0; i < count; ++i)
            _free.Push(new FighterVisual(model));
    }

    /// <summary>The drawn self of a fighter that exists, living or fallen.</summary>
    public FighterVisual Of(Entity fighter)
    {
        if (_shown.TryGetValue(fighter, out var visual))
            return visual;
        visual = _free.Count > 0 ? _free.Pop() : new FighterVisual(_model);
        visual.Reset(_store.World.Get<Fighter>(fighter).Definition, _store.IsPlayer(fighter));
        _shown.Add(fighter, visual);
        return visual;
    }

    /// <summary>Takes back the visuals of fighters no longer in the fight.</summary>
    public void ReleaseGone()
    {
        foreach (var (fighter, visual) in _shown)
        {
            if (_store.World.IsAlive(fighter))
                continue;
            _shown.Remove(fighter);   // allowed while going through a dictionary, unlike adding
            _free.Push(visual);
        }
    }
}

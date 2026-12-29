using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;
using Study5.Game.Characters;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>One fighter's simulation state as a frame sees it, between its last two steps.</summary>
public struct FighterView
{
    public Vector3 Position, Velocity;
    public float Yaw;
    public WeaponPose Pose;
    public ActionKind Kind;
    public float Time, Length;
    public MoveDefinition? Move;
    /// <summary>The action's time between the last two steps, and the way it goes.</summary>
    public float ClipTime;
    public Vector2 Heading;
    /// <summary>How much of an attack's step is still to come, in the world: the feet go straight there.</summary>
    public Vector3 StepAhead;
    /// <summary>Someone to fight is near: the weapon is up.</summary>
    public bool Alert;
    /// <summary>The frame's time on this fighter's clock.</summary>
    public float Dt;
}

/// <summary>
/// Poses a fighter each frame: its locomotion, with the hips turned toward the movement, then the clip of
/// what it is doing if there is one, then the arms and feet put where the simulation has them, and hits tip
/// the whole. For a move without a clip the trunk takes up the written weapon pose too; posing from a few keys
/// is Overgrowth's approach (David Rosen, "An Indie Approach to Procedural Animation", GDC 2014).
/// </summary>
public sealed class FighterPoseSystem(FighterRig rig, AnimationSet animations, LocomotionSettings locomotion)
{
    /// <summary>How much of the clip's own arm swing a hand with a weapon keeps.</summary>
    private const float SwingPart = 0.55f;

    private AnimationSet _animations = animations;

    public readonly WeaponChecks Checks = new(rig);

    /// <summary>Hit reactions can be switched off to compare.</summary>
    public bool Reactions = true;

    public void Update(FighterVisual visual, in FighterView view, float dt)
    {
        var scale = visual.Definition.Scale;
        visual.Age += dt;
        Locomotion(visual, in view, out var speed);
        Act(visual, in view);
        visual.Pose.Sample(ref visual.Animation, ref _animations);
        var m = visual.Pose.ModelTransforms;
        for (int i = 0; i < visual.Pose.BoneCount; ++i)
            m[i] *= rig.ToCharacter;
        if (visual.Loose > 0f && visual.RollYaw != 0f)
            PoseEditing.Turn(m, rig.Hips, Matrix.CreateRotationY(visual.RollYaw * visual.ClipWeight));

        Weights(visual, in view, speed);
        Springs(visual, dt);

        var position = view.Position;
        if (visual.Shudder > 0f)
        {
            // Held by hit stop, the one struck shakes (Smash Bros.), so the pause reads as force.
            visual.Shudder -= dt;
            var side = Vector3.Normalize(Vector3.Cross(Vector3.Up, visual.ReelDirection + new Vector3(1e-4f, 0f, 0f)));
            position += side * (MathF.Sin(visual.Age * 190f) * 0.035f);
        }
        visual.RenderPosition = position;
        var yaw = view.Yaw + view.Pose.Spin * visual.PoseWeight;
        visual.World = Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(position);

        TurnHips(m, visual);
        Trunk(m, visual, in view);
        Feet(m, visual, in view, position, yaw, scale, speed);
        Arms(m, visual, in view);

        // The weapon is drawn from the hand that ended up holding it.
        WeaponHold.Settle(rig, m, visual.Slant, visual.Definition.WeaponLength);
        visual.Weapon = WeaponHold.InHand(in m[rig.RightArm.End.Bone], in rig.RightFist, visual.Slant, visual.Turned) * visual.World;
        if (visual.Definition == Roster.Hero)
            Checks.Measure(m, visual, in view);
        visual.Pose.ComputeSkinning();
    }

    /// <summary>Lays a fallen fighter's skeleton on its ragdoll.</summary>
    public void UpdateFallen(FighterVisual visual, float alpha, float dt)
    {
        visual.Age += dt;
        var m = visual.Pose.ModelTransforms;
        visual.Ragdoll.Fit(rig, m, visual.Pose.BoneCount, alpha);
        visual.World = Matrix.Identity;
        visual.RenderPosition = visual.Ragdoll.Centre;
        visual.Weapon = WeaponHold.InHand(in m[rig.RightArm.End.Bone], in rig.RightFist, visual.Slant, visual.Turned, visual.Definition.Scale);
        visual.Pose.ComputeSkinning();
    }

    public void BeginFall(FighterVisual visual, float scale, Vector3 velocity, Vector3 blow, Vector3 point)
    {
        visual.Ragdoll.Begin(rig, visual.Pose.ModelTransforms, visual.Pose.BoneCount, visual.World, scale, velocity, blow, point);
        visual.Fallen = true;
        visual.Trail.Break();
    }

    /// <summary>
    /// Idle or run, the run at the speed the feet cover the ground, with the hips turned toward the
    /// movement: one forward clip then serves for every direction (orientation warping, Unreal's Paragon and
    /// Lyra). Past sideways, it plays backward.
    /// </summary>
    private void Locomotion(FighterVisual visual, in FighterView view, out float speed)
    {
        var velocity = new Vector2(view.Velocity.X, view.Velocity.Z);
        speed = velocity.Length() / visual.Definition.Scale;
        visual.Running = speed > (visual.Running ? 0.3f : 0.6f);
        ref var animation = ref visual.Animation;
        var wanted = 0f;
        if (visual.Running)
        {
            var off = MathHelper.WrapAngle(CombatStore.YawOf(velocity) - view.Yaw);
            // Some give either side of square, so moving sideways doesn't flicker between the two.
            visual.Backpedals = MathF.Abs(off) > MathHelper.ToRadians(visual.Backpedals ? 80f : 100f);
            wanted = visual.Backpedals ? MathHelper.WrapAngle(off + MathHelper.Pi) : off;
            var rate = Math.Clamp(speed / rig.RunClipSpeed, locomotion.MinRunRate, view.Kind == ActionKind.Dodge ? 1.3f : locomotion.MaxRunRate);
            AnimationPlayer.Play(ref animation, _animations, AnimationLayer.Base, locomotion.RunClip,
                playbackSpeed: visual.Backpedals ? -rate : rate, transitionDuration: locomotion.TransitionTime);
        }
        else
            AnimationPlayer.Play(ref animation, _animations, AnimationLayer.Base, locomotion.IdleClip, transitionDuration: locomotion.TransitionTime);
        // Not asked for, the fist opens.
        if (view.Move is not { OpenHand: true })
            AnimationPlayer.Play(ref animation, _animations, AnimationLayer.AdditiveBase, "hand_closed_left", transitionDuration: 0.08f);
        AnimationPlayer.Play(ref animation, _animations, AnimationLayer.AdditiveBase, "hand_closed_right", transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref animation, view.Dt);
        visual.HipYaw += (wanted - visual.HipYaw) * Approach(14f, view.Dt);
    }

    /// <summary>
    /// The clip of what the fighter is doing, over the locomotion. Its time comes from the action and not
    /// from a clock of its own, so it holds through hit stop and a charge, and strikes when the hit does.
    /// </summary>
    private void Act(FighterVisual visual, in FighterView view)
    {
        if (view.Kind == ActionKind.Dodge)
        {
            if (visual.RollTime < 0f || view.ClipTime < visual.RollTime - 0.1f)
            {
                // Backward, the same roll played backward goes over the back, and the eyes stay on the enemy.
                var off = MathHelper.WrapAngle(CombatStore.YawOf(view.Heading) - view.Yaw);
                visual.RollsBack = MathF.Abs(off) > MathHelper.ToRadians(110f);
                visual.RollYaw = visual.RollsBack ? MathHelper.WrapAngle(off + MathHelper.Pi) : off;
            }
            visual.RollTime = view.ClipTime;
        }
        else if (visual.RollTime >= 0f)
        {
            visual.RollTime += view.Dt;
            if (view.Kind != ActionKind.Free || visual.RollTime >= MoveLibrary.Roll.End)
                visual.RollTime = -1f;
        }

        ClipTrack? clip = null;
        float at = 0f, weight = 0f, loose = 0f;
        if (visual.RollTime >= 0f)
        {
            clip = MoveLibrary.Roll;
            at = visual.RollsBack ? clip.At(0f) + clip.At(clip.End) - clip.At(visual.RollTime) : clip.At(visual.RollTime);
            weight = loose = 1f;
        }
        else if (view.Kind == ActionKind.Attack && view.Move?.Clip is { } track)
        {
            clip = track;
            at = track.At(view.ClipTime);
            weight = track.WeightAt(view.ClipTime, view.Move.Duration);
        }
        else if (view.Kind == ActionKind.Stagger && Reactions)
        {
            clip = MoveLibrary.Struck;
            var t = view.ClipTime / MathF.Max(view.Length, 0.01f);
            at = clip.At(t);
            weight = loose = clip.WeightAt(t, 1f);
        }

        visual.ClipWeight += (weight - visual.ClipWeight) * Approach(weight > visual.ClipWeight || view.Kind == ActionKind.Attack ? 40f : 18f, view.Dt);
        // Into an attack the arms take the weapon at once, as it is about to strike.
        visual.Loose += (loose - visual.Loose) * Approach(loose > visual.Loose ? 40f : view.Kind == ActionKind.Attack ? 70f : 24f, view.Dt);
        var set = _animations;
        ref var layer = ref visual.Animation.OverrideLayers[set.AnimationLayerDefinitions.GetLayerIndex(AnimationLayer.Action)];
        if (clip is null && visual.ClipWeight < 0.01f)
        {
            visual.ClipWeight = visual.Loose = 0f;
            AnimationPlayer.Stop(ref visual.Animation, ref set, AnimationLayer.Action, 0f);
            return;
        }
        if (clip is not null)
        {
            AnimationPlayer.Play(ref visual.Animation, _animations, AnimationLayer.Action, clip.Name, playbackSpeed: 0f, transitionDuration: 0.07f);
            layer.Time = at;
        }
        // With none, the last clip stands still while it fades.
        layer.Weight = layer.TargetWeight = visual.ClipWeight;
        layer.WeightVelocity = 0f;
    }

    private static void Weights(FighterVisual visual, in FighterView view, float speed)
    {
        var acting = view.Kind != ActionKind.Free;
        var pose = acting || (view.Alert && speed < 2.6f) ? 1f : 0f;
        // Into an action almost at once: the blade must be where the simulation has it before it strikes.
        visual.CarryRun += (MathHelper.Clamp((speed - 0.5f) / 2.5f, 0f, 1f) - visual.CarryRun) * Approach(9f, view.Dt);
        // Only a move needs its hands at a place. Else they go with the shoulders, which the stride swings about.
        var hang = view.Kind is ActionKind.Free or ActionKind.Block ? 1f : 0f;
        visual.Hang += (hang - visual.Hang) * Approach(hang < visual.Hang ? 45f : 9f, view.Dt);
        visual.PoseWeight += (pose - visual.PoseWeight) * Approach(acting ? 45f : 9f, view.Dt);
        var feet = view.Kind == ActionKind.Dodge || visual.RollTime >= 0f ? 0f : acting || speed < 2.6f ? 1f : 0f;
        visual.FootWeight += (feet - visual.FootWeight) * Approach(view.Kind == ActionKind.Attack ? 60f : acting ? 30f : 12f, view.Dt);
    }

    private void Springs(FighterVisual visual, float dt)
    {
        if (!Reactions)
        {
            visual.Lean = visual.LeanVelocity = Vector3.Zero;
            visual.Twist = visual.TwistVelocity = 0f;
            visual.Shudder = 0f;
            return;
        }
        // Runs on real time: the body gives while hit stop holds the feet, which keeps the pause alive.
        const float stiffness = 190f, damping = 15f;
        dt = MathF.Min(dt, 1f / 30f);
        for (int i = 0; i < 2; ++i)
        {
            var h = dt * 0.5f;
            visual.LeanVelocity += (visual.Lean * -stiffness - visual.LeanVelocity * damping) * h;
            visual.Lean += visual.LeanVelocity * h;
            visual.TwistVelocity += (visual.Twist * -stiffness - visual.TwistVelocity * damping) * h;
            visual.Twist += visual.TwistVelocity * h;
        }
        if (visual.Lean.Length() > 0.8f)
            visual.Lean = Vector3.Normalize(visual.Lean) * 0.8f;
    }

    private void TurnHips(Matrix[] m, FighterVisual visual)
    {
        if (MathF.Abs(visual.HipYaw) < 1e-3f)
            return;
        var turn = visual.HipYaw * (1f - visual.FootWeight) * (1f - visual.ClipWeight);
        PoseEditing.Turn(m, rig.Hips, Matrix.CreateRotationY(turn));
        var back = Matrix.CreateRotationY(-turn / 3f);
        PoseEditing.Turn(m, rig.Spine, back);
        PoseEditing.Turn(m, rig.Spine1, back);
        PoseEditing.Turn(m, rig.Spine2, back);
    }

    private void Trunk(Matrix[] m, FighterVisual visual, in FighterView view)
    {
        var w = visual.PoseWeight * (1f - visual.Loose);
        ref readonly var pose = ref view.Pose;
        var shift = new Vector3(pose.Shift.X, -pose.Drop, pose.Shift.Y) * w;
        if (shift != Vector3.Zero)
        {
            foreach (var bone in rig.Hips.Chain)
                m[bone].Translation += shift;
        }

        var lean = Vector3.Backward * (pose.Lean * w) + Vector3.Right * (pose.Roll * w) + visual.Lean;
        if (view.Kind == ActionKind.Stagger && Reactions)
        {
            // Thrown back the way it was struck, and slowly up again.
            var local = Vector3.TransformNormal(visual.ReelDirection, Matrix.CreateRotationY(-view.Yaw));
            var t = MathHelper.Clamp(view.Time / MathF.Max(view.Length, 0.01f), 0f, 1f);
            lean += local * (0.3f * MathF.Sin(MathF.PI * MathF.Pow(t, 0.45f)));
        }
        else if (view.Kind == ActionKind.Dodge)
        {
            // Into the dash, whichever way it goes.
            var local = Vector3.TransformNormal(view.Velocity, Matrix.CreateRotationY(-view.Yaw));
            lean += new Vector3(local.X, 0f, local.Z) * (0.035f * (1f - visual.Loose));
        }
        var angle = lean.Length();
        var tip = angle > 1e-4f ? lean / angle : Vector3.Backward;
        var twist = pose.Twist * w + visual.Twist;

        PoseEditing.Turn(m, rig.Hips, Matrix.CreateRotationY(twist * 0.28f) * PoseEditing.Tip(tip, angle * 0.2f));
        var part = Matrix.CreateRotationY(twist * 0.24f) * PoseEditing.Tip(tip, angle * 0.27f);
        PoseEditing.Turn(m, rig.Spine, part);
        PoseEditing.Turn(m, rig.Spine1, part);
        PoseEditing.Turn(m, rig.Spine2, part);
        // The eyes stay on the enemy while the shoulders turn.
        var level = PoseEditing.Tip(tip, -angle * 0.3f) * Matrix.CreateRotationY(-MathHelper.Clamp(twist, -1.1f, 1.1f) * 0.42f);
        PoseEditing.Turn(m, rig.Neck, level);
        PoseEditing.Turn(m, rig.Head, level);
    }

    /// <summary>
    /// Feet that stand still in the world while the body moves over them, and step, one at a time, when the
    /// stance has left them behind.
    /// </summary>
    private void Feet(Matrix[] m, FighterVisual visual, in FighterView view, Vector3 position, float yaw, float scale, float speed)
    {
        var turn = Matrix.CreateRotationY(yaw);
        // Where the body will be when a step ends, so a foot lands under it and not behind.
        var ahead = view.StepAhead + (view.Kind == ActionKind.Free ? new Vector3(view.Velocity.X, 0f, view.Velocity.Z) * 0.16f : Vector3.Zero);
        var left = position + ahead + Vector3.TransformNormal(new Vector3(view.Pose.LeftFoot.X, 0f, view.Pose.LeftFoot.Y), turn) * scale;
        var right = position + ahead + Vector3.TransformNormal(new Vector3(view.Pose.RightFoot.X, 0f, view.Pose.RightFoot.Y), turn) * scale;
        ref var l = ref visual.LeftFoot;
        ref var r = ref visual.RightFoot;
        if (!visual.FeetPlaced || visual.FootWeight < 0.02f)
        {
            // While the run has the legs, the feet to come back to follow it.
            Plant(ref l, Vector3.Transform(m[rig.LeftLeg.End.Bone].Translation, visual.World), yaw, position.Y);
            Plant(ref r, Vector3.Transform(m[rig.RightLeg.End.Bone].Translation, visual.World), yaw, position.Y);
            visual.FeetPlaced = true;
        }
        var quick = view.Kind is ActionKind.Attack or ActionKind.Stagger or ActionKind.Held;
        var duration = quick ? 0.11f : MathHelper.Lerp(0.24f, 0.15f, MathHelper.Clamp(speed / 2.5f, 0f, 1f));
        var leftOff = Off(in l, left, yaw) / scale;
        var rightOff = Off(in r, right, yaw) / scale;
        // The further behind goes first; both at once only when badly left behind (a long lunge).
        if (l.Step >= 1f && leftOff > 0.13f && (r.Step >= 1f ? leftOff >= rightOff : leftOff > 0.7f))
            Lift(ref l, duration);
        if (r.Step >= 1f && rightOff > 0.13f && (l.Step >= 1f || rightOff > 0.7f))
            Lift(ref r, duration);
        // Turned out as in a stance, unless a clip has them turned already.
        var turnedOut = 1f - visual.ClipWeight;
        var liftedLeft = Advance(ref l, left, yaw + 0.25f * turnedOut, view.Dt);
        var liftedRight = Advance(ref r, right, yaw - 0.45f * turnedOut, view.Dt);

        if (visual.FootWeight <= 0.01f)
            return;
        var toCharacter = Matrix.Invert(visual.World);
        Leg(m, rig.LeftLeg, l.At, l.Yaw - yaw, liftedLeft, position.Y, toCharacter, visual.FootWeight, visual.ClipWeight);
        Leg(m, rig.RightLeg, r.At, r.Yaw - yaw, liftedRight, position.Y, toCharacter, visual.FootWeight, visual.ClipWeight);
    }

    private static void Plant(ref SteppingFoot foot, Vector3 at, float yaw, float ground)
    {
        at.Y = ground;
        foot = new SteppingFoot { At = at, From = at, Yaw = yaw, FromYaw = yaw, Step = 1f, Duration = 0.2f };
    }

    private static float Off(in SteppingFoot foot, Vector3 wanted, float yaw)
        => new Vector2(foot.At.X - wanted.X, foot.At.Z - wanted.Z).Length() + MathF.Max(0f, MathF.Abs(MathHelper.WrapAngle(foot.Yaw - yaw)) - 0.75f) * 0.5f;

    private static void Lift(ref SteppingFoot foot, float duration)
    {
        foot.From = foot.At;
        foot.FromYaw = foot.Yaw;
        foot.Step = 0f;
        foot.Duration = duration;
    }

    private static float Advance(ref SteppingFoot foot, Vector3 wanted, float yaw, float dt)
    {
        if (foot.Step >= 1f)
            return 0f;
        foot.Step = MathF.Min(1f, foot.Step + dt / foot.Duration);
        var t = foot.Step * foot.Step * (3f - 2f * foot.Step);
        foot.At = Vector3.Lerp(foot.From, wanted, t);
        foot.Yaw = foot.FromYaw + MathHelper.WrapAngle(yaw - foot.FromYaw) * t;
        return MathF.Sin(MathF.PI * foot.Step) * MathF.Min(0.14f, 0.05f + 0.12f * Vector3.Distance(foot.From, wanted));
    }

    private void Leg(Matrix[] m, in FighterRig.Limb leg, Vector3 at, float turn, float lift, float ground, Matrix toCharacter, float weight, float clip)
    {
        var target = Vector3.Transform(new Vector3(at.X, ground, at.Z), toCharacter);
        // A heel the clip lifts stays lifted.
        target.Y += rig.AnkleHeight + MathF.Max(lift, MathF.Max(0f, m[leg.End.Bone].Translation.Y - rig.AnkleHeight) * clip);
        // The foot keeps its own rotation through the leg's bending, turned to how it stands.
        var foot = m[leg.End.Bone];
        var knee = Vector3.TransformNormal(Vector3.Backward, Matrix.CreateRotationY(turn * 0.6f));
        knee = Vector3.Lerp(knee, PoseEditing.Bend(m, in leg), clip);
        PoseEditing.Reach(m, in leg, target, knee, weight);
        var kept = foot * Matrix.CreateRotationY(turn * weight);
        kept.Translation = m[leg.End.Bone].Translation;
        var change = Matrix.Invert(m[leg.End.Bone]) * kept;
        foreach (var bone in leg.End.Chain)
            m[bone] *= change;
    }

    private void Arms(Matrix[] m, FighterVisual visual, in FighterView view)
    {
        var held = 1f - visual.Loose;
        if (held <= 0.01f)
            return;
        // At rest or running the arm would be a clip's made with empty hands: the weapon is carried instead,
        // with some of the clip's swing left in the arm.
        var definition = visual.Definition;
        var up = visual.PoseWeight;
        var pose = view.Pose;
        if (up < 0.999f)
        {
            var carried = WeaponPose.Blend(in definition.Rest, in definition.Carry, visual.CarryRun);
            pose = WeaponPose.Blend(in carried, in view.Pose, up);
        }
        if (visual.Hang > 0.001f)
        {
            // Two hands on a weapon hold it steadier.
            var sway = visual.CarryRun * (1f - 0.6f * pose.Grip);
            Swing(m, in rig.RightArm, ref visual.RightSwing, sway, view.Dt);
            Swing(m, in rig.LeftArm, ref visual.LeftSwing, sway, view.Dt);
            pose.Hand = Vector3.Lerp(pose.Hand, Hung(m, in rig.RightArm, rig.RightShoulder, pose.Hand, visual.RightSwing.Now), visual.Hang);
            pose.OffHand = Vector3.Lerp(pose.OffHand, Hung(m, in rig.LeftArm, rig.LeftShoulder, pose.OffHand, visual.LeftSwing.Now), visual.Hang);
            // The blade has weight: it dips and drifts across a moment after the hand.
            var late = visual.RightSwing.Late * visual.Hang;
            pose.Blade = Vector3.TransformNormal(pose.Blade, Matrix.CreateRotationX(late * 0.5f) * Matrix.CreateRotationY(late * 0.35f));
        }
        pose.Blade = WeaponHold.Clear(rig, m, pose.Hand, pose.Blade, definition.WeaponLength);

        // Elbows hang down and out; a hand above the shoulder lifts its elbow out to the side.
        // A carrying arm has its elbow behind it: down runs too near the arm's own line there, and lets the elbow flap.
        var clip = visual.ClipWeight;
        var raised = MathHelper.Clamp((pose.Hand.Y - 1.35f) * 2f, 0f, 1f);
        var elbowTo = Vector3.Lerp(new Vector3(-0.22f, -0.15f, -1f), new Vector3(-0.6f - raised * 0.6f, -1f + raised * 0.8f, -0.45f), up);
        var grasp = WeaponHold.Hold(m, rig.RightArm, rig.RightFist, pose.Hand, pose.Blade,
            Vector3.Lerp(elbowTo, PoseEditing.Bend(m, in rig.RightArm), clip), held);
        visual.Slant = MathHelper.Lerp(visual.Slant, grasp.Slant, held);
        visual.Turning += ((view.Move is { OverTheTop: true } ? 1f : 0f) - visual.Turning) * Approach(view.Kind == ActionKind.Attack ? 25f : 9f, view.Dt);
        visual.Turned = visual.Turning > 0.01f ? WeaponHold.TurnInGrip(in grasp) * visual.Turning * held : 0f;

        // The free hand to its own place, or below the other on the grip, or part way.
        var free = MathF.Max(up, pose.Grip) * held;
        if (free <= 0.01f)
            return;
        var onGrip = pose.Hand - grasp.Blade * 0.17f;
        var off = Vector3.Lerp(pose.OffHand, onGrip, pose.Grip);
        var pole = Vector3.Lerp(new Vector3(0.7f, -1f, -0.3f), PoseEditing.Bend(m, in rig.LeftArm), clip);
        if (pose.Grip > 0.5f)
            WeaponHold.Hold(m, rig.LeftArm, rig.LeftFist, off, grasp.Blade, pole, free);
        else
            PoseEditing.Reach(m, rig.LeftArm, off, pole, free);
    }

    /// <summary>
    /// A hand's place as it hangs from the shoulder where that is now. The elbow keeps its bend through a
    /// stride, and the arm swings from the shoulder, by a part of the clip's own swing. A hand held still in
    /// space makes the elbow take up all the shoulder does, and snaps it straight when out of reach.
    /// </summary>
    private static Vector3 Hung(Matrix[] m, in FighterRig.Limb arm, Vector3 standing, Vector3 hand, float swing)
    {
        var shoulder = m[arm.Upper.Bone].Translation;
        var elbow = m[arm.Lower.Bone].Translation;
        var most = (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, m[arm.End.Bone].Translation)) * 0.95f;
        // Bends a little more coming forward, and opens going back.
        var offset = (hand - standing) * (1f - swing * 0.2f);
        if (offset.Length() > most)
            offset *= most / offset.Length();
        return shoulder + Vector3.TransformNormal(offset, Matrix.CreateRotationX(-swing));
    }

    /// <summary>Takes a part of the clip's own swing of an arm, about the middle of it.</summary>
    private static void Swing(Matrix[] m, in FighterRig.Limb arm, ref ArmSwing swing, float amount, float dt)
    {
        var hand = m[arm.End.Bone].Translation - m[arm.Upper.Bone].Translation;
        var angle = MathF.Atan2(hand.Z, MathF.Max(-hand.Y, 0.2f));
        swing.Middle += (angle - swing.Middle) * Approach(2.5f, dt);
        var wanted = MathHelper.Clamp((angle - swing.Middle) * SwingPart, -0.45f, 0.45f) * amount;
        swing.Now += (wanted - swing.Now) * Approach(22f, dt);
        swing.Late += (swing.Now - swing.Late) * Approach(11f, dt);
    }

    private static float Approach(float rate, float dt) => 1f - MathF.Exp(-rate * dt);
}

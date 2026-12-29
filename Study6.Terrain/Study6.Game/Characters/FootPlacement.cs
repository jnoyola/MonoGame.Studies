using Microsoft.Xna.Framework;
using Study6.ContentFramework.Models;
using Study6.Game.Animations;
using Study6.Game.Cameras;
using Study6.Game.Physics;

namespace Study6.Game.Characters;

/// <summary>Foot placement tuning. Data only.</summary>
public sealed class FootPlacementSettings
{
    public bool Enabled = true;
    /// <summary>How far above the character's base each foot looks for ground (above the step height).</summary>
    public float TraceAbove = 0.6f;
    /// <summary>
    /// The furthest a foot may reach below the ground under the character's centre (about a step), and rise
    /// above the base. Measured from that ground, not the capsule's base: a rounded capsule rests on a
    /// step's edge up to a step above the ground under it, which the hips make up first.
    /// </summary>
    public float MaxDrop = 0.45f;
    public float MaxRise = 0.45f;
    /// <summary>Smoothing of the foot and hip offsets, seconds: a step onto a stair eases, never pops.</summary>
    public float Damping = 0.06f;
    /// <summary>
    /// A foot counts as planted within this height of its standing height, and is free above it plus the
    /// fade: planted feet go to the ground, lower the hips and tilt to it; swinging feet keep the animation's
    /// height (only lifted out of higher ground) and angle (Unreal's Foot Placement detects planting by foot
    /// height and speed the same way).
    /// </summary>
    public float PlantedHeight = 0.04f;
    public float PlantFade = 0.1f;
    /// <summary>
    /// Planted feet lower the hips when standing, fading out between these speeds (m/s); moving, the hips
    /// follow the capsule and only the feet are placed. Experimental: see Study 3's DESIGN_foot_placement.md.
    /// </summary>
    public float StillSpeed = 0.2f;
    public float MovingSpeed = 1f;
    /// <summary>Steepest ground a foot tilts to match (cosine of the angle from up).</summary>
    public float MinTiltNormalY = 0.6f;

    /// <summary>
    /// Foot locking: a planted foot stays where it planted in the world, position and rotation, while the
    /// body moves or turns over it, and blends back to the animation as the animation lifts it (the
    /// Advanced Locomotion System's foot locking; Unreal's Foot Placement plant locking).
    /// </summary>
    public bool LockFeet = true;
    /// <summary>
    /// A locked foot lets go when the animation's foot has moved this far from it across the ground
    /// (metres) or turned this far (degrees): it blends back to the animation over the release time rather
    /// than stretching the leg (Unreal's Foot Placement unplant radius and angle).
    /// </summary>
    public float UnlockDistance = 0.2f;
    public float UnlockAngleDegrees = 50f;
    public float UnlockTime = 0.15f;
}

/// <summary>Which bones are the legs, measured once from the model.</summary>
public sealed class FootPlacementRig
{
    public readonly Leg Left, Right;
    /// <summary>A foot's height above the sole when standing, model space: from the idle clip's lowest foot.</summary>
    public readonly float AnkleHeight;

    public sealed class Leg(int thigh, int knee, int foot, int[] thighChain, int[] kneeChain, int[] footChain)
    {
        public readonly int Thigh = thigh, Knee = knee, Foot = foot;
        /// <summary>Each joint and every bone below it, parents first: what moves when that joint turns.</summary>
        public readonly int[] ThighChain = thighChain, KneeChain = kneeChain, FootChain = footChain;
    }

    public FootPlacementRig(Model model, AnimationSet set, string idleClip, string[] leftBones, string[] rightBones)
    {
        var pose = new SkeletonPose(model);
        Left = BuildLeg(pose, leftBones);
        Right = BuildLeg(pose, rightBones);

        var state = new AnimationState();
        AnimationPlayer.Play(ref state, set, AnimationLayer.Base, idleClip, transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref state, 0f);
        const int samples = 60;
        var dt = set.GetAnimation(idleClip).DurationInSeconds / samples;
        var lowest = float.MaxValue;
        for (int i = 0; i < samples; ++i)
        {
            pose.Sample(ref state, ref set);
            lowest = MathF.Min(lowest, MathF.Min(pose.ModelTransforms[Left.Foot].Translation.Y, pose.ModelTransforms[Right.Foot].Translation.Y));
            AnimationPlayer.UpdateTime(ref state, dt);
        }
        AnkleHeight = lowest;
    }

    private static Leg BuildLeg(SkeletonPose pose, string[] names)
    {
        var thigh = Find(pose, names[0]);
        var knee = Find(pose, names[1]);
        var foot = Find(pose, names[2]);
        return new Leg(thigh, knee, foot, Chain(pose, thigh), Chain(pose, knee), Chain(pose, foot));
    }

    private static int Find(SkeletonPose pose, string name)
    {
        var bone = pose.FindBone(name);
        return bone >= 0 ? bone : throw new InvalidOperationException($"Foot placement: no bone '{name}'.");
    }

    private static int[] Chain(SkeletonPose pose, int root)
    {
        var bones = new List<int>();
        for (int i = 0; i < pose.BoneCount; ++i)
        {
            for (var b = i; b >= 0; b = pose.ParentOf(b))
            {
                if (b == root)
                {
                    bones.Add(i);
                    break;
                }
            }
        }
        return [.. bones];
    }
}

/// <summary>A character's foot placement between frames: smoothed offsets.</summary>
public struct FootPlacementState
{
    public float Pelvis, PelvisVelocity;
    public float LeftOffset, LeftVelocity;
    public float RightOffset, RightVelocity;
    public Vector3 LeftNormal, RightNormal;
    /// <summary>How planted each foot is in this frame's animation, 0 (swinging) to 1.</summary>
    public float LeftPlanted, RightPlanted;
    public bool Grounded;
    public FootLock LeftLock, RightLock;
    /// <summary>
    /// The fastest a planted foot slid across the ground this frame, metres per second: zero when feet stay
    /// where they plant (a measurement, for tuning).
    /// </summary>
    public float Slide;
}

/// <summary>Where a locked foot is held in the world, and how much.</summary>
public struct FootLock
{
    /// <summary>0 follows the animation, 1 holds the foot at <see cref="Position"/> and <see cref="Rotation"/>.</summary>
    public float Alpha;
    public bool Releasing;
    public Vector3 Position;
    public Quaternion Rotation;
    /// <summary>Where the foot was drawn last frame, for <see cref="FootPlacementState.Slide"/>.</summary>
    public Vector3 Last;
    public bool HasLast;
}

/// <summary>
/// Plants the feet on the ground the animation doesn't know about: stairs, slopes, ledge edges. After the
/// pose is sampled, each foot traces down to the ground under it; the hips drop by the lower foot's offset
/// so it can reach, and each leg is solved by two-bone IK to put its ankle at its own ground height, with
/// planted feet tilted to the surface. This is the standard pipeline: Unreal's Foot Placement and Leg IK
/// nodes (and the Advanced Locomotion System before them), Unity's Two Bone IK constraint, Godot's
/// TwoBoneIK3D. No authored data: the ankle's standing height is measured from the idle clip, and a foot
/// is planted when it is near it.
/// </summary>
public static class FootPlacementSystem
{
    /// <summary>
    /// Updates the offsets for this frame and returns how far to lower the whole model (zero or less).
    /// Call before posing; then <see cref="Solve"/> after sampling with the lowered model's transform.
    /// </summary>
    public static float Update(ref FootPlacementState state, FootPlacementRig rig, SkeletonPose pose, CollisionWorld world,
        Matrix world0, Vector3 basePosition, Vector3 velocity, bool grounded, FootPlacementSettings settings, float dt)
    {
        float left = 0f, right = 0f;
        state.LeftPlanted = Planted(pose, rig.Left, rig.AnkleHeight, settings);
        state.RightPlanted = Planted(pose, rig.Right, rig.AnkleHeight, settings);
        state.Grounded = grounded;
        var leftNormal = Vector3.Up;
        var rightNormal = Vector3.Up;
        var pelvis = 0f;
        if (settings.Enabled && grounded)
        {
            // The ground under the centre: the capsule's base can sit above it, resting on a step's edge.
            var standing = basePosition.Y;
            var top = basePosition + Vector3.Up * settings.TraceAbove;
            if (world.Raycast(top, Vector3.Down, settings.TraceAbove + settings.MaxDrop, out var under) && under.Normal.Y >= 0.1f)
                standing = MathF.Min(standing, under.Point.Y);
            var lowest = standing - settings.MaxDrop;
            // Each foot traces where it will be drawn: a locked foot is held away from where the animation
            // puts it, and must stand on the ground under it there, not under the animation's foot (at a
            // step's edge the two differ by the step).
            var leftHit = Trace(world, pose, rig.Left, state.LeftLock, world0, basePosition, lowest, settings, out left, out leftNormal);
            var rightHit = Trace(world, pose, rig.Right, state.RightLock, world0, basePosition, lowest, settings, out right, out rightNormal);
            // The hips drop for the lower planted foot that found ground: a swinging foot never pulls them
            // down (the Advanced Locomotion System turns foot IK off through each swing with its
            // Enable_FootIK curves; Unreal's Foot Placement only plants feet it detects as planted). A foot
            // that found none (over a ledge, or more than a step below the ground under the centre) hangs
            // as animated: it follows the hips rather than being held at the base.
            // Moving, the hips follow the (step-smoothed) capsule and only the feet adapt: on stairs each
            // planted foot is a step above or below, and following them bobs the body a step a stride.
            var speed = new Vector2(velocity.X, velocity.Z).Length();
            var still = 1f - MathHelper.Clamp((speed - settings.StillSpeed) / (settings.MovingSpeed - settings.StillSpeed), 0f, 1f);
            var leftWeight = state.LeftPlanted * still;
            var rightWeight = state.RightPlanted * still;
            if (leftHit)
                pelvis = MathF.Min(pelvis, left * leftWeight);
            if (rightHit)
                pelvis = MathF.Min(pelvis, right * rightWeight);
            if (!leftHit)
                left = pelvis;
            if (!rightHit)
                right = pelvis;
        }
        state.Pelvis = FollowCameraSystem.SmoothDamp(state.Pelvis, pelvis, ref state.PelvisVelocity, settings.Damping, dt);
        state.LeftOffset = FollowCameraSystem.SmoothDamp(state.LeftOffset, left, ref state.LeftVelocity, settings.Damping, dt);
        state.RightOffset = FollowCameraSystem.SmoothDamp(state.RightOffset, right, ref state.RightVelocity, settings.Damping, dt);
        state.LeftNormal = leftNormal;
        state.RightNormal = rightNormal;
        return state.Pelvis;
    }

    /// <summary>
    /// Moves each foot from where the lowered model put it to its own ground height, held where it planted
    /// while it is locked.
    /// </summary>
    public static void Solve(ref FootPlacementState state, FootPlacementRig rig, SkeletonPose pose, Matrix world, FootPlacementSettings settings, float dt)
    {
        var locking = settings.Enabled && settings.LockFeet && state.Grounded;
        state.Slide = 0f;
        if (!settings.Enabled && MathF.Abs(state.Pelvis) < 1e-4f && MathF.Abs(state.LeftOffset) < 1e-4f && MathF.Abs(state.RightOffset) < 1e-4f)
        {
            state.LeftLock = default;
            state.RightLock = default;
            return;
        }
        var toModel = Matrix.Invert(world);
        SolveLeg(rig.Left, pose, world, toModel, Raise(state.LeftOffset - state.Pelvis, state.LeftPlanted), state.LeftNormal, state.LeftPlanted,
            ref state.LeftLock, locking, settings, dt);
        SolveLeg(rig.Right, pose, world, toModel, Raise(state.RightOffset - state.Pelvis, state.RightPlanted), state.RightNormal, state.RightPlanted,
            ref state.RightLock, locking, settings, dt);
        state.Slide = MathF.Max(Slide(ref state.LeftLock, rig.Left, pose, world, state.LeftPlanted, state.Grounded, dt),
            Slide(ref state.RightLock, rig.Right, pose, world, state.RightPlanted, state.Grounded, dt));
    }

    /// <summary>How fast a planted foot moved across the ground since last frame, as drawn.</summary>
    private static float Slide(ref FootLock footLock, FootPlacementRig.Leg leg, SkeletonPose pose, Matrix world, float planted, bool grounded, float dt)
    {
        var drawn = Vector3.Transform(pose.ModelTransforms[leg.Foot].Translation, world);
        var slide = 0f;
        if (footLock.HasLast && grounded && planted >= 0.99f && dt > 0f)
            slide = new Vector2(drawn.X - footLock.Last.X, drawn.Z - footLock.Last.Z).Length() / dt;
        footLock.Last = drawn;
        footLock.HasLast = true;
        return slide;
    }

    /// <summary>
    /// Updates a foot's lock from how planted it is: it locks where the foot is drawn when the animation
    /// plants it, follows the animation down as it lifts but never back up (it only blends out, or locks
    /// anew; the Advanced Locomotion System's rule), and lets go over the release time when the animation
    /// has moved or turned too far from it.
    /// </summary>
    private static void UpdateLock(ref FootLock footLock, bool locking, float planted, Vector3 free, Quaternion freeRotation,
        FootPlacementSettings settings, float dt)
    {
        if (!locking)
        {
            footLock.Alpha = 0f;
            footLock.Releasing = false;
            return;
        }
        if (footLock.Alpha > 0f && !footLock.Releasing)
        {
            var away = new Vector2(footLock.Position.X - free.X, footLock.Position.Z - free.Z).Length();
            if (away > 1f)
                footLock.Alpha = 0f;   // teleported: let go at once
            else if (away > settings.UnlockDistance || Angle(Twist(freeRotation, footLock.Rotation)) > MathHelper.ToRadians(settings.UnlockAngleDegrees))
                footLock.Releasing = true;
        }
        if (footLock.Releasing)
        {
            // Over the release time, or sooner if the animation lifts the foot first: a lock never holds
            // a foot the animation has lifted.
            footLock.Alpha = MathF.Min(footLock.Alpha - dt / settings.UnlockTime, planted);
            if (footLock.Alpha > 0f)
                return;
            footLock.Alpha = 0f;
            footLock.Releasing = false;
        }
        if (planted >= 0.99f)
        {
            if (footLock.Alpha < 0.99f)
            {
                // Lock where the foot is drawn now (part way between the animation and the old lock), so
                // locking never jumps it.
                footLock.Position = Vector3.Lerp(free, footLock.Position, footLock.Alpha);
                footLock.Rotation = Quaternion.Slerp(freeRotation, footLock.Rotation, footLock.Alpha);
            }
            footLock.Alpha = 1f;
        }
        else
            footLock.Alpha = MathF.Min(footLock.Alpha, planted);
    }

    private static float Angle(Quaternion q) => 2f * MathF.Acos(MathHelper.Clamp(MathF.Abs(q.W), 0f, 1f));

    /// <summary>
    /// The turn about the world's up axis that takes one world rotation to another, the rest of the
    /// difference left out (the twist of a swing-twist decomposition).
    /// </summary>
    private static Quaternion Twist(Quaternion from, Quaternion to)
    {
        var delta = Quaternion.CreateFromRotationMatrix(Matrix.Transpose(Matrix.CreateFromQuaternion(from)) * Matrix.CreateFromQuaternion(to));
        var twist = new Quaternion(0f, delta.Y, 0f, delta.W);
        var length = twist.Length();
        return length > 1e-6f ? twist * (1f / length) : Quaternion.Identity;
    }

    /// <summary>
    /// How far to move a foot: a planted foot all the way to its ground; a swinging one only up, out of
    /// ground higher than the lowered hips carry it over (a step it would swing through), never down.
    /// </summary>
    private static float Raise(float toGround, float planted) => toGround * planted + MathF.Max(0f, toGround) * (1f - planted);

    /// <summary>How planted a foot is in the sampled animation, from its height above its standing height.</summary>
    private static float Planted(SkeletonPose pose, FootPlacementRig.Leg leg, float ankleHeight, FootPlacementSettings settings)
    {
        var lift = pose.ModelTransforms[leg.Foot].Translation.Y - ankleHeight;
        return 1f - MathHelper.Clamp((lift - settings.PlantedHeight) / settings.PlantFade, 0f, 1f);
    }

    private static bool Trace(CollisionWorld world, SkeletonPose pose, FootPlacementRig.Leg leg, in FootLock footLock, Matrix world0,
        Vector3 basePosition, float lowest, FootPlacementSettings settings, out float offset, out Vector3 normal)
    {
        offset = 0f;
        normal = Vector3.Up;
        var foot = Vector3.Transform(pose.ModelTransforms[leg.Foot].Translation, world0);
        if (footLock.Alpha > 0f)
        {
            // Last frame's lock: where the foot will be held across the ground this frame, unless it lets go.
            foot.X = MathHelper.Lerp(foot.X, footLock.Position.X, footLock.Alpha);
            foot.Z = MathHelper.Lerp(foot.Z, footLock.Position.Z, footLock.Alpha);
        }
        var origin = new Vector3(foot.X, basePosition.Y + settings.TraceAbove, foot.Z);
        if (!world.Raycast(origin, Vector3.Down, origin.Y - lowest, out var hit) || hit.Normal.Y < 0.1f)
            return false;
        if (hit.Normal.Y >= settings.MinTiltNormalY)
            normal = hit.Normal;
        offset = MathF.Min(hit.Point.Y - basePosition.Y, settings.MaxRise);
        return true;
    }

    private static void SolveLeg(FootPlacementRig.Leg leg, SkeletonPose pose, Matrix world, Matrix toModel, float raise,
        Vector3 groundNormal, float planted, ref FootLock footLock, bool locking, FootPlacementSettings settings, float dt)
    {
        var m = pose.ModelTransforms;
        var a = m[leg.Thigh].Translation;
        var b = m[leg.Knee].Translation;
        var c = m[leg.Foot].Translation;
        var footBefore = m[leg.Foot];

        // Where the animation and the ground put the foot (straight up in the world by its raise), and how
        // it would turn: tilted to the ground as much as it is planted.
        var free = Vector3.Transform(c, world) + Vector3.Up * raise;
        var tilt = Quaternion.Identity;
        var normal = Vector3.Normalize(Vector3.TransformNormal(groundNormal, toModel));
        var up = Vector3.Normalize(Vector3.TransformNormal(Vector3.Up, toModel));
        var axis = Vector3.Cross(up, normal);
        if (axis.LengthSquared() > 1e-8f && planted > 0f)
        {
            var angle = MathF.Acos(MathHelper.Clamp(Vector3.Dot(up, normal), -1f, 1f)) * planted;
            tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
        }
        var footRotation = Orthonormal(footBefore) * Matrix.CreateFromQuaternion(tilt);
        var worldRotation = Orthonormal(world);
        var freeRotation = Quaternion.CreateFromRotationMatrix(footRotation * worldRotation);

        // Held where it locked, across the ground; its height stays the ground's under the animation.
        UpdateLock(ref footLock, locking, planted, free, freeRotation, settings, dt);
        var held = free;
        if (footLock.Alpha > 0f)
        {
            held.X = MathHelper.Lerp(free.X, footLock.Position.X, footLock.Alpha);
            held.Z = MathHelper.Lerp(free.Z, footLock.Position.Z, footLock.Alpha);
            // Only the foot's turn about the vertical is held, so it doesn't twist on the ground; its pitch
            // and roll stay the animation's, tilted to the ground. A foot can plant still rolling onto its
            // heel or toe, and holding that tilt sank it into the floor for as long as it stayed locked.
            var turn = Quaternion.Slerp(Quaternion.Identity, Twist(freeRotation, footLock.Rotation), footLock.Alpha);
            footRotation = Matrix.CreateFromQuaternion(freeRotation) * Matrix.CreateFromQuaternion(turn) * Matrix.Transpose(worldRotation);
        }
        var target = Vector3.Transform(held, toModel);

        // Two-bone IK by joint positions (Unreal's AnimationCore::SolveTwoBoneIK): the knee goes where both
        // bone lengths meet, in the plane the animation bent it in; each bone then turns to point there.
        var upper = Vector3.Distance(a, b);
        var lower = Vector3.Distance(b, c);
        var toTarget = target - a;
        var reach = toTarget.Length();
        if (reach < 1e-4f)
            return;
        var direction = toTarget / reach;
        reach = MathHelper.Clamp(reach, MathF.Abs(upper - lower) + 1e-3f, upper + lower - 1e-3f);
        var along = (upper * upper - lower * lower + reach * reach) / (2f * reach);
        var across = MathF.Sqrt(MathF.Max(0f, upper * upper - along * along));
        // The knee bends about the animation's own hinge axis (the normal of its thigh-knee-ankle plane),
        // not toward where the animated knee sits off the new line: a held foot away from the animation's
        // swings that line past the animated knee, and the knee would flip backwards.
        var hinge = Vector3.Cross(b - a, c - b);
        if (hinge.LengthSquared() < 1e-10f)
            return;   // straight leg with no bend plane: leave it as animated
        var bend = Vector3.Cross(direction, Vector3.Normalize(hinge));
        if (bend.LengthSquared() < 1e-8f)
            return;
        bend.Normalize();   // direction × (upper × lower): toward the side the animation bent the knee
        var knee = a + direction * along + bend * across;

        RotateChain(m, leg.ThighChain, a, b - a, knee - a);
        var ankle = m[leg.Foot].Translation;
        RotateChain(m, leg.KneeChain, knee, ankle - knee, a + direction * reach - knee);

        // The foot keeps its animated rotation (the leg's turns mustn't swing it), tilted to the ground, or
        // the rotation it locked with.
        var footAfter = WithScale(footRotation, footBefore);
        footAfter.Translation = m[leg.Foot].Translation;
        var change = Matrix.Invert(m[leg.Foot]) * footAfter;
        foreach (var bone in leg.FootChain)
            m[bone] *= change;
    }

    /// <summary>A transform's rotation alone: its axes normalized, no translation.</summary>
    private static Matrix Orthonormal(Matrix m)
    {
        var right = Vector3.Normalize(m.Right);
        var up = Vector3.Normalize(m.Up);
        var backward = Vector3.Normalize(m.Backward);
        return new Matrix(right.X, right.Y, right.Z, 0f, up.X, up.Y, up.Z, 0f, backward.X, backward.Y, backward.Z, 0f, 0f, 0f, 0f, 1f);
    }

    /// <summary>A rotation with another transform's axis scales.</summary>
    private static Matrix WithScale(Matrix rotation, Matrix scaled)
    {
        var result = rotation;
        result.Right *= scaled.Right.Length();
        result.Up *= scaled.Up.Length();
        result.Backward *= scaled.Backward.Length();
        return result;
    }

    /// <summary>Turns a bone and everything below it about a pivot, so that one direction points along another.</summary>
    private static void RotateChain(Matrix[] m, int[] chain, Vector3 pivot, Vector3 from, Vector3 to)
    {
        var rotation = FromTo(from, to);
        if (rotation == Quaternion.Identity)
            return;
        var turn = Matrix.CreateTranslation(-pivot) * Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(pivot);
        foreach (var bone in chain)
            m[bone] *= turn;
    }

    /// <summary>The shortest rotation taking one direction to another (Unreal's FQuat::FindBetween).</summary>
    private static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        var f = Vector3.Normalize(from);
        var t = Vector3.Normalize(to);
        var dot = Vector3.Dot(f, t);
        if (dot > 1f - 1e-6f)
            return Quaternion.Identity;
        var axis = Vector3.Cross(f, t);
        if (axis.LengthSquared() < 1e-10f)
            return Quaternion.Identity;   // opposite: never asked of a leg
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(MathHelper.Clamp(dot, -1f, 1f)));
    }
}

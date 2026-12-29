using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>
/// Reads the weapon paths of moves that have a clip out of the clip, once, at load. The simulation then
/// follows a table of keys as it does for a written move and never samples a skeleton, and what it follows
/// is what the clip draws. The clips were made with empty hands, whose fists point a sword at odd angles, so
/// the weapon's direction and whether both hands hold it stay as the move's own keys say.
/// </summary>
public static class ClipBaker
{
    private const float Step = 1f / 90f;

    public static void Bake(FighterRig rig, Model model, AnimationSet animations, params MoveDefinition[] moves)
    {
        var pose = new SkeletonPose(model);
        foreach (var move in moves)
        {
            if (move.Clip is not { } clip)
                continue;
            var written = move.Keys;
            var keys = new List<PoseKey>();
            // The first written key is the wind-up, which the fighter flows into from any pose; the last is its guard.
            var start = MathF.Min(clip.Start, written[0].Time);
            for (var time = start; time < clip.End + Step * 0.5f; time += Step)
            {
                var key = WeaponPath.Sample(written, in written[0].Pose, time);
                Read(rig, pose, animations, clip.Name, clip.At(time), ref key);
                keys.Add(new PoseKey(time, key, keys.Count == 0 ? Ease.Out : Ease.Linear));
            }
            keys.Add(new PoseKey(move.Duration, written[^1].Pose, Ease.InOut));
            move.Keys = [.. keys];
        }
    }

    private static void Read(FighterRig rig, SkeletonPose pose, AnimationSet animations, string clip, float time, ref WeaponPose key)
    {
        var state = new AnimationState();
        AnimationPlayer.Play(ref state, animations, AnimationLayer.Base, clip, playbackSpeed: 1f, transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref state, time);
        pose.Sample(ref state, ref animations);
        var m = pose.ModelTransforms;
        Vector3 At(in FighterRig.Joint joint) => (m[joint.Bone] * rig.ToCharacter).Translation;

        var hand = At(in rig.RightArm.End);
        var forearm = Vector3.Normalize(hand - At(in rig.RightArm.Lower));
        var grasp = WeaponHold.Take(forearm, key.Blade, Vector3.TransformNormal(rig.RightFist.Across, m[rig.RightArm.End.Bone] * rig.ToCharacter));
        key.Hand = hand + rig.RightFist.ChannelOf(grasp.Along, grasp.Across);
        key.OffHand = At(in rig.LeftArm.End);
        var left = At(in rig.LeftLeg.End);
        var right = At(in rig.RightLeg.End);
        key.LeftFoot = new Vector2(left.X, left.Z);
        key.RightFoot = new Vector2(right.X, right.Z);
        // The trunk is the clip's too.
        key.Twist = key.Lean = key.Roll = key.Drop = 0f;
        key.Shift = Vector2.Zero;
    }
}

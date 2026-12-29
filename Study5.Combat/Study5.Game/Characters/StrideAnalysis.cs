using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;

namespace Study5.Game.Characters;

/// <summary>Which clips a character moves with, and how their speed matches its own. Data only.</summary>
public sealed class LocomotionSettings
{
    public string IdleClip = "idle";
    public string RunClip = "run_forward";
    /// <summary>
    /// The playback rates the run is scaled within. Outside them the feet slide; a walk clip would cover
    /// the slow end (blend spaces in Unreal and Unity blend walk and run by speed).
    /// </summary>
    public float MinRunRate = 0.55f;
    public float MaxRunRate = 1.7f;
    public float TransitionTime = 0.18f;
}

/// <summary>
/// Measures a looping locomotion clip at load: how fast its planted foot moves backward (the ground speed
/// the clip is made for) and which way the character faces in it. Distance and speed warping in Unreal
/// read the same from root motion or foot curves; this clip is in place, so the feet are measured.
/// </summary>
public static class StrideAnalysis
{
    public static void Measure(Model model, AnimationSet set, string clip, string leftFoot, string rightFoot,
        out float speed, out Vector2 forward)
    {
        var pose = new SkeletonPose(model);
        var left = pose.FindBone(leftFoot);
        var right = pose.FindBone(rightFoot);
        var state = new AnimationState();
        AnimationPlayer.Play(ref state, set, AnimationLayer.Base, clip, transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref state, 0f);

        const int samples = 240;
        var duration = set.GetAnimation(clip).DurationInSeconds;
        var dt = duration / samples;
        var feet = new Vector3[2, samples];
        var lowest = float.MaxValue;
        for (int i = 0; i < samples; ++i)
        {
            pose.Sample(ref state, ref set);
            feet[0, i] = pose.ModelTransforms[left].Translation;
            feet[1, i] = pose.ModelTransforms[right].Translation;
            lowest = MathF.Min(lowest, MathF.Min(feet[0, i].Y, feet[1, i].Y));
            AnimationPlayer.UpdateTime(ref state, dt);
        }

        // A foot on the ground is at the clip's lowest height (give or take a few centimetres as it rolls);
        // a run spends part of each stride with both feet in the air, which must not count.
        const float contact = 0.03f;
        var sum = Vector2.Zero;
        var count = 0;
        for (int foot = 0; foot < 2; ++foot)
        {
            for (int i = 0; i < samples; ++i)
            {
                var previous = feet[foot, (i + samples - 1) % samples];
                var next = feet[foot, (i + 1) % samples];
                if (feet[foot, i].Y > lowest + contact || previous.Y > lowest + contact || next.Y > lowest + contact)
                    continue;
                var velocity = (next - previous) / (2f * dt);
                sum += new Vector2(velocity.X, velocity.Z);
                ++count;
            }
        }
        var average = count > 0 ? sum / count : Vector2.Zero;
        speed = average.Length();
        forward = speed > 1e-3f ? -average / speed : Vector2.UnitY;
    }
}

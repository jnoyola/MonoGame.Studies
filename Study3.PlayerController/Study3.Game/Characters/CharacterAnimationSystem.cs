using Microsoft.Xna.Framework;
using Study3.ContentFramework.Models;
using Study3.Game.Animations;
using Study3.Game.Cameras;

namespace Study3.Game.Characters;

/// <summary>Which clips a character moves with, and how their speed matches its own. Data only.</summary>
public sealed class LocomotionSettings
{
    public string IdleClip = "idle";
    public string RunClip = "run_forward";
    /// <summary>
    /// The ground speed the run clip's feet move at, metres per second, measured from the clip at load
    /// (<see cref="StrideAnalysis"/>): playback scales by speed over this, so the feet don't slide.
    /// </summary>
    public float RunClipSpeed = 5f;
    /// <summary>
    /// The playback rates the run is scaled within. Outside them the feet slide; a walk clip would cover
    /// the slow end (blend spaces in Unreal and Unity blend walk and run by speed).
    /// </summary>
    public float MinRunRate = 0.55f;
    public float MaxRunRate = 1.7f;
    public float IdleBelowSpeed = 0.3f;
    public float TransitionTime = 0.18f;
    /// <summary>Playback rate in the air: the stride nearly freezes, a stand-in for jump and fall clips.</summary>
    public float AirRate = 0.15f;
}

/// <summary>A character's animation state between frames: its layers.</summary>
public struct LocomotionState
{
    public AnimationState Animation;
    public bool Running;
}

/// <summary>
/// Picks a character's locomotion clips from its movement each frame: idle or run, with the run's playback
/// matched to the ground speed (Unreal's speed warping and stride matching; Unity's root-speed-matched
/// blend trees), and a near-freeze in the air.
/// </summary>
public static class CharacterAnimationSystem
{
    public static void Update(ref LocomotionState state, ref AnimationSet set, in CharacterBody body, LocomotionSettings settings, float dt)
    {
        var speed = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
        if (body.IsGrounded)
            state.Running = speed > settings.IdleBelowSpeed;

        ref var animation = ref state.Animation;
        if (state.Running)
        {
            var rate = body.IsGrounded
                ? Math.Clamp(speed / settings.RunClipSpeed, settings.MinRunRate, settings.MaxRunRate)
                : settings.AirRate;
            AnimationPlayer.Play(ref animation, set, AnimationLayer.Base, settings.RunClip, playbackSpeed: rate, transitionDuration: settings.TransitionTime);
        }
        else
        {
            AnimationPlayer.Play(ref animation, set, AnimationLayer.Base, settings.IdleClip, transitionDuration: settings.TransitionTime);
        }
        AnimationPlayer.UpdateTime(ref animation, dt);
    }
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

using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>
/// Turns the weapon through each cut the way an arm swings one. The hand's path says where a cut goes; the
/// weapon trails behind the forearm, opposite to its travel, and whips forward as the blow lands. As the
/// edge is on the knuckles' side of a fist, a weapon that trails leads with its edge. Worked out once at
/// load, by posing the fighter through the move and watching its arm, and written into the move's keys, so
/// hits, trail and picture go on sharing one path. For one arm: two hands bring a weapon over the top on an
/// arc of its own, which those moves have written.
/// </summary>
public static class CutBaker
{
    private const float Step = 1f / 90f;
    /// <summary>Degrees the weapon trails the forearm: cocked before the cut, at its start, and where it ends.</summary>
    private const float Cocked = 88f, Starting = 78f, Ending = 24f;
    /// <summary>Seconds over which it leaves the written direction before the cut, and how long after it goes back to it.</summary>
    private const float Into = 0.07f, Held = 0.09f, OutOf = 0.16f;

    public static void Bake(FighterRig rig, FighterPoseSystem poses, Model model, FighterDefinition definition, params MoveDefinition[] moves)
    {
        var visual = new FighterVisual(model);
        foreach (var move in moves)
        {
            var (from, to) = move.Finisher ? (move.BlowAt - 0.12f, move.BlowAt + 0.03f) : (move.ActiveStart, move.ActiveEnd);
            var first = move.Keys[0].Time;
            var count = (int)MathF.Ceiling((move.Duration - first) / Step) + 1;
            var keys = new WeaponPose[count];
            var forearms = new Vector3[count];
            var ahead = new Vector3[count];
            float At(int i) => MathF.Min(first + i * Step, move.Duration);
            for (int i = 0; i < count; ++i)
            {
                keys[i] = WeaponPath.Sample(move.Keys, in move.Keys[0].Pose, At(i));
                visual.Reset(definition);
                // A long frame, so that everything that eases has arrived.
                var view = new FighterView { Pose = keys[i], Kind = ActionKind.Attack, Move = move, Time = At(i), ClipTime = At(i), Alert = true, Dt = 1f };
                poses.Update(visual, in view, 0f);
                var m = visual.Pose.ModelTransforms;
                var hand = m[rig.RightArm.End.Bone].Translation;
                forearms[i] = Vector3.Normalize(hand - m[rig.RightArm.Lower.Bone].Translation);
                ahead[i] = Vector3.TransformNormal(hand + forearms[i] * 0.6f, Matrix.CreateRotationY(keys[i].Spin));
            }

            // Which way the arm carries the weapon, square to the forearm, in the fighter's own turning space.
            var travels = new Vector3[count];
            int start = 0, end = 0;
            for (int i = 0; i < count; ++i)
            {
                if (At(i) < from)
                    start = i + 1;
                if (At(i) <= to)
                    end = i;
                var travel = ahead[Math.Min(i + 1, count - 1)] - ahead[Math.Max(i - 1, 0)];
                travels[i] = Vector3.TransformNormal(travel, Matrix.CreateRotationY(-keys[i].Spin));
            }
            for (int pass = 0; pass < 3; ++pass)
            {
                var last = travels[start];
                for (int i = start + 1; i < end; ++i)
                {
                    var here = travels[i];
                    travels[i] = (last + here * 2f + travels[i + 1]) * 0.25f;
                    last = here;
                }
            }

            var baked = new PoseKey[count];
            for (int i = 0; i < count; ++i)
            {
                var time = At(i);
                var forearm = forearms[i];
                // Before and after the cut there is no travel to speak of: it keeps to the cut's own.
                var travel = travels[Math.Clamp(i, start, end)];
                var behind = -(travel - forearm * Vector3.Dot(travel, forearm));
                if (behind.LengthSquared() > 1e-8f)
                {
                    var through = MathHelper.Clamp((time - from) / (to - from), 0f, 1f);
                    var angle = MathHelper.ToRadians(time < from ? MathHelper.Lerp(Starting, Cocked, MathHelper.Clamp((from - time) / Into, 0f, 1f))
                        : MathHelper.Lerp(Starting, Ending, WeaponPath.Apply(Ease.InOut, through)));
                    var blade = forearm * MathF.Cos(angle) + Vector3.Normalize(behind) * MathF.Sin(angle);
                    var weight = MathHelper.Clamp((time - (from - Into)) / Into, 0f, 1f) * MathHelper.Clamp((to + Held + OutOf - time) / OutOf, 0f, 1f);
                    keys[i].Blade = WeaponPose.TurnToward(keys[i].Blade, blade, WeaponPath.Apply(Ease.InOut, weight));
                }
                baked[i] = new PoseKey(time, keys[i], i == 0 ? move.Keys[0].Ease : Ease.Linear);
            }
            move.Keys = baked;
        }
    }
}

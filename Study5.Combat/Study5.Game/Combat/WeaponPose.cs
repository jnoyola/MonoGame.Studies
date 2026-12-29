using Microsoft.Xna.Framework;

namespace Study5.Game.Combat;

/// <summary>
/// Where a fighter holds its weapon and how its body carries it, in the character's own space (metres;
/// +Y up, +Z ahead, +X to its left, the feet at the origin). Attacks are authored as a few of these over
/// time, and both sides read them: the simulation sweeps the blade they describe to find hits, and the
/// skeleton is solved to hold it (<see cref="Presentation.FighterPoseSystem"/>). So what is drawn is what
/// hits, without sampling a skeleton in the simulation.
/// </summary>
public struct WeaponPose
{
    /// <summary>The weapon hand's grip, and the unit direction the weapon points from it.</summary>
    public Vector3 Hand, Blade;
    /// <summary>The free hand; ignored as far as <see cref="Grip"/> puts it on the weapon.</summary>
    public Vector3 OffHand;
    /// <summary>1 holds the weapon with both hands.</summary>
    public float Grip;
    /// <summary>The torso's turn over the hips (positive left), lean forward and roll to the left, radians.</summary>
    public float Twist, Lean, Roll;
    /// <summary>How far the hips sink, metres: weight going into a strike.</summary>
    public float Drop;
    /// <summary>The whole body's turn on top of its facing, radians: a spinning strike.</summary>
    public float Spin;
    /// <summary>The hips' offset over the feet (X left, Y ahead).</summary>
    public Vector2 Shift;
    /// <summary>Where the feet stand (X left, Y ahead); they step there, they don't slide.</summary>
    public Vector2 LeftFoot, RightFoot;

    /// <summary>
    /// Between two poses. The hand travels round the body's axis rather than straight through it, and the
    /// weapon's direction turns along the shortest arc: swings stay arcs however few keys they have.
    /// </summary>
    public static WeaponPose Blend(in WeaponPose a, in WeaponPose b, float t) => new()
    {
        Hand = AroundBody(a.Hand, b.Hand, t),
        Blade = TurnToward(a.Blade, b.Blade, t),
        OffHand = Vector3.Lerp(a.OffHand, b.OffHand, t),
        Grip = MathHelper.Lerp(a.Grip, b.Grip, t),
        Twist = MathHelper.Lerp(a.Twist, b.Twist, t),
        Lean = MathHelper.Lerp(a.Lean, b.Lean, t),
        Roll = MathHelper.Lerp(a.Roll, b.Roll, t),
        Drop = MathHelper.Lerp(a.Drop, b.Drop, t),
        Spin = MathHelper.Lerp(a.Spin, b.Spin, t),
        Shift = Vector2.Lerp(a.Shift, b.Shift, t),
        LeftFoot = Vector2.Lerp(a.LeftFoot, b.LeftFoot, t),
        RightFoot = Vector2.Lerp(a.RightFoot, b.RightFoot, t),
    };

    /// <summary>The weapon in the world: its grip and its tip, for a fighter standing at a place and facing.</summary>
    public readonly void InWorld(Vector3 position, float yaw, float scale, float length, out Vector3 grip, out Vector3 tip)
    {
        var turn = Matrix.CreateRotationY(yaw + Spin);
        grip = position + Vector3.TransformNormal(Hand, turn) * scale;
        tip = grip + Vector3.TransformNormal(Blade, turn) * (length * scale);
    }

    private static Vector3 AroundBody(Vector3 a, Vector3 b, float t)
    {
        var radiusA = MathF.Sqrt(a.X * a.X + a.Z * a.Z);
        var radiusB = MathF.Sqrt(b.X * b.X + b.Z * b.Z);
        if (radiusA < 0.05f || radiusB < 0.05f)
            return Vector3.Lerp(a, b, t);
        var angleA = MathF.Atan2(a.X, a.Z);
        var angle = angleA + MathHelper.WrapAngle(MathF.Atan2(b.X, b.Z) - angleA) * t;
        var radius = MathHelper.Lerp(radiusA, radiusB, t);
        return new Vector3(MathF.Sin(angle) * radius, MathHelper.Lerp(a.Y, b.Y, t), MathF.Cos(angle) * radius);
    }

    public static Vector3 TurnToward(Vector3 a, Vector3 b, float t)
    {
        var dot = MathHelper.Clamp(Vector3.Dot(a, b), -1f, 1f);
        if (dot > 0.9999f)
            return b;
        var axis = Vector3.Cross(a, b);
        if (axis.LengthSquared() < 1e-6f)
            axis = Vector3.Up;   // opposite: any arc will do, and level ones suit swings
        return Vector3.Transform(a, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot) * t));
    }
}

/// <summary>How the weapon travels into a key from the one before.</summary>
public enum Ease : byte { Linear, In, Out, OutStrong, InOut }

/// <summary>One key of a move: the pose reached at a time, and how it is reached.</summary>
public readonly struct PoseKey(float time, WeaponPose pose, Ease ease)
{
    public readonly float Time = time;
    public readonly WeaponPose Pose = pose;
    public readonly Ease Ease = ease;
}

/// <summary>Samples a move's keys.</summary>
public static class WeaponPath
{
    /// <summary>
    /// The pose at a time. The first key is reached from <paramref name="from"/>, whatever pose the fighter
    /// was in when the move began, so any move flows out of any other without authored transitions.
    /// </summary>
    public static WeaponPose Sample(PoseKey[] keys, in WeaponPose from, float time)
    {
        var start = 0f;
        for (int i = 0; i < keys.Length; ++i)
        {
            ref readonly var key = ref keys[i];
            if (time < key.Time)
            {
                var t = Apply(key.Ease, MathHelper.Clamp((time - start) / MathF.Max(key.Time - start, 1e-4f), 0f, 1f));
                return i == 0 ? WeaponPose.Blend(in from, in key.Pose, t) : WeaponPose.Blend(in keys[i - 1].Pose, in key.Pose, t);
            }
            start = key.Time;
        }
        return keys[^1].Pose;
    }

    public static float Apply(Ease ease, float t) => ease switch
    {
        Ease.In => t * t,
        Ease.Out => 1f - (1f - t) * (1f - t),
        Ease.OutStrong => 1f - MathF.Pow(1f - t, 4f),
        Ease.InOut => t * t * (3f - 2f * t),
        _ => t,
    };
}

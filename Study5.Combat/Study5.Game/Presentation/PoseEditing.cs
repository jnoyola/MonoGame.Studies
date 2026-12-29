using Microsoft.Xna.Framework;

namespace Study5.Game.Presentation;

/// <summary>Turning and bending parts of a sampled pose, whose bones are transforms in one shared space.</summary>
public static class PoseEditing
{
    public static void Turn(Matrix[] m, int[] chain, Vector3 pivot, Matrix rotation)
    {
        var turn = Matrix.CreateTranslation(-pivot) * rotation * Matrix.CreateTranslation(pivot);
        foreach (var bone in chain)
            m[bone] *= turn;
    }

    public static void Turn(Matrix[] m, in FighterRig.Joint joint, Matrix rotation) => Turn(m, joint.Chain, m[joint.Bone].Translation, rotation);

    /// <summary>The rotation that tips something upright over toward a level direction.</summary>
    public static Matrix Tip(Vector3 toward, float angle)
    {
        var axis = Vector3.Cross(Vector3.Up, toward);
        return axis.LengthSquared() < 1e-8f || MathF.Abs(angle) < 1e-5f ? Matrix.Identity : Matrix.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
    }

    public static Matrix FromTo(Vector3 from, Vector3 to)
    {
        from.Normalize();
        to.Normalize();
        var dot = MathHelper.Clamp(Vector3.Dot(from, to), -1f, 1f);
        if (dot > 1f - 1e-7f)
            return Matrix.Identity;
        var axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() < 1e-10f)
            axis = Vector3.Cross(from, MathF.Abs(from.Y) < 0.9f ? Vector3.Up : Vector3.Right);
        return Matrix.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
    }

    /// <summary>
    /// Two-bone IK by joint positions (Unreal's SolveTwoBoneIK; Study 3's legs): puts the limb's end at a
    /// target, the middle joint bending toward <paramref name="pole"/>. <paramref name="weight"/> blends the
    /// target from where the animation had it.
    /// </summary>
    public static void Reach(Matrix[] m, in FighterRig.Limb limb, Vector3 target, Vector3 pole, float weight)
    {
        var a = m[limb.Upper.Bone].Translation;
        var b = m[limb.Lower.Bone].Translation;
        var c = m[limb.End.Bone].Translation;
        target = Vector3.Lerp(c, target, weight);
        var upper = Vector3.Distance(a, b);
        var lower = Vector3.Distance(b, c);
        var to = target - a;
        var reach = to.Length();
        if (reach < 1e-4f)
            return;
        var direction = to / reach;
        reach = MathHelper.Clamp(reach, MathF.Abs(upper - lower) + 0.01f, (upper + lower) * 0.998f);
        var along = (upper * upper - lower * lower + reach * reach) / (2f * reach);
        var across = MathF.Sqrt(MathF.Max(0f, upper * upper - along * along));

        // The animated elbow or knee eases toward the pole with the weight, so a light touch keeps the
        // animation's own bend.
        var current = b - a - direction * Vector3.Dot(b - a, direction);
        var wanted = pole - direction * Vector3.Dot(pole, direction);
        if (current.LengthSquared() < 1e-8f)
            current = wanted;
        if (wanted.LengthSquared() < 1e-8f)
            wanted = current;
        if (current.LengthSquared() < 1e-8f)
            return;
        var bend = Vector3.Lerp(Vector3.Normalize(current), Vector3.Normalize(wanted), weight);
        if (bend.LengthSquared() < 1e-6f)
            bend = wanted;
        bend.Normalize();
        var middle = a + direction * along + bend * across;

        Turn(m, limb.Upper.Chain, a, FromTo(b - a, middle - a));
        var end = m[limb.End.Bone].Translation;
        Turn(m, limb.Lower.Chain, middle, FromTo(end - middle, a + direction * reach - middle));
    }

    /// <summary>Which way a limb is bent now: from the line between its ends to its middle joint.</summary>
    public static Vector3 Bend(Matrix[] m, in FighterRig.Limb limb)
    {
        var a = m[limb.Upper.Bone].Translation;
        var along = Vector3.Normalize(m[limb.End.Bone].Translation - a);
        var out_ = m[limb.Lower.Bone].Translation - a;
        out_ -= along * Vector3.Dot(out_, along);
        return out_.LengthSquared() > 1e-6f ? Vector3.Normalize(out_) : Vector3.Down;
    }
}

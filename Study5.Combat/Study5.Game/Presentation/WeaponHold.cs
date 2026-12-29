using Microsoft.Xna.Framework;
using Study5.Game.Physics;

namespace Study5.Game.Presentation;

/// <summary>
/// A closed fist as something to hold with, in its hand bone's own axes: along the knuckles, across toward
/// the thumb, out of the palm, and the middle of the channel the fingers close round.
/// </summary>
public readonly struct Fist(Vector3 along, Vector3 across, Vector3 palm)
{
    /// <summary>The channel's middle from the wrist, measured on the closed fist: metres along, across and out of the palm.</summary>
    private const float ReachAlong = 0.092f, ReachAcross = -0.027f, ReachPalm = 0.03f;

    public readonly Vector3 Along = along, Across = across, Palm = palm;
    public Vector3 Channel => Along * ReachAlong + Across * ReachAcross + Palm * ReachPalm;

    /// <summary>The way out of the palm for a hand turned some way: which side it is on depends on the hand.</summary>
    public Vector3 PalmOf(Vector3 along, Vector3 across)
        => Vector3.Cross(along, across) * MathF.Sign(Vector3.Dot(Vector3.Cross(Along, Across), Palm));

    public Vector3 ChannelOf(Vector3 along, Vector3 across)
        => along * ReachAlong + across * ReachAcross + PalmOf(along, across) * ReachPalm;
}

/// <summary>A hand turned to a weapon, and the weapon as that hand can hold it.</summary>
public struct Grasp
{
    /// <summary>The hand's directions: the knuckles', and the thumb side's.</summary>
    public Vector3 Along, Across;
    /// <summary>How far the weapon leans from square across the fist toward the knuckles, radians.</summary>
    public float Slant;

    public readonly Vector3 Blade => Across * MathF.Cos(Slant) + Along * MathF.Sin(Slant);
    /// <summary>The cutting edge, which a grip puts on the knuckles' side.</summary>
    public readonly Vector3 Edge => Along * MathF.Cos(Slant) - Across * MathF.Sin(Slant);
}

/// <summary>
/// Holding a weapon the way an arm can. The weapon lies in the plane of the forearm and the thumb, so
/// pointing it further forward takes two things, as it does for a person: the wrist bends toward the little
/// finger, and the handle slants across the palm. Neither goes past what a hand does.
/// </summary>
public static class WeaponHold
{
    private const float WristMost = 0.75f, WristLeast = -0.5f, SlantMost = 0.65f;
    /// <summary>Metres a weapon keeps from its holder's body and from the floor.</summary>
    private const float Margin = 0.03f, Floor = 0.03f;

    /// <summary>
    /// The hand for a forearm pointing one way and a weapon another. <paramref name="thumb"/> is where the
    /// thumb is now, which settles it when the two are in line and either way up would do.
    /// </summary>
    public static Grasp Take(Vector3 forearm, Vector3 blade, Vector3 thumb)
    {
        var cos = MathHelper.Clamp(Vector3.Dot(forearm, blade), -1f, 1f);
        var side = blade - forearm * cos;
        side += (thumb - forearm * Vector3.Dot(thumb, forearm)) * 0.05f;
        side.Normalize();
        var forward = MathHelper.PiOver2 - MathF.Acos(cos);
        var slant = MathHelper.Clamp(0.12f + forward * 0.45f, 0f, SlantMost);
        var wrist = MathHelper.Clamp(forward - slant, WristLeast, WristMost);
        return new Grasp
        {
            Along = forearm * MathF.Cos(wrist) - side * MathF.Sin(wrist),
            Across = forearm * MathF.Sin(wrist) + side * MathF.Cos(wrist),
            Slant = slant,
        };
    }

    /// <summary>Brings a fist's channel to a place with the weapon pointing a way, or as near as the wrist allows.</summary>
    public static Grasp Hold(Matrix[] m, in FighterRig.Limb arm, in Fist fist, Vector3 at, Vector3 blade, Vector3 pole, float weight)
    {
        var grasp = default(Grasp);
        for (int pass = 0; pass < 2; ++pass)
        {
            // Where the wrist goes depends on how the hand is turned, and that on the forearm: twice settles it.
            var toward = pass == 0 ? at : m[arm.End.Bone].Translation;
            grasp = Take(Vector3.Normalize(toward - m[arm.Lower.Bone].Translation), blade, Vector3.TransformNormal(fist.Across, m[arm.End.Bone]));
            PoseEditing.Reach(m, in arm, at - fist.ChannelOf(grasp.Along, grasp.Across), pole, weight);
        }

        var hand = m[arm.End.Bone];
        var forearm = Vector3.Normalize(hand.Translation - m[arm.Lower.Bone].Translation);
        var thumb = Vector3.TransformNormal(fist.Across, hand);
        grasp = Take(forearm, blade, thumb);
        // Half of the hand's roll comes from the forearm, whose two bones cross; all of it at the wrist wrings it.
        var now = thumb - forearm * Vector3.Dot(thumb, forearm);
        var then = grasp.Across - forearm * Vector3.Dot(grasp.Across, forearm);
        if (now.LengthSquared() > 1e-4f && then.LengthSquared() > 1e-4f)
        {
            var roll = MathF.Atan2(Vector3.Dot(Vector3.Cross(now, then), forearm), Vector3.Dot(now, then));
            // Nearly half a turn could go either way, so there the forearm stays out of it.
            roll *= 0.5f * MathHelper.Clamp((MathHelper.Pi - MathF.Abs(roll)) / 0.8f, 0f, 1f);
            PoseEditing.Turn(m, in arm.Lower, Matrix.CreateFromAxisAngle(forearm, roll * weight));
        }
        TurnHand(m, in arm, in fist, grasp.Along, grasp.Across, weight);
        return grasp;
    }

    private static void TurnHand(Matrix[] m, in FighterRig.Limb arm, in Fist fist, Vector3 along, Vector3 across, float weight)
    {
        var hand = m[arm.End.Bone];
        var turn = Matrix.Transpose(Basis(Vector3.Normalize(Vector3.TransformNormal(fist.Along, hand)), Vector3.Normalize(Vector3.TransformNormal(fist.Across, hand))))
            * Basis(along, across);
        if (weight < 0.999f)
            turn = Matrix.CreateFromQuaternion(Quaternion.Slerp(Quaternion.Identity, Quaternion.CreateFromRotationMatrix(turn), weight));
        PoseEditing.Turn(m, in arm.End, turn);
    }

    /// <summary>
    /// How far a weapon held in two hands is turned in the grip, radians. Coming over the top, the elbows are
    /// out to the sides and the knuckles with them; the edge goes the way the weapon does all the same.
    /// </summary>
    public static float TurnInGrip(in Grasp grasp)
    {
        var edge = Vector3.Cross(Vector3.Right, grasp.Blade);
        return MathF.Atan2(Vector3.Dot(Vector3.Cross(grasp.Edge, edge), grasp.Blade), Vector3.Dot(grasp.Edge, edge));
    }

    /// <summary>The weapon in the fist that ended up holding it: its handle down the channel, its edge to the knuckles, or turned from them.</summary>
    public static Matrix InHand(in Matrix hand, in Fist fist, float slant, float turned, float scale = 1f)
    {
        var grasp = new Grasp
        {
            Along = Vector3.Normalize(Vector3.TransformNormal(fist.Along, hand)),
            Across = Vector3.Normalize(Vector3.TransformNormal(fist.Across, hand)),
            Slant = slant,
        };
        var weapon = Matrix.Identity;
        weapon.Up = grasp.Blade;
        weapon.Backward = grasp.Edge * MathF.Cos(turned) + Vector3.Cross(grasp.Blade, grasp.Edge) * MathF.Sin(turned);
        weapon.Right = Vector3.Cross(weapon.Up, weapon.Backward);
        weapon *= scale;
        weapon.Translation = hand.Translation + fist.ChannelOf(grasp.Along, grasp.Across) * scale;
        weapon.M44 = 1f;
        return weapon;
    }

    private static Matrix Basis(Vector3 a, Vector3 b)
    {
        var basis = Matrix.Identity;
        basis.Right = a;
        basis.Up = b;
        basis.Backward = Vector3.Cross(a, b);
        return basis;
    }

    // ------------------------------------------------------------ Out of the body's way

    /// <summary>
    /// Turns a weapon about its grip until it misses its holder's own trunk, head and legs, and the floor.
    /// Each is a capsule, and the weapon a line; it gives way by the least that clears it.
    /// </summary>
    public static Vector3 Clear(FighterRig rig, Matrix[] m, Vector3 grip, Vector3 blade, float length)
    {
        for (int pass = 0; pass < 4; ++pass)
        {
            var moved = false;
            for (int i = 0; i < rig.Body.Length; ++i)
            {
                var depth = Depth(rig, m, i, grip, blade, length, out var on, out var away);
                if (depth <= 0f)
                    continue;
                var out_ = away - blade * Vector3.Dot(away, blade);
                if (out_.LengthSquared() < 1e-6f)
                    continue;
                blade = Vector3.Normalize(blade + Vector3.Normalize(out_) * (depth / MathF.Max(Vector3.Distance(on, grip), 0.15f)));
                moved = true;
            }
            var tip = grip.Y + blade.Y * length;
            if (tip < Floor)
            {
                blade = Vector3.Normalize(blade + Vector3.Up * ((Floor - tip) / length));
                moved = true;
            }
            if (!moved)
                break;
        }
        return blade;
    }

    /// <summary>How deep the weapon is in the body, metres; 0 when clear.</summary>
    public static float Inside(FighterRig rig, Matrix[] m, Vector3 grip, Vector3 blade, float length)
    {
        var deepest = 0f;
        for (int i = 0; i < rig.Body.Length; ++i)
            deepest = MathF.Max(deepest, Depth(rig, m, i, grip, blade, length, out _, out _) - Margin);
        return deepest;
    }

    private static float Depth(FighterRig rig, Matrix[] m, int part, Vector3 grip, Vector3 blade, float length, out Vector3 on, out Vector3 away)
    {
        ref readonly var capsule = ref rig.Body[part];
        var a = m[capsule.From].Translation;
        var b = m[capsule.To].Translation;
        b += Vector3.Normalize(b - a) * capsule.Beyond;
        var distance = MathF.Sqrt(CollisionMath.ClosestSegmentSegment(grip + blade * 0.1f, grip + blade * length, a, b, out on, out var inside));
        away = distance > 1e-4f ? (on - inside) / distance : Vector3.Right;
        return capsule.Radius + Margin - distance;
    }

    /// <summary>The last word, whatever posed the arm: turns the hand a little more if its weapon still touches.</summary>
    public static void Settle(FighterRig rig, Matrix[] m, float slant, float length)
    {
        var weapon = InHand(in m[rig.RightArm.End.Bone], in rig.RightFist, slant, 0f);
        var clear = Clear(rig, m, weapon.Translation, weapon.Up, length);
        var angle = MathF.Acos(MathHelper.Clamp(Vector3.Dot(weapon.Up, clear), -1f, 1f));
        if (angle < 1e-3f)
            return;
        var turn = Quaternion.Slerp(Quaternion.Identity, Quaternion.CreateFromRotationMatrix(PoseEditing.FromTo(weapon.Up, clear)), MathF.Min(1f, 0.7f / angle));
        PoseEditing.Turn(m, in rig.RightArm.End, Matrix.CreateFromQuaternion(turn));
    }
}

using Microsoft.Xna.Framework;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>
/// What a look can miss about how the player holds a weapon, measured on the posed skeleton: published as
/// metrics of a capture.
/// </summary>
public sealed class WeaponChecks(FighterRig rig)
{
    /// <summary>Degrees the wrist and the elbow are bent, how far to the side the elbow points, and the arm's swing with the stride.</summary>
    public float Wrist, Elbow, ElbowOut, Swing;
    /// <summary>Centimetres of the weapon inside its holder.</summary>
    public float Inside;
    /// <summary>While a move cuts, degrees between the edge and its travel, and between the weapon drawn and the one that hits.</summary>
    public float EdgeOff, BladeOff;

    private Vector3 _lastTip;

    public void Measure(Matrix[] m, FighterVisual visual, in FighterView view)
    {
        var length = visual.Definition.WeaponLength;
        var hand = m[rig.RightArm.End.Bone];
        var shoulder = m[rig.RightArm.Upper.Bone].Translation;
        var elbow = m[rig.RightArm.Lower.Bone].Translation;
        var weapon = WeaponHold.InHand(in hand, in rig.RightFist, visual.Slant, visual.Turned);
        Wrist = Degrees(Vector3.TransformNormal(rig.RightFist.Along, hand), hand.Translation - elbow);
        Elbow = Degrees(elbow - shoulder, hand.Translation - elbow);
        ElbowOut = MathHelper.ToDegrees(MathF.Asin(MathHelper.Clamp(-PoseEditing.Bend(m, in rig.RightArm).X, -1f, 1f)));
        Swing = MathHelper.ToDegrees(visual.RightSwing.Now);
        Inside = WeaponHold.Inside(rig, m, weapon.Translation, weapon.Up, length) * 100f;

        EdgeOff = BladeOff = 0f;
        var tip = Vector3.Transform(Vector3.Up * length * 0.8f, visual.Weapon);
        var travel = tip - _lastTip;
        _lastTip = tip;
        if (view.Move is not { ActiveEnd: > 0f } move || view.ClipTime <= move.ActiveStart || view.ClipTime >= move.ActiveEnd)
            return;
        travel -= visual.Weapon.Up * Vector3.Dot(travel, visual.Weapon.Up);
        if (travel.Length() > 0.03f)
            EdgeOff = Degrees(travel, visual.Weapon.Backward);
        BladeOff = Degrees(weapon.Up, view.Pose.Blade);
    }

    private static float Degrees(Vector3 a, Vector3 b)
        => MathHelper.ToDegrees(MathF.Acos(MathHelper.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)));
}

using Microsoft.Xna.Framework;

namespace Study5.Game.Presentation;

/// <summary>
/// A falling body: points at the joints, kept the right distances apart, moved by gravity and the blow that
/// killed it (Thomas Jakobsen, "Advanced Character Physics", GDC 2001, the ragdolls of Hitman). Position
/// based, so it can't blow up, and light enough for a crowd. The skeleton is fitted back onto the points
/// for drawing. The standard now is rigid bodies with joint limits in a physics engine (PhysX, Jolt); with
/// no engine here, a few shortest-distance limits stand in for the joints'.
/// </summary>
public sealed class Ragdoll
{
    private const int HipsPoint = 0, Chest = 1, HeadPoint = 2, LeftShoulder = 3, LeftElbow = 4, LeftHand = 5, RightShoulder = 6, RightElbow = 7, RightHand = 8,
        LeftHip = 9, LeftKnee = 10, LeftFoot = 11, RightHip = 12, RightKnee = 13, RightFoot = 14, Count = 15;

    private static readonly (int A, int B)[] Bones =
    [
        (HipsPoint, Chest), (Chest, HeadPoint), (Chest, LeftShoulder), (Chest, RightShoulder), (LeftShoulder, RightShoulder),
        (HipsPoint, LeftShoulder), (HipsPoint, RightShoulder), (HeadPoint, LeftShoulder), (HeadPoint, RightShoulder),
        (HipsPoint, LeftHip), (HipsPoint, RightHip), (LeftHip, RightHip), (Chest, LeftHip), (Chest, RightHip),
        (LeftShoulder, LeftHip), (RightShoulder, RightHip), (LeftShoulder, RightHip), (RightShoulder, LeftHip),
        (LeftShoulder, LeftElbow), (LeftElbow, LeftHand), (RightShoulder, RightElbow), (RightElbow, RightHand),
        (LeftHip, LeftKnee), (LeftKnee, LeftFoot), (RightHip, RightKnee), (RightKnee, RightFoot),
    ];

    /// <summary>Pairs that may come no closer than a share of the length between them: limbs don't fold flat.</summary>
    private static readonly (int A, int B, float Share)[] Limits =
    [
        (LeftShoulder, LeftHand, 0.45f), (RightShoulder, RightHand, 0.45f), (LeftHip, LeftFoot, 0.5f), (RightHip, RightFoot, 0.5f),
        (LeftKnee, RightKnee, 0.8f), (LeftFoot, RightFoot, 0.7f), (HipsPoint, LeftKnee, 0.75f), (HipsPoint, RightKnee, 0.75f),
        (Chest, LeftKnee, 0.6f), (Chest, RightKnee, 0.6f), (HipsPoint, HeadPoint, 0.9f), (LeftHand, HipsPoint, 0.5f), (RightHand, HipsPoint, 0.5f),
    ];

    private readonly Vector3[] _at = new Vector3[Count];
    private readonly Vector3[] _was = new Vector3[Count];
    private readonly Vector3[] _velocity = new Vector3[Count];
    private readonly Vector3[] _fit = new Vector3[Count];
    private readonly Vector3[] _start = new Vector3[Count];
    private readonly float[] _length = new float[Bones.Length];
    private readonly float[] _least = new float[Limits.Length];
    private readonly Matrix[] _startPose = new Matrix[72];
    private float _scale;

    public Vector3 Centre => _at[HipsPoint];

    /// <summary>Lets the body go from the pose it has, in the world, with the speed it had and a blow.</summary>
    public void Begin(FighterRig rig, Matrix[] pose, int boneCount, Matrix world, float scale, Vector3 velocity, Vector3 blow, Vector3 blowPoint)
    {
        _scale = scale;
        for (int i = 0; i < boneCount; ++i)
            _startPose[i] = pose[i] * world;
        Vector3 At(int bone) => _startPose[bone].Translation;
        _at[HipsPoint] = At(rig.Hips.Bone);
        _at[Chest] = At(rig.Spine2.Bone);
        _at[HeadPoint] = Vector3.Transform(new Vector3(0f, 0.12f, 0f), _startPose[rig.Head.Bone]);
        _at[LeftShoulder] = At(rig.LeftArm.Upper.Bone);
        _at[LeftElbow] = At(rig.LeftArm.Lower.Bone);
        _at[LeftHand] = At(rig.LeftArm.End.Bone);
        _at[RightShoulder] = At(rig.RightArm.Upper.Bone);
        _at[RightElbow] = At(rig.RightArm.Lower.Bone);
        _at[RightHand] = At(rig.RightArm.End.Bone);
        _at[LeftHip] = At(rig.LeftLeg.Upper.Bone);
        _at[LeftKnee] = At(rig.LeftLeg.Lower.Bone);
        _at[LeftFoot] = At(rig.LeftLeg.End.Bone);
        _at[RightHip] = At(rig.RightLeg.Upper.Bone);
        _at[RightKnee] = At(rig.RightLeg.Lower.Bone);
        _at[RightFoot] = At(rig.RightLeg.End.Bone);
        for (int i = 0; i < Bones.Length; ++i)
            _length[i] = Vector3.Distance(_at[Bones[i].A], _at[Bones[i].B]);
        for (int i = 0; i < Limits.Length; ++i)
        {
            // From the full reach of the limb, not the pose it happened to have.
            var reach = i switch
            {
                0 => _length[18] + _length[19],
                1 => _length[20] + _length[21],
                2 => _length[22] + _length[23],
                3 => _length[24] + _length[25],
                4 or 5 => 0.28f * scale,
                11 or 12 => 0.4f * scale,
                _ => Vector3.Distance(_at[Limits[i].A], _at[Limits[i].B]),
            };
            _least[i] = reach * Limits[i].Share;
        }
        for (int i = 0; i < Count; ++i)
        {
            _start[i] = _at[i];
            // The blow is strongest where it landed, so a body spins from a cut to the shoulder and folds
            // over one to the waist.
            var near = MathF.Exp(-Vector3.DistanceSquared(_at[i], blowPoint) * 1.6f / (scale * scale));
            _was[i] = _at[i];
            _velocity[i] = velocity + blow * (0.55f + 0.75f * near);
        }
    }

    /// <summary>
    /// One step. Speeds are read back from how far the points really moved (position based dynamics, Müller
    /// et al. 2006), so slow motion just means a smaller <paramref name="dt"/>.
    /// </summary>
    public void Step(float dt, float arenaRadius)
    {
        Array.Copy(_at, _was, Count);
        if (dt <= 0f)
            return;
        for (int i = 0; i < Count; ++i)
        {
            _velocity[i] += Vector3.Down * (17f * dt);
            _at[i] += _velocity[i] * dt;
        }
        for (int iteration = 0; iteration < 6; ++iteration)
        {
            for (int i = 0; i < Bones.Length; ++i)
                Hold(Bones[i].A, Bones[i].B, _length[i], false);
            for (int i = 0; i < Limits.Length; ++i)
                Hold(Limits[i].A, Limits[i].B, _least[i], true);
            for (int i = 0; i < Count; ++i)
                Collide(i, arenaRadius);
        }
        for (int i = 0; i < Count; ++i)
        {
            _velocity[i] = (_at[i] - _was[i]) / dt * 0.998f;
            // Friction: a point on the ground soon gives up its slide.
            if (_at[i].Y <= Radius(i) + 0.005f)
            {
                var keep = MathF.Exp(-9f * dt);
                _velocity[i].X *= keep;
                _velocity[i].Z *= keep;
            }
        }
    }

    private float Radius(int i) => (i is HipsPoint or Chest or HeadPoint ? 0.13f : 0.07f) * _scale;

    private void Hold(int a, int b, float length, bool onlyApart)
    {
        var between = _at[b] - _at[a];
        var distance = between.Length();
        if (distance < 1e-5f || (onlyApart && distance >= length))
            return;
        var fix = between * ((distance - length) / distance * 0.5f);
        _at[a] += fix;
        _at[b] -= fix;
    }

    private void Collide(int i, float arenaRadius)
    {
        _at[i].Y = MathF.Max(_at[i].Y, Radius(i));
        var level = MathF.Sqrt(_at[i].X * _at[i].X + _at[i].Z * _at[i].Z);
        if (level > arenaRadius)
        {
            _at[i].X *= arenaRadius / level;
            _at[i].Z *= arenaRadius / level;
        }
    }

    /// <summary>
    /// Fits the skeleton to the points, into <paramref name="pose"/> in world space: the trunk by its two
    /// axes (spine, and hips or shoulders), each limb bone by carrying on from the trunk and swinging to
    /// its two joints.
    /// </summary>
    public void Fit(FighterRig rig, Matrix[] pose, int boneCount, float alpha)
    {
        for (int i = 0; i < Count; ++i)
            _fit[i] = Vector3.Lerp(_was[i], _at[i], alpha);
        Array.Copy(_startPose, pose, boneCount);

        var lowerTurn = Matrix.Transpose(Frame(_start, LeftHip, RightHip)) * Frame(_fit, LeftHip, RightHip);
        var upperTurn = Matrix.Transpose(Frame(_start, LeftShoulder, RightShoulder)) * Frame(_fit, LeftShoulder, RightShoulder);

        Place(pose, rig.Hips.Chain, HipsPoint, lowerTurn);
        Place(pose, rig.Spine1.Chain, Chest, upperTurn);
        var headTurn = Swing(upperTurn, Chest, HeadPoint);
        PlaceAt(pose, rig.Neck.Chain, _startPose[rig.Neck.Bone].Translation, pose[rig.Neck.Bone].Translation, headTurn);

        Limb(pose, rig.LeftArm, upperTurn, LeftShoulder, LeftElbow, LeftHand);
        Limb(pose, rig.RightArm, upperTurn, RightShoulder, RightElbow, RightHand);
        Limb(pose, rig.LeftLeg, lowerTurn, LeftHip, LeftKnee, LeftFoot);
        Limb(pose, rig.RightLeg, lowerTurn, RightHip, RightKnee, RightFoot);
    }

    private void Limb(Matrix[] pose, in FighterRig.Limb limb, Matrix trunk, int top, int middle, int end)
    {
        var upper = Swing(trunk, top, middle);
        Place(pose, limb.Upper.Chain, top, upper);
        Place(pose, limb.Lower.Chain, middle, Swing(upper, middle, end));
    }

    private Matrix Swing(Matrix parent, int from, int to)
        => parent * PoseEditing.FromTo(Vector3.TransformNormal(_start[to] - _start[from], parent), _fit[to] - _fit[from]);

    private void Place(Matrix[] pose, int[] chain, int point, Matrix turn) => PlaceAt(pose, chain, _start[point], _fit[point], turn);

    private void PlaceAt(Matrix[] pose, int[] chain, Vector3 was, Vector3 now, Matrix turn)
    {
        var move = Matrix.CreateTranslation(-was) * turn * Matrix.CreateTranslation(now);
        foreach (var bone in chain)
            pose[bone] = _startPose[bone] * move;
    }

    /// <summary>The trunk's axes: up the spine, and across the hips or shoulders.</summary>
    private static Matrix Frame(Vector3[] at, int left, int right)
    {
        var up = Vector3.Normalize(at[Chest] - at[HipsPoint]);
        var across = at[left] - at[right];
        across = Vector3.Normalize(across - up * Vector3.Dot(across, up));
        var ahead = Vector3.Cross(across, up);
        var frame = Matrix.Identity;
        frame.Right = across;
        frame.Up = up;
        frame.Backward = ahead;
        return frame;
    }
}

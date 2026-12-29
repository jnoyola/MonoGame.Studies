using Microsoft.Xna.Framework;
using Study5.ContentFramework.Models;
using Study5.Game.Animations;
using Study5.Game.Characters;

namespace Study5.Game.Presentation;

/// <summary>
/// What the pose systems need to know of the skeleton, worked out once from the model: its bones by role,
/// everything below each, and how a hand holds a weapon. Poses are solved in the character's own space
/// (+Z ahead), whichever way the model was built to face.
/// </summary>
public sealed class FighterRig
{
    /// <summary>A bone and everything below it, which turn together.</summary>
    public readonly struct Joint(int bone, int[] chain)
    {
        public readonly int Bone = bone;
        public readonly int[] Chain = chain;
    }

    public readonly struct Limb(Joint upper, Joint lower, Joint end)
    {
        public readonly Joint Upper = upper, Lower = lower, End = end;
    }

    public readonly Joint Hips, Spine, Spine1, Spine2, Neck, Head;
    public readonly Limb LeftArm, RightArm, LeftLeg, RightLeg;

    public readonly Fist LeftFist, RightFist;

    /// <summary>A part of the body a weapon mustn't pass through: from one bone to another, and a little beyond.</summary>
    public readonly struct Capsule(int from, int to, float radius, float beyond = 0f)
    {
        public readonly int From = from, To = to;
        public readonly float Radius = radius, Beyond = beyond;
    }

    public readonly Capsule[] Body;
    /// <summary>Where the shoulders are when standing, which the written hand positions go with.</summary>
    public readonly Vector3 LeftShoulder, RightShoulder;
    /// <summary>The ankle's height when standing.</summary>
    public readonly float AnkleHeight;
    /// <summary>Turns the model to face +Z.</summary>
    public readonly Matrix ToCharacter;
    public readonly float RunClipSpeed;

    private readonly Model _model;

    public FighterRig(Model model, AnimationSet animations, LocomotionSettings locomotion)
    {
        _model = model;
        Hips = At("Hips");
        Spine = At("Spine");
        Spine1 = At("Spine1");
        Spine2 = At("Spine2");
        Neck = At("Neck");
        Head = At("Head");
        LeftArm = new Limb(At("LeftArm"), At("LeftForeArm"), At("LeftHand"));
        RightArm = new Limb(At("RightArm"), At("RightForeArm"), At("RightHand"));
        LeftLeg = new Limb(At("LeftUpLeg"), At("LeftLeg"), At("LeftFoot"));
        RightLeg = new Limb(At("RightUpLeg"), At("RightLeg"), At("RightFoot"));
        LeftFist = FistOf("Left");
        RightFist = FistOf("Right");
        Body =
        [
            new(Hips.Bone, Spine2.Bone, 0.15f),
            new(Spine2.Bone, Neck.Bone, 0.16f),
            new(Neck.Bone, Head.Bone, 0.11f, beyond: 0.12f),
            new(LeftLeg.Upper.Bone, LeftLeg.Lower.Bone, 0.085f),
            new(RightLeg.Upper.Bone, RightLeg.Lower.Bone, 0.085f),
            new(LeftLeg.Lower.Bone, LeftLeg.End.Bone, 0.06f),
            new(RightLeg.Lower.Bone, RightLeg.End.Bone, 0.06f),
        ];

        StrideAnalysis.Measure(model, animations, locomotion.RunClip, "mixamorig:LeftFoot", "mixamorig:RightFoot", out RunClipSpeed, out var forward);
        ToCharacter = Matrix.CreateRotationY(-MathF.Atan2(forward.X, forward.Y));

        var pose = new SkeletonPose(model);
        var state = new AnimationState();
        AnimationPlayer.Play(ref state, animations, AnimationLayer.Base, locomotion.IdleClip, transitionDuration: 0f);
        AnimationPlayer.UpdateTime(ref state, 0f);
        pose.Sample(ref state, ref animations);
        AnkleHeight = (pose.ModelTransforms[LeftLeg.End.Bone].Translation.Y + pose.ModelTransforms[RightLeg.End.Bone].Translation.Y) * 0.5f;
        LeftShoulder = Vector3.Transform(pose.ModelTransforms[LeftArm.Upper.Bone].Translation, ToCharacter);
        RightShoulder = Vector3.Transform(pose.ModelTransforms[RightArm.Upper.Bone].Translation, ToCharacter);
    }

    private Joint At(string name)
    {
        var root = Array.FindIndex(_model.Bones, b => b.Name == "mixamorig:" + name);
        if (root < 0)
            throw new InvalidOperationException($"The model has no bone '{name}'.");
        var below = new List<int>();
        for (int i = root; i < _model.Bones.Length; ++i)
        {
            for (int b = i; b >= 0; b = _model.Bones[b].ParentIndex)
            {
                if (b != root)
                    continue;
                below.Add(i);
                break;
            }
        }
        return new Joint(root, [.. below]);
    }

    /// <summary>
    /// A fist's axes from the bind pose, a T with the palms down: the knuckles carry on from the forearm, and
    /// what the fist holds lies along the row of them, from the little finger to the first.
    /// </summary>
    private Fist FistOf(string side)
    {
        Matrix Bind(string name) => Matrix.Invert(_model.Bones[At(name).Bone].InverseBindMatrix);
        var hand = Bind(side + "Hand");
        var along = Vector3.Normalize(hand.Translation - Bind(side + "ForeArm").Translation);
        var row = Bind(side + "HandIndex1").Translation - Bind(side + "HandPinky1").Translation;
        var across = Vector3.Normalize(row - along * Vector3.Dot(row, along));
        var palm = Vector3.Cross(along, across);
        if (palm.Y > 0f)
            palm = -palm;
        var toLocal = Matrix.Invert(hand);
        return new Fist(Vector3.TransformNormal(along, toLocal), Vector3.TransformNormal(across, toLocal), Vector3.TransformNormal(palm, toLocal));
    }
}

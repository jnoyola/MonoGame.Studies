using Microsoft.Xna.Framework;
using Study3.ContentFramework.Models;

namespace Study3.Game.Animations;

/// <summary>
/// A skeleton's pose: animation samples to bone transforms in model space, then to the skinning matrices
/// the shader takes (bind-relative). Holds its arrays; allocates nothing per frame.
/// </summary>
public sealed class SkeletonPose
{
    private readonly Model _model;
    private readonly AnimationPlayer _player = new();

    /// <summary>Each bone's transform in model space.</summary>
    public readonly Matrix[] ModelTransforms;
    /// <summary>Each bone's skinning matrix: inverse bind, then model space.</summary>
    public readonly Matrix[] Skinning;

    public SkeletonPose(Model model)
    {
        _model = model;
        ModelTransforms = new Matrix[model.Bones.Length];
        Skinning = new Matrix[model.Bones.Length];
    }

    /// <summary>Samples the animation into <see cref="ModelTransforms"/>. Post-processes (IK) edit those next.</summary>
    public void Sample(ref AnimationState state, ref AnimationSet set)
    {
        var bones = _model.Bones;
        _player.SampleBones(ref state, ref set, bones, ModelTransforms);
        // Parents come before their children, so one pass composes the hierarchy (row-vector matrices:
        // child, then parent).
        for (int i = 0; i < bones.Length; ++i)
        {
            var parent = bones[i].ParentIndex;
            if (parent >= 0)
                ModelTransforms[i] *= ModelTransforms[parent];
        }
    }

    /// <summary>The skinning matrices from the final <see cref="ModelTransforms"/>.</summary>
    public void ComputeSkinning()
    {
        var bones = _model.Bones;
        for (int i = 0; i < bones.Length; ++i)
            Skinning[i] = bones[i].InverseBindMatrix * ModelTransforms[i];
    }

    public int BoneCount => _model.Bones.Length;
    public int ParentOf(int bone) => _model.Bones[bone].ParentIndex;

    public int FindBone(string name)
    {
        for (int i = 0; i < _model.Bones.Length; ++i)
        {
            if (_model.Bones[i].Name == name)
                return i;
        }
        return -1;
    }
}

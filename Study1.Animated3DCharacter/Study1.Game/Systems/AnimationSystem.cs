using System.Runtime.CompilerServices;
using Arch.Core;
using Microsoft.Xna.Framework;
using Study1.ContentFramework.Models;
using Model = Study1.ContentFramework.Models.Model;

namespace Study1.Game.Systems;

/// <summary>Picks each character's animations and poses its bones. Runs on several threads, each with its own <see cref="AnimationPlayer"/>.</summary>
internal struct AnimationSystem : IForEach<CharacterState, AnimationState, BoneTransforms>
{
    private static int _workerCount;
    private static AnimationPlayer[]? _animationPlayers;

    [ThreadStatic]
    private static int _workerIndex;

    public required GameTime GameTime;
    public required Model CharacterModel;
    public required AnimationSet AnimationSet;

    public static void Initialize(int maxWorkerCount)
    {
        _animationPlayers = new AnimationPlayer[maxWorkerCount];
        for (int i = 0; i < _animationPlayers.Length; ++i)
        {
            _animationPlayers[i] = new();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(ref CharacterState characterState, ref AnimationState animationState, ref BoneTransforms boneTransforms)
    {
        if (_workerIndex == 0)
        {
            _workerIndex = Interlocked.Increment(ref _workerCount);
        }

        var animationPlayer = _animationPlayers![_workerIndex - 1];

        SelectAnimations(ref characterState, ref animationState);

        // Step 1: Initialize the bone transform array with animation transforms.
        AnimationPlayer.UpdateTime(ref animationState, GameTime);
        animationPlayer.SampleBones(ref animationState, ref AnimationSet, CharacterModel.Bones, boneTransforms.Matrices);

        // Step 2: Transform each bone transform by the chain of parent bone transforms.
        // Note this works because the bones are required to be in order, where parentIndex < i for all bones.
        // Remember that MonoGame, like most graphics systems, stores transformation matrices as rows instead of columns,
        // which means that matrix multiplication order is reversed from the mathematical representation to apply transforms.
        for (int i = 0; i < boneTransforms.Matrices.Length; ++i)
        {
            var parentIndex = CharacterModel.Bones[i].ParentIndex;
            if (parentIndex >= 0)
            {
                boneTransforms.Matrices[i] *= boneTransforms.Matrices[parentIndex];
            }
        }

        // Step 3: Layer on an additional transformation to convert from local coordinate space to model coordinate space
        // using the inverse bind matrix.
        for (int i = 0; i < boneTransforms.Matrices.Length; ++i)
        {
            boneTransforms.Matrices[i] = CharacterModel.Bones[i].InverseBindMatrix * boneTransforms.Matrices[i];
        }
    }

    private readonly void SelectAnimations(ref CharacterState characterState, ref AnimationState animationState)
    {
        if (characterState.IsRunning)
        {
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.Base, "run_forward");
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.AdditiveBase, "hand_closed_left");
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.AdditiveBase, "hand_closed_right");
        }
        else
        {
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.Base, "idle");
        }

        if (characterState.IsWaving)
        {
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.UpperBody, "wave");
        }

        if (characterState.IsHeadDown)
        {
            AnimationPlayer.Play(ref animationState, AnimationSet, AnimationLayer.AdditiveBase, "head_down");
        }
    }
}

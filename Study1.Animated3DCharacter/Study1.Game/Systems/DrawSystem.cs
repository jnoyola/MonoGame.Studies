using System.Runtime.CompilerServices;
using Arch.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Model = Study1.ContentFramework.Models.Model;

namespace Study1.Game.Systems;

/// <summary>Draws each character with its bones, one after another.</summary>
internal struct DrawSystem : IForEach<Position, BoneTransforms>
{
    public required GraphicsDevice GraphicsDevice;
    public required Matrix CameraViewProjection;
    public required Model CharacterModel;
    public required SkinnedVertexColoredEffect Effect;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Update(ref Position position, ref BoneTransforms boneTransforms) {
        Effect.Bones = boneTransforms.Matrices;
        Effect.World = position.Transform;
        Effect.WorldInverseTranspose = Matrix.Transpose(Matrix.Invert(position.Transform));
        Effect.WorldViewProj = position.Transform * CameraViewProjection;
        for (int meshIndex = 0; meshIndex < CharacterModel.Meshes.Length; ++meshIndex)
        {
            var mesh = CharacterModel.Meshes[meshIndex];
            GraphicsDevice.SetVertexBuffer(mesh.VertexBuffer);
            GraphicsDevice.Indices = mesh.IndexBuffer;

            for (int effectPassIndex = 0; effectPassIndex < Effect.CurrentTechnique.Passes.Count; ++effectPassIndex)
            {
                Effect.CurrentTechnique.Passes[effectPassIndex].Apply();
                GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.PrimitiveCount);
            }
        }
    }
}

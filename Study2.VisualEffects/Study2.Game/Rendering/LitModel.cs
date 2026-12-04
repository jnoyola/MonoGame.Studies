using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// Draws a vertex-coloured opaque <see cref="Model"/> with LitModel.fx: lit by the scene light and the
/// effects' point lights, like the ground. Every mesh part's effect is replaced at initialization.
/// </summary>
public sealed class LitModel(Model model, Effect effect)
{
    private readonly Matrix[] _boneTransforms = new Matrix[model.Bones.Count];

    public void Initialize()
    {
        for (int m = 0; m < model.Meshes.Count; ++m)
        {
            var parts = model.Meshes[m].MeshParts;
            for (int p = 0; p < parts.Count; ++p)
                parts[p].Effect = effect;
        }
    }

    public void Draw(Matrix world, in SceneLighting lighting, PointLightList lights, DecalList decals, Vector3 cameraPosition, Matrix viewProjection)
    {
        var device = effect.GraphicsDevice;
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        lighting.Apply(effect);
        lights.Apply(effect);
        decals.Apply(effect);
        effect.Parameters["ViewProj"].SetValue(viewProjection);
        effect.Parameters["CameraPosition"].SetValue(cameraPosition);

        model.CopyAbsoluteBoneTransformsTo(_boneTransforms);
        for (int m = 0; m < model.Meshes.Count; ++m)
        {
            var mesh = model.Meshes[m];
            effect.Parameters["World"].SetValue(_boneTransforms[mesh.ParentBone.Index] * world);
            mesh.Draw();
        }
    }
}

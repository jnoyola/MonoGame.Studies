using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study3.Game.Rendering;

/// <summary>Draws the course's static geometry, lit by one directional sun and ambient light, with distance fog.</summary>
public sealed class LevelRenderer
{
    private readonly StaticMesh _mesh;
    private readonly BasicEffect _effect;

    public LevelRenderer(GraphicsDevice device, StaticMesh mesh, Vector3 sun, Color fog)
    {
        _mesh = mesh;
        _effect = new BasicEffect(device)
        {
            VertexColorEnabled = true,
            LightingEnabled = true,
            PreferPerPixelLighting = true,
            AmbientLightColor = new Vector3(0.45f),
            FogEnabled = true,
            FogColor = fog.ToVector3(),
            FogStart = 45f,
            FogEnd = 140f,
        };
        _effect.DirectionalLight0.Enabled = true;
        _effect.DirectionalLight0.Direction = sun;
        _effect.DirectionalLight0.DiffuseColor = new Vector3(0.65f);
        _effect.DirectionalLight0.SpecularColor = Vector3.Zero;
    }

    public void Draw(GraphicsDevice device, Matrix view, Matrix projection)
    {
        _effect.View = view;
        _effect.Projection = projection;
        _effect.World = Matrix.Identity;
        _mesh.Draw(device, _effect);
    }
}

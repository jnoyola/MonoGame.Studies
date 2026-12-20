using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>A large lit quad at y = 0, shaded by <see cref="SceneLighting"/> and the effects' point lights and decals.</summary>
public sealed class GroundPlane(float halfSize) : IDisposable
{
    private Effect? _effect;
    private VertexBuffer? _vertices;

    public Vector3 Albedo { get; set; } = new(0.5f);

    public void Initialize(GraphicsDevice device, Effect effect)
    {
        _effect = effect;
        var h = halfSize;
        _vertices = new VertexBuffer(device, typeof(VertexPosition), 4, BufferUsage.WriteOnly);
        _vertices.SetData(new[]
        {
            new VertexPosition(new Vector3(-h, 0f, -h)),
            new VertexPosition(new Vector3(h, 0f, -h)),
            new VertexPosition(new Vector3(-h, 0f, h)),
            new VertexPosition(new Vector3(h, 0f, h)),
        });
    }

    public void Draw(GraphicsDevice device, in SceneLighting lighting, PointLightTextures lights, DecalTextures decals, Vector3 cameraPosition, Matrix viewProjection)
    {
        if (_effect is null || _vertices is null)
            return;
        lighting.Apply(_effect);
        lights.Apply(_effect);
        decals.Apply(_effect);
        _effect.Parameters["ViewProj"].SetValue(viewProjection);
        _effect.Parameters["CameraPosition"].SetValue(cameraPosition);
        _effect.Parameters["Albedo"].SetValue(Albedo);

        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffer(_vertices);
        var passes = _effect.CurrentTechnique.Passes;
        for (int i = 0; i < passes.Count; ++i)
        {
            passes[i].Apply();
            device.DrawPrimitives(PrimitiveType.TriangleStrip, 0, 2);
        }
        device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void Dispose() => _vertices?.Dispose();
}

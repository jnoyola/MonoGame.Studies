using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study3.Game.Rendering;

/// <summary>
/// A soft dark disc on the ground straight below a character: in the air it shows exactly where the
/// character will land, which jumping relies on (the blob shadow of Super Mario 64 and most 3D
/// platformers, kept alongside real shadows for that reason). It shrinks and fades with height.
/// </summary>
public sealed class BlobShadow : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Texture2D _texture;
    private readonly VertexPositionTexture[] _quad = new VertexPositionTexture[4];
    private static readonly short[] Indices = [0, 1, 2, 0, 2, 3];

    public BlobShadow(GraphicsDevice device)
    {
        _device = device;
        const int size = 64;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                var dx = (x + 0.5f) / size * 2f - 1f;
                var dy = (y + 0.5f) / size * 2f - 1f;
                var r = MathF.Sqrt(dx * dx + dy * dy);
                var alpha = MathHelper.Clamp(1f - MathHelper.SmoothStep(0.55f, 1f, r), 0f, 1f);
                pixels[y * size + x] = Color.Black * alpha;   // premultiplied
            }
        }
        _texture = new Texture2D(device, size, size);
        _texture.SetData(pixels);
        _effect = new BasicEffect(device) { TextureEnabled = true, Texture = _texture, VertexColorEnabled = false };
    }

    /// <summary>Draws the shadow on the ground point below, given how high above it the character is.</summary>
    public void Draw(Vector3 groundPoint, Vector3 groundNormal, float height, float radius, Matrix view, Matrix projection)
    {
        var fade = MathHelper.Clamp(1f - height / 6f, 0f, 1f);
        if (fade <= 0f)
            return;
        var r = radius * MathHelper.Lerp(0.6f, 1f, fade);
        var tangent = Vector3.Normalize(Vector3.Cross(groundNormal, MathF.Abs(groundNormal.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
        var bitangent = Vector3.Cross(groundNormal, tangent);
        var centre = groundPoint + groundNormal * 0.02f;
        _quad[0] = new(centre + (-tangent - bitangent) * r, new Vector2(0, 0));
        _quad[1] = new(centre + (tangent - bitangent) * r, new Vector2(1, 0));
        _quad[2] = new(centre + (tangent + bitangent) * r, new Vector2(1, 1));
        _quad[3] = new(centre + (-tangent + bitangent) * r, new Vector2(0, 1));

        _effect.World = Matrix.Identity;
        _effect.View = view;
        _effect.Projection = projection;
        _effect.Alpha = 0.55f * fade;
        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _quad, 0, 4, Indices, 0, 2);
        }
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void Dispose()
    {
        _effect.Dispose();
        _texture.Dispose();
    }
}

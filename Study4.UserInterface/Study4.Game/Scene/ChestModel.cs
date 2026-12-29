using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

/// <summary>A chest whose lid is up or down, with something in it or nothing.</summary>
public sealed class ChestModel
{
    private static readonly Color Wood = new(128, 92, 64), Gold = new(214, 168, 72);

    private readonly GraphicsDevice _device;
    private readonly LevelRenderer _closed, _open, _riches;

    public bool IsOpen { get; set; }
    public bool IsEmpty { get; set; }

    /// <param name="at">The middle of its foot. At yaw 0 its front is +Z.</param>
    public ChestModel(GraphicsDevice device, Vector3 at, float yawDegrees, Vector3 sun, Color sky)
    {
        _device = device;
        var turn = Matrix.CreateRotationY(MathHelper.ToRadians(yawDegrees));
        var box = (new Vector3(0f, -0.5f, 0f), new Vector3(1.1f, 0.5f, 0.75f), Wood);
        _closed = Build(box, (Vector3.Zero, new(1.16f, 0.14f, 0.8f), Gold));
        // The lid stands behind the box, which is dark inside.
        _open = Build(box, (new(0f, 0f, -0.44f), new(1.16f, 0.78f, 0.14f), Gold), (Vector3.Zero, new(0.94f, 0.01f, 0.6f), new(34, 24, 20)));
        _riches = Build(
            (new(-0.12f, 0f, 0.02f), new(0.6f, 0.07f, 0.46f), Gold),
            (new(-0.1f, 0.07f, 0f), new(0.3f, 0.06f, 0.26f), new(236, 196, 96)),
            (new(0.32f, 0f, 0.05f), new(0.2f, 0.13f, 0.3f), new(150, 58, 52)));

        // Boxes placed from the middle of the chest's rim.
        LevelRenderer Build(params (Vector3 At, Vector3 Size, Color Color)[] parts)
        {
            var builder = new SceneGeometryBuilder();
            foreach (var part in parts)
                builder.AddBox(at + Vector3.Up * 0.5f + Vector3.Transform(part.At, turn), part.Size, yawDegrees, part.Color);
            return new LevelRenderer(device, builder.BuildMesh(device), sun, sky);
        }
    }

    public void Draw(Matrix view, Matrix projection)
    {
        (IsOpen ? _open : _closed).Draw(_device, view, projection);
        if (IsOpen && !IsEmpty)
            _riches.Draw(_device, view, projection);
    }
}

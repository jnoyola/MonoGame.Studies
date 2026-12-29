using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

/// <summary>
/// The scene behind the UI: a small arena at dusk with the player and three opponents, and a camera that
/// moves aside when a menu needs the room.
/// </summary>
public sealed class Arena
{
    public static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.55f, -0.8f, 0.45f));
    private static readonly Color Sky = new(58, 66, 92);

    private readonly GraphicsDevice _device;
    private readonly LevelRenderer _level;
    private readonly BlobShadow _shadow;
    private float _aside;

    public Actor Player { get; }
    public Actor[] Enemies { get; }
    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }

    /// <summary>Set while a menu covers the right of the screen: the camera turns to keep the player clear of it.</summary>
    public bool MakeRoom { get; set; }

    public Arena(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        var builder = new SceneGeometryBuilder();
        builder.AddCheckerGround(30f, 1.5f, new Color(96, 98, 112), new Color(86, 88, 102));
        for (int i = 0; i < 14; ++i)
        {
            var angle = MathHelper.TwoPi * i / 14f;
            var at = new Vector3(MathF.Sin(angle) * 13f, 0f, MathF.Cos(angle) * 13f);
            var degrees = MathHelper.ToDegrees(angle);
            builder.AddBox(at, new Vector3(1.3f, 0.5f, 1.3f), degrees, new Color(120, 112, 112));
            builder.AddBox(at + Vector3.Up * 0.5f, new Vector3(0.9f, 2.6f + i * 37 % 5 * 0.45f, 0.9f), degrees, new Color(142, 132, 128));
        }
        builder.AddBox(new Vector3(-4.6f, 0f, 3.2f), new Vector3(1.1f, 1.1f, 1.1f), 20f, new Color(150, 108, 74));
        builder.AddBox(new Vector3(-5.6f, 0f, 2.3f), new Vector3(0.8f, 0.8f, 0.8f), 48f, new Color(138, 98, 68));
        builder.AddBox(new Vector3(5.4f, 0f, 1.4f), new Vector3(1.2f, 0.9f, 1.2f), -15f, new Color(146, 104, 72));
        _level = new LevelRenderer(device, builder.BuildMesh(device), Sun, Sky);
        _shadow = new BlobShadow(device);

        // The model faces -Z at yaw 0. The camera is behind the player's right shoulder.
        Player = new Actor(device, content, new Vector3(0f, 0f, -2.2f), 0f, new Color(235, 240, 255), 0f);
        Enemies =
        [
            new Actor(device, content, new Vector3(0.2f, 0f, 3.4f), MathHelper.Pi, new Color(255, 170, 160), 0.7f),
            new Actor(device, content, new Vector3(-2.9f, 0f, 4.4f), MathHelper.Pi - 0.45f, new Color(190, 200, 170), 1.6f),
            new Actor(device, content, new Vector3(3.1f, 0f, 4.9f), MathHelper.Pi + 0.4f, new Color(180, 170, 215), 2.4f),
        ];
    }

    public void Update(float dt)
    {
        _aside += ((MakeRoom ? 1f : 0f) - _aside) * (1f - MathF.Exp(-7f * dt));
        Player.Update(dt);
        foreach (var enemy in Enemies)
            enemy.Update(dt);

        var eye = Vector3.Lerp(new Vector3(-0.9f, 2.5f, -7.2f), new Vector3(0.35f, 1.5f, 1.5f), _aside);
        var target = Vector3.Lerp(new Vector3(-0.15f, 1.2f, 2f), new Vector3(1.15f, 0.98f, -2.2f), _aside);
        View = Matrix.CreateLookAt(eye, target, Vector3.Up);
        Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(48f), _device.Viewport.AspectRatio, 0.05f, 150f);
    }

    public void Draw()
    {
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Sky, 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _level.Draw(_device, View, Projection);
        DrawActor(Player);
        foreach (var enemy in Enemies)
            DrawActor(enemy);
    }

    /// <summary>A square picture of an actor's head and shoulders, to use in the UI.</summary>
    public RenderTarget2D Portrait(Actor actor, int size)
    {
        var target = new RenderTarget2D(_device, size, size, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.PreserveContents);
        _device.SetRenderTarget(target);
        _device.Clear(new Color(74, 84, 122));
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        actor.Update(0f);
        var face = actor.Position + Vector3.Up * 1.6f;
        var forward = Vector3.TransformNormal(Vector3.Backward, Matrix.CreateRotationY(actor.Yaw));
        var view = Matrix.CreateLookAt(face + forward * 1.5f + Vector3.Right * 0.35f + Vector3.Up * 0.05f, face, Vector3.Up);
        actor.Draw(view, Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(24f), 1f, 0.05f, 10f), _device.Viewport);
        _device.SetRenderTarget(null);
        return target;
    }

    private void DrawActor(Actor actor)
    {
        actor.Draw(View, Projection, _device.Viewport);
        _shadow.Draw(actor.Position, Vector3.Up, 0f, 0.5f, View, Projection);
    }

    /// <summary>Where a point of the world is on screen, in pixels; false if it is behind the camera.</summary>
    public bool Project(Vector3 world, out Vector2 pixels)
    {
        var clip = Vector4.Transform(new Vector4(world, 1f), View * Projection);
        var viewport = _device.Viewport;
        pixels = new Vector2((clip.X / clip.W * 0.5f + 0.5f) * viewport.Width, (0.5f - clip.Y / clip.W * 0.5f) * viewport.Height);
        return clip.W > 0.1f;
    }
}

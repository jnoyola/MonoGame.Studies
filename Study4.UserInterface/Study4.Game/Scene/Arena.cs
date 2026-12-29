using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

public enum PlaceKind : byte { Quest, Treasure, Supplies, Camp, Gate }

/// <summary>Somewhere worth finding, for the maps and the compass.</summary>
public readonly record struct Place(PlaceKind Kind, string Name, Vector3 Position);

/// <summary>
/// The scene behind the UI: a small arena at dusk with the player and three opponents who keep up with them,
/// and a camera that follows, and moves aside when a menu needs the room. North is +Z, and bearings go
/// clockwise from it, so east is -X.
/// </summary>
public sealed class Arena
{
    public static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.55f, -0.8f, 0.45f));
    /// <summary>Half the side of the square that <see cref="Map"/> shows.</summary>
    public const float MapReach = 40f;
    private const float RunSpeed = 5.2f, TurnSpeed = 2.4f, Radius = 11.2f;
    /// <summary>How near the chest is near enough to reach into it.</summary>
    private const float Reach = 2.3f;
    private static readonly Color Sky = new(58, 66, 92);
    private static readonly Vector3 Banner = new(8.5f, 0f, 6f), ChestAt = new(-9f, 0f, -4f), Stores = new(6.5f, 0f, -6.5f),
        Fire = new(-7.2f, 0f, 6.6f), Gate = new(-13.2f, 0f, 0f);
    /// <summary>What there is to walk round.</summary>
    private static readonly (Vector3 At, float Radius)[] Obstacles =
    [
        (new(-4.6f, 0f, 3.2f), 0.95f), (new(-5.6f, 0f, 2.3f), 0.8f), (new(5.4f, 0f, 1.4f), 1f),
        (Banner, 0.6f), (ChestAt, 0.95f), (Stores, 1.2f), (Fire, 1.15f),
    ];

    private readonly GraphicsDevice _device;
    private readonly LevelRenderer _level;
    private readonly ChestModel _chest;
    private readonly BlobShadow _shadow;
    private readonly float[] _reach;    // how far each opponent likes to stand from the player
    private float _aside;

    public Actor Player { get; }
    public PaperDoll Doll { get; }
    public Actor[] Enemies { get; }
    public Place[] Places { get; private set; } =
    [
        new(PlaceKind.Quest, "Vanguard's banner", Banner), new(PlaceKind.Treasure, "Paymaster's chest", ChestAt),
        new(PlaceKind.Supplies, "Field stores", Stores), new(PlaceKind.Camp, "Watch fire", Fire), new(PlaceKind.Gate, "East gate", Gate),
    ];
    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }
    /// <summary>The way the camera looks, clockwise from north, in radians.</summary>
    public float Bearing { get; private set; }
    /// <summary>
    /// Counts frames in which anyone moved or the camera turned, so the UI redraws its map only then.
    /// </summary>
    public int Moves { get; private set; }

    /// <summary>
    /// Set while a menu covers the right of the screen: the camera turns to keep the player clear of it.
    /// </summary>
    public bool MakeRoom { get; set; }

    public Arena(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        var builder = new SceneGeometryBuilder();
        Surroundings.Add(builder);
        for (int i = 0; i < 14; ++i)
        {
            var angle = MathHelper.TwoPi * i / 14f;
            var at = new Vector3(MathF.Sin(angle) * 13f, 0f, MathF.Cos(angle) * 13f);
            var degrees = MathHelper.ToDegrees(angle);
            builder.AddBox(at, new Vector3(1.3f, 0.5f, 1.3f), degrees, new Color(120, 112, 112));
            builder.AddBox(at + Vector3.Up * 0.5f, new Vector3(0.9f, 2.6f + i * 37 % 5 * 0.45f, 0.9f), degrees, new Color(142, 132, 128));
        }
        builder.AddBox(Obstacles[0].At, new Vector3(1.1f, 1.1f, 1.1f), 20f, new Color(150, 108, 74));
        builder.AddBox(Obstacles[1].At, new Vector3(0.8f, 0.8f, 0.8f), 48f, new Color(138, 98, 68));
        builder.AddBox(Obstacles[2].At, new Vector3(1.2f, 0.9f, 1.2f), -15f, new Color(146, 104, 72));
        AddPlaces(builder);
        _level = new LevelRenderer(device, builder.BuildMesh(device), Sun, Sky);
        _chest = new ChestModel(device, ChestAt, yawDegrees: 65f, Sun, Sky);
        _shadow = new BlobShadow(device);

        // The model faces +Z at yaw 0. The camera is behind the player's right shoulder.
        Player = new Actor(device, content, new Vector3(0f, 0f, -2.2f), 0f, new Color(235, 240, 255), 0f);
        Doll = new PaperDoll(device, Player);
        Enemies =
        [
            new Actor(device, content, new Vector3(0.2f, 0f, 3.4f), MathHelper.Pi, new Color(255, 170, 160), 0.7f),
            new Actor(device, content, new Vector3(-2.9f, 0f, 4.4f), MathHelper.Pi - 0.45f, new Color(190, 200, 170), 1.6f),
            new Actor(device, content, new Vector3(3.1f, 0f, 4.9f), MathHelper.Pi + 0.4f, new Color(180, 170, 215), 2.4f),
        ];
        _reach = [.. Enemies.Select(e => Vector3.Distance(e.Position, Player.Position))];
        Settle(0f);
    }

    /// <summary>Where to say what the chest is: over it.</summary>
    public static Vector3 ChestTop => ChestAt + Vector3.Up * 1.3f;
    public bool IsAtChest => Vector3.DistanceSquared(Player.Position, ChestAt) < Reach * Reach;

    /// <summary>
    /// Shows how the chest is now. Once there is nothing in it, it is no longer a place worth finding.
    /// </summary>
    public void ShowChest(Chest chest)
    {
        _chest.IsOpen = chest.Opened;
        if (_chest.IsEmpty == chest.IsEmpty)
            return;
        _chest.IsEmpty = chest.IsEmpty;
        Places = [.. Places.Where(place => place.Kind != PlaceKind.Treasure)];
        ++Moves;
    }

    private void DrawLevel(Matrix view, Matrix projection)
    {
        _level.Draw(_device, view, projection);
        _chest.Draw(view, projection);
    }

    /// <summary>Something to see at each of the <see cref="Places"/>.</summary>
    private static void AddPlaces(SceneGeometryBuilder builder)
    {
        Color wood = new(128, 92, 64), stone = new(142, 132, 128), red = new(176, 52, 46);
        builder.AddBox(Banner, new Vector3(0.9f, 0.25f, 0.9f), 0f, stone);
        builder.AddBox(Banner + Vector3.Up * 0.25f, new Vector3(0.12f, 3.2f, 0.12f), 0f, wood);
        builder.AddBox(Banner + new Vector3(-0.62f, 1.9f, 0f), new Vector3(1.15f, 1.4f, 0.06f), 0f, red);
        builder.AddBox(Stores, new Vector3(1f, 1f, 1f), 12f, new Color(150, 108, 74));
        builder.AddBox(Stores + new Vector3(0.95f, 0f, 0.5f), new Vector3(0.7f, 0.55f, 0.9f), 40f, new Color(196, 178, 138));
        builder.AddBox(Stores + new Vector3(-0.2f, 0f, 0.95f), new Vector3(0.65f, 0.5f, 0.65f), -20f, new Color(176, 158, 120));
        for (int i = 0; i < 8; ++i)
        {
            var angle = MathHelper.TwoPi * i / 8f;
            builder.AddBox(Fire + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * 0.75f, new Vector3(0.36f, 0.26f, 0.36f), i * 31f, stone);
        }
        builder.AddBox(Fire, new Vector3(0.75f, 0.2f, 0.2f), 30f, wood);
        builder.AddBox(Fire, new Vector3(0.75f, 0.24f, 0.2f), 100f, wood);
        builder.AddBox(Fire + Vector3.Up * 0.2f, new Vector3(0.34f, 0.5f, 0.34f), 20f, new Color(255, 158, 60));
        foreach (var side in (float[])[-1.5f, 1.5f])
            builder.AddBox(Gate + new Vector3(0f, 0f, side), new Vector3(0.8f, 4f, 0.8f), 0f, stone);
        builder.AddBox(Gate + Vector3.Up * 4f, new Vector3(1f, 0.6f, 4.4f), 0f, new Color(120, 112, 112));
    }

    /// <summary>The bearing from one point to another, clockwise from north.</summary>
    public static float BearingTo(Vector3 from, Vector3 to) => MathF.Atan2(from.X - to.X, to.Z - from.Z);

    private static Vector3 Towards(float bearing) => new(-MathF.Sin(bearing), 0f, MathF.Cos(bearing));

    /// <param name="move">Where the player runs, as the camera sees it: right and forward, up to 1.</param>
    /// <param name="turn">How fast the camera turns, right positive, up to 1.</param>
    /// <param name="fighting">Whether each opponent is up to following.</param>
    public void Update(float dt, Vector2 move, float turn, Func<int, bool> fighting)
    {
        var moved = turn != 0f;
        Bearing = MathHelper.WrapAngle(Bearing + turn * TurnSpeed * dt);
        var step = (Towards(Bearing) * move.Y + Towards(Bearing + MathHelper.PiOver2) * move.X) * RunSpeed * dt;
        if (step != Vector3.Zero)
        {
            Player.Position = Collide(Player.Position + step);
            Player.TurnTo(MathF.Atan2(step.X, step.Z), dt);
            moved = true;
        }
        Player.IsRunning = step != Vector3.Zero;
        for (int i = 0; i < Enemies.Length; ++i)
            moved |= Follow(i, fighting(i), dt);
        if (moved)
            ++Moves;
        Settle(dt);
    }

    /// <summary>An opponent left behind runs until it is as near as it was, and faces the player.</summary>
    private bool Follow(int index, bool able, float dt)
    {
        var enemy = Enemies[index];
        var toPlayer = Player.Position - enemy.Position;
        var distance = toPlayer.Length();
        enemy.IsRunning = able && distance > _reach[index] + (enemy.IsRunning ? 0f : 1.6f);
        if (!enemy.IsRunning)
        {
            if (able && Player.IsRunning)
                enemy.TurnTo(MathF.Atan2(toPlayer.X, toPlayer.Z), dt);
            return false;
        }
        var heading = toPlayer / distance;
        foreach (var other in Enemies)
        {
            var apart = enemy.Position - other.Position;
            if (other != enemy && apart.LengthSquared() is > 0f and < 4f)
                heading += Vector3.Normalize(apart) * 0.8f;
        }
        enemy.Position = Collide(enemy.Position + Vector3.Normalize(heading) * RunSpeed * 0.8f * dt);
        enemy.TurnTo(MathF.Atan2(heading.X, heading.Z), dt);
        return true;
    }

    /// <summary>Keeps someone inside the pillars and out of what stands in the arena.</summary>
    private static Vector3 Collide(Vector3 at)
    {
        foreach (var (obstacle, radius) in Obstacles)
        {
            var from = at - obstacle;
            if (from.LengthSquared() < radius * radius && from != Vector3.Zero)
                at = obstacle + Vector3.Normalize(from) * radius;
        }
        return at.LengthSquared() > Radius * Radius ? Vector3.Normalize(at) * Radius : at;
    }

    /// <summary>Moves the animations on, and puts the camera where it belongs.</summary>
    private void Settle(float dt)
    {
        _aside += ((MakeRoom ? 1f : 0f) - _aside) * (1f - MathF.Exp(-7f * dt));
        Player.Update(dt);
        foreach (var enemy in Enemies)
            enemy.Update(dt);

        // Behind the player as the camera looks, or before the player as they face, and between the two round
        // the player rather than through them: the angle, the distance and the height are each blended.
        var facing = -Player.Yaw;
        var front = facing - 0.09f;
        var behind = Bearing + MathF.PI - 0.18f;
        var round = MathHelper.WrapAngle(front - behind);
        // The short way, except that from right behind it is always the same one.
        var angle = behind + (round > MathF.PI - 0.6f ? round - MathF.Tau : round) * _aside;
        var eye = Player.Position + Towards(angle) * MathHelper.Lerp(5.08f, 3.72f, _aside) + Vector3.Up * MathHelper.Lerp(2.5f, 1.5f, _aside);
        var ahead = Towards(Bearing) * 4.2f + Vector3.Up * 1.2f;
        var beside = Towards(facing - MathHelper.PiOver2) * 1.15f + Vector3.Up * 0.98f;
        var target = Player.Position + Vector3.Lerp(ahead, beside, _aside);
        View = Matrix.CreateLookAt(eye, target, Vector3.Up);
        Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(48f), _device.Viewport.AspectRatio, 0.05f, 150f);
    }

    public void Draw()
    {
        Clear(Sky);
        DrawLevel(View, Projection);
        DrawActor(Player);
        foreach (var enemy in Enemies)
        {
            if (!IsInTheWay(enemy))
                DrawActor(enemy);
        }
    }

    /// <summary>
    /// Whether someone stands between the camera and the player: left out, rather than a back filling the
    /// screen.
    /// </summary>
    private bool IsInTheWay(Actor actor)
    {
        var eye = Matrix.Invert(View).Translation;
        var sight = (Player.Position - eye) * new Vector3(1f, 0f, 1f);
        var along = Vector3.Dot((actor.Position - eye) * new Vector3(1f, 0f, 1f), sight) / sight.LengthSquared();
        var nearest = eye + sight * MathHelper.Clamp(along, 0f, 1f);
        var apart = new Vector2(actor.Position.X - nearest.X, actor.Position.Z - nearest.Z);
        return along < 0.8f && apart.LengthSquared() < 1.1f * 1.1f;
    }

    private void Clear(Color color)
    {
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, color, 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
    }

    /// <summary>The ground from straight above, north up, to use as a map: as it is, and as if drawn by hand.</summary>
    public MapPictures Map(int size)
    {
        using var target = new RenderTarget2D(_device, size, size, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.PreserveContents);
        _device.SetRenderTarget(target);
        Clear(Sky);
        DrawLevel(Matrix.CreateLookAt(Vector3.Up * 40f, Vector3.Zero, Vector3.Backward), Matrix.CreateOrthographic(MapReach * 2f, MapReach * 2f, 1f, 60f));
        _device.SetRenderTarget(null);
        // Kept as plain textures, without the smooth edges' extra samples or the depth.
        var pixels = new Color[size * size];
        target.GetData(pixels);
        return new MapPictures(Texture(pixels), Texture(MapPictures.Draw(pixels, size, size / (MapReach * 2f))));

        Texture2D Texture(Color[] from)
        {
            var texture = new Texture2D(_device, size, size);
            texture.SetData(from);
            return texture;
        }
    }

    /// <summary>A square picture of an actor's head and shoulders, to use in the UI.</summary>
    public RenderTarget2D Portrait(Actor actor, int size)
    {
        var target = new RenderTarget2D(_device, size, size, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.PreserveContents);
        _device.SetRenderTarget(target);
        Clear(new Color(74, 84, 122));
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

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Cameras;
using Study6.Game.Input;
using Study6.Game.Terrain;
using Study6.Game.Worlds;

namespace Study6.Game;

/// <summary>The terrain testbed: a world to fly over. Reads the study's keys, runs each frame in order and shows the HUD.</summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    private const float Near = 0.25f, Far = 16000f;

    private readonly LaunchOptions _options;
    private readonly PlayerControls _controls = new();
    private readonly InputSystem _input;
    private readonly Hud _hud;
    private readonly bool[] _toggles = [.. StudyToggle.Defaults];

    private readonly WorldRecipe _world;
    private TerrainScene _scene = null!;
    private FlyCamera _flight = null!;
    private bool _started;

    // Drawing.
    private SpriteBatch _batch = null!;
    private SpriteFont _font = null!;
    private Texture2D _white = null!;
    private string _title = "", _status = "";

    public Game(LaunchOptions options)
    {
        _options = options;
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
            PreferMultiSampling = true,
            GraphicsProfile = GraphicsProfile.HiDef,
        };
        Window.AllowUserResizing = true;
        IsFixedTimeStep = false;   // frames come as fast as the display
        Content.RootDirectory = "Content";
        _input = new InputSystem(_controls.Store);
        _hud = new Hud(_controls);
        _world = options.Adapt(WorldLibrary.Highlands);
    }

    // Read by the measurement tools' HUD.
    public int NodesDrawn => _scene?.Renderer.DrawnNodes ?? 0;
    public int NodesResident => _scene?.Landscape?.ResidentNodes ?? 0;
    public int NodesInFlight => _scene?.Landscape?.NodesInFlight ?? 0;
    public bool Settled => _scene is { IsOpen: true, Settled: true };

    protected override void LoadContent()
    {
        _scene = new TerrainScene(GraphicsDevice, Content);
        _flight = new FlyCamera(_scene);
        _batch = new SpriteBatch(GraphicsDevice);
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        _scene.Open(_world);
    }

    protected override void UnloadContent() => _scene.Dispose();

    /// <summary>Goes into the world that was opened, on the frame it is ready.</summary>
    private void FinishOpening()
    {
        var opening = _scene.IsBuilding;
        var changed = _scene.TryFinishOpening(_options.Wait);
        if (!opening || _scene.IsBuilding)
            return;
        _title = _scene.World.Recipe.Name;
        if (changed)
        {
            // Over the road's first stop, facing the middle of the world.
            var start = _scene.World.Start;
            var yaw = MathF.Atan2(-start.X, -start.Z);
            Place(start with { Y = 14f } - new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * 14f, yaw, -0.2f);
        }
        if (_started)
            return;
        _started = true;
        if (_options.Eye is { } eye)
            Place(eye, MathHelper.ToRadians(_options.Yaw), MathHelper.ToRadians(_options.Pitch));
    }

    /// <param name="eye">Y is above the ground, or the sea.</param>
    private void Place(Vector3 eye, float yaw, float pitch)
        => _flight.Place(eye + Vector3.Up * MathF.Max(_scene.Ground.HeightAt(eye.X, eye.Z), WorldRecipe.SeaLevel), yaw, pitch);

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        var bounds = Window.ClientBounds;
        _input.CaptureMouse = IsActive;
        IsMouseVisible = !_input.CaptureMouse;
        _input.Update(IsActive, new Point(bounds.Width / 2, bounds.Height / 2));
        if (_controls.Store.Pressed[_controls.Quit])
            Exit();

        FinishOpening();
        if (_scene.IsOpen)
        {
            UpdateToggles();
            if (!_scene.IsLoading || _options.Wait)
                Fly(dt);
            UpdateStatus();
        }
        base.Update(gameTime);
    }

    private void Fly(float dt)
    {
        var s = _controls.Store;
        var move = s.Value[_controls.Move];
        var rise = (s.Held[_controls.Up] ? 1f : 0f) - (s.Held[_controls.Down] ? 1f : 0f);
        _flight.Fly(s.Delta[_controls.Look], new Vector3(move.X, rise, move.Y), s.Held[_controls.Fast], dt);
    }

    private void UpdateToggles()
    {
        var s = _controls.Store;
        for (int i = 0; i < _toggles.Length; ++i)
        {
            if (s.Pressed[_controls.Toggles[i]])
                _toggles[i] = !_toggles[i];
        }
        _scene.Renderer.ShowLevels = _toggles[StudyToggle.Levels];
        _scene.Landscape.Frozen = _toggles[StudyToggle.Freeze];
    }

    private void UpdateStatus()
    {
        _status = _scene.Settled ? "Loaded" : "Loading";
    }

    protected override void Draw(GameTime gameTime)
    {
        if (_scene.IsOpen)
        {
            var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(62f), GraphicsDevice.Viewport.AspectRatio, Near, Far);
            _scene.Prepare(_flight.Eye, _flight.View, projection, _options.Wait);
            GraphicsDevice.SetRenderTarget(null);
        }
        if (!_scene.IsOpen || _scene.IsLoading)
            DrawLoading();
        else
        {
            _scene.Draw();
            if (!_options.HideHud)
                DrawHud();
        }
        base.Draw(gameTime);
    }

    private void DrawHud()
    {
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        _hud.Draw(_batch, _font, _white, GraphicsDevice.Viewport.Bounds, _toggles, _title, _status);
        _batch.End();
    }

    private void DrawLoading()
    {
        GraphicsDevice.Clear(new Color(28, 34, 42));
        var bounds = GraphicsDevice.Viewport.Bounds;
        var text = _scene.IsOpen ? "Growing the land..." : "Making the world...";
        var at = new Vector2(bounds.Center.X, bounds.Center.Y) - _font.MeasureString(text) * 0.5f;
        _batch.Begin();
        _batch.DrawString(_font, text, new Vector2((int)at.X, (int)at.Y), new Color(255, 232, 170));
        _batch.End();
    }
}

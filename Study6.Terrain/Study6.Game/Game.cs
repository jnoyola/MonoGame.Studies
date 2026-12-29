using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Cameras;
using Study6.Game.Input;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Worlds;

namespace Study6.Game;

/// <summary>
/// The terrain testbed: four worlds in four styles, to fly over. Reads the study's keys, runs each frame in
/// order and shows the HUD.
/// </summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    private const float Near = 0.25f, Far = 16000f;

    private readonly LaunchOptions _options;
    private readonly PlayerControls _controls = new();
    private readonly InputSystem _input;
    private readonly Hud _hud;
    private readonly bool[] _toggles = [.. StudyToggle.Defaults];

    private readonly WorldPreset[] _worlds;
    private int _world, _style;
    private TerrainScene _scene = null!;
    private FlyCamera _flight = null!;
    private bool _started;
    private float _time;

    // Drawing.
    private SpriteBatch _batch = null!;
    private SpriteFont _font = null!;
    private Texture2D _white = null!;
    private string _title = "", _status = "";
    private (int, bool)? _statusFor;

    public Game(LaunchOptions options)
    {
        _options = options;
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
            GraphicsProfile = GraphicsProfile.HiDef,
        };
        Window.AllowUserResizing = true;
        IsFixedTimeStep = false;   // frames come as fast as the display
        Content.RootDirectory = "Content";
        _input = new InputSystem(_controls.Store);
        _hud = new Hud(_controls);
        _worlds = Array.ConvertAll(WorldLibrary.All, world => world with { Recipe = options.Adapt(world.Recipe) });
        _world = Math.Clamp(options.World, 0, _worlds.Length - 1);
    }

    // Read by the measurement tools' HUD.
    public int NodesDrawn => _scene?.Renderer.DrawnNodes ?? 0;
    public int NodesResident => _scene?.Landscape?.ResidentNodes ?? 0;
    public int NodesInFlight => _scene?.Landscape?.NodesInFlight ?? 0;
    public int PlantsDrawn => _scene?.Foliage?.DrawnPlants ?? 0;
    public int GrassDrawn => _scene?.Foliage?.DrawnGrass ?? 0;
    public bool Settled => _scene is { IsOpen: true, Settled: true };

    protected override void LoadContent()
    {
        _scene = new TerrainScene(GraphicsDevice, Content);
        _flight = new FlyCamera(_scene);
        _batch = new SpriteBatch(GraphicsDevice);
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        var preset = _worlds[_world];
        _style = _options.Style is { } style ? Math.Clamp(style, 0, VisualStyle.All.Length - 1) : Array.IndexOf(VisualStyle.All, preset.Style);
        _scene.Open(preset.Recipe, VisualStyle.All[_style]);
    }

    protected override void UnloadContent() => _scene.Dispose();

    /// <summary>Goes into the world that was opened, on the frame it is ready.</summary>
    private void FinishOpening()
    {
        var opening = _scene.IsBuilding;
        var changed = _scene.TryFinishOpening(_options.Wait);
        if (!opening || _scene.IsBuilding)
            return;
        Entitle();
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
        if (_options.Hour is { } hour)
            _scene.Hour = hour;
        if (_options.Sea is { } sea)
            SetSea(SeaState.All[Math.Clamp(sea, 0, SeaState.All.Length - 1)], now: true);
        if (_options.Eye is { } eye)
            Place(eye, MathHelper.ToRadians(_options.Yaw), MathHelper.ToRadians(_options.Pitch));
    }

    /// <param name="eye">Y is above the ground, or the sea.</param>
    private void Place(Vector3 eye, float yaw, float pitch)
        => _flight.Place(eye + Vector3.Up * MathF.Max(_scene.Ground.Sample(eye.X, eye.Z).Height, WorldRecipe.SeaLevel), yaw, pitch);

    private void SetSea(SeaState state, bool now)
    {
        _scene.SetSea(state, now);
        Entitle();
    }

    private void Entitle() => _title = $"{_scene.World.Recipe.Name}, {_scene.Style.Name.ToLowerInvariant()}, {_scene.Sea.State.Name.ToLowerInvariant()}";

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        _time += dt;
        var bounds = Window.ClientBounds;
        _input.CaptureMouse = IsActive;
        IsMouseVisible = !_input.CaptureMouse;
        _input.Update(IsActive, new Point(bounds.Width / 2, bounds.Height / 2));
        if (_controls.Store.Pressed[_controls.Quit])
            Exit();

        FinishOpening();
        if (_scene.IsOpen)
        {
            UpdateStudy(dt);
            if (!_scene.IsLoading || _options.Wait)
            {
                Fly(dt);
                _scene.UpdateSpray(_flight.Eye, dt);
            }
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

    /// <summary>What is shown, the hour, the world and its style.</summary>
    private void UpdateStudy(float dt)
    {
        var s = _controls.Store;
        for (int i = 0; i < _toggles.Length; ++i)
        {
            if (s.Pressed[_controls.Toggles[i]])
                _toggles[i] = !_toggles[i];
        }
        ApplyToggles();

        if (_toggles[StudyToggle.Clock])
            _scene.Hour += dt * 0.25f;
        if (s.Held[_controls.Later])
            _scene.Hour += dt * 1.8f;
        if (s.Held[_controls.Earlier])
            _scene.Hour -= dt * 1.8f;
        _scene.Hour = (_scene.Hour + 24f) % 24f;

        if (s.Pressed[_controls.Sea])
            SetSea(SeaState.All[(Array.IndexOf(SeaState.All, _scene.Sea.State) + 1) % SeaState.All.Length], now: false);
        if (!_scene.IsBuilding && (s.Pressed[_controls.World] || s.Pressed[_controls.Style]))
        {
            if (s.Pressed[_controls.World])
            {
                _world = (_world + 1) % _worlds.Length;
                _style = Array.IndexOf(VisualStyle.All, _worlds[_world].Style);
            }
            else
                _style = (_style + 1) % VisualStyle.All.Length;
            _scene.Open(_worlds[_world].Recipe, VisualStyle.All[_style]);
        }
    }

    /// <summary>Every frame, since a world is replaced as another is opened.</summary>
    private void ApplyToggles()
    {
        _scene.Renderer.ShowLevels = _toggles[StudyToggle.Levels];
        _scene.Landscape.Frozen = _toggles[StudyToggle.Freeze];
        _scene.ShowShadows = _toggles[StudyToggle.Shadows];
        _scene.ShowFoliage = _toggles[StudyToggle.Plants] || _toggles[StudyToggle.Grass];
        _scene.Foliage.ShowPlants = _toggles[StudyToggle.Plants];
        _scene.Foliage.ShowGrass = _toggles[StudyToggle.Grass];
        _scene.ShowWater = _toggles[StudyToggle.Water];
    }

    private void UpdateStatus()
    {
        var twelfths = (int)(_scene.Hour * 12f);
        var key = (twelfths, _scene.IsBuilding);
        if (key == _statusFor)
            return;
        _statusFor = key;
        _status = _scene.IsBuilding ? "Changing..." : $"{twelfths / 12:00}:{twelfths % 12 * 5:00}";
    }

    protected override void Draw(GameTime gameTime)
    {
        var dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (_scene.IsOpen)
        {
            var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(62f), GraphicsDevice.Viewport.AspectRatio, Near, Far);
            _scene.Prepare(_flight.Eye, _flight.View, projection, _time, dt, _options.Wait);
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

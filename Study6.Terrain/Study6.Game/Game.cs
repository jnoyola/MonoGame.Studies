using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.ContentFramework.Readers;
using Study6.Game.Cameras;
using Study6.Game.Input;
using Study6.Game.Interaction;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Worlds;

namespace Study6.Game;

/// <summary>
/// The terrain testbed: four worlds in four styles, walked on foot (<see cref="Player"/>) or flown over with a
/// brush (<see cref="Sculptor"/>). Reads the study's own keys, runs each frame in order and shows the HUD.
/// </summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    private const float Near = 0.25f, Far = 16000f;
    /// <summary>The cascades near enough to show the shadow of a person or a stone.</summary>
    private const int SmallShadowCascades = 2;

    private readonly LaunchOptions _options;
    private readonly PlayerControls _controls = new();
    private readonly InputSystem _input;
    private readonly Hud _hud;
    private readonly bool[] _toggles = [.. StudyToggle.Defaults];

    private readonly WorldPreset[] _worlds;
    private int _world, _style;
    private TerrainScene _scene = null!;
    private WorldEffects _effects = null!;
    private Player _player = null!;
    private FlyCamera _flight = null!;
    private Sculptor _sculptor = null!;
    private bool _started, _sculpting;
    private float _time;

    // Drawing.
    private SpriteBatch _batch = null!;
    private SpriteFont _font = null!;
    private Texture2D _white = null!;
    private Action<int> _drawCasters = null!;
    private Action _drawSolids = null!;
    private Action<Texture2D?> _drawAir = null!;
    private string _title = "", _status = "";
    private (bool, BrushKind, int, int, int, bool, bool)? _statusFor;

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
        IsFixedTimeStep = false;   // the simulation keeps its own fixed step; frames come as fast as the display
        Content.RootDirectory = "Content";
        _input = new InputSystem(_controls.Store);
        _hud = new Hud(_controls);
        _worlds = Array.ConvertAll(WorldLibrary.All, world => world with { Recipe = options.Adapt(world.Recipe) });
        _world = Math.Clamp(options.World, 0, _worlds.Length - 1);
    }

    /// <summary>Whether the view is the flying camera's rather than the player's.</summary>
    private bool Flying => _sculpting || _options.Tour;
    private Vector3 Eye => Flying ? _flight.Eye : _player.Eye;

    // Read by the measurement tools' HUD.
    public float Speed => _player?.Speed ?? 0f;
    public float Depth => _player?.Underfoot.Depth ?? 0f;
    public float Clearance => _player?.Clearance ?? 0f;
    public int NodesDrawn => _scene?.Renderer.DrawnNodes ?? 0;
    public int NodesResident => _scene?.Landscape?.ResidentNodes ?? 0;
    public int NodesInFlight => _scene?.Landscape?.NodesInFlight ?? 0;
    public int PlantsDrawn => _scene?.Foliage?.DrawnPlants ?? 0;
    public int GrassDrawn => _scene?.Foliage?.DrawnGrass ?? 0;
    public int ColliderTiles => _scene?.Ground?.TileCount ?? 0;
    public bool Settled => _scene is { IsOpen: true, Settled: true };

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();
        _scene = new TerrainScene(GraphicsDevice, Content);
        _effects = new WorldEffects(GraphicsDevice, _scene);
        _player = new Player(_scene, _controls, _effects);
        _player.Load(GraphicsDevice, Content);
        _flight = new FlyCamera(_scene);
        _sculptor = new Sculptor(_scene, _controls, _flight);
        _drawCasters = cascade =>
        {
            if (cascade >= SmallShadowCascades)
                return;
            if (!_sculpting)
                _player.DrawShadow(cascade);
            _effects.DrawStoneShadows(cascade);
        };
        _drawSolids = () =>
        {
            if (!_sculpting)
                _player.Draw();
            _effects.DrawStones();
        };
        _drawAir = _effects.DrawAir;
        _batch = new SpriteBatch(GraphicsDevice);
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        var preset = _worlds[_world];
        _style = _options.Style is { } style ? Math.Clamp(style, 0, VisualStyle.All.Length - 1) : Array.IndexOf(VisualStyle.All, preset.Style);
        _scene.Open(preset.Recipe, VisualStyle.All[_style]);
    }

    protected override void UnloadContent()
    {
        _effects.Dispose();
        _scene.Dispose();
    }

    /// <summary>Goes into the world that was opened, on the frame it is ready.</summary>
    private void FinishOpening()
    {
        var opening = _scene.IsBuilding;
        var changed = _scene.TryFinishOpening(_options.Wait);
        if (!opening || _scene.IsBuilding)
            return;
        _player.Enter();
        Entitle();
        if (changed)
        {
            _effects.ClearStones();
            _player.Respawn();
            _flight.Place(_player.Position + new Vector3(-MathF.Sin(_player.Yaw), 0.6f, -MathF.Cos(_player.Yaw)) * 14f, _player.Yaw, -0.2f);
        }
        else
            _player.StayAboveGround();
        if (!_started)
            StartAsAsked();
    }

    /// <summary>What the command line asked for, once there is a world to apply it to.</summary>
    private void StartAsAsked()
    {
        _started = true;
        if (_options.Hour is { } hour)
            _scene.Hour = hour;
        if (_options.Sea is { } sea)
            SetSea(SeaState.All[Math.Clamp(sea, 0, SeaState.All.Length - 1)], now: true);
        if (_options.Eye is { } eye)
        {
            SetSculpting(true);
            var ground = MathF.Max(_scene.Ground.Sample(eye.X, eye.Z).Height, WorldRecipe.SeaLevel);
            _flight.Place(eye + Vector3.Up * ground, MathHelper.ToRadians(_options.Yaw), MathHelper.ToRadians(_options.Pitch));
        }
        if (_options.Tour)
        {
            SetSculpting(true);
            _flight.StartTour(_options.TourFrom);
        }
    }

    private void SetSea(SeaState state, bool now)
    {
        _scene.SetSea(state, now);
        Entitle();
    }

    private void Entitle() => _title = $"{_scene.World.Recipe.Name}, {_scene.Style.Name.ToLowerInvariant()}, {_scene.Sea.State.Name.ToLowerInvariant()}";

    private void SetSculpting(bool on)
    {
        _sculpting = on;
        _controls.Store.SetMapEnabled(_controls.Walk, !on);
        _controls.Store.SetMapEnabled(_controls.Sculpt, on);
    }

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
            // Until the land is there, only looks out from where the player will be.
            var loading = _scene.IsLoading && !_options.Wait;
            if (_options.Tour)
                _flight.FlyTour(loading ? 0f : dt);
            else if (!_sculpting && loading)
                _player.Follow(dt);
            else if (!_sculpting)
                _player.Update(dt);
            else if (!loading)
                _sculptor.Update(dt);
            if (!loading)
                _effects.Update(Eye, dt);
            UpdateStatus();
        }
        base.Update(gameTime);
    }

    /// <summary>The keys that work in every mode: what is shown, the hour, the world, its style and its edits.</summary>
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

        if (s.Pressed[_controls.Mode] && !_options.Tour)
            SwitchMode();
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
        if (s.Pressed[_controls.Save])
            _scene.SaveEdits(EditsPath);
        if (s.Pressed[_controls.Load])
            _scene.LoadEdits(EditsPath);
    }

    private string EditsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MonoGame.Studies", "Study6", $"{_scene.World.Recipe.Name}.edits");

    /// <summary>Every frame, since a world and its plants are replaced as they are opened.</summary>
    private void ApplyToggles()
    {
        _scene.Renderer.ShowLevels = _toggles[StudyToggle.Levels];
        _scene.Landscape.Frozen = _toggles[StudyToggle.Freeze];
        _scene.ShowShadows = _toggles[StudyToggle.Shadows];
        _scene.ShowFoliage = _toggles[StudyToggle.Plants] || _toggles[StudyToggle.Grass];
        _scene.Foliage.ShowPlants = _toggles[StudyToggle.Plants];
        _scene.Foliage.ShowGrass = _toggles[StudyToggle.Grass];
        _scene.Foliage.Watched = null;   // the player sets it, on foot
        _scene.ShowWater = _toggles[StudyToggle.Water];
        _player.LeavesTracks = _toggles[StudyToggle.Tracks];
        _player.CanWalkOffLedges = _toggles[StudyToggle.Ledges];
    }

    /// <summary>Flies up from where the player's camera is, or sets the player down where the flight got to.</summary>
    private void SwitchMode()
    {
        if (!_sculpting)
            _flight.Place(_player.Eye, _player.Yaw, _player.Pitch);
        else
        {
            var eye = _flight.Eye;
            var ground = MathF.Max(_scene.Ground.Sample(eye.X, eye.Z).Height, WorldRecipe.SeaLevel);
            _player.Place(new Vector3(eye.X, MathF.Min(eye.Y, ground + 2f), eye.Z), _flight.Yaw);
        }
        SetSculpting(!_sculpting);
    }

    private void UpdateStatus()
    {
        var surface = _sculpting ? _sculptor.Surface : _player.Underfoot.Surface;
        var twelfths = (int)(_scene.Hour * 12f);
        var key = (_sculpting, _sculptor.Brush, surface, (int)(_sculptor.Radius * 2f), twelfths, _scene.IsBuilding, _player.Swimming);
        if (key == _statusFor)
            return;
        _statusFor = key;
        var clock = $"{twelfths / 12:00}:{twelfths % 12 * 5:00}";
        var name = Surface.Names[surface].ToLowerInvariant();
        if (_scene.IsBuilding)
            _status = "Changing...";
        else if (_sculpting)
            _status = $"{_sculptor.Brush}{(_sculptor.Brush == BrushKind.Paint ? $" {name}" : "")}, {_sculptor.Radius:0.0} m     {clock}";
        else
            _status = $"{(_player.Swimming ? "Swimming" : $"On {name}")}     {clock}";
    }

    protected override void Draw(GameTime gameTime)
    {
        var dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (_scene.IsOpen)
        {
            var viewport = GraphicsDevice.Viewport;
            var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(_sculpting ? 62f : _player.FieldOfViewDegrees), viewport.AspectRatio, Near, Far);
            if (!_sculpting)
                _player.Pose(dt);
            _scene.Renderer.Ring = _sculpting && !_options.HideHud ? _sculptor.Ring : default;
            _scene.Prepare(Eye, Flying ? _flight.View : _player.View, projection, _time, dt, _options.Wait, _drawCasters);
            GraphicsDevice.SetRenderTarget(null);
        }
        if (!_scene.IsOpen || _scene.IsLoading)
            DrawLoading();
        else
        {
            _scene.Draw(_drawSolids, _drawAir);
            if (!_options.HideHud)
                DrawHud();
        }
        base.Draw(gameTime);
    }

    private void DrawHud()
    {
        var screen = GraphicsDevice.Viewport.Bounds;
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        _hud.Draw(_batch, _font, _white, screen, _toggles, _sculpting, _title, _status);
        if (_sculpting)
            _batch.Draw(_white, new Rectangle(screen.Width / 2 - 2, screen.Height / 2 - 2, 4, 4), Color.White * 0.8f);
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

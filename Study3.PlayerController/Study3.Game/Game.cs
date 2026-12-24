using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study3.ContentFramework.Readers;
using Study3.Game.Cameras;
using Study3.Game.Characters;
using Study3.Game.Input;
using Study3.Game.Physics;
using Study3.Game.Rendering;

namespace Study3.Game;

/// <summary>
/// The controls testbed: a character on a course of ledges, ramps, stairs, gaps, walls and tunnels, moved
/// by a fixed-step simulation and followed by a third-person camera.
/// </summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    /// <summary>
    /// Simulation steps per second. Fixed for determinism (the same input gives the same motion), and
    /// high so input reaches the character within a few milliseconds (Rocket League simulates at 120 Hz;
    /// Fiedler, "Fix Your Timestep!"). Frames draw between the last two steps, interpolated.
    /// </summary>
    private const float StepRate = 120f;
    private const float Step = 1f / StepRate;
    private const float RespawnBelow = -30f;
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.45f, -1f, 0.3f));
    private static readonly Color Sky = Color.SlateGray;

    private readonly PlayerControls _controls = new();
    private readonly InputSystem _input;
    private readonly ControlsMenu _menu;
    private readonly Hud _hud;

    private readonly CharacterSettings _characterSettings = new();
    private readonly FollowCameraSettings _cameraSettings;
    private static readonly CharacterSettings DefaultCharacter = new();
    private static readonly FollowCameraSettings DefaultCamera = new();

    private CollisionWorld _world = null!;
    private CharacterMovementSystem _movement = null!;
    private FollowCameraSystem _cameraSystem = null!;

    private readonly Character _character = new();
    private FollowCamera _camera;
    private float _accumulator;
    private readonly bool[] _toggles = [true, true, true, true, true, true, true, true, true];

    // Drawing.
    private LevelRenderer _level = null!;
    private SpriteBatch _batch = null!;
    private SpriteFont _font = null!;
    private Texture2D _white = null!;

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferMultiSampling = true,
        };
        Window.AllowUserResizing = true;
        IsFixedTimeStep = false;   // the simulation keeps its own fixed step; frames come as fast as the display
        Content.RootDirectory = "Content";
        _input = new InputSystem(_controls.Store);
        _cameraSettings = new FollowCameraSettings();
        _menu = new ControlsMenu(_controls, _input, _cameraSettings);
        _hud = new Hud(_controls);
        InputBindingsFile.TryLoad(_controls.Store, PlayerControls.BindingsPath);
    }

    // Read by the measurement tools' HUD.
    public float Speed => new Vector2(_character.Body.Velocity.X, _character.Body.Velocity.Z).Length();
    public bool Grounded => _character.Body.IsGrounded;
    public float CameraArm => _camera.Arm;
    public float Height => _character.Body.Position.Y;
    public int ActiveDevice => (int)_controls.Store.ActiveDevice;
    public float RunClipSpeed => _character.Locomotion.RunClipSpeed;
    public float FootPelvis => _character.FootPelvis;
    public float DrawnHeight => _character.DrawnHeight;
    public float FootSlide => _character.FootSlide;

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();

        var builder = new SceneGeometryBuilder();
        TestCourse.Build(builder);
        _world = builder.BuildCollision();
        _level = new LevelRenderer(GraphicsDevice, builder.BuildMesh(GraphicsDevice), Sun, Sky);
        _movement = new CharacterMovementSystem(_world);
        _cameraSystem = new FollowCameraSystem(_world);

        _character.Load(GraphicsDevice, Content, _world, Sun);
        // The character fade is off by default in the engine; the test course has walls and a tunnel the
        // camera is pushed into, so the study turns it on.
        _cameraSettings.FadeTargetWhenClose = true;
        ApplyToggles();

        _batch = new SpriteBatch(GraphicsDevice);
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        Respawn();
    }

    private void Respawn()
    {
        var yaw = TestCourse.StartYaw;
        _character.Place(TestCourse.Start, yaw);
        _camera = new FollowCamera
        {
            Yaw = yaw,
            Pitch = MathHelper.ToRadians(_cameraSettings.DefaultPitchDegrees),
        };
        _accumulator = 0f;
    }

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        var bounds = Window.ClientBounds;
        _input.CaptureMouse = IsActive && !_menu.IsOpen;
        IsMouseVisible = !_input.CaptureMouse;
        _input.Update(IsActive, new Point(bounds.Width / 2, bounds.Height / 2));
        var s = _controls.Store;

        if (_menu.IsOpen)
        {
            _menu.Update(dt);
            if (_menu.QuitRequested)
                Exit();
        }
        else
        {
            if (s.Pressed[_controls.Pause])
                _menu.Open();
            for (int i = 0; i < _toggles.Length; ++i)
            {
                if (s.Pressed[_controls.Toggles[i]])
                {
                    _toggles[i] = !_toggles[i];
                    ApplyToggles();
                }
            }
            if (s.Pressed[_controls.Respawn])
                Respawn();

            _controls.UpdateFrame(dt);
            // Look at the display's rate, straight from the input: the view answers the hand at once.
            _cameraSystem.Look(ref _camera, s.Value[_controls.Look], s.Delta[_controls.Look], _cameraSettings, dt);

            // Fixed steps; each takes the camera's current facing for camera-relative movement, as a Quake
            // or Source input command carries the view angles it was made with.
            _accumulator += dt;
            while (_accumulator >= Step)
            {
                _character.PreviousBody = _character.Body;
                var command = _controls.Command(_camera.Yaw);
                _movement.Step(ref _character.Body, in command, _characterSettings, Step);
                StepSmoothingSystem.Step(ref _character.StepSmoothing, _character.Body.StepOffset, _character.StepSmoothingSettings, Step);
                _accumulator -= Step;
                if (_character.Body.Position.Y < RespawnBelow)
                    Respawn();
            }
        }

        // Draw between the last two steps.
        _character.Interpolate(_toggles[StudyToggle.Interpolation] ? _accumulator / Step : 1f);

        if (!_menu.IsOpen)
        {
            var body = _character.Body;
            var target = new FollowTarget
            {
                Position = _character.RenderPosition,
                Velocity = body.Velocity,
                IsGrounded = body.IsGrounded,
                LastGroundHeight = body.LastGroundHeight,
            };
            _cameraSystem.Follow(ref _camera, in target, _cameraSettings, dt);
            _character.Animate(_characterSettings.Radius, dt);
        }
        base.Update(gameTime);
    }

    private void ApplyToggles()
    {
        _cameraSettings.HoldHeightInAir = _toggles[StudyToggle.CameraHoldsHeight];
        _cameraSettings.AutoFollow = _toggles[StudyToggle.CameraAutoFollow];
        var forgiving = _toggles[StudyToggle.JumpForgiveness];
        _characterSettings.CoyoteTime = forgiving ? DefaultCharacter.CoyoteTime : 0f;
        _characterSettings.JumpBufferTime = forgiving ? DefaultCharacter.JumpBufferTime : 0f;
        _characterSettings.JumpReleaseGravityMultiplier = _toggles[StudyToggle.VariableJump] ? DefaultCharacter.JumpReleaseGravityMultiplier : 1f;
        _cameraSettings.LookAheadTime = _toggles[StudyToggle.LookAhead] ? DefaultCamera.LookAheadTime : 0f;
        _character.FootPlacement.Enabled = _toggles[StudyToggle.FootPlacement];
        _character.StepSmoothingSettings.Enabled = _toggles[StudyToggle.StepSmoothing];
        _character.FootPlacement.LockFeet = _toggles[StudyToggle.FootLocking];
    }

    protected override void Draw(GameTime gameTime)
    {
        var device = GraphicsDevice;
        device.Clear(Sky);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        device.SamplerStates[0] = SamplerState.LinearClamp;

        var projection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(_cameraSettings.FieldOfViewDegrees), device.Viewport.AspectRatio, 0.05f, 250f);
        var view = _camera.View;

        _level.Draw(device, view, projection);
        _character.Draw(view, projection, device.Viewport, _camera.TargetFade(_cameraSettings),
            (float)gameTime.ElapsedGameTime.TotalSeconds);

        var screen = device.Viewport.Bounds;
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        if (!_menu.IsOpen)
            _hud.Draw(_batch, _font, _white, screen, _toggles);
        _menu.Draw(_batch, _font, _white, screen);
        _batch.End();
        base.Draw(gameTime);
    }
}

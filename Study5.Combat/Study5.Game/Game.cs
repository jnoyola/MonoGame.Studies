using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.ContentFramework.Models;
using Study5.ContentFramework.Readers;
using Study5.Game.Animations;
using Study5.Game.Cameras;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Combat.Systems;
using Study5.Game.Input;
using Study5.Game.Physics;
using Study5.Game.Presentation;
using Study5.Game.Rendering;
using Model = Study5.ContentFramework.Models.Model;

namespace Study5.Game;

/// <summary>
/// The combat testbed. Each frame reads input, runs as many fixed steps of the fight as time asks for (each
/// step the systems in order over the Arch world), hands what happened to feedback, and draws the fighters
/// between the last two steps.
/// </summary>
public sealed class Game : Microsoft.Xna.Framework.Game
{
    /// <summary>Steps per second (see Study 3): fine enough that a swing sweeps 10 to 20 cm a step.</summary>
    private const float Step = 1f / 120f;
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.55f, -1f, 0.35f));
    private static readonly Color Night = new(20, 22, 38);

    private readonly PlayerControls _controls = new();
    private readonly InputSystem _input;
    private readonly ControlsMenu _menu;
    private readonly FollowCameraSettings _cameraSettings = new() { ArmLength = 5f, FieldOfViewDegrees = 58f, FadeTargetWhenClose = true };
    private readonly bool[] _toggles = [true, true, true, true, true];

    // The fight: its data, and the systems over it.
    private readonly CombatStore _store = new();
    private ActionSystem _actions = null!;
    private MovementSystem _movement = null!;
    private FighterFactory _factory = null!;

    // Presentation: reads the fight, never changes it.
    private readonly VfxStore _vfx = new();
    private readonly CombatCamera _combatCamera = new();
    private readonly LightList _lights = new();
    private FighterPoseSystem _poses = null!;
    private FighterRenderer _fighters = null!;
    private FeedbackSystem _feedback = null!;
    private SoundBank _sounds = null!;
    private FollowCameraSystem _cameraSystem = null!;
    private FollowCamera _camera;
    private Hud _hud = null!;
    private VfxRenderer _vfxRenderer = null!;
    private PostProcess _post = null!;
    private LitEffect _lit = null!;
    private StaticMesh _arena = null!;
    private SpriteBatch _batch = null!;
    private SpriteFont _font = null!;
    private Texture2D _white = null!;

    private float _accumulator, _time, _emberTime;
    private Matrix _view = Matrix.Identity;

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
            GraphicsProfile = GraphicsProfile.HiDef,
        };
        Window.AllowUserResizing = true;
        IsFixedTimeStep = false;
        Content.RootDirectory = "Content";
        _input = new InputSystem(_controls.Store);
        _menu = new ControlsMenu(_controls, _input, _cameraSettings);
        InputBindingsFile.TryLoad(_controls.Store, PlayerControls.BindingsPath);
    }

    // Read by the measurement tools' HUD.
    public int Particles => _vfx.Count;
    public WeaponChecks WeaponChecks => _poses.Checks;
    public int PlayerAction => (int)_store.World.Get<ActionState>(_store.Player).Kind;

    /// <summary>Off for a clean picture.</summary>
    public bool ShowHud = true;

    protected override void LoadContent()
    {
        ReaderRegistry.Initialize();
        var builder = new SceneGeometryBuilder();
        Arena.Build(builder);
        var collision = builder.BuildCollision();
        _arena = builder.BuildMesh(GraphicsDevice);

        var model = Content.Load<Model>("Models/duelist");
        var animations = Content.Load<AnimationSet>("Models/duelist_anims");
        var locomotion = new LocomotionSettings();
        var rig = new FighterRig(model, animations, locomotion);
        ClipBaker.Bake(rig, model, animations, MoveLibrary.Slash, MoveLibrary.Backhand, MoveLibrary.Overhead);
        _poses = new FighterPoseSystem(rig, animations, locomotion);
        CutBaker.Bake(rig, _poses, model, Roster.Hero, MoveLibrary.Slash, MoveLibrary.Backhand, MoveLibrary.Whirl);

        _factory = new FighterFactory(_store, model);
        _actions = new ActionSystem(_store);
        _movement = new MovementSystem(_store, new CharacterMovementSystem(collision));

        _sounds = new SoundBank();
        _feedback = new FeedbackSystem(_store, _vfx, _combatCamera, _sounds);
        _fighters = new FighterRenderer(GraphicsDevice, _store, model, Content.Load<Texture2D>("Models/duelist_skin"), _poses, WeaponMeshes.BuildSword(GraphicsDevice), Sun);
        _cameraSystem = new FollowCameraSystem(collision);
        _hud = new Hud(_controls);
        _vfxRenderer = new VfxRenderer(GraphicsDevice, Content);
        _post = new PostProcess(GraphicsDevice, Content);
        _lit = new LitEffect(Content, Sun, Night);

        _batch = new SpriteBatch(GraphicsDevice);
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        ApplyToggles();
        Restart();
    }

    private void Restart()
    {
        if (_store.World.IsAlive(_store.Player))
            _factory.Remove(_store.Player);
        _factory.CreatePlayer(Arena.Start, 0f);
        _camera = new FollowCamera { Yaw = 0f, Pitch = MathHelper.ToRadians(_cameraSettings.DefaultPitchDegrees) };
        _accumulator = 0f;
        _store.CueCount = 0;
        _vfx.Clear();
    }

    protected override void Update(GameTime gameTime)
    {
        var dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.1f);
        var bounds = Window.ClientBounds;
        _input.CaptureMouse = IsActive && !_menu.IsOpen;
        IsMouseVisible = !_input.CaptureMouse;
        _input.Update(IsActive, new Point(bounds.Width / 2, bounds.Height / 2));

        if (_menu.IsOpen)
        {
            _menu.Update(dt);
            if (_menu.QuitRequested)
                Exit();
        }
        else
            Play(dt);
        base.Update(gameTime);
    }

    private void Play(float dt)
    {
        var s = _controls.Store;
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
        if (s.Pressed[_controls.Restart])
            Restart();

        _time += dt;
        _controls.UpdateFrame(dt);
        _cameraSystem.Look(ref _camera, s.Value[_controls.Look], s.Delta[_controls.Look], _cameraSettings, dt);

        _accumulator += dt;
        while (_accumulator >= Step)
        {
            StepFight();
            _accumulator -= Step;
        }

        _feedback.Consume(_camera.Position, _view);
        _fighters.Pose(_accumulator / Step, dt);
        _vfx.Update(dt);
        Embers(dt);
        Follow(dt);
    }

    /// <summary>One step of the fight: every system, in order.</summary>
    private void StepFight()
    {
        _controls.Read(_camera.Yaw, out _store.World.Get<CharacterCommand>(_store.Player), out _store.World.Get<FighterIntent>(_store.Player));
        _actions.Step(Step);
        _movement.Step(Step);
        _fighters.SampleTrails();
    }

    private void Follow(float dt)
    {
        var body = _store.World.Get<CharacterBody>(_store.Player);
        var position = Vector3.Lerp(_store.World.Get<PreviousBody>(_store.Player).Value.Position, body.Position, _accumulator / Step);
        // A lunge is not a run: the camera leads steady movement, and lets strikes pull away from it.
        var steady = _store.World.Get<ActionState>(_store.Player).Kind == ActionKind.Free;
        var follow = new FollowTarget { Position = position, Velocity = steady ? body.Velocity : Vector3.Zero, IsGrounded = true, LastGroundHeight = 0f };
        _cameraSystem.Follow(ref _camera, in follow, _cameraSettings, dt);
        _combatCamera.Update(dt);
        _view = _combatCamera.Shake(_camera.View);
    }

    /// <summary>The braziers' fire.</summary>
    private void Embers(float dt)
    {
        _emberTime += dt;
        while (_emberTime > 0.02f)
        {
            _emberTime -= 0.02f;
            for (int i = 0; i < Arena.BrazierCount; ++i)
            {
                var spark = _vfx.Next(0f, 1f) < 0.12f;
                _vfx.Add(new VfxParticle
                {
                    Position = Arena.Brazier(i) + new Vector3(_vfx.Next(-0.2f, 0.2f), 0f, _vfx.Next(-0.2f, 0.2f)),
                    Velocity = new Vector3(_vfx.Next(-0.25f, 0.25f), _vfx.Next(1f, spark ? 3.4f : 2f), _vfx.Next(-0.25f, 0.25f)),
                    Color = spark ? new Vector4(3f, 1.2f, 0.3f, 0f) : new Vector4(1.1f, 0.36f, 0.08f, 0f),
                    Size = spark ? 0.02f : 0.32f, EndSize = spark ? 0.01f : 0.05f, Life = _vfx.Next(0.35f, spark ? 1.6f : 0.75f),
                });
            }
        }
    }

    private void ApplyToggles()
    {
        var settings = _store.Settings;
        settings.Buffering = _toggles[StudyToggle.Buffering];
        settings.Cancels = _toggles[StudyToggle.Cancels];
        _combatCamera.Enabled = _toggles[StudyToggle.CameraShake];
        _feedback.Effects = _fighters.Trails = _toggles[StudyToggle.Effects];
        _sounds.Enabled = _toggles[StudyToggle.Sound];
    }

    protected override void Draw(GameTime gameTime)
    {
        var device = GraphicsDevice;
        var viewport = device.Viewport;
        var width = device.PresentationParameters.BackBufferWidth;
        var height = device.PresentationParameters.BackBufferHeight;
        var projection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(_cameraSettings.FieldOfViewDegrees), width / (float)height, 0.08f, 120f);
        var viewProjection = _view * projection;
        var eye = Matrix.Invert(_view).Translation;

        _lights.Clear();
        for (int i = 0; i < Arena.BrazierCount; ++i)
        {
            var flicker = 1f + 0.12f * MathF.Sin(_time * 11f + i * 2f) + 0.08f * MathF.Sin(_time * 23f + i * 5f);
            _lights.Add(Arena.Brazier(i) + Vector3.Up * 0.5f, new Vector3(2.3f, 1.05f, 0.42f) * flicker, 13f);
        }
        _vfx.AddLightsTo(_lights);
        _vfxRenderer.Begin(eye, _view);

        _post.BeginScene(width, height, Night);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        _lit.BeginFrame(viewProjection, eye, _lights, device.Viewport);
        _lit.ApplyStatic(Matrix.Identity, LitPass.Solid);
        _arena.Draw(device);
        _fighters.DrawShadows(_lit);
        _fighters.Draw(_lit, _camera.TargetFade(_cameraSettings));

        _fighters.AddTrails(_vfxRenderer);
        _vfxRenderer.Add(_vfx);
        _vfxRenderer.Draw(viewProjection);

        _post.EndScene();

        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        if (!_menu.IsOpen && ShowHud)
            _hud.Draw(_batch, _font, _white, viewport, _toggles);
        _menu.Draw(_batch, _font, _white, viewport.Bounds);
        _batch.End();
        base.Draw(gameTime);
    }

    protected override void UnloadContent()
    {
        _sounds.Dispose();
        _post.Dispose();
        _vfxRenderer.Dispose();
        _arena.Dispose();
        _store.Dispose();
    }
}

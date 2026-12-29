using Arch.Core;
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
    private readonly bool[] _toggles = [true, true, true, true, true, true, true, true, true];

    // The fight: its data, and the systems over it.
    private readonly CombatStore _store = new();
    private ClockSystem _clock = null!;
    private EnemyBrainSystem _brains = null!;
    private LockOnSystem _lockOn = null!;
    private DemoPlayer _demo = null!;
    private ActionSystem _actions = null!;
    private MovementSystem _movement = null!;
    private HitDetectionSystem _hits = null!;
    private ProjectileSystem _projectiles = null!;
    private DamageSystem _damage = null!;
    private EncounterSystem _encounter = null!;
    private FighterFactory _factory = null!;

    // Presentation: reads the fight, never changes it.
    private readonly VfxStore _vfx = new();
    private readonly CombatCamera _combatCamera = new();
    private readonly DamageNumbers _numbers = new();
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
    private SpriteFont _font = null!, _large = null!;
    private Texture2D _white = null!;

    private float _accumulator, _time, _emberTime, _grey, _downTime;
    private Matrix _view = Matrix.Identity;
    private Vector3 _finished;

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
    public int Fighters => _store.FighterCount;
    public int Combo => _store.Combo;
    public int Wave => _encounter?.Wave ?? 0;
    public int Particles => _vfx.Count;
    public WeaponChecks WeaponChecks => _poses.Checks;
    public float PlayerHealth => _store.World.IsAlive(_store.Player) ? _store.World.Get<Vitals>(_store.Player).Health : 0f;
    public float PlayerEnergy => _store.World.IsAlive(_store.Player) ? _store.World.Get<Energy>(_store.Player).Value : 0f;
    public int PlayerAction => _store.World.IsAlive(_store.Player) ? (int)_store.World.Get<ActionState>(_store.Player).Kind : 0;
    public float WitchTime => _store.WitchTime;
    public int Tally(CueKind kind) => _store.Tally[(int)kind];

    /// <summary>Lets the game play itself, and the mode it opens in: from the command line, before it runs.</summary>
    public bool Demo;
    /// <summary>Off for a clean picture.</summary>
    public bool ShowHud = true;
    public EncounterMode FirstMode = EncounterMode.Waves;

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
        var visuals = new VisualPool(model, 64);
        var rig = new FighterRig(model, animations, locomotion);
        ClipBaker.Bake(rig, model, animations, MoveLibrary.Slash, MoveLibrary.Backhand, MoveLibrary.Overhead, MoveLibrary.CastBolt,
            MoveLibrary.Nova, MoveLibrary.BruteSlam, MoveLibrary.HexBolt);
        _poses = new FighterPoseSystem(rig, animations, locomotion);
        CutBaker.Bake(rig, _poses, model, Roster.Hero, MoveLibrary.Slash, MoveLibrary.Backhand, MoveLibrary.Whirl, MoveLibrary.Finisher);
        CutBaker.Bake(rig, _poses, model, Roster.Raider, MoveLibrary.RaiderChop, MoveLibrary.RaiderSweep);

        _factory = new FighterFactory(_store, visuals);
        _clock = new ClockSystem(_store);
        _brains = new EnemyBrainSystem(_store);
        _lockOn = new LockOnSystem(_store);
        _demo = new DemoPlayer(_store);
        _actions = new ActionSystem(_store);
        _movement = new MovementSystem(_store, new CharacterMovementSystem(collision));
        _hits = new HitDetectionSystem(_store);
        _projectiles = new ProjectileSystem(_store, collision);
        _damage = new DamageSystem(_store);
        _encounter = new EncounterSystem(_store, _factory, _brains);

        _sounds = new SoundBank();
        _feedback = new FeedbackSystem(_store, _vfx, _combatCamera, _sounds, _numbers, _poses);
        _fighters = new FighterRenderer(GraphicsDevice, _store, model, Content.Load<Texture2D>("Models/duelist_skin"), _poses, WeaponMeshes.Build(GraphicsDevice), Sun);
        _cameraSystem = new FollowCameraSystem(collision);
        _hud = new Hud(_controls, _store, _encounter);
        _vfxRenderer = new VfxRenderer(GraphicsDevice, Content);
        _post = new PostProcess(GraphicsDevice, Content);
        _lit = new LitEffect(Content, Sun, Night);

        _batch = new SpriteBatch(GraphicsDevice, 2048);   // room for a crowd's numbers and bars, so it never grows mid-fight
        _font = Content.Load<SpriteFont>("Fonts/Tahoma_14");
        _large = Content.Load<SpriteFont>("Fonts/Tahoma_Bold_36");
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData(new[] { Color.White });   // the array overload: DesktopGL 3.8.6.1 lacks the span one the reference assembly offers

        _factory.Warm(60);
        _fighters.Warm(_lit);
        ApplyToggles();
        Restart(FirstMode);
    }

    private void Restart(EncounterMode mode)
    {
        _projectiles.Clear();
        _encounter.Start(mode);
        if (_store.World.IsAlive(_store.Player))
            _factory.Remove(_store.Player);
        _factory.CreatePlayer(Arena.Start, 0f);
        _camera = new FollowCamera { Yaw = 0f, Pitch = MathHelper.ToRadians(_cameraSettings.DefaultPitchDegrees) };
        _accumulator = _downTime = 0f;
        _store.CueCount = _store.Combo = 0;
        _store.SlowTime = _store.WitchTime = 0f;
        _vfx.Clear();
        _numbers.Clear();
        _feedback.BannerTime = 0f;
        if (mode != EncounterMode.Waves)
            _encounter.Step(Step);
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
            Restart(_encounter.Mode);
        if (s.Pressed[_controls.Mode])
            Restart((EncounterMode)(((int)_encounter.Mode + 1) % (int)EncounterMode.Alone));

        _time += dt;
        _controls.UpdateFrame(dt);
        _lockOn.Update(s.Pressed[_controls.LockOn], s.Value[_controls.Look], s.Delta[_controls.Look], _camera.Position, _camera.Yaw);
        var locked = Locked(out var target);
        if (!locked)
            _cameraSystem.Look(ref _camera, s.Value[_controls.Look], s.Delta[_controls.Look], _cameraSettings, dt);

        // Slow motion slows the fight's steps, not the hand or the eye.
        var rate = 1f;
        if (_store.SlowTime > 0f)
        {
            _store.SlowTime -= dt;
            // Back up to speed over its last moments, so it doesn't snap.
            rate = MathHelper.Lerp(1f, _store.SlowRate, MathHelper.Clamp(_store.SlowTime / 0.12f, 0f, 1f));
        }
        var simulated = dt * rate;
        _accumulator += simulated;
        while (_accumulator >= Step)
        {
            StepFight();
            _accumulator -= Step;
        }
        if (!_store.IsAlive(_store.Player))
        {
            _downTime += dt;
            if (_downTime > 3.5f)
                Restart(_encounter.Mode);
        }

        // Presentation, on real time where it should outlive slow motion.
        _feedback.Consume(_camera.Position, _view);
        _fighters.Pose(_accumulator / Step, simulated, dt);
        _vfx.Update(simulated);
        _numbers.Update(dt);
        _sounds.Update(dt);
        _feedback.Hurt = MathF.Max(0f, _feedback.Hurt - dt * 1.6f);
        _grey += ((_store.WitchTime > 0.1f ? 0.72f : 0f) - _grey) * (1f - MathF.Exp(-9f * dt));
        Embers(simulated);
        Follow(locked, target, dt);
    }

    /// <summary>One step of the fight: every system, in order.</summary>
    private void StepFight()
    {
        _clock.Step(Step);
        ReadPlayer();
        _brains.Step(Step, _camera.Yaw);
        _actions.Step();
        _projectiles.Launch();
        _movement.Step();
        _hits.Step();
        _projectiles.Step(Step);
        _damage.Step();
        for (int i = 0; i < _damage.DeathCount; ++i)
            _feedback.Fall(in _damage.Deaths[i]);
        _damage.DeathCount = 0;
        _fighters.SampleTrails();
        _fighters.StepFallen(Step);
        _encounter.Step(Step);
    }

    /// <summary>The player's brain: the buttons.</summary>
    private void ReadPlayer()
    {
        if (!_store.IsAlive(_store.Player))
            return;
        var world = _store.World;
        ref var command = ref world.Get<CharacterCommand>(_store.Player);
        ref var intent = ref world.Get<FighterIntent>(_store.Player);
        if (Demo)
            _demo.Read(Step, _encounter.Mode != EncounterMode.Duel, out command, out intent);
        else
            _controls.Read(_camera.Yaw, out command, out intent);
        if (!Locked(out var target))
            return;
        intent.Target = target;
        intent.HasTarget = true;
        // Locked on, the player circles the target facing it, except at a sprint.
        if (!command.Sprint)
        {
            command.Face = true;
            command.FaceYaw = CombatStore.YawOf(CombatStore.Flat(world.Get<CharacterBody>(target).Position - world.Get<CharacterBody>(_store.Player).Position));
        }
    }

    private bool Locked(out Entity target)
    {
        target = default;
        if (!_store.IsAlive(_store.Player))
            return false;
        var lockOn = _store.World.Get<LockOn>(_store.Player);
        target = lockOn.Target;
        return lockOn.Active && _store.IsAlive(target);
    }

    private void Follow(bool locked, Entity target, float dt)
    {
        if (!_store.World.IsAlive(_store.Player))
            return;
        var body = _store.World.Get<CharacterBody>(_store.Player);
        var visual = _store.World.Get<Visual>(_store.Player).Data;
        var position = visual.Fallen
            ? visual.RenderPosition with { Y = 0f }
            : Vector3.Lerp(_store.World.Get<PreviousBody>(_store.Player).Value.Position, body.Position, _accumulator / Step);
        if (locked && _store.IsAlive(target))
            CombatCamera.Frame(ref _camera, position, _store.World.Get<CharacterBody>(target).Position, dt);
        // A lunge is not a run: the camera leads steady movement, and lets strikes pull away from it.
        var steady = _store.World.Get<ActionState>(_store.Player).Kind == ActionKind.Free;
        var follow = new FollowTarget { Position = position, Velocity = steady ? body.Velocity : Vector3.Zero, IsGrounded = true, LastGroundHeight = 0f };
        _cameraSystem.Follow(ref _camera, in follow, _cameraSettings, dt);
        _combatCamera.Update(dt);
        var action = _store.World.Get<ActionState>(_store.Player);
        var finishing = _store.IsAlive(_store.Player) && CombatStore.IsFinishing(in action);
        // Once it kills, the victim is thrown: the picture stays on where they stood.
        if (finishing && _store.IsAlive(action.Target))
            _finished = _store.World.Get<CharacterBody>(action.Target).Position;
        _view = _combatCamera.Shake(_combatCamera.Stage(_camera.View, finishing, position, _finished, Arena.Radius - 0.4f, dt));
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
        settings.HitStop = _toggles[StudyToggle.HitStop];
        settings.Buffering = _toggles[StudyToggle.Buffering];
        settings.Cancels = _toggles[StudyToggle.Cancels];
        settings.AimAssist = _toggles[StudyToggle.AimAssist];
        settings.SlowMotion = _toggles[StudyToggle.SlowMotion];
        _combatCamera.Enabled = _toggles[StudyToggle.CameraKick];
        _poses.Reactions = _toggles[StudyToggle.Reactions];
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
            MathHelper.ToRadians(_cameraSettings.FieldOfViewDegrees - _combatCamera.Zoom), width / (float)height, 0.08f, 120f);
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
        DrawProjectiles();

        _post.BeginScene(width, height, Night);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullCounterClockwise;
        _lit.BeginFrame(viewProjection, eye, _lights, device.Viewport);
        _lit.ApplyStatic(Matrix.Identity, LitPass.Solid);
        _arena.Draw(device);
        _fighters.DrawShadows(_lit);
        _fighters.Draw(_lit, _store.World.IsAlive(_store.Player) ? _store.World.Get<Visual>(_store.Player).Data : null, _camera.TargetFade(_cameraSettings));

        _fighters.AddTrails(_vfxRenderer);
        _vfxRenderer.Add(_vfx);
        _vfxRenderer.Draw(viewProjection);

        _post.Punch = _combatCamera.Punch;
        _post.Grey = _grey;
        var low = PlayerHealth is > 0f and < 30f ? 0.25f + 0.1f * MathF.Sin(_time * 5f) : 0f;
        _post.Edge = new Vector4(0.62f, 0.05f, 0.04f, MathHelper.Clamp(_feedback.Hurt * 0.75f + low, 0f, 0.7f));
        _post.EndScene();

        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
        if (!_menu.IsOpen && ShowHud)
        {
            _numbers.Draw(_batch, _large, viewport, _view, projection);
            _hud.Draw(_batch, _font, _large, _white, viewport, _toggles, _feedback, _view, projection, (float)gameTime.ElapsedGameTime.TotalSeconds);
        }
        _menu.Draw(_batch, _font, _white, viewport.Bounds);
        _batch.End();
        base.Draw(gameTime);
    }

    private void DrawProjectiles()
    {
        var alpha = _accumulator / Step;
        foreach (ref var chunk in _store.World.Query(in _store.Projectiles).GetChunkIterator())
        {
            var projectiles = chunk.GetSpan<Projectile>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                ref readonly var p = ref projectiles[i];
                var at = Vector3.Lerp(p.PreviousPosition, p.Position, alpha);
                var color = p.Shot.Color * 1.8f;
                _lights.Add(at, p.Shot.Color * 1.4f, 5f);
                _vfxRenderer.Glow(at, 0.55f, new Vector4(color * 0.6f, 0f));
                _vfxRenderer.Glow(at, 0.2f, new Vector4(color + Vector3.One * 1.5f, 0f));
                _vfxRenderer.Streak(at + p.Velocity * 0.008f, at - p.Velocity * 0.055f, 0.13f, new Vector4(color, 0f));
                _vfxRenderer.Glow(at, 0.7f, new Vector4(color, 0f), VfxShape.Star, p.Age * 9f);
            }
        }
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

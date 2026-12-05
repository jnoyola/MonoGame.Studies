using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Spells;
using Study2.Game.Vfx;

namespace Study2.Game;

public partial class Game : Microsoft.Xna.Framework.Game, IParticleHost
{
    // Two staggered rows (a block a stress test can repeat) that extend stage 2.1's line. The front row
    // is the 2.1 line at its 8 u spacing, now holding the stage's incandescent fireball and campfire in
    // 2.1's places, then the blink. Each back-row effect sits behind and to the right of its partner:
    // the toon fireball and campfire behind their incandescent versions, the larger geyser behind the
    // blink. The overview camera looks along +Z, so screen-left is +X. The fireball lanes run diagonally
    // toward the back-right, so two parallel lanes are (depth - shift) / sqrt(2) apart: 9 u back and
    // 3 u right keeps the back lane ~4.2 u behind the front target, clear of the front explosion
    // (radius ~2.5). Later stages continue both rows to the right.
    private static readonly Vector3 BackRowOffset = new(-3f, 0f, 9f);
    private static readonly Vector3 FlightPath = new(-17, 0, 17);           // start to target, diagonal across the view
    private static readonly Vector3 PyroFireballTarget = new(4f, 1f, 0f);
    private static readonly Vector3 PyroFireballStart = PyroFireballTarget - FlightPath;
    private static readonly Vector3 ToonFireballTarget = PyroFireballTarget + BackRowOffset;
    private static readonly Vector3 ToonFireballStart = ToonFireballTarget - FlightPath;
    private static readonly Vector3 PyroCampfirePosition = new(-4f, 0f, 0f);
    private static readonly Vector3 ToonCampfirePosition = PyroCampfirePosition + BackRowOffset;
    // The blink's arrival sits 0.5 u left (on screen) of its grid point, x -12, and it departs 2 u further
    // left: placed by eye, since the arrival's glow and shockwaves read as the effect's centre.
    private static readonly Vector3 BlinkGridPoint = new(-12f, 0f, 0f);
    private static readonly Vector3 BlinkPosition = BlinkGridPoint + new Vector3(0.5f, 0f, 0f);
    private static readonly Vector3 GeyserPosition = BlinkGridPoint + BackRowOffset;
    // Earth Slam and Frost Nova are placed by eye around the -20 grid point, for even spacing on screen.
    private static readonly Vector3 EarthSlamPosition = new(-18.5f, 0f, 0f);
    private static readonly Vector3 FrostNovaPosition = new(-25f, 0f, 9f);
    // Magic Missile extends the back row to the right, cast from the foreground away from the overview
    // camera so its fan opens across the screen; its volley is shared among three targets spread across
    // the lane's end.
    private static readonly Vector3 MagicMissileStart = new(-33.5f, 1.2f, -3f);
    private static readonly Vector3 MagicMissileTarget = new(-33.5f, 1.2f, 9f);   // the middle target (camera framing)
    private static readonly Vector3[] MagicMissileTargets =
        [new(-31f, 1.2f, 8f), new(-33.5f, 1.2f, 9.5f), new(-36f, 1.2f, 8f)];
    // Chain Lightning extends the front row to the right: cast from the foreground, it leaps through three
    // targets zigzagging away from the caster.
    private static readonly Vector3 ChainLightningStart = new(-26.5f, 1.5f, -9f);
    private static readonly Vector3[] ChainLightningTargets =
        [new(-25f, 1.2f, -3.5f), new(-28.5f, 1.2f, -0.5f), new(-25.5f, 1.2f, 2.5f)];
    // Stage 2.1's overview direction (from (0, 7, -17) toward (0, 1.5, 0)), pulled back along it to
    // frame both rows, and slid so the effects' combined extent over a cycle sits centred on screen
    // (the incoming fireball lanes run off the left edge by design).
    private static readonly Vector3 OverviewTarget = new(-16f, 2.7f, 3.55f);
    private static readonly Vector3 OverviewPosition = OverviewTarget + Vector3.Normalize(new Vector3(0f, 5.5f, -17f)) * 41f;

    // The scene's light. The ground's albedo is chosen so that, lit, it is exactly the slate-grey
    // background: the floor meets the backdrop with no seam, as in Study 1's unlit scene.
    private static readonly SceneLighting Lighting = SceneLighting.Default;

    private const float NearPlane = 0.1f;
    private const float FarPlane = 500f;
    private static readonly float FieldOfView = MathHelper.ToRadians(45);

    // Each emitter draws its particles' randomness from its own sequence, seeded when it registers from
    // this seed and its slot, so what one effect spawns never changes another's particles (cf. Unity's
    // per-system Random Seed, Niagara's per-emitter Random Seed with Deterministic Random).
    private const int ParticleSeed = 1234;
    private readonly XorShiftRandom[] _emitterRandom = new XorShiftRandom[MaxEmitters];
    private KeyboardState _prevKeyboardState;

    private Vector3 _cameraPosition;
    private Matrix _cameraView;
    private Matrix _cameraProjection;

    private Grid _grid;
    private readonly GroundPlane _ground = new(200f);
    private readonly PostProcessStack _post = new();
    private readonly PointLightList _lights = new();   // this frame's lights cast by effects
    private readonly DecalList _decals = new();         // this frame's decals left by effects
    private readonly DecalAtlas _decalAtlas = new();
    private QuadMesh _quad;

    private ParticleEmitter[] _particleEmitters;

    private Particle[] _particles;
    private ParticleVertex[] _particleVertices;
    private float[] _particleSortKeys = new float[100000];
    /// <summary>Emitter slots, allocated up front (registration happens at load, never per frame).</summary>
    private const int MaxEmitters = 256;
    private readonly short[] _emitterDrawOrder = new short[MaxEmitters];
    // Effect instances: the emitters an effect registers together (BeginInstance), each placed back to
    // front by its particles' bounds. Instance 0 is the toon campfire's.
    private readonly int[] _emitterInstance = new int[MaxEmitters];
    private int _instanceCount = 1;
    private int _currentInstance;
    private readonly Vector3[] _instanceMin = new Vector3[MaxEmitters];
    private readonly Vector3[] _instanceMax = new Vector3[MaxEmitters];
    private readonly float[] _instanceDistance = new float[MaxEmitters];
    private int _activeParticleCount;
    /// <summary>Live particles, for the HUD.</summary>
    public int ParticleCount => _activeParticleCount;
    private Effect? _particleEffect;
    private VertexBuffer? _particleVertexBuffer;
    private VertexBufferBinding[]? _particleVertexBuffers;
    /// <summary>Each emitter's shape mask (<see cref="ParticleEmitter.TextureAsset"/>), loaded with the content.</summary>
    private readonly Texture2D?[] _emitterTextures = new Texture2D?[MaxEmitters];

    private readonly BillboardFlameComponent2 _campfire;
    private readonly ProjectileEffect _toonFireball;
    private readonly ProjectileEffect _pyroFireball;
    private readonly BurstEffect _geyser;
    private readonly BurstEffect _blink;
    private readonly BurstEffect _earthSlam;
    private readonly BurstEffect _frostNova;
    private readonly VolleyEffect _magicMissile;
    private readonly ChainLightningEffect _chainLightning;
    private int _chainLightningSeed;    // each cast strikes differently; replays stay identical
    private int _magicMissileSeed;    // each cast hunts differently, as in play; replays stay identical
    private short _nextEmitterId = 2;  // 0-1 are the campfire's embers and smoke
    private LitModel? _campfireLogs;
    private readonly TargetMarkers _targetMarkers = new([.. MagicMissileTargets, .. ChainLightningTargets]);   // what the strikes hit
    private EffectLight _toonCampfireLight;
    private EffectLight _pyroCampfireLight;

    // The one-shot effects replay on one shared cycle, each offset so its peak lands on the same beat
    // (0.8 s into the cycle): the explosions at their fullest, the geyser's column at full height with
    // its crest spraying outward, and the blink's arrival with both shockwaves out.
    private const float CycleLength = 3f;
    private const float FirstCycleDelay = 1f;
    private const float GeyserTriggerTime = 0f;     // its crest blooms ~0.7 s after the trigger
    private const float FireballLaunchTime = 0.2f;  // the explosions peak ~0.6 s after launch
    private const float BlinkTriggerTime = 0.5f;    // its arrival peaks ~0.3 s after the trigger
    private const float FrostNovaTriggerTime = 0.5f;  // its spikes are up and its mist wave out on the beat
    private const float MagicMissileFireTime = CycleLength - 0.3f;  // ~1 s flights: fired late in the cycle before
    private const float ChainLightningFireTime = 0.8f;  // instant: the first target is struck on the beat
    private const float EarthSlamTriggerTime = 0.05f; // erupts 0.42 s after the trigger, so its rocks are spread near the top of their arc on the beat
    private float _cycleTime;
    private float _simulationTime;      // scrolls particle noise fields

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width,
            PreferredBackBufferHeight = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height,
            PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8, // stencil for single-layer particles
            SynchronizeWithVerticalRetrace = false,  // Disable vsync because it can force FPS to be limited on some systems.
            IsFullScreen = false,
        };
        IsFixedTimeStep = false;
        IsMouseVisible = true;
        Content.RootDirectory = "Content";

        _grid = new Grid((uint)(2 * Lighting.FogEnd));   // reaches the fog end, so its edge fades out fully
        _ground.Albedo = Lighting.AlbedoFor(Lighting.Background, Vector3.Up);
        _quad = new QuadMesh();

        _particleEmitters = new ParticleEmitter[MaxEmitters];
        _particles = new Particle[100000];
        _particleVertices = new ParticleVertex[100000];
        _meshInstances = new MeshParticleVertex[MaxMeshInstances];
        _meshInstancesSorted = new MeshParticleVertex[MaxMeshInstances];
        _meshInstanceVariant = new byte[MaxMeshInstances];
        _activeParticleCount = 0;

        // The campfire's flame is the mask-driven flame shader, like the fireball's head. The packed
        // mask is the original grayscale mask inverted into R (G = B = 0), and HeatTurbulence 1 with no
        // warp gives exactly the original banding.
        _campfire = new BillboardFlameComponent2(_quad)
        {
            MaskAsset = "Masks/campfire_mask",
            Position = ToonCampfirePosition + new Vector3(0, 0.15f, 0),
            Scale = new Vector2(1.75f, 2.5f),
            BillboardMode = FlameBillboardMode.ViewAligned,
            HeatTurbulence = 1f,
        };
        // Embers.
        _particleEmitters[0] = new ParticleEmitter
        {
            Position = ToonCampfirePosition + new Vector3(0, 0.75f, 0),
            Direction = Vector3.Up,
            Spread = 0.7f,
            Speed = new FloatCurve(3, 2),
            SpeedRandomness = 1,
            Size = new Vector2Curve(new Vector2(0.4f, 0.2f), new Vector2(0.1f, 0.05f)),
            SizeRandomness = new Vector2(0.05f, 0.05f),
            Color = new ColorCurve(new Color(255, 80, 60, 200)),
            ColorRandomness = new Color(10, 5, 5, 0),
            EdgeHardness = 0.75f,
            Lifetime = 1f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 2,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
        // Smoke.
        _particleEmitters[1] = new ParticleEmitter
        {
            Position = ToonCampfirePosition + new Vector3(0, 2.5f, 0),
            Direction = Vector3.Up,
            Spread = 0.5f,
            Speed = 0.5f,
            SpeedRandomness = 0.1f,
            RotationSpeedRandomness = 1f,
            WorldAcceleration = new Vector3(-0.2f, 0.05f, 0),
            Size = new Vector2Curve(new Vector2(2, 0.25f), new Vector2(8, 6)),
            SizeRandomness = new Vector2(0.5f, 0.25f),
            Color = new ColorCurve(
                new Color(35, 40, 40, 0),
                new ColorCurve.Key(0.2f, new Color(35, 40, 40, 30)),
                new ColorCurve.Key(0.5f, new Color(35, 40, 40, 60)),
                new Color(35, 40, 40, 0)
            ),
            ColorRandomness = new Color(2, 2, 2, 0),
            EdgeHardness = 0.4f,
            Lifetime = 8,
            LifetimeRandomness = 1,
            EmissionRate = 1,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        };
        // The incandescent campfire is particles only (Vfx/CampfireDefinitions.cs).
        BeginInstance();
        foreach (var emitter in CampfireDefinitions.Pyro(PyroCampfirePosition))
            AddEmitter(in emitter);

        // Each fire's light on its logs and the ground: a warm, slowly flickering point light in the flame.
        var campfireLight = new EffectLightDefinition
        {
            Color = new Vector3(1.0f, 0.4f, 0.12f) * 1.2f,
            Radius = 7f,
            Flicker = 0.25f,
            FlickerFrequency = 5f,
        };
        _toonCampfireLight = new EffectLight(campfireLight, seed: 3f);
        _toonCampfireLight.Start(ToonCampfirePosition + new Vector3(0f, 0.9f, 0f));
        _pyroCampfireLight = new EffectLight(campfireLight, seed: 7f);
        _pyroCampfireLight.Start(PyroCampfirePosition + new Vector3(0f, 0.9f, 0f));

        // Spell effects are data (Spells/SpellDefinitions.cs); each instance registers its emitters here.
        BeginInstance();
        _toonFireball = new ProjectileEffect(SpellDefinitions.Fireball(), this, _quad);
        BeginInstance();
        _pyroFireball = new ProjectileEffect(SpellDefinitions.FireballPyro(), this, _quad);
        BeginInstance();
        _geyser = new BurstEffect(WaterDefinitions.WaterGeyser(), this);
        BeginInstance();
        _blink = new BurstEffect(ArcaneDefinitions.ArcaneBlink(), this);
        BeginInstance();
        _earthSlam = new BurstEffect(EarthDefinitions.EarthSlam(), this);
        BeginInstance();
        _frostNova = new BurstEffect(FrostDefinitions.FrostNova(), this);
        BeginInstance();
        _magicMissile = new VolleyEffect(MagicMissileDefinitions.MagicMissile(), this, _quad);
        BeginInstance();
        _chainLightning = new ChainLightningEffect(LightningDefinitions.ChainLightning(), this);
        _cycleTime = -FirstCycleDelay;

        UpdateCamera();
    }

    protected override void LoadContent()
    {
        _cameraProjection = Matrix.CreatePerspectiveFieldOfView(
            FieldOfView,
            GraphicsDevice.Viewport.AspectRatio,
            NearPlane,
            FarPlane
        );

        _grid.Initialize(GraphicsDevice);
        Lighting.ApplyFog(_grid.Effect!);
        _quad.Initialize(GraphicsDevice);
        _ground.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/Ground"));
        _post.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));

        _particleEffect = Content.Load<Effect>("Effects/Particle");
        _particleVertexBuffer = new VertexBuffer(
            GraphicsDevice,
            typeof(ParticleVertex),
            _particles.Length,
            BufferUsage.WriteOnly
        );
        _particleVertexBuffers =
        [
            new VertexBufferBinding(),
            new VertexBufferBinding(_particleVertexBuffer, 0, 1)
        ];

        for (int i = 0; i < _nextEmitterId; ++i)
        {
            if (_particleEmitters[i].TextureAsset is { } texture)
                _emitterTextures[i] = Content.Load<Texture2D>(texture);
        }
        LoadMeshParticles();
        LoadRibbons();
        _decalAtlas.Build(GraphicsDevice, Content.Load<Texture2D>);
        _decals.Initialize(_decalAtlas);

        var fireEffect2 = new FireEffect2(Content);
        _campfire.Initialize(Content, fireEffect2);
        _toonFireball.Initialize(Content, fireEffect2);
        _pyroFireball.Initialize(Content, fireEffect2);
        _magicMissile.Initialize(Content, fireEffect2);
        // Lit like the ground: the scene light plus the effects' point lights (the campfire's own flame).
        _campfireLogs = new LitModel(Content.Load<Model>("Models/campfire_logs"), Content.Load<Effect>("Effects/LitModel"));
        _campfireLogs.Initialize();
        _targetMarkers.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/LitModel"), MagicMissileTargets[0].Y);

        Prewarm();
    }

    protected override void UnloadContent()
    {
        _grid.Dispose();
        _ground.Dispose();
        _post.Dispose();
        UnloadMeshParticles();
        UnloadRibbons();
        _targetMarkers.Dispose();
        _decalAtlas.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))
            Exit();
        if (keyboardState.IsKeyDown(Keys.C) && !_prevKeyboardState.IsKeyDown(Keys.C))
            NextCamera();
        _prevKeyboardState = keyboardState;

        var deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

        var previousCycleTime = _cycleTime;
        _cycleTime += deltaTime;
        if (Reached(previousCycleTime, _cycleTime, FireballLaunchTime))
        {
            _toonFireball.Launch(ToonFireballStart, ToonFireballTarget);
            _pyroFireball.Launch(PyroFireballStart, PyroFireballTarget);
        }
        if (Reached(previousCycleTime, _cycleTime, GeyserTriggerTime))
            _geyser.Trigger(GeyserPosition, Vector3.Forward, Vector3.Zero);
        if (Reached(previousCycleTime, _cycleTime, BlinkTriggerTime))
            _blink.Trigger(BlinkPosition, Vector3.Forward, Vector3.Zero);
        if (Reached(previousCycleTime, _cycleTime, EarthSlamTriggerTime))
            _earthSlam.Trigger(EarthSlamPosition, Vector3.Forward, Vector3.Zero);
        if (Reached(previousCycleTime, _cycleTime, FrostNovaTriggerTime))
            _frostNova.Trigger(FrostNovaPosition, Vector3.Forward, Vector3.Zero);
        if (Reached(previousCycleTime, _cycleTime, MagicMissileFireTime))
            _magicMissile.Fire(MagicMissileStart, MagicMissileTargets, _magicMissileSeed++);
        if (Reached(previousCycleTime, _cycleTime, ChainLightningFireTime))
            _chainLightning.Fire(ChainLightningStart, ChainLightningTargets, _chainLightningSeed++);
        if (_cycleTime >= CycleLength)
            _cycleTime -= CycleLength;
        _toonFireball.Update(deltaTime);
        _pyroFireball.Update(deltaTime);
        _geyser.Update(deltaTime);
        _blink.Update(deltaTime);
        _earthSlam.Update(deltaTime);
        _frostNova.Update(deltaTime);
        _magicMissile.Update(deltaTime);
        _chainLightning.Update(deltaTime);

        UpdateParticleEmitters(deltaTime);
        UpdateParticles(deltaTime);
        _campfire.Update(deltaTime);
        _toonCampfireLight.Update(deltaTime);
        _pyroCampfireLight.Update(deltaTime);

        _lights.Clear();
        _toonCampfireLight.AddTo(_lights);
        _pyroCampfireLight.AddTo(_lights);
        _toonFireball.AddLights(_lights);
        _pyroFireball.AddLights(_lights);
        _magicMissile.AddLights(_lights);
        _chainLightning.AddLights(_lights);
        _decals.Clear();
        _earthSlam.AddDecals(_decals);
        _frostNova.AddDecals(_decals);
        _toonFireball.AddDecals(_decals);
        _pyroFireball.AddDecals(_decals);
        UpdateCamera();

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        DrawScene();
        base.Draw(gameTime);
    }

    /// <summary>One frame of the scene into the back buffer, through the HDR target and post-processing.</summary>
    private void DrawScene()
    {
        var pp = GraphicsDevice.PresentationParameters;
        _post.BeginScene(pp.BackBufferWidth, pp.BackBufferHeight, Lighting.Background);   // opaque: colour + scene depth
        _ground.Draw(GraphicsDevice, in Lighting, _lights, _decals, _cameraPosition, _cameraView * _cameraProjection);

        // A reference overlay painted on the ground, not scene geometry: drawn right after it with no depth
        // test (at the ground's own depth it would z-fight), and everything after draws over it. It leaves
        // the scene depth alone (the ground's stands).
        _post.BeginTranslucent();
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;
        _grid.Draw(_cameraView, _cameraProjection);
        _post.BeginOpaque();

        // Opaque scene geometry before any translucent particles (every engine's opaque-then-transparent
        // order): particles depth-test but don't write depth, so opaque drawn after them would paint
        // over particles in front of it.
        DrawLogs();
        DrawOpaqueMeshParticles();
        _post.BeginTranslucent();   // the scene depth is complete: translucent effects read it
        DrawParticles();
        DrawFire();
        DrawDistortion();
        _post.EndScene(null);
    }

    /// <summary>Whether the cycle clock passed <paramref name="at"/> this frame, including across the wrap.</summary>
    private static bool Reached(float previous, float now, float at) =>
        (previous < at && now >= at) || (now >= CycleLength && at < now - CycleLength);

    private void UpdateParticleEmitters(float deltaTime)
    {
        for (short emitterIndex = 0; emitterIndex < _nextEmitterId; ++emitterIndex)
        {
            ref var emitter = ref _particleEmitters[emitterIndex];
            if (!emitter.IsActive)
                continue;

            if (!emitter.IsPositionDriven)
                emitter.Position += emitter.Velocity * deltaTime;

            var restarted = emitter.Restarted;
            emitter.Restarted = false;
            if (emitter.Ribbon is not null)
            {
                UpdateRibbonEmitter(ref emitter, emitterIndex, deltaTime, restarted);   // laid by distance, not rate
                continue;
            }

            var from = emitter.HasLastPosition ? emitter.LastPosition : emitter.Position;
            var to = emitter.Position;
            emitter.AccumulatedEmissionTime += deltaTime;
            while (emitter.AccumulatedEmissionTime >= emitter.EmissionFrequency)
            {
                // Time between this spawn and the end of the frame. Spread spawns along the path
                // travelled this frame so fast emitters leave a continuous trail instead of clumps.
                var remaining = emitter.AccumulatedEmissionTime - emitter.EmissionFrequency;
                var f = deltaTime > 0 ? Math.Clamp(1f - remaining / deltaTime, 0f, 1f) : 1f;
                SpawnBillboardParticle(in emitter, emitterIndex, Vector3.Lerp(from, to, f), deltaTime - remaining);
                emitter.AccumulatedEmissionTime -= emitter.EmissionFrequency;
            }
            emitter.LastPosition = emitter.Position;
            emitter.HasLastPosition = true;
        }
    }

    private void SpawnBillboardParticle(in ParticleEmitter emitter, short emitterId)
        => SpawnBillboardParticle(in emitter, emitterId, emitter.Position, 0f);

    /// <param name="spawnPosition">Where the particle is born.</param>
    /// <param name="elapsedBeforeSpawn">
    /// Time within the current frame that had already passed when the particle was born. The
    /// particle starts at Age = -elapsedBeforeSpawn, so the upcoming UpdateParticles call only
    /// simulates the part of the frame it actually existed for.
    /// </param>
    private void SpawnBillboardParticle(in ParticleEmitter emitter, short emitterId, Vector3 spawnPosition, float elapsedBeforeSpawn)
    {
        if (_activeParticleCount >= _particles.Length)
        {
            return;
        }

        _particles[_activeParticleCount] = CreateParticle(in emitter, emitterId, spawnPosition, elapsedBeforeSpawn, ref _emitterRandom[emitterId]);
        ++_activeParticleCount;
    }

    /// <summary>A new particle from the emitter's spawn settings, drawing its randomness from <paramref name="rng"/>.</summary>
    private static Particle CreateParticle(in ParticleEmitter emitter, short emitterId, Vector3 spawnPosition, float elapsedBeforeSpawn, ref XorShiftRandom rng)
    {
        // Construct direction from emitter direction and spread.
        // Rotate Vector3.Forward by theta yaw and then phi roll.
        var theta = (rng.NextSingle() - 0.5f) * emitter.Spread;
        if (emitter.EmitFromConeEdge)
            theta = 0.5f * emitter.Spread;
        var phi = rng.NextSingle() * MathHelper.TwoPi;
        var cosTheta = MathF.Cos(theta);
        var sinTheta = MathF.Sin(theta);
        var cosPhi = MathF.Cos(phi);
        var sinPhi = MathF.Sin(phi);
        var direction = Vector3.TransformNormal(
            new Vector3(
                -sinTheta * sinPhi,
                -sinTheta * cosPhi,
                -cosTheta
            ),
            emitter.World
        );

        var speedRandomFactor = emitter.SpeedRandomness * (rng.NextSingle() - 0.5f);
        var inheritedVelocity = emitter.Velocity * emitter.VelocityInheritanceFactor;
        var rotationRandomFactor = emitter.RotationRandomness * (rng.NextSingle() - 0.5f);
        var rotationSpeedRandomFactor = emitter.RotationSpeedRandomness * (rng.NextSingle() - 0.5f);
        var sizeRandomFactor = emitter.SizeRandomness * (rng.NextSingle() - 0.5f);
        var colorStart = emitter.Color.Evaluate(0);
        var colorRandomFactorR = (short)rng.Next(-emitter.ColorRandomness.R, emitter.ColorRandomness.R);
        var colorRandomFactorG = (short)rng.Next(-emitter.ColorRandomness.G, emitter.ColorRandomness.G);
        var colorRandomFactorB = (short)rng.Next(-emitter.ColorRandomness.B, emitter.ColorRandomness.B);
        var colorRandomFactorA = (short)rng.Next(-emitter.ColorRandomness.A, emitter.ColorRandomness.A);
        var lifetimeRandomFactor = emitter.LifetimeRandomness * (rng.NextSingle() - 0.5f);
        var speed = emitter.Speed.Evaluate(0) + speedRandomFactor;
        // Only draw from the RNG when used, so other emitters keep their exact random sequence.
        var sizeScale = emitter.SizeScaleRandomness > 0f ? 1f + emitter.SizeScaleRandomness * (rng.NextSingle() - 0.5f) : 1f;

        var shapeOffset = direction;
        if (emitter.ShapeRing)
        {
            // On the ring at the emission azimuth, so placement and aim are independent (and a
            // zero-spread emitter still fills the ring). The sign keeps a tilted direction leaning
            // away from the centre.
            var outward = MathF.Sign(sinTheta) >= 0 ? 1f : -1f;
            shapeOffset = Vector3.Normalize(Vector3.TransformNormal(new Vector3(-sinPhi * outward, -cosPhi * outward, 0f), emitter.World));
        }

        return new Particle
        {
            EmitterId = emitterId,
            Position = spawnPosition + shapeOffset * emitter.ShapeRadius,
            Direction = direction,
            Speed = speed,
            SpeedRandomFactor = speedRandomFactor,
            InheritedVelocity = inheritedVelocity,
            Rotation = emitter.Rotation + rotationRandomFactor,
            RotationSpeed = emitter.RotationSpeed + rotationSpeedRandomFactor,
            Size = emitter.Size.Evaluate(0) * sizeScale + sizeRandomFactor,
            SizeRandomFactor = sizeRandomFactor,
            SizeScale = sizeScale,
            Color = new Color(
                colorStart.R + colorRandomFactorR,
                colorStart.G + colorRandomFactorG,
                colorStart.B + colorRandomFactorB,
                colorStart.A + colorRandomFactorA
            ),
            ColorRandomFactorR = colorRandomFactorR,
            ColorRandomFactorG = colorRandomFactorG,
            ColorRandomFactorB = colorRandomFactorB,
            ColorRandomFactorA = colorRandomFactorA,
            Lifetime = emitter.Lifetime + lifetimeRandomFactor,
            // Interpolated spawning: born part-way through this frame, so the upcoming update only
            // simulates the remainder (a partial first step; cf. Niagara "Interpolated Spawning").
            Age = -elapsedBeforeSpawn,
            Seed = rng.NextSingle() * 100f,
            Orientation = direction,
        };
    }

    private void UpdateParticles(float deltaTime)
    {
        _simulationTime += deltaTime;
        for (int particleIndex = 0; particleIndex < _activeParticleCount; ++particleIndex)
        {
            if (!StepParticle(ref _particles[particleIndex], deltaTime))
            {
                // Remove the particle by swapping it with the last active particle and reducing the count.
                --_activeParticleCount;
                _particles[particleIndex] = _particles[_activeParticleCount];
                // Stay on the same index to check the swapped particle.
                --particleIndex;
            }
        }
        UpdateRibbons(deltaTime);
    }

    /// <summary>Ages a particle by one step and, while it lives, moves it and evaluates its curves.</summary>
    /// <returns>False once the particle has outlived its lifetime.</returns>
    private bool StepParticle(ref Particle particle, float deltaTime)
    {
        particle.Age += deltaTime;
        if (particle.Age >= particle.Lifetime)
            return false;
        // Particles born mid-frame only existed for part of it (Age < deltaTime after the add).
        var stepTime = MathF.Max(0f, MathF.Min(deltaTime, particle.Age));
        ref var emitter = ref _particleEmitters[particle.EmitterId];
        var normalizedAge = particle.Age / particle.Lifetime;

        if (!particle.Resting)
            IntegrateParticle(ref particle, in emitter, normalizedAge, stepTime);

        particle.Size = emitter.Size.Evaluate(normalizedAge) * particle.SizeScale + particle.SizeRandomFactor;
        var color = emitter.Color.Evaluate(normalizedAge);
        particle.Color = new Color(
            color.R + particle.ColorRandomFactorR,
            color.G + particle.ColorRandomFactorG,
            color.B + particle.ColorRandomFactorB,
            color.A + particle.ColorRandomFactorA
        );

        particle.DistanceSquared = (particle.Position - _cameraPosition).LengthSquared();
        return true;
    }

    private void IntegrateParticle(ref Particle particle, in ParticleEmitter emitter, float normalizedAge, float stepTime)
    {
        particle.Speed = emitter.Speed.Evaluate(normalizedAge) + particle.SpeedRandomFactor;
        if (emitter.Drag > 0f)
            particle.InheritedVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        if (emitter.TurbulenceStrength > 0f)
        {
            var samplePoint = particle.Position * emitter.TurbulenceFrequency
                            + new Vector3(0f, emitter.TurbulenceScrollSpeed * emitter.TurbulenceFrequency * _simulationTime, 0f);
            particle.TurbulenceVelocity += Noise.Field(samplePoint) * (emitter.TurbulenceStrength * stepTime);
            if (emitter.Drag > 0f)
                particle.TurbulenceVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        }
        var velocity = particle.Bounced
            ? particle.BounceVelocity + particle.TurbulenceVelocity
            : particle.Direction * particle.Speed + particle.InheritedVelocity + particle.TurbulenceVelocity;
        if (emitter.RadialPull != 0f)
        {
            // Proportional to the offset from the emitter axis, so it fades to nothing on the axis.
            var axis = emitter.Direction;
            var offset = particle.Position - emitter.Position;
            velocity += (offset - Vector3.Dot(offset, axis) * axis) * emitter.RadialPull;
        }
        if (emitter.WorldAcceleration != Vector3.Zero)
        {
            velocity += emitter.WorldAcceleration * (particle.Bounced ? particle.Age - particle.BounceAge : particle.Age);
            Vector3.Normalize(ref velocity, out particle.Orientation);
            if (emitter.AlignmentBias > 0f)
                particle.Orientation = Vector3.Normalize(Vector3.Lerp(particle.Orientation, emitter.Direction, emitter.AlignmentBias));
        }

        particle.Position += velocity * stepTime;
        particle.Rotation += particle.RotationSpeed * stepTime;

        if (emitter.GroundCollision && velocity.Y < 0f)
        {
            var rest = emitter.GroundHeight + particle.Size.Y * 0.35f;
            if (particle.Position.Y < rest)
            {
                particle.Position.Y = rest;
                var rebound = -velocity.Y * emitter.Bounce;
                if (rebound > ParticleEmitter.BounceRestSpeed)
                {
                    // Restart ballistic flight from the contact: reflected, dampened velocity, with
                    // gravity counted from this moment.
                    var keep = 1f - emitter.BounceDampen;
                    particle.BounceVelocity = new Vector3(velocity.X * keep, rebound, velocity.Z * keep);
                    particle.BounceAge = particle.Age;
                    particle.Bounced = true;
                    particle.RotationSpeed *= keep;
                }
                else
                {
                    particle.Resting = true;
                    particle.Age += emitter.CollisionLifetimeLoss * particle.Lifetime;
                }
            }
        }
    }

    /// <summary>
    /// After the scene: if any distortion particles are alive, draws them into the post-process
    /// distortion buffer (they are not drawn in the scene pass).
    /// </summary>
    private void DrawDistortion()
    {
        for (int i = 0; i < _activeParticleCount; ++i)
        {
            if (_particleEmitters[_particles[i].EmitterId].Distortion == 0f)
                continue;
            _post.BeginDistortion();
            DrawParticles(distortionPass: true);
            return;
        }
    }

    private static readonly string[] ParticleTechniqueNames =
        ["CameraFacing", "CameraFacingAxisLocked", "ViewAligned", "ViewAlignedAxisLocked", "WorldAligned"];
    private readonly EffectTechnique?[] _particleTechniques = new EffectTechnique?[ParticleTechniqueNames.Length * 2];

    /// <summary>The particle technique for an orientation mode; distortion emitters use the _Distortion permutation.</summary>
    private EffectTechnique ParticleTechnique(ParticleOrientationMode mode, bool distortion)
    {
        var index = (int)mode < ParticleTechniqueNames.Length ? (int)mode : 0;
        var slot = index * 2 + (distortion ? 1 : 0);
        return _particleTechniques[slot] ??= _particleEffect!.Techniques[
            "ParticleEffect_" + ParticleTechniqueNames[index] + (distortion ? "_Distortion" : "")];
    }

    /// <param name="distortionPass">
    /// False: the scene pass, every emitter except distortion ones. True: only distortion emitters,
    /// drawn as screen-space UV offsets with additive blending into the bound distortion buffer.
    /// </param>
    private void DrawParticles(bool distortionPass = false)
    {
        if (_particleEffect == null || _particleVertexBuffer == null || _particleVertexBuffers == null)
        {
            return;
        }

        GraphicsDevice.BlendState = distortionPass ? PostProcessStack.DistortionBlend : BlendState.AlphaBlend;
        // Translucent particles test depth but don't write it (Unity particle shaders' ZTest on / ZWrite
        // off, Unreal translucency), so opaque geometry in front hides them.
        GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;

        _particleEffect.Parameters["CameraPosition"].SetValue(_cameraPosition);
        _particleEffect.Parameters["CameraForward"].SetValue(_cameraView.Forward);
        _particleEffect.Parameters["ViewProj"].SetValue(_cameraView * _cameraProjection);
        _particleEffect.Parameters["SceneDepth"]?.SetValue(_post.SceneDepth);
        _particleEffect.Parameters["SceneTexel"]?.SetValue(new Vector2(1f / _post.SceneDepth.Width, 1f / _post.SceneDepth.Height));
        Lighting.Apply(_particleEffect);
        _lights.Apply(_particleEffect);

        if (!distortionPass)   // the scene pass already sorted them this frame; additive offsets need no order
            Array.Sort(_particles, 0, _activeParticleCount);

        // Emitter draw order: effects back to front, and within an effect by SortOrder (see DrawsBefore).
        // Insertion sort over the registered emitters (a few dozen), no allocations.
        UpdateInstanceDistances();
        for (short i = 0; i < _emitterDrawOrder.Length; ++i)
            _emitterDrawOrder[i] = i;
        for (int i = 1; i < _nextEmitterId; ++i)
        {
            var current = _emitterDrawOrder[i];
            int j = i - 1;
            while (j >= 0 && DrawsBefore(current, _emitterDrawOrder[j]))
            {
                _emitterDrawOrder[j + 1] = _emitterDrawOrder[j];
                --j;
            }
            _emitterDrawOrder[j + 1] = current;
        }

        // TODO: batch particles by billboard mode and render them in shared batches instead of one draw call per emitter.
        for (int orderIndex = 0; orderIndex < _emitterDrawOrder.Length; ++orderIndex)
        {
            var emitterIndex = _emitterDrawOrder[orderIndex];
            ref var emitter = ref _particleEmitters[emitterIndex];
            if (!emitter.IsActive || (emitter.Distortion != 0f) != distortionPass)
                continue;
            if (emitter.Ribbon is not null)
            {
                if (!distortionPass && HasRibbonPoints(emitterIndex))
                    DrawRibbons(emitterIndex, in emitter);
                continue;
            }
            if (_emitterMeshes[emitterIndex] is { } meshSet)
            {
                // Opaque meshes were drawn with the opaque geometry; translucent ones take their turn here.
                if (!distortionPass && !IsOpaqueMesh(emitterIndex))
                {
                    DrawMeshParticles(emitterIndex, in emitter, meshSet);
                    GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
                }
                continue;
            }

            int emitterParticleCount = 0;
            for (int particleIndex = 0; particleIndex < _activeParticleCount; ++particleIndex)
            {
                if (_particles[particleIndex].EmitterId != emitterIndex)
                    continue;

                ref var particle = ref _particles[particleIndex];
                _particleVertices[emitterParticleCount] = new ParticleVertex
                {
                    Position = particle.Position,
                    Orientation = particle.Orientation,
                    Rotation = particle.Rotation,
                    Size = particle.Size,
                    Color = particle.Color,
                    EdgeHardness = emitter.EdgeHardness,
                    Erosion = new Vector4(
                        emitter.Erosion.Evaluate(MathF.Min(particle.Age / particle.Lifetime, 1f)),
                        particle.Seed,
                        emitter.NoiseStrength,
                        emitter.NoiseScale),
                    Heat = emitter.HeatBands || emitter.Incandescence > 0f ? emitter.Heat.Evaluate(MathF.Min(particle.Age / particle.Lifetime, 1f)) : 0f,
                };

                _particleSortKeys[emitterParticleCount] = particle.Age / particle.Lifetime;
                ++emitterParticleCount;
            }

            if (emitterParticleCount == 0)
                continue;

            // Single-layer emitters: the first particle drawn at a pixel claims it, so draw the
            // youngest (most opaque) first. Old, faded puffs then only show where nothing newer is.
            if (emitter.SingleLayer)
                Array.Sort(_particleSortKeys, _particleVertices, 0, emitterParticleCount);

            _particleEffect.CurrentTechnique = ParticleTechnique(emitter.OrientationMode, distortionPass);
            if (distortionPass)
                _particleEffect.Parameters["Distortion"].SetValue(emitter.Distortion);
            _particleVertexBuffer.SetData(0, _particleVertices, 0, emitterParticleCount, ParticleVertex.VertexDeclaration.VertexStride);
            var shapeTexture = ApplyEmitterParameters(emitterIndex, in emitter);
            // World-aligned sprites lie on the ground (cracks, rings): bias them toward the camera so they
            // don't z-fight with it.
            var onGround = emitter.OrientationMode == ParticleOrientationMode.WorldAligned;
            if (onGround)
                GraphicsDevice.RasterizerState = GroundSpriteRasterizer;
            _quad.DrawInstanced(_particleEffect, _particleVertexBuffers, emitterParticleCount);
            if (onGround)
                GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            ResetEmitterParameters(emitterIndex, in emitter, shapeTexture);
        }
    }

    /// <summary>
    /// Sets the particle shader's per-emitter parameters and render state (shared by sprites and ribbons).
    /// </summary>
    /// <returns>Whether the emitter's shape texture is bound.</returns>
    private bool ApplyEmitterParameters(short emitterIndex, in ParticleEmitter emitter)
    {
        var effect = _particleEffect!;
        effect.Parameters["Emissive"].SetValue(emitter.Emissive);
        effect.Parameters["EmissiveOpacity"].SetValue(emitter.EmissiveOpacity);
        var shapeTexture = _emitterTextures[emitterIndex];
        if (shapeTexture is not null)
        {
            // Through the effect parameter: EffectPass.Apply rebinds the effect's textures from it.
            effect.Parameters["ShapeTexture"].SetValue(shapeTexture);
            effect.Parameters["UseShapeTexture"].SetValue(1f);
            effect.Parameters["TextureVariants"].SetValue((float)Math.Max(emitter.TextureVariants, 1));
            GraphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
        }
        if (emitter.Lit)
        {
            effect.Parameters["Lit"].SetValue(1f);
            effect.Parameters["MaskBump"].SetValue(emitter.MaskBump);
            var volume = emitter.VolumeNormalShape != VolumeNormalShape.None;
            effect.Parameters["VolumeNormal"].SetValue(volume ? new Vector4(emitter.Position, emitter.VolumeNormalRadius) : Vector4.Zero);
            effect.Parameters["VolumeNormalParams"].SetValue(new Vector2(emitter.VolumeNormalAmount, emitter.VolumeNormalShape == VolumeNormalShape.Cylinder ? 1f : 0f));
            effect.Parameters["Specular"].SetValue(new Vector2(emitter.Specular, MathF.Pow(2f, 2f + 8f * emitter.Smoothness)));
            effect.Parameters["Transmission"].SetValue(new Vector2(emitter.Transmission, emitter.TransmissionAmbient));
            effect.Parameters["Reflectivity"].SetValue(emitter.Reflectivity);
        }
        effect.Parameters["SoftDistance"].SetValue(emitter.SoftDistance);
        if (emitter.HeatBands || emitter.Incandescence > 0f)
        {
            effect.Parameters["HeatBands"].SetValue(emitter.HeatBands ? 1f : 0f);
            effect.Parameters["Incandescence"].SetValue(emitter.Incandescence);
            effect.Parameters["Palette0"].SetValue(emitter.HeatPalette.Outer.ToVector4());
            effect.Parameters["Palette1"].SetValue(emitter.HeatPalette.Mid.ToVector4());
            effect.Parameters["Palette2"].SetValue(emitter.HeatPalette.Inner.ToVector4());
            effect.Parameters["Palette3"].SetValue(emitter.HeatPalette.Core.ToVector4());
        }
        if (emitter.SingleLayer)
        {
            // First particle to cover a pixel wins; later ones are rejected by the stencil
            // (stencil "no double blending", as for overlapping translucent planar shadows).
            GraphicsDevice.DepthStencilState = GetSingleLayerStencil(emitterIndex);
            effect.Parameters["AlphaClip"].SetValue(0.5f);
        }
        return shapeTexture is not null;
    }

    /// <summary>Puts back what <see cref="ApplyEmitterParameters"/> changed, ready for the next emitter.</summary>
    private void ResetEmitterParameters(short emitterIndex, in ParticleEmitter emitter, bool shapeTexture)
    {
        var effect = _particleEffect!;
        if (emitter.HeatBands || emitter.Incandescence > 0f)
        {
            effect.Parameters["HeatBands"].SetValue(0f);
            effect.Parameters["Incandescence"].SetValue(0f);
        }
        if (emitter.Lit)
            effect.Parameters["Lit"].SetValue(0f);
        if (shapeTexture)
            effect.Parameters["UseShapeTexture"].SetValue(0f);
        if (emitter.SingleLayer)
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            effect.Parameters["AlphaClip"].SetValue(0f);
        }
    }

    /// <summary>
    /// Sprites lying on the ground: coplanar with it, so their depth ties with the ground's and each pixel
    /// flips between the two (z-fighting stripes, worst at grazing angles). A depth bias, constant plus
    /// slope-scaled for grazing angles, pulls them in front; the polygon offset of Unity's decal shaders
    /// (Offset -1, -1) and of Unreal's mesh decals.
    /// </summary>
    private static readonly RasterizerState GroundSpriteRasterizer = new()
    {
        CullMode = CullMode.CullCounterClockwiseFace,
        DepthBias = -0.00002f,
        SlopeScaleDepthBias = -1f,
    };

    // One state per emitter (each with its own stencil value) so single-layer emitters only reject
    // their own overlaps and still layer normally over each other. Created once, on first use.
    private readonly DepthStencilState?[] _singleLayerStencils = new DepthStencilState?[255];

    private DepthStencilState GetSingleLayerStencil(int emitterIndex)
    {
        var slot = emitterIndex % 255;
        return _singleLayerStencils[slot] ??= new DepthStencilState
        {
            DepthBufferEnable = true,                   // hidden by opaque geometry in front, like other particles
            DepthBufferWriteEnable = false,
            StencilEnable = true,
            StencilFunction = CompareFunction.NotEqual, // pixel not yet claimed by this emitter
            StencilPass = StencilOperation.Replace,     // claim it
            StencilFail = StencilOperation.Keep,
            StencilDepthBufferFail = StencilOperation.Keep, // an occluded pixel isn't claimed
            StencilMask = 0xFF,
            StencilWriteMask = 0xFF,
            ReferenceStencil = slot + 1,                // 1..255; 0 is the cleared value
        };
    }

    /// <summary>
    /// Each effect instance's squared distance from the camera: to the centre of its particles' bounds,
    /// ribbons included (0 if it has none).
    /// </summary>
    private void UpdateInstanceDistances()
    {
        for (int i = 0; i < _instanceCount; ++i)
        {
            _instanceMin[i] = new Vector3(float.MaxValue);
            _instanceMax[i] = new Vector3(float.MinValue);
        }
        for (int i = 0; i < _activeParticleCount; ++i)
        {
            ref readonly var particle = ref _particles[i];
            var instance = _emitterInstance[particle.EmitterId];
            _instanceMin[instance] = Vector3.Min(_instanceMin[instance], particle.Position);
            _instanceMax[instance] = Vector3.Max(_instanceMax[instance], particle.Position);
        }
        // Ribbons keep their points apart from the pool: each live strip's ends.
        for (short id = 0; id < _nextEmitterId; ++id)
        {
            ref readonly var emitter = ref _particleEmitters[id];
            if (emitter.Ribbon is not { } ribbon || !emitter.IsActive)
                continue;
            var instance = _emitterInstance[id];
            for (int i = 0; i < ribbon.Strips; ++i)
            {
                var strip = _emitterFirstStrip[id] + i;
                var count = _stripCount[strip];
                if (count == 0)
                    continue;
                var oldest = _ribbonPoints[_stripStart[strip] + _stripTail[strip]].Position;
                var newest = _ribbonPoints[_stripStart[strip] + (_stripTail[strip] + count - 1) % _stripCapacity[strip]].Position;
                _instanceMin[instance] = Vector3.Min(_instanceMin[instance], Vector3.Min(oldest, newest));
                _instanceMax[instance] = Vector3.Max(_instanceMax[instance], Vector3.Max(oldest, newest));
            }
        }
        for (int i = 0; i < _instanceCount; ++i)
        {
            _instanceDistance[i] = _instanceMin[i].X <= _instanceMax[i].X
                ? Vector3.DistanceSquared((_instanceMin[i] + _instanceMax[i]) * 0.5f, _cameraPosition)
                : 0f;
        }
    }

    /// <summary>
    /// Whether emitter <paramref name="a"/> draws before <paramref name="b"/>: translucency blends in the
    /// order it draws, so effect instances go back to front (by the centre of their particles' bounds),
    /// and an effect's emitters in their SortOrder, then registration. Cf. Unity's transparent renderers
    /// sorted by distance, Unreal's translucent primitives by their bounds, and Niagara's Sort Order Hint
    /// within a system.
    /// </summary>
    private bool DrawsBefore(short a, short b)
    {
        var distanceA = _instanceDistance[_emitterInstance[a]];
        var distanceB = _instanceDistance[_emitterInstance[b]];
        if (distanceA != distanceB)
            return distanceA > distanceB;
        var orderA = _particleEmitters[a].SortOrder;
        var orderB = _particleEmitters[b].SortOrder;
        if (orderA != orderB)
            return orderA < orderB;
        return a < b;
    }

    /// <summary>Starts a new effect instance: the emitters registered from now on draw together, in its place.</summary>
    private void BeginInstance() => _currentInstance = _instanceCount++;

    // ---------------------------------------------------------------- IParticleHost

    public short AddEmitter(in ParticleEmitter emitter)
    {
        if (_nextEmitterId >= MaxEmitters)
            throw new InvalidOperationException($"Out of emitter slots ({MaxEmitters}); raise {nameof(MaxEmitters)}.");
        var id = _nextEmitterId++;
        _particleEmitters[id] = emitter;
        _emitterInstance[id] = _currentInstance;
        _emitterRandom[id] = EmitterRandom(id);
        if (emitter.Ribbon is { } ribbon)
            ReserveRibbon(id, ribbon);
        return id;
    }

    public ref ParticleEmitter Emitter(short id) => ref _particleEmitters[id];

    /// <summary>The start of emitter <paramref name="id"/>'s random sequence: the same every run.</summary>
    private static XorShiftRandom EmitterRandom(short id) => new(unchecked(ParticleSeed * 65599 + id));

    public int DecalMask(string asset) => _decalAtlas.Slot(asset);

    public void Burst(short emitterIndex, int count, Vector3 position, Vector3 direction, Vector3 velocity)
    {
        ref var emitter = ref _particleEmitters[emitterIndex];
        if (emitter.Ribbon is not null)
            throw new NotSupportedException("Ribbon emitters are fed by moving them while they emit, or laid whole with BurstStrip.");
        emitter.Position = position;
        emitter.Direction = direction;
        emitter.Velocity = velocity;
        for (int i = 0; i < count; ++i)
            SpawnBillboardParticle(in emitter, emitterIndex);
    }

    /// <summary>The campfires' log model: opaque, so drawn before the particles.</summary>
    private void DrawLogs()
    {
        var viewProjection = _cameraView * _cameraProjection;
        _campfireLogs?.Draw(LogsWorld(ToonCampfirePosition), in Lighting, _lights, _decals, _cameraPosition, viewProjection);
        _campfireLogs?.Draw(LogsWorld(PyroCampfirePosition), in Lighting, _lights, _decals, _cameraPosition, viewProjection);
        _targetMarkers.Draw(in Lighting, _lights, _decals, _cameraPosition, viewProjection);
    }

    private static Matrix LogsWorld(Vector3 position) =>
        Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(position);

    /// <summary>The flame-shader effects: the toon campfire's flame and the toon fireball's head.</summary>
    private void DrawFire()
    {
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        _campfire.Draw(_cameraPosition, _cameraView, _cameraProjection);
        _toonFireball.Draw(_cameraPosition, _cameraView, _cameraProjection);
        _pyroFireball.Draw(_cameraPosition, _cameraView, _cameraProjection);
    }
}

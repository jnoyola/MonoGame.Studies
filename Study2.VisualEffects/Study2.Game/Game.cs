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

    // The reference grid, sized to what it frames as Study 1's is: a unit grid just larger than the
    // showcase, framed symmetrically: across, centred under the overview camera; front to back, its
    // near edge (z -12) as far below the front row on screen as its far edge (z 21) is above the back
    // row. For the crowd, seen from much further away (where a unit grid is finer than a pixel), lines
    // as far apart as the crowd's places, one line between each two.
    private readonly Grid _showcaseGrid = new(64, 33) { WorldMatrix = Matrix.CreateTranslation(-16f, 0f, 4.5f) };
    private readonly Grid _crowdGrid = new(CrowdColumns + 2, CrowdRows + 2) { WorldMatrix = Matrix.CreateScale(CrowdSpacing) };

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

    private readonly GroundPlane _ground = new(200f);
    private readonly PostProcessStack _post = new();
    private readonly PointLightList _lights = new();   // this frame's lights cast by effects
    private readonly DecalList _decals = new();         // this frame's decals left by effects
    private readonly DecalAtlas _decalAtlas = new();
    private QuadMesh _quad;

    private ParticleEmitter[] _particleEmitters;

    private Particle[] _particles;
    private ParticleVertex[] _particleVertices;
    private float[] _particleSortKeys = new float[MaxParticles];
    /// <summary>
    /// Emitter slots, allocated up front (registration happens at load, never per frame): the showcase's
    /// ten effects register 93, so the showcase and a crowd of 1000 take about 9400.
    /// </summary>
    private const int MaxEmitters = 10240;
    /// <summary>The particle pool: enough for the full crowd at its busiest.</summary>
    private const int MaxParticles = 131072;
    private int _activeParticleCount;
    /// <summary>Live particles, for the HUD.</summary>
    public int ParticleCount => _activeParticleCount;
    /// <summary>Point lights this frame, for the HUD.</summary>
    public int LightCount => _lights.Count;
    private Effect? _particleEffect;
    private DynamicVertexBuffer? _particleVertexBuffer;
    private VertexBufferBinding[]? _particleVertexBuffers;
    /// <summary>Each emitter's shape mask (<see cref="ParticleEmitter.TextureAsset"/>), loaded with the content.</summary>
    private readonly Texture2D?[] _emitterTextures = new Texture2D?[MaxEmitters];

    private short _nextEmitterId;
    private LitModel? _campfireLogs;
    private readonly TargetMarkers _targetMarkers = new([.. MagicMissileTargets, .. ChainLightningTargets]);   // what the showcase's strikes hit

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

        _ground.Albedo = Lighting.AlbedoFor(Lighting.Background, Vector3.Up);
        _quad = new QuadMesh();

        _particleEmitters = new ParticleEmitter[MaxEmitters];
        _particles = new Particle[MaxParticles];
        _particleVertices = new ParticleVertex[MaxParticles];
        _meshInstances = new MeshParticleVertex[MaxMeshInstances];
        _meshInstancesSorted = new MeshParticleVertex[MaxMeshInstances];
        _meshInstanceVariant = new byte[MaxMeshInstances];
        _activeParticleCount = 0;

        // The showcase and the crowd (Game.Effects.cs); each effect registers its emitters.
        CreateEffects();

        UpdateCamera();
    }

    protected override void LoadContent()
    {
        CreateJobs();
        _cameraProjection = Matrix.CreatePerspectiveFieldOfView(
            FieldOfView,
            GraphicsDevice.Viewport.AspectRatio,
            NearPlane,
            FarPlane
        );

        _showcaseGrid.Initialize(GraphicsDevice);
        _crowdGrid.Initialize(GraphicsDevice);
        _quad.Initialize(GraphicsDevice);
        _groundEffect = Content.Load<Effect>("Effects/Ground");
        _ground.Initialize(GraphicsDevice, _groundEffect);
        _litModelEffect = Content.Load<Effect>("Effects/LitModel");
        _deferredLighting = Content.Load<Effect>("Effects/DeferredLighting");
        _post.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));
        _lights.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/DataWrite"));

        _particleEffect = Content.Load<Effect>("Effects/Particle");
        _particleParameters = new ParticleEffectParameters(_particleEffect);
        // Rewritten whole once a frame (discarding the last frame's), so dynamic.
        _particleVertexBuffer = new DynamicVertexBuffer(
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
        _decals.Initialize(_decalAtlas, GraphicsDevice, Content.Load<Effect>("Effects/DataWrite"));

        var fireEffect2 = new FireEffect2(Content);
        foreach (var slot in _slots)
            slot.Initialize(Content, fireEffect2);
        // Lit like the ground: the scene light plus the effects' point lights (the campfire's own flame).
        _campfireLogs = new LitModel(Content.Load<Model>("Models/campfire_logs"), _litModelEffect);
        _campfireLogs.Initialize();
        _targetMarkers.Initialize(GraphicsDevice, _litModelEffect, MagicMissileTargets[0].Y);

        Prewarm();
    }

    protected override void UnloadContent()
    {
        _showcaseGrid.Dispose();
        _crowdGrid.Dispose();
        _ground.Dispose();
        _post.Dispose();
        UnloadMeshParticles();
        DisposeJobs();
        _lights.Dispose();
        _decals.Dispose();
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
        if (keyboardState.IsKeyDown(Keys.R) && !_prevKeyboardState.IsKeyDown(Keys.R))
            NextCrowdSize();
        if (keyboardState.IsKeyDown(Keys.E) && !_prevKeyboardState.IsKeyDown(Keys.E))
            NextSoloEffect();
        if (keyboardState.IsKeyDown(Keys.L) && !_prevKeyboardState.IsKeyDown(Keys.L))
        {
            Deferred = !Deferred;
            ApplyEffectSettings();   // the window title names the path
        }
        _prevKeyboardState = keyboardState;

        var deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

        foreach (var slot in _slots)
            slot.Fire(deltaTime);
        foreach (var slot in _slots)
            slot.Update(deltaTime);

        UpdateParticleEmitters(deltaTime);
        UpdateParticles(deltaTime);
        foreach (var slot in _slots)
            slot.LateUpdate(deltaTime);

        _lights.Clear();
        foreach (var slot in _slots)
            slot.AddLights(_lights);
        _decals.Clear();
        foreach (var slot in _slots)
            slot.AddDecals(_decals);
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
        PrepareParticleDraws();
        // The light and decal clusters for this view.
        _lights.Build(_cameraView, _cameraProjection, pp.BackBufferWidth, pp.BackBufferHeight);
        _decals.Build(_cameraView, _cameraProjection, pp.BackBufferWidth, pp.BackBufferHeight);
        _singleLayerStencilsUsed = 0;   // BeginScene clears the stencil
        _post.BeginScene(pp.BackBufferWidth, pp.BackBufferHeight, Lighting.Background, Deferred);
        if (Deferred)
            DrawOpaqueDeferred(pp.BackBufferWidth, pp.BackBufferHeight);
        else
            DrawOpaqueForward();
        _post.BeginTranslucent();   // the scene depth is complete: translucent effects read it
        DrawParticles();
        DrawFire();
        DrawDistortion();
        _post.EndScene(null);
    }

    /// <summary>
    /// The opaque scene, forward: every surface shaded as it draws, writing its colour and its distance
    /// from the camera (for soft particles).
    /// </summary>
    private void DrawOpaqueForward()
    {
        var viewProjection = _cameraView * _cameraProjection;
        _ground.Draw(GraphicsDevice, in Lighting, _lights, _decals, _cameraPosition, viewProjection);

        // A reference overlay painted on the ground, not scene geometry: drawn right after it with no depth
        // test (at the ground's own depth it would z-fight), and everything after draws over it. It leaves
        // the scene depth alone (the ground's stands).
        _post.BeginTranslucent();
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;
        (CrowdShown ? _crowdGrid : _showcaseGrid).Draw(_cameraView, _cameraProjection);
        _post.BeginOpaque();

        // Opaque scene geometry before any translucent particles (every engine's opaque-then-transparent
        // order): particles depth-test but don't write depth, so opaque drawn after them would paint
        // over particles in front of it.
        DrawLogs();
        DrawOpaqueMeshParticles();
    }

    /// <summary>
    /// The opaque scene, deferred (Game.Deferred.cs): the ground, grid, logs and target posts write a
    /// G-buffer, one full-screen pass lights it, and the opaque mesh particles then draw forward over it.
    /// </summary>
    private void DrawOpaqueDeferred(int width, int height)
    {
        var groundEffect = _groundEffect!;
        var litModelEffect = _litModelEffect!;
        groundEffect.CurrentTechnique = groundEffect.Techniques["GroundGBuffer"];
        litModelEffect.CurrentTechnique = litModelEffect.Techniques["LitModelGBuffer"];
        _post.BeginGBuffer();
        _ground.Draw(GraphicsDevice, in Lighting, _lights, _decals, _cameraPosition, _cameraView * _cameraProjection);
        // The grid's lines as black ground, with no depth test (coplanar with the ground); the logs and
        // posts drawn next cover them, as forward.
        groundEffect.CurrentTechnique = groundEffect.Techniques["GridGBuffer"];
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;
        (CrowdShown ? _crowdGrid : _showcaseGrid).DrawWith(groundEffect);
        DrawLogs();
        groundEffect.CurrentTechnique = groundEffect.Techniques["Ground"];
        litModelEffect.CurrentTechnique = litModelEffect.Techniques["LitModel"];

        LightGBuffer(width, height);

        _post.BeginOpaque();
        DrawOpaqueMeshParticles();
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
        // Every particle steps in parallel (Game.Jobs.cs), then the dead are removed here, each replaced by
        // the last particle: the pool ends in the same order as removing them one by one while stepping.
        var count = _activeParticleCount;
        _simulateJob!.DeltaTime = deltaTime;
        RunJob(_simulateJob, count);
        for (int i = 0; i < count;)
        {
            if (_particleAlive[i])
            {
                ++i;
                continue;
            }
            --count;
            _particles[i] = _particles[count];
            _particleAlive[i] = _particleAlive[count];
        }
        _activeParticleCount = count;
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

    /// <summary>
    /// The frame's particle draw data, before anything draws: the pool sorted back to front, the draws
    /// ordered into runs (Game.DrawOrder.cs), the particles gathered by run (opaque meshes, translucent
    /// particles and the distortion pass all draw from it), and the sprite and ribbon vertices built and
    /// uploaded, once each.
    /// </summary>
    private ParticleEffectParameters? _particleParameters;

    /// <summary>The particle shader's per-draw parameters, looked up by name once (cf. Unity's Shader.PropertyToID).</summary>
    private sealed class ParticleEffectParameters(Effect effect)
    {
        public readonly EffectParameter AlphaClip = effect.Parameters["AlphaClip"];
        public readonly EffectParameter CameraForward = effect.Parameters["CameraForward"];
        public readonly EffectParameter CameraPosition = effect.Parameters["CameraPosition"];
        public readonly EffectParameter Distortion = effect.Parameters["Distortion"];
        public readonly EffectParameter Emissive = effect.Parameters["Emissive"];
        public readonly EffectParameter EmissiveOpacity = effect.Parameters["EmissiveOpacity"];
        public readonly EffectParameter HeatBands = effect.Parameters["HeatBands"];
        public readonly EffectParameter Incandescence = effect.Parameters["Incandescence"];
        public readonly EffectParameter Lit = effect.Parameters["Lit"];
        public readonly EffectParameter MaskBump = effect.Parameters["MaskBump"];
        public readonly EffectParameter Palette0 = effect.Parameters["Palette0"];
        public readonly EffectParameter Palette1 = effect.Parameters["Palette1"];
        public readonly EffectParameter Palette2 = effect.Parameters["Palette2"];
        public readonly EffectParameter Palette3 = effect.Parameters["Palette3"];
        public readonly EffectParameter Reflectivity = effect.Parameters["Reflectivity"];
        public readonly EffectParameter Ribbon = effect.Parameters["Ribbon"];
        public readonly EffectParameter? SceneDepth = effect.Parameters["SceneDepth"];
        public readonly EffectParameter? SceneTexel = effect.Parameters["SceneTexel"];
        public readonly EffectParameter ShapeTexture = effect.Parameters["ShapeTexture"];
        public readonly EffectParameter SoftDistance = effect.Parameters["SoftDistance"];
        public readonly EffectParameter Specular = effect.Parameters["Specular"];
        public readonly EffectParameter TextureVariants = effect.Parameters["TextureVariants"];
        public readonly EffectParameter Transmission = effect.Parameters["Transmission"];
        public readonly EffectParameter UseShapeTexture = effect.Parameters["UseShapeTexture"];
        public readonly EffectParameter ViewProj = effect.Parameters["ViewProj"];
        public readonly EffectParameter VolumeNormal = effect.Parameters["VolumeNormal"];
        public readonly EffectParameter VolumeNormalParams = effect.Parameters["VolumeNormalParams"];
    }

    private void PrepareParticleDraws()
    {
        UpdateBatchLists();
        SortParticlesBackToFront();
        AddRibbonBounds();
        OrderDraws();
        BucketParticlesByRun();
        BuildSpriteVertices();
        BuildRibbonRuns();
        _meshInstanceCursor = 0;
        _meshFrameParametersSet = false;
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

        _particleParameters!.CameraPosition.SetValue(_cameraPosition);
        _particleParameters!.CameraForward.SetValue(_cameraView.Forward);
        _particleParameters!.ViewProj.SetValue(_cameraView * _cameraProjection);
        _particleParameters!.SceneDepth?.SetValue(_post.SceneDepth);
        _particleParameters!.SceneTexel?.SetValue(new Vector2(1f / _post.SceneDepth.Width, 1f / _post.SceneDepth.Height));
        Lighting.Apply(_particleEffect);
        _lights.Apply(_particleEffect);


        // One draw per run (Game.DrawOrder.cs): instances of an emitter template that draw together.
        var pass = distortionPass ? RunPass.Distortion : RunPass.Translucent;
        for (int run = 0; run < _runCount; ++run)
        {
            if (_runPass[run] != pass)
                continue;
            var first = _batchFirstEmitter[_runBatch[run]];
            ref var emitter = ref _particleEmitters[first];
            if (emitter.Ribbon is not null)
            {
                if (!distortionPass)
                    DrawRibbonRun(run, in emitter);
                continue;
            }
            if (_emitterMeshes[first] is { } meshSet)
            {
                // Opaque meshes were drawn with the opaque geometry; translucent ones take their turn here.
                if (!distortionPass)
                {
                    DrawMeshParticles(run, in emitter, meshSet);
                    GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
                }
                continue;
            }

            var count = _runVertexCount[run];
            if (count == 0)
                continue;
            _particleEffect.CurrentTechnique = ParticleTechnique(emitter.OrientationMode, distortionPass);
            if (distortionPass)
                _particleParameters!.Distortion.SetValue(emitter.Distortion);
            var shapeTexture = ApplyEmitterParameters(first, in emitter);
            // World-aligned sprites lie on the ground (cracks, rings): bias them toward the camera so they
            // don't z-fight with it.
            var onGround = emitter.OrientationMode == ParticleOrientationMode.WorldAligned;
            if (onGround)
                GraphicsDevice.RasterizerState = GroundSpriteRasterizer;
            _particleVertexBuffers[1] = new VertexBufferBinding(_particleVertexBuffer, _runVertexStart[run], 1);
            _quad.DrawInstanced(_particleEffect, _particleVertexBuffers, count);
            if (onGround)
                GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            ResetEmitterParameters(first, in emitter, shapeTexture);
        }
    }

    /// <summary>
    /// Sets the particle shader's per-emitter parameters and render state (shared by sprites and ribbons).
    /// </summary>
    /// <returns>Whether the emitter's shape texture is bound.</returns>
    private bool ApplyEmitterParameters(short emitterIndex, in ParticleEmitter emitter)
    {
        var effect = _particleEffect!;
        _particleParameters!.Emissive.SetValue(emitter.Emissive);
        _particleParameters!.EmissiveOpacity.SetValue(emitter.EmissiveOpacity);
        var shapeTexture = _emitterTextures[emitterIndex];
        if (shapeTexture is not null)
        {
            // Through the effect parameter: EffectPass.Apply rebinds the effect's textures from it.
            _particleParameters!.ShapeTexture.SetValue(shapeTexture);
            _particleParameters!.UseShapeTexture.SetValue(1f);
            _particleParameters!.TextureVariants.SetValue((float)Math.Max(emitter.TextureVariants, 1));
            GraphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
        }
        if (emitter.Lit)
        {
            _particleParameters!.Lit.SetValue(1f);
            _particleParameters!.MaskBump.SetValue(emitter.MaskBump);
            var volume = emitter.VolumeNormalShape != VolumeNormalShape.None;
            _particleParameters!.VolumeNormal.SetValue(volume ? new Vector4(emitter.Position, emitter.VolumeNormalRadius) : Vector4.Zero);
            _particleParameters!.VolumeNormalParams.SetValue(new Vector2(emitter.VolumeNormalAmount, emitter.VolumeNormalShape == VolumeNormalShape.Cylinder ? 1f : 0f));
            _particleParameters!.Specular.SetValue(new Vector2(emitter.Specular, MathF.Pow(2f, 2f + 8f * emitter.Smoothness)));
            _particleParameters!.Transmission.SetValue(new Vector2(emitter.Transmission, emitter.TransmissionAmbient));
            _particleParameters!.Reflectivity.SetValue(emitter.Reflectivity);
        }
        _particleParameters!.SoftDistance.SetValue(emitter.SoftDistance);
        if (emitter.HeatBands || emitter.Incandescence > 0f)
        {
            _particleParameters!.HeatBands.SetValue(emitter.HeatBands ? 1f : 0f);
            _particleParameters!.Incandescence.SetValue(emitter.Incandescence);
            _particleParameters!.Palette0.SetValue(emitter.HeatPalette.Outer.ToVector4());
            _particleParameters!.Palette1.SetValue(emitter.HeatPalette.Mid.ToVector4());
            _particleParameters!.Palette2.SetValue(emitter.HeatPalette.Inner.ToVector4());
            _particleParameters!.Palette3.SetValue(emitter.HeatPalette.Core.ToVector4());
        }
        if (emitter.SingleLayer)
        {
            // First particle to cover a pixel wins; later ones are rejected by the stencil
            // (stencil "no double blending", as for overlapping translucent planar shadows).
            GraphicsDevice.DepthStencilState = NextSingleLayerStencil();
            _particleParameters!.AlphaClip.SetValue(0.5f);
        }
        return shapeTexture is not null;
    }

    /// <summary>Puts back what <see cref="ApplyEmitterParameters"/> changed, ready for the next emitter.</summary>
    private void ResetEmitterParameters(short emitterIndex, in ParticleEmitter emitter, bool shapeTexture)
    {
        var effect = _particleEffect!;
        if (emitter.HeatBands || emitter.Incandescence > 0f)
        {
            _particleParameters!.HeatBands.SetValue(0f);
            _particleParameters!.Incandescence.SetValue(0f);
        }
        if (emitter.Lit)
            _particleParameters!.Lit.SetValue(0f);
        if (shapeTexture)
            _particleParameters!.UseShapeTexture.SetValue(0f);
        if (emitter.SingleLayer)
        {
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            _particleParameters!.AlphaClip.SetValue(0f);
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

    // Each single-layer draw gets its own stencil value, so it rejects only its own overlaps and still
    // layers normally over the others. There are 255 values (0 is the cleared one): past that, the stencil
    // is cleared and the values start over, which is safe because each draw's claims only matter to
    // itself. The states are created once, on first use.
    private readonly DepthStencilState?[] _singleLayerStencils = new DepthStencilState?[255];
    private int _singleLayerStencilsUsed;

    private DepthStencilState NextSingleLayerStencil()
    {
        if (_singleLayerStencilsUsed == _singleLayerStencils.Length)
        {
            GraphicsDevice.Clear(ClearOptions.Stencil, Vector4.Zero, 1f, 0);
            _singleLayerStencilsUsed = 0;
        }
        var slot = _singleLayerStencilsUsed++;
        return _singleLayerStencils[slot] ??= new DepthStencilState
        {
            DepthBufferEnable = true,                   // hidden by opaque geometry in front, like other particles
            DepthBufferWriteEnable = false,
            StencilEnable = true,
            StencilFunction = CompareFunction.NotEqual, // pixel not yet claimed by this draw
            StencilPass = StencilOperation.Replace,     // claim it
            StencilFail = StencilOperation.Keep,
            StencilDepthBufferFail = StencilOperation.Keep, // an occluded pixel isn't claimed
            StencilMask = 0xFF,
            StencilWriteMask = 0xFF,
            ReferenceStencil = slot + 1,                // 1..255; 0 is the cleared value
        };
    }

    // ---------------------------------------------------------------- IParticleHost

    public short AddEmitter(in ParticleEmitter emitter)
    {
        if (_nextEmitterId >= MaxEmitters)
            throw new InvalidOperationException($"Out of emitter slots ({MaxEmitters}); raise {nameof(MaxEmitters)}.");
        var id = _nextEmitterId++;
        _particleEmitters[id] = emitter;
        AssignBatch(id, in emitter);
        AssignInstance(id);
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

    /// <summary>The campfires' log model and the strike targets: opaque, so drawn before the particles.</summary>
    private void DrawLogs()
    {
        var viewProjection = _cameraView * _cameraProjection;
        foreach (var slot in _slots)
        {
            if (slot.Shown && slot.HasLogs)
                _campfireLogs?.Draw(LogsWorld(slot.Ground), in Lighting, _lights, _decals, _cameraPosition, viewProjection);
        }
        _targetMarkers.Draw(in Lighting, _lights, _decals, _cameraPosition, viewProjection);
    }

    private static Matrix LogsWorld(Vector3 position) =>
        Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(position);

    /// <summary>The flame-shader effects: the toon campfire's flame and the toon fireball's head.</summary>
    private void DrawFire()
    {
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        foreach (var slot in _slots)
            slot.DrawFire(_cameraPosition, _cameraView, _cameraProjection);
    }
}

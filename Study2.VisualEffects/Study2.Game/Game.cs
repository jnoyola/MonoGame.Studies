using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Spells;
using Study2.Game.Threading;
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

    // The effects engine: its data (stores) and the per-frame work over it (systems), created here and run
    // in order each frame (Simulate, PrepareFrame, DrawScene). The particle workers: one thread per core,
    // counting the game thread.
    private readonly ParallelWorkers _workers = new(name: "Particles");
    private readonly ParticleStore _particleStore = new();
    private readonly RibbonStore _ribbonStore = new();
    private readonly BatchStore _batchStore;
    private readonly EffectStore _effectStore = new(EffectKindCount + 1);
    private readonly ParticleDrawLists _drawLists = new();
    private readonly ParticleRenderStore _particleRenderStore = new();
    private readonly EffectLifecycleSystem _effectLifecycleSystem;
    private readonly RibbonSystem _ribbonSystem;
    private readonly ParticleSimulationSystem _particleSimulationSystem;
    private readonly DrawOrderSystem _drawOrderSystem;
    private readonly ParticleVertexSystem _particleVertexSystem;
    private ParticleRenderSystem? _particleRenderSystem;   // needs the graphics device: made at load

    private KeyboardState _prevKeyboardState;

    private Vector3 _cameraPosition;
    private Matrix _cameraView;
    private Matrix _cameraProjection;

    private readonly GroundPlane _ground = new(200f);
    private readonly PostProcessStack _post = new();
    private readonly PointLightTextures _lightTextures = new();   // the drawn frame's lights cast by effects
    private readonly TranslucencyLightingVolume _lightingVolume = new();   // those lights on lit particles

    /// <summary>
    /// How far past a lit emitter's particle centres its sprites reach, padding the lighting volume's bounds
    /// so the cells under a sprite's edges are inside it.
    /// </summary>
    private const float LitSpriteReach = 3f;
    private readonly DecalTextures _decalTextures = new();   // the drawn frame's decals left by effects
    private readonly DecalAtlas _decalAtlas = new();
    private FireEffect2? _fireEffect;
    private QuadMesh _quad;

    /// <summary>Live particles in the frame drawn, for the HUD.</summary>
    public int ParticleCount => _drawPacket.Particles.ParticleCount;
    /// <summary>Point lights in the frame drawn, for the HUD.</summary>
    public int LightCount => _drawPacket.Lights.Count;
    /// <summary>Translucent particle draws in the frame drawn, for the HUD.</summary>
    public int TranslucentRuns => _drawPacket.Particles.TranslucentRuns;

    private LitModel? _campfireLogs;
    private readonly TargetMarkers _targetMarkers = new([.. MagicMissileTargets, .. ChainLightningTargets]);   // what the showcase's strikes hit
    private int _targetMarkerCount;   // how many are shown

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

        _batchStore = new BatchStore(_particleStore);
        _effectLifecycleSystem = new EffectLifecycleSystem(_effectStore, _particleStore, _ribbonStore, _batchStore, _drawLists);
        _ribbonSystem = new RibbonSystem(_ribbonStore, _particleStore, _batchStore, _drawLists, _workers);
        _particleSimulationSystem = new ParticleSimulationSystem(_particleStore, _effectStore, _ribbonSystem, _workers);
        _drawOrderSystem = new DrawOrderSystem(_particleStore, _ribbonStore, _batchStore, _effectStore, _drawLists);
        _particleVertexSystem = new ParticleVertexSystem(_particleStore, _batchStore, _drawLists, _workers);

        // The showcase and the crowd (Game.Effects.cs); each effect registers its emitters.
        CreateEffects();
        CreateRenderPackets();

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

        _showcaseGrid.Initialize(GraphicsDevice);
        _crowdGrid.Initialize(GraphicsDevice);
        _quad.Initialize(GraphicsDevice);
        _groundEffect = Content.Load<Effect>("Effects/Ground");
        _ground.Initialize(GraphicsDevice, _groundEffect);
        _litModelEffect = Content.Load<Effect>("Effects/LitModel");
        _deferredLighting = Content.Load<Effect>("Effects/DeferredLighting");
        _post.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/PostProcess"));
        _lightTextures.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/DataWrite"));
        _lightingVolume.Initialize(GraphicsDevice, Content.Load<Effect>("Effects/LightingVolume"));

        _particleRenderStore.Load(GraphicsDevice, Content, _particleStore);
        _decalAtlas.Build(GraphicsDevice, Content.Load<Texture2D>);
        _decalTextures.Initialize(_decalAtlas, GraphicsDevice, Content.Load<Effect>("Effects/DataWrite"));

        _fireEffect = new FireEffect2(Content, GraphicsDevice, _drawPacket.Flames.Capacity);
        foreach (var slot in _slots)
            slot.Initialize(Content);
        // Lit like the ground: the scene light plus the effects' point lights (the campfire's own flame).
        _campfireLogs = LitModel.FromModel(GraphicsDevice, _litModelEffect, Content.Load<Model>("Models/campfire_logs"), _drawPacket.LogWorlds.Length);
        _targetMarkers.Initialize(GraphicsDevice, _litModelEffect, MagicMissileTargets[0].Y);

        // Every emitter is registered and the meshes are loaded: the batches and their render settings are final.
        if (_batchStore.Complete(_particleRenderStore.EmitterMeshes))
            _effectLifecycleSystem.BuildBuckets();
        _particleRenderStore.BuildMaterials(GraphicsDevice, Content, _batchStore);
        _particleRenderSystem = new ParticleRenderSystem(GraphicsDevice, _particleRenderStore, _batchStore, Lighting, _lightTextures, _lightingVolume, _post);
        Prewarm();
        _frameThread = new FrameThread(SimulateAndPrepare, "Game");
    }

    protected override void UnloadContent()
    {
        _frameThread?.Dispose();   // first: the game thread's frame may still be running
        _effectStore.Dispose();
        _showcaseGrid.Dispose();
        _crowdGrid.Dispose();
        _ground.Dispose();
        _post.Dispose();
        _particleRenderStore.Dispose();
        _workers.Dispose();
        _lightTextures.Dispose();
        _lightingVolume.Dispose();
        _decalTextures.Dispose();
        _targetMarkers.Dispose();
        _campfireLogs?.Dispose();
        _fireEffect?.Dispose();
        _decalAtlas.Dispose();
    }

    /// <summary>
    /// On the render thread: ends the game thread's frame and starts the next (Game.RenderPacket.cs). The
    /// simulation itself runs in <see cref="Simulate"/>, on the game thread.
    /// </summary>
    protected override void Update(GameTime gameTime)
    {
        var pp = GraphicsDevice.PresentationParameters;
        AdvanceFrame((float)gameTime.ElapsedGameTime.TotalSeconds, pp.BackBufferWidth, pp.BackBufferHeight);
        base.Update(gameTime);
    }

    /// <summary>The player's controls, between frames (the game thread is idle, so they may change the simulation).</summary>
    private void HandleInput()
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
            Deferred = !Deferred;
        if (keyboardState.IsKeyDown(Keys.T) && !_prevKeyboardState.IsKeyDown(Keys.T))
            ToggleGameThread();
        _prevKeyboardState = keyboardState;
    }

    /// <summary>
    /// One step of the simulation (game thread): the effects, the particles, and the lights and decals they
    /// leave. The live effects only: stopping ones only finish their particles.
    /// </summary>
    private void Simulate(float deltaTime)
    {
        _effectLifecycleSystem.ReleaseFinished();
        var live = _effectStore.LiveSlots;
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            _slots[live[i]].Fire(deltaTime);
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            _slots[live[i]].Update(deltaTime);

        _particleSimulationSystem.UpdateEmitters(deltaTime);
        _particleSimulationSystem.Step(deltaTime);
        _ribbonSystem.Step(deltaTime);
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            _slots[live[i]].LateUpdate(deltaTime);

        var lights = _preparePacket.Lights;
        lights.Clear();
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            _slots[live[i]].AddLights(lights);
        var decals = _preparePacket.Decals;
        decals.Clear();
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            _slots[live[i]].AddDecals(decals);
        UpdateCamera();
    }

    /// <summary>Draws the frame the game thread prepared last (render thread), while it simulates the next.</summary>
    protected override void Draw(GameTime gameTime)
    {
        DrawScene();
        base.Draw(gameTime);
    }

    /// <summary>
    /// The prepared frame (<see cref="_drawPacket"/>) into the back buffer, through the HDR target and
    /// post-processing. Render thread: reads the packet, never the simulation.
    /// </summary>
    private void DrawScene()
    {
        var pp = GraphicsDevice.PresentationParameters;
        var packet = _drawPacket;
        var particles = _particleRenderSystem!;
        particles.Upload(packet.Particles);
        // The light and decal clusters for this view, and the lights on lit particles.
        _lightTextures.Upload(packet.Lights);
        _decalTextures.Upload(packet.Decals);
        _lightingVolume.Build(packet.Lights, packet.Particles.LitMin, packet.Particles.LitMax);
        particles.BeginFrame();   // BeginScene clears the stencil
        _post.BeginScene(pp.BackBufferWidth, pp.BackBufferHeight, Lighting.Background, packet.Deferred);
        if (packet.Deferred)
            DrawOpaqueDeferred(pp.BackBufferWidth, pp.BackBufferHeight);
        else
            DrawOpaqueForward();
        _post.BeginTranslucent();   // the scene depth is complete: translucent effects read it
        particles.DrawTranslucent(packet.Particles, packet.CameraPosition, packet.View, packet.Projection, distortionPass: false);
        DrawFire();
        DrawDistortion();
        _post.EndScene(null);
    }

    /// <summary>The opaque mesh particles, with the scene's opaque geometry (before any translucency).</summary>
    private void DrawOpaqueMeshParticles()
    {
        var packet = _drawPacket;
        _particleRenderSystem!.DrawOpaqueMeshes(packet.Particles, packet.CameraPosition, packet.View, packet.Projection);
    }

    /// <summary>
    /// The opaque scene, forward: every surface shaded as it draws, writing its colour and its distance
    /// from the camera (for soft particles).
    /// </summary>
    private void DrawOpaqueForward()
    {
        var packet = _drawPacket;
        var viewProjection = packet.View * packet.Projection;
        _ground.Draw(GraphicsDevice, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, viewProjection);

        // A reference overlay painted on the ground, not scene geometry: drawn right after it with no depth
        // test (at the ground's own depth it would z-fight), and everything after draws over it. It leaves
        // the scene depth alone (the ground's stands).
        _post.BeginTranslucent();
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;
        (packet.CrowdGrid ? _crowdGrid : _showcaseGrid).Draw(packet.View, packet.Projection);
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
        var packet = _drawPacket;
        var groundEffect = _groundEffect!;
        var litModelEffect = _litModelEffect!;
        groundEffect.CurrentTechnique = groundEffect.Techniques["GroundGBuffer"];
        litModelEffect.CurrentTechnique = litModelEffect.Techniques["LitModelGBuffer"];
        _post.BeginGBuffer();
        _ground.Draw(GraphicsDevice, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, packet.View * packet.Projection);
        // The grid's lines as black ground, with no depth test (coplanar with the ground); the logs and
        // posts drawn next cover them, as forward.
        groundEffect.CurrentTechnique = groundEffect.Techniques["GridGBuffer"];
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;
        (packet.CrowdGrid ? _crowdGrid : _showcaseGrid).DrawWith(groundEffect);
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

    /// <summary>
    /// After the scene: if any distortion particles are drawn, draws them into the post-process distortion
    /// buffer (they are not drawn in the scene pass).
    /// </summary>
    private void DrawDistortion()
    {
        var packet = _drawPacket;
        if (!packet.Particles.HasDistortion)
            return;
        _post.BeginDistortion();
        _particleRenderSystem!.DrawTranslucent(packet.Particles, packet.CameraPosition, packet.View, packet.Projection, distortionPass: true);
    }

    /// <summary>
    /// The frame's particle draw data, into the render packet (game thread): the pool sorted back to front,
    /// the draws ordered into runs and the particles gathered by run (opaque meshes, translucent particles
    /// and the distortion pass all draw from them), and the sprite, ribbon and mesh vertices built, for one
    /// upload each on the render thread.
    /// </summary>
    private void PrepareParticleDraws(ParticlePacket packet)
    {
        if (_batchStore.Stale)
            throw new InvalidOperationException("Emitters registered after load: their batches' render settings would change under the render thread.");
        _drawOrderSystem.Order(packet);
        _particleVertexSystem.BuildSprites(packet);
        _particleVertexSystem.MarkJoinedRuns(packet);
        _ribbonSystem.Build(packet);
        _particleVertexSystem.BuildMeshInstances(packet);
    }

    // ---------------------------------------------------------------- IParticleHost

    public short AddEmitter(in ParticleEmitter emitter)
    {
        var id = _particleStore.AddEmitter(in emitter);
        _batchStore.Assign(id, in emitter);
        if (emitter.Ribbon is { } ribbon)
            _ribbonStore.Reserve(id, ribbon);
        return id;
    }

    public ref ParticleEmitter Emitter(short id) => ref _particleStore.Emitters[id];

    public int DecalMask(string asset) => _decalAtlas.Slot(asset);

    public void Burst(short emitterIndex, int count, Vector3 position, Vector3 direction, Vector3 velocity) =>
        _particleSimulationSystem.Burst(emitterIndex, count, position, direction, velocity);

    public void BurstStrip(short emitterId, ReadOnlySpan<Vector3> points) => _ribbonSystem.BurstStrip(emitterId, points);

    /// <summary>
    /// The campfires' log model and the strike targets: opaque, so drawn before the particles. One
    /// instanced draw each, sharing the frame's lighting parameters.
    /// </summary>
    private void DrawLogs()
    {
        var packet = _drawPacket;
        LitModel.ApplyFrame(_litModelEffect!, in Lighting, _lightTextures, _decalTextures, packet.CameraPosition, packet.View * packet.Projection);
        _campfireLogs?.Draw(packet.LogWorlds.AsSpan(0, packet.LogCount));
        _targetMarkers.Draw(packet.TargetMarkerCount);
    }

    private static Matrix LogsWorld(Vector3 position) =>
        Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(position);

    /// <summary>The flame-shader effects, as recorded: the toon campfire's flame and the toon fireball's head.</summary>
    private void DrawFire()
    {
        var packet = _drawPacket;
        _fireEffect!.Draw(_quad, packet.Flames, packet.View * packet.Projection);
    }
}

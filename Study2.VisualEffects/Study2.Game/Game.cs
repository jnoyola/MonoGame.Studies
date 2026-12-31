using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Threading;
using Study2.Game.Vfx;

namespace Study2.Game;

/// <summary>
/// The effects testbed. Creates the effects engine (its stores and systems), the <see cref="Testbed"/>
/// that plays effects on it, the <see cref="Camera"/> and the <see cref="SceneRenderer"/>, and runs each
/// frame in order: input between frames, then <see cref="Simulate"/> and <see cref="PrepareFrame"/> (on the
/// game thread, or in turn on the main thread: <see cref="FramePipeline{TPacket}"/>), and the renderer
/// draws the frame prepared.
/// </summary>
public class Game : Microsoft.Xna.Framework.Game, IParticleHost
{
    /// <summary>
    /// How far past a lit emitter's particle centres its sprites reach, padding the lighting volume's bounds
    /// so the cells under a sprite's edges are inside it.
    /// </summary>
    private const float LitSpriteReach = 3f;

    // Enough for every per-emitter path, including the sorts that only run with two or more particles.
    private const int PrewarmParticlesPerEmitter = 4;

    // The effects engine: its data (stores) and the per-frame work over it (systems), created here and run
    // in order each frame. The particle workers: one thread per core, counting the game thread.
    private readonly ParallelWorkers _workers = new(name: "Particles");
    private readonly ParticleStore _particleStore = new();
    private readonly RibbonStore _ribbonStore = new();
    private readonly BatchStore _batchStore;
    private readonly EffectStore _effectStore = new(Testbed.EffectKindCount + 1);
    private readonly ParticleDrawLists _drawLists = new();
    private readonly ParticleRenderStore _particleRenderStore = new();
    private readonly DecalAtlas _decalAtlas = new();
    private readonly EffectLifecycleSystem _effectLifecycleSystem;
    private readonly RibbonSystem _ribbonSystem;
    private readonly ParticleSimulationSystem _particleSimulationSystem;
    private readonly DrawOrderSystem _drawOrderSystem;
    private readonly ParticleVertexSystem _particleVertexSystem;

    private readonly Testbed _testbed;
    private readonly Camera _camera = new();
    private readonly SceneRenderer _renderer;
    private readonly FramePipeline<RenderPacket> _pipeline;

    private KeyboardState _prevKeyboardState;
    private float _frameDeltaTime;
    private int _frameWidth, _frameHeight;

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

        _batchStore = new BatchStore(_particleStore);
        _effectLifecycleSystem = new EffectLifecycleSystem(_effectStore, _particleStore, _ribbonStore, _batchStore, _drawLists);
        _ribbonSystem = new RibbonSystem(_ribbonStore, _particleStore, _batchStore, _drawLists, _workers);
        _particleSimulationSystem = new ParticleSimulationSystem(_particleStore, _effectStore, _ribbonSystem, _workers);
        _drawOrderSystem = new DrawOrderSystem(_particleStore, _ribbonStore, _batchStore, _effectStore, _drawLists);
        _particleVertexSystem = new ParticleVertexSystem(_particleStore, _batchStore, _drawLists, _workers);

        // The showcase and the crowd; each effect registers its emitters.
        _testbed = new Testbed(this, _effectStore, _particleStore, _batchStore, _effectLifecycleSystem);
        var slots = _testbed.Slots.Length;
        _renderer = new SceneRenderer(_decalAtlas, slots);
        _pipeline = new FramePipeline<RenderPacket>(new RenderPacket(_decalAtlas, slots), new RenderPacket(_decalAtlas, slots), SimulateAndPrepare, "Game");

        UpdateCamera();
    }

    /// <summary>Live particles in the frame drawn, for the HUD.</summary>
    public int ParticleCount => _pipeline.Drawn.Particles.ParticleCount;
    /// <summary>Point lights in the frame drawn, for the HUD.</summary>
    public int LightCount => _pipeline.Drawn.Lights.Count;
    /// <summary>Translucent particle draws in the frame drawn, for the HUD.</summary>
    public int TranslucentRuns => _pipeline.Drawn.Particles.TranslucentRuns;
    /// <summary>The current camera (C), for the HUD; 0 is the overview.</summary>
    public int CameraIndex => _camera.Index;
    /// <summary>Effects shown (R), for the HUD.</summary>
    public int EffectCount => _testbed.EffectCount;
    /// <summary>The kind playing alone (E), or 0 for all, for the HUD.</summary>
    public int SoloEffect => _testbed.SoloEffect;
    /// <summary>Whether the opaque scene is lit deferred rather than forward (L).</summary>
    public bool Deferred { get; private set; }
    /// <summary>Whether the simulation runs on the game thread, a frame ahead of drawing (T).</summary>
    public bool UseGameThread => _pipeline.UseGameThread;

    protected override void LoadContent()
    {
        _camera.Initialize(GraphicsDevice.Viewport.AspectRatio, _testbed);
        _renderer.Load(GraphicsDevice, Content, _particleRenderStore, _particleStore);
        foreach (var slot in _testbed.Slots)
            slot.Initialize(Content);

        // Every emitter is registered and the meshes are loaded: the batches and their render settings are final.
        if (_batchStore.Complete(_particleRenderStore.EmitterMeshes))
            _effectLifecycleSystem.BuildBuckets();
        _renderer.LoadParticles(Content, _particleRenderStore, _batchStore);
        Prewarm();
    }

    protected override void UnloadContent()
    {
        _pipeline.Dispose();   // first: the game thread's frame may still be running
        _effectStore.Dispose();
        _renderer.Dispose();
        _particleRenderStore.Dispose();
        _workers.Dispose();
        _decalAtlas.Dispose();
    }

    /// <summary>
    /// On the render thread: ends the game thread's frame, applies input while it is idle, and starts the
    /// next (or, without the game thread, simulates and prepares it here).
    /// </summary>
    protected override void Update(GameTime gameTime)
    {
        var pp = GraphicsDevice.PresentationParameters;
        _pipeline.Sync();
        HandleInput();
        _frameDeltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _frameWidth = pp.BackBufferWidth;
        _frameHeight = pp.BackBufferHeight;
        _pipeline.Run();
        base.Update(gameTime);
    }

    /// <summary>Draws the frame the game thread prepared last (render thread), while it simulates the next.</summary>
    protected override void Draw(GameTime gameTime)
    {
        _renderer.Draw(_pipeline.Drawn);
        base.Draw(gameTime);
    }

    /// <summary>The player's controls, between frames (the game thread is idle, so they may change the simulation).</summary>
    private void HandleInput()
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))
            Exit();
        if (keyboardState.IsKeyDown(Keys.C) && !_prevKeyboardState.IsKeyDown(Keys.C))
            _camera.Next();
        if (keyboardState.IsKeyDown(Keys.R) && !_prevKeyboardState.IsKeyDown(Keys.R))
            _testbed.NextCrowdSize();
        if (keyboardState.IsKeyDown(Keys.E) && !_prevKeyboardState.IsKeyDown(Keys.E))
            _testbed.NextSoloEffect();
        if (keyboardState.IsKeyDown(Keys.L) && !_prevKeyboardState.IsKeyDown(Keys.L))
            Deferred = !Deferred;
        if (keyboardState.IsKeyDown(Keys.T) && !_prevKeyboardState.IsKeyDown(Keys.T))
            _pipeline.UseGameThread = !_pipeline.UseGameThread;
        _prevKeyboardState = keyboardState;
    }

    /// <summary>One frame on the game thread: the simulation, then its drawing prepared.</summary>
    private void SimulateAndPrepare()
    {
        Simulate(_frameDeltaTime);
        PrepareFrame(_frameWidth, _frameHeight);
    }

    /// <summary>
    /// One step of the simulation (game thread): the effects, the particles, and the lights and decals they
    /// leave. The live effects only: stopping ones only finish their particles.
    /// </summary>
    private void Simulate(float deltaTime)
    {
        var slots = _testbed.Slots;
        _effectLifecycleSystem.ReleaseFinished();
        var live = _effectStore.LiveSlots;
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].Fire(deltaTime);
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].Update(deltaTime);

        _particleSimulationSystem.UpdateEmitters(deltaTime);
        _particleSimulationSystem.Step(deltaTime);
        _ribbonSystem.Step(deltaTime);
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].LateUpdate(deltaTime);
        _effectLifecycleSystem.StopFinished(slots);

        var lights = _pipeline.Preparing.Lights;
        lights.Clear();
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].AddLights(lights);
        var decals = _pipeline.Preparing.Decals;
        decals.Clear();
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].AddDecals(decals);
        UpdateCamera();
    }

    /// <summary>Places the camera for the current mode, and tells the particles where it is.</summary>
    private void UpdateCamera()
    {
        _camera.Place(_testbed);
        _particleStore.ViewPosition = _camera.Position;
    }

    /// <summary>
    /// Everything this frame's drawing needs, into the packet in preparation, from the simulation as it
    /// stands (game thread, or the render thread while the game thread is idle, at load).
    /// </summary>
    private void PrepareFrame(int width, int height)
    {
        var packet = _pipeline.Preparing;
        var view = _camera.View;
        var projection = _camera.Projection;
        packet.CameraPosition = _camera.Position;
        packet.View = view;
        packet.Projection = projection;
        packet.Deferred = Deferred;
        packet.CrowdGrid = _testbed.CrowdShown;
        packet.TargetMarkerCount = _testbed.TargetMarkerCount;

        PrepareParticleDraws(packet.Particles);
        packet.Lights.Prepare(view, projection, width, height);
        packet.Decals.Prepare(view, projection, width, height);
        _drawOrderSystem.LitBounds(LitSpriteReach, out packet.Particles.LitMin, out packet.Particles.LitMax);

        var slots = _testbed.Slots;
        var live = _effectStore.LiveSlots;
        packet.Flames.Clear();
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
            slots[live[i]].AddFlames(packet.Flames, packet.CameraPosition, view);
        packet.LogCount = 0;
        for (int i = 0; i < _effectStore.PlayingSlotCount; ++i)
        {
            var slot = slots[live[i]];
            if (slot.HasLogs)
                packet.LogWorlds[packet.LogCount++] = SceneRenderer.LogsWorld(slot.Ground);
        }
        packet.Particles.ParticleCount = _particleStore.ActiveCount;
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

    /// <summary>
    /// Draws the whole scene at load, once with a few particles from every registered emitter (every
    /// particle permutation, the distortion pass and its composite) and once without (the plain
    /// composite), then restores the particle state. First use otherwise costs a hitch on the first
    /// frame and the first time each effect fires: JIT of the draw and particle paths, one-time type
    /// initialization, and GPU setup for the first draw of each shader permutation (cf. Unity's
    /// ShaderVariantCollection.WarmUp, Unreal's PSO precaching). Simulation is unaffected: the RNG,
    /// emitters and particle pool are put back exactly as they were. Runs on the render thread before the
    /// first frame; the last frame, empty, is the one drawn until the first is ready.
    /// </summary>
    private void Prewarm()
    {
        var store = _particleStore;
        var emitters = (ParticleEmitter[])store.Emitters.Clone();
        var simulationTime = store.SimulationTime;
        _effectLifecycleSystem.RebuildLiveLists(everything: true);   // every pooled instance: their first draws would otherwise set up state mid-game

        for (short id = 0; id < store.EmitterCount; ++id)
        {
            ref var emitter = ref store.Emitters[id];
            if (!emitter.IsActive)
                continue;
            if (emitter.Ribbon is { } ribbon)
            {
                // A short strip, so the ribbon build and draw paths run too.
                var strip = _ribbonSystem.BeginStrip(id, ribbon);
                for (int i = 0; i < PrewarmParticlesPerEmitter; ++i)
                    _ribbonSystem.LayPoint(strip, in emitter, id, emitter.Position + Vector3.Right * (i * ribbon.PointSpacing), 0f, ribbon.PointSpacing);
                continue;
            }
            for (int i = 0; i < PrewarmParticlesPerEmitter; ++i)
                _particleSimulationSystem.Spawn(in emitter, id);
        }
        _particleSimulationSystem.Step(1f / 60f);
        _ribbonSystem.Step(1f / 60f);

        UpdateCamera();
        PrewarmFrame();
        Deferred = true;   // and the deferred path's shaders and targets
        PrewarmFrame();
        Deferred = false;

        store.ActiveCount = 0;
        for (int strip = 0; strip < _ribbonStore.StripsReserved; ++strip)
        {
            _ribbonStore.StripCount[strip] = 0;
            _ribbonStore.StripAttached[strip] = false;
        }
        for (short id = 0; id < store.EmitterCount; ++id)
            _ribbonStore.ResetEmitter(id);
        PrewarmFrame();
        Array.Copy(emitters, store.Emitters, emitters.Length);
        for (short id = 0; id < store.EmitterCount; ++id)
            store.EmitterRandom[id] = ParticleStore.InitialRandom(id);   // as registered: prewarming draws nothing for real
        store.SimulationTime = simulationTime;
        _effectLifecycleSystem.RebuildLiveLists();
    }

    /// <summary>Prepares a frame and draws it at once, as the two threads would a frame apart.</summary>
    private void PrewarmFrame()
    {
        var pp = GraphicsDevice.PresentationParameters;
        PrepareFrame(pp.BackBufferWidth, pp.BackBufferHeight);
        _pipeline.Swap();
        _renderer.Draw(_pipeline.Drawn);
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
}

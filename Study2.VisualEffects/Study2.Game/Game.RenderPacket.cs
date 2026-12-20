using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Threading;

namespace Study2.Game;

/// <summary>
/// The game thread and the render thread. The game thread (<see cref="FrameThread"/>) simulates a frame and
/// prepares everything its drawing needs into a render packet: the view, the particle draw runs with their
/// sprite, ribbon and mesh vertices built, the lights and decals binned, the flame quads, the logs. The render
/// thread (MonoGame's main thread, which owns the OpenGL context) meanwhile uploads and draws the frame
/// before from the other packet, and reads nothing else that the simulation changes: emitter render
/// settings are copied per batch at load (<see cref="_batchRenderSettings"/>), and textures, meshes and
/// shaders are loaded once. So the frame costs the longer of the two threads rather than their sum, one
/// frame later on screen. Two packets, allocated at load and reused: nothing is allocated per frame. This
/// is the shape of Unreal's game thread handing its primitives' dynamic data to the render thread a frame
/// behind, of Destiny's extract step (Tatarchuk, "Destiny's Multithreaded Rendering Architecture", GDC
/// 2015) and of Naughty Dog's per-frame data (Gyrling, "Parallelizing the Naughty Dog Engine Using
/// Fibers", GDC 2015). The simulation itself is single-copy and owned by the game thread; the render thread
/// changes it (input) only between frames, while the game thread is idle.
/// <para>
/// The game thread is a setting (<see cref="UseGameThread"/>, T in the showcase), as engines make it one
/// (Unreal's <c>-onethread</c>, Unity's Multithreaded Rendering player setting, Godot's rendering thread
/// model). Off, each frame is simulated, prepared and drawn in turn on the main thread, through the same
/// packet: the same image, one frame sooner, at the cost of the two threads' sum. It is off by default (as
/// Godot's is): a game opts in once it is bound by the CPU and can afford the frame of latency, so no game
/// gets latency or concurrency it didn't choose. Verify changes to drawing in both modes, so the threaded
/// path can't quietly break while it's off.
/// </para>
/// <para>
/// Use it where the frame is bound by the CPU and both halves have real work: busy scenes, many effects (at
/// 1000 effects it took the frame from 14.9 to 11.5 ms at 720p). Turn it off where the added frame of
/// latency matters more than throughput (fighting, rhythm and competitive games, VR, unless the camera and
/// input are re-read late), where the scene is light enough that overlap saves nothing (the showcase alone
/// costs about 1.3 ms), where the GPU is the limit (the gain shrank to 5% at 4K while the latency stayed),
/// on machines with few cores (the particle workers already use every core), on platforms without threads,
/// and when debugging, to step a frame on one thread. Whichever it is, drawing reads only the packet.
/// </para>
/// </summary>
public partial class Game
{
    /// <summary>One frame's drawing, as the game thread prepared it (see the class summary).</summary>
    private sealed class RenderPacket(DecalAtlas decalAtlas, int slots)
    {
        // The view.
        public Vector3 CameraPosition;
        public Matrix View;
        public Matrix Projection;
        public bool Deferred;
        public bool CrowdGrid;

        // Effects' lights and decals, binned for the view.
        public readonly PointLightList Lights = new();
        public readonly DecalList Decals = new(decalAtlas);

        /// <summary>The lit particles' bounds, padded (the translucency lighting volume's), empty if none.</summary>
        public Vector3 LitMin, LitMax;

        // Particle vertices, one upload each.
        public readonly ParticleVertex[] SpriteVertices = new ParticleVertex[MaxParticles];
        public int SpriteVertexCount;
        public readonly RibbonVertex[] RibbonVertices = new RibbonVertex[MaxRibbonVertices];
        public int RibbonVertexCount;
        public readonly MeshParticleVertex[] MeshInstances = new MeshParticleVertex[MeshInstanceBufferCapacity];
        public int MeshInstanceCount;

        // The particle draw runs (Game.DrawOrder.cs), in order, with their ranges of the vertices above.
        public int RunCount;
        public readonly RunPass[] RunPass = new RunPass[MaxRuns];
        public readonly short[] RunBatch = new short[MaxRuns];
        public readonly int[] RunVertexStart = new int[MaxRuns];
        public readonly int[] RunVertexCount = new int[MaxRuns];
        public readonly int[] RunRibbonStart = new int[MaxRuns];
        public readonly int[] RunRibbonCount = new int[MaxRuns];
        public readonly int[] RunMeshStart = new int[MaxRuns];   // the run's range of MeshInstances
        public readonly int[] RunMeshCount = new int[MaxRuns];
        /// <summary>Whether a run draws with the one before it (adjacent plain sprites; Game.Materials.cs).</summary>
        public readonly bool[] RunJoinsPrevious = new bool[MaxRuns];
        /// <summary>Each run's volume normal (xyz centre, w radius; zero for none), from its batch's first emitter.</summary>
        public readonly Vector4[] RunVolumeNormal = new Vector4[MaxRuns];
        public bool HasDistortion;

        // The rest of the scene that moves.
        public readonly FlameList Flames = new(slots);
        public readonly Matrix[] LogWorlds = new Matrix[slots];
        public int LogCount;
        public int TargetMarkerCount;

        // For the HUD: what this frame drew.
        public int ParticleCount;
        public int TranslucentRuns;
    }

    private RenderPacket _preparePacket = null!;   // the game thread's: the frame being simulated and prepared
    private RenderPacket _drawPacket = null!;      // the render thread's: the frame being drawn
    private FrameThread? _frameThread;
    private bool _framePrepared;                   // whether the packet in preparation holds a finished frame
    private float _frameDeltaTime;
    private int _frameWidth, _frameHeight;

    /// <summary>
    /// Whether the simulation runs on the game thread, a frame ahead of drawing, or in turn with it on the
    /// main thread; see the class summary for when to use which. Off by default. Changed between frames only.
    /// </summary>
    public bool UseGameThread { get; private set; }

    private void CreateRenderPackets()
    {
        _preparePacket = new RenderPacket(_decalAtlas, _slots.Length);
        _drawPacket = new RenderPacket(_decalAtlas, _slots.Length);
    }

    /// <summary>
    /// Moves the frame on (MonoGame's Update, on the render thread). With the game thread: waits for the frame
    /// started last Update, which Draw then draws; applies input while the game thread is idle; then starts
    /// the next frame's simulation and preparation into the other packet. Without: applies input, then
    /// simulates and prepares this frame here, for Draw to draw at once. Switching from one to the other
    /// skips or repeats one frame on screen; the simulation itself steps exactly once per Update either way.
    /// </summary>
    private void AdvanceFrame(float deltaTime, int width, int height)
    {
        _frameThread!.Wait();
        if (_framePrepared)
            (_drawPacket, _preparePacket) = (_preparePacket, _drawPacket);
        _framePrepared = false;
        HandleInput();
        _frameDeltaTime = deltaTime;
        _frameWidth = width;
        _frameHeight = height;
        if (UseGameThread)
        {
            _frameThread.Start();
            _framePrepared = true;
            return;
        }
        SimulateAndPrepare();
        (_drawPacket, _preparePacket) = (_preparePacket, _drawPacket);
    }

    /// <summary>Switches between the game thread and the main thread alone (between frames, from input).</summary>
    private void ToggleGameThread()
    {
        UseGameThread = !UseGameThread;
        ApplyEffectSettings();   // the window title names the mode
    }

    /// <summary>One frame on the game thread: the simulation, then its drawing prepared.</summary>
    private void SimulateAndPrepare()
    {
        Simulate(_frameDeltaTime);
        PrepareFrame(_frameWidth, _frameHeight);
    }

    /// <summary>
    /// Everything this frame's drawing needs, into <see cref="_preparePacket"/>, from the simulation as it
    /// stands (game thread, or the render thread while the game thread is idle, at load).
    /// </summary>
    private void PrepareFrame(int width, int height)
    {
        var packet = _preparePacket;
        packet.CameraPosition = _cameraPosition;
        packet.View = _cameraView;
        packet.Projection = _cameraProjection;
        packet.Deferred = Deferred;
        packet.CrowdGrid = CrowdShown;
        packet.TargetMarkerCount = _targetMarkerCount;

        PrepareParticleDraws();
        packet.Lights.Prepare(_cameraView, _cameraProjection, width, height);
        packet.Decals.Prepare(_cameraView, _cameraProjection, width, height);
        LitParticleBounds(out packet.LitMin, out packet.LitMax);

        packet.Flames.Clear();
        for (int i = 0; i < _shownSlotCount; ++i)
            _shownSlots[i].AddFlames(packet.Flames, _cameraPosition, _cameraView);
        packet.LogCount = 0;
        for (int i = 0; i < _shownSlotCount; ++i)
        {
            var slot = _shownSlots[i];
            if (slot.HasLogs)
                packet.LogWorlds[packet.LogCount++] = LogsWorld(slot.Ground);
        }
        packet.ParticleCount = _activeParticleCount;
    }

    /// <summary>
    /// The lit particles' bounds, for the lighting volume: the union of the lit emitters' bounds (from
    /// <see cref="PrepareParticleDraws"/>), padded by the sprites' reach; empty (min above max) if none.
    /// </summary>
    private void LitParticleBounds(out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        for (int k = 0; k < _tickedEmitterCount; ++k)
        {
            var id = _tickedEmitters[k];
            if (!_emitterShown[id] || !_particleEmitters[id].Lit || !HasBounds(id))
                continue;
            min = Vector3.Min(min, _emitterMin[id]);
            max = Vector3.Max(max, _emitterMax[id]);
        }
        if (min.X <= max.X)
        {
            min -= new Vector3(LitSpriteReach);
            max += new Vector3(LitSpriteReach);
        }
    }

    /// <summary>The packet's particle vertices to the GPU, one upload each (render thread).</summary>
    private void UploadParticleVertices(RenderPacket packet)
    {
        // Each discards the last frame's (buffer renaming: the driver hands back fresh memory instead of
        // waiting for the GPU, cf. D3D's WRITE_DISCARD, GL orphaning).
        if (packet.SpriteVertexCount > 0)
            _particleVertexBuffer!.SetData(packet.SpriteVertices, 0, packet.SpriteVertexCount, SetDataOptions.Discard);
        if (packet.RibbonVertexCount > 0)
            _ribbonVertexBuffer!.SetData(packet.RibbonVertices, 0, packet.RibbonVertexCount, SetDataOptions.Discard);
        if (packet.MeshInstanceCount > 0)
            _meshInstanceBuffer!.SetData(packet.MeshInstances, 0, packet.MeshInstanceCount, SetDataOptions.Discard);
    }
}

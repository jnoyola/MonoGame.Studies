using Microsoft.Xna.Framework;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Rendering;
using Study2.Game.Threading;

namespace Study2.Game;

/// <summary>
/// One frame's drawing, as the game thread prepared it: the view, the particle draw runs with their
/// sprite, ribbon and mesh vertices built, the lights and decals binned, the flame quads, the logs. The
/// render thread (MonoGame's main thread, which owns the OpenGL context) draws from it alone
/// (<see cref="SceneRenderer.Draw"/>) and reads nothing else that the simulation changes: emitter render
/// settings are copied per batch at load (<see cref="BatchStore.RenderSettings"/>), and textures, meshes
/// and shaders are loaded once. Two packets, allocated at load and reused (<see cref="FramePipeline{TPacket}"/>):
/// nothing is allocated per frame. This is the shape of Unreal's game thread handing its primitives'
/// dynamic data to the render thread a frame behind, of Destiny's extract step (Tatarchuk, "Destiny's
/// Multithreaded Rendering Architecture", GDC 2015) and of Naughty Dog's per-frame data (Gyrling,
/// "Parallelizing the Naughty Dog Engine Using Fibers", GDC 2015).
/// </summary>
internal sealed class RenderPacket(DecalAtlas decalAtlas, int slots)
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

    /// <summary>The particles' vertices and draw runs.</summary>
    public readonly ParticlePacket Particles = new();

    // The rest of the scene that moves.
    public readonly FlameList Flames = new(slots);
    public readonly Matrix[] LogWorlds = new Matrix[slots];
    public int LogCount;
    public int TargetMarkerCount;
}

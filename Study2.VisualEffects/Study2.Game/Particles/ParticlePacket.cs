using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

/// <summary>
/// One frame's particle drawing, prepared on the game thread for the render thread (part of the game's
/// render packet): the sprite, ribbon and mesh vertices, built for one upload each, and the draw runs in
/// order with their ranges of them. The render thread reads only this, never the simulation. Allocated at
/// load, two per game (one being prepared, one being drawn): nothing is allocated per frame.
/// </summary>
public sealed class ParticlePacket
{
    /// <summary>Mesh particle instances one frame can draw: one upload.</summary>
    public const int MeshInstanceCapacity = 65536;

    // Particle vertices, one upload each.
    public readonly ParticleVertex[] SpriteVertices = new ParticleVertex[ParticleStore.MaxParticles];
    public int SpriteVertexCount;
    public readonly RibbonVertex[] RibbonVertices = new RibbonVertex[RibbonStore.MaxVertices];
    public int RibbonVertexCount;
    public readonly MeshParticleVertex[] MeshInstances = new MeshParticleVertex[MeshInstanceCapacity];
    public int MeshInstanceCount;

    // The draw runs (DrawOrderSystem), in order, with their ranges of the vertices above.
    public int RunCount;
    public readonly RunPass[] RunPass = new RunPass[ParticleDrawLists.MaxRuns];
    public readonly short[] RunBatch = new short[ParticleDrawLists.MaxRuns];
    public readonly int[] RunVertexStart = new int[ParticleDrawLists.MaxRuns];
    public readonly int[] RunVertexCount = new int[ParticleDrawLists.MaxRuns];
    public readonly int[] RunRibbonStart = new int[ParticleDrawLists.MaxRuns];
    public readonly int[] RunRibbonCount = new int[ParticleDrawLists.MaxRuns];
    public readonly int[] RunMeshStart = new int[ParticleDrawLists.MaxRuns];   // the run's range of MeshInstances
    public readonly int[] RunMeshCount = new int[ParticleDrawLists.MaxRuns];
    /// <summary>Whether a run draws with the one before it (adjacent plain sprites).</summary>
    public readonly bool[] RunJoinsPrevious = new bool[ParticleDrawLists.MaxRuns];
    /// <summary>Each run's volume normal (xyz centre, w radius; zero for none), from its batch's first emitter.</summary>
    public readonly Vector4[] RunVolumeNormal = new Vector4[ParticleDrawLists.MaxRuns];
    public bool HasDistortion;

    /// <summary>The lit particles' bounds, padded (the translucency lighting volume's), empty if none.</summary>
    public Vector3 LitMin, LitMax;

    // For the HUD: what this frame drew.
    public int ParticleCount;
    public int TranslucentRuns;
}

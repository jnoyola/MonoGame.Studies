using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

/// <summary>Which pass a draw run belongs to.</summary>
public enum RunPass : byte { Translucent, OpaqueMesh, Distortion }

/// <summary>
/// The frame's particle draw lists, written by <see cref="DrawOrderSystem"/> on the game thread and read
/// by the systems that build vertices: which emitters are shown, each emitter's bounds, and the runs (one
/// draw each, of one batch's settings) with their emitters and their particles back to front. The bounds
/// stay until the next frame's: the effect lifecycle releases a stopping effect once its emitters have none.
/// Data only.
/// </summary>
public sealed class ParticleDrawLists
{
    private const int MaxEmitters = ParticleStore.MaxEmitters;
    public const int MaxRuns = MaxEmitters * 2;

    /// <summary>Each emitter drawn this frame: its effect is live and it is active.</summary>
    public readonly bool[] EmitterShown = new bool[MaxEmitters];

    // Each live emitter's bounds this frame (its particles' positions, or its ribbon strips' ends); empty (min
    // above max) if it has nothing to draw.
    public readonly Vector3[] EmitterMin = new Vector3[MaxEmitters];
    public readonly Vector3[] EmitterMax = new Vector3[MaxEmitters];

    /// <summary>Each pool particle's emitter, -1 if its emitter is hidden.</summary>
    public readonly short[] ParticleEmitter = new short[ParticleStore.MaxParticles];

    // Runs: each one draw of one batch's settings, with its emitters as a range of one array.
    public int RunCount;
    public readonly short[] RunBatch = new short[MaxRuns];
    public readonly RunPass[] RunPass = new RunPass[MaxRuns];
    public readonly int[] RunEmitterStart = new int[MaxRuns + 1];
    public readonly short[] RunEmitters = new short[MaxEmitters];
    /// <summary>Each emitter's run this frame, -1 if not drawn.</summary>
    public readonly short[] EmitterRun = new short[MaxEmitters];

    // Each run's particles: run r's are BucketedParticles[RunBucketStart[r] .. RunBucketStart[r + 1]],
    // indices into the pool, back to front; with each one's batch.
    public readonly int[] RunBucketStart = new int[MaxRuns + 1];
    public readonly int[] BucketedParticles = new int[ParticleStore.MaxParticles];
    public readonly short[] BucketedBatch = new short[ParticleStore.MaxParticles];

    public void AddToBounds(int id, Vector3 position)
    {
        EmitterMin[id] = Vector3.Min(EmitterMin[id], position);
        EmitterMax[id] = Vector3.Max(EmitterMax[id], position);
    }

    public bool HasBounds(int id) => EmitterMin[id].X <= EmitterMax[id].X;
}

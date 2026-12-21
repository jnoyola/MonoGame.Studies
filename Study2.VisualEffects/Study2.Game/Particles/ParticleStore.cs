using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

/// <summary>
/// The particle data: every registered emitter, each emitter's random sequence, and the pool of live
/// billboard particles, as flat arrays allocated up front (registration happens at load, never per
/// frame). Data only: <see cref="ParticleSimulationSystem"/> steps it, the other systems read it.
/// </summary>
public sealed class ParticleStore
{
    /// <summary>Emitter slots: the showcase's ten effects register 93, so the showcase and a crowd of 1000 take about 9400.</summary>
    public const int MaxEmitters = 10240;

    /// <summary>The particle pool: enough for the full crowd at its busiest.</summary>
    public const int MaxParticles = 131072;

    // Each emitter draws its particles' randomness from its own sequence, seeded when it registers from
    // this seed and its slot, so what one effect spawns never changes another's particles (cf. Unity's
    // per-system Random Seed, Niagara's per-emitter Random Seed with Deterministic Random).
    private const int Seed = 1234;

    public readonly ParticleEmitter[] Emitters = new ParticleEmitter[MaxEmitters];
    public readonly XorShiftRandom[] EmitterRandom = new XorShiftRandom[MaxEmitters];
    public short EmitterCount;

    public readonly Particle[] Particles = new Particle[MaxParticles];
    /// <summary>Whether each pool particle survived the last step (written by the step, read by its compaction).</summary>
    public readonly bool[] Alive = new bool[MaxParticles];
    public int ActiveCount;

    /// <summary>Simulated time, scrolling the particles' noise fields.</summary>
    public float SimulationTime;

    /// <summary>The camera's position, for each particle's distance (set as the camera moves).</summary>
    public Vector3 ViewPosition;

    /// <summary>Registers an emitter (load time) and returns its id.</summary>
    public short AddEmitter(in ParticleEmitter emitter)
    {
        if (EmitterCount >= MaxEmitters)
            throw new InvalidOperationException($"Out of emitter slots ({MaxEmitters}); raise {nameof(MaxEmitters)}.");
        var id = EmitterCount++;
        Emitters[id] = emitter;
        EmitterRandom[id] = InitialRandom(id);
        return id;
    }

    /// <summary>The start of emitter <paramref name="id"/>'s random sequence: the same every run.</summary>
    public static XorShiftRandom InitialRandom(short id) => new(unchecked(Seed * 65599 + id));
}

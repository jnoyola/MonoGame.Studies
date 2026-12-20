using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Threading;

namespace Study2.Game;

/// <summary>
/// Per-particle work spread over the CPU's cores as jobs on <see cref="ParallelWorkers"/>. The particle pool stays one array; each job takes fixed slices of it and touches only
/// its own particles, so the result is the same on any number of threads. What can't be split (spawning,
/// removing dead particles) stays on the game thread, which runs the jobs (Game.RenderPacket.cs). Parallel loops over particle arrays are
/// how engines run CPU particles (Unity's particle system jobs, IJobParticleSystemParallelFor; Niagara's
/// CPU emitters on the task graph). Jobs are made once at load and reused: no per-frame allocation.
/// </summary>
public partial class Game
{
    /// <summary>Particles per job slice: large enough that scheduling is a small part of the work.</summary>
    private const int ParticlesPerJob = 2048;

    /// <summary>Ribbon strips per simulation slice: most reserved strips are empty at any moment, so slices are wide.</summary>
    private const int StripsPerJob = 256;

    /// <summary>Fewest strips worth a ribbon-building slice of its own.</summary>
    private const int MinStripsPerBuildSlice = 16;

    private ParallelWorkers? _workers;
    private readonly bool[] _particleAlive = new bool[MaxParticles];
    private SimulateParticlesJob? _simulateJob;
    private BuildSpritesJob? _buildSpritesJob;
    private SimulateRibbonsJob? _simulateRibbonsJob;
    private BuildRibbonsJob? _buildRibbonsJob;

    private void CreateJobs()
    {
        _workers = new ParallelWorkers(name: "Particles");   // one thread per core, counting the game thread
        _simulateJob = new SimulateParticlesJob(this);
        _buildSpritesJob = new BuildSpritesJob(this);
        _simulateRibbonsJob = new SimulateRibbonsJob(this);
        _buildRibbonsJob = new BuildRibbonsJob(this);
    }

    private void DisposeJobs()
    {
        _workers?.Dispose();
        _workers = null;
    }

    /// <summary>Runs <paramref name="job"/> over <paramref name="count"/> items in slices, and waits for it.</summary>
    private void RunJob(SlicedJob job, int count)
    {
        job.Count = count;
        var slices = (count + job.SliceSize - 1) / job.SliceSize;
        if (_workers is null)
        {
            for (int slice = 0; slice < slices; ++slice)
                job.RunSlice(slice);
            return;
        }
        _workers.Run(job, slices);
    }

    /// <summary>A job over a range of items (particles, strips), one slice of <see cref="SliceSize"/> per index.</summary>
    private abstract class SlicedJob(Game game, int sliceSize) : ISlicedWork
    {
        protected Game Game { get; } = game;
        public int SliceSize { get; set; } = sliceSize;
        public int Count { get; set; }

        public void RunSlice(int slice)
        {
            var start = slice * SliceSize;
            Run(start, Math.Min(start + SliceSize, Count));
        }

        protected abstract void Run(int start, int end);
    }

    /// <summary>Ages, moves and evaluates every particle; marks which survive.</summary>
    private sealed class SimulateParticlesJob(Game game) : SlicedJob(game, ParticlesPerJob)
    {
        public float DeltaTime { get; set; }

        protected override void Run(int start, int end)
        {
            var game = Game;
            for (int i = start; i < end; ++i)
                game._particleAlive[i] = game.StepParticle(ref game._particles[i], DeltaTime);
        }
    }

    /// <summary>
    /// Writes each gathered particle's vertex at its own place in the upload (<see cref="_bucketedParticles"/>
    /// order: batch by batch, back to front), so slices never overlap.
    /// </summary>
    private sealed class BuildSpritesJob(Game game) : SlicedJob(game, ParticlesPerJob)
    {
        protected override void Run(int start, int end)
        {
            var game = Game;
            var vertices = game._preparePacket.SpriteVertices;
            for (int k = start; k < end; ++k)
            {
                var batch = game._bucketedBatch[k];
                if (!game._batchIsSprite[batch])
                    continue;
                ref readonly var emitter = ref game._particleEmitters[game._batchFirstEmitter[batch]];
                ref readonly var particle = ref game._particles[game._bucketedParticles[k]];
                var age = MathF.Min(particle.Age / particle.Lifetime, 1f);
                vertices[k] = new ParticleVertex
                {
                    Position = particle.Position,
                    Orientation = particle.Orientation,
                    Rotation = particle.Rotation,
                    Size = particle.Size,
                    Color = particle.Color,
                    EdgeHardness = emitter.EdgeHardness,
                    Erosion = new Vector4(emitter.Erosion.Evaluate(age), particle.Seed, emitter.NoiseStrength, emitter.NoiseScale),
                    Heat = emitter.HeatBands || emitter.Incandescence > 0f ? emitter.Heat.Evaluate(age) : 0f,
                    VolumeCenter = emitter.Lit && emitter.VolumeNormalShape != VolumeNormalShape.None
                        ? game._particleEmitters[particle.EmitterId].Position
                        : default,
                    Material = new Vector4(batch, (float)emitter.OrientationMode, game._batchCutouts[batch].X, game._batchCutouts[batch].Y),
                };
                if (emitter.SingleLayer)
                    game._particleSortKeys[k] = (ulong)BitConverter.SingleToUInt32Bits(MathF.Max(particle.Age / particle.Lifetime, 0f)) << 32 | (uint)k;
            }
        }
    }

    /// <summary>Steps every ribbon strip's points and drops the expired ones from its tail (strips are independent).</summary>
    private sealed class SimulateRibbonsJob(Game game) : SlicedJob(game, StripsPerJob)
    {
        public float DeltaTime { get; set; }

        protected override void Run(int start, int end)
        {
            for (int strip = start; strip < end; ++strip)
                Game.StepRibbonStrip(strip, DeltaTime);
        }
    }

    /// <summary>
    /// Builds the frame's ribbon strips, each into the range laid out for it; a slice per index, each with
    /// its own scratch, so slices never share memory.
    /// </summary>
    private sealed class BuildRibbonsJob(Game game) : SlicedJob(game, 1)
    {
        protected override void Run(int start, int end) =>
            Game.BuildRibbonWork(start, end, Game._ribbonScratch[start / SliceSize]);
    }
}

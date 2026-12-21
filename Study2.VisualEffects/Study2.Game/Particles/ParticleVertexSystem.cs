using Microsoft.Xna.Framework;
using Study2.Game.Threading;

namespace Study2.Game.Particles;

/// <summary>
/// The frame's sprite vertices and mesh instances, built into the render packet for one upload each (game
/// thread), from the runs <see cref="DrawOrderSystem"/> ordered: sprite vertices in parallel, each particle
/// at its own place in the gathered order (run by run, back to front); mesh instances per mesh run; and
/// which adjacent sprite runs share a draw (the shared sprite material lets sprites of any template draw
/// together). Ribbon vertices are <see cref="RibbonSystem"/>'s. No per-frame allocation.
/// </summary>
public sealed class ParticleVertexSystem
{
    private const int MaxMeshInstances = 16384;   // in one run

    private readonly ParticleStore _particles;
    private readonly BatchStore _batches;
    private readonly ParticleDrawLists _drawLists;
    private readonly ParallelWorkers _workers;
    private readonly BuildSpritesJob _buildSpritesJob;

    // Single-layer runs' sort keys: the age fraction's bits (a non-negative float's bits order as it does)
    // above the sprite's place in the back-to-front order, so ties keep depth order and the result
    // doesn't depend on what else shares the run (Array.Sort isn't stable).
    private readonly ulong[] _singleLayerKeys = new ulong[ParticleStore.MaxParticles];

    /// <summary>Mesh instances left out of the frame prepared last: over a run's or the frame's budget.</summary>
    public int MeshInstancesDropped { get; private set; }

    public ParticleVertexSystem(ParticleStore particles, BatchStore batches, ParticleDrawLists drawLists, ParallelWorkers workers)
    {
        _particles = particles;
        _batches = batches;
        _drawLists = drawLists;
        _workers = workers;
        _buildSpritesJob = new BuildSpritesJob(this);
    }

    /// <summary>
    /// Builds every sprite run's vertices (the distortion pass's too) in parallel into <paramref name="packet"/>,
    /// each particle at its place in the gathered order, for one upload. Mesh and ribbon runs leave their
    /// places unused. Also each run's volume normal, centred on the run's first emitter as it stands this
    /// frame (its batch's settings).
    /// </summary>
    public void BuildSprites(ParticlePacket packet)
    {
        var drawLists = _drawLists;
        var batches = _batches;
        var emitters = _particles.Emitters;
        var runCount = drawLists.RunCount;
        var runBucketStart = drawLists.RunBucketStart;
        for (int run = 0; run < runCount; ++run)
        {
            var batch = drawLists.RunBatch[run];
            packet.RunVertexStart[run] = runBucketStart[run];
            packet.RunVertexCount[run] = batches.BatchIsSprite[batch] ? runBucketStart[run + 1] - runBucketStart[run] : 0;
            ref readonly var settings = ref batches.RenderSettings[batch];
            packet.RunVolumeNormal[run] = settings.Lit && settings.VolumeNormalShape != VolumeNormalShape.None
                ? new Vector4(emitters[drawLists.RunEmitters[drawLists.RunEmitterStart[run]]].Position, settings.VolumeNormalRadius)
                : Vector4.Zero;
        }
        var total = runBucketStart[runCount];
        _buildSpritesJob.Vertices = packet.SpriteVertices;
        _buildSpritesJob.Run(_workers, total);
        // Single-layer runs: the first particle drawn at a pixel claims it, so draw the youngest (most
        // opaque) first. Old, faded puffs then only show where nothing newer is.
        for (int run = 0; run < runCount; ++run)
        {
            var count = packet.RunVertexCount[run];
            if (count > 1 && emitters[batches.BatchFirstEmitter[drawLists.RunBatch[run]]].SingleLayer)
                Array.Sort(_singleLayerKeys, packet.SpriteVertices, packet.RunVertexStart[run], count);
        }
        packet.SpriteVertexCount = total;
        packet.HasDistortion = false;
        for (int run = 0; run < runCount && !packet.HasDistortion; ++run)
            packet.HasDistortion = drawLists.RunPass[run] == RunPass.Distortion && packet.RunVertexCount[run] > 0;
    }

    /// <summary>
    /// Marks which translucent runs draw with the run before them (after the vertices are built): plain
    /// sprite runs next to each other in the order, whose vertices are therefore next to each other too.
    /// Counts the translucent draws for the HUD.
    /// </summary>
    public void MarkJoinedRuns(ParticlePacket packet)
    {
        var drawLists = _drawLists;
        var plain = _batches.BatchIsPlainSprite;
        var drawCount = 0;
        for (int run = 0; run < drawLists.RunCount; ++run)
        {
            var joins = run > 0
                && drawLists.RunPass[run] == drawLists.RunPass[run - 1]
                && plain[drawLists.RunBatch[run]] && plain[drawLists.RunBatch[run - 1]]
                && packet.RunVertexStart[run] == packet.RunVertexStart[run - 1] + packet.RunVertexCount[run - 1];
            packet.RunJoinsPrevious[run] = joins;
            if (drawLists.RunPass[run] == RunPass.Translucent && !joins)
                ++drawCount;
        }
        packet.TranslucentRuns = drawCount;
    }

    /// <summary>
    /// Gathers every mesh run's particles into <paramref name="packet"/>: per particle a rotation, scale and
    /// variant, in the run's particle order. Distortion runs never draw meshes and are skipped.
    /// </summary>
    public void BuildMeshInstances(ParticlePacket packet)
    {
        var drawLists = _drawLists;
        var pool = _particles.Particles;
        var cursor = 0;
        MeshInstancesDropped = 0;
        for (int run = 0; run < drawLists.RunCount; ++run)
        {
            packet.RunMeshStart[run] = cursor;
            packet.RunMeshCount[run] = 0;
            var batch = drawLists.RunBatch[run];
            if (_batches.BatchMesh[batch] is not { } meshSet || drawLists.RunPass[run] == RunPass.Distortion)
                continue;
            ref readonly var emitter = ref _particles.Emitters[_batches.BatchFirstEmitter[batch]];
            var variantCount = Math.Min(meshSet.VariantCount, ParticleMeshSet.MaxVariants);
            var budget = Math.Min(MaxMeshInstances, ParticlePacket.MeshInstanceCapacity - cursor);
            int n = 0;
            var end = drawLists.RunBucketStart[run + 1];
            for (int k = drawLists.RunBucketStart[run]; k < end; ++k)
            {
                if (n == budget)
                {
                    MeshInstancesDropped += end - k;
                    break;
                }
                ref readonly var particle = ref pool[drawLists.BucketedParticles[k]];
                // Per-particle tumble axis and variant come from the particle seed (deterministic, no extra state).
                var s = particle.Seed;
                Quaternion rotation;
                if (emitter.MeshOrientation == MeshOrientation.AlongDirection)
                {
                    // Roll about local up, then turn local up onto the emission direction.
                    rotation = Quaternion.CreateFromAxisAngle(Vector3.Up, particle.Rotation);
                    var d = particle.Direction;
                    var cos = Vector3.Dot(Vector3.Up, d);
                    var turn = Vector3.Cross(Vector3.Up, d);
                    if (turn.LengthSquared() > 1e-8f)
                        rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(turn), MathF.Acos(Math.Clamp(cos, -1f, 1f))) * rotation;
                    else if (cos < 0f)
                        rotation = Quaternion.CreateFromAxisAngle(Vector3.Right, MathF.PI) * rotation;
                }
                else
                {
                    var axis = new Vector3(MathF.Sin(s * 1.7f + 0.3f), MathF.Sin(s * 2.9f + 1.1f), MathF.Sin(s * 4.3f + 2.3f));
                    axis = axis.LengthSquared() > 1e-4f ? Vector3.Normalize(axis) : Vector3.Up;
                    rotation = Quaternion.CreateFromAxisAngle(axis, particle.Rotation);
                }
                packet.MeshInstances[cursor + n] = new MeshParticleVertex
                {
                    Position = particle.Position,
                    Rotation = rotation,
                    Scale = new Vector3(particle.Size.X, particle.Size.Y, particle.Size.X),
                    Color = particle.Color,
                    Variant = (int)(s * 9.7f) % variantCount,
                };
                ++n;
            }
            packet.RunMeshCount[run] = n;
            cursor += n;
        }
        packet.MeshInstanceCount = cursor;
    }

    /// <summary>
    /// Writes each gathered particle's vertex at its own place in the upload (the gathered order: batch by
    /// batch, back to front), so slices never overlap.
    /// </summary>
    private sealed class BuildSpritesJob(ParticleVertexSystem system) : SlicedJob(ParticleSimulationSystem.ParticlesPerJob)
    {
        public ParticleVertex[] Vertices { get; set; } = [];

        protected override void Run(int start, int end)
        {
            var vertices = Vertices;
            var emitters = system._particles.Emitters;
            var pool = system._particles.Particles;
            var batches = system._batches;
            var isSprite = batches.BatchIsSprite;
            var firstEmitter = batches.BatchFirstEmitter;
            var cutouts = batches.BatchCutouts;
            var bucketedBatch = system._drawLists.BucketedBatch;
            var bucketed = system._drawLists.BucketedParticles;
            var keys = system._singleLayerKeys;
            for (int k = start; k < end; ++k)
            {
                var batch = bucketedBatch[k];
                if (!isSprite[batch])
                    continue;
                ref readonly var emitter = ref emitters[firstEmitter[batch]];
                ref readonly var particle = ref pool[bucketed[k]];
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
                        ? emitters[particle.EmitterId].Position
                        : default,
                    Material = new Vector4(batch, (float)emitter.OrientationMode, cutouts[batch].X, cutouts[batch].Y),
                };
                if (emitter.SingleLayer)
                    keys[k] = (ulong)BitConverter.SingleToUInt32Bits(MathF.Max(particle.Age / particle.Lifetime, 0f)) << 32 | (uint)k;
            }
        }
    }
}

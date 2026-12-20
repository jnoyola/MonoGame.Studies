using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>
/// Draw batching. Every emitter belongs to a batch: the emitters registered from the same template (the
/// same emitter of the same kind of effect, in every place that effect stands) share one, so a crowd of
/// a hundred fireballs can draw each of its emitters once, not a hundred times. Where translucent
/// instances must keep their back-to-front order, a batch draws in several runs (Game.DrawOrder.cs), each
/// with its particles back to front. One effect alone has one emitter per batch, so it draws exactly as
/// unbatched. Batching by material and render state is how every engine cuts draw calls
/// (Unity's dynamic and SRP batching, Unreal's instanced draws; Niagara draws each emitter's renderer
/// once for all its particles).
/// </summary>
public partial class Game
{
    private readonly short[] _emitterBatch = new short[MaxEmitters];
    private readonly short[] _batchFirstEmitter = new short[MaxEmitters];   // whose settings the batch draws with
    private readonly short[] _batchDrawOrder = new short[MaxEmitters];
    private short _batchCount;

    /// <summary>
    /// Each batch's render settings: its first emitter as registered, copied once all are registered, so the
    /// render thread draws from these and never reads the live emitters the game thread is changing (the
    /// fields <see cref="SameRendering"/> compares are fixed at registration). The per-frame part, the volume
    /// normal's centre, goes through the render packet.
    /// </summary>
    private readonly ParticleEmitter[] _batchRenderSettings = new ParticleEmitter[MaxEmitters];

    // Each batch's emitters (ribbons draw per emitter), as ranges of one array; built after registration.
    private readonly int[] _batchEmitterStart = new int[MaxEmitters + 1];
    private readonly short[] _batchEmitters = new short[MaxEmitters];
    private bool _batchListsStale;

    private readonly int[] _batchBucketCursor = new int[MaxEmitters];   // scratch while listing

    // Each run's particles, gathered once a frame: run r's are _bucketedParticles[_runBucketStart[r] ..
    // _runBucketStart[r + 1]], indices into _particles, back to front (a counting sort: O(particles +
    // runs), no allocation).
    private readonly int[] _runBucketStart = new int[MaxRuns + 1];
    private readonly int[] _runBucketCursor = new int[MaxRuns];
    private readonly int[] _bucketedParticles = new int[MaxParticles];
    private readonly short[] _bucketedBatch = new short[MaxParticles];   // each gathered particle's batch
    private readonly short[] _particleEmitter = new short[MaxParticles]; // each pool particle's emitter, -1 if hidden

    // Each emitter drawn this frame: its effect is shown and it is active (SortParticlesBackToFront).
    private readonly bool[] _emitterShown = new bool[MaxEmitters];
    // The emitters of shown effects, which per-frame work visits (UpdateShownLists), and each instance's shown state.
    private readonly short[] _tickedEmitters = new short[MaxEmitters];
    private int _tickedEmitterCount;
    private readonly bool[] _instanceShown = new bool[MaxEmitters];
    private readonly bool[] _batchIsSprite = new bool[MaxEmitters];

    // Templates while effects register (load time only): the kind of effect being registered and how many
    // emitters it has registered so far, so the n-th emitter of every effect of a kind shares a batch.
    private readonly Dictionary<int, short> _templateBatches = [];
    private int _templateKind = -1;
    private int _templateOrdinal;

    /// <summary>Registers what <paramref name="create"/> registers as instances of <paramref name="kind"/>'s templates.</summary>
    private T AsTemplate<T>(ShowcaseEffect kind, Func<T> create)
    {
        _templateKind = (int)kind;
        _templateOrdinal = 0;
        _templateInstance = _instanceCount++;   // everything it registers is one effect instance
        var created = create();
        if (created is EffectSlot slot)
            slot.Instance = _templateInstance;
        _templateKind = -1;
        _templateInstance = -1;
        return created;
    }

    /// <summary>
    /// Puts a newly registered emitter into its template's batch, else into any batch that renders the
    /// same (so emitters that differ only in how they spawn and move, such as the rings of one effect,
    /// share draws), else a new batch.
    /// </summary>
    private void AssignBatch(short id, in ParticleEmitter emitter)
    {
        var key = _templateKind < 0 ? -1 : _templateKind * 4096 + _templateOrdinal++;
        var existing = (short)-1;
        if (key >= 0
            && _templateBatches.TryGetValue(key, out var templateBatch)
            && SameRendering(in _particleEmitters[_batchFirstEmitter[templateBatch]], in emitter))
        {
            existing = templateBatch;
        }
        else
        {
            existing = FindBatchRenderingAs(in emitter);
            if (existing >= 0 && key >= 0)
                _templateBatches.TryAdd(key, existing);
        }
        if (existing >= 0)
        {
            _emitterBatch[id] = existing;
        }
        else
        {
            var batch = _batchCount++;
            _batchFirstEmitter[batch] = id;
            _emitterBatch[id] = batch;
            if (key >= 0)
                _templateBatches.TryAdd(key, batch);
            // Into the draw order after every batch that sorts the same or lower (a stable insertion).
            var at = (int)batch;
            while (at > 0 && _particleEmitters[_batchFirstEmitter[_batchDrawOrder[at - 1]]].SortOrder > emitter.SortOrder)
            {
                _batchDrawOrder[at] = _batchDrawOrder[at - 1];
                --at;
            }
            _batchDrawOrder[at] = batch;
        }
        _batchListsStale = true;
    }

    /// <summary>
    /// A batch whose emitters render exactly as <paramref name="emitter"/> does, or -1 (load time; O(batches)).
    /// Single-layer emitters keep their own batches: each single-layer draw blends once as one layer, so
    /// merging two would flatten layers that the effect stacks.
    /// </summary>
    private short FindBatchRenderingAs(in ParticleEmitter emitter)
    {
        if (emitter.SingleLayer)
            return -1;
        for (short b = 0; b < _batchCount; ++b)
        {
            ref readonly var first = ref _particleEmitters[_batchFirstEmitter[b]];
            if (!first.SingleLayer && SameRendering(in first, in emitter))
                return b;
        }
        return -1;
    }

    /// <summary>
    /// Whether two emitters draw with the same settings, so one draw serves both: everything the draw
    /// reads from the emitter rather than the particle. A template's instances always do; this guards
    /// against a definition that varies them.
    /// </summary>
    private static bool SameRendering(in ParticleEmitter a, in ParticleEmitter b) =>
        a.OrientationMode == b.OrientationMode
        && a.TextureAsset == b.TextureAsset && a.TextureVariants == b.TextureVariants
        && a.MeshAsset == b.MeshAsset && a.MeshOrientation == b.MeshOrientation && a.MeshPivot == b.MeshPivot
        && a.TranslucentMesh == b.TranslucentMesh
        && Equals(a.Ribbon, b.Ribbon)
        && a.Emissive == b.Emissive && a.EmissiveOpacity == b.EmissiveOpacity && a.Distortion == b.Distortion
        && a.Lit == b.Lit && a.MaskBump == b.MaskBump && a.Specular == b.Specular && a.Smoothness == b.Smoothness
        && a.Transmission == b.Transmission && a.TransmissionAmbient == b.TransmissionAmbient && a.Reflectivity == b.Reflectivity
        && a.VolumeNormalShape == b.VolumeNormalShape && a.VolumeNormalRadius == b.VolumeNormalRadius && a.VolumeNormalAmount == b.VolumeNormalAmount
        && a.SoftDistance == b.SoftDistance && a.SingleLayer == b.SingleLayer && a.SortOrder == b.SortOrder
        && a.HeatBands == b.HeatBands && a.Incandescence == b.Incandescence && a.HeatPalette.Equals(b.HeatPalette)
        && a.EdgeHardness == b.EdgeHardness && a.NoiseStrength == b.NoiseStrength && a.NoiseScale == b.NoiseScale
        && a.Erosion.Equals(b.Erosion) && a.Heat.Equals(b.Heat);

    /// <summary>Lists each batch's emitters and copies its render settings, once registration is done (load time).</summary>
    private void UpdateBatchLists()
    {
        if (!_batchListsStale)
            return;
        _batchListsStale = false;
        for (int b = 0; b < _batchCount; ++b)
            _batchRenderSettings[b] = _particleEmitters[_batchFirstEmitter[b]];
        Array.Clear(_batchEmitterStart, 0, _batchCount + 1);
        for (int id = 0; id < _nextEmitterId; ++id)
            ++_batchEmitterStart[_emitterBatch[id] + 1];
        for (int b = 0; b < _batchCount; ++b)
            _batchEmitterStart[b + 1] += _batchEmitterStart[b];
        Array.Copy(_batchEmitterStart, _batchBucketCursor, _batchCount);
        for (short id = 0; id < _nextEmitterId; ++id)
            _batchEmitters[_batchBucketCursor[_emitterBatch[id]]++] = id;
        UpdateInstanceLists();
    }

    /// <summary>
    /// Gathers each run's particles into its range of <see cref="_bucketedParticles"/>, back to front,
    /// from the compact emitter numbers <see cref="SortParticlesBackToFront"/> recorded (reading the large
    /// particles in sorted order would jump around memory). Particles of hidden emitters
    /// (<see cref="ParticleEmitter.IsActive"/> off) are left out.
    /// </summary>
    private void BucketParticlesByRun()
    {
        var runs = _runCount;
        var count = _activeParticleCount;
        Array.Clear(_runBucketStart, 0, runs + 1);
        var particleRun = _sortKeysScratch;   // free after the sort: each pool particle's run + 1 (0: none)
        for (int i = 0; i < count; ++i)
        {
            var emitter = _particleEmitter[i];
            var run = emitter < 0 ? -1 : _emitterRun[emitter];
            particleRun[i] = (uint)(run + 1);
            ++_runBucketStart[run + 1];   // none: counted in a slot before run 0
        }
        _runBucketStart[0] = 0;
        for (int r = 0; r < runs; ++r)
            _runBucketStart[r + 1] += _runBucketStart[r];
        Array.Copy(_runBucketStart, _runBucketCursor, runs);
        for (int k = 0; k < count; ++k)
        {
            var i = _sortedParticles[k];
            var run = (int)particleRun[i] - 1;
            if (run < 0)
                continue;
            var at = _runBucketCursor[run]++;
            _bucketedParticles[at] = i;
            _bucketedBatch[at] = _runBatch[run];
        }
    }

    // The pool's particles back to front: indices sorted by distance from the camera, far first. The
    // particles stay where they are (sorting the ~170-byte particles themselves moved far more memory).
    private readonly uint[] _sortKeys = new uint[MaxParticles];
    private readonly uint[] _sortKeysScratch = new uint[MaxParticles];
    private readonly int[] _sortedParticles = new int[MaxParticles];
    private readonly int[] _sortedParticlesScratch = new int[MaxParticles];

    /// <summary>
    /// Sorts the pool back to front into <see cref="_sortedParticles"/>: a least-significant-digit radix
    /// sort on the squared distance's bits (a non-negative float's bits order as the float does), four
    /// passes of eight bits. O(n), stable, no allocation; the standard sort for particle depth order
    /// (GPU radix sorts in Niagara and in AMD's FidelityFX Parallel Sort; Terdiman, "Radix Sort Revisited").
    /// </summary>
    private void SortParticlesBackToFront()
    {
        // Each emitter's visibility, read once into a compact array rather than from the (large) emitter
        // for every particle.
        Array.Clear(_emitterShown, 0, _nextEmitterId);
        for (int k = 0; k < _tickedEmitterCount; ++k)
        {
            var id = _tickedEmitters[k];
            _emitterShown[id] = _particleEmitters[id].IsActive;
        }
        ResetEmitterBounds();
        var count = _activeParticleCount;
        var keys = _sortKeys;
        var order = _sortedParticles;
        for (int i = 0; i < count; ++i)
        {
            ref readonly var particle = ref _particles[i];
            keys[i] = ~BitConverter.SingleToUInt32Bits(particle.DistanceSquared);   // inverted: far first
            order[i] = i;
            // While the particle is at hand (read in order): its emitter, or -1 if hidden, and the
            // emitter's bounds, for ordering the draws.
            var emitter = particle.EmitterId;
            if (_emitterShown[emitter])
            {
                _particleEmitter[i] = emitter;
                AddToBounds(emitter, particle.Position);
            }
            else
            {
                _particleEmitter[i] = -1;
            }
        }
        var keysOut = _sortKeysScratch;
        var orderOut = _sortedParticlesScratch;
        Span<int> offsets = stackalloc int[256];
        for (int shift = 0; shift < 32; shift += 8)
        {
            offsets.Clear();
            for (int i = 0; i < count; ++i)
                ++offsets[(int)(keys[i] >> shift) & 0xFF];
            var sum = 0;
            for (int digit = 0; digit < 256; ++digit)
            {
                var digitCount = offsets[digit];
                offsets[digit] = sum;
                sum += digitCount;
            }
            for (int i = 0; i < count; ++i)
            {
                var at = offsets[(int)(keys[i] >> shift) & 0xFF]++;
                keysOut[at] = keys[i];
                orderOut[at] = order[i];
            }
            (keys, keysOut) = (keysOut, keys);
            (order, orderOut) = (orderOut, order);
        }
        // Four passes swap the arrays back, so the result is in _sortedParticles.
    }

    /// <summary>
    /// Builds every sprite run's vertices (the distortion pass's too) in parallel into the render packet,
    /// each particle at its place in the gathered order (run by run, back to front), for one upload. Mesh
    /// and ribbon runs leave their places unused. Also each run's volume normal, from its batch's first
    /// emitter as it stands this frame.
    /// </summary>
    private void BuildSpriteVertices()
    {
        var packet = _preparePacket;
        for (short batch = 0; batch < _batchCount; ++batch)
        {
            var first = _batchFirstEmitter[batch];
            _batchIsSprite[batch] = _particleEmitters[first].Ribbon is null && _emitterMeshes[first] is null;
        }
        for (int run = 0; run < _runCount; ++run)
        {
            packet.RunVertexStart[run] = _runBucketStart[run];
            packet.RunVertexCount[run] = _batchIsSprite[_runBatch[run]] ? _runBucketStart[run + 1] - _runBucketStart[run] : 0;
            ref readonly var emitter = ref _particleEmitters[_batchFirstEmitter[_runBatch[run]]];
            packet.RunVolumeNormal[run] = emitter.Lit && emitter.VolumeNormalShape != VolumeNormalShape.None
                ? new Vector4(emitter.Position, emitter.VolumeNormalRadius)
                : Vector4.Zero;
        }
        var total = _runBucketStart[_runCount];
        RunJob(_buildSpritesJob!, total);
        // Single-layer runs: the first particle drawn at a pixel claims it, so draw the youngest (most
        // opaque) first. Old, faded puffs then only show where nothing newer is.
        for (int run = 0; run < _runCount; ++run)
        {
            var count = packet.RunVertexCount[run];
            if (count > 1 && _particleEmitters[_batchFirstEmitter[_runBatch[run]]].SingleLayer)
                Array.Sort(_particleSortKeys, packet.SpriteVertices, packet.RunVertexStart[run], count);
        }
        packet.SpriteVertexCount = total;
        packet.HasDistortion = false;
        for (int run = 0; run < _runCount && !packet.HasDistortion; ++run)
            packet.HasDistortion = _runPass[run] == RunPass.Distortion && packet.RunVertexCount[run] > 0;
    }
}

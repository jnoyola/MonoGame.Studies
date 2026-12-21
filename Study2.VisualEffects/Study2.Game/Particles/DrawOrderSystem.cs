using Microsoft.Xna.Framework;
using Study2.Game.Effects;

namespace Study2.Game.Particles;

/// <summary>
/// Draw order for the frame's particles, into <see cref="ParticleDrawLists"/> (game thread). The pool is sorted
/// back to front, which also finds which emitters are shown and each one's bounds. Translucency blends in
/// the order it draws, so effects must draw back to front: each effect instance (the emitters registered
/// together as one effect) is placed by the distance to the centre of its particles' bounds, and its
/// emitters draw in their <see cref="ParticleEmitter.SortOrder"/> within it, as Unity sorts transparent
/// renderers and Unreal sorts translucent primitives, with Niagara's Sort Order Hint inside a system. The
/// ordered draws are then merged into runs, one draw per run: consecutive draws of one batch draw together,
/// as Unity batches adjacent transparent draws. Opaque meshes (depth-tested) and distortion (additive)
/// don't depend on order and keep one run per template. Last, each run's particles are gathered, back to
/// front. No per-frame allocation.
/// </summary>
public sealed class DrawOrderSystem(ParticleStore particles, RibbonStore ribbons, BatchStore batches, EffectStore effects, ParticleDrawLists drawLists)
{
    private const int MaxEmitters = ParticleStore.MaxEmitters;
    private const int MaxParticles = ParticleStore.MaxParticles;

    // The pool's particles back to front: indices sorted by distance from the camera, far first. The
    // particles stay where they are (sorting the ~170-byte particles themselves moved far more memory).
    private readonly uint[] _sortKeys = new uint[MaxParticles];
    private readonly uint[] _sortKeysScratch = new uint[MaxParticles];
    private readonly int[] _sortedParticles = new int[MaxParticles];
    private readonly int[] _sortedParticlesScratch = new int[MaxParticles];

    // The instances with something to draw, far to near; then the translucent draws, one per emitter with
    // something to draw, in order.
    private readonly float[] _instanceKey = new float[MaxEmitters];
    private readonly int[] _instanceOrder = new int[MaxEmitters];
    private readonly short[] _itemEmitter = new short[MaxEmitters];

    private readonly int[] _runBucketCursor = new int[ParticleDrawLists.MaxRuns];

    /// <summary>
    /// The frame's draw order, into the draw store and <paramref name="packet"/>: the pool sorted back to
    /// front, the emitters' bounds, the runs, and each run's particles.
    /// </summary>
    public void Order(ParticlePacket packet)
    {
        SortBackToFront();
        AddRibbonBounds();
        OrderRuns(packet);
        BucketParticlesByRun();
    }

    /// <summary>
    /// Sorts the pool back to front into <see cref="_sortedParticles"/>: a least-significant-digit radix
    /// sort on the squared distance's bits (a non-negative float's bits order as the float does), four
    /// passes of eight bits. O(n), stable, no allocation; the standard sort for particle depth order
    /// (GPU radix sorts in Niagara and in AMD's FidelityFX Parallel Sort; Terdiman, "Radix Sort Revisited").
    /// While each particle is at hand, records its emitter (or -1 if hidden) and grows its emitter's bounds.
    /// </summary>
    private void SortBackToFront()
    {
        var emitters = particles.Emitters;
        var shown = drawLists.EmitterShown;
        var live = effects.LiveEmitters;
        // Each emitter's visibility, read once into a compact array rather than from the (large) emitter
        // for every particle.
        Array.Clear(shown, 0, particles.EmitterCount);
        for (int k = 0; k < effects.LiveEmitterCount; ++k)
        {
            var id = live[k];
            shown[id] = emitters[id].IsActive;
        }
        // Each live emitter's bounds start empty (others' are stale: check EmitterShown first).
        for (int k = 0; k < effects.LiveEmitterCount; ++k)
        {
            var id = live[k];
            drawLists.EmitterMin[id] = new Vector3(float.MaxValue);
            drawLists.EmitterMax[id] = new Vector3(float.MinValue);
        }
        var count = particles.ActiveCount;
        var pool = particles.Particles;
        var particleEmitter = drawLists.ParticleEmitter;
        var keys = _sortKeys;
        var order = _sortedParticles;
        for (int i = 0; i < count; ++i)
        {
            ref readonly var particle = ref pool[i];
            keys[i] = ~BitConverter.SingleToUInt32Bits(particle.DistanceSquared);   // inverted: far first
            order[i] = i;
            var emitter = particle.EmitterId;
            if (shown[emitter])
            {
                particleEmitter[i] = emitter;
                drawLists.AddToBounds(emitter, particle.Position);
            }
            else
            {
                particleEmitter[i] = -1;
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

    /// <summary>Ribbon emitters' bounds: each live strip's ends (and the emitter, while a strip is attached).</summary>
    private void AddRibbonBounds()
    {
        var emitters = particles.Emitters;
        for (int k = 0; k < effects.LiveEmitterCount; ++k)
        {
            var id = effects.LiveEmitters[k];
            ref readonly var emitter = ref emitters[id];
            if (emitter.Ribbon is not { } ribbon || !drawLists.EmitterShown[id])
                continue;
            var firstStrip = ribbons.EmitterFirstStrip[id];
            for (int i = 0; i < ribbon.Strips; ++i)
            {
                var strip = firstStrip + i;
                var count = ribbons.StripCount[strip];
                if (count == 0)
                    continue;
                var start = ribbons.StripStart[strip];
                var tail = ribbons.StripTail[strip];
                drawLists.AddToBounds(id, ribbons.Points[start + tail].Position);
                drawLists.AddToBounds(id, ribbons.Points[start + (tail + count - 1) % ribbons.StripCapacity[strip]].Position);
                if (ribbons.StripAttached[strip])
                    drawLists.AddToBounds(id, emitter.Position);
            }
        }
    }

    /// <summary>
    /// Orders this frame's particle draws into runs (see the class summary) and records each emitter's run
    /// (-1: not drawn). Needs the emitters' bounds.
    /// </summary>
    private void OrderRuns(ParticlePacket packet)
    {
        var runCount = 0;
        var runEmitters = 0;
        var emitterRun = drawLists.EmitterRun;
        var runEmitterList = drawLists.RunEmitters;
        Array.Fill(emitterRun, (short)-1, 0, particles.EmitterCount);

        // One run per batch where order doesn't matter, of its live emitters with something to draw (the
        // buckets, kept up to date as effects come and go: EffectLifecycleSystem).
        for (int at = 0; at < batches.BatchCount; ++at)
        {
            var batch = batches.BatchDrawOrder[at];
            if (batches.BatchPass[batch] == RunPass.Translucent)
                continue;
            var run = (short)runCount;
            drawLists.RunBatch[run] = batch;
            drawLists.RunPass[run] = batches.BatchPass[batch];
            drawLists.RunEmitterStart[run] = runEmitters;
            var end = effects.BucketStart[batch] + effects.BucketCount[batch];
            for (int k = effects.BucketStart[batch]; k < end; ++k)
            {
                var id = effects.BucketEmitters[k];
                if (!drawLists.EmitterShown[id])
                    continue;
                runEmitterList[runEmitters++] = id;
                emitterRun[id] = run;
            }
            if (runEmitters > drawLists.RunEmitterStart[run])
                ++runCount;
        }

        // The instances with translucent draws, far to near by their bounds' centres.
        var viewPosition = particles.ViewPosition;
        var instances = 0;
        for (int n = 0; n < effects.LiveSlotCount; ++n)
        {
            var instance = effects.SlotInstance[effects.LiveSlots[n]];
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (int k = batches.InstanceEmitterStart[instance]; k < batches.InstanceEmitterStart[instance + 1]; ++k)
            {
                var id = batches.InstanceEmitters[k];
                if (!IsTranslucentDraw(id))
                    continue;
                min = Vector3.Min(min, drawLists.EmitterMin[id]);
                max = Vector3.Max(max, drawLists.EmitterMax[id]);
            }
            if (min.X > max.X)
                continue;
            _instanceKey[instances] = -Vector3.DistanceSquared((min + max) * 0.5f, viewPosition);
            _instanceOrder[instances++] = instance;
        }
        Array.Sort(_instanceKey, _instanceOrder, 0, instances);

        // Their draws, in order.
        var items = 0;
        for (int n = 0; n < instances; ++n)
        {
            var instance = _instanceOrder[n];
            for (int k = batches.InstanceEmitterStart[instance]; k < batches.InstanceEmitterStart[instance + 1]; ++k)
            {
                var id = batches.InstanceEmitters[k];
                if (IsTranslucentDraw(id))
                    _itemEmitter[items++] = id;
            }
        }

        // Runs: consecutive draws of one batch draw as one (their sprites interleaved by depth).
        var emitterBatch = batches.EmitterBatch;
        for (int i = 0; i < items; ++i)
        {
            var id = _itemEmitter[i];
            var batch = emitterBatch[id];
            if (i == 0 || emitterBatch[_itemEmitter[i - 1]] != batch)
            {
                drawLists.RunEmitterStart[runCount] = runEmitters;
                drawLists.RunBatch[runCount] = batch;
                drawLists.RunPass[runCount] = RunPass.Translucent;
                ++runCount;
            }
            runEmitterList[runEmitters++] = id;
            emitterRun[id] = (short)(runCount - 1);
        }
        drawLists.RunEmitterStart[runCount] = runEmitters;
        drawLists.RunCount = runCount;

        // The order, for the render thread.
        packet.RunCount = runCount;
        Array.Copy(drawLists.RunPass, packet.RunPass, runCount);
        Array.Copy(drawLists.RunBatch, packet.RunBatch, runCount);
    }

    private bool IsTranslucentDraw(short id) =>
        batches.BatchPass[batches.EmitterBatch[id]] == RunPass.Translucent && drawLists.EmitterShown[id] && drawLists.HasBounds(id);

    /// <summary>
    /// Gathers each run's particles into its range of <see cref="ParticleDrawLists.BucketedParticles"/>, back to front
    /// (a counting sort: O(particles + runs), no allocation), from the compact emitter numbers the sort
    /// recorded (reading the large particles in sorted order would jump around memory). Particles of hidden
    /// emitters are left out.
    /// </summary>
    private void BucketParticlesByRun()
    {
        var runs = drawLists.RunCount;
        var count = particles.ActiveCount;
        var runBucketStart = drawLists.RunBucketStart;
        var particleEmitter = drawLists.ParticleEmitter;
        var emitterRun = drawLists.EmitterRun;
        Array.Clear(runBucketStart, 0, runs + 1);
        var particleRun = _sortKeysScratch;   // free after the sort: each pool particle's run + 1 (0: none)
        for (int i = 0; i < count; ++i)
        {
            var emitter = particleEmitter[i];
            var run = emitter < 0 ? -1 : emitterRun[emitter];
            particleRun[i] = (uint)(run + 1);
            ++runBucketStart[run + 1];   // none: counted in a slot before run 0
        }
        runBucketStart[0] = 0;
        for (int r = 0; r < runs; ++r)
            runBucketStart[r + 1] += runBucketStart[r];
        Array.Copy(runBucketStart, _runBucketCursor, runs);
        var bucketed = drawLists.BucketedParticles;
        var bucketedBatch = drawLists.BucketedBatch;
        for (int k = 0; k < count; ++k)
        {
            var i = _sortedParticles[k];
            var run = (int)particleRun[i] - 1;
            if (run < 0)
                continue;
            var at = _runBucketCursor[run]++;
            bucketed[at] = i;
            bucketedBatch[at] = drawLists.RunBatch[run];
        }
    }

    /// <summary>
    /// The lit particles' bounds, for the lighting volume: the union of the lit emitters' bounds (from
    /// <see cref="Order"/>), padded by <paramref name="reach"/>; empty (min above max) if none.
    /// </summary>
    public void LitBounds(float reach, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        for (int k = 0; k < effects.LiveEmitterCount; ++k)
        {
            var id = effects.LiveEmitters[k];
            if (!drawLists.EmitterShown[id] || !particles.Emitters[id].Lit || !drawLists.HasBounds(id))
                continue;
            min = Vector3.Min(min, drawLists.EmitterMin[id]);
            max = Vector3.Max(max, drawLists.EmitterMax[id]);
        }
        if (min.X <= max.X)
        {
            min -= new Vector3(reach);
            max += new Vector3(reach);
        }
    }
}

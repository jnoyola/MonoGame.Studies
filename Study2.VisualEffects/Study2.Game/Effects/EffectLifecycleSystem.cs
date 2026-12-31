using Study2.Game.Particles;

namespace Study2.Game.Effects;

/// <summary>
/// Effects created and destroyed while the game runs, each one an Arch entity for as long as it lives
/// (<see cref="EffectStore"/>). What an effect needs that is costly to set up (its emitters, their batches,
/// ribbon storage, textures and meshes, and the effect object itself) is built at load as a pool of
/// instances per kind; spawning takes a free instance, resets its emitters, and creates its entity.
/// Stopping tags the entity <see cref="Stopping"/>: it emits nothing more and its particles play out, then
/// the entity is destroyed and the instance goes back to its pool. Cf. Niagara's component pool
/// (UNiagaraComponentPool: components prepared once, reset and reused, released automatically when the
/// system completes) and Deactivate (spawning stops, live particles finish); Unity's ObjectPool and
/// ParticleSystem.Stop(StopEmitting). An effect that plays to its end stops by itself
/// (<see cref="StopFinished"/>), so a one-shot can be spawned and forgotten. Callers hold an
/// <see cref="EffectHandle"/>, which stops referring to anything once its effect is over. A pool that runs dry takes back a stopping instance of its kind
/// early, cutting its particles short (cf. Niagara effect types' instance limits, which cull the oldest
/// instances). No allocation per frame; spawning, stopping and releasing allocate nothing.
/// <para>
/// The per-frame loops read flat lists of the live effects and their emitters, kept up to date here as
/// effects spawn, stop and are released (each change costs only that effect's emitters; a frame with no
/// changes costs nothing), so they never walk the world's chunks or rebuild anything per frame, however
/// many effects come and go. Removal moves the last entry into the gap, as Arch compacts its chunks.
/// </para>
/// </summary>
public sealed class EffectLifecycleSystem(EffectStore effects, ParticleStore particles, RibbonStore ribbons, BatchStore batches, ParticleDrawLists drawLists)
{
    private int[] _releasedSlots = [];   // scratch: stopping effects found finished

    /// <summary>Sizes the scratch once the pools are built (load time).</summary>
    public void Initialize() => _releasedSlots = new int[effects.SlotCount];

    /// <summary>
    /// Starts an effect of <paramref name="kind"/>: a free instance (or a stopping one taken back), its
    /// emitters as registered with no ribbon strip in progress, live as playing. Returns its handle, whose
    /// instance the caller places.
    /// </summary>
    public EffectHandle Spawn(int kind)
    {
        var slot = AcquireSlot(kind);
        var first = effects.SlotFirstEmitter[slot];
        var count = effects.SlotEmitterCount[slot];
        Array.Copy(effects.TemplateEmitters, effects.KindTemplateStart[kind], particles.Emitters, first, count);
        for (int k = 0; k < count; ++k)
        {
            var id = (short)(first + k);
            if (particles.Emitters[id].Ribbon is not null)
                ribbons.ResetEmitter(id);
        }
        effects.SlotEntity[slot] = effects.World.Create(new EffectInstance { Slot = slot });
        AddLive(slot);
        return new EffectHandle(slot, effects.SlotGeneration[slot]);
    }

    /// <summary>Whether the effect is still playing: not stopped, not finished, and its instance not reused since.</summary>
    public bool IsPlaying(EffectHandle effect) =>
        (uint)effect.Slot < (uint)effects.SlotCount
        && effects.SlotGeneration[effect.Slot] == effect.Generation
        && (uint)effects.SlotLivePosition[effect.Slot] < (uint)effects.PlayingSlotCount;

    /// <summary>
    /// Stops an effect: it emits nothing more, and its instance is released once its particles have died.
    /// Does nothing if it is no longer playing, so stopping twice, or after it finished, is harmless.
    /// </summary>
    public void Stop(EffectHandle effect)
    {
        if (IsPlaying(effect))
            StopSlot(effect.Slot);
    }

    /// <summary>
    /// Stops the playing effects that have played to their end, so they are released as any stopped effect
    /// is. <paramref name="instances"/>: each pooled instance's behaviour, by its index in the pools. Run
    /// after the effects' updates.
    /// </summary>
    public void StopFinished<T>(T[] instances) where T : IPooledEffect
    {
        // From the end: stopping one moves the last playing effect, already looked at, into its place.
        for (int i = effects.PlayingSlotCount - 1; i >= 0; --i)
        {
            var slot = effects.LiveSlots[i];
            if (instances[slot].HasFinished)
                StopSlot(slot);
        }
    }

    private void StopSlot(int slot)
    {
        effects.World.Add<Stopping>(effects.SlotEntity[slot]);
        MarkStopping(slot);
        var first = effects.SlotFirstEmitter[slot];
        for (int k = 0; k < effects.SlotEmitterCount[slot]; ++k)
            particles.Emitters[first + k].EmissionRate = 0f;
    }

    /// <summary>A free instance of <paramref name="kind"/>; if none, a stopping one taken back early.</summary>
    private int AcquireSlot(int kind)
    {
        if (effects.FreeSlotCount[kind] > 0)
            return effects.FreeSlots[kind][--effects.FreeSlotCount[kind]];
        var stolen = -1;
        foreach (ref var chunk in effects.World.Query(in effects.StoppingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count && stolen < 0; ++i)
                if (effects.SlotKind[instances[i].Slot] == kind)
                    stolen = instances[i].Slot;
            if (stolen >= 0)
                break;
        }
        if (stolen < 0)
            throw new InvalidOperationException($"No free instance of kind {kind}: raise its pool's capacity.");
        CutShort(stolen);
        End(stolen);
        return stolen;
    }

    /// <summary>Ends what a stopping effect left playing at once: its particles die in the next step, its ribbons are cleared.</summary>
    private void CutShort(int slot)
    {
        int first = effects.SlotFirstEmitter[slot], end = first + effects.SlotEmitterCount[slot];
        var pool = particles.Particles;
        for (int i = 0; i < particles.ActiveCount; ++i)
        {
            ref var particle = ref pool[i];
            if (particle.EmitterId >= first && particle.EmitterId < end)
                particle.Age = particle.Lifetime;
        }
        for (int id = first; id < end; ++id)
        {
            if (particles.Emitters[id].Ribbon is { } ribbon)
                ribbons.ClearEmitter((short)id, ribbon);
        }
    }

    /// <summary>
    /// Releases the stopping effects with nothing left to draw (by the emitter bounds of the frame prepared
    /// last, when they were live): destroys their entities and returns their instances to the pools.
    /// </summary>
    // TODO: whether an effect has finished is a simulation fact, not a draw one. Keep a live particle and
    // ribbon point count per emitter in ParticleStore (updated by compaction and the ribbon step) and test
    // that, so the bounds become per-frame draw data only. It can release an effect a frame earlier, so check
    // it against captures rather than expecting identical frames.
    public void ReleaseFinished()
    {
        var released = 0;
        foreach (ref var chunk in effects.World.Query(in effects.StoppingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                var slot = instances[i].Slot;
                var first = effects.SlotFirstEmitter[slot];
                var finished = true;
                for (int k = 0; k < effects.SlotEmitterCount[slot] && finished; ++k)
                    finished = !drawLists.HasBounds(first + k);
                if (finished)
                    _releasedSlots[released++] = slot;
            }
        }
        for (int r = 0; r < released; ++r)
        {
            var slot = _releasedSlots[r];
            End(slot);
            var kind = effects.SlotKind[slot];
            effects.FreeSlots[kind][effects.FreeSlotCount[kind]++] = slot;
        }
    }

    /// <summary>A stopping effect is over: out of the live lists, its entity destroyed and its handles no longer valid.</summary>
    private void End(int slot)
    {
        RemoveLive(slot);
        effects.World.Destroy(effects.SlotEntity[slot]);
        ++effects.SlotGeneration[slot];
    }

    /// <summary>A spawned effect into the live lists, as playing.</summary>
    private void AddLive(int slot)
    {
        // Into the first stopping place, that one moving to the end.
        var at = effects.PlayingSlotCount;
        if (effects.LiveSlotCount > at)
            PlaceLive(effects.LiveSlots[at], effects.LiveSlotCount);
        PlaceLive(slot, at);
        ++effects.PlayingSlotCount;
        ++effects.LiveSlotCount;
        var first = effects.SlotFirstEmitter[slot];
        for (int k = 0; k < effects.SlotEmitterCount[slot]; ++k)
        {
            var id = (short)(first + k);
            effects.EmitterLivePosition[id] = effects.LiveEmitterCount;
            effects.LiveEmitters[effects.LiveEmitterCount++] = id;
            AddToBucket(id);
        }
    }

    /// <summary>A playing effect to the stopping part of the live list (its emitters stay live while its particles play out).</summary>
    private void MarkStopping(int slot)
    {
        var last = --effects.PlayingSlotCount;
        PlaceLive(effects.LiveSlots[last], effects.SlotLivePosition[slot]);
        PlaceLive(slot, last);
    }

    /// <summary>A stopping effect out of the live lists, with its emitters.</summary>
    private void RemoveLive(int slot)
    {
        var last = --effects.LiveSlotCount;
        PlaceLive(effects.LiveSlots[last], effects.SlotLivePosition[slot]);
        effects.SlotLivePosition[slot] = -1;
        var first = effects.SlotFirstEmitter[slot];
        for (int k = 0; k < effects.SlotEmitterCount[slot]; ++k)
        {
            var id = (short)(first + k);
            var moved = effects.LiveEmitters[--effects.LiveEmitterCount];
            effects.LiveEmitters[effects.EmitterLivePosition[id]] = moved;
            effects.EmitterLivePosition[moved] = effects.EmitterLivePosition[id];
            RemoveFromBucket(id);
        }
    }

    private void PlaceLive(int slot, int at)
    {
        effects.LiveSlots[at] = slot;
        effects.SlotLivePosition[slot] = at;
    }

    private void AddToBucket(short id)
    {
        var batch = batches.EmitterBatch[id];
        if (!effects.BucketsBuilt || batches.BatchPass[batch] == RunPass.Translucent)
            return;
        var at = effects.BucketStart[batch] + effects.BucketCount[batch]++;
        effects.BucketEmitters[at] = id;
        effects.EmitterBucketPosition[id] = at;
    }

    private void RemoveFromBucket(short id)
    {
        var batch = batches.EmitterBatch[id];
        if (!effects.BucketsBuilt || batches.BatchPass[batch] == RunPass.Translucent)
            return;
        var moved = effects.BucketEmitters[effects.BucketStart[batch] + --effects.BucketCount[batch]];
        effects.BucketEmitters[effects.EmitterBucketPosition[id]] = moved;
        effects.EmitterBucketPosition[moved] = effects.EmitterBucketPosition[id];
    }

    /// <summary>
    /// Each order-independent batch's range of the buckets, then the live emitters into them (load time,
    /// once the batches are complete).
    /// </summary>
    public void BuildBuckets()
    {
        var batchCount = batches.BatchCount;
        Array.Clear(effects.BucketStart, 0, batchCount + 1);
        for (int id = 0; id < particles.EmitterCount; ++id)
            ++effects.BucketStart[batches.EmitterBatch[id] + 1];
        for (int b = 0; b < batchCount; ++b)
            effects.BucketStart[b + 1] += effects.BucketStart[b];
        Array.Clear(effects.BucketCount, 0, batchCount);
        effects.BucketsBuilt = true;
        for (int k = 0; k < effects.LiveEmitterCount; ++k)
            AddToBucket(effects.LiveEmitters[k]);
    }

    /// <summary>
    /// Rebuilds the live lists from the world (load time: around prewarming).
    /// <paramref name="everything"/>: every instance, as if all were playing.
    /// </summary>
    public void RebuildLiveLists(bool everything = false)
    {
        effects.LiveSlotCount = effects.PlayingSlotCount = effects.LiveEmitterCount = 0;
        Array.Fill(effects.SlotLivePosition, -1);
        Array.Clear(effects.BucketCount, 0, batches.BatchCount);
        if (everything)
        {
            for (int s = 0; s < effects.SlotCount; ++s)
                AddLive(s);
            return;
        }
        foreach (ref var chunk in effects.World.Query(in effects.PlayingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count; ++i)
                AddLive(instances[i].Slot);
        }
        foreach (ref var chunk in effects.World.Query(in effects.StoppingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                AddLive(instances[i].Slot);
                MarkStopping(instances[i].Slot);
            }
        }
    }
}

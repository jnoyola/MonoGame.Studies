using Arch.Core;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>
/// Effect pools: effects are created and destroyed while the game runs, each one an Arch entity for
/// as long as it lives. What an effect needs that is costly to set up (its emitters, their batches,
/// ribbon storage, textures and meshes, and the effect object itself) is built at load as a pool of
/// instances per kind; spawning takes a free instance, resets it and places it, and creates its entity.
/// Stopping tags the entity <see cref="Stopping"/>: it emits nothing more and its particles play out, then
/// the entity is destroyed and the instance goes back to its pool. Cf. Niagara's component pool
/// (UNiagaraComponentPool: components prepared once, reset and reused, released automatically when the
/// system completes) and Deactivate (spawning stops, live particles finish); Unity's ObjectPool and
/// ParticleSystem.Stop(StopEmitting). The per-frame loops visit only the live entities, found by query:
/// effects that aren't playing cost nothing. A pool that runs dry takes back a stopping instance of its
/// kind early, cutting its particles short (cf. Niagara effect types' instance limits, which cull the
/// oldest instances). No allocation per frame; spawning, stopping and releasing allocate nothing once the
/// entity archetypes exist.
/// <para>
/// The per-frame loops read flat lists of the live effects and their emitters, kept up to date as effects
/// spawn, stop and are released (each change costs only that effect's emitters; a frame with no changes
/// costs nothing), so they never walk the world's chunks or rebuild anything per frame, however many effects
/// come and go. Removal moves the last entry into the gap, as Arch compacts its chunks.
/// </para>
/// </summary>
public partial class Game
{
    /// <summary>A live effect: its instance's index in <see cref="_pool"/>.</summary>
    private struct EffectInstance
    {
        public int Slot;
    }

    /// <summary>Tag: stopped; emits nothing more, and goes back to its pool once its particles have died.</summary>
    private struct Stopping;

    private readonly World _world = World.Create();
    private readonly QueryDescription _playingQuery = new QueryDescription().WithAll<EffectInstance>().WithNone<Stopping>();
    private readonly QueryDescription _stoppingQuery = new QueryDescription().WithAll<EffectInstance, Stopping>();

    // Every instance, of every kind, built at load; each live one's entity.
    private EffectSlot[] _pool = [];
    private Entity[] _slotEntity = [];

    // Each kind's free instances, as a stack (the lowest index on top, so first spawns take the first built).
    private readonly int[][] _freeSlots = new int[EffectKindCount + 1][];
    private readonly int[] _freeSlotCount = new int[EffectKindCount + 1];

    // Each kind's emitters as registered (they are the same for every instance of a kind, built at the
    // origin): what a spawn resets its instance's emitters to.
    private ParticleEmitter[] _templateEmitters = [];
    private readonly int[] _kindTemplateStart = new int[EffectKindCount + 1];

    // The live effects, kept up to date: the playing ones first, then the stopping ones; each one's place
    // in the list (-1: not live). And all their emitters, each one's place in that list.
    private int[] _liveSlots = [];
    private int[] _slotLivePosition = [];
    private int _liveSlotCount;
    private int _playingSlotCount;
    private readonly short[] _liveEmitters = new short[MaxEmitters];
    private readonly int[] _emitterLivePosition = new int[MaxEmitters];
    private int _liveEmitterCount;

    // The live emitters of each order-independent batch (opaque meshes, distortion), kept up to date for the
    // draw order: batch b's are _bucketEmitters[_bucketStart[b] .. + _bucketCount[b]], each range as large as
    // the batch's registered emitters. Built once the batches' passes are known (load).
    private readonly int[] _bucketStart = new int[MaxEmitters + 1];
    private readonly int[] _bucketCount = new int[MaxEmitters];
    private readonly short[] _bucketEmitters = new short[MaxEmitters];
    private readonly int[] _emitterBucketPosition = new int[MaxEmitters];
    private bool _bucketsBuilt;

    private int[] _releasedSlots = [];   // scratch: stopping effects found finished

    /// <summary>
    /// Builds every kind's pool (load time): <paramref name="capacity"/>[kind] instances each, by
    /// <paramref name="create"/>, registered as instances of the kind's templates, a round of one of each
    /// kind at a time (so the first of each kind come first, in kind order).
    /// </summary>
    private void CreatePools(int[] capacity, Func<ShowcaseEffect, EffectSlot> create)
    {
        var total = 0;
        for (int kind = 1; kind <= EffectKindCount; ++kind)
            total += capacity[kind];
        _pool = new EffectSlot[total];
        _slotEntity = new Entity[total];
        _liveSlots = new int[total];
        _slotLivePosition = new int[total];
        Array.Fill(_slotLivePosition, -1);
        _releasedSlots = new int[total];
        var count = 0;
        var rounds = capacity.Max();
        for (int i = 0; i < rounds; ++i)
        {
            for (int kind = 1; kind <= EffectKindCount; ++kind)
            {
                if (i >= capacity[kind])
                    continue;
                var first = _nextEmitterId;
                var slot = AsTemplate((ShowcaseEffect)kind, () => create((ShowcaseEffect)kind));
                slot.FirstEmitter = first;
                slot.EmitterCount = _nextEmitterId - first;
                _pool[count++] = slot;
            }
        }

        // Each kind's emitters as its first instance registered them, and its free list.
        var templates = new List<ParticleEmitter>();
        for (int kind = 1; kind <= EffectKindCount; ++kind)
        {
            _freeSlots[kind] = new int[capacity[kind]];
            _freeSlotCount[kind] = 0;
        }
        for (int s = total - 1; s >= 0; --s)
        {
            var kind = (int)_pool[s].Kind;
            _freeSlots[kind][_freeSlotCount[kind]++] = s;
        }
        for (int kind = 1; kind <= EffectKindCount; ++kind)
        {
            _kindTemplateStart[kind] = templates.Count;
            if (capacity[kind] == 0)
                continue;
            var first = _pool[_freeSlots[kind][_freeSlotCount[kind] - 1]];
            for (int k = 0; k < first.EmitterCount; ++k)
                templates.Add(_particleEmitters[first.FirstEmitter + k]);
        }
        _templateEmitters = [.. templates];

        // Every entity the pools can have, through both archetypes and destroyed: the world's chunks and its
        // recycled ids are sized now, so spawning, stopping and releasing allocate nothing later.
        for (int s = 0; s < total; ++s)
            _slotEntity[s] = _world.Create(new EffectInstance { Slot = s });
        for (int s = 0; s < total; ++s)
            _world.Add<Stopping>(_slotEntity[s]);
        for (int s = 0; s < total; ++s)
            _world.Destroy(_slotEntity[s]);
        foreach (var slot in _pool)
        {
            if (slot.EmitterCount != _pool[_freeSlots[(int)slot.Kind][_freeSlotCount[(int)slot.Kind] - 1]].EmitterCount)
                throw new InvalidOperationException($"Instances of {slot.Kind} registered different emitters: a pooled kind must register the same ones every time.");
        }
    }

    /// <summary>Starts an effect of <paramref name="kind"/>, placed by <paramref name="place"/>; returns its instance.</summary>
    private int SpawnEffect(in EffectPlace place)
    {
        var kind = place.Kind;
        var slot = AcquireSlot(kind);
        var effect = _pool[slot];
        // Its emitters as registered, with no ribbon strip in progress.
        Array.Copy(_templateEmitters, _kindTemplateStart[(int)kind], _particleEmitters, effect.FirstEmitter, effect.EmitterCount);
        for (int k = 0; k < effect.EmitterCount; ++k)
        {
            var id = (short)(effect.FirstEmitter + k);
            if (_particleEmitters[id].Ribbon is not null)
            {
                _emitterActiveStrip[id] = -1;
                _emitterNextStrip[id] = 0;
            }
        }
        effect.Spawn(in place);
        _slotEntity[slot] = _world.Create(new EffectInstance { Slot = slot });
        AddLive(slot);
        return slot;
    }

    /// <summary>Stops a playing effect: it emits nothing more, and its instance is released once its particles have died.</summary>
    private void StopEffect(int slot)
    {
        _world.Add<Stopping>(_slotEntity[slot]);
        MarkStopping(slot);
        var effect = _pool[slot];
        for (int k = 0; k < effect.EmitterCount; ++k)
            _particleEmitters[effect.FirstEmitter + k].EmissionRate = 0f;
    }

    /// <summary>A free instance of <paramref name="kind"/>; if none, a stopping one taken back early.</summary>
    private int AcquireSlot(ShowcaseEffect kind)
    {
        var k = (int)kind;
        if (_freeSlotCount[k] > 0)
            return _freeSlots[k][--_freeSlotCount[k]];
        var stolen = -1;
        foreach (ref var chunk in _world.Query(in _stoppingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count && stolen < 0; ++i)
                if (_pool[instances[i].Slot].Kind == kind)
                    stolen = instances[i].Slot;
            if (stolen >= 0)
                break;
        }
        if (stolen < 0)
            throw new InvalidOperationException($"No free {kind} instance: raise its pool's capacity.");
        CutShort(_pool[stolen]);
        RemoveLive(stolen);
        _world.Destroy(_slotEntity[stolen]);
        return stolen;
    }

    /// <summary>Ends what a stopping effect left playing at once: its particles die in the next step, its ribbons are cleared.</summary>
    private void CutShort(EffectSlot effect)
    {
        int first = effect.FirstEmitter, end = first + effect.EmitterCount;
        for (int i = 0; i < _activeParticleCount; ++i)
        {
            ref var particle = ref _particles[i];
            if (particle.EmitterId >= first && particle.EmitterId < end)
                particle.Age = particle.Lifetime;
        }
        for (int id = first; id < end; ++id)
        {
            if (_particleEmitters[id].Ribbon is not { } ribbon)
                continue;
            for (int s = 0; s < ribbon.Strips; ++s)
            {
                _stripCount[_emitterFirstStrip[id] + s] = 0;
                _stripAttached[_emitterFirstStrip[id] + s] = false;
            }
            _emitterActiveStrip[id] = -1;
            _emitterNextStrip[id] = 0;
        }
    }

    /// <summary>
    /// Releases the stopping effects with nothing left to draw (by the emitter bounds of the frame prepared
    /// last, when they were live): destroys their entities and returns their instances to the pools.
    /// </summary>
    private void ReleaseFinishedEffects()
    {
        var released = 0;
        foreach (ref var chunk in _world.Query(in _stoppingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                var effect = _pool[instances[i].Slot];
                var finished = true;
                for (int k = 0; k < effect.EmitterCount && finished; ++k)
                    finished = !HasBounds(effect.FirstEmitter + k);
                if (finished)
                    _releasedSlots[released++] = instances[i].Slot;
            }
        }
        for (int r = 0; r < released; ++r)
        {
            var slot = _releasedSlots[r];
            RemoveLive(slot);
            _world.Destroy(_slotEntity[slot]);
            var kind = (int)_pool[slot].Kind;
            _freeSlots[kind][_freeSlotCount[kind]++] = slot;
        }
    }

    /// <summary>A spawned effect into the live lists, as playing.</summary>
    private void AddLive(int slot)
    {
        // Into the first stopping place, that one moving to the end.
        var at = _playingSlotCount;
        if (_liveSlotCount > at)
            PlaceLive(_liveSlots[at], _liveSlotCount);
        PlaceLive(slot, at);
        ++_playingSlotCount;
        ++_liveSlotCount;
        var effect = _pool[slot];
        for (int k = 0; k < effect.EmitterCount; ++k)
        {
            var id = (short)(effect.FirstEmitter + k);
            _emitterLivePosition[id] = _liveEmitterCount;
            _liveEmitters[_liveEmitterCount++] = id;
            AddToBucket(id);
        }
    }

    /// <summary>A playing effect to the stopping part of the live list (its emitters stay live while its particles play out).</summary>
    private void MarkStopping(int slot)
    {
        var last = --_playingSlotCount;
        PlaceLive(_liveSlots[last], _slotLivePosition[slot]);
        PlaceLive(slot, last);
    }

    /// <summary>A stopping effect out of the live lists, with its emitters.</summary>
    private void RemoveLive(int slot)
    {
        var last = --_liveSlotCount;
        PlaceLive(_liveSlots[last], _slotLivePosition[slot]);
        _slotLivePosition[slot] = -1;
        var effect = _pool[slot];
        for (int k = 0; k < effect.EmitterCount; ++k)
        {
            var id = (short)(effect.FirstEmitter + k);
            var moved = _liveEmitters[--_liveEmitterCount];
            _liveEmitters[_emitterLivePosition[id]] = moved;
            _emitterLivePosition[moved] = _emitterLivePosition[id];
            RemoveFromBucket(id);
        }
    }

    private void PlaceLive(int slot, int at)
    {
        _liveSlots[at] = slot;
        _slotLivePosition[slot] = at;
    }

    private void AddToBucket(short id)
    {
        var batch = _emitterBatch[id];
        if (!_bucketsBuilt || _batchPass[batch] == RunPass.Translucent)
            return;
        var at = _bucketStart[batch] + _bucketCount[batch]++;
        _bucketEmitters[at] = id;
        _emitterBucketPosition[id] = at;
    }

    private void RemoveFromBucket(short id)
    {
        var batch = _emitterBatch[id];
        if (!_bucketsBuilt || _batchPass[batch] == RunPass.Translucent)
            return;
        var moved = _bucketEmitters[_bucketStart[batch] + --_bucketCount[batch]];
        _bucketEmitters[_emitterBucketPosition[id]] = moved;
        _emitterBucketPosition[moved] = _emitterBucketPosition[id];
    }

    /// <summary>
    /// Each batch's pass and, for the order-independent ones, its range of the buckets, then the live
    /// emitters into them (load time, once registration, meshes and render settings are final).
    /// </summary>
    private void BuildBuckets()
    {
        for (short batch = 0; batch < _batchCount; ++batch)
        {
            var first = _batchFirstEmitter[batch];
            _batchPass[batch] = IsOpaqueMesh(first) ? RunPass.OpaqueMesh
                : _batchRenderSettings[batch].Distortion != 0f ? RunPass.Distortion
                : RunPass.Translucent;
        }
        Array.Clear(_bucketStart, 0, _batchCount + 1);
        for (int id = 0; id < _nextEmitterId; ++id)
            ++_bucketStart[_emitterBatch[id] + 1];
        for (int b = 0; b < _batchCount; ++b)
            _bucketStart[b + 1] += _bucketStart[b];
        Array.Clear(_bucketCount, 0, _batchCount);
        _bucketsBuilt = true;
        for (int k = 0; k < _liveEmitterCount; ++k)
            AddToBucket(_liveEmitters[k]);
    }

    /// <summary>
    /// Rebuilds the live lists from the world (load time: around prewarming).
    /// <paramref name="everything"/>: every instance, as if all were playing.
    /// </summary>
    private void RebuildLiveLists(bool everything = false)
    {
        _liveSlotCount = _playingSlotCount = _liveEmitterCount = 0;
        Array.Fill(_slotLivePosition, -1);
        Array.Clear(_bucketCount, 0, _batchCount);
        if (everything)
        {
            for (int s = 0; s < _pool.Length; ++s)
                AddLive(s);
            return;
        }
        foreach (ref var chunk in _world.Query(in _playingQuery).GetChunkIterator())
        {
            var instances = chunk.GetSpan<EffectInstance>();
            for (int i = 0; i < chunk.Count; ++i)
                AddLive(instances[i].Slot);
        }
        foreach (ref var chunk in _world.Query(in _stoppingQuery).GetChunkIterator())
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

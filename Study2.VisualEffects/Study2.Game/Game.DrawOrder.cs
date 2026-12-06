using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>How translucent particle draws are ordered between effects.</summary>
public enum ParticleDrawOrder
{
    /// <summary>
    /// By template only: each emitter template draws once for all its instances, in a fixed order. The
    /// fewest draws, but an effect behind another can draw over it.
    /// </summary>
    ByTemplate,

    /// <summary>
    /// By instance, back to front, merging only neighbours in that order that share a template (cf.
    /// Unity's transparent queue, sorted by distance and batched only between adjacent draws).
    /// </summary>
    ByInstance,
}

/// <summary>
/// Draw order for translucent particles. Translucency blends in the order it draws, so effects must draw
/// back to front: each effect instance (the emitters registered together as one effect) is placed by
/// the distance to the centre of its particles' bounds, and its emitters draw in their
/// <see cref="ParticleEmitter.SortOrder"/> within it, as Unity sorts transparent renderers and Unreal
/// sorts translucent primitives, with Niagara's Sort Order Hint inside a system. The ordered draws are
/// then merged into runs: consecutive draws of one template (see Game.Batches.cs) become one draw. Opaque
/// meshes (depth-tested) and distortion (additive) don't depend on order and keep one run per template.
/// No per-frame allocation.
/// </summary>
public partial class Game
{
    private const int MaxRuns = MaxEmitters * 2;

    private enum RunPass : byte { Translucent, OpaqueMesh, Distortion }

    /// <summary>How translucent particles are ordered between effects (O).</summary>
    public ParticleDrawOrder DrawOrder { get; private set; } = ParticleDrawOrder.ByInstance;

    // Instances: the emitters registered together as one effect (one AsTemplate call), each instance's
    // emitters in draw order (SortOrder, then registration), as ranges of one array.
    private readonly int[] _emitterInstance = new int[MaxEmitters];
    private int _instanceCount;
    private int _templateInstance = -1;
    private readonly int[] _instanceEmitterStart = new int[MaxEmitters + 1];
    private readonly short[] _instanceEmitters = new short[MaxEmitters];

    // Each emitter's bounds this frame (its particles' positions, or its ribbon strips' ends); empty (min
    // above max) if it has nothing to draw.
    private readonly Vector3[] _emitterMin = new Vector3[MaxEmitters];
    private readonly Vector3[] _emitterMax = new Vector3[MaxEmitters];

    // The instances with something to draw, far to near.
    private readonly float[] _instanceKey = new float[MaxEmitters];
    private readonly int[] _instanceOrder = new int[MaxEmitters];

    // The translucent draws, one per emitter with something to draw, in order.
    private readonly short[] _itemEmitter = new short[MaxEmitters];

    // Runs: each one draw of one batch's settings, with its emitters as a range of one array.
    private int _runCount;
    private readonly short[] _runBatch = new short[MaxRuns];
    private readonly RunPass[] _runPass = new RunPass[MaxRuns];
    private readonly int[] _runEmitterStart = new int[MaxRuns + 1];
    private readonly short[] _runEmitters = new short[MaxEmitters];
    private readonly short[] _emitterRun = new short[MaxEmitters];
    private readonly RunPass[] _batchPass = new RunPass[MaxEmitters];

    /// <summary>Translucent particle draws this frame (runs), for the HUD.</summary>
    public int TranslucentRuns { get; private set; }

    private void NextDrawOrder()
    {
        DrawOrder = DrawOrder == ParticleDrawOrder.ByInstance ? ParticleDrawOrder.ByTemplate : ParticleDrawOrder.ByInstance;
        ApplyEffectSettings();   // the window title names the order
    }

    /// <summary>The instance a newly registered emitter belongs to: the effect being registered, or its own.</summary>
    private int AssignInstance(short id)
    {
        var instance = _templateInstance >= 0 ? _templateInstance : _instanceCount++;
        _emitterInstance[id] = instance;
        return instance;
    }

    /// <summary>Lists each instance's emitters in draw order, after registration changed them (load time).</summary>
    private void UpdateInstanceLists()
    {
        Array.Clear(_instanceEmitterStart, 0, _instanceCount + 1);
        for (int id = 0; id < _nextEmitterId; ++id)
            ++_instanceEmitterStart[_emitterInstance[id] + 1];
        for (int i = 0; i < _instanceCount; ++i)
            _instanceEmitterStart[i + 1] += _instanceEmitterStart[i];
        var fill = _instanceOrder;   // scratch here: each instance's next place
        Array.Copy(_instanceEmitterStart, fill, _instanceCount);
        for (short id = 0; id < _nextEmitterId; ++id)
            _instanceEmitters[fill[_emitterInstance[id]]++] = id;
        // Within each instance, by SortOrder (stable: registration order among equals).
        for (int i = 0; i < _instanceCount; ++i)
        {
            for (int k = _instanceEmitterStart[i] + 1; k < _instanceEmitterStart[i + 1]; ++k)
            {
                var id = _instanceEmitters[k];
                var order = _particleEmitters[id].SortOrder;
                var at = k;
                while (at > _instanceEmitterStart[i] && _particleEmitters[_instanceEmitters[at - 1]].SortOrder > order)
                {
                    _instanceEmitters[at] = _instanceEmitters[at - 1];
                    --at;
                }
                _instanceEmitters[at] = id;
            }
        }
    }

    /// <summary>Starts each shown emitter's bounds empty for this frame.</summary>
    private void ResetEmitterBounds()
    {
        for (int id = 0; id < _nextEmitterId; ++id)
        {
            _emitterMin[id] = new Vector3(float.MaxValue);
            _emitterMax[id] = new Vector3(float.MinValue);
        }
    }

    /// <summary>Adds a point to an emitter's bounds.</summary>
    private void AddToBounds(int id, Vector3 position)
    {
        _emitterMin[id] = Vector3.Min(_emitterMin[id], position);
        _emitterMax[id] = Vector3.Max(_emitterMax[id], position);
    }

    private bool HasBounds(int id) => _emitterMin[id].X <= _emitterMax[id].X;

    /// <summary>Ribbon emitters' bounds: each live strip's ends (and the emitter, while a strip is attached).</summary>
    private void AddRibbonBounds()
    {
        for (short id = 0; id < _nextEmitterId; ++id)
        {
            ref readonly var emitter = ref _particleEmitters[id];
            if (emitter.Ribbon is not { } ribbon || !emitter.IsActive)
                continue;
            var firstStrip = _emitterFirstStrip[id];
            for (int i = 0; i < ribbon.Strips; ++i)
            {
                var strip = firstStrip + i;
                var count = _stripCount[strip];
                if (count == 0)
                    continue;
                var start = _stripStart[strip];
                var capacity = _stripCapacity[strip];
                var tail = _stripTail[strip];
                ref readonly var oldest = ref _ribbonPoints[start + tail];
                ref readonly var newest = ref _ribbonPoints[start + (tail + count - 1) % capacity];
                AddToBounds(id, oldest.Position);
                AddToBounds(id, newest.Position);
                if (_stripAttached[strip])
                    AddToBounds(id, emitter.Position);
            }
        }
    }

    /// <summary>
    /// Orders this frame's particle draws into runs (see the class summary) and records each emitter's run
    /// (-1: not drawn). Needs the emitters' bounds.
    /// </summary>
    private void OrderDraws()
    {
        _runCount = 0;
        var runEmitters = 0;
        Array.Fill(_emitterRun, (short)-1, 0, _nextEmitterId);
        for (short batch = 0; batch < _batchCount; ++batch)
        {
            var first = _batchFirstEmitter[batch];
            _batchPass[batch] = IsOpaqueMesh(first) ? RunPass.OpaqueMesh
                : _particleEmitters[first].Distortion != 0f ? RunPass.Distortion
                : RunPass.Translucent;
        }

        // One run per batch where order doesn't matter (and for every batch, ordering by template).
        for (int at = 0; at < _batchCount; ++at)
        {
            var batch = _batchDrawOrder[at];
            if (_batchPass[batch] == RunPass.Translucent && DrawOrder != ParticleDrawOrder.ByTemplate)
                continue;
            var run = (short)_runCount;
            _runBatch[run] = batch;
            _runPass[run] = _batchPass[batch];
            _runEmitterStart[run] = runEmitters;
            for (int k = _batchEmitterStart[batch]; k < _batchEmitterStart[batch + 1]; ++k)
            {
                var id = _batchEmitters[k];
                if (!_particleEmitters[id].IsActive)
                    continue;
                _runEmitters[runEmitters++] = id;
                _emitterRun[id] = run;
            }
            if (runEmitters > _runEmitterStart[run])
                ++_runCount;
        }
        TranslucentRuns = 0;
        if (DrawOrder == ParticleDrawOrder.ByTemplate)
        {
            for (int r = 0; r < _runCount; ++r)
                if (_runPass[r] == RunPass.Translucent)
                    ++TranslucentRuns;
            _runEmitterStart[_runCount] = runEmitters;
            return;
        }

        // The instances with translucent draws, far to near by their bounds' centres.
        var instances = 0;
        for (int instance = 0; instance < _instanceCount; ++instance)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (int k = _instanceEmitterStart[instance]; k < _instanceEmitterStart[instance + 1]; ++k)
            {
                var id = _instanceEmitters[k];
                if (!IsTranslucentDraw(id))
                    continue;
                min = Vector3.Min(min, _emitterMin[id]);
                max = Vector3.Max(max, _emitterMax[id]);
            }
            if (min.X > max.X)
                continue;
            _instanceKey[instances] = -Vector3.DistanceSquared((min + max) * 0.5f, _cameraPosition);
            _instanceOrder[instances++] = instance;
        }
        Array.Sort(_instanceKey, _instanceOrder, 0, instances);

        // Their draws, in order.
        var items = 0;
        for (int n = 0; n < instances; ++n)
        {
            var instance = _instanceOrder[n];
            for (int k = _instanceEmitterStart[instance]; k < _instanceEmitterStart[instance + 1]; ++k)
            {
                var id = _instanceEmitters[k];
                if (IsTranslucentDraw(id))
                    _itemEmitter[items++] = id;
            }
        }

        // Runs: consecutive draws of one batch merge.
        for (int i = 0; i < items; ++i)
        {
            var id = _itemEmitter[i];
            var batch = _emitterBatch[id];
            if (_runCount == 0 || _runPass[_runCount - 1] != RunPass.Translucent || _runBatch[_runCount - 1] != batch)
            {
                _runBatch[_runCount] = batch;
                _runPass[_runCount] = RunPass.Translucent;
                _runEmitterStart[_runCount] = runEmitters;
                ++_runCount;
                ++TranslucentRuns;
            }
            _runEmitters[runEmitters++] = id;
            _emitterRun[id] = (short)(_runCount - 1);
        }
        _runEmitterStart[_runCount] = runEmitters;
    }

    private bool IsTranslucentDraw(short id) =>
        _batchPass[_emitterBatch[id]] == RunPass.Translucent && _particleEmitters[id].IsActive && HasBounds(id);
}

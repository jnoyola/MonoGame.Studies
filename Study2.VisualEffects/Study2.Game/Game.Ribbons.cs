using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

/// <summary>
/// Ribbons: emitters with <see cref="ParticleEmitter.Ribbon"/> settings lay their particles into strips
/// and draw each strip as one connected, camera-facing band (cf. Unity VFX Graph Particle Strips,
/// Niagara's Ribbon Renderer, Unity's Trail Renderer). Each strip is a fixed-capacity ring buffer in one
/// shared point pool, reserved when the emitter registers, so the order along a ribbon is the storage
/// order (no per-frame sort) and nothing is allocated per frame.
/// </summary>
public partial class Game
{
    // Reserved when ribbon emitters register: the showcase's ten effects take 46 strips and 5,568 points,
    // so the showcase and a crowd of 1000 take about 4,650 strips and 563,000 points.
    private const int MaxRibbonStrips = 4864;
    private const int MaxRibbonPoints = 572_000;
    /// <summary>Points of one strip after curve subdivision.</summary>
    private const int MaxRibbonSamples = 2048;
    /// <summary>Vertices every ribbon can draw in a frame (two per sample, two more joining strips): one upload.</summary>
    private const int MaxRibbonVertices = 262144;

    private readonly Particle[] _ribbonPoints = new Particle[MaxRibbonPoints];
    /// <summary>Distance the strip's source had travelled when each point was laid (pins tiled UVs to the world).</summary>
    private readonly float[] _ribbonPointDistance = new float[MaxRibbonPoints];
    private int _ribbonPointsReserved;
    private int _ribbonStripsReserved;

    // Per strip: its range of the pool, the ring (oldest point and count), and its source.
    private readonly int[] _stripStart = new int[MaxRibbonStrips];
    private readonly int[] _stripCapacity = new int[MaxRibbonStrips];
    private readonly int[] _stripTail = new int[MaxRibbonStrips];
    private readonly int[] _stripCount = new int[MaxRibbonStrips];
    private readonly short[] _stripEmitter = new short[MaxRibbonStrips];
    /// <summary>Still fed by its emitter: the head follows the emitter. Detached strips only age out.</summary>
    private readonly bool[] _stripAttached = new bool[MaxRibbonStrips];
    private readonly float[] _stripDistance = new float[MaxRibbonStrips];
    private readonly Vector3[] _stripLastLaid = new Vector3[MaxRibbonStrips];
    private readonly float[] _stripSeed = new float[MaxRibbonStrips];

    // Per emitter: its strips and the one it is feeding (-1 = none).
    private readonly short[] _emitterFirstStrip = new short[MaxEmitters];
    private readonly short[] _emitterActiveStrip = new short[MaxEmitters];
    private readonly short[] _emitterNextStrip = new short[MaxEmitters];


    /// <summary>Points dropped from full strips, and strips recycled while still alive: a budget too small.</summary>
    public int RibbonPointsDropped { get; private set; }
    public int RibbonStripsRecycled { get; private set; }

    /// <summary>
    /// Working memory for building one strip: its points (oldest first, then the live head), then the
    /// samples along the curve through them. One per ribbon-building job slice, made at load.
    /// </summary>
    private sealed class RibbonScratch
    {
        public readonly Vector3[] CtrlPosition = new Vector3[MaxRibbonSamples];
        public readonly Vector4[] CtrlColor = new Vector4[MaxRibbonSamples];
        public readonly float[] CtrlWidth = new float[MaxRibbonSamples];
        public readonly float[] CtrlAge = new float[MaxRibbonSamples];
        public readonly float[] CtrlDistance = new float[MaxRibbonSamples];
        public readonly Vector3[] SamplePosition = new Vector3[MaxRibbonSamples];
        public readonly Vector4[] SampleColor = new Vector4[MaxRibbonSamples];
        public readonly float[] SampleWidth = new float[MaxRibbonSamples];
        public readonly float[] SampleAge = new float[MaxRibbonSamples];
        public readonly float[] SampleDistance = new float[MaxRibbonSamples];
        public readonly float[] SampleAlong = new float[MaxRibbonSamples];
    }

    /// <summary>Ribbon building runs in at most this many slices, each with its own scratch.</summary>
    private const int RibbonBuildSlices = 16;
    private readonly RibbonScratch[] _ribbonScratch = CreateRibbonScratch();

    private static RibbonScratch[] CreateRibbonScratch()
    {
        var scratch = new RibbonScratch[RibbonBuildSlices];
        for (int i = 0; i < scratch.Length; ++i)
            scratch[i] = new RibbonScratch();
        return scratch;
    }

    // The frame's strips to build: each strip, its emitter, where its vertices go, and whether it joins
    // the strip before it in its batch (filled in after the build).
    private readonly int[] _ribbonWorkStrip = new int[MaxRibbonStrips];
    private readonly short[] _ribbonWorkEmitter = new short[MaxRibbonStrips];
    private readonly int[] _ribbonWorkStart = new int[MaxRibbonStrips];
    private readonly bool[] _ribbonWorkJoins = new bool[MaxRibbonStrips];
    private int _ribbonWorkCount;

    private DynamicVertexBuffer? _ribbonVertexBuffer;
    private EffectTechnique? _ribbonTechnique;

    private static readonly RasterizerState RibbonRasterizer = new() { CullMode = CullMode.None };

    /// <summary>Reserves a ribbon emitter's strips in the pool (registration, load time only).</summary>
    private void ReserveRibbon(short emitterId, RibbonSettings ribbon)
    {
        var points = ribbon.Strips * ribbon.PointsPerStrip;
        if (ribbon.Strips < 1 || ribbon.PointsPerStrip < 2)
            throw new ArgumentException("A ribbon needs at least one strip of two points.", nameof(ribbon));
        if (_ribbonStripsReserved + ribbon.Strips > MaxRibbonStrips || _ribbonPointsReserved + points > MaxRibbonPoints)
            throw new InvalidOperationException($"Out of ribbon storage ({MaxRibbonStrips} strips, {MaxRibbonPoints} points); raise the budget.");

        _emitterFirstStrip[emitterId] = (short)_ribbonStripsReserved;
        _emitterActiveStrip[emitterId] = -1;
        _emitterNextStrip[emitterId] = 0;
        for (int i = 0; i < ribbon.Strips; ++i)
        {
            var strip = _ribbonStripsReserved++;
            _stripStart[strip] = _ribbonPointsReserved;
            _stripCapacity[strip] = ribbon.PointsPerStrip;
            _stripEmitter[strip] = emitterId;
            _ribbonPointsReserved += ribbon.PointsPerStrip;
        }
    }

    private void LoadRibbons()
    {
        _ribbonVertexBuffer = new DynamicVertexBuffer(GraphicsDevice, typeof(RibbonVertex), MaxRibbonVertices, BufferUsage.WriteOnly);
        _ribbonTechnique = _particleEffect!.Techniques["ParticleEffect_Ribbon"];
    }

    private void UnloadRibbons() => _ribbonVertexBuffer?.Dispose();

    /// <summary>
    /// Feeds a ribbon emitter's strip: while it emits, lays a point every PointSpacing along the path it
    /// moved this frame (born part-way through the frame, like interpolated sprite spawning). A stop or a
    /// teleport (<see cref="ParticleEmitter.HasLastPosition"/> cleared) detaches the strip; emitting again
    /// starts a new one. A restart (<see cref="ParticleEmitter.Restarted"/>) detaches it and starts the next
    /// at the restart point, then lays points along the way the emitter has already come this frame.
    /// </summary>
    private void UpdateRibbonEmitter(ref ParticleEmitter emitter, short emitterId, float deltaTime, bool restarted)
    {
        var ribbon = emitter.Ribbon!;
        var emitting = emitter.EmissionFrequency > 0f && !float.IsInfinity(emitter.EmissionFrequency);
        var strip = _emitterActiveStrip[emitterId];
        if (strip >= 0 && (!emitting || !emitter.HasLastPosition || restarted))
        {
            DetachStrip(strip, in emitter);
            strip = -1;
        }

        if (emitting)
        {
            var layAlongPath = strip >= 0;
            if (strip < 0)
            {
                strip = BeginStrip(emitterId, ribbon);
                if (restarted && emitter.HasLastPosition)
                {
                    LayRibbonPoint(strip, in emitter, emitterId, emitter.LastPosition, 0f, 0f);   // at the frame's start
                    layAlongPath = true;
                }
                else
                {
                    LayRibbonPoint(strip, in emitter, emitterId, emitter.Position, deltaTime, 0f);
                }
            }
            if (layAlongPath)
            {
                var from = emitter.LastPosition;
                var path = emitter.Position - from;
                var pathLengthSquared = path.LengthSquared();
                var last = _stripLastLaid[strip];
                var toEmitter = emitter.Position - last;
                var distance = toEmitter.Length();
                if (distance >= ribbon.PointSpacing)
                {
                    var step = toEmitter / distance * ribbon.PointSpacing;
                    while (distance >= ribbon.PointSpacing)
                    {
                        last += step;
                        distance -= ribbon.PointSpacing;
                        var f = pathLengthSquared > 0f ? Math.Clamp(Vector3.Dot(last - from, path) / pathLengthSquared, 0f, 1f) : 1f;
                        LayRibbonPoint(strip, in emitter, emitterId, last, f * deltaTime, ribbon.PointSpacing);
                    }
                }
            }
        }

        _emitterActiveStrip[emitterId] = strip;
        emitter.LastPosition = emitter.Position;
        emitter.HasLastPosition = true;
    }

    /// <summary>Stops feeding a strip; with <see cref="RibbonSettings.FadeTogether"/>, its points start aging now, together.</summary>
    private void DetachStrip(int strip, in ParticleEmitter emitter)
    {
        _stripAttached[strip] = false;
        if (!emitter.Ribbon!.FadeTogether)
            return;
        var start = _stripStart[strip];
        var capacity = _stripCapacity[strip];
        var tail = _stripTail[strip];
        for (int k = 0; k < _stripCount[strip]; ++k)
        {
            ref var point = ref _ribbonPoints[start + (tail + k) % capacity];
            point.Age = 0f;
            point.Lifetime = emitter.Lifetime;
        }
    }

    public void BurstStrip(short emitterId, ReadOnlySpan<Vector3> points)
    {
        ref var emitter = ref _particleEmitters[emitterId];
        var ribbon = emitter.Ribbon ?? throw new ArgumentException("BurstStrip needs a ribbon emitter.", nameof(emitterId));
        if (points.Length < 2)
            return;
        var strip = BeginStrip(emitterId, ribbon);
        _stripAttached[strip] = false;   // complete: no live head follows the emitter
        for (int i = 0; i < points.Length; ++i)
        {
            var advance = i == 0 ? 0f : Vector3.Distance(points[i - 1], points[i]);
            LayRibbonPoint(strip, in emitter, emitterId, points[i], 0f, advance);
        }
    }

    /// <summary>A free strip of the emitter's, or its oldest if all are in use.</summary>
    private short BeginStrip(short emitterId, RibbonSettings ribbon)
    {
        var first = _emitterFirstStrip[emitterId];
        short strip = -1;
        for (int i = 0; i < ribbon.Strips; ++i)
        {
            var candidate = (short)(first + (_emitterNextStrip[emitterId] + i) % ribbon.Strips);
            if (_stripCount[candidate] == 0 && !_stripAttached[candidate])
            {
                strip = candidate;
                break;
            }
        }
        if (strip < 0)
        {
            strip = (short)(first + _emitterNextStrip[emitterId]);   // round robin: the oldest
            ++RibbonStripsRecycled;
        }
        _emitterNextStrip[emitterId] = (short)((strip - first + 1) % ribbon.Strips);
        _stripTail[strip] = 0;
        _stripCount[strip] = 0;
        _stripAttached[strip] = true;
        _stripDistance[strip] = 0f;
        _stripSeed[strip] = _emitterRandom[emitterId].NextSingle() * 100f;
        return strip;
    }

    private void LayRibbonPoint(int strip, in ParticleEmitter emitter, short emitterId, Vector3 position, float elapsedBeforeSpawn, float advance)
    {
        var capacity = _stripCapacity[strip];
        if (_stripCount[strip] == capacity)
        {
            _stripTail[strip] = (_stripTail[strip] + 1) % capacity;   // full: drop the oldest
            --_stripCount[strip];
            ++RibbonPointsDropped;
        }
        var index = _stripStart[strip] + (_stripTail[strip] + _stripCount[strip]) % capacity;
        var point = CreateParticle(in emitter, emitterId, position, elapsedBeforeSpawn, ref _emitterRandom[emitterId]);
        // Shared, so points die oldest first; or, fading together, ageless until the strip detaches.
        point.Lifetime = emitter.Ribbon!.FadeTogether ? float.PositiveInfinity : emitter.Lifetime;
        _ribbonPoints[index] = point;
        _stripDistance[strip] += advance;
        _ribbonPointDistance[index] = _stripDistance[strip];
        _stripLastLaid[strip] = position;
        ++_stripCount[strip];
    }

    /// <summary>Ages and moves every ribbon point, then drops each strip's dead points from its tail.</summary>
    /// <summary>Steps every ribbon's points, strips in parallel (Game.Jobs.cs).</summary>
    private void UpdateRibbons(float deltaTime)
    {
        _simulateRibbonsJob!.DeltaTime = deltaTime;
        RunJob(_simulateRibbonsJob, _ribbonStripsReserved);
    }

    /// <summary>Steps one strip's points and drops the expired ones from its tail; touches only that strip.</summary>
    private void StepRibbonStrip(int strip, float deltaTime)
    {
        var count = _stripCount[strip];
        if (count == 0)
            return;
        var start = _stripStart[strip];
        var capacity = _stripCapacity[strip];
        var tail = _stripTail[strip];
        var motion = _particleEmitters[_stripEmitter[strip]].Ribbon!.MotionAlongStrip;
        if (motion.Count == 1 && motion.V0 == 1f)
        {
            for (int k = 0; k < count; ++k)
                StepParticle(ref _ribbonPoints[start + (tail + k) % capacity], deltaTime);
        }
        else
        {
            // Scale each point's step by its place in the strip (k = 0 is the oldest, the tail).
            var inverse = count > 1 ? 1f / (count - 1) : 0f;
            for (int k = 0; k < count; ++k)
            {
                ref var point = ref _ribbonPoints[start + (tail + k) % capacity];
                var before = point.Position;
                StepParticle(ref point, deltaTime);
                point.Position = before + (point.Position - before) * motion.Evaluate(1f - k * inverse);
            }
        }
        while (count > 0 && _ribbonPoints[start + tail].Age >= _ribbonPoints[start + tail].Lifetime)
        {
            tail = (tail + 1) % capacity;
            --count;
        }
        _stripTail[strip] = tail;
        _stripCount[strip] = count;
    }

    /// <summary>
    /// Builds every ribbon run's strips into the render packet's one array, for one upload; each run's
    /// range of it is all its emitters' strips as one strip. A run's strips (its instances of a ribbon
    /// template) are joined into one triangle strip by repeating the vertex on either side of each join:
    /// the two triangles across it have no area, so the run is one draw (ribbons don't cull, so the winding
    /// flip doesn't matter).
    /// </summary>
    private void BuildRibbonRuns()
    {
        var packet = _preparePacket;
        // Lay out every strip's vertices first (their counts are known before building), so the strips
        // can then be built in parallel, each into its own range.
        var total = 0;
        _ribbonWorkCount = 0;
        for (int run = 0; run < _runCount; ++run)
        {
            packet.RunRibbonStart[run] = total;
            packet.RunRibbonCount[run] = 0;
            if (_particleEmitters[_batchFirstEmitter[_runBatch[run]]].Ribbon is null)
                continue;
            for (int k = _runEmitterStart[run]; k < _runEmitterStart[run + 1]; ++k)
            {
                var id = _runEmitters[k];
                ref var emitter = ref _particleEmitters[id];
                if (!_emitterShown[id])
                    continue;
                var ribbon = emitter.Ribbon!;
                var firstStrip = _emitterFirstStrip[id];
                for (int i = 0; i < ribbon.Strips; ++i)
                {
                    var strip = firstStrip + i;
                    if (_stripCount[strip] == 0)
                        continue;
                    var joining = total > packet.RunRibbonStart[run];
                    var start = joining ? total + 2 : total;
                    var vertices = RibbonVertexCount(strip, in emitter, ribbon, start);
                    if (vertices < 4)
                        continue;
                    var w = _ribbonWorkCount++;
                    _ribbonWorkStrip[w] = strip;
                    _ribbonWorkEmitter[w] = id;
                    _ribbonWorkStart[w] = start;
                    _ribbonWorkJoins[w] = joining;
                    total = start + vertices;
                }
            }
            packet.RunRibbonCount[run] = total - packet.RunRibbonStart[run];
        }
        packet.RibbonVertexCount = total;
        if (total == 0)
            return;

        var job = _buildRibbonsJob!;
        job.SliceSize = Math.Max(MinStripsPerBuildSlice, (_ribbonWorkCount + RibbonBuildSlices - 1) / RibbonBuildSlices);
        RunJob(job, _ribbonWorkCount);
        var ribbonVertices = packet.RibbonVertices;
        for (int w = 0; w < _ribbonWorkCount; ++w)
        {
            if (!_ribbonWorkJoins[w])
                continue;
            var start = _ribbonWorkStart[w];
            ribbonVertices[start - 2] = ribbonVertices[start - 3];
            ribbonVertices[start - 1] = ribbonVertices[start];
        }
    }

    /// <summary>Builds the strips of work items [start, end) with one slice's scratch.</summary>
    private void BuildRibbonWork(int start, int end, RibbonScratch scratch)
    {
        for (int w = start; w < end; ++w)
        {
            var id = _ribbonWorkEmitter[w];
            ref var emitter = ref _particleEmitters[id];
            BuildRibbonVertices(_ribbonWorkStrip[w], in emitter, emitter.Ribbon!, _ribbonWorkStart[w], scratch);
        }
    }

    /// <summary>
    /// How many vertices <see cref="BuildRibbonVertices"/> will write for <paramref name="strip"/> at
    /// <paramref name="vertexBase"/>: the same counting, without the building.
    /// </summary>
    private int RibbonVertexCount(int strip, in ParticleEmitter emitter, RibbonSettings ribbon, int vertexBase)
    {
        var n = Math.Min(_stripCount[strip], MaxRibbonSamples);
        if (_stripAttached[strip] && n > 0 && n < MaxRibbonSamples && Vector3.Distance(emitter.Position, _stripLastLaid[strip]) > 0.01f)
            ++n;
        if (n < 2)
            return 0;
        var samples = Math.Min((n - 1) * Math.Max(1, ribbon.Subdivisions), MaxRibbonSamples - 1) + 1;
        return vertexBase + samples * 2 + 2 > MaxRibbonVertices ? 0 : samples * 2;
    }

    /// <summary>Draws one prepared ribbon run, in its turn among the translucent particles (render thread).</summary>
    private void DrawRibbonRun(int run, in ParticleEmitter emitter)
    {
        var packet = _drawPacket;
        var count = packet.RunRibbonCount[run];
        if (_particleEffect is null || _ribbonVertexBuffer is null || _ribbonTechnique is null || count < 4)
            return;
        var ribbon = emitter.Ribbon!;
        var batch = packet.RunBatch[run];
        _particleEffect.CurrentTechnique = _ribbonTechnique;
        // Its settings from the material table, as sprites; its mask is its own texture (it may wrap).
        _particleParameters!.RibbonMaterial.SetValue((float)batch);
        _particleParameters!.RibbonVolumeCenter.SetValue(new Vector3(packet.RunVolumeNormal[run].X, packet.RunVolumeNormal[run].Y, packet.RunVolumeNormal[run].Z));
        if (_emitterTextures[_batchFirstEmitter[batch]] is { } texture)
        {
            _particleParameters!.ShapeTexture.SetValue(texture);
            GraphicsDevice.SamplerStates[0] = ribbon.UVMode == RibbonUVMode.TileByDistance ? SamplerState.LinearWrap : SamplerState.LinearClamp;
        }
        if (emitter.SingleLayer)
            GraphicsDevice.DepthStencilState = NextSingleLayerStencil();
        _particleParameters!.Ribbon.SetValue(1f);
        GraphicsDevice.RasterizerState = RibbonRasterizer;   // the band faces the camera, but its winding follows the path
        GraphicsDevice.SetVertexBuffer(_ribbonVertexBuffer);
        var passes = _particleEffect.CurrentTechnique.Passes;
        for (int p = 0; p < passes.Count; ++p)
        {
            passes[p].Apply();
            GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleStrip, packet.RunRibbonStart[run], count - 2);
        }
        GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        _particleParameters!.Ribbon.SetValue(0f);
        if (emitter.SingleLayer)
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
    }

    /// <summary>
    /// Appends one strip's vertices: its points oldest first, plus the live head at the emitter while
    /// attached, are joined by a centripetal Catmull-Rom curve and widened toward the camera.
    /// </summary>
    private int BuildRibbonVertices(int strip, in ParticleEmitter emitter, RibbonSettings ribbon, int vertexBase, RibbonScratch scratch)
    {
        var count = _stripCount[strip];
        var start = _stripStart[strip];
        var capacity = _stripCapacity[strip];
        var tail = _stripTail[strip];
        var n = 0;
        for (int k = 0; k < count && n < MaxRibbonSamples; ++k, ++n)
        {
            var index = start + (tail + k) % capacity;
            ref var point = ref _ribbonPoints[index];
            scratch.CtrlPosition[n] = point.Position;
            scratch.CtrlColor[n] = point.Color.ToVector4();
            scratch.CtrlWidth[n] = point.Size.X;
            scratch.CtrlAge[n] = Math.Clamp(point.Age / point.Lifetime, 0f, 1f);
            scratch.CtrlDistance[n] = _ribbonPointDistance[index];
        }
        if (_stripAttached[strip] && n > 0 && n < MaxRibbonSamples)
        {
            // The live head: exactly at the emitter, so the ribbon never lags its source.
            var head = emitter.Position;
            var beyond = Vector3.Distance(head, _stripLastLaid[strip]);
            if (beyond > 0.01f)
            {
                scratch.CtrlPosition[n] = head;
                scratch.CtrlColor[n] = emitter.Color.Evaluate(0f).ToVector4();
                scratch.CtrlWidth[n] = emitter.Size.Evaluate(0f).X;
                scratch.CtrlAge[n] = 0f;
                scratch.CtrlDistance[n] = _stripDistance[strip] + beyond;
                ++n;
            }
        }
        if (n < 2)
            return vertexBase;

        // Samples along the curve: Subdivisions per segment, plus the last point.
        var subdivisions = Math.Max(1, ribbon.Subdivisions);
        var samples = 0;
        for (int i = 0; i < n - 1 && samples < MaxRibbonSamples - 1; ++i)
        {
            var p1 = scratch.CtrlPosition[i];
            var p2 = scratch.CtrlPosition[i + 1];
            var p0 = i > 0 ? scratch.CtrlPosition[i - 1] : 2f * p1 - p2;
            var p3 = i + 2 < n ? scratch.CtrlPosition[i + 2] : 2f * p2 - p1;
            // The segment's tangents depend only on its four points: once per segment, not per sample.
            var m1 = Vector3.Zero;
            var m2 = Vector3.Zero;
            var curved = subdivisions > 1 && CentripetalCatmullRomTangents(p0, p1, p2, p3, out m1, out m2);
            for (int s = 0; s < subdivisions && samples < MaxRibbonSamples - 1; ++s, ++samples)
            {
                var t = s / (float)subdivisions;
                scratch.SamplePosition[samples] = subdivisions == 1 ? p1
                    : curved ? Hermite(p1, m1, p2, m2, t)
                    : Vector3.Lerp(p1, p2, t);
                scratch.SampleColor[samples] = Vector4.Lerp(scratch.CtrlColor[i], scratch.CtrlColor[i + 1], t);
                scratch.SampleWidth[samples] = MathHelper.Lerp(scratch.CtrlWidth[i], scratch.CtrlWidth[i + 1], t);
                scratch.SampleAge[samples] = MathHelper.Lerp(scratch.CtrlAge[i], scratch.CtrlAge[i + 1], t);
                scratch.SampleDistance[samples] = MathHelper.Lerp(scratch.CtrlDistance[i], scratch.CtrlDistance[i + 1], t);
            }
        }
        scratch.SamplePosition[samples] = scratch.CtrlPosition[n - 1];
        scratch.SampleColor[samples] = scratch.CtrlColor[n - 1];
        scratch.SampleWidth[samples] = scratch.CtrlWidth[n - 1];
        scratch.SampleAge[samples] = scratch.CtrlAge[n - 1];
        scratch.SampleDistance[samples] = scratch.CtrlDistance[n - 1];
        ++samples;
        if (vertexBase + samples * 2 + 2 > MaxRibbonVertices)
            return vertexBase;

        // Position along the ribbon by arc length: 0 at the head (newest), 1 at the tail.
        var length = 0f;
        scratch.SampleAlong[0] = 0f;
        for (int k = 1; k < samples; ++k)
        {
            length += Vector3.Distance(scratch.SamplePosition[k - 1], scratch.SamplePosition[k]);
            scratch.SampleAlong[k] = length;
        }
        var inverseLength = length > 0f ? 1f / length : 0f;

        var seed = _stripSeed[strip];
        var vertices = _preparePacket.RibbonVertices;
        var heat = emitter.HeatBands || emitter.Incandescence > 0f;
        var scroll = ribbon.UVScroll * _simulationTime;
        var side = Vector3.Zero;
        var v = vertexBase;
        for (int k = 0; k < samples; ++k)
        {
            var position = scratch.SamplePosition[k];
            var tangent = scratch.SamplePosition[Math.Min(k + 1, samples - 1)] - scratch.SamplePosition[Math.Max(k - 1, 0)];
            if (tangent.LengthSquared() > 1e-10f)
                tangent.Normalize();
            var across = Vector3.Cross(tangent, _cameraPosition - position);
            if (across.LengthSquared() > 1e-10f)
            {
                // Kept on the same side as the sample before: where the ribbon curls so its tangent swings
                // through the view direction, the cross product reverses and the band would turn over
                // through itself (a twisted, inside-out lit sliver); kept continuous, it only narrows there
                // as it turns edge-on. Cf. the twist-free sides of trail and ribbon renderers (Unity Trail
                // Renderer's View alignment, Niagara's ribbon facing, parallel-transport frames).
                var next = Vector3.Normalize(across);
                side = k > 0 && Vector3.Dot(next, side) < 0f ? -next : next;
            }                                           // else: seen end-on, keep the previous side
            var along = 1f - scratch.SampleAlong[k] * inverseLength;
            var age = scratch.SampleAge[k];
            var halfWidth = 0.5f * scratch.SampleWidth[k] * ribbon.WidthAlongStrip.Evaluate(along);
            var u = ribbon.UVMode == RibbonUVMode.TileByDistance
                ? scratch.SampleDistance[k] / ribbon.TileLength - scroll
                : along;
            var color = new Color(scratch.SampleColor[k]);
            var erosion = new Vector4(emitter.Erosion.Evaluate(age), seed, emitter.NoiseStrength, emitter.NoiseScale);
            var heatValue = heat ? emitter.Heat.Evaluate(age) : 0f;
            for (int edge = 0; edge < 2; ++edge, ++v)
            {
                var sign = edge == 0 ? -1f : 1f;
                ref var vertex = ref vertices[v];
                vertex.Position = position + side * (sign * halfWidth);
                vertex.UV = new Vector2(u, sign);
                vertex.Color = color;
                vertex.EdgeHardness = emitter.EdgeHardness;
                vertex.Erosion = erosion;
                vertex.Heat = heatValue;
                vertex.Tangent = tangent;
                vertex.Side = side;
            }
        }
        return v;
    }

    /// <summary>
    /// The tangents at p1 and p2 of the segment between them on a centripetal Catmull-Rom spline, whose
    /// knots are spaced by the square root of the distance between points, so uneven spacing (a short head
    /// segment) neither overshoots nor loops (Yuksel, Schaefer and Keyser, "Parameterization and
    /// applications of Catmull-Rom curves", 2011). The segment is then the cubic Hermite curve through
    /// p1 and p2 with these tangents (see <see cref="Hermite"/>), so they are worked out once per segment
    /// rather than per sample. False if p1 and p2 coincide: a straight line.
    /// </summary>
    private static bool CentripetalCatmullRomTangents(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, out Vector3 m1, out Vector3 m2)
    {
        var d12 = MathF.Pow(Vector3.DistanceSquared(p1, p2), 0.25f);
        if (d12 < 1e-4f)
        {
            m1 = m2 = Vector3.Zero;
            return false;
        }
        var d01 = MathF.Pow(Vector3.DistanceSquared(p0, p1), 0.25f);
        var d23 = MathF.Pow(Vector3.DistanceSquared(p2, p3), 0.25f);
        if (d01 < 1e-4f) d01 = d12;
        if (d23 < 1e-4f) d23 = d12;
        // Tangents at p1 and p2 for the non-uniform parameterization, scaled to the unit segment.
        m1 = ((p1 - p0) / d01 - (p2 - p0) / (d01 + d12) + (p2 - p1) / d12) * d12;
        m2 = ((p2 - p1) / d12 - (p3 - p1) / (d12 + d23) + (p3 - p2) / d23) * d12;
        return true;
    }

    /// <summary>The point at <paramref name="t"/> (0..1) on the cubic Hermite curve from p1 to p2 with tangents m1 and m2.</summary>
    private static Vector3 Hermite(Vector3 p1, Vector3 m1, Vector3 p2, Vector3 m2, float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p1 + (t3 - 2f * t2 + t) * m1 + (-2f * t3 + 3f * t2) * p2 + (t3 - t2) * m2;
    }
}

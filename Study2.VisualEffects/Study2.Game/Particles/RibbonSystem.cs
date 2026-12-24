using Microsoft.Xna.Framework;
using Study2.Game.Threading;

namespace Study2.Game.Particles;

/// <summary>
/// Ribbons: emitters with <see cref="ParticleEmitter.Ribbon"/> settings lay their particles into strips
/// (<see cref="RibbonStore"/>) and draw each strip as one connected, camera-facing band (cf. Unity VFX Graph
/// Particle Strips, Niagara's Ribbon Renderer, Unity's Trail Renderer). Lays points as emitters move, steps
/// every strip's points in parallel, and builds the frame's strips into the render packet in parallel, each
/// strip into its own range. No per-frame allocation.
/// </summary>
public sealed class RibbonSystem
{
    /// <summary>Ribbon strips per simulation slice: most reserved strips are empty at any moment, so slices are wide.</summary>
    private const int StripsPerJob = 256;

    /// <summary>Fewest strips worth a ribbon-building slice of its own.</summary>
    private const int MinStripsPerBuildSlice = 16;

    /// <summary>Ribbon building runs in at most this many slices, each with its own scratch.</summary>
    private const int BuildSlices = 16;

    private readonly RibbonStore _ribbons;
    private readonly ParticleStore _particles;
    private readonly BatchStore _batches;
    private readonly ParticleDrawLists _drawLists;
    private readonly ParallelWorkers _workers;
    private readonly StepJob _stepJob;
    private readonly BuildJob _buildJob;

    /// <summary>
    /// Working memory for building one strip: its points (oldest first, then the live head), then the
    /// samples along the curve through them. One per ribbon-building job slice, made at load.
    /// </summary>
    private sealed class Scratch
    {
        public readonly Vector3[] CtrlPosition = new Vector3[RibbonStore.MaxSamples];
        public readonly Vector4[] CtrlColor = new Vector4[RibbonStore.MaxSamples];
        public readonly float[] CtrlWidth = new float[RibbonStore.MaxSamples];
        public readonly float[] CtrlAge = new float[RibbonStore.MaxSamples];
        public readonly float[] CtrlDistance = new float[RibbonStore.MaxSamples];
        public readonly Vector3[] SamplePosition = new Vector3[RibbonStore.MaxSamples];
        public readonly Vector4[] SampleColor = new Vector4[RibbonStore.MaxSamples];
        public readonly float[] SampleWidth = new float[RibbonStore.MaxSamples];
        public readonly float[] SampleAge = new float[RibbonStore.MaxSamples];
        public readonly float[] SampleDistance = new float[RibbonStore.MaxSamples];
        public readonly float[] SampleAlong = new float[RibbonStore.MaxSamples];
    }

    private readonly Scratch[] _scratch = new Scratch[BuildSlices];

    // The frame's strips to build: each strip, its emitter, where its vertices go, and whether it joins
    // the strip before it in its batch (filled in after the build).
    private readonly int[] _workStrip = new int[RibbonStore.MaxStrips];
    private readonly short[] _workEmitter = new short[RibbonStore.MaxStrips];
    private readonly int[] _workStart = new int[RibbonStore.MaxStrips];
    private readonly bool[] _workJoins = new bool[RibbonStore.MaxStrips];
    private int _workCount;
    private RibbonVertex[] _buildVertices = [];   // the packet being built

    public RibbonSystem(RibbonStore ribbons, ParticleStore particles, BatchStore batches, ParticleDrawLists drawLists, ParallelWorkers workers)
    {
        _ribbons = ribbons;
        _particles = particles;
        _batches = batches;
        _drawLists = drawLists;
        _workers = workers;
        for (int i = 0; i < _scratch.Length; ++i)
            _scratch[i] = new Scratch();
        _stepJob = new StepJob(this);
        _buildJob = new BuildJob(this);
    }

    /// <summary>
    /// Feeds a ribbon emitter's strip: while it emits, lays a point every PointSpacing along the path it
    /// moved this frame (born part-way through the frame, like interpolated sprite spawning). A stop or a
    /// teleport (<see cref="ParticleEmitter.HasLastPosition"/> cleared) detaches the strip; emitting again
    /// starts a new one. A restart (<see cref="ParticleEmitter.Restarted"/>) detaches it and starts the next
    /// at the restart point, then lays points along the way the emitter has already come this frame.
    /// </summary>
    public void UpdateEmitter(ref ParticleEmitter emitter, short emitterId, float deltaTime, bool restarted)
    {
        var ribbon = emitter.Ribbon!;
        var emitting = emitter.EmissionFrequency > 0f && !float.IsInfinity(emitter.EmissionFrequency);
        var strip = _ribbons.EmitterActiveStrip[emitterId];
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
                    LayPoint(strip, in emitter, emitterId, emitter.LastPosition, 0f, 0f);   // at the frame's start
                    layAlongPath = true;
                }
                else
                {
                    LayPoint(strip, in emitter, emitterId, emitter.Position, deltaTime, 0f);
                }
            }
            if (layAlongPath)
            {
                var from = emitter.LastPosition;
                var path = emitter.Position - from;
                var pathLengthSquared = path.LengthSquared();
                var last = _ribbons.StripLastLaid[strip];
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
                        LayPoint(strip, in emitter, emitterId, last, f * deltaTime, ribbon.PointSpacing);
                    }
                }
            }
        }

        _ribbons.EmitterActiveStrip[emitterId] = strip;
        emitter.LastPosition = emitter.Position;
        emitter.HasLastPosition = true;
    }

    /// <summary>Stops feeding a strip; with <see cref="RibbonSettings.FadeTogether"/>, its points start aging now, together.</summary>
    private void DetachStrip(int strip, in ParticleEmitter emitter)
    {
        _ribbons.StripAttached[strip] = false;
        if (!emitter.Ribbon!.FadeTogether)
            return;
        var start = _ribbons.StripStart[strip];
        var capacity = _ribbons.StripCapacity[strip];
        var tail = _ribbons.StripTail[strip];
        for (int k = 0; k < _ribbons.StripCount[strip]; ++k)
        {
            ref var point = ref _ribbons.Points[start + (tail + k) % capacity];
            point.Age = 0f;
            point.Lifetime = emitter.Lifetime;
        }
    }

    /// <summary>
    /// Lays a whole strip at once through <paramref name="points"/>, in order (e.g. a lightning arc): complete,
    /// with no live head, its points sharing one birth.
    /// </summary>
    public void BurstStrip(short emitterId, ReadOnlySpan<Vector3> points)
    {
        ref var emitter = ref _particles.Emitters[emitterId];
        var ribbon = emitter.Ribbon ?? throw new ArgumentException("BurstStrip needs a ribbon emitter.", nameof(emitterId));
        if (points.Length < 2)
            return;
        var strip = BeginStrip(emitterId, ribbon);
        _ribbons.StripAttached[strip] = false;   // complete: no live head follows the emitter
        for (int i = 0; i < points.Length; ++i)
        {
            var advance = i == 0 ? 0f : Vector3.Distance(points[i - 1], points[i]);
            LayPoint(strip, in emitter, emitterId, points[i], 0f, advance);
        }
    }

    /// <summary>A free strip of the emitter's, or its oldest if all are in use.</summary>
    public short BeginStrip(short emitterId, RibbonSettings ribbon)
    {
        var ribbons = _ribbons;
        var first = ribbons.EmitterFirstStrip[emitterId];
        short strip = -1;
        for (int i = 0; i < ribbon.Strips; ++i)
        {
            var candidate = (short)(first + (ribbons.EmitterNextStrip[emitterId] + i) % ribbon.Strips);
            if (ribbons.StripCount[candidate] == 0 && !ribbons.StripAttached[candidate])
            {
                strip = candidate;
                break;
            }
        }
        if (strip < 0)
        {
            strip = (short)(first + ribbons.EmitterNextStrip[emitterId]);   // round robin: the oldest
            ++ribbons.StripsRecycled;
        }
        ribbons.EmitterNextStrip[emitterId] = (short)((strip - first + 1) % ribbon.Strips);
        ribbons.StripTail[strip] = 0;
        ribbons.StripCount[strip] = 0;
        ribbons.StripAttached[strip] = true;
        ribbons.StripDistance[strip] = 0f;
        ribbons.StripSeed[strip] = _particles.EmitterRandom[emitterId].NextSingle() * 100f;
        return strip;
    }

    public void LayPoint(int strip, in ParticleEmitter emitter, short emitterId, Vector3 position, float elapsedBeforeSpawn, float advance)
    {
        var ribbons = _ribbons;
        var capacity = ribbons.StripCapacity[strip];
        if (ribbons.StripCount[strip] == capacity)
        {
            ribbons.StripTail[strip] = (ribbons.StripTail[strip] + 1) % capacity;   // full: drop the oldest
            --ribbons.StripCount[strip];
            ++ribbons.PointsDropped;
        }
        var index = ribbons.StripStart[strip] + (ribbons.StripTail[strip] + ribbons.StripCount[strip]) % capacity;
        var point = ParticleSimulationSystem.CreateParticle(in emitter, emitterId, position, elapsedBeforeSpawn, ref _particles.EmitterRandom[emitterId]);
        // Shared, so points die oldest first; or, fading together, ageless until the strip detaches.
        point.Lifetime = emitter.Ribbon!.FadeTogether ? float.PositiveInfinity : emitter.Lifetime;
        ribbons.Points[index] = point;
        ribbons.StripDistance[strip] += advance;
        ribbons.PointDistance[index] = ribbons.StripDistance[strip];
        ribbons.StripLastLaid[strip] = position;
        ++ribbons.StripCount[strip];
    }

    /// <summary>Steps every ribbon's points, strips in parallel, and drops each strip's dead points from its tail.</summary>
    public void Step(float deltaTime)
    {
        _stepJob.DeltaTime = deltaTime;
        _stepJob.Run(_workers, _ribbons.StripsReserved);
    }

    /// <summary>Steps one strip's points and drops the expired ones from its tail; touches only that strip.</summary>
    private void StepStrip(int strip, float deltaTime)
    {
        var ribbons = _ribbons;
        var count = ribbons.StripCount[strip];
        if (count == 0)
            return;
        var points = ribbons.Points;
        var start = ribbons.StripStart[strip];
        var capacity = ribbons.StripCapacity[strip];
        var tail = ribbons.StripTail[strip];
        var motion = _particles.Emitters[ribbons.StripEmitter[strip]].Ribbon!.MotionAlongStrip;
        if (motion.Count == 1 && motion.V0 == 1f)
        {
            for (int k = 0; k < count; ++k)
                ParticleSimulationSystem.StepParticle(_particles, ref points[start + (tail + k) % capacity], deltaTime);
        }
        else
        {
            // Scale each point's step by its place in the strip (k = 0 is the oldest, the tail).
            var inverse = count > 1 ? 1f / (count - 1) : 0f;
            for (int k = 0; k < count; ++k)
            {
                ref var point = ref points[start + (tail + k) % capacity];
                var before = point.Position;
                ParticleSimulationSystem.StepParticle(_particles, ref point, deltaTime);
                point.Position = before + (point.Position - before) * motion.Evaluate(1f - k * inverse);
            }
        }
        while (count > 0 && points[start + tail].Age >= points[start + tail].Lifetime)
        {
            tail = (tail + 1) % capacity;
            --count;
        }
        ribbons.StripTail[strip] = tail;
        ribbons.StripCount[strip] = count;
    }

    /// <summary>
    /// Builds every ribbon run's strips into <paramref name="packet"/>'s one array, for one upload; each run's
    /// range of it is all its emitters' strips as one strip. A run's strips (its instances of a ribbon
    /// template) are joined into one triangle strip by repeating the vertex on either side of each join:
    /// the two triangles across it have no area, so the run is one draw (ribbons don't cull, so the winding
    /// flip doesn't matter).
    /// </summary>
    public void Build(ParticlePacket packet)
    {
        var ribbons = _ribbons;
        var drawLists = _drawLists;
        var emitters = _particles.Emitters;
        // Lay out every strip's vertices first (their counts are known before building), so the strips
        // can then be built in parallel, each into its own range.
        var total = 0;
        _workCount = 0;
        for (int run = 0; run < drawLists.RunCount; ++run)
        {
            packet.RunRibbonStart[run] = total;
            packet.RunRibbonCount[run] = 0;
            if (emitters[_batches.BatchFirstEmitter[drawLists.RunBatch[run]]].Ribbon is null)
                continue;
            for (int k = drawLists.RunEmitterStart[run]; k < drawLists.RunEmitterStart[run + 1]; ++k)
            {
                var id = drawLists.RunEmitters[k];
                ref var emitter = ref emitters[id];
                if (!drawLists.EmitterShown[id])
                    continue;
                var ribbon = emitter.Ribbon!;
                var firstStrip = ribbons.EmitterFirstStrip[id];
                for (int i = 0; i < ribbon.Strips; ++i)
                {
                    var strip = firstStrip + i;
                    if (ribbons.StripCount[strip] == 0)
                        continue;
                    var joining = total > packet.RunRibbonStart[run];
                    var start = joining ? total + 2 : total;
                    var vertices = VertexCount(strip, in emitter, ribbon, start);
                    if (vertices < 4)
                        continue;
                    var w = _workCount++;
                    _workStrip[w] = strip;
                    _workEmitter[w] = id;
                    _workStart[w] = start;
                    _workJoins[w] = joining;
                    total = start + vertices;
                }
            }
            packet.RunRibbonCount[run] = total - packet.RunRibbonStart[run];
        }
        packet.RibbonVertexCount = total;
        if (total == 0)
            return;

        _buildVertices = packet.RibbonVertices;
        _buildJob.SliceSize = Math.Max(MinStripsPerBuildSlice, (_workCount + BuildSlices - 1) / BuildSlices);
        _buildJob.Run(_workers, _workCount);
        var ribbonVertices = packet.RibbonVertices;
        for (int w = 0; w < _workCount; ++w)
        {
            if (!_workJoins[w])
                continue;
            var start = _workStart[w];
            ribbonVertices[start - 2] = ribbonVertices[start - 3];
            ribbonVertices[start - 1] = ribbonVertices[start];
        }
    }

    /// <summary>Builds the strips of work items [start, end) with one slice's scratch.</summary>
    private void BuildWork(int start, int end, Scratch scratch)
    {
        var emitters = _particles.Emitters;
        for (int w = start; w < end; ++w)
        {
            var id = _workEmitter[w];
            ref var emitter = ref emitters[id];
            BuildVertices(_workStrip[w], in emitter, emitter.Ribbon!, _workStart[w], scratch);
        }
    }

    /// <summary>
    /// How many vertices <see cref="BuildVertices"/> will write for <paramref name="strip"/> at
    /// <paramref name="vertexBase"/>: the same counting, without the building.
    /// </summary>
    private int VertexCount(int strip, in ParticleEmitter emitter, RibbonSettings ribbon, int vertexBase)
    {
        var n = Math.Min(_ribbons.StripCount[strip], RibbonStore.MaxSamples);
        if (_ribbons.StripAttached[strip] && n > 0 && n < RibbonStore.MaxSamples && Vector3.Distance(emitter.Position, _ribbons.StripLastLaid[strip]) > 0.01f)
            ++n;
        if (n < 2)
            return 0;
        var samples = Math.Min((n - 1) * Math.Max(1, ribbon.Subdivisions), RibbonStore.MaxSamples - 1) + 1;
        return vertexBase + samples * 2 + 2 > RibbonStore.MaxVertices ? 0 : samples * 2;
    }

    /// <summary>
    /// Appends one strip's vertices: its points oldest first, plus the live head at the emitter while
    /// attached, are joined by a centripetal Catmull-Rom curve and widened toward the camera.
    /// </summary>
    private int BuildVertices(int strip, in ParticleEmitter emitter, RibbonSettings ribbon, int vertexBase, Scratch scratch)
    {
        const int MaxSamples = RibbonStore.MaxSamples;
        var ribbons = _ribbons;
        var count = ribbons.StripCount[strip];
        var start = ribbons.StripStart[strip];
        var capacity = ribbons.StripCapacity[strip];
        var tail = ribbons.StripTail[strip];
        var n = 0;
        for (int k = 0; k < count && n < MaxSamples; ++k, ++n)
        {
            var index = start + (tail + k) % capacity;
            ref var point = ref ribbons.Points[index];
            scratch.CtrlPosition[n] = point.Position;
            scratch.CtrlColor[n] = point.Color.ToVector4();
            scratch.CtrlWidth[n] = point.Size.X;
            scratch.CtrlAge[n] = Math.Clamp(point.Age / point.Lifetime, 0f, 1f);
            scratch.CtrlDistance[n] = ribbons.PointDistance[index];
        }
        if (ribbons.StripAttached[strip] && n > 0 && n < MaxSamples)
        {
            // The live head: exactly at the emitter, so the ribbon never lags its source.
            var head = emitter.Position;
            var beyond = Vector3.Distance(head, ribbons.StripLastLaid[strip]);
            if (beyond > 0.01f)
            {
                scratch.CtrlPosition[n] = head;
                scratch.CtrlColor[n] = emitter.Color.Evaluate(0f).ToVector4();
                scratch.CtrlWidth[n] = emitter.Size.Evaluate(0f).X;
                scratch.CtrlAge[n] = 0f;
                scratch.CtrlDistance[n] = ribbons.StripDistance[strip] + beyond;
                ++n;
            }
        }
        if (n < 2)
            return vertexBase;

        // Samples along the curve: Subdivisions per segment, plus the last point.
        var subdivisions = Math.Max(1, ribbon.Subdivisions);
        var samples = 0;
        for (int i = 0; i < n - 1 && samples < MaxSamples - 1; ++i)
        {
            var p1 = scratch.CtrlPosition[i];
            var p2 = scratch.CtrlPosition[i + 1];
            var p0 = i > 0 ? scratch.CtrlPosition[i - 1] : 2f * p1 - p2;
            var p3 = i + 2 < n ? scratch.CtrlPosition[i + 2] : 2f * p2 - p1;
            // The segment's tangents depend only on its four points: once per segment, not per sample.
            var m1 = Vector3.Zero;
            var m2 = Vector3.Zero;
            var curved = subdivisions > 1 && CentripetalCatmullRomTangents(p0, p1, p2, p3, out m1, out m2);
            for (int s = 0; s < subdivisions && samples < MaxSamples - 1; ++s, ++samples)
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
        if (vertexBase + samples * 2 + 2 > RibbonStore.MaxVertices)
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

        var seed = ribbons.StripSeed[strip];
        var vertices = _buildVertices;
        var viewPosition = _particles.ViewPosition;
        var heat = emitter.HeatBands || emitter.Incandescence > 0f;
        var scroll = ribbon.UVScroll * _particles.SimulationTime;
        var side = Vector3.Zero;
        var v = vertexBase;
        for (int k = 0; k < samples; ++k)
        {
            var position = scratch.SamplePosition[k];
            var tangent = scratch.SamplePosition[Math.Min(k + 1, samples - 1)] - scratch.SamplePosition[Math.Max(k - 1, 0)];
            if (tangent.LengthSquared() > 1e-10f)
                tangent.Normalize();
            var across = Vector3.Cross(tangent, viewPosition - position);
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

    /// <summary>Steps every ribbon strip's points and drops the expired ones from its tail (strips are independent).</summary>
    private sealed class StepJob(RibbonSystem system) : SlicedJob(StripsPerJob)
    {
        public float DeltaTime { get; set; }

        protected override void Run(int start, int end)
        {
            for (int strip = start; strip < end; ++strip)
                system.StepStrip(strip, DeltaTime);
        }
    }

    /// <summary>
    /// Builds the frame's ribbon strips, each into the range laid out for it; a slice per index, each with
    /// its own scratch, so slices never share memory.
    /// </summary>
    private sealed class BuildJob(RibbonSystem system) : SlicedJob(1)
    {
        protected override void Run(int start, int end) =>
            system.BuildWork(start, end, system._scratch[start / SliceSize]);
    }
}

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
    private const int MaxRibbonStrips = 256;
    private const int MaxRibbonPoints = 16384;
    /// <summary>Points of one strip after curve subdivision.</summary>
    private const int MaxRibbonSamples = 2048;
    /// <summary>Vertices one emitter's ribbons can draw in a frame (two per sample).</summary>
    private const int MaxRibbonVertices = 16384;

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

    // Scratch for building one strip: its points (oldest first, then the live head), then the samples
    // along the curve through them.
    private readonly Vector3[] _ribbonCtrlPosition = new Vector3[MaxRibbonSamples];
    private readonly Vector4[] _ribbonCtrlColor = new Vector4[MaxRibbonSamples];
    private readonly float[] _ribbonCtrlWidth = new float[MaxRibbonSamples];
    private readonly float[] _ribbonCtrlAge = new float[MaxRibbonSamples];
    private readonly float[] _ribbonCtrlDistance = new float[MaxRibbonSamples];
    private readonly Vector3[] _ribbonSamplePosition = new Vector3[MaxRibbonSamples];
    private readonly Vector4[] _ribbonSampleColor = new Vector4[MaxRibbonSamples];
    private readonly float[] _ribbonSampleWidth = new float[MaxRibbonSamples];
    private readonly float[] _ribbonSampleAge = new float[MaxRibbonSamples];
    private readonly float[] _ribbonSampleDistance = new float[MaxRibbonSamples];
    private readonly float[] _ribbonSampleAlong = new float[MaxRibbonSamples];
    private readonly RibbonVertex[] _ribbonVertices = new RibbonVertex[MaxRibbonVertices];
    private readonly int[] _ribbonDrawStart = new int[MaxRibbonStrips];
    private readonly int[] _ribbonDrawCount = new int[MaxRibbonStrips];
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
    private void UpdateRibbons(float deltaTime)
    {
        for (int strip = 0; strip < _ribbonStripsReserved; ++strip)
        {
            var count = _stripCount[strip];
            if (count == 0)
                continue;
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
    }

    private bool HasRibbonPoints(short emitterId)
    {
        if (_particleEmitters[emitterId].Ribbon is not { } ribbon)
            return false;
        var first = _emitterFirstStrip[emitterId];
        for (int i = 0; i < ribbon.Strips; ++i)
            if (_stripCount[first + i] > 0)
                return true;
        return false;
    }

    /// <summary>Draws one ribbon emitter's strips, in its turn among the translucent particles.</summary>
    private void DrawRibbons(short emitterId, in ParticleEmitter emitter)
    {
        if (_particleEffect is null || _ribbonVertexBuffer is null || _ribbonTechnique is null)
            return;
        var ribbon = emitter.Ribbon!;
        var first = _emitterFirstStrip[emitterId];
        int vertexCount = 0, draws = 0;
        for (int i = 0; i < ribbon.Strips; ++i)
        {
            var strip = first + i;
            var start = vertexCount;
            vertexCount = BuildRibbonVertices(strip, in emitter, ribbon, vertexCount);
            if (vertexCount - start >= 4)
            {
                _ribbonDrawStart[draws] = start;
                _ribbonDrawCount[draws] = vertexCount - start;
                ++draws;
            }
        }
        if (draws == 0)
            return;

        _ribbonVertexBuffer.SetData(_ribbonVertices, 0, vertexCount, SetDataOptions.Discard);
        _particleEffect.CurrentTechnique = _ribbonTechnique;
        var texture = ApplyEmitterParameters(emitterId, in emitter);
        if (texture)
            GraphicsDevice.SamplerStates[0] = ribbon.UVMode == RibbonUVMode.TileByDistance ? SamplerState.LinearWrap : SamplerState.LinearClamp;
        _particleEffect.Parameters["Ribbon"].SetValue(1f);
        GraphicsDevice.RasterizerState = RibbonRasterizer;   // the band faces the camera, but its winding follows the path
        GraphicsDevice.SetVertexBuffer(_ribbonVertexBuffer);
        var passes = _particleEffect.CurrentTechnique.Passes;
        for (int p = 0; p < passes.Count; ++p)
        {
            passes[p].Apply();
            for (int d = 0; d < draws; ++d)
                GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleStrip, _ribbonDrawStart[d], _ribbonDrawCount[d] - 2);
        }
        GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        _particleEffect.Parameters["Ribbon"].SetValue(0f);
        ResetEmitterParameters(emitterId, in emitter, texture);
    }

    /// <summary>
    /// Appends one strip's vertices: its points oldest first, plus the live head at the emitter while
    /// attached, are joined by a centripetal Catmull-Rom curve and widened toward the camera.
    /// </summary>
    private int BuildRibbonVertices(int strip, in ParticleEmitter emitter, RibbonSettings ribbon, int vertexBase)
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
            _ribbonCtrlPosition[n] = point.Position;
            _ribbonCtrlColor[n] = point.Color.ToVector4();
            _ribbonCtrlWidth[n] = point.Size.X;
            _ribbonCtrlAge[n] = Math.Clamp(point.Age / point.Lifetime, 0f, 1f);
            _ribbonCtrlDistance[n] = _ribbonPointDistance[index];
        }
        if (_stripAttached[strip] && n > 0 && n < MaxRibbonSamples)
        {
            // The live head: exactly at the emitter, so the ribbon never lags its source.
            var head = emitter.Position;
            var beyond = Vector3.Distance(head, _stripLastLaid[strip]);
            if (beyond > 0.01f)
            {
                _ribbonCtrlPosition[n] = head;
                _ribbonCtrlColor[n] = emitter.Color.Evaluate(0f).ToVector4();
                _ribbonCtrlWidth[n] = emitter.Size.Evaluate(0f).X;
                _ribbonCtrlAge[n] = 0f;
                _ribbonCtrlDistance[n] = _stripDistance[strip] + beyond;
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
            var p1 = _ribbonCtrlPosition[i];
            var p2 = _ribbonCtrlPosition[i + 1];
            var p0 = i > 0 ? _ribbonCtrlPosition[i - 1] : 2f * p1 - p2;
            var p3 = i + 2 < n ? _ribbonCtrlPosition[i + 2] : 2f * p2 - p1;
            for (int s = 0; s < subdivisions && samples < MaxRibbonSamples - 1; ++s, ++samples)
            {
                var t = s / (float)subdivisions;
                _ribbonSamplePosition[samples] = subdivisions == 1 ? p1 : CentripetalCatmullRom(p0, p1, p2, p3, t);
                _ribbonSampleColor[samples] = Vector4.Lerp(_ribbonCtrlColor[i], _ribbonCtrlColor[i + 1], t);
                _ribbonSampleWidth[samples] = MathHelper.Lerp(_ribbonCtrlWidth[i], _ribbonCtrlWidth[i + 1], t);
                _ribbonSampleAge[samples] = MathHelper.Lerp(_ribbonCtrlAge[i], _ribbonCtrlAge[i + 1], t);
                _ribbonSampleDistance[samples] = MathHelper.Lerp(_ribbonCtrlDistance[i], _ribbonCtrlDistance[i + 1], t);
            }
        }
        _ribbonSamplePosition[samples] = _ribbonCtrlPosition[n - 1];
        _ribbonSampleColor[samples] = _ribbonCtrlColor[n - 1];
        _ribbonSampleWidth[samples] = _ribbonCtrlWidth[n - 1];
        _ribbonSampleAge[samples] = _ribbonCtrlAge[n - 1];
        _ribbonSampleDistance[samples] = _ribbonCtrlDistance[n - 1];
        ++samples;
        if (vertexBase + samples * 2 > MaxRibbonVertices)
            return vertexBase;

        // Position along the ribbon by arc length: 0 at the head (newest), 1 at the tail.
        var length = 0f;
        _ribbonSampleAlong[0] = 0f;
        for (int k = 1; k < samples; ++k)
        {
            length += Vector3.Distance(_ribbonSamplePosition[k - 1], _ribbonSamplePosition[k]);
            _ribbonSampleAlong[k] = length;
        }
        var inverseLength = length > 0f ? 1f / length : 0f;

        var seed = _stripSeed[strip];
        var heat = emitter.HeatBands || emitter.Incandescence > 0f;
        var scroll = ribbon.UVScroll * _simulationTime;
        var side = Vector3.Zero;
        var v = vertexBase;
        for (int k = 0; k < samples; ++k)
        {
            var position = _ribbonSamplePosition[k];
            var tangent = _ribbonSamplePosition[Math.Min(k + 1, samples - 1)] - _ribbonSamplePosition[Math.Max(k - 1, 0)];
            if (tangent.LengthSquared() > 1e-10f)
                tangent.Normalize();
            var across = Vector3.Cross(tangent, _cameraPosition - position);
            if (across.LengthSquared() > 1e-10f)
                side = Vector3.Normalize(across);       // else: seen end-on, keep the previous side
            var along = 1f - _ribbonSampleAlong[k] * inverseLength;
            var age = _ribbonSampleAge[k];
            var halfWidth = 0.5f * _ribbonSampleWidth[k] * ribbon.WidthAlongStrip.Evaluate(along);
            var u = ribbon.UVMode == RibbonUVMode.TileByDistance
                ? _ribbonSampleDistance[k] / ribbon.TileLength - scroll
                : along;
            var color = new Color(_ribbonSampleColor[k]);
            var erosion = new Vector4(emitter.Erosion.Evaluate(age), seed, emitter.NoiseStrength, emitter.NoiseScale);
            var heatValue = heat ? emitter.Heat.Evaluate(age) : 0f;
            for (int edge = 0; edge < 2; ++edge, ++v)
            {
                var sign = edge == 0 ? -1f : 1f;
                ref var vertex = ref _ribbonVertices[v];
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
    /// The point at <paramref name="t"/> (0..1) between p1 and p2 on a centripetal Catmull-Rom spline,
    /// whose knots are spaced by the square root of the distance between points, so uneven spacing (a
    /// short head segment) neither overshoots nor loops (Yuksel, Schaefer and Keyser, "Parameterization
    /// and applications of Catmull-Rom curves", 2011).
    /// </summary>
    private static Vector3 CentripetalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        var d12 = MathF.Pow(Vector3.DistanceSquared(p1, p2), 0.25f);
        if (d12 < 1e-4f)
            return Vector3.Lerp(p1, p2, t);
        var d01 = MathF.Pow(Vector3.DistanceSquared(p0, p1), 0.25f);
        var d23 = MathF.Pow(Vector3.DistanceSquared(p2, p3), 0.25f);
        if (d01 < 1e-4f) d01 = d12;
        if (d23 < 1e-4f) d23 = d12;
        // Tangents at p1 and p2 for the non-uniform parameterization, scaled to the unit segment.
        var m1 = ((p1 - p0) / d01 - (p2 - p0) / (d01 + d12) + (p2 - p1) / d12) * d12;
        var m2 = ((p2 - p1) / d12 - (p3 - p1) / (d12 + d23) + (p3 - p2) / d23) * d12;
        var t2 = t * t;
        var t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p1 + (t3 - 2f * t2 + t) * m1 + (-2f * t3 + 3f * t2) * p2 + (t3 - t2) * m2;
    }
}

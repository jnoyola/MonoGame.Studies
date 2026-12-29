using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

/// <summary>How the sea moves, as data: a new kind of sea is a new instance of this.</summary>
public sealed record SeaState
{
    public string Name = "Sea";
    /// <summary>Height of the open sea's waves above its level, at most, metres; and the length of the largest.</summary>
    public float Height = 0.15f, Length = 14f;
    /// <summary>0 is round swell, 1 is crests drawn up sharp by the wind.</summary>
    public float Sharpness = 0.6f;
    /// <summary>How readily crests break into foam, 0..1.</summary>
    public float Whitecaps;
    /// <summary>Strength of the small ripples on everything.</summary>
    public float Ripples = 1f;
    /// <summary>Height of the waves that roll in along a shore, metres, and seconds between them.</summary>
    public float Breakers = 0.4f, BreakerPeriod = 6.5f;

    /// <summary>How far the wind pushes crests over: 0 upright, 1 about to fall.</summary>
    public float Lean;

    public static readonly SeaState Still = new() { Name = "Still sea", Height = 0.03f, Length = 9f, Sharpness = 0f, Ripples = 0.55f, Breakers = 0.06f, BreakerPeriod = 7f };
    /// <summary>A quiet beach: hardly a swell outside, and long low waves turning over on the sand.</summary>
    public static readonly SeaState Calm = new() { Name = "Calm sea", Height = 0.2f, Length = 20f, Sharpness = 0.5f, Ripples = 0.85f, Breakers = 0.5f, BreakerPeriod = 7f };
    public static readonly SeaState Breezy = new() { Name = "Breezy sea", Height = 3.2f, Length = 48f, Sharpness = 0.9f, Lean = 0.4f, Whitecaps = 0.62f, Ripples = 1.15f, Breakers = 1.2f, BreakerPeriod = 7f };
    /// <summary>A gale: hills of water that lean, spill and crash on the shore, after Sea of Thieves.</summary>
    public static readonly SeaState Rough = new() { Name = "Rough sea", Height = 13f, Length = 135f, Sharpness = 0.95f, Lean = 0.8f, Whitecaps = 1f, Ripples = 1.35f, Breakers = 7.5f, BreakerPeriod = 11f };

    public static readonly SeaState[] All = [Still, Calm, Breezy, Rough];
}

/// <summary>
/// The sea's surface over time: a fan of twelve Gerstner waves outside, and breakers that follow the coast.
/// The shaders evaluate the same sums (Waves.fxh), so what floats rides the waves that are drawn.
/// The waves never change, only their heights do: one sea passes into another without a jump.
/// </summary>
public sealed class Sea
{
    public const int Count = 12;
    private const float Gravity = 9.81f;

    private readonly float[] _length = new float[Count], _speed = new float[Count], _phase = new float[Count];
    private readonly Vector2[] _k = new Vector2[Count];
    private readonly float[] _amplitude = new float[Count], _target = new float[Count];
    private SeaState _state = SeaState.Calm;
    private float _spacing = 1f, _half = 2048f;
    private float _breakerPhase, _lakePhase;
    private float _sharpness, _whitecaps, _ripples, _breakers, _period = 7f, _lean, _setA, _setB;

    public SeaState State => _state;
    public float Ripples => _ripples;
    public float Whitecaps => _whitecaps;
    public float Breakers => _breakers;
    /// <summary>The most the surface can stand above its level now.</summary>
    public float Highest { get; private set; }

    /// <summary>For the shaders: three each of wave vectors x and z, heights, phases and fades, four waves in each.</summary>
    public readonly Vector4[] Waves = new Vector4[15];
    /// <summary>Sharpness, share of the waves that lakes get, half the world's size.</summary>
    public Vector4 Shape;
    /// <summary>Height, phase of the first at the shore, one over the period; and the slow lap of lakes.</summary>
    public Vector4 Breaking;

    /// <summary>Phases of the two envelopes that gather waves into sets, and the wind's direction.</summary>
    public Vector4 Sets;
    /// <summary>Whitecaps, how far crests lean, one over the height of a high crest.</summary>
    public Vector4 Look;
    private static readonly Vector2 Wind = new(MathF.Cos(0.5f), MathF.Sin(0.5f));

    public Sea()
    {
        for (int i = 0; i < Count; ++i)
        {
            _length[i] = 170f * MathF.Pow(0.72f, i);
            // Fanned about the wind, the short ones wider; never two in step.
            var angle = 0.5f + (i % 2 == 0 ? 1f : -1f) * (0.07f + 0.09f * i);
            var k = MathF.Tau / _length[i];
            _k[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * k;
            _speed[i] = MathF.Sqrt(Gravity * k);
            _phase[i] = i * 2.1f;
        }
    }

    /// <summary>Chooses the sea; <paramref name="now"/> skips the change.</summary>
    /// <param name="spacing">Metres between the finest mesh's vertices: waves it can't bend to are left out.</param>
    public void Set(SeaState state, float spacing, float worldSize, bool now)
    {
        (_state, _spacing, _half) = (state, spacing, worldSize * 0.5f);
        var sum = 0f;
        for (int i = 0; i < Count; ++i)
        {
            var x = _length[i] / state.Length;
            _target[i] = MathF.Pow(x, 0.95f) * (x > 1f ? MathF.Exp(-(x - 1f) * (x - 1f) * 7f) : 1f);
            sum += _target[i];
        }
        for (int i = 0; i < Count; ++i)
            _target[i] *= state.Height / sum * Math.Clamp(_length[i] / (_spacing * 1.5f) - 1.7f, 0f, 1f);
        if (now)
        {
            Ease(1f);
            Update(0f);
        }
    }

    private void Ease(float amount)
    {
        for (int i = 0; i < Count; ++i)
            _amplitude[i] += (_target[i] - _amplitude[i]) * amount;
        _sharpness += (_state.Sharpness - _sharpness) * amount;
        _whitecaps += (_state.Whitecaps - _whitecaps) * amount;
        _ripples += (_state.Ripples - _ripples) * amount;
        _breakers += (_state.Breakers - _breakers) * amount;
        _lean += (_state.Lean - _lean) * amount;
        _period += (_state.BreakerPeriod - _period) * amount;
    }

    public void Update(float dt)
    {
        Ease(1f - MathF.Exp(-dt * 0.8f));
        _breakerPhase = (_breakerPhase + dt / _period) % 1000f;
        _lakePhase = (_lakePhase + dt * 0.75f) % MathF.Tau;
        _setA = (_setA - dt * 0.075f) % MathF.Tau;
        _setB = (_setB - dt * 0.041f) % MathF.Tau;
        var sum = 0f;
        for (int i = 0; i < Count; ++i)
        {
            _phase[i] = (_phase[i] - _speed[i] * dt) % MathF.Tau;
            sum += _amplitude[i];
        }
        Highest = sum + _breakers;
        for (int v = 0; v < 3; ++v)
        {
            var o = v * 4;
            Waves[v] = new Vector4(_k[o].X, _k[o + 1].X, _k[o + 2].X, _k[o + 3].X);
            Waves[3 + v] = new Vector4(_k[o].Y, _k[o + 1].Y, _k[o + 2].Y, _k[o + 3].Y);
            Waves[6 + v] = new Vector4(_amplitude[o], _amplitude[o + 1], _amplitude[o + 2], _amplitude[o + 3]);
            Waves[9 + v] = new Vector4(_phase[o], _phase[o + 1], _phase[o + 2], _phase[o + 3]);
            // Gone before the mesh is too coarse for it: a node's quads are at most a 160th of its distance.
            Waves[12 + v] = new Vector4(1f / _length[o], 1f / _length[o + 1], 1f / _length[o + 2], 1f / _length[o + 3]) * (1f / 26f);
        }
        Shape = new Vector4(_sharpness, MathF.Min(0.6f, 0.05f / MathF.Max(sum, 0.01f)), _half, 1f / MathF.Max(sum * 1.4f, 0.4f));
        Sets = new Vector4(_setA, _setB, Wind.X, Wind.Y);
        Look = new Vector4(_whitecaps, _lean * 0.45f / MathF.Max(sum, 0.5f), 1f / MathF.Max(sum * 0.6f, 2.8f), 0f);
        Breaking = new Vector4(_breakers, _breakerPhase, 1f / _period, _lakePhase);
    }

    /// <summary>The surface over a place, now.</summary>
    /// <param name="depth">Depth of the water at rest.</param>
    /// <param name="level">Its level at rest: the sea has waves, lakes only a little of them.</param>
    /// <param name="coast">Distance to the coast, positive at sea, and the direction away from it.</param>
    public SeaSample At(float x, float z, float depth, float level, Vector3 coast)
    {
        var sample = new SeaSample();
        var isSea = MathF.Abs(level - WorldRecipe.SeaLevel) < 0.01f;
        var (share, edge) = Share(x, z, depth, coast.X, isSea);
        var shore = new Vector2(coast.Y, coast.Z);
        // Waves also push water sideways: find the spot whose water is here now.
        var here = new Vector2(x, z);
        var from = here;
        for (int pass = 0; pass < 4; ++pass)
        {
            sample = Open(from, share, out var push);
            if (isSea)
                push += Breaker(from, depth, MathF.Max(coast.X + Vector2.Dot(from - here, shore), 0f), shore, edge, ref sample);
            from = here - push;
        }
        return sample;
    }

    /// <summary>Where the sea's water that rests at a place is now: how far it is moved, up and sideways, as the shaders move a vertex.</summary>
    public Vector3 Moved(float x, float z, float depth, Vector3 coast)
    {
        var (share, edge) = Share(x, z, depth, coast.X, true);
        var from = new Vector2(x, z);
        var sample = Open(from, share, out var push);
        push += Breaker(from, depth, MathF.Max(coast.X, 0f), new Vector2(coast.Y, coast.Z), edge, ref sample);
        return new Vector3(push.X, sample.Height, push.Y);
    }

    /// <summary>How much of the open sea's waves a place gets; and of all waves, near the world's edge.</summary>
    private (float Share, float Edge) Share(float x, float z, float depth, float coast, bool isSea)
    {
        var edge = Math.Clamp((_half - MathF.Max(MathF.Abs(x), MathF.Abs(z))) / 250f, 0f, 1f);
        var sets = 0.74f + 0.25f * MathF.Sin(x * 0.0091f + z * 0.0058f + _setA) + 0.25f * MathF.Sin(z * 0.0131f - x * 0.0067f + _setB);
        var open = isSea ? Noise.SmoothStep(0f, 70f, coast) * edge * Math.Clamp(depth * Shape.W, 0f, 1f) * sets : 0f;
        var lake = Shape.Y * Math.Clamp(depth * 0.4f, 0f, 1f) * edge;
        return (MathF.Max(open, lake), edge);
    }

    private SeaSample Open(Vector2 from, float share, out Vector2 push)
    {
        var sample = new SeaSample();
        push = Vector2.Zero;
        for (int i = 0; i < Count; ++i)
        {
            var a = _amplitude[i] * share;
            var (sin, cos) = MathF.SinCos(Vector2.Dot(from, _k[i]) + _phase[i]);
            sample.Height += a * sin;
            sample.Lean += _k[i] * (a * cos);
            push += _k[i] * (_length[i] / MathF.Tau * a * _sharpness * cos);
            sample.Fold += a * MathF.Tau / _length[i] * sin;
        }
        var over = MathF.Max(sample.Height, 0f);
        push += Wind * (Look.Y * over * over);
        return sample;
    }

    /// <summary>Adds the breaker over a place, and returns how far it is pushed toward the shore.</summary>
    private Vector2 Breaker(Vector2 from, float depth, float coast, Vector2 shore, float edge, ref SeaSample sample)
    {
        var travel = Phase(from.X, from.Y, coast);
        var wave = MathF.Floor(travel);
        var t = travel - wave;
        // No two the same, nor one along its whole length; dying away out at sea; and no higher than the water is deep.
        var varied = 0.72f + 0.16f * MathF.Sin(wave * 2.4f + from.X * 0.031f - from.Y * 0.027f)
            + 0.18f * MathF.Sin(wave * 4.1f - from.X * 0.083f + from.Y * 0.097f);
        var tall = _breakers * varied * (1f - Noise.SmoothStep(24f + _breakers * 8f, 70f + _breakers * 22f, coast));
        var crest = MathF.Min(tall, MathF.Max(depth, 0f) * 0.85f) * edge;
        var back = MathF.Max(1f - (t - 0.14f) / 0.86f, 0f);
        var shape = t < 0.14f ? Noise.SmoothStep(0f, 0.14f, t) : back * back;
        var turn = (1f - Noise.SmoothStep(1.9f, 3.6f, depth / MathF.Max(crest + 0.12f, 0.05f))) * Noise.SmoothStep(0.02f, 0.25f, crest);
        sample.Height += crest * (shape - 0.3f);
        sample.Crashing = shape > 0.6f ? turn * crest : 0f;
        return shore * (-turn * 1.15f * crest * shape * shape * shape);
    }

    /// <summary>Counts breakers as they pass a place; whole at the foot of each.</summary>
    public float Phase(float x, float z, float coast) => 2.9f * MathF.Sqrt(MathF.Max(coast, 0f) + 0.6f) * Breaking.Z + _breakerPhase + Bend(x, z);

    /// <summary>Distance from the coast of the breaker nearest to a place, along the line to the shore; or -1.</summary>
    public float CrestNear(float x, float z, float coast)
    {
        var root = (MathF.Floor(Phase(x, z, coast)) + 0.13f - _breakerPhase - Bend(x, z)) / (2.9f * Breaking.Z);
        return root > 0.78f ? root * root - 0.6f : -1f;
    }

    private static float Bend(float x, float z) => MathF.Sin(x * 0.021f + z * 0.013f) * 0.2f + MathF.Sin(z * 0.037f - x * 0.017f) * 0.12f;
    public static Vector2 WindDirection => Wind;
}

/// <summary>The sea's surface at a place.</summary>
public struct SeaSample
{
    /// <summary>Metres above its level at rest.</summary>
    public float Height;
    /// <summary>Its slope along x and z.</summary>
    public Vector2 Lean;
    /// <summary>How far the water is drawn together: above about 0.5 a crest breaks.</summary>
    public float Fold;
    /// <summary>Height of the breaker turning over here, if one is.</summary>
    public float Crashing;
}

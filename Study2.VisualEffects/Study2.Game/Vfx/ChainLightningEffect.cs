using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Rendering;

namespace Study2.Game.Vfx;

/// <summary>
/// Data for lightning that leaps from a caster through a chain of targets (cf. Diablo's and World of
/// Warcraft's Chain Lightning): each link is a jagged arc between two points, struck again in a new shape
/// every <see cref="RestrikeInterval"/> while it lasts, so it flickers. Each strike is laid into ribbon
/// strips in one go (<see cref="IParticleHost.BurstStrip"/>), one per <see cref="Arcs"/> layer.
/// </summary>
public sealed class ChainLightningDefinition
{
    public required string Name { get; init; }

    /// <summary>
    /// Ribbon emitters that draw every strike along the same path, e.g. a thin hot core and a wide faint
    /// glow. Each needs enough strips for the strikes alive at once across every link.
    /// </summary>
    public required ParticleEmitter[] Arcs { get; init; }

    /// <summary>Seconds between one link striking and the next (the leap from target to target).</summary>
    public float HopDelay { get; init; } = 0.12f;

    /// <summary>Seconds each link keeps re-striking after its first strike.</summary>
    public float LinkDuration { get; init; } = 0.3f;

    /// <summary>Seconds between strikes of one link: each draws a new jagged shape (the flicker).</summary>
    public float RestrikeInterval { get; init; } = 0.06f;

    /// <summary>Halvings of each arc by midpoint displacement: 2^Levels + 1 points per strike.</summary>
    public int Levels { get; init; } = 6;

    /// <summary>Largest sideways offset of the arc's midpoint, as a fraction of the link's length.</summary>
    public float Jaggedness { get; init; } = 0.15f;

    /// <summary>How much the offset shrinks per level (0.5 = halves: the classic fractal look; higher = rougher).</summary>
    public float Roughness { get; init; } = 0.55f;

    /// <summary>Burst layers fired at each target as the arc reaches it; Forward aims along the link.</summary>
    public BurstLayer[] Impact { get; init; } = [];

    /// <summary>Light flashed at each target as the arc reaches it (should have a lifetime), if any.</summary>
    public EffectLightDefinition? ImpactLight { get; init; }
}

/// <summary>Runtime instance of a <see cref="ChainLightningDefinition"/>.</summary>
public sealed class ChainLightningEffect
{
    /// <summary>Targets one chain can leap through.</summary>
    public const int MaxTargets = 8;

    private readonly IParticleHost _host;
    private readonly short[] _arcIds;
    private readonly BurstEffect _impact;
    private readonly EffectLight[] _lights = new EffectLight[MaxTargets];
    private readonly Vector3[] _path;
    private readonly Vector3[] _chain = new Vector3[MaxTargets + 1];   // caster, then each target
    private readonly float[] _nextStrike = new float[MaxTargets];
    private readonly int[] _strikes = new int[MaxTargets];
    private int _links;
    private int _seed;
    private float _elapsed;

    public ChainLightningEffect(ChainLightningDefinition definition, IParticleHost host)
    {
        if (definition.Levels is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(definition), "Levels must be 1 to 10.");
        Definition = definition;
        _host = host;
        _arcIds = new short[definition.Arcs.Length];
        for (int i = 0; i < _arcIds.Length; ++i)
        {
            var arc = definition.Arcs[i];
            if (arc.Ribbon is null)
                throw new ArgumentException("Chain lightning arcs must be ribbon emitters.", nameof(definition));
            arc.EmissionRate = 0f;
            arc.IsPositionDriven = true;
            _arcIds[i] = host.AddEmitter(in arc);
        }
        _impact = new BurstEffect(definition.Impact, host);
        if (definition.ImpactLight is { } light)
            for (int i = 0; i < MaxTargets; ++i)
                _lights[i] = new EffectLight(light, seed: 31f + 7f * i);
        _path = new Vector3[(1 << definition.Levels) + 1];
    }

    public ChainLightningDefinition Definition { get; }

    /// <summary>Back to as built: no chain, lights out (for reuse from a pool; the emitters are reset by their owner).</summary>
    public void Reset()
    {
        _impact.Reset();
        for (int i = 0; i < MaxTargets; ++i)
            _lights[i].Stop();
        _links = 0;
        _elapsed = 0f;
    }

    /// <param name="seed">Picks the arcs' shapes: the same seed strikes the same way.</param>
    public void Fire(Vector3 start, ReadOnlySpan<Vector3> targets, int seed = 0)
    {
        if (targets.Length is 0 or > MaxTargets)
            throw new ArgumentOutOfRangeException(nameof(targets), $"Chain lightning takes 1 to {MaxTargets} targets.");
        _chain[0] = start;
        targets.CopyTo(_chain.AsSpan(1));
        _links = targets.Length;
        _seed = seed;
        _elapsed = 0f;
        for (int link = 0; link < _links; ++link)
        {
            _nextStrike[link] = link * Definition.HopDelay;
            _strikes[link] = 0;
        }
    }

    public void Update(float deltaTime)
    {
        _impact.Update(deltaTime);
        for (int i = 0; i < MaxTargets; ++i)
            _lights[i].Update(deltaTime);

        _elapsed += deltaTime;
        for (int link = 0; link < _links; ++link)
        {
            var end = link * Definition.HopDelay + Definition.LinkDuration;
            while (_nextStrike[link] <= _elapsed && _nextStrike[link] < end)
            {
                Strike(link);
                _nextStrike[link] += Definition.RestrikeInterval;
            }
        }
    }

    /// <summary>Whether every link has struck for the last time and the impacts' lights, bursts and decals are over.</summary>
    public bool HasPlayedOut
    {
        get
        {
            if (_links > 0 && _elapsed < (_links - 1) * Definition.HopDelay + Definition.LinkDuration)
                return false;
            foreach (ref readonly var light in _lights.AsSpan())
                if (light.IsLit)
                    return false;
            return _impact.HasPlayedOut;
        }
    }

    /// <summary>Lays one new jagged arc along a link; the first strike also hits its target.</summary>
    private void Strike(int link)
    {
        var from = _chain[link];
        var to = _chain[link + 1];
        var rng = new XorShiftRandom(((_seed * MaxTargets + link) * 1024) + _strikes[link]);
        BuildArc(from, to, ref rng);
        foreach (var id in _arcIds)
            _host.BurstStrip(id, _path);

        if (_strikes[link] == 0)
        {
            var direction = to - from;
            direction = direction.LengthSquared() > 1e-8f ? Vector3.Normalize(direction) : Vector3.Forward;
            _impact.Trigger(to, direction, Vector3.Zero);
            if (_lights[link].Definition is not null)
                _lights[link].Start(to);
        }
        ++_strikes[link];
    }

    /// <summary>
    /// Midpoint displacement (Fournier, Fussell and Carpenter, "Computer Rendering of Stochastic Models",
    /// 1982): the straight line from <paramref name="from"/> to <paramref name="to"/> is halved again and
    /// again, each new midpoint pushed sideways at random by an offset that shrinks every level, so the
    /// arc is jagged at every scale. Cf. the noise on Unreal Cascade's beam emitters and Niagara beams.
    /// </summary>
    private void BuildArc(Vector3 from, Vector3 to, ref XorShiftRandom rng)
    {
        var count = _path.Length - 1;
        _path[0] = from;
        _path[count] = to;
        var offset = Vector3.Distance(from, to) * Definition.Jaggedness;
        for (int step = count; step > 1; step /= 2)
        {
            for (int i = 0; i < count; i += step)
            {
                var a = _path[i];
                var b = _path[i + step];
                var along = b - a;
                // A random direction across the segment.
                var axis = MathF.Abs(along.Y) < 0.9f * along.Length() ? Vector3.Up : Vector3.Right;
                var u = Vector3.Normalize(Vector3.Cross(along, axis));
                var v = Vector3.Normalize(Vector3.Cross(along, u));
                var angle = rng.NextSingle() * MathHelper.TwoPi;
                var push = (MathF.Cos(angle) * u + MathF.Sin(angle) * v) * (offset * (rng.NextSingle() * 2f - 1f));
                _path[i + step / 2] = 0.5f * (a + b) + push;
            }
            offset *= Definition.Roughness;
        }
    }

    public void AddLights(PointLightList lights)
    {
        for (int i = 0; i < MaxTargets; ++i)
            _lights[i].AddTo(lights);
    }

    public void AddDecals(DecalList decals) => _impact.AddDecals(decals);
}

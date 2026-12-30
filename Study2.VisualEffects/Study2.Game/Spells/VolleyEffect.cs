using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Study2.Game.Effects;
using Study2.Game.Rendering;
using Study2.Game.Vfx;

namespace Study2.Game.Spells;

/// <summary>How a volley's bolts are shared among several targets (<see cref="VolleyDefinition.TargetOrder"/>).</summary>
public enum VolleyTargetOrder : byte
{
    /// <summary>
    /// Bolts go to the targets in turn (5 bolts, 3 targets: ABCAB): every target is struck early and
    /// the hits are spread as evenly as the count allows.
    /// </summary>
    RoundRobin = 0,

    /// <summary>Each target takes its share of bolts in a row (5 bolts, 3 targets: AABBC): focused bursts.</summary>
    Grouped = 1,
}

/// <summary>
/// Several copies of a seeking projectile fired in quick succession at one target or shared among
/// several, each swung out to a different side so they fan apart and converge (cf. multi-projectile
/// abilities such as Diablo's Multishot or Path of Exile's Additional Projectiles, which fire copies of
/// one projectile definition spread across an arc; D&D's Magic Missile, whose darts may be divided
/// among targets).
/// </summary>
public sealed class VolleyDefinition
{
    public required string Name { get; init; }

    /// <summary>Each bolt; its <see cref="ProjectileDefinition.Seek"/> sets off toward its side of the fan.</summary>
    public required ProjectileDefinition Projectile { get; init; }

    public int Count { get; init; } = 3;

    /// <summary>Seconds between launches; each bolt lands whenever it catches its target.</summary>
    public float Interval { get; init; } = 0.07f;

    /// <summary>
    /// Arc, in radians around the line to the target, that the bolts' launch sides span, centred on up
    /// (π: from straight left through up to straight right). Bolts are launched across it in order.
    /// </summary>
    public float FanArc { get; init; } = MathHelper.Pi * 0.75f;

    /// <summary>How the bolts are shared when the volley is fired at several targets.</summary>
    public VolleyTargetOrder TargetOrder { get; init; }
}

/// <summary>Runtime instance of a <see cref="VolleyDefinition"/>: one <see cref="ProjectileEffect"/> per bolt.</summary>
public sealed class VolleyEffect
{
    private readonly ProjectileEffect[] _bolts;
    private float _elapsed;
    private int _launched;
    /// <summary>Targets one volley can be shared among.</summary>
    public const int MaxTargets = 8;

    private Vector3 _start;
    private readonly Vector3[] _targets = new Vector3[MaxTargets];
    private int _targetCount;
    private int _seed;
    private bool _trailsHeld;   // held trails not yet released (ProjectileDefinition.HoldTrailsAfterImpact)

    public VolleyEffect(VolleyDefinition definition, IParticleHost host)
    {
        if (definition.Projectile.Seek is null)
            throw new ArgumentException("A volley's projectile needs a seeking path to fan out.", nameof(definition));
        Definition = definition;
        _bolts = new ProjectileEffect[definition.Count];
        for (int i = 0; i < _bolts.Length; ++i)
            _bolts[i] = new ProjectileEffect(definition.Projectile, host);
        _launched = _bolts.Length;
    }

    public VolleyDefinition Definition { get; }

    public void Initialize(ContentManager content)
    {
        foreach (var bolt in _bolts)
            bolt.Initialize(content);
    }

    /// <summary>Back to as built: nothing launched (for reuse from a pool; the emitters are reset by their owner).</summary>
    public void Reset()
    {
        foreach (var bolt in _bolts)
            bolt.Reset();
        _elapsed = 0f;
        _launched = _bolts.Length;
        _targetCount = 0;
        _trailsHeld = false;
    }

    /// <summary>Starts the volley at one target: the first bolt now, the rest one <see cref="VolleyDefinition.Interval"/> apart.</summary>
    /// <param name="seed">Picks the bolts' variations (a seeking flight's wander): the same seed flies the same volley.</param>
    public void Fire(Vector3 start, Vector3 target, int seed = 0) => Fire(start, new ReadOnlySpan<Vector3>(in target), seed);

    /// <summary>Starts the volley, sharing its bolts among the targets by <see cref="VolleyDefinition.TargetOrder"/>.</summary>
    public void Fire(Vector3 start, ReadOnlySpan<Vector3> targets, int seed = 0)
    {
        if (targets.Length is 0 or > MaxTargets)
            throw new ArgumentOutOfRangeException(nameof(targets), $"A volley takes 1 to {MaxTargets} targets.");
        _start = start;
        targets.CopyTo(_targets);
        _targetCount = targets.Length;
        _seed = seed;
        _elapsed = 0f;
        _launched = 0;
        _trailsHeld = Definition.Projectile.HoldTrailsAfterImpact;
    }

    /// <summary>
    /// Moves target <paramref name="index"/> (as passed to <see cref="Fire(Vector3, ReadOnlySpan{Vector3}, int)"/>):
    /// bolts in flight toward it steer after it, and bolts not yet launched set off toward its new place.
    /// </summary>
    public void MoveTarget(int index, Vector3 position)
    {
        if ((uint)index >= (uint)_targetCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        _targets[index] = position;
        for (int i = 0; i < _bolts.Length; ++i)
            if (_bolts[i].InFlight && TargetIndexOf(i) == index)
                _bolts[i].Target = position;
    }

    public void Update(float deltaTime)
    {
        _elapsed += deltaTime;
        for (int i = 0; i < _bolts.Length; ++i)
        {
            var launchTime = i * Definition.Interval;
            if (i >= _launched && _elapsed >= launchTime)
            {
                // Launched part-way through this frame: fly only the part of the frame since its launch.
                var target = TargetOf(i);
                _bolts[i].Launch(_start, target, LaunchSide(i, target), variant: _seed * _bolts.Length + i);
                _bolts[i].Update(_elapsed - launchTime);
                _launched = i + 1;
            }
            else
            {
                _bolts[i].Update(deltaTime);   // in flight, or still playing out its last impact
            }
        }

        // Held trails let go together once the last bolt has landed, so they fade out as one.
        if (_trailsHeld && _launched == _bolts.Length && !AnyInFlight())
        {
            foreach (var bolt in _bolts)
                bolt.ReleaseTrails();
            _trailsHeld = false;
        }
    }

    /// <summary>Whether every bolt has been launched and has played out.</summary>
    public bool HasPlayedOut
    {
        get
        {
            if (_launched < _bolts.Length || _trailsHeld)
                return false;
            foreach (var bolt in _bolts)
                if (!bolt.HasPlayedOut)
                    return false;
            return true;
        }
    }

    private bool AnyInFlight()
    {
        foreach (var bolt in _bolts)
            if (bolt.InFlight)
                return true;
        return false;
    }

    /// <summary>The target bolt <paramref name="index"/> is sent at.</summary>
    private Vector3 TargetOf(int index) => _targets[TargetIndexOf(index)];

    private int TargetIndexOf(int index) => Definition.TargetOrder == VolleyTargetOrder.Grouped
        ? index * _targetCount / _bolts.Length
        : index % _targetCount;

    /// <summary>Bolt <paramref name="index"/>'s side, perpendicular to the line to its target.</summary>
    private Vector3 LaunchSide(int index, Vector3 target)
    {
        var line = Vector3.Normalize(target - _start);
        var up = Vector3.Up - line * Vector3.Dot(Vector3.Up, line);
        up = up.LengthSquared() > 1e-6f ? Vector3.Normalize(up) : Vector3.Forward;
        var right = Vector3.Cross(line, up);
        var f = _bolts.Length > 1 ? index / (float)(_bolts.Length - 1) - 0.5f : 0f;
        var angle = f * Definition.FanArc;
        return up * MathF.Cos(angle) + right * MathF.Sin(angle);
    }

    public void AddLights(PointLightList lights)
    {
        foreach (var bolt in _bolts)
            bolt.AddLights(lights);
    }

    public void AddDecals(DecalList decals)
    {
        foreach (var bolt in _bolts)
            bolt.AddDecals(decals);
    }

    public void AddFlames(FlameList flames, Vector3 cameraPosition, Matrix view)
    {
        foreach (var bolt in _bolts)
            bolt.AddFlames(flames, cameraPosition, view);
    }
}

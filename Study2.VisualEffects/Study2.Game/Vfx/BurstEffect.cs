using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Rendering;

namespace Study2.Game.Vfx;

/// <summary>The particle system services an effect needs.</summary>
public interface IParticleHost
{
    /// <summary>Registers an emitter and returns its id.</summary>
    short AddEmitter(in ParticleEmitter emitter);

    ref ParticleEmitter Emitter(short id);

    /// <summary>Spawns <paramref name="count"/> particles at once from the emitter, placed and aimed as given.</summary>
    void Burst(short id, int count, Vector3 position, Vector3 direction, Vector3 velocity);

    /// <summary>
    /// Lays a whole ribbon strip at once through <paramref name="points"/>, in order, from a ribbon emitter
    /// (e.g. a lightning arc). The strip is complete (no live head) and its points share one birth, so
    /// they live and fade together. Cf. Unity VFX Graph strips spawned in one burst, Niagara beams.
    /// </summary>
    void BurstStrip(short id, ReadOnlySpan<Vector3> points);

    /// <summary>Registers a decal mask (content path) and returns its atlas slot; call before content loads.</summary>
    int DecalMask(string asset);
}

public enum BurstAim
{
    /// <summary>World up.</summary>
    Up,
    /// <summary>Along the trigger's forward direction (e.g. a projectile's flight).</summary>
    Forward,
}

/// <param name="Emitter">Template for this layer.</param>
/// <param name="Count">Particles spawned at once.</param>
/// <param name="Aim">Emitter direction when the layer fires.</param>
/// <param name="InheritsVelocity">Whether particles receive the trigger velocity (scaled by the emitter's inheritance factor).</param>
/// <param name="Delay">Seconds after the trigger that this layer fires (cf. Unity burst Time, Niagara Spawn Burst Instantaneous Spawn Time).</param>
/// <param name="Offset">World-space offset from the trigger point (e.g. dust starting just above the ground).</param>
/// <param name="Cycles">How many times the burst fires (cf. Unity burst Cycles; Niagara Spawn Burst with a loop count).</param>
/// <param name="Interval">Seconds between cycles (cf. Unity burst Interval). Sustained effects use many short cycles.</param>
public sealed record BurstLayer(ParticleEmitter Emitter, int Count, BurstAim Aim = BurstAim.Up, bool InheritsVelocity = false, float Delay = 0f, Vector3 Offset = default, int Cycles = 1, float Interval = 0f);

/// <summary>
/// A decal an effect leaves on the surfaces around it (cracks, frost, scorch marks): a box projected
/// down from the trigger point, its mask, colour and erosion animated over its life. Cf. Niagara's
/// decal renderer and Unity VFX Graph's Output Decal (decals driven by effect data over lifetime).
/// </summary>
public sealed record DecalLayer
{
    /// <summary>Content path of the mask (red channel); bright = covered first as erosion falls.</summary>
    public required string Mask { get; init; }

    /// <summary>Width (X) and length (Z) of the decal's box, in world units.</summary>
    public required Vector2 Size { get; init; }

    /// <summary>Height of the box: surfaces within half of it above or below the decal's centre receive it.</summary>
    public float Depth { get; init; } = 1f;

    /// <summary>Rotation about world up, in radians, like <see cref="Matrix.CreateRotationY"/> (counterclockwise seen from above).</summary>
    public float Yaw { get; init; }

    /// <summary>Albedo and opacity over normalized life.</summary>
    public required ColorCurve Color { get; init; }

    /// <summary>Mask threshold over normalized life: 0 shows the whole mask, 1 none (gradient-mask erosion).</summary>
    public FloatCurve Erosion { get; init; } = 0f;

    /// <summary>Width of the erosion edge: 1 = hard cut, lower = softer.</summary>
    public float EdgeHardness { get; init; } = 0.9f;

    /// <summary>
    /// How much the decal's opacity follows its mask (0 = flat, as one solid shape; 1 = dense where the
    /// mask is bright, thinning where it is faint), e.g. a scorch charred at the centre with thin soot
    /// streaks outward, through which the ground shows.
    /// </summary>
    public float MaskDensity { get; init; }

    /// <summary>
    /// Colour of the light the decal emits (HDR, may exceed 1), e.g. freshly burnt ground still glowing;
    /// scaled by <see cref="Emission"/>. Cf. Godot's Decal emission energy, Unreal's decal emissive.
    /// </summary>
    public Vector3 EmissionColor { get; init; }

    /// <summary>Emission intensity over normalized life (0 = none).</summary>
    public FloatCurve Emission { get; init; } = 0f;

    /// <summary>Mask threshold of the glowing part over normalized life: rising, the glow shrinks to the
    /// brightest (centre) of the mask as it cools, while the decal's colour stays.</summary>
    public FloatCurve GlowErosion { get; init; } = 0.5f;

    /// <summary>Width of the glow's edge in mask units: small = a crisp hot spot, larger = a gradient from
    /// the glow colour into the decal's colour.</summary>
    public float GlowSoftness { get; init; } = 0.1f;

    public required float Lifetime { get; init; }

    /// <summary>Seconds after the trigger that the decal appears.</summary>
    public float Delay { get; init; }

    /// <summary>World-space offset of the decal's centre from the trigger point.</summary>
    public Vector3 Offset { get; init; }
}

/// <summary>Data for a one-shot effect made of timed particle bursts (cf. a Niagara system of burst emitters).</summary>
public sealed class BurstEffectDefinition
{
    public required string Name { get; init; }
    public required BurstLayer[] Layers { get; init; }

    /// <summary>Decals the effect leaves, each on its own timeline from the trigger.</summary>
    public DecalLayer[] Decals { get; init; } = [];

    /// <summary>
    /// The space the effect's visible body fills over its life, relative to its trigger point: particle
    /// extents measured from a run, rounded, with faint stragglers left out (cf. Niagara's Fixed Bounds,
    /// Unity's custom culling bounds). Review cameras frame it; specks such as far-flung pebbles or the
    /// geyser's highest spray may leave it, so it isn't yet suitable for culling.
    /// </summary>
    public required BoundingBox Bounds { get; init; }

    /// <summary>
    /// Seconds from the trigger until the last particle can die: the latest layer's final cycle plus its
    /// longest lifetime (cf. Niagara's system "Max Duration"/completion, Unity's main-module Duration +
    /// Start Lifetime). Re-triggering sooner overlaps the previous play.
    /// </summary>
    public float Duration
    {
        get
        {
            float duration = 0f;
            foreach (var layer in Layers)
            {
                var e = layer.Emitter;
                float end = layer.Delay + (layer.Cycles - 1) * layer.Interval + e.Lifetime + 0.5f * e.LifetimeRandomness;
                duration = MathF.Max(duration, end);
            }
            foreach (var decal in Decals)
                duration = MathF.Max(duration, decal.Delay + decal.Lifetime);
            return duration;
        }
    }
}

/// <summary>
/// Runtime instance of a set of <see cref="BurstLayer"/>s: registers one emitter per layer and fires
/// each layer's burst at its delay after <see cref="Trigger"/>, and adds its live decals each frame
/// (<see cref="AddDecals"/>). Re-triggering restarts the bursts; each trigger's decals live on
/// independently (up to <see cref="MaxDecalPlays"/> triggers at once, oldest replaced), so a mark
/// outlasts the next hit the way engines spawn one decal per impact.
/// </summary>
public sealed class BurstEffect
{
    private readonly IParticleHost _host;
    private readonly BurstLayer[] _layers;
    private readonly short[] _ids;
    private readonly int[] _cyclesFired;
    private readonly DecalLayer[] _decals = [];
    private readonly int[] _decalSlots = [];
    private bool _triggered;
    /// <summary>Triggers whose decals may still be alive: where, and when on <see cref="_clock"/>.</summary>
    public const int MaxDecalPlays = 4;
    private readonly Vector3[] _decalPlayPosition = new Vector3[MaxDecalPlays];
    private readonly float[] _decalPlayStart = new float[MaxDecalPlays];
    private int _decalPlays;
    private int _nextDecalPlay;
    private float _clock;   // time since the first trigger
    private Vector3 _position;
    private Vector3 _forward;
    private Vector3 _velocity;
    private float _time;
    private int _pending;

    public BurstEffect(BurstLayer[] layers, IParticleHost host)
    {
        _host = host;
        _layers = layers;
        _ids = new short[layers.Length];
        _cyclesFired = new int[layers.Length];
        for (int i = 0; i < layers.Length; ++i)
        {
            var emitter = layers[i].Emitter;
            emitter.EmissionRate = 0f;
            _ids[i] = host.AddEmitter(in emitter);
        }
    }

    public BurstEffect(BurstEffectDefinition definition, IParticleHost host) : this(definition.Layers, definition.Decals, host)
    {
        Name = definition.Name;
    }

    public BurstEffect(BurstLayer[] layers, DecalLayer[] decals, IParticleHost host) : this(layers, host)
    {
        _decals = decals;
        _decalSlots = new int[_decals.Length];
        for (int i = 0; i < _decals.Length; ++i)
            _decalSlots[i] = host.DecalMask(_decals[i].Mask);
    }

    public string Name { get; } = "";

    public short EmitterId(int layer) => _ids[layer];

    /// <summary>Back to as built: not triggered, no decals (for reuse from a pool; the emitters are reset by their owner).</summary>
    public void Reset()
    {
        _triggered = false;
        _decalPlays = 0;
        _nextDecalPlay = 0;
        _clock = 0f;
        _time = 0f;
        _pending = 0;
        Array.Clear(_cyclesFired);
    }

    /// <summary>Whether it has nothing more to fire and no decals left (its particles may still be alive).</summary>
    public bool HasPlayedOut
    {
        get
        {
            if (_pending > 0)
                return false;
            for (int p = 0; p < _decalPlays; ++p)
                foreach (var decal in _decals)
                    if (_clock - _decalPlayStart[p] < decal.Delay + decal.Lifetime)
                        return false;
            return true;
        }
    }

    public void Trigger(Vector3 position, Vector3 forward, Vector3 velocity)
    {
        _position = position;
        _forward = forward;
        _velocity = velocity;
        _time = 0f;
        _triggered = true;
        if (_decals.Length > 0)
        {
            _decalPlayPosition[_nextDecalPlay] = position;
            _decalPlayStart[_nextDecalPlay] = _clock;
            _nextDecalPlay = (_nextDecalPlay + 1) % MaxDecalPlays;
            _decalPlays = Math.Min(_decalPlays + 1, MaxDecalPlays);
        }
        _pending = _layers.Length;
        Array.Clear(_cyclesFired);
        FireDue();
    }

    public void Update(float deltaTime)
    {
        if (!_triggered)
            return;
        _time += deltaTime;
        _clock += deltaTime;
        if (_pending > 0)
            FireDue();
    }

    /// <summary>Adds this frame's live decals to the list.</summary>
    public void AddDecals(DecalList decals)
    {
        // Newest play first, so if the list fills up the freshest marks are the ones kept.
        for (int p = 0; p < _decalPlays; ++p)
        {
            var play = (_nextDecalPlay - 1 - p + MaxDecalPlays) % MaxDecalPlays;
            for (int i = 0; i < _decals.Length; ++i)
            {
                var decal = _decals[i];
                var age = _clock - _decalPlayStart[play] - decal.Delay;
                if (age < 0f || age >= decal.Lifetime)
                    continue;
                var t = age / decal.Lifetime;
                decals.Add(new Decal(_decalPlayPosition[play] + decal.Offset, decal.Yaw, decal.Size, decal.Depth, _decalSlots[i],
                    decal.Color.Evaluate(t).ToVector4(), decal.Erosion.Evaluate(t), decal.EdgeHardness,
                    decal.EmissionColor * decal.Emission.Evaluate(t), decal.GlowErosion.Evaluate(t), decal.GlowSoftness, decal.MaskDensity));
            }
        }
    }

    private void FireDue()
    {
        for (int i = 0; i < _layers.Length; ++i)
        {
            var layer = _layers[i];
            if (_cyclesFired[i] >= layer.Cycles || layer.Delay + _cyclesFired[i] * layer.Interval > _time)
                continue;
            var aim = layer.Aim switch
            {
                BurstAim.Forward => _forward,
                _ => Vector3.Up,
            };
            // Fire every cycle that has come due (several if the frame was long).
            do
            {
                _host.Burst(_ids[i], layer.Count, _position + layer.Offset, aim, layer.InheritsVelocity ? _velocity : Vector3.Zero);
                ++_cyclesFired[i];
            }
            while (_cyclesFired[i] < layer.Cycles && layer.Delay + _cyclesFired[i] * layer.Interval <= _time);
            if (_cyclesFired[i] >= layer.Cycles)
                --_pending;
        }
    }
}

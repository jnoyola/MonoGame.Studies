using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>The particle system services an effect needs.</summary>
public interface IParticleHost
{
    /// <summary>Registers an emitter and returns its id.</summary>
    short AddEmitter(in ParticleEmitter emitter);

    ref ParticleEmitter Emitter(short id);

    /// <summary>Spawns <paramref name="count"/> particles at once from the emitter, placed and aimed as given.</summary>
    void Burst(short id, int count, Vector3 position, Vector3 direction, Vector3 velocity);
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

/// <summary>Data for a one-shot effect made of timed particle bursts (cf. a Niagara system of burst emitters).</summary>
public sealed class BurstEffectDefinition
{
    public required string Name { get; init; }
    public required BurstLayer[] Layers { get; init; }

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
            return duration;
        }
    }
}

/// <summary>
/// Runtime instance of a set of <see cref="BurstLayer"/>s: registers one emitter per layer and fires
/// each layer's burst at its delay after <see cref="Trigger"/>. Re-triggering restarts the sequence.
/// </summary>
public sealed class BurstEffect
{
    private readonly IParticleHost _host;
    private readonly BurstLayer[] _layers;
    private readonly short[] _ids;
    private readonly int[] _cyclesFired;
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

    public BurstEffect(BurstEffectDefinition definition, IParticleHost host) : this(definition.Layers, host)
    {
        Name = definition.Name;
    }

    public string Name { get; } = "";

    public short EmitterId(int layer) => _ids[layer];

    public void Trigger(Vector3 position, Vector3 forward, Vector3 velocity)
    {
        _position = position;
        _forward = forward;
        _velocity = velocity;
        _time = 0f;
        _pending = _layers.Length;
        Array.Clear(_cyclesFired);
        FireDue();
    }

    public void Update(float deltaTime)
    {
        if (_pending == 0)
            return;
        _time += deltaTime;
        FireDue();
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

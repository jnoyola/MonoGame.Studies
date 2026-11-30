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
public sealed record BurstLayer(ParticleEmitter Emitter, int Count, BurstAim Aim = BurstAim.Up, bool InheritsVelocity = false);

/// <summary>
/// Runtime instance of a set of <see cref="BurstLayer"/>s (cf. a Niagara system of burst emitters):
/// registers one emitter per layer and fires every layer's burst on <see cref="Trigger"/>.
/// </summary>
public sealed class BurstEffect
{
    private readonly IParticleHost _host;
    private readonly BurstLayer[] _layers;
    private readonly short[] _ids;

    public BurstEffect(BurstLayer[] layers, IParticleHost host)
    {
        _host = host;
        _layers = layers;
        _ids = new short[layers.Length];
        for (int i = 0; i < layers.Length; ++i)
        {
            var emitter = layers[i].Emitter;
            emitter.EmissionRate = 0f;
            _ids[i] = host.AddEmitter(in emitter);
        }
    }

    public short EmitterId(int layer) => _ids[layer];

    public void Trigger(Vector3 position, Vector3 forward, Vector3 velocity)
    {
        for (int i = 0; i < _layers.Length; ++i)
        {
            var layer = _layers[i];
            var aim = layer.Aim == BurstAim.Forward ? forward : Vector3.Up;
            _host.Burst(_ids[i], layer.Count, position, aim, layer.InheritsVelocity ? velocity : Vector3.Zero);
        }
    }
}

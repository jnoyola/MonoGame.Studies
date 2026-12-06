using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

public partial class Game
{
    // Enough for every per-emitter path, including the sorts that only run with two or more particles.
    private const int PrewarmParticlesPerEmitter = 4;

    /// <summary>
    /// Runs every registered emitter through spawn, simulation and drawing once at load, then restores
    /// the particle state. First use otherwise costs a hitch the first time an effect fires (measured
    /// 14.5 ms in Debug: JIT of the particle paths, one-time type initialization, and GPU setup for the
    /// first instanced draw of each shader permutation). Simulation is unaffected: the RNG, emitters
    /// and particle pool are put back exactly as they were.
    /// </summary>
    private void PrewarmParticles()
    {
        var emitters = (ParticleEmitter[])_particleEmitters.Clone();
        var rng = _rng;
        var simulationTime = _simulationTime;
        _rng = new Random(0);

        for (short id = 0; id < _nextEmitterId; ++id)
        {
            if (!_particleEmitters[id].IsActive)
                continue;
            for (int i = 0; i < PrewarmParticlesPerEmitter; ++i)
                SpawnBillboardParticle(in _particleEmitters[id], id);
        }
        UpdateParticles(1f / 60f);

        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, Background, 1f, 0);
        DrawParticles();

        _activeParticleCount = 0;
        Array.Copy(emitters, _particleEmitters, emitters.Length);
        _rng = rng;
        _simulationTime = simulationTime;
    }
}

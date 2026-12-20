using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study2.Game.Particles;

namespace Study2.Game;

public partial class Game
{
    // Enough for every per-emitter path, including the sorts that only run with two or more particles.
    private const int PrewarmParticlesPerEmitter = 4;

    /// <summary>
    /// Draws the whole scene at load, once with a few particles from every registered emitter (every
    /// particle permutation, the distortion pass and its composite) and once without (the plain
    /// composite), then restores the particle state. First use otherwise costs a hitch on the first
    /// frame and the first time each effect fires: JIT of the draw and particle paths, one-time type
    /// initialization, and GPU setup for the first draw of each shader permutation (cf. Unity's
    /// ShaderVariantCollection.WarmUp, Unreal's PSO precaching). Simulation is unaffected: the RNG,
    /// emitters and particle pool are put back exactly as they were. Runs on the render thread before the
    /// game thread starts; the last frame, empty, is the one drawn until the game thread's first is ready.
    /// </summary>
    private void Prewarm()
    {
        var emitters = (ParticleEmitter[])_particleEmitters.Clone();
        var simulationTime = _simulationTime;
        RebuildLiveLists(everything: true);   // every pooled instance: their first draws would otherwise set up state mid-game

        for (short id = 0; id < _nextEmitterId; ++id)
        {
            ref var emitter = ref _particleEmitters[id];
            if (!emitter.IsActive)
                continue;
            if (emitter.Ribbon is { } ribbon)
            {
                // A short strip, so the ribbon build and draw paths run too.
                var strip = BeginStrip(id, ribbon);
                for (int i = 0; i < PrewarmParticlesPerEmitter; ++i)
                    LayRibbonPoint(strip, in emitter, id, emitter.Position + Vector3.Right * (i * ribbon.PointSpacing), 0f, ribbon.PointSpacing);
                continue;
            }
            for (int i = 0; i < PrewarmParticlesPerEmitter; ++i)
                SpawnBillboardParticle(in emitter, id);
        }
        UpdateParticles(1f / 60f);

        UpdateCamera();
        PrewarmFrame();
        Deferred = true;   // and the deferred path's shaders and targets
        PrewarmFrame();
        Deferred = false;

        _activeParticleCount = 0;
        for (int strip = 0; strip < _ribbonStripsReserved; ++strip)
        {
            _stripCount[strip] = 0;
            _stripAttached[strip] = false;
        }
        for (short id = 0; id < _nextEmitterId; ++id)
        {
            _emitterActiveStrip[id] = -1;
            _emitterNextStrip[id] = 0;
        }
        PrewarmFrame();
        Array.Copy(emitters, _particleEmitters, emitters.Length);
        for (short id = 0; id < _nextEmitterId; ++id)
            _emitterRandom[id] = EmitterRandom(id);   // as registered: prewarming draws nothing for real
        _simulationTime = simulationTime;
        RebuildLiveLists();
    }

    /// <summary>Prepares a frame and draws it at once, as the two threads would a frame apart.</summary>
    private void PrewarmFrame()
    {
        var pp = GraphicsDevice.PresentationParameters;
        PrepareFrame(pp.BackBufferWidth, pp.BackBufferHeight);
        (_drawPacket, _preparePacket) = (_preparePacket, _drawPacket);
        DrawScene();
    }
}

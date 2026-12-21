using Microsoft.Xna.Framework;
using Study2.Game.Effects;
using Study2.Game.Threading;

namespace Study2.Game.Particles;

/// <summary>
/// Emits and steps the billboard particles (<see cref="ParticleStore"/>). The live emitters spawn along the
/// path they moved this frame (ribbon emitters hand over to <see cref="RibbonSystem"/>); then every particle
/// steps in parallel on the workers (each job slice touches only its own particles, so the result is the
/// same on any number of threads) and the dead are removed on the calling thread. Parallel loops over
/// particle arrays are how engines run CPU particles (Unity's particle system jobs,
/// IJobParticleSystemParallelFor; Niagara's CPU emitters on the task graph). No per-frame allocation.
/// </summary>
public sealed class ParticleSimulationSystem
{
    /// <summary>Particles per job slice: large enough that scheduling is a small part of the work.</summary>
    public const int ParticlesPerJob = 2048;

    private readonly ParticleStore _particles;
    private readonly EffectStore _effects;
    private readonly RibbonSystem _ribbons;
    private readonly ParallelWorkers _workers;
    private readonly StepJob _stepJob;

    public ParticleSimulationSystem(ParticleStore particles, EffectStore effects, RibbonSystem ribbons, ParallelWorkers workers)
    {
        _particles = particles;
        _effects = effects;
        _ribbons = ribbons;
        _workers = workers;
        _stepJob = new StepJob(particles);
    }

    /// <summary>Moves the live emitters and spawns what they emit this frame.</summary>
    public void UpdateEmitters(float deltaTime)
    {
        var emitters = _particles.Emitters;
        var live = _effects.LiveEmitters;
        for (int k = 0; k < _effects.LiveEmitterCount; ++k)
        {
            var emitterIndex = live[k];
            ref var emitter = ref emitters[emitterIndex];
            if (!emitter.IsActive)
                continue;

            if (!emitter.IsPositionDriven)
                emitter.Position += emitter.Velocity * deltaTime;

            var restarted = emitter.Restarted;
            emitter.Restarted = false;
            if (emitter.Ribbon is not null)
            {
                _ribbons.UpdateEmitter(ref emitter, emitterIndex, deltaTime, restarted);   // laid by distance, not rate
                continue;
            }

            var from = emitter.HasLastPosition ? emitter.LastPosition : emitter.Position;
            var to = emitter.Position;
            emitter.AccumulatedEmissionTime += deltaTime;
            while (emitter.AccumulatedEmissionTime >= emitter.EmissionFrequency)
            {
                // Time between this spawn and the end of the frame. Spread spawns along the path
                // travelled this frame so fast emitters leave a continuous trail instead of clumps.
                var remaining = emitter.AccumulatedEmissionTime - emitter.EmissionFrequency;
                var f = deltaTime > 0 ? Math.Clamp(1f - remaining / deltaTime, 0f, 1f) : 1f;
                Spawn(in emitter, emitterIndex, Vector3.Lerp(from, to, f), deltaTime - remaining);
                emitter.AccumulatedEmissionTime -= emitter.EmissionFrequency;
            }
            emitter.LastPosition = emitter.Position;
            emitter.HasLastPosition = true;
        }
    }

    /// <summary>Spawns <paramref name="count"/> particles at once from the emitter, placed and aimed as given.</summary>
    public void Burst(short emitterIndex, int count, Vector3 position, Vector3 direction, Vector3 velocity)
    {
        ref var emitter = ref _particles.Emitters[emitterIndex];
        if (emitter.Ribbon is not null)
            throw new NotSupportedException("Ribbon emitters are fed by moving them while they emit, or laid whole with BurstStrip.");
        emitter.Position = position;
        emitter.Direction = direction;
        emitter.Velocity = velocity;
        for (int i = 0; i < count; ++i)
            Spawn(in emitter, emitterIndex);
    }

    public void Spawn(in ParticleEmitter emitter, short emitterId)
        => Spawn(in emitter, emitterId, emitter.Position, 0f);

    /// <param name="spawnPosition">Where the particle is born.</param>
    /// <param name="elapsedBeforeSpawn">
    /// Time within the current frame that had already passed when the particle was born. The
    /// particle starts at Age = -elapsedBeforeSpawn, so the upcoming step only simulates the part of the
    /// frame it actually existed for.
    /// </param>
    public void Spawn(in ParticleEmitter emitter, short emitterId, Vector3 spawnPosition, float elapsedBeforeSpawn)
    {
        var particles = _particles;
        if (particles.ActiveCount >= particles.Particles.Length)
            return;
        particles.Particles[particles.ActiveCount] = CreateParticle(in emitter, emitterId, spawnPosition, elapsedBeforeSpawn, ref particles.EmitterRandom[emitterId]);
        ++particles.ActiveCount;
    }

    /// <summary>
    /// Steps every particle in parallel, then removes the dead here, each replaced by the last particle: the
    /// pool ends in the same order as removing them one by one while stepping.
    /// </summary>
    public void Step(float deltaTime)
    {
        var particles = _particles;
        particles.SimulationTime += deltaTime;
        var count = particles.ActiveCount;
        _stepJob.DeltaTime = deltaTime;
        _stepJob.Run(_workers, count);
        var pool = particles.Particles;
        var alive = particles.Alive;
        for (int i = 0; i < count;)
        {
            if (alive[i])
            {
                ++i;
                continue;
            }
            --count;
            pool[i] = pool[count];
            alive[i] = alive[count];
        }
        particles.ActiveCount = count;
    }

    /// <summary>A new particle from the emitter's spawn settings, drawing its randomness from <paramref name="rng"/>.</summary>
    public static Particle CreateParticle(in ParticleEmitter emitter, short emitterId, Vector3 spawnPosition, float elapsedBeforeSpawn, ref XorShiftRandom rng)
    {
        // Construct direction from emitter direction and spread.
        // Rotate Vector3.Forward by theta yaw and then phi roll.
        var theta = (rng.NextSingle() - 0.5f) * emitter.Spread;
        if (emitter.EmitFromConeEdge)
            theta = 0.5f * emitter.Spread;
        var phi = rng.NextSingle() * MathHelper.TwoPi;
        var cosTheta = MathF.Cos(theta);
        var sinTheta = MathF.Sin(theta);
        var cosPhi = MathF.Cos(phi);
        var sinPhi = MathF.Sin(phi);
        var direction = Vector3.TransformNormal(
            new Vector3(
                -sinTheta * sinPhi,
                -sinTheta * cosPhi,
                -cosTheta
            ),
            emitter.World
        );

        var speedRandomFactor = emitter.SpeedRandomness * (rng.NextSingle() - 0.5f);
        var inheritedVelocity = emitter.Velocity * emitter.VelocityInheritanceFactor;
        var rotationRandomFactor = emitter.RotationRandomness * (rng.NextSingle() - 0.5f);
        var rotationSpeedRandomFactor = emitter.RotationSpeedRandomness * (rng.NextSingle() - 0.5f);
        var sizeRandomFactor = emitter.SizeRandomness * (rng.NextSingle() - 0.5f);
        var colorStart = emitter.Color.Evaluate(0);
        var colorRandomFactorR = (short)rng.Next(-emitter.ColorRandomness.R, emitter.ColorRandomness.R);
        var colorRandomFactorG = (short)rng.Next(-emitter.ColorRandomness.G, emitter.ColorRandomness.G);
        var colorRandomFactorB = (short)rng.Next(-emitter.ColorRandomness.B, emitter.ColorRandomness.B);
        var colorRandomFactorA = (short)rng.Next(-emitter.ColorRandomness.A, emitter.ColorRandomness.A);
        var lifetimeRandomFactor = emitter.LifetimeRandomness * (rng.NextSingle() - 0.5f);
        var speed = emitter.Speed.Evaluate(0) + speedRandomFactor;
        // Only draw from the RNG when used, so other emitters keep their exact random sequence.
        var sizeScale = emitter.SizeScaleRandomness > 0f ? 1f + emitter.SizeScaleRandomness * (rng.NextSingle() - 0.5f) : 1f;

        var shapeOffset = direction;
        if (emitter.ShapeRing)
        {
            // On the ring at the emission azimuth, so placement and aim are independent (and a
            // zero-spread emitter still fills the ring). The sign keeps a tilted direction leaning
            // away from the centre.
            var outward = MathF.Sign(sinTheta) >= 0 ? 1f : -1f;
            shapeOffset = Vector3.Normalize(Vector3.TransformNormal(new Vector3(-sinPhi * outward, -cosPhi * outward, 0f), emitter.World));
        }

        return new Particle
        {
            EmitterId = emitterId,
            Position = spawnPosition + shapeOffset * emitter.ShapeRadius,
            Direction = direction,
            Speed = speed,
            SpeedRandomFactor = speedRandomFactor,
            InheritedVelocity = inheritedVelocity,
            Rotation = emitter.Rotation + rotationRandomFactor,
            RotationSpeed = emitter.RotationSpeed + rotationSpeedRandomFactor,
            Size = emitter.Size.Evaluate(0) * sizeScale + sizeRandomFactor,
            SizeRandomFactor = sizeRandomFactor,
            SizeScale = sizeScale,
            Color = new Color(
                colorStart.R + colorRandomFactorR,
                colorStart.G + colorRandomFactorG,
                colorStart.B + colorRandomFactorB,
                colorStart.A + colorRandomFactorA
            ),
            ColorRandomFactorR = colorRandomFactorR,
            ColorRandomFactorG = colorRandomFactorG,
            ColorRandomFactorB = colorRandomFactorB,
            ColorRandomFactorA = colorRandomFactorA,
            Lifetime = emitter.Lifetime + lifetimeRandomFactor,
            // Interpolated spawning: born part-way through this frame, so the upcoming update only
            // simulates the remainder (a partial first step; cf. Niagara "Interpolated Spawning").
            Age = -elapsedBeforeSpawn,
            Seed = rng.NextSingle() * 100f,
            Orientation = direction,
        };
    }

    /// <summary>Ages a particle by one step and, while it lives, moves it and evaluates its curves.</summary>
    /// <returns>False once the particle has outlived its lifetime.</returns>
    public static bool StepParticle(ParticleStore particles, ref Particle particle, float deltaTime)
    {
        particle.Age += deltaTime;
        if (particle.Age >= particle.Lifetime)
            return false;
        // Particles born mid-frame only existed for part of it (Age < deltaTime after the add).
        var stepTime = MathF.Max(0f, MathF.Min(deltaTime, particle.Age));
        ref var emitter = ref particles.Emitters[particle.EmitterId];
        var normalizedAge = particle.Age / particle.Lifetime;

        if (!particle.Resting)
            IntegrateParticle(ref particle, in emitter, normalizedAge, stepTime, particles.SimulationTime);

        particle.Size = emitter.Size.Evaluate(normalizedAge) * particle.SizeScale + particle.SizeRandomFactor;
        var color = emitter.Color.Evaluate(normalizedAge);
        particle.Color = new Color(
            color.R + particle.ColorRandomFactorR,
            color.G + particle.ColorRandomFactorG,
            color.B + particle.ColorRandomFactorB,
            color.A + particle.ColorRandomFactorA
        );

        particle.DistanceSquared = (particle.Position - particles.ViewPosition).LengthSquared();
        return true;
    }

    private static void IntegrateParticle(ref Particle particle, in ParticleEmitter emitter, float normalizedAge, float stepTime, float simulationTime)
    {
        particle.Speed = emitter.Speed.Evaluate(normalizedAge) + particle.SpeedRandomFactor;
        if (emitter.Drag > 0f)
            particle.InheritedVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        if (emitter.TurbulenceStrength > 0f)
        {
            var samplePoint = particle.Position * emitter.TurbulenceFrequency
                            + new Vector3(0f, emitter.TurbulenceScrollSpeed * emitter.TurbulenceFrequency * simulationTime, 0f);
            particle.TurbulenceVelocity += Noise.Field(samplePoint) * (emitter.TurbulenceStrength * stepTime);
            if (emitter.Drag > 0f)
                particle.TurbulenceVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        }
        var velocity = particle.Bounced
            ? particle.BounceVelocity + particle.TurbulenceVelocity
            : particle.Direction * particle.Speed + particle.InheritedVelocity + particle.TurbulenceVelocity;
        if (emitter.RadialPull != 0f)
        {
            // Proportional to the offset from the emitter axis, so it fades to nothing on the axis.
            var axis = emitter.Direction;
            var offset = particle.Position - emitter.Position;
            velocity += (offset - Vector3.Dot(offset, axis) * axis) * emitter.RadialPull;
        }
        if (emitter.WorldAcceleration != Vector3.Zero)
        {
            velocity += emitter.WorldAcceleration * (particle.Bounced ? particle.Age - particle.BounceAge : particle.Age);
            Vector3.Normalize(ref velocity, out particle.Orientation);
            if (emitter.AlignmentBias > 0f)
                particle.Orientation = Vector3.Normalize(Vector3.Lerp(particle.Orientation, emitter.Direction, emitter.AlignmentBias));
        }

        particle.Position += velocity * stepTime;
        particle.Rotation += particle.RotationSpeed * stepTime;

        if (emitter.GroundCollision && velocity.Y < 0f)
        {
            var rest = emitter.GroundHeight + particle.Size.Y * 0.35f;
            if (particle.Position.Y < rest)
            {
                particle.Position.Y = rest;
                var rebound = -velocity.Y * emitter.Bounce;
                if (rebound > ParticleEmitter.BounceRestSpeed)
                {
                    // Restart ballistic flight from the contact: reflected, dampened velocity, with
                    // gravity counted from this moment.
                    var keep = 1f - emitter.BounceDampen;
                    particle.BounceVelocity = new Vector3(velocity.X * keep, rebound, velocity.Z * keep);
                    particle.BounceAge = particle.Age;
                    particle.Bounced = true;
                    particle.RotationSpeed *= keep;
                }
                else
                {
                    particle.Resting = true;
                    particle.Age += emitter.CollisionLifetimeLoss * particle.Lifetime;
                }
            }
        }
    }

    /// <summary>Ages, moves and evaluates every particle; marks which survive.</summary>
    private sealed class StepJob(ParticleStore particles) : SlicedJob(ParticlesPerJob)
    {
        public float DeltaTime { get; set; }

        protected override void Run(int start, int end)
        {
            var pool = particles.Particles;
            var alive = particles.Alive;
            var deltaTime = DeltaTime;
            for (int i = start; i < end; ++i)
                alive[i] = StepParticle(particles, ref pool[i], deltaTime);
        }
    }
}

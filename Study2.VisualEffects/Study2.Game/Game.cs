using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study2.Game.Effects;
using Study2.Game.Particles;
using Study2.Game.Spells;
using Study2.Game.Vfx;

namespace Study2.Game;

public partial class Game : Microsoft.Xna.Framework.Game, IParticleHost
{
    // The overview camera looks along +Z, so screen-left is +X. The fireball flies in along its
    // diagonal lane and lands left of centre; the campfire sits right of centre.
    private static readonly Vector3 FlightPath = new(-17, 0, 17);           // start to target, diagonal across the view
    private static readonly Vector3 FireballTarget = new(4f, 1f, 0f);
    private static readonly Vector3 FireballStart = FireballTarget - FlightPath;
    private static readonly Vector3 CampfirePosition = new(-4f, 0f, 0f);
    // Close enough that the two effects fill the view; the fireball's start is off-screen and it flies in.
    private static readonly Vector3 OverviewPosition = new(0, 7, -17);
    private static readonly Vector3 OverviewTarget = new(0, 1.5f, 0);

    private static readonly Color Background = Color.SlateGray;

    private const float NearPlane = 0.1f;
    private const float FarPlane = 500f;
    private static readonly float FieldOfView = MathHelper.ToRadians(45);

    Random _rng = new Random(1234);
    private KeyboardState _prevKeyboardState;

    private Vector3 _cameraPosition;
    private Matrix _cameraView;
    private Matrix _cameraProjection;

    private Grid _grid;
    private QuadMesh _quad;

    private ParticleEmitter[] _particleEmitters;

    private Particle[] _particles;
    private ParticleVertex[] _particleVertices;
    private float[] _particleSortKeys = new float[100000];
    /// <summary>Emitter slots, allocated up front (registration happens at load, never per frame).</summary>
    private const int MaxEmitters = 256;
    private readonly short[] _emitterDrawOrder = new short[MaxEmitters];
    // Effect instances: the emitters an effect registers together (BeginInstance), each placed back to
    // front by its particles' bounds. Instance 0 is the campfire's.
    private readonly int[] _emitterInstance = new int[MaxEmitters];
    private int _instanceCount = 1;
    private int _currentInstance;
    private readonly Vector3[] _instanceMin = new Vector3[MaxEmitters];
    private readonly Vector3[] _instanceMax = new Vector3[MaxEmitters];
    private readonly float[] _instanceDistance = new float[MaxEmitters];
    private int _activeParticleCount;
    /// <summary>Live particles, for the HUD.</summary>
    public int ParticleCount => _activeParticleCount;
    private Effect? _particleEffect;
    private VertexBuffer? _particleVertexBuffer;
    private VertexBufferBinding[]? _particleVertexBuffers;

    private readonly BillboardFlameComponent2 _campfire;
    private readonly ProjectileEffect _fireball;
    private short _nextEmitterId = 2;  // 0-1 are the campfire's embers and smoke
    private Model? _campfireLogs;

    private float _launchInterval = 3f;
    private const float FirstLaunchDelay = 1f;
    private float _launchTimer;
    private float _simulationTime;      // scrolls particle noise fields

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width,
            PreferredBackBufferHeight = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height,
            PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8, // stencil for single-layer particles
            SynchronizeWithVerticalRetrace = false,  // Disable vsync because it can force FPS to be limited on some systems.
            IsFullScreen = false,
        };
        IsFixedTimeStep = false;
        IsMouseVisible = true;
        Content.RootDirectory = "Content";

        _grid = new Grid(100);
        _quad = new QuadMesh();

        _particleEmitters = new ParticleEmitter[MaxEmitters];
        _particles = new Particle[100000];
        _particleVertices = new ParticleVertex[100000];
        _activeParticleCount = 0;

        // The campfire's flame is the mask-driven flame shader, like the fireball's head. The packed
        // mask is the original grayscale mask inverted into R (G = B = 0), and HeatTurbulence 1 with no
        // warp gives exactly the original banding.
        _campfire = new BillboardFlameComponent2(_quad)
        {
            MaskAsset = "Masks/campfire_mask",
            Position = CampfirePosition + new Vector3(0, 0.15f, 0),
            Scale = new Vector2(1.75f, 2.5f),
            BillboardMode = FlameBillboardMode.ViewAligned,
            HeatTurbulence = 1f,
        };
        // Embers.
        _particleEmitters[0] = new ParticleEmitter
        {
            Position = CampfirePosition + new Vector3(0, 0.75f, 0),
            Direction = Vector3.Up,
            Spread = 0.7f,
            Speed = new FloatCurve(3, 2),
            SpeedRandomness = 1,
            Size = new Vector2Curve(new Vector2(0.4f, 0.2f), new Vector2(0.1f, 0.05f)),
            SizeRandomness = new Vector2(0.05f, 0.05f),
            Color = new ColorCurve(new Color(255, 80, 60, 200)),
            ColorRandomness = new Color(10, 5, 5, 0),
            EdgeHardness = 0.75f,
            Lifetime = 1f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 2,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
        // Smoke.
        _particleEmitters[1] = new ParticleEmitter
        {
            Position = CampfirePosition + new Vector3(0, 2.5f, 0),
            Direction = Vector3.Up,
            Spread = 0.5f,
            Speed = 0.5f,
            SpeedRandomness = 0.1f,
            RotationSpeedRandomness = 1f,
            WorldAcceleration = new Vector3(-0.2f, 0.05f, 0),
            Size = new Vector2Curve(new Vector2(2, 0.25f), new Vector2(8, 6)),
            SizeRandomness = new Vector2(0.5f, 0.25f),
            Color = new ColorCurve(
                new Color(35, 40, 40, 0),
                new ColorCurve.Key(0.2f, new Color(35, 40, 40, 30)),
                new ColorCurve.Key(0.5f, new Color(35, 40, 40, 60)),
                new Color(35, 40, 40, 0)
            ),
            ColorRandomness = new Color(2, 2, 2, 0),
            EdgeHardness = 0.4f,
            Lifetime = 8,
            LifetimeRandomness = 1,
            EmissionRate = 1,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        };
        // Spell effects are data (Spells/SpellDefinitions.cs); each instance registers its emitters here.
        BeginInstance();
        _fireball = new ProjectileEffect(SpellDefinitions.Fireball(), this, _quad);
        _launchTimer = _launchInterval - FirstLaunchDelay;

        UpdateCamera();
    }

    protected override void LoadContent()
    {
        _cameraProjection = Matrix.CreatePerspectiveFieldOfView(
            FieldOfView,
            GraphicsDevice.Viewport.AspectRatio,
            NearPlane,
            FarPlane
        );

        _grid.Initialize(GraphicsDevice);
        _quad.Initialize(GraphicsDevice);

        _particleEffect = Content.Load<Effect>("Effects/Particle");
        _particleVertexBuffer = new VertexBuffer(
            GraphicsDevice,
            typeof(ParticleVertex),
            _particles.Length,
            BufferUsage.WriteOnly
        );
        _particleVertexBuffers =
        [
            new VertexBufferBinding(),
            new VertexBufferBinding(_particleVertexBuffer, 0, 1)
        ];

        var fireEffect2 = new FireEffect2(Content);
        _campfire.Initialize(Content, fireEffect2);
        _fireball.Initialize(Content, fireEffect2);
        _campfireLogs = Content.Load<Model>("Models/campfire_logs");
        for (int meshIndex = 0; meshIndex < _campfireLogs.Meshes.Count; ++meshIndex)
        {
            var mesh = _campfireLogs.Meshes[meshIndex];
            for (int effectIndex = 0; effectIndex < mesh.Effects.Count; ++effectIndex)
            {
                // A fixed light of their own: the scene has no lighting yet (it arrives in stage 2.2).
                var effect = (BasicEffect)mesh.Effects[effectIndex];
                effect.LightingEnabled = true;
                effect.AmbientLightColor = new Vector3(0.6f, 0.6f, 0.6f);
                effect.DirectionalLight0.Enabled = true;
                effect.DirectionalLight0.Direction = new Vector3(-1, -3, 2);
                effect.DirectionalLight0.DiffuseColor = new Vector3(0.3f, 0.3f, 0.3f);
            }
        }

        PrewarmParticles();
    }

    protected override void UnloadContent()
    {
        _grid.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))
            Exit();
        if (keyboardState.IsKeyDown(Keys.C) && !_prevKeyboardState.IsKeyDown(Keys.C))
            NextCamera();
        _prevKeyboardState = keyboardState;

        var deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

        _launchTimer += deltaTime;
        if (_launchTimer >= _launchInterval)
        {
            _fireball.Launch(FireballStart, FireballTarget);
            _launchTimer -= _launchInterval;
        }
        _fireball.Update(deltaTime);

        UpdateParticleEmitters(deltaTime);
        UpdateParticles(deltaTime);
        _campfire.Update(deltaTime);
        UpdateCamera();

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, Background, 1f, 0);
        GraphicsDevice.BlendState = BlendState.Opaque;

        // A reference overlay on the ground, not scene geometry: it doesn't write depth.
        GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
        _grid.Draw(_cameraView, _cameraProjection);

        // Opaque scene geometry before any translucent particles (every engine's opaque-then-transparent
        // order): particles depth-test but don't write depth, so opaque drawn after them would paint
        // over particles in front of it.
        DrawLogs();
        DrawParticles();
        DrawFire();

        base.Draw(gameTime);
    }

    private void UpdateParticleEmitters(float deltaTime)
    {
        for (short emitterIndex = 0; emitterIndex < _nextEmitterId; ++emitterIndex)
        {
            ref var emitter = ref _particleEmitters[emitterIndex];
            if (!emitter.IsActive)
                continue;

            if (!emitter.IsPositionDriven)
                emitter.Position += emitter.Velocity * deltaTime;

            var from = emitter.HasLastPosition ? emitter.LastPosition : emitter.Position;
            var to = emitter.Position;
            emitter.AccumulatedEmissionTime += deltaTime;
            while (emitter.AccumulatedEmissionTime >= emitter.EmissionFrequency)
            {
                // Time between this spawn and the end of the frame. Spread spawns along the path
                // travelled this frame so fast emitters leave a continuous trail instead of clumps.
                var remaining = emitter.AccumulatedEmissionTime - emitter.EmissionFrequency;
                var f = deltaTime > 0 ? Math.Clamp(1f - remaining / deltaTime, 0f, 1f) : 1f;
                SpawnBillboardParticle(in emitter, emitterIndex, Vector3.Lerp(from, to, f), deltaTime - remaining);
                emitter.AccumulatedEmissionTime -= emitter.EmissionFrequency;
            }
            emitter.LastPosition = emitter.Position;
            emitter.HasLastPosition = true;
        }
    }

    private void SpawnBillboardParticle(in ParticleEmitter emitter, short emitterId)
        => SpawnBillboardParticle(in emitter, emitterId, emitter.Position, 0f);

    /// <param name="spawnPosition">Where the particle is born.</param>
    /// <param name="elapsedBeforeSpawn">
    /// Time within the current frame that had already passed when the particle was born. The
    /// particle starts at Age = -elapsedBeforeSpawn, so the upcoming UpdateParticles call only
    /// simulates the part of the frame it actually existed for.
    /// </param>
    private void SpawnBillboardParticle(in ParticleEmitter emitter, short emitterId, Vector3 spawnPosition, float elapsedBeforeSpawn)
    {
        if (_activeParticleCount >= _particles.Length)
        {
            return;
        }

        // Construct direction from emitter direction and spread.
        // Rotate Vector3.Forward by theta yaw and then phi roll.
        var theta = (_rng.NextSingle() - 0.5f) * emitter.Spread;
        var phi = _rng.NextSingle() * MathHelper.TwoPi;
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

        var speedRandomFactor = emitter.SpeedRandomness * (_rng.NextSingle() - 0.5f);
        var inheritedVelocity = emitter.Velocity * emitter.VelocityInheritanceFactor;
        var rotationRandomFactor = emitter.RotationRandomness * (_rng.NextSingle() - 0.5f);
        var rotationSpeedRandomFactor = emitter.RotationSpeedRandomness * (_rng.NextSingle() - 0.5f);
        var sizeRandomFactor = emitter.SizeRandomness * (_rng.NextSingle() - 0.5f);
        var colorStart = emitter.Color.Evaluate(0);
        var colorRandomFactorR = (short)_rng.Next(-emitter.ColorRandomness.R, emitter.ColorRandomness.R);
        var colorRandomFactorG = (short)_rng.Next(-emitter.ColorRandomness.G, emitter.ColorRandomness.G);
        var colorRandomFactorB = (short)_rng.Next(-emitter.ColorRandomness.B, emitter.ColorRandomness.B);
        var colorRandomFactorA = (short)_rng.Next(-emitter.ColorRandomness.A, emitter.ColorRandomness.A);
        var lifetimeRandomFactor = emitter.LifetimeRandomness * (_rng.NextSingle() - 0.5f);
        var speed = emitter.Speed.Evaluate(0) + speedRandomFactor;

        _particles[_activeParticleCount] = new Particle
        {
            EmitterId = emitterId,
            Position = spawnPosition,
            Direction = direction,
            Speed = speed,
            SpeedRandomFactor = speedRandomFactor,
            InheritedVelocity = inheritedVelocity,
            Rotation = emitter.Rotation + rotationRandomFactor,
            RotationSpeed = emitter.RotationSpeed + rotationSpeedRandomFactor,
            Size = emitter.Size.Evaluate(0) + sizeRandomFactor,
            SizeRandomFactor = sizeRandomFactor,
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
            Seed = _rng.NextSingle() * 100f,
            Orientation = direction,
        };
        ++_activeParticleCount;
    }

    private void UpdateParticles(float deltaTime)
    {
        _simulationTime += deltaTime;
        for (int particleIndex = 0; particleIndex < _activeParticleCount; ++particleIndex)
        {
            ref var particle = ref _particles[particleIndex];
            particle.Age += deltaTime;
            // Particles born mid-frame only existed for part of it (Age < deltaTime after the add).
            var stepTime = MathF.Max(0f, MathF.Min(deltaTime, particle.Age));

            if (particle.Age < particle.Lifetime)
            {
                ref var emitter = ref _particleEmitters[particle.EmitterId];
                var normalizedAge = particle.Age / particle.Lifetime;

                IntegrateParticle(ref particle, in emitter, normalizedAge, stepTime);

                particle.Size = emitter.Size.Evaluate(normalizedAge) + particle.SizeRandomFactor;
                var color = emitter.Color.Evaluate(normalizedAge);
                particle.Color = new Color(
                    color.R + particle.ColorRandomFactorR,
                    color.G + particle.ColorRandomFactorG,
                    color.B + particle.ColorRandomFactorB,
                    color.A + particle.ColorRandomFactorA
                );

                particle.DistanceSquared = (particle.Position - _cameraPosition).LengthSquared();
            }
            else
            {
                // Remove the particle by swapping it with the last active particle and reducing the count.
                --_activeParticleCount;
                _particles[particleIndex] = _particles[_activeParticleCount];
                // Stay on the same index to check the swapped particle.
                --particleIndex;
            }
        }
    }

    private void IntegrateParticle(ref Particle particle, in ParticleEmitter emitter, float normalizedAge, float stepTime)
    {
        particle.Speed = emitter.Speed.Evaluate(normalizedAge) + particle.SpeedRandomFactor;
        if (emitter.Drag > 0f)
            particle.InheritedVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        if (emitter.TurbulenceStrength > 0f)
        {
            var samplePoint = particle.Position * emitter.TurbulenceFrequency
                            + new Vector3(0f, emitter.TurbulenceScrollSpeed * emitter.TurbulenceFrequency * _simulationTime, 0f);
            particle.TurbulenceVelocity += Noise.Field(samplePoint) * (emitter.TurbulenceStrength * stepTime);
            if (emitter.Drag > 0f)
                particle.TurbulenceVelocity *= MathF.Exp(-emitter.Drag * stepTime);
        }
        var velocity = particle.Direction * particle.Speed + particle.InheritedVelocity + particle.TurbulenceVelocity;
        if (emitter.WorldAcceleration != Vector3.Zero)
        {
            velocity += emitter.WorldAcceleration * particle.Age;
            Vector3.Normalize(ref velocity, out particle.Orientation);
        }

        particle.Position += velocity * stepTime;
        particle.Rotation += particle.RotationSpeed * stepTime;
    }

    private readonly EffectTechnique?[] _particleTechniques = new EffectTechnique?[4];
    private static readonly string[] ParticleTechniqueNames =
        ["CameraFacing", "CameraFacingAxisLocked", "ViewAligned", "ViewAlignedAxisLocked"];

    /// <summary>The particle technique for an orientation mode.</summary>
    private EffectTechnique ParticleTechnique(ParticleOrientationMode mode)
    {
        var index = (int)mode < ParticleTechniqueNames.Length ? (int)mode : 0;
        return _particleTechniques[index] ??= _particleEffect!.Techniques["ParticleEffect_" + ParticleTechniqueNames[index]];
    }

    private void DrawParticles()
    {
        if (_particleEffect == null || _particleVertexBuffer == null || _particleVertexBuffers == null || _activeParticleCount == 0)
        {
            return;
        }

        GraphicsDevice.BlendState = BlendState.AlphaBlend;
        // Translucent particles test depth but don't write it (Unity particle shaders' ZTest on / ZWrite
        // off, Unreal translucency), so opaque geometry in front hides them.
        GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;

        _particleEffect.Parameters["CameraPosition"].SetValue(_cameraPosition);
        _particleEffect.Parameters["CameraForward"].SetValue(_cameraView.Forward);
        _particleEffect.Parameters["ViewProj"].SetValue(_cameraView * _cameraProjection);

        Array.Sort(_particles, 0, _activeParticleCount);

        // Emitter draw order: effects back to front, and within an effect by SortOrder (see DrawsBefore).
        // Insertion sort over the registered emitters (a few dozen), no allocations.
        UpdateInstanceDistances();
        for (short i = 0; i < _emitterDrawOrder.Length; ++i)
            _emitterDrawOrder[i] = i;
        for (int i = 1; i < _nextEmitterId; ++i)
        {
            var current = _emitterDrawOrder[i];
            int j = i - 1;
            while (j >= 0 && DrawsBefore(current, _emitterDrawOrder[j]))
            {
                _emitterDrawOrder[j + 1] = _emitterDrawOrder[j];
                --j;
            }
            _emitterDrawOrder[j + 1] = current;
        }

        // TODO: batch particles by billboard mode and render them in shared batches instead of one draw call per emitter.
        for (int orderIndex = 0; orderIndex < _emitterDrawOrder.Length; ++orderIndex)
        {
            var emitterIndex = _emitterDrawOrder[orderIndex];
            ref var emitter = ref _particleEmitters[emitterIndex];
            if (!emitter.IsActive)
                continue;

            int emitterParticleCount = 0;
            for (int particleIndex = 0; particleIndex < _activeParticleCount; ++particleIndex)
            {
                if (_particles[particleIndex].EmitterId != emitterIndex)
                    continue;

                ref var particle = ref _particles[particleIndex];
                _particleVertices[emitterParticleCount] = new ParticleVertex
                {
                    Position = particle.Position,
                    Orientation = particle.Orientation,
                    Rotation = particle.Rotation,
                    Size = particle.Size,
                    Color = particle.Color,
                    EdgeHardness = emitter.EdgeHardness,
                    Erosion = new Vector4(
                        emitter.Erosion.Evaluate(MathF.Min(particle.Age / particle.Lifetime, 1f)),
                        particle.Seed,
                        emitter.NoiseStrength,
                        emitter.NoiseScale),
                    Heat = emitter.HeatBands ? emitter.Heat.Evaluate(MathF.Min(particle.Age / particle.Lifetime, 1f)) : 0f,
                };

                _particleSortKeys[emitterParticleCount] = particle.Age / particle.Lifetime;
                ++emitterParticleCount;
            }

            if (emitterParticleCount == 0)
                continue;

            // Single-layer emitters: the first particle drawn at a pixel claims it, so draw the
            // youngest (most opaque) first. Old, faded puffs then only show where nothing newer is.
            if (emitter.SingleLayer)
                Array.Sort(_particleSortKeys, _particleVertices, 0, emitterParticleCount);

            _particleEffect.CurrentTechnique = ParticleTechnique(emitter.OrientationMode);
            _particleVertexBuffer.SetData(0, _particleVertices, 0, emitterParticleCount, ParticleVertex.VertexDeclaration.VertexStride);
            if (emitter.HeatBands)
            {
                _particleEffect.Parameters["HeatBands"].SetValue(1f);
                _particleEffect.Parameters["Palette0"].SetValue(emitter.HeatPalette.Outer.ToVector4());
                _particleEffect.Parameters["Palette1"].SetValue(emitter.HeatPalette.Mid.ToVector4());
                _particleEffect.Parameters["Palette2"].SetValue(emitter.HeatPalette.Inner.ToVector4());
                _particleEffect.Parameters["Palette3"].SetValue(emitter.HeatPalette.Core.ToVector4());
            }
            if (emitter.SingleLayer)
            {
                // First particle to cover a pixel wins; later ones are rejected by the stencil
                // (stencil "no double blending", as for overlapping translucent planar shadows).
                GraphicsDevice.DepthStencilState = GetSingleLayerStencil(emitterIndex);
                _particleEffect.Parameters["AlphaClip"].SetValue(0.5f);
            }
            _quad.DrawInstanced(_particleEffect, _particleVertexBuffers, emitterParticleCount);
            if (emitter.HeatBands)
                _particleEffect.Parameters["HeatBands"].SetValue(0f);
            if (emitter.SingleLayer)
            {
                GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
                _particleEffect.Parameters["AlphaClip"].SetValue(0f);
            }
        }
    }

    // One state per emitter (each with its own stencil value) so single-layer emitters only reject
    // their own overlaps and still layer normally over each other. Created once, on first use.
    private readonly DepthStencilState?[] _singleLayerStencils = new DepthStencilState?[255];

    private DepthStencilState GetSingleLayerStencil(int emitterIndex)
    {
        var slot = emitterIndex % 255;
        return _singleLayerStencils[slot] ??= new DepthStencilState
        {
            DepthBufferEnable = true,                   // hidden by opaque geometry in front, like other particles
            DepthBufferWriteEnable = false,
            StencilEnable = true,
            StencilFunction = CompareFunction.NotEqual, // pixel not yet claimed by this emitter
            StencilPass = StencilOperation.Replace,     // claim it
            StencilFail = StencilOperation.Keep,
            StencilDepthBufferFail = StencilOperation.Keep, // an occluded pixel isn't claimed
            StencilMask = 0xFF,
            StencilWriteMask = 0xFF,
            ReferenceStencil = slot + 1,                // 1..255; 0 is the cleared value
        };
    }

    /// <summary>
    /// Each effect instance's squared distance from the camera: to the centre of its particles' bounds
    /// (0 if it has none).
    /// </summary>
    private void UpdateInstanceDistances()
    {
        for (int i = 0; i < _instanceCount; ++i)
        {
            _instanceMin[i] = new Vector3(float.MaxValue);
            _instanceMax[i] = new Vector3(float.MinValue);
        }
        for (int i = 0; i < _activeParticleCount; ++i)
        {
            ref readonly var particle = ref _particles[i];
            var instance = _emitterInstance[particle.EmitterId];
            _instanceMin[instance] = Vector3.Min(_instanceMin[instance], particle.Position);
            _instanceMax[instance] = Vector3.Max(_instanceMax[instance], particle.Position);
        }
        for (int i = 0; i < _instanceCount; ++i)
        {
            _instanceDistance[i] = _instanceMin[i].X <= _instanceMax[i].X
                ? Vector3.DistanceSquared((_instanceMin[i] + _instanceMax[i]) * 0.5f, _cameraPosition)
                : 0f;
        }
    }

    /// <summary>
    /// Whether emitter <paramref name="a"/> draws before <paramref name="b"/>: translucency blends in the
    /// order it draws, so effect instances go back to front (by the centre of their particles' bounds),
    /// and an effect's emitters in their SortOrder, then registration. Cf. Unity's transparent renderers
    /// sorted by distance, Unreal's translucent primitives by their bounds, and Niagara's Sort Order Hint
    /// within a system.
    /// </summary>
    private bool DrawsBefore(short a, short b)
    {
        var distanceA = _instanceDistance[_emitterInstance[a]];
        var distanceB = _instanceDistance[_emitterInstance[b]];
        if (distanceA != distanceB)
            return distanceA > distanceB;
        var orderA = _particleEmitters[a].SortOrder;
        var orderB = _particleEmitters[b].SortOrder;
        if (orderA != orderB)
            return orderA < orderB;
        return a < b;
    }

    /// <summary>Starts a new effect instance: the emitters registered from now on draw together, in its place.</summary>
    private void BeginInstance() => _currentInstance = _instanceCount++;

    // ---------------------------------------------------------------- IParticleHost

    public short AddEmitter(in ParticleEmitter emitter)
    {
        if (_nextEmitterId >= MaxEmitters)
            throw new InvalidOperationException($"Out of emitter slots ({MaxEmitters}); raise {nameof(MaxEmitters)}.");
        var id = _nextEmitterId++;
        _particleEmitters[id] = emitter;
        _emitterInstance[id] = _currentInstance;
        return id;
    }

    public ref ParticleEmitter Emitter(short id) => ref _particleEmitters[id];

    public void Burst(short emitterIndex, int count, Vector3 position, Vector3 direction, Vector3 velocity)
    {
        ref var emitter = ref _particleEmitters[emitterIndex];
        emitter.Position = position;
        emitter.Direction = direction;
        emitter.Velocity = velocity;
        for (int i = 0; i < count; ++i)
            SpawnBillboardParticle(in emitter, emitterIndex);
    }

    /// <summary>The campfire's log model: opaque, so drawn before the particles.</summary>
    private void DrawLogs()
    {
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        _campfireLogs?.Draw(
            Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(CampfirePosition),
            _cameraView, _cameraProjection);
    }

    /// <summary>The flame-shader effects: the campfire's flame and the fireball's head.</summary>
    private void DrawFire()
    {
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        _campfire.Draw(_cameraPosition, _cameraView, _cameraProjection);
        _fireball.Draw(_cameraPosition, _cameraView, _cameraProjection);
    }
}

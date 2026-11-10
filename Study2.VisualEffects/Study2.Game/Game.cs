using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study2.Game.Effects;
using Study2.Game.Particles;

namespace Study2.Game;

public class Game : Microsoft.Xna.Framework.Game
{
    private const float FireballFlightTime = 0.5f;
    private static readonly Vector3 FireballStartPosition = new(25, 1, -25);
    private static readonly Vector3 ExplosionPosition = new(8, 1, -8);

    private Profiler _profiler;
    private HeadsUpDisplay _hud;
    Random _rng = new Random(1234);

    private Vector3 _cameraPosition;
    private Matrix _cameraView;
    private Matrix _cameraProjection;
    
    private Grid _grid;
    private QuadMesh _quad;

    private ParticleEmitter[] _particleEmitters;

    private Particle[] _particles;
    private ParticleVertex[] _particleVertices;
    private int _activeParticleCount;
    private Effect? _particleEffect;
    private VertexBuffer? _particleVertexBuffer;
    private VertexBufferBinding[]? _particleVertexBuffers;

    private BillboardFlameComponent _billboardFire;
    private BillboardFlameComponent2 _fireballFlame;
    private Model? _campfireLogs;

    private float _nextExplosionTime = 0f;
    private float _explosionInterval = 4f;
    private float _fireballInterval = 3f;
    private float _fireballTimer;
    private bool _fireballLaunched;
    private float _fireballElapsedTime;
    private Vector3 _fireballTarget;
    private Vector3 _fireballVelocity;
    private bool _fireballInFlight;

    public Game()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width,
            PreferredBackBufferHeight = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height,
            SynchronizeWithVerticalRetrace = false,  // Disable vsync because it can force FPS to be limited on some systems.
            IsFullScreen = false,
        };
        IsFixedTimeStep = false;
        IsMouseVisible = true;
        Content.RootDirectory = "Content";

        _profiler = new Profiler();
        _hud = new HeadsUpDisplay(_profiler, "Controls:\nEsc - Exit");

        var cameraTarget = new Vector3(0, 1f, 0);
        _cameraPosition = new Vector3(0, 20, -40);
        _cameraView = Matrix.CreateLookAt(_cameraPosition, cameraTarget, Vector3.Up);
        
        _grid = new Grid(50);
        _quad = new QuadMesh(_hud);

        _particleEmitters = new ParticleEmitter[100];
        _particles = new Particle[100000];
        _particleVertices = new ParticleVertex[100000];
        _activeParticleCount = 0;

        _particleEmitters[0] = new ParticleEmitter
        {
            Position = new Vector3(-4, 0, 8),
            Direction = Vector3.Right,
            Spread = 0.8f,
            Speed = new FloatCurve(14, 10),
            SpeedRandomness = 5,
            Size = new Vector2Curve(new Vector2(0.75f, 0.05f), new Vector2(0.7f, 0.0025f)),
            SizeRandomness = new Vector2(0.1f, 0.1f),
            Color = new ColorCurve(
                new Color(255, 250, 240, 255),
                new ColorCurve.Key(0.25f, new Color(255, 180, 100, 255)),
                new Color(255, 80, 40, 255)
            ),
            ColorRandomness = new Color(20, 10, 10, 0),
            EdgeHardness = 0.5f,
            Lifetime = 0.25f,
            LifetimeRandomness = 0.2f,
            EmissionRate = 2000,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };

        _particleEmitters[1] = new ParticleEmitter
        {
            Position = new Vector3(8, 0, 8),
            Direction = new Vector3(1, 0, 1),
            Spread = 0,
            Speed = new FloatCurve(8, new FloatCurve.Key(0.4f, 0), 0),
            SpeedRandomness = 2f,
            WorldAcceleration = new Vector3(0, 3f, 0),
            Size = new Vector2(1, 1),
            SizeRandomness = new Vector2(0.1f, 0.1f),
            Color = new Color(150, 180, 255, 150),
            ColorRandomness = new Color(10, 10, 20, 0),
            Lifetime = 2,
            LifetimeRandomness = 0.5f,
            EmissionRate = 10,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        };

        _billboardFire = new BillboardFlameComponent(_quad)
        {
            Position = new Vector3(-8, 0.15f, -8),
            Scale = new Vector2(1.75f, 2.5f),
        };
        _fireballFlame = new BillboardFlameComponent2(_quad)
        {
            Position = FireballStartPosition,
            Scale = new Vector2(2.0f, 4.0f),
            TimeScale = 10.0f,
            BillboardMode = FlameBillboardMode.CameraFacing,
            HeatTurbulence = 0.4f,
            WarpStrength = new Vector2(0.15f, 0.0f),
            WarpScale = 0.35f,
            WarpSpeed = 0.3f,
            HeatMix = 0.0f,
            WarpRadial = 0.0f,
            WarpSwirl = 0.0f,
        };
        _particleEmitters[2] = new ParticleEmitter
        {
            Position = new Vector3(-8, 0.75f, -8),
            Direction = Vector3.Up,
            Spread = 0.7f,
            Speed = new FloatCurve(3, 2),
            SpeedRandomness = 1,
            // WorldAcceleration = new Vector3(0, -3f, 0),
            Size = new Vector2Curve(new Vector2(0.4f, 0.2f), new Vector2(0.1f, 0.05f)),
            SizeRandomness = new Vector2(0.05f, 0.05f),
            Color = new ColorCurve(
                new Color(255, 80, 60, 200)
            ),
            ColorRandomness = new Color(10, 5, 5, 0),
            EdgeHardness = 0.75f,
            Lifetime = 1f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 2,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
        _particleEmitters[3] = new ParticleEmitter
        {
            Position = new Vector3(-8, 2.5f, -8),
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

        // Explosion emitters (indexes 4=core, 5=sparks, 6=smoke)
        _particleEmitters[4] = new ParticleEmitter
        {
            Position = new Vector3(8, 0, -8),
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            Speed = new FloatCurve(14, 10),
            SpeedRandomness = 6f,
            Size = new Vector2Curve(new Vector2(0.6f,0.3f), new Vector2(1.5f,0.5f)),
            SizeRandomness = new Vector2(0.4f,0.4f),
            Color = new ColorCurve(
                new Color(255,255,220,120),
                new ColorCurve.Key(0.5f, new Color(255,200,120,60)),
                new Color(200,60,30,0)
            ),
            ColorRandomness = new Color(20,10,10,0),
            EdgeHardness = 0.6f,
            Lifetime = 0.35f,
            LifetimeRandomness = 0.1f,
            EmissionRate = 0, // we'll spawn manually
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
        _particleEmitters[5] = new ParticleEmitter
        {
            Position = new Vector3(8, 0, -8),
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            Speed = new FloatCurve(24, 18),
            SpeedRandomness = 8f,
            // WorldAcceleration = new Vector3(0, -60, 0),
            Size = new Vector2(0.3f, 0.02f),
            SizeRandomness = new Vector2(0.05f, 0.01f),
            Color = new ColorCurve(
                new Color(255,240,180,255),
                new ColorCurve.Key(0.75f, new Color(255,240,180,255)),
                new Color(255,240,180,0)
            ),
            Lifetime = 0.2f,
            LifetimeRandomness = 0.1f,
            EdgeHardness = 0.9f,
            EmissionRate = 0,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
        _particleEmitters[6] = new ParticleEmitter
        {
            Position = new Vector3(8, 0, -8),
            Direction = Vector3.Up,
            Spread = MathHelper.Pi,
            Speed = new FloatCurve(
                5f,
                new FloatCurve.Key(0.05f, 0.5f),
                0.5f
            ),
            SpeedRandomness = 0.25f,
            Size = new Vector2Curve(new Vector2(6f,4f), new Vector2(6f,4f)),
            RotationRandomness = MathHelper.Pi,
            SizeRandomness = new Vector2(1f,0.6f),
            Color = new ColorCurve(
                new Color(30,30,30,0),
                new ColorCurve.Key(0.05f, new Color(30,30,30,40)),
                new ColorCurve.Key(0.75f, new Color(30,30,30,40)),
                new Color(30,30,30,0)
            ),
            EdgeHardness = 0.3f,
            Lifetime = 6f,
            LifetimeRandomness = 0.5f,
            EmissionRate = 0,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        };

        // Smoke plume: hard-edged, grows fast then slowly, warm -> cool, lifts slightly, hugs the tail.
        _particleEmitters[7] = new ParticleEmitter
        {
            Position = FireballStartPosition,                  // overwritten each frame by SetTrailEmitters below
            Direction = Vector3.Backward,                      // overwritten each frame (reverse of flight)
            Spread = 0.5f,
            Speed = new FloatCurve(1f),
            SpeedRandomness = 1f,
            VelocityInheritanceFactor = 0.7f,
            WorldAcceleration = new Vector3(0f, 5f, 0f),
            Size = new Vector2Curve(
                new Vector2(0.7f, 0.7f),
                new Vector2Curve.Key(0.3f, new Vector2(1.3f, 1.3f)),   // fast early growth
                new Vector2(1.7f, 1.7f)),                               // slow growth, no shrinking
            SizeRandomness = new Vector2(0.4f, 0.4f),
            RotationRandomness = MathHelper.Pi,
            Color = new ColorCurve(
                new Color(95, 70, 64, 210),                    // warm at birth
                new ColorCurve.Key(0.25f, new Color(78, 76, 92, 215)),
                new ColorCurve.Key(0.75f, new Color(70, 74, 94, 190)),
                new Color(70, 74, 94, 0)),                     // fade by alpha only
            EdgeHardness = 0.9f,
            Lifetime = 0.36f,
            LifetimeRandomness = 0.06f,
            EmissionRate = 0,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        };

        // Sparks: more of them, bright at birth, front-loaded, short-lived.
        _particleEmitters[8] = new ParticleEmitter
        {
            Position = FireballStartPosition,
            Direction = Vector3.Backward,
            Spread = 1.2f,
            Speed = new FloatCurve(9f, 2f),
            SpeedRandomness = 4f,
            VelocityInheritanceFactor = 0.6f,
            Size = new Vector2Curve(
                new Vector2(0.32f, 0.09f),
                new Vector2Curve.Key(0.6f, new Vector2(0.24f, 0.06f)),
                new Vector2(0.14f, 0.02f)),
            SizeRandomness = new Vector2(0.08f, 0.02f),
            Color = new ColorCurve(
                new Color(255, 250, 230, 255),
                new ColorCurve.Key(0.2f, new Color(255, 200, 90, 255)),
                new ColorCurve.Key(0.7f, new Color(255, 120, 50, 255)),
                new Color(255, 70, 40, 0)),
            ColorRandomness = new Color(0, 15, 10, 0),
            EdgeHardness = 0.85f,
            Lifetime = 0.22f,
            LifetimeRandomness = 0.2f,
            EmissionRate = 0,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        };
    }

    protected override void LoadContent()
    {
        _hud.Initialize(Content, GraphicsDevice);

        _cameraProjection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(45),
            GraphicsDevice.Viewport.AspectRatio,
            0.1f,
            100f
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

        var fireEffect = new FireEffect(Content);
        _billboardFire.Initialize(Content, fireEffect);
        _fireballFlame.Initialize(Content, new FireEffect2(Content));
        _campfireLogs = Content.Load<Model>("Models/campfire_logs");
        for (int meshIndex = 0; meshIndex < _campfireLogs.Meshes.Count; ++meshIndex)
        {
            var mesh = _campfireLogs.Meshes[meshIndex];
            for (int effectIndex = 0; effectIndex < mesh.Effects.Count; ++effectIndex)
            {
                var effect = (BasicEffect)mesh.Effects[effectIndex];
                effect.LightingEnabled = true;
                effect.AmbientLightColor = new Vector3(0.6f, 0.6f, 0.6f);
                effect.DirectionalLight0.Enabled = true;
                effect.DirectionalLight0.Direction = new Vector3(-1, -3, 2);
                effect.DirectionalLight0.DiffuseColor = new Vector3(0.3f, 0.3f, 0.3f);
            }
        }

        // Frame capture directed by Claude.
        // Claude also had me change all Random.Shared to use _rng for a consistent seed.
        var cap = new FrameCapture(GraphicsDevice);
        cap.Run(
            @"C:\Users\Jonathan\Documents\Repos\MonoGame.Studies\Study2.VisualEffects\Study2.Content\bin\Screenshots",
            "test3",
            [0.05f, 0.1f, 0.2f, 0.3f, 0.38f],
            1/120f,
            () =>
            {
                _rng = new Random(1234);
                _activeParticleCount = 0;                       // drop leftover particles from the live game
                for (int i = 0; i < _particleEmitters.Length; ++i)
                {
                    _particleEmitters[i].EmissionRate = 0f;     // silence campfire, bubbles, spell, etc.
                    _particleEmitters[i].AccumulatedEmissionTime = 0f;
                }
                _fireballFlame.Reset();
                StartFireball(ExplosionPosition);               // sets velocity, emitters, _fireballInFlight
                UpdateChaseCamera();                            // valid camera before the first frame
            },
            (dt) =>
            {
                UpdateFireball(dt);
                UpdateParticleEmitters(dt);
                UpdateParticles(dt);
                _fireballFlame.Update(dt);
                
                UpdateChaseCamera();
            },
            (color) =>
            {
                GraphicsDevice.Clear(color);
                GraphicsDevice.BlendState = BlendState.Opaque;
                GraphicsDevice.DepthStencilState = DepthStencilState.Default;
                DrawParticles();
                DrawFire();
            },
            Color.SlateGray
        );
    }

    private void UpdateChaseCamera()
    {
        var p = _fireballFlame.Position;
        var dir = Vector3.Normalize(_fireballVelocity);
        var side = Vector3.Normalize(Vector3.Cross(dir, Vector3.Up));
        _cameraPosition = p + side * 8f + Vector3.Up * 1.5f;
        _cameraView = Matrix.CreateLookAt(_cameraPosition, p - dir * 1.5f, Vector3.Up);
    }

    protected override void UnloadContent()
    {
        _hud.Dispose();
        _grid.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))
            Exit();

        var t = (float)gameTime.TotalGameTime.TotalSeconds * 12;
        var deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _particleEmitters[0].Velocity = new Vector3(48 * -MathF.Sin(t), 0, 48 * MathF.Cos(t));
        _particleEmitters[0].Direction = new Vector3(MathF.Sin(t), 0, -MathF.Cos(t));

        _fireballTimer += deltaTime;
        if (_fireballTimer >= _fireballInterval - FireballFlightTime)
        {
            StartFireball(ExplosionPosition);
            _fireballTimer -= _fireballInterval;
            _fireballLaunched = true;
        }
        if (_fireballLaunched && _fireballTimer >= 0f)
        {
            TriggerExplosion(ExplosionPosition);
            _fireballLaunched = false;
        }
        UpdateFireball(deltaTime);

        UpdateParticleEmitters(deltaTime);
        UpdateParticles(deltaTime);
        _billboardFire.Update(deltaTime);
        _fireballFlame.Update(deltaTime);

    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.SlateGray);
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        _grid.Draw(_cameraView, _cameraProjection);

        DrawParticles();
        DrawFire();

        _hud.Draw(gameTime);
    }

    private void UpdateParticleEmitters(float deltaTime)
    {
        for (short emitterIndex = 0; emitterIndex < _particleEmitters.Length; ++emitterIndex)
        {
            ref var emitter = ref _particleEmitters[emitterIndex];
            if (!emitter.IsActive)
                continue;

            emitter.Position += emitter.Velocity * deltaTime;
            emitter.AccumulatedEmissionTime += deltaTime;
            while (emitter.AccumulatedEmissionTime >= emitter.EmissionFrequency)
            {
                SpawnBillboardParticle(in emitter, emitterIndex);
                emitter.AccumulatedEmissionTime -= emitter.EmissionFrequency;
            }
        }
    }

    private void SpawnBillboardParticle(in ParticleEmitter emitter, short emitterId)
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

        _particles[_activeParticleCount] = new Particle
        {
            EmitterId = emitterId,
            Position = emitter.Position,
            Direction = direction,
            Speed = emitter.Speed.Evaluate(0) + speedRandomFactor,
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
            Orientation = direction,
        };
        ++_activeParticleCount;
    }

    private void UpdateParticles(float deltaTime)
    {
        for (int particleIndex = 0; particleIndex < _activeParticleCount; ++particleIndex)
        {
            ref var particle = ref _particles[particleIndex];
            particle.Age += deltaTime;

            if (particle.Age < particle.Lifetime)
            {
                ref var emitter = ref _particleEmitters[particle.EmitterId];
                var normalizedAge = particle.Age / particle.Lifetime;

                particle.Speed = emitter.Speed.Evaluate(normalizedAge) + particle.SpeedRandomFactor;
                var velocity = particle.Direction * particle.Speed + particle.InheritedVelocity;
                if (emitter.WorldAcceleration != Vector3.Zero)
                {
                    velocity += emitter.WorldAcceleration * particle.Age;
                    Vector3.Normalize(ref velocity, out particle.Orientation);
                }

                particle.Position += velocity * deltaTime;
                particle.Rotation += particle.RotationSpeed * deltaTime;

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

    private void DrawParticles()
    {
        if (_particleEffect == null || _particleVertexBuffer == null || _particleVertexBuffers == null || _activeParticleCount == 0)
        {
            return;
        }

        GraphicsDevice.BlendState = BlendState.AlphaBlend;
        GraphicsDevice.DepthStencilState = DepthStencilState.None;

        _particleEffect.Parameters["CameraPosition"].SetValue(_cameraPosition);
        _particleEffect.Parameters["CameraForward"].SetValue(_cameraView.Forward);
        _particleEffect.Parameters["ViewProj"].SetValue(_cameraView * _cameraProjection);

        Array.Sort(_particles, 0, _activeParticleCount);

        // TODO: batch particles by billboard mode and render them in shared batches instead of one draw call per emitter.
        for (short emitterIndex = 0; emitterIndex < _particleEmitters.Length; ++emitterIndex)
        {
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
                };

                ++emitterParticleCount;
            }

            if (emitterParticleCount == 0)
                continue;

            _particleEffect.CurrentTechnique = emitter.OrientationMode switch
            {
                ParticleOrientationMode.CameraFacing => _particleEffect.Techniques["ParticleEffect_CameraFacing"],
                ParticleOrientationMode.CameraFacingAxisLocked => _particleEffect.Techniques["ParticleEffect_CameraFacingAxisLocked"],
                ParticleOrientationMode.ViewAligned => _particleEffect.Techniques["ParticleEffect_ViewAligned"],
                ParticleOrientationMode.ViewAlignedAxisLocked => _particleEffect.Techniques["ParticleEffect_ViewAlignedAxisLocked"],
                _ => _particleEffect.Techniques["ParticleEffect_CameraFacing"],
            };

            _particleVertexBuffer.SetData(0, _particleVertices, 0, emitterParticleCount, ParticleVertex.VertexDeclaration.VertexStride);
            _quad.DrawInstanced(_particleEffect, _particleVertexBuffers, emitterParticleCount);
        }
    }

    private void TriggerExplosion(Vector3 position)
    {
        _particleEmitters[4].Position = position;
        _particleEmitters[5].Position = position;
        _particleEmitters[6].Position = position;

        int coreCount = 220;
        int sparkCount = 160;
        int smokeCount = 10;

        for (int i = 0; i < coreCount; ++i) SpawnBillboardParticle(in _particleEmitters[4], 4);
        for (int i = 0; i < sparkCount; ++i) SpawnBillboardParticle(in _particleEmitters[5], 5);
        for (int i = 0; i < smokeCount; ++i) SpawnBillboardParticle(in _particleEmitters[6], 6);
    }

    private void StartFireball(Vector3 target)
    {
        _fireballFlame.Position = FireballStartPosition;
        _fireballTarget = target;
        _fireballVelocity = (target - FireballStartPosition) / FireballFlightTime;
        _fireballFlame.Up = -Vector3.Normalize(_fireballVelocity);

        ref var smokeEmitter = ref _particleEmitters[7];
        smokeEmitter.Position = FireballStartPosition + _fireballFlame.Up * 1f;
        smokeEmitter.Velocity = _fireballVelocity;
        smokeEmitter.AccumulatedEmissionTime = 0f;
        smokeEmitter.EmissionRate = 50f;

        ref var sparkEmitter = ref _particleEmitters[8];
        sparkEmitter.Position = FireballStartPosition;
        sparkEmitter.Velocity = _fireballVelocity;
        sparkEmitter.Direction = -Vector3.Normalize(_fireballVelocity);
        sparkEmitter.AccumulatedEmissionTime = 0f;
        sparkEmitter.EmissionRate = 500f;

        _fireballElapsedTime = 0;
        _fireballInFlight = true;
    }

    private void UpdateFireball(float deltaTime)
    {
        if (!_fireballInFlight)
            return;

        _fireballElapsedTime += deltaTime;
        if (_fireballElapsedTime < FireballFlightTime)
        {
            var back = -Vector3.Normalize(ExplosionPosition - FireballStartPosition);

            ref var smoke = ref _particleEmitters[7];
            smoke.Position = headPos + back * 3.2f;   // inside the flame tail, not on the head
            smoke.Direction = back;                   // ASSUMPTION: assigning Direction rebuilds World
            smoke.Velocity = flightVelocity;

            ref var sparks = ref _particleEmitters[8];
            sparks.Position = headPos + back * 1.2f; // behind the tip, so no shards ahead of the head
            sparks.Direction = back;
            sparks.Velocity = flightVelocity;
        }
        else
        {
            _fireballFlame.Position = _fireballTarget;
            ref var smokeEmitter = ref _particleEmitters[7];
            smokeEmitter.Position = _fireballTarget;
            smokeEmitter.Velocity = Vector3.Zero;
            smokeEmitter.EmissionRate = 0f;

            ref var sparkEmitter = ref _particleEmitters[8];
            sparkEmitter.Position = _fireballTarget;
            sparkEmitter.Velocity = Vector3.Zero;
            sparkEmitter.EmissionRate = 0f;
            _fireballInFlight = false;
            return;
        }

        _fireballFlame.Position += _fireballVelocity * deltaTime;

    }

    private void DrawFire()
    {
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;

        _campfireLogs?.Draw(Matrix.CreateScale(0.01f) * Matrix.CreateRotationY(MathF.PI * 0.9f) * Matrix.CreateTranslation(-8, 0, -8f), _cameraView, _cameraProjection);
        _billboardFire.Draw(_cameraPosition, _cameraView, _cameraProjection);
        if (_fireballInFlight)
        {
            _fireballFlame.Draw(_cameraPosition, _cameraView, _cameraProjection);
        }
    }
}

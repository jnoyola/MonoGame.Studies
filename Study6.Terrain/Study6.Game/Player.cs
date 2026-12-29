using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Cameras;
using Study6.Game.Characters;
using Study6.Game.Interaction;
using Study6.Game.Physics;
using Study6.Game.Terrain;

namespace Study6.Game;

/// <summary>
/// The player on foot: Study 3's character and follow camera, with the ground's say in how it moves, swimming,
/// and the traces it leaves.
/// </summary>
public sealed class Player(TerrainScene scene, PlayerControls controls, WorldEffects effects)
{
    /// <summary>Seconds in a simulation step (Study 3).</summary>
    private const float Step = 1f / 120f;
    /// <summary>Metres between footprints.</summary>
    private const float Stride = 0.62f;

    private readonly Character _character = new();
    private readonly CharacterSettings _baseSettings = new();
    private readonly CharacterSettings _settings = new();
    private readonly FollowCameraSettings _cameraSettings = new() { FadeTargetWhenClose = true };
    private CharacterMovementSystem _movement = null!;
    private FollowCameraSystem _cameraSystem = null!;
    private FollowCamera _camera;
    private float _accumulator;
    private GroundSample _underfoot;
    private float _waterLast;
    private Vector3 _lastStep;
    private bool _leftFoot;

    public Vector3 Position => _character.Body.Position;
    public Vector3 Eye => _camera.Position;
    public float Yaw => _camera.Yaw;
    /// <summary>Upward, as a flying camera's.</summary>
    public float Pitch => -_camera.Pitch;
    public Matrix View => _camera.View;
    public float FieldOfViewDegrees => _cameraSettings.FieldOfViewDegrees;

    public bool Swimming { get; private set; }
    /// <summary>The ground under the feet, and the water over it with the waves of the moment.</summary>
    public ref readonly GroundSample Underfoot => ref _underfoot;
    public float Speed => new Vector2(_character.Body.Velocity.X, _character.Body.Velocity.Z).Length();
    /// <summary>How far the feet are above the ground under them, metres.</summary>
    public float Clearance => _character.Body.Position.Y - _underfoot.Height;

    public bool LeavesTracks = true;
    public bool CanWalkOffLedges { set => _settings.CanWalkOffLedges = value; }

    public void Load(GraphicsDevice device, ContentManager content) => _character.Load(device, content);

    /// <summary>Moves among what is solid in the scene now; call when that is replaced.</summary>
    public void Enter()
    {
        _movement = new CharacterMovementSystem(scene.Collision);
        _cameraSystem = new FollowCameraSystem(scene.Collision);
        _character.Enter(scene.Collision);
    }

    /// <summary>At the world's start, or on the nearest ground to it that hasn't been cut away.</summary>
    public void Respawn()
    {
        var start = scene.World.Start;
        for (int i = 1; i < 400 && scene.Ground.Sample(start.X, start.Z).Hole; ++i)
        {
            var (sin, cos) = MathF.SinCos(i * 2.4f);
            start.X = scene.World.Start.X + cos * MathF.Sqrt(i) * 3f;
            start.Z = scene.World.Start.Z + sin * MathF.Sqrt(i) * 3f;
        }
        start.Y = MathF.Max(scene.Ground.Sample(start.X, start.Z).Height, WorldRecipe.SeaLevel) + 0.3f;
        Swimming = false;
        _accumulator = 0f;
        Place(start, MathF.Atan2(-start.X, -start.Z));   // facing the middle of the world
    }

    public void Place(Vector3 position, float yaw)
    {
        _character.Place(position, yaw);
        _camera = new FollowCamera { Yaw = yaw, Pitch = MathHelper.ToRadians(_cameraSettings.DefaultPitchDegrees) };
        _lastStep = position;
    }

    /// <summary>Lifts the feet out of the ground, after the mesh under them changed.</summary>
    public void StayAboveGround()
    {
        ref var body = ref _character.Body;
        body.Position.Y = MathF.Max(body.Position.Y, scene.Ground.Sample(body.Position.X, body.Position.Z).Height + 0.05f);
        _character.PreviousBody = body;
    }

    public void Update(float dt)
    {
        var s = controls.Store;
        if (s.Pressed[controls.Respawn])
            Respawn();
        _cameraSystem.Look(ref _camera, s.Delta[controls.Look], _cameraSettings, dt);
        if (s.Pressed[controls.Throw])
            Throw(effects.ThrowBlast, 19f);
        else if (s.Pressed[controls.Roll])
            Throw(effects.ThrowStone, 13f);

        _accumulator += dt;
        while (_accumulator >= Step)
        {
            _accumulator -= Step;
            Simulate();
        }
        Follow(dt);
    }

    private void Throw(Action<Vector3, Vector3> what, float speed)
    {
        var pitch = Pitch + 0.32f;
        var direction = new Vector3(MathF.Sin(Yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(Yaw) * MathF.Cos(pitch));
        what(_character.Body.Position + Vector3.Up * 1.5f + direction * 0.6f, direction * speed + _character.Body.Velocity * 0.5f);
    }

    /// <summary>Places the drawn character between simulation steps, and the camera behind it.</summary>
    public void Follow(float dt)
    {
        _character.Interpolate(_accumulator / Step);
        ref var body = ref _character.Body;
        var target = new FollowTarget
        {
            Position = _character.RenderPosition,
            Velocity = body.Velocity,
            IsGrounded = body.IsGrounded || Swimming,
            LastGroundHeight = body.LastGroundHeight,
        };
        _cameraSystem.Follow(ref _camera, in target, _cameraSettings, dt);
        _character.Animate(_settings.Radius, dt);
        scene.Foliage.Watched = _character.RenderPosition + Vector3.Up;
    }

    private void Simulate()
    {
        ref var body = ref _character.Body;
        _character.PreviousBody = body;
        var command = controls.Command(_camera.Yaw);
        _underfoot = scene.Ground.Sample(body.Position.X, body.Position.Z);
        _underfoot.Water = scene.WaterHeight(body.Position.X, body.Position.Z, in _underfoot, out _);
        var rise = Swimming ? Math.Clamp((_underfoot.Water - _waterLast) / Step, -6f, 6f) : 0f;
        _waterLast = _underfoot.Water;
        var depth = _underfoot.Water - body.Position.Y;   // over the feet
        var wasSwimming = Swimming;
        Swimming = depth > (Swimming ? _baseSettings.SwimDepth - 0.12f : _baseSettings.SwimDepth) && _underfoot.Depth > _baseSettings.SwimDepth
            && !(body.IsJumping && body.Velocity.Y > 0f);
        if (Swimming)
        {
            if (!wasSwimming && body.Velocity.Y < -2.5f)
                effects.Splash(new Vector3(body.Position.X, _underfoot.Water, body.Position.Z), 1.2f);
            _movement.Swim(ref body, in command, _settings, _underfoot.Water - _baseSettings.FloatDepth, rise, Step);
        }
        else
        {
            SetPace(depth, in body);
            _movement.Step(ref body, in command, _settings, Step);
        }
        _character.Swimming = Swimming;
        StepSmoothingSystem.Step(ref _character.StepSmoothing, body.StepOffset, _character.StepSmoothingSettings, Step);
        LeaveTraces(in body, depth);
        if (body.Position.Y < _underfoot.Height - 12f || body.Position.Y < -90f)
            Respawn();   // down a hole
    }

    /// <summary>
    /// The ground's say in how the character moves: pace and grip by surface, slower uphill and in water
    /// (Death Stranding and Breath of the Wild scale speed by grade and depth the same way).
    /// </summary>
    private void SetPace(float depth, in CharacterBody body)
    {
        var traits = SurfaceTraits.All[_underfoot.Surface];
        var pace = traits.Speed * (1f - 0.55f * Math.Clamp(depth / _baseSettings.SwimDepth, 0f, 1f));
        if (body.IsGrounded)
        {
            var climb = -(body.Velocity.X * body.GroundNormal.X + body.Velocity.Z * body.GroundNormal.Z) / MathF.Max(1f, Speed);
            pace *= 1f - 0.5f * Math.Clamp(climb - 0.15f, 0f, 0.6f);
        }
        _settings.WalkSpeed = _baseSettings.WalkSpeed * pace;
        _settings.RunSpeed = _baseSettings.RunSpeed * pace;
        _settings.SprintSpeed = _baseSettings.SprintSpeed * pace;
        _settings.GroundAcceleration = _baseSettings.GroundAcceleration * traits.Friction;
        _settings.GroundBraking = _baseSettings.GroundBraking * traits.Friction;
        _settings.GroundFriction = _baseSettings.GroundFriction * traits.Friction;
    }

    private void LeaveTraces(in CharacterBody body, float depth)
    {
        if (body.IsGrounded || Swimming)
            scene.Foliage.Bend(body.Position + Vector3.Up * 0.3f, 0.85f);
        var travelled = new Vector2(body.Position.X - _lastStep.X, body.Position.Z - _lastStep.Z);
        if (body.Landed && body.LandingSpeed > 5f)
            effects.Kick(body.Position, in _underfoot, depth, 9);
        if (travelled.LengthSquared() < Stride * Stride)
            return;
        _lastStep = body.Position;
        if (!body.IsGrounded && !Swimming)
            return;
        _leftFoot = !_leftFoot;
        var forward = Vector2.Normalize(travelled);
        var side = new Vector2(-forward.Y, forward.X) * (_leftFoot ? 0.13f : -0.13f);
        if (depth > 0.05f)
            effects.Ripple(new Vector3(body.Position.X, _underfoot.Water, body.Position.Z), 0.55f);
        else if (LeavesTracks)
            scene.Tracks.Press(body.Position + new Vector3(side.X, 0f, side.Y), forward, 0.1f, 0.2f, 1f);
        if (Speed > 3f)
            effects.Kick(body.Position, in _underfoot, depth, 2);
    }

    /// <summary>Once a frame, before drawing.</summary>
    public void Pose(float dt) => _character.Pose(dt);

    public void Draw() => _character.Draw(scene.Frame, _camera.TargetFade(_cameraSettings));

    public void DrawShadow(int cascade) => _character.DrawShadow(scene.Frame, scene.Shadows.Matrices[cascade]);
}

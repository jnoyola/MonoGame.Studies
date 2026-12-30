using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Foliage;
using Study6.Game.Physics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;

namespace Study6.Game.Interaction;

public struct Stone
{
    public Vector3 Position, Velocity;
    /// <summary>One step earlier: frames draw between the two.</summary>
    public Vector3 PreviousPosition;
    public float Radius, Age;
    /// <summary>Seconds after its first touch at which it bursts; 0 never does.</summary>
    public float Fuse;
    public bool Touched, Resting;
    internal float LastPress;
}

/// <summary>
/// Thrown and rolling stones: spheres swept through the same collision as the character, that bounce,
/// roll downhill with each surface's grip, float up and slow in water, and leave ruts in soft ground. The
/// explosive kind calls back where it bursts.
/// </summary>
public sealed class Stones : IDisposable
{
    private const int Capacity = 48;
    private const float Gravity = 14f;

    private readonly GraphicsDevice _device;
    private readonly DynamicVertexBuffer _instances;
    private readonly PlantInstance[] _drawn = new PlantInstance[Capacity];
    private readonly VertexBufferBinding[] _streams = new VertexBufferBinding[2];
    private readonly Stone[] _stones = new Stone[Capacity];

    public int Count { get; private set; }
    public Action<Vector3>? Burst;
    /// <summary>The water's surface over a place, if it has waves.</summary>
    public Func<Vector3, GroundSample, float>? WaterHeight;
    public Action<Vector3, float>? Splash;

    public Stones(GraphicsDevice device)
    {
        _device = device;
        _instances = new DynamicVertexBuffer(device, PlantInstance.Declaration, Capacity, BufferUsage.WriteOnly);
    }

    public void Throw(Vector3 from, Vector3 velocity, float radius, float fuse)
    {
        if (Count == Capacity)
            RemoveAt(0);
        _stones[Count++] = new Stone { Position = from, PreviousPosition = from, Velocity = velocity, Radius = radius, Fuse = fuse };
    }

    public void Clear() => Count = 0;

    private void RemoveAt(int index)
    {
        for (int i = index; i + 1 < Count; ++i)
            _stones[i] = _stones[i + 1];
        --Count;
    }

    public void Step(CollisionWorld world, TerrainCollider ground, TrackMap tracks, float dt)
    {
        for (int i = 0; i < Count; ++i)
        {
            ref var s = ref _stones[i];
            s.PreviousPosition = s.Position;
            s.Age += dt;
            var under = ground.Sample(s.Position.X, s.Position.Z);
            if (WaterHeight is not null && under.Depth > 0f)
                under.Water = WaterHeight(s.Position, under);
            if (s.Position.Y < under.Height - 60f)
            {
                RemoveAt(i--);
                continue;
            }
            if (s.Fuse > 0f && s.Touched)
            {
                s.Fuse -= dt;
                if (s.Fuse <= 0f)
                {
                    var at = s.Position;
                    RemoveAt(i--);
                    Burst?.Invoke(at);
                    continue;
                }
            }
            if (s.Resting)
            {
                // Wakes if what it lay on is dug away.
                s.Resting = world.SweepSphere(s.Position, s.Radius, Vector3.Down * 0.06f, 0.01f, out _);
                continue;
            }
            Move(ref s, in under, world, tracks, dt);
        }
    }

    private void Move(ref Stone s, in GroundSample under, CollisionWorld world, TrackMap tracks, float dt)
    {
        s.Velocity.Y -= Gravity * dt;
        if (s.Position.Y - s.Radius < under.Water)
        {
            var sunk = Math.Clamp((under.Water - s.Position.Y + s.Radius) / (2f * s.Radius), 0f, 1f);
            if (sunk > 0.4f && s.Velocity.Y < -3f)
                Splash?.Invoke(new Vector3(s.Position.X, under.Water, s.Position.Z), s.Radius * 3f);
            s.Velocity *= 1f - MathF.Min(1f, 2.4f * sunk * dt);
            s.Velocity.Y += Gravity * 0.72f * sunk * dt;   // sinks, slowly
        }

        var traits = SurfaceTraits.All[under.Surface];
        var motion = s.Velocity * dt;
        for (int bounce = 0; bounce < 3 && motion.LengthSquared() > 1e-10f; ++bounce)
        {
            if (!world.SweepSphere(s.Position, s.Radius, motion, 0.005f, out var hit))
            {
                s.Position += motion;
                break;
            }
            s.Position += motion * hit.Fraction;
            s.Touched = true;
            var into = Vector3.Dot(s.Velocity, hit.Normal);
            if (into < 0f)
            {
                var spring = -into > 1.2f ? 0.38f * (1f - traits.Softness * 0.8f) : 0f;
                s.Velocity -= hit.Normal * into * (1f + spring);
                if (-into > 2f)
                    tracks.Press(hit.Point, Vector2.UnitY, s.Radius, s.Radius, 0.9f);
            }
            // Rolling loses speed to the surface, soft ones most.
            s.Velocity *= 1f - MathF.Min(1f, (0.35f * traits.Friction + traits.Softness * 1.6f) * dt);
            motion = motion * (1f - hit.Fraction);
            motion -= hit.Normal * MathF.Min(0f, Vector3.Dot(motion, hit.Normal));

            if (s.Age - s.LastPress > 0.05f && hit.FaceNormal.Y > 0.4f)
            {
                s.LastPress = s.Age;
                var along = new Vector2(s.Velocity.X, s.Velocity.Z);
                if (along.LengthSquared() > 0.05f)
                    tracks.Press(hit.Point, Vector2.Normalize(along), s.Radius * 0.55f, MathF.Max(s.Radius, along.Length() * 0.05f), 0.75f);
            }
            if (s.Velocity.LengthSquared() < 0.03f && hit.FaceNormal.Y > 0.85f)
            {
                s.Velocity = Vector3.Zero;
                s.Resting = true;
                break;
            }
        }
    }

    /// <param name="alpha">How far the frame lies between the last two steps, 0..1.</param>
    public void Draw(SceneEffect effect, PlantMeshes meshes, EffectTechnique technique, Vector3 eye, float alpha)
    {
        if (Count == 0)
            return;
        for (int i = 0; i < Count; ++i)
        {
            ref var s = ref _stones[i];
            var at = Vector3.Lerp(s.PreviousPosition, s.Position, alpha);
            var hot = s.Fuse > 0f && s.Touched && MathF.Sin(s.Age * 30f) > 0f;
            _drawn[i] = new PlantInstance
            {
                Position = at - Vector3.Up * s.Radius * 0.35f,
                Scale = s.Radius * 1.45f,
                Turn = PlantInstance.PackTurn(at.X * 0.8f + at.Z, 0f, 0f),
                Tint = hot ? new Color(255, 120, 60) : s.Fuse > 0f ? new Color(90, 70, 70) : new Color(170, 165, 155),
                Tip = Color.White,
            };
        }
        _instances.SetData(_drawn, 0, Count, SetDataOptions.Discard);
        effect["CellOrigin"]?.SetValue(-eye);
        effect.Effect.CurrentTechnique = technique;
        var mesh = meshes[Species.Rock, 0];
        _streams[0] = new VertexBufferBinding(mesh.Vertices);
        _streams[1] = new VertexBufferBinding(_instances, 0, 1);
        _device.SetVertexBuffers(_streams);
        _device.Indices = mesh.Indices;
        technique.Passes[0].Apply();
        _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.Triangles, Count);
    }

    public void Dispose() => _instances.Dispose();
}

using Microsoft.Xna.Framework;
using Study5.Game.Rendering;

namespace Study5.Game.Presentation;

public enum VfxShape : byte { Glow, Streak, Ring, Star, Trail }

public struct VfxParticle
{
    public Vector3 Position, Velocity;
    /// <summary>HDR colour; alpha 0 adds light, 1 covers.</summary>
    public Vector4 Color;
    public float Size, EndSize;
    public float Age, Life;
    public float Gravity, Drag;
    public VfxShape Shape;
    /// <summary>Streaks: seconds of travel they are long. Rings: the front's thickness. Stars and glows: their turn.</summary>
    public float Number;
    /// <summary>Lies in the plane square to this instead of facing the camera; zero faces it.</summary>
    public Vector3 Normal;
    public bool Bounces;
}

public struct FlashLight
{
    public Vector3 Position, Color;
    public float Radius, Age, Life;
}

/// <summary>
/// The fight's translucent effects: a small pool of particles and brief lights. Study 2's effects engine
/// (emitters, batches, sorting, lit smoke) is what a game would use; this is just enough of it to judge a
/// blow by, in one unsorted draw.
/// </summary>
public sealed class VfxStore
{
    private const int MaxParticles = 3000, MaxLights = 24;
    public readonly VfxParticle[] Particles = new VfxParticle[MaxParticles];
    public int Count;
    public readonly FlashLight[] Lights = new FlashLight[MaxLights];
    public int LightCount;
    private XorShiftRandom _random = new(99);

    public float Next(float from, float to) => from + (to - from) * _random.NextSingle();

    public Vector3 NextDirection()
    {
        var z = Next(-1f, 1f);
        var angle = Next(0f, MathHelper.TwoPi);
        var r = MathF.Sqrt(1f - z * z);
        return new Vector3(r * MathF.Cos(angle), z, r * MathF.Sin(angle));
    }

    public void Add(in VfxParticle particle)
    {
        if (Count < MaxParticles)
            Particles[Count++] = particle;
    }

    public void AddLight(Vector3 position, Vector3 color, float radius, float life)
    {
        if (LightCount < MaxLights)
            Lights[LightCount++] = new FlashLight { Position = position, Color = color, Radius = radius, Life = life };
    }

    public void Clear() => Count = LightCount = 0;

    public void Update(float dt)
    {
        for (int i = 0; i < Count;)
        {
            ref var p = ref Particles[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                p = Particles[--Count];
                continue;
            }
            p.Velocity.Y -= p.Gravity * dt;
            p.Velocity *= MathF.Exp(-p.Drag * dt);
            p.Position += p.Velocity * dt;
            if (p.Bounces && p.Position.Y < 0.02f && p.Velocity.Y < 0f)
            {
                p.Position.Y = 0.02f;
                p.Velocity = new Vector3(p.Velocity.X * 0.6f, p.Velocity.Y * -0.4f, p.Velocity.Z * 0.6f);
            }
            ++i;
        }
        for (int i = 0; i < LightCount;)
        {
            ref var light = ref Lights[i];
            light.Age += dt;
            if (light.Age >= light.Life)
                light = Lights[--LightCount];
            else
                ++i;
        }
    }

    public void AddLightsTo(LightList list)
    {
        for (int i = 0; i < LightCount; ++i)
        {
            ref var light = ref Lights[i];
            var left = 1f - light.Age / light.Life;
            list.Add(light.Position, light.Color * (left * left), light.Radius);
        }
    }
}

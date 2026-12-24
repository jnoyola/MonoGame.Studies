using Microsoft.Xna.Framework;
using Study2.Game.Particles;
using Study2.Game.Rendering;

namespace Study2.Game.Vfx;

/// <summary>
/// A point light cast by an effect: a colour and radius, intensity over its life, and optional
/// flicker. Cf. Niagara's Light Renderer and Unity's Particle System Lights module (intensity and range
/// over lifetime).
/// </summary>
public sealed record EffectLightDefinition
{
    /// <summary>RGB times intensity (may exceed 1).</summary>
    public required Vector3 Color { get; init; }

    /// <summary>Distance at which the light reaches zero.</summary>
    public required float Radius { get; init; }

    /// <summary>Seconds from start to end; 0 = lit until stopped (attached or looping lights).</summary>
    public float Lifetime { get; init; }

    /// <summary>Intensity multiplier over normalized life (constant when <see cref="Lifetime"/> is 0).</summary>
    public FloatCurve Intensity { get; init; } = 1f;

    /// <summary>Fraction of the intensity that flickers (0 = steady).</summary>
    public float Flicker { get; init; }

    /// <summary>Flicker rate, in noise cells per second.</summary>
    public float FlickerFrequency { get; init; } = 6f;
}

/// <summary>Runtime state of one <see cref="EffectLightDefinition"/>. A plain struct: no allocation.</summary>
public struct EffectLight(EffectLightDefinition definition, float seed = 0f)
{
    public readonly EffectLightDefinition Definition = definition;
    private readonly float _seed = seed;
    private float _age;

    public Vector3 Position;
    public bool IsLit { get; private set; }

    public void Start(Vector3 position)
    {
        Position = position;
        _age = 0f;
        IsLit = true;
    }

    public void Stop() => IsLit = false;

    public void Update(float deltaTime)
    {
        if (!IsLit)
            return;
        _age += deltaTime;
        if (Definition.Lifetime > 0f && _age >= Definition.Lifetime)
            IsLit = false;
    }

    /// <summary>Adds this light to the frame's lights if it is lit.</summary>
    public readonly void AddTo(PointLightList lights)
    {
        if (!IsLit)
            return;
        var d = Definition;
        var intensity = d.Lifetime > 0f ? d.Intensity.Evaluate(MathF.Min(_age / d.Lifetime, 1f)) : d.Intensity.Evaluate(0f);
        if (d.Flicker > 0f)
        {
            // Smooth noise in [-1, 1] over time: a flicker, not a strobe.
            var n = Noise.Value(new Vector3(_age * d.FlickerFrequency, _seed, 0.5f));
            intensity *= 1f + d.Flicker * n;
        }
        if (intensity > 0f)
            lights.Add(new PointLight(Position, d.Color * intensity, d.Radius));
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <param name="Position">World position.</param>
/// <param name="Color">RGB times intensity (may exceed 1).</param>
/// <param name="Radius">Distance at which the light reaches zero.</param>
public readonly record struct PointLight(Vector3 Position, Vector3 Color, float Radius);

/// <summary>
/// This frame's point lights, shaded forward: every lit material evaluates all of them, up to
/// <see cref="Capacity"/> (cf. Unity URP Forward's per-object additional-light limit). Effects add
/// their lights each frame; when the list is full, the brightest are kept. No per-frame allocation.
/// Falloff is Unreal's windowed inverse square (Karis, "Real Shading in Unreal Engine 4", SIGGRAPH
/// 2013), in LightingFunctions.fxh.
/// </summary>
public sealed class PointLightList
{
    /// <summary>Matches MAX_POINT_LIGHTS in Lighting.fxh.</summary>
    public const int Capacity = 8;

    private readonly Vector4[] _positionRadius = new Vector4[Capacity];
    private readonly Vector4[] _color = new Vector4[Capacity];

    public int Count { get; private set; }

    public void Clear()
    {
        Array.Clear(_positionRadius);
        Array.Clear(_color);
        Count = 0;
    }

    public void Add(in PointLight light)
    {
        var slot = Count;
        if (slot == Capacity)
        {
            // Full: replace the dimmest light if this one is brighter.
            slot = 0;
            for (int i = 1; i < Capacity; ++i)
                if (Brightness(_color[i]) < Brightness(_color[slot]))
                    slot = i;
            if (Brightness(_color[slot]) >= MathF.Max(light.Color.X, MathF.Max(light.Color.Y, light.Color.Z)))
                return;
        }
        else
        {
            ++Count;
        }
        _positionRadius[slot] = new Vector4(light.Position, MathF.Max(light.Radius, 1e-3f));
        _color[slot] = new Vector4(light.Color, 0f);
    }

    /// <summary>Sets the light arrays on an effect that declares them (LIGHTING_PARAMETERS).</summary>
    public void Apply(Effect effect)
    {
        effect.Parameters["PointLightPositionRadius"]?.SetValue(_positionRadius);
        effect.Parameters["PointLightColor"]?.SetValue(_color);
    }

    private static float Brightness(Vector4 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z));
}

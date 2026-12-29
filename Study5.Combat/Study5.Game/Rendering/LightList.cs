using Microsoft.Xna.Framework;

namespace Study5.Game.Rendering;

/// <summary>The point lights of a frame: the braziers, then the brightest of what is flashing.</summary>
public sealed class LightList
{
    public const int Max = 8;
    /// <summary>Position, and one over the radius.</summary>
    public readonly Vector4[] Position = new Vector4[Max];
    public readonly Vector3[] Color = new Vector3[Max];
    public int Count;

    public void Clear()
    {
        Count = 0;
        Array.Clear(Color);
    }

    /// <summary>Adds a light, in place of the faintest one if there is no room.</summary>
    public void Add(Vector3 position, Vector3 color, float radius)
    {
        var slot = Count;
        if (Count == Max)
        {
            slot = -1;
            var faintest = color.LengthSquared();
            for (int i = 0; i < Max; ++i)
            {
                if (Color[i].LengthSquared() < faintest)
                {
                    faintest = Color[i].LengthSquared();
                    slot = i;
                }
            }
            if (slot < 0)
                return;
        }
        else
            ++Count;
        Position[slot] = new Vector4(position, 1f / radius);
        Color[slot] = color;
    }
}

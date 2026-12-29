using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study6.Game.Rendering;

/// <summary>Makes textures of patterns computed in code.</summary>
public static class PatternTexture
{
    /// <summary>A square image and every smaller one down to a pixel, each the average of the one before.</summary>
    public static Color[][] Mipmaps(Color[] pixels)
    {
        var levels = new List<Color[]> { pixels };
        for (int size = SideOf(pixels) / 2; size >= 1; size /= 2)
        {
            var above = levels[^1];
            var level = new Color[size * size];
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    var i = y * 2 * size * 2 + x * 2;
                    Color a = above[i], b = above[i + 1], c = above[i + size * 2], d = above[i + size * 2 + 1];
                    level[y * size + x] = new Color((a.R + b.R + c.R + d.R + 2) / 4, (a.G + b.G + c.G + d.G + 2) / 4,
                        (a.B + b.B + c.B + d.B + 2) / 4, (a.A + b.A + c.A + d.A + 2) / 4);
                }
            }
            levels.Add(level);
        }
        return [.. levels];
    }

    public static Texture2D Create(GraphicsDevice device, Color[][] mipmaps)
    {
        var side = SideOf(mipmaps[0]);
        var texture = new Texture2D(device, side, side, true, SurfaceFormat.Color);
        for (int level = 0; level < mipmaps.Length; ++level)
            texture.SetData(level, null, mipmaps[level], 0, mipmaps[level].Length);
        return texture;
    }

    private static int SideOf(Color[] square) => (int)MathF.Round(MathF.Sqrt(square.Length));
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Study4.ContentFramework.Models;

namespace Study4.Content.Processors;

/// <summary>
/// Packs a folder of tileable greyscale pictures, one to a colour channel, with mipmaps. Each is levelled, so
/// that its median is middle grey and its range is full: a scan dropped in needs no preparing, and every
/// material responds alike to a strength.
/// </summary>
public static class MaterialPacker
{
    private const int Size = 512;

    public static (string[] Names, byte[][][] Textures) Pack(string folder, ContentProcessorContext context)
    {
        var files = Directory.GetFiles(folder, "*.png").Order(StringComparer.Ordinal).ToArray();
        if (files.Length > UiAtlas.MaterialTextures * 4)
            throw new InvalidContentException($"The UI has room for {UiAtlas.MaterialTextures * 4} materials.");
        var textures = new byte[UiAtlas.MaterialTextures][];
        for (int t = 0; t < textures.Length; ++t)
            textures[t] = new byte[Size * Size * 4];
        for (int m = 0; m < files.Length; ++m)
        {
            context.AddDependency(Path.GetFullPath(files[m]));
            var texture = new TextureImporter().Import(files[m], null!);
            texture.ConvertBitmapType(typeof(PixelBitmapContent<Color>));
            var bitmap = (PixelBitmapContent<Color>)texture.Faces[0][0];
            if (bitmap.Width != Size || bitmap.Height != Size)
                throw new InvalidContentException($"{files[m]} must be {Size} by {Size} pixels.");
            var grey = new byte[Size * Size];
            for (int i = 0; i < grey.Length; ++i)
                grey[i] = bitmap.GetPixel(i % Size, i / Size).G;
            Level(grey);
            for (int i = 0; i < grey.Length; ++i)
                textures[m / 4][i * 4 + m % 4] = grey[i];
        }
        return ([.. files.Select(f => Path.GetFileNameWithoutExtension(f)!)], [.. textures.Select(Mipmaps)]);
    }

    /// <summary>Stretches each half of the range from the median, leaving out the most extreme pixels.</summary>
    private static void Level(byte[] grey)
    {
        var sorted = (byte[])grey.Clone();
        Array.Sort(sorted);
        float low = sorted[sorted.Length / 100], middle = sorted[sorted.Length / 2], high = sorted[sorted.Length - 1 - sorted.Length / 100];
        for (int i = 0; i < grey.Length; ++i)
        {
            var g = grey[i];
            var level = g < middle ? 0.5f * (g - low) / MathF.Max(1f, middle - low) : 0.5f + 0.5f * (g - middle) / MathF.Max(1f, high - middle);
            grey[i] = (byte)MathF.Round(Math.Clamp(level, 0f, 1f) * 255f);
        }
    }

    private static byte[][] Mipmaps(byte[] full)
    {
        var levels = new List<byte[]> { full };
        for (int size = Size / 2; size > 0; size /= 2)
        {
            var above = levels[^1];
            var level = new byte[size * size * 4];
            for (int i = 0; i < level.Length; ++i)
            {
                var (x, y, c) = (i / 4 % size, i / 4 / size, i % 4);
                int At(int dx, int dy) => above[((y * 2 + dy) * size * 2 + x * 2 + dx) * 4 + c];
                level[i] = (byte)((At(0, 0) + At(1, 0) + At(0, 1) + At(1, 1) + 2) / 4);
            }
            levels.Add(level);
        }
        return [.. levels];
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>
/// The tiling texture of each surface, made in code: normal, relief and tone in one texture, coloured by
/// the world's palette, so a surface costs one sample and a world's colours can change freely. Authored
/// textures fit the same way: pack their normal XY, height and luminance.
/// </summary>
public sealed class SurfacePatterns : IDisposable
{
    private const int Size = 512;

    public readonly Texture2D[] Textures = new Texture2D[Surface.Count];

    /// <summary>Metres each surface's texture spans.</summary>
    public static readonly float[] Repeat = [4.5f, 5f, 5f, 6f, 4f, 11f, 9f, 3.6f];

    public SurfacePatterns(GraphicsDevice device, PatternKind kind)
    {
        var levels = new Color[Surface.Count][][];
        Parallel.For(0, Surface.Count, s => levels[s] = PatternTexture.Mipmaps(Pattern(s, kind)));
        for (int s = 0; s < Surface.Count; ++s)
            Textures[s] = PatternTexture.Create(device, levels[s]);
    }

    private static Color[] Pattern(int surface, PatternKind kind)
    {
        var relief = new float[Size * Size];
        var tone = new float[Size * Size];
        for (int y = 0; y < Size; ++y)
        {
            for (int x = 0; x < Size; ++x)
            {
                float u = x / (float)Size, v = y / (float)Size;
                var (h, t) = kind switch
                {
                    PatternKind.Natural => Natural(surface, u, v),
                    PatternKind.Brushed => Brushed(surface, u, v),
                    _ => (0.5f, 0.5f),
                };
                relief[y * Size + x] = Math.Clamp(h, 0f, 1f);
                tone[y * Size + x] = Math.Clamp(t, 0f, 1f);
            }
        }
        // Relief this deep, as a share of the texture's width.
        var depth = surface switch { Surface.Rock => 0.05f, Surface.Gravel => 0.028f, Surface.Path => 0.014f, Surface.Snow => 0.008f, _ => 0.016f };
        var pixels = new Color[Size * Size];
        for (int y = 0; y < Size; ++y)
        {
            for (int x = 0; x < Size; ++x)
            {
                float At(int dx, int dy) => relief[((y + dy) & (Size - 1)) * Size + ((x + dx) & (Size - 1))];
                var slopeX = (At(-1, 0) - At(1, 0)) * depth * Size * 0.5f;
                var slopeY = (At(0, -1) - At(0, 1)) * depth * Size * 0.5f;
                var length = MathF.Sqrt(1f + slopeX * slopeX + slopeY * slopeY);
                pixels[y * Size + x] = new Color(slopeX / length * 0.5f + 0.5f, slopeY / length * 0.5f + 0.5f,
                    relief[y * Size + x], tone[y * Size + x]);
            }
        }
        return pixels;
    }

    private static (float Relief, float Tone) Natural(int surface, float u, float v)
    {
        float Fbm(int wrap, int octaves, int seed) => Noise.FbmTiled(u * wrap, v * wrap, wrap, octaves, seed) * 0.5f + 0.5f;
        switch (surface)
        {
            case Surface.Grass:
            case Surface.Meadow:
            {
                // Tufts, with blades streaking across them.
                var tufts = 1f - Noise.Cells(u * 26f, v * 26f, 3 + surface, 26).F1;
                var blades = Noise.PerlinTiled(u * 120f + Fbm(8, 2, 5) * 6f, v * 40f, 40 * 3, 7) * 0.5f + 0.5f;
                var h = tufts * 0.55f + blades * 0.45f;
                return (h, h * 0.75f + Fbm(6, 4, 9 + surface) * 0.6f - 0.18f);
            }
            case Surface.Dirt:
            {
                var clods = Fbm(12, 5, 21);
                var (f1, _, id) = Noise.Cells(u * 34f, v * 34f, 22, 34);
                var pebble = (id & 7) < 2 ? MathF.Max(0f, 1f - f1 * 3f) : 0f;
                return (clods * 0.7f + pebble * 0.4f, Fbm(7, 5, 23) * 0.9f + pebble * 0.35f);
            }
            case Surface.Sand:
            {
                var bend = Fbm(5, 3, 31) * 5f;
                var ripple = MathF.Sin((v * 26f + bend) * MathF.Tau) * 0.5f + 0.5f;
                ripple = MathF.Pow(ripple, 1.5f);
                return (ripple * 0.75f + Fbm(64, 2, 33) * 0.25f, ripple * 0.3f + Fbm(90, 2, 35) * 0.5f + Fbm(5, 3, 36) * 0.25f);
            }
            case Surface.Gravel:
            {
                var (a1, a2, idA) = Noise.Cells(u * 18f, v * 18f, 41, 18);
                var (b1, b2, idB) = Noise.Cells(u * 44f, v * 44f, 42, 44);
                var big = Noise.SmoothStep(0.02f, 0.35f, a2 - a1) * ((idA & 3) != 0 ? 1f : 0f);
                var small = Noise.SmoothStep(0.02f, 0.3f, b2 - b1) * 0.6f;
                var h = MathF.Max(big, small);
                var shade = big >= small ? (idA >> 8 & 255) / 255f : (idB >> 8 & 255) / 255f;
                return (h, 0.15f + h * 0.4f + shade * 0.45f);
            }
            case Surface.Rock:
            {
                // Bedding across, joints down, and weathering over both.
                var bend = Fbm(3, 4, 51);
                var beds = Noise.PerlinTiled(u * 3f, v * 18f + bend * 3f, 18, 52) * 0.5f + 0.5f;
                var weather = Fbm(8, 6, 54);
                var (e1, e2, _) = Noise.Cells(u * 5f + bend * 0.9f, v * 5f + weather * 0.8f, 55, 5);
                var crack = Noise.SmoothStep(0f, 0.09f, e2 - e1);
                var h = (beds * 0.4f + weather * 0.6f) * (0.78f + 0.22f * crack);
                return (h, h * 0.9f + Fbm(5, 5, 56) * 0.35f - 0.1f);
            }
            case Surface.Snow:
            {
                var drift = Fbm(5, 4, 61);
                return (drift, 0.45f + drift * 0.4f + Fbm(100, 1, 63) * 0.15f);
            }
            default:
            {
                // Trodden earth with small stones worn into it.
                var (p1, p2, id) = Noise.Cells(u * 30f, v * 30f, 71, 30);
                var stone = (id & 7) < 3 ? Noise.SmoothStep(0.05f, 0.4f, p2 - p1) : 0f;
                var trodden = Fbm(6, 6, 72);
                return (stone * 0.4f + trodden * 0.6f, trodden * 0.85f + stone * (0.1f + ((id >> 8) & 255) / 255f * 0.3f) + 0.02f);
            }
        }
    }

    /// <summary>Overlapping dabs, each of one tone, stretched along the surface's grain.</summary>
    private static (float Relief, float Tone) Brushed(int surface, float u, float v)
    {
        var (across, along) = surface switch
        {
            Surface.Rock => (5, 16),
            Surface.Sand or Surface.Snow => (6, 12),
            Surface.Path or Surface.Gravel => (11, 11),
            _ => (13, 8),
        };
        var bend = Noise.FbmTiled(u * 4f, v * 4f, 4, 3, 81 + surface) * 0.6f;
        // Cells wrap by the larger count; two layers of dabs.
        float Dab(int x, int y, int seed)
        {
            float px = u * x + bend, py = v * y + bend;
            int xi = (int)MathF.Floor(px), yi = (int)MathF.Floor(py);
            float best = 9f, tone = 0f;
            for (int j = -1; j <= 1; ++j)
            {
                for (int i = -1; i <= 1; ++i)
                {
                    var h = Noise.Hash(((xi + i) % x + x) % x, ((yi + j) % y + y) % y, seed);
                    var dx = xi + i + (h & 0xFFFF) / 65535f - px;
                    var dy = yi + j + (h >> 16) / 65535f - py;
                    var d = dx * dx + dy * dy;
                    if (d < best)
                    {
                        best = d;
                        tone = (h * 2654435761u >> 16 & 0xFFFF) / 65535f;
                    }
                }
            }
            return tone;
        }
        var t = Dab(across, along, 91 + surface) * 0.55f + Dab(across * 2, along * 2, 95 + surface) * 0.45f;
        return (0.3f + t * 0.5f, t);
    }

    /// <summary>Soft noise of four kinds, for clouds, waves and variation; tiles.</summary>
    public static Texture2D NoiseMap(GraphicsDevice device)
    {
        const int n = 256;
        var pixels = new Color[n * n];
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; ++x)
            {
                float u = x / (float)n, v = y / (float)n;
                float Channel(int wrap, int octaves, int seed) => Math.Clamp(Noise.FbmTiled(u * wrap, v * wrap, wrap, octaves, seed) * 0.95f + 0.5f, 0f, 1f);
                pixels[y * n + x] = new Color(Channel(4, 6, 1), Channel(6, 5, 2), Channel(9, 4, 3), Channel(16, 3, 4));
            }
        });
        return PatternTexture.Create(device, PatternTexture.Mipmaps(pixels));
    }

    public void Dispose()
    {
        foreach (var texture in Textures)
            texture.Dispose();
    }
}

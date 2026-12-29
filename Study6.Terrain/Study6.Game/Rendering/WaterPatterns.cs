using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Rendering;

/// <summary>
/// Water's own tiling texture, made in code: the slope of small waves, the light they gather on the bottom,
/// and foam. The waves are a sum of many sines round the wind (what a Tessendorf spectrum is, without the
/// transform); the light is found by sending a grid of rays down through them and counting where they land.
/// </summary>
public static class WaterPatterns
{
    private const int Size = 512;

    private struct Wave
    {
        public int X, Y;
        public float Slope, Phase;
    }

    public static Texture2D Create(GraphicsDevice device)
    {
        var random = new Random(6);
        var waves = new Wave[56];
        for (int w = 0; w < waves.Length; ++w)
        {
            // Whole waves across the tile, so that it repeats.
            var count = 3f * MathF.Pow(11f, w / (waves.Length - 1f));
            var angle = 0.6f + (random.NextSingle() + random.NextSingle() - 1f) * 1.9f;
            waves[w] = new Wave
            {
                X = (int)MathF.Round(MathF.Cos(angle) * count),
                Y = (int)MathF.Round(MathF.Sin(angle) * count),
                Slope = 0.075f * MathF.Pow(count / 3f, -0.25f),
                Phase = random.NextSingle() * MathF.Tau,
            };
        }

        Vector2 SlopeAt(float u, float v, int from, int to)
        {
            var slope = Vector2.Zero;
            for (int w = from; w < to; ++w)
            {
                ref var wave = ref waves[w];
                var length = MathF.Sqrt(wave.X * wave.X + wave.Y * wave.Y);
                slope += new Vector2(wave.X, wave.Y) * (wave.Slope / length * MathF.Cos(MathF.Tau * (u * wave.X + v * wave.Y) + wave.Phase));
            }
            return slope;
        }

        var slopes = new Vector2[Size * Size];
        var landing = new Vector2[Size * Size];
        Parallel.For(0, Size, y =>
        {
            for (int x = 0; x < Size; ++x)
            {
                float u = x / (float)Size, v = y / (float)Size;
                // Only the longer waves focus light; the finest would blur it.
                var longer = SlopeAt(u, v, 0, 26);
                slopes[y * Size + x] = longer + SlopeAt(u, v, 26, waves.Length);
                landing[y * Size + x] = new Vector2(x, y) - longer * (Size * 0.085f);
            }
        });

        var light = Gather(landing);
        var foam = Foam();
        var pixels = new Color[Size * Size];
        for (int i = 0; i < pixels.Length; ++i)
            pixels[i] = new Color(slopes[i].X * 0.5f + 0.5f, slopes[i].Y * 0.5f + 0.5f, light[i] * 0.25f, foam[i]);

        return PatternTexture.Create(device, PatternTexture.Mipmaps(pixels));
    }

    /// <summary>Spreads one unit of light from every texel's square of water over the square it lands in; 1 is even light.</summary>
    private static float[] Gather(Vector2[] landing)
    {
        const int split = 3;
        var light = new float[Size * Size];
        for (int y = 0; y < Size; ++y)
        {
            for (int x = 0; x < Size; ++x)
            {
                // Neighbours across the tile's edge land a tile away.
                Vector2 At(int dx, int dy)
                {
                    int nx = x + dx, ny = y + dy;
                    return landing[(ny & (Size - 1)) * Size + (nx & (Size - 1))] + new Vector2(nx & ~(Size - 1), ny & ~(Size - 1));
                }
                Vector2 a = At(0, 0), b = At(1, 0), c = At(0, 1), d = At(1, 1);
                for (int k = 0; k < split * split; ++k)
                {
                    float s = (k % split + 0.5f) / split, t = (k / split + 0.5f) / split;
                    var p = Vector2.Lerp(Vector2.Lerp(a, b, s), Vector2.Lerp(c, d, s), t);
                    int px = (int)MathF.Floor(p.X), py = (int)MathF.Floor(p.Y);
                    float fx = p.X - px, fy = p.Y - py;
                    void Add(int qx, int qy, float amount) => light[(qy & (Size - 1)) * Size + (qx & (Size - 1))] += amount / (split * split);
                    Add(px, py, (1f - fx) * (1f - fy));
                    Add(px + 1, py, fx * (1f - fy));
                    Add(px, py + 1, (1f - fx) * fy);
                    Add(px + 1, py + 1, fx * fy);
                }
            }
        }
        return light;
    }

    /// <summary>
    /// Lace: walls of bubbles of several sizes. Ranked, so that a texel's value is the share of foam it takes to
    /// appear: half cover shows exactly half of it.
    /// </summary>
    private static float[] Foam()
    {
        var walls = new float[Size * Size];
        Parallel.For(0, Size, y =>
        {
            for (int x = 0; x < Size; ++x)
            {
                float u = x / (float)Size, v = y / (float)Size;
                var bendX = Noise.FbmTiled(u * 5f, v * 5f, 5, 3, 21) * 0.05f;
                var bendY = Noise.FbmTiled(u * 5f, v * 5f, 5, 3, 22) * 0.05f;
                float Wall(int cells, int seed)
                {
                    var (f1, f2, _) = Noise.Cells((u + bendX + 1f) * cells, (v + bendY + 1f) * cells, seed, cells);
                    return 1f - Math.Clamp((f2 - f1) * 1.6f, 0f, 1f);
                }
                walls[y * Size + x] = Wall(7, 31) * 0.8f + Wall(16, 32) * 0.55f + Wall(38, 33) * 0.3f
                    + Noise.FbmTiled(u * 4f, v * 4f, 4, 4, 23) * 0.7f;
            }
        });
        var order = new int[walls.Length];
        for (int i = 0; i < order.Length; ++i)
            order[i] = i;
        Array.Sort(walls, order);
        var foam = new float[order.Length];
        for (int i = 0; i < order.Length; ++i)
            foam[order[i]] = i / (float)(order.Length - 1);
        return foam;
    }
}

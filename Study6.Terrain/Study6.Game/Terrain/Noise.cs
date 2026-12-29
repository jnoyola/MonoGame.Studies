using System.Runtime.CompilerServices;

namespace Study6.Game.Terrain;

/// <summary>
/// Seeded noise as pure functions of position: the same point always gives the same value, whichever
/// thread, tile or level of detail asks, which is what lets the terrain be evaluated anywhere on demand.
/// Gradient noise after Perlin, "Improving Noise" (SIGGRAPH 2002).
/// </summary>
public static class Noise
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ (uint)seed * 0xC2B2AE3Du;
            h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
            h = (h ^ (h >> 12)) * 0x297A2D39u;
            return h ^ (h >> 15);
        }
    }

    /// <summary>A random value in 0..1 for a lattice point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Value(int x, int y, int seed) => (Hash(x, y, seed) >> 8) * (1f / 16777216f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Gradient(uint hash, float x, float y) => (hash & 7) switch
    {
        0 => x + y,
        1 => x - y,
        2 => -x + y,
        3 => -x - y,
        4 => x * 1.4142f,
        5 => -x * 1.4142f,
        6 => y * 1.4142f,
        _ => -y * 1.4142f,
    };

    /// <summary>Gradient noise, about -1..1, with features one unit apart.</summary>
    public static float Perlin(float x, float y, int seed)
    {
        var xi = (int)MathF.Floor(x);
        var yi = (int)MathF.Floor(y);
        var xf = x - xi;
        var yf = y - yi;
        var u = xf * xf * xf * (xf * (xf * 6f - 15f) + 10f);
        var v = yf * yf * yf * (yf * (yf * 6f - 15f) + 10f);
        var a = Gradient(Hash(xi, yi, seed), xf, yf);
        var b = Gradient(Hash(xi + 1, yi, seed), xf - 1f, yf);
        var c = Gradient(Hash(xi, yi + 1, seed), xf, yf - 1f);
        var d = Gradient(Hash(xi + 1, yi + 1, seed), xf - 1f, yf - 1f);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    /// <summary>Octaves of <see cref="Perlin"/>, each twice as fine and half as strong; about -1..1.</summary>
    public static float Fbm(float x, float y, int octaves, int seed, float gain = 0.5f)
    {
        var sum = 0f;
        var amplitude = 1f;
        var total = 0f;
        for (int i = 0; i < octaves; ++i)
        {
            sum += Perlin(x, y, seed + i * 101) * amplitude;
            total += amplitude;
            amplitude *= gain;
            // Rotated between octaves, so their lattices never line up into visible axes.
            (x, y) = (x * 1.6f + y * 1.2f + 17.3f, -x * 1.2f + y * 1.6f - 9.1f);
        }
        return sum / total;
    }

    /// <summary>Sharp crests where the noise crosses zero, 0..1 (Musgrave's ridged multifractal).</summary>
    public static float Ridged(float x, float y, int octaves, int seed)
    {
        var sum = 0f;
        var amplitude = 1f;
        var total = 0f;
        var weight = 1f;
        for (int i = 0; i < octaves; ++i)
        {
            var n = 1f - MathF.Min(1f, MathF.Abs(Perlin(x, y, seed + i * 101)) * 1.4f);
            n *= n * weight;
            weight = Math.Clamp(n * 1.8f, 0f, 1f);   // detail gathers on the crests, valleys stay smooth
            sum += n * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
            (x, y) = (x * 1.6f + y * 1.2f + 17.3f, -x * 1.2f + y * 1.6f - 9.1f);
        }
        return sum / total;
    }

    /// <summary>
    /// Distances to the nearest and second nearest of one random point per cell (Worley 1996), and the
    /// nearest point's hash. <paramref name="wrap"/> above zero repeats the cells, for tiling textures.
    /// </summary>
    public static (float F1, float F2, uint Id) Cells(float x, float y, int seed, int wrap = 0)
    {
        var xi = (int)MathF.Floor(x);
        var yi = (int)MathF.Floor(y);
        float f1 = 9f, f2 = 9f;
        uint id = 0;
        for (int j = -1; j <= 1; ++j)
        {
            for (int i = -1; i <= 1; ++i)
            {
                int cx = xi + i, cy = yi + j;
                var h = wrap > 0 ? Hash(Mod(cx, wrap), Mod(cy, wrap), seed) : Hash(cx, cy, seed);
                var dx = cx + (h & 0xFFFF) / 65535f - x;
                var dy = cy + (h >> 16) / 65535f - y;
                var d = dx * dx + dy * dy;
                if (d < f1)
                {
                    f2 = f1;
                    f1 = d;
                    id = h;
                }
                else if (d < f2)
                    f2 = d;
            }
        }
        return (MathF.Sqrt(f1), MathF.Sqrt(f2), id);
    }

    /// <summary><see cref="Perlin"/> that repeats every <paramref name="wrap"/> units, for tiling textures.</summary>
    public static float PerlinTiled(float x, float y, int wrap, int seed)
    {
        var xi = (int)MathF.Floor(x);
        var yi = (int)MathF.Floor(y);
        var xf = x - xi;
        var yf = y - yi;
        var u = xf * xf * xf * (xf * (xf * 6f - 15f) + 10f);
        var v = yf * yf * yf * (yf * (yf * 6f - 15f) + 10f);
        int x0 = Mod(xi, wrap), x1 = Mod(xi + 1, wrap), y0 = Mod(yi, wrap), y1 = Mod(yi + 1, wrap);
        var a = Gradient(Hash(x0, y0, seed), xf, yf);
        var b = Gradient(Hash(x1, y0, seed), xf - 1f, yf);
        var c = Gradient(Hash(x0, y1, seed), xf, yf - 1f);
        var d = Gradient(Hash(x1, y1, seed), xf - 1f, yf - 1f);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    public static float FbmTiled(float x, float y, int wrap, int octaves, int seed)
    {
        float sum = 0f, amplitude = 1f, total = 0f;
        for (int i = 0; i < octaves; ++i)
        {
            sum += PerlinTiled(x, y, wrap, seed + i * 101) * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
            x *= 2f;
            y *= 2f;
            wrap *= 2;
        }
        return sum / total;
    }

    public static float SmoothStep(float from, float to, float x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static int Mod(int a, int n) => (a % n + n) % n;
}

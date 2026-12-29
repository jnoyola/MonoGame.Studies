using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

/// <summary>
/// The whole world at a coarse spacing: heights, water, and what the erosion learned about them. Small
/// enough to keep in memory at any world size (4 MB for 4 km at 8 m), and the base every finer sample is
/// built from. Fill it from the simulation, or from an imported heightmap.
/// </summary>
public sealed class MacroMap(int resolution, float worldSize)
{
    public readonly int Resolution = resolution;
    public readonly float WorldSize = worldSize;
    public readonly float Cell = worldSize / resolution;
    public readonly float[] Height = new float[resolution * resolution];
    public readonly float[] Slope = new float[resolution * resolution];
    public readonly float[] Flow = new float[resolution * resolution];
    /// <summary>Lake levels, or <see cref="TerrainBlock.Dry"/>; spread a few cells past the shore.</summary>
    public readonly float[] Water = new float[resolution * resolution];

    /// <summary>1 in and around lakes, 0 away from them: where fine detail must leave the shore as it was simulated.</summary>
    public readonly float[] Shore = new float[resolution * resolution];

    /// <summary>Metres to the nearest coast of the sea, positive over the sea and negative over land; to about 300.</summary>
    public readonly float[] Coast = new float[resolution * resolution];

    public float Half => WorldSize * 0.5f;

    public static MacroMap FromHeights(float[] heights, int resolution, float worldSize)
    {
        var map = new MacroMap(resolution, worldSize);
        Array.Copy(heights, map.Height, heights.Length);
        Array.Fill(map.Water, TerrainBlock.Dry);
        map.ComputeSlopes();
        return map;
    }

    /// <summary>Reads a square 16-bit little-endian RAW heightmap, the format World Machine, Gaea, Unity and Unreal exchange.</summary>
    public static MacroMap FromRaw16(string path, float worldSize, float minHeight, float maxHeight)
    {
        var bytes = File.ReadAllBytes(path);
        var resolution = (int)MathF.Sqrt(bytes.Length / 2);
        if (resolution * resolution * 2 != bytes.Length)
            throw new InvalidDataException($"{path} isn't a square 16-bit RAW heightmap.");
        var heights = new float[resolution * resolution];
        for (int i = 0; i < heights.Length; ++i)
            heights[i] = minHeight + (maxHeight - minHeight) * BitConverter.ToUInt16(bytes, i * 2) / 65535f;
        return FromHeights(heights, resolution, worldSize);
    }

    public void ComputeSlopes()
    {
        var n = Resolution;
        for (int z = 0; z < n; ++z)
        {
            for (int x = 0; x < n; ++x)
            {
                var dx = Height[z * n + Math.Min(x + 1, n - 1)] - Height[z * n + Math.Max(x - 1, 0)];
                var dz = Height[Math.Min(z + 1, n - 1) * n + x] - Height[Math.Max(z - 1, 0) * n + x];
                Slope[z * n + x] = MathF.Sqrt(dx * dx + dz * dz) / (2f * Cell);
            }
        }
    }

    /// <summary>Fills <see cref="Shore"/>: whole for three cells past <see cref="Water"/>, gone by nine.</summary>
    public void ComputeShore()
    {
        var n = Resolution;
        const int far = 9;
        var distance = new float[n * n];
        for (int i = 0; i < distance.Length; ++i)
            distance[i] = Water[i] > TerrainBlock.Dry ? 0f : far;
        Spread(distance, 1f);
        for (int i = 0; i < distance.Length; ++i)
            Shore[i] = 1f - Noise.SmoothStep(3f, far, distance[i]);
    }

    /// <summary>Distances from the cells that have one to all others, by two sweeps over the grid (a chamfer transform).</summary>
    private void Spread(float[] distance, float cell)
    {
        var n = Resolution;
        for (int i = 0; i < n * n; ++i)
            Nearer(i, -1);
        for (int i = n * n - 1; i >= 0; --i)
            Nearer(i, 1);

        void Nearer(int i, int side)
        {
            int x = i % n, z = i / n;
            float best = distance[i];
            if (x + side >= 0 && x + side < n)
                best = MathF.Min(best, distance[i + side] + cell);
            if (z + side >= 0 && z + side < n)
            {
                best = MathF.Min(best, distance[i + side * n] + cell);
                if (x > 0)
                    best = MathF.Min(best, distance[i + side * n - 1] + 1.4142f * cell);
                if (x < n - 1)
                    best = MathF.Min(best, distance[i + side * n + 1] + 1.4142f * cell);
            }
            distance[i] = best;
        }
    }

    /// <summary>Fills <see cref="Coast"/> from the heights.</summary>
    public void ComputeCoast()
    {
        var n = Resolution;
        const float far = 300f;
        var distance = new float[n * n];
        for (int z = 0; z < n; ++z)
        {
            for (int x = 0; x < n; ++x)
            {
                var i = z * n + x;
                var sea = Height[i] < 0f;
                var beside = (x > 0 && Height[i - 1] < 0f != sea) || (x < n - 1 && Height[i + 1] < 0f != sea)
                    || (z > 0 && Height[i - n] < 0f != sea) || (z < n - 1 && Height[i + n] < 0f != sea);
                // The coast lies between these cells: the slope says where.
                distance[i] = beside ? MathF.Min(MathF.Abs(Height[i]) / MathF.Max(Slope[i], 0.02f), Cell) : far;
            }
        }
        Spread(distance, Cell);
        for (int i = 0; i < distance.Length; ++i)
            distance[i] = MathF.Min(distance[i], far) * (Height[i] < 0f ? 1f : -1f);
        // Rounded a little, so that waves bend round a cape instead of folding at it.
        for (int pass = 0; pass < 2; ++pass)
        {
            for (int z = 0; z < n; ++z)
            {
                for (int x = 0; x < n; ++x)
                {
                    int l = Math.Max(x - 1, 0), r = Math.Min(x + 1, n - 1), u = Math.Max(z - 1, 0) * n, d = Math.Min(z + 1, n - 1) * n, m = z * n;
                    Coast[m + x] = (distance[u + l] + distance[u + r] + distance[d + l] + distance[d + r]
                        + 2f * (distance[u + x] + distance[d + x] + distance[m + l] + distance[m + r]) + 4f * distance[m + x]) / 16f;
                }
            }
            Array.Copy(Coast, distance, Coast.Length);
        }
    }

    /// <summary>Distance to the coast, and the direction away from it.</summary>
    public Vector3 CoastAt(float x, float z)
    {
        var dx = Bilinear(Coast, x + Cell, z) - Bilinear(Coast, x - Cell, z);
        var dz = Bilinear(Coast, x, z + Cell) - Bilinear(Coast, x, z - Cell);
        var length = MathF.Max(MathF.Sqrt(dx * dx + dz * dz), 1e-3f);
        return new Vector3(Bilinear(Coast, x, z), dx / length, dz / length);
    }

    /// <summary>World position to grid coordinates; cell centres are samples.</summary>
    public float ToGrid(float world) => (world + Half) / Cell - 0.5f;
    public float ToWorld(float grid) => (grid + 0.5f) * Cell - Half;

    public float Bilinear(float[] channel, float x, float z)
    {
        var gx = Math.Clamp(ToGrid(x), 0f, Resolution - 1.001f);
        var gz = Math.Clamp(ToGrid(z), 0f, Resolution - 1.001f);
        int ix = (int)gx, iz = (int)gz;
        float fx = gx - ix, fz = gz - iz;
        var i = iz * Resolution + ix;
        var a = channel[i] + (channel[i + 1] - channel[i]) * fx;
        var b = channel[i + Resolution] + (channel[i + Resolution + 1] - channel[i + Resolution]) * fx;
        return a + (b - a) * fz;
    }

    /// <summary>Height with smooth slopes between the samples (Catmull-Rom).</summary>
    public float HeightAt(float x, float z)
    {
        var gx = Math.Clamp(ToGrid(x), 0f, Resolution - 1.001f);
        var gz = Math.Clamp(ToGrid(z), 0f, Resolution - 1.001f);
        int ix = (int)gx, iz = (int)gz;
        Weights(gx - ix, out var a0, out var a1, out var a2, out var a3);
        Weights(gz - iz, out var b0, out var b1, out var b2, out var b3);
        int x0 = Math.Max(ix - 1, 0), x2 = ix + 1, x3 = Math.Min(ix + 2, Resolution - 1);
        float Row(int row)
        {
            var r = Math.Clamp(row, 0, Resolution - 1) * Resolution;
            return Height[r + x0] * a0 + Height[r + ix] * a1 + Height[r + x2] * a2 + Height[r + x3] * a3;
        }
        return Row(iz - 1) * b0 + Row(iz) * b1 + Row(iz + 1) * b2 + Row(iz + 2) * b3;
    }

    private static void Weights(float t, out float w0, out float w1, out float w2, out float w3)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        w0 = 0.5f * (-t3 + 2f * t2 - t);
        w1 = 0.5f * (3f * t3 - 5f * t2 + 2f);
        w2 = 0.5f * (-3f * t3 + 4f * t2 + t);
        w3 = 0.5f * (t3 - t2);
    }
}

namespace Study6.Game.Terrain;

/// <summary>
/// The eight surfaces a world is made of. Rules, foliage and footsteps refer to the slot; what it looks
/// like (heather or savanna for <see cref="Grass"/>) is up to each world's palette and the visual style.
/// </summary>
public static class Surface
{
    public const int Grass = 0;
    public const int Meadow = 1;
    public const int Dirt = 2;
    public const int Sand = 3;
    public const int Gravel = 4;
    /// <summary>Drawn from the sides instead of from above, so cliffs don't smear.</summary>
    public const int Rock = 5;
    public const int Snow = 6;
    public const int Path = 7;
    public const int Count = 8;

    public static readonly string[] Names = ["Grass", "Meadow", "Dirt", "Sand", "Gravel", "Rock", "Snow", "Path"];
}

/// <summary>How a surface behaves underfoot, whatever it looks like.</summary>
public readonly record struct SurfaceTraits(float Speed, float Friction, float Softness, float Dust)
{
    /// <summary>By <see cref="Surface"/>: speed and grip multipliers, how deep feet sink (0..1), and dust raised.</summary>
    public static readonly SurfaceTraits[] All =
    [
        new(1f, 1f, 0f, 0f),
        new(1f, 1f, 0f, 0f),
        new(1f, 0.95f, 0.35f, 0.5f),
        new(0.86f, 0.75f, 0.85f, 0.8f),
        new(0.95f, 0.7f, 0.15f, 0.5f),
        new(1f, 1f, 0f, 0.1f),
        new(0.8f, 0.4f, 1f, 0.7f),
        new(1.08f, 1.1f, 0f, 0.3f),
    ];
}

/// <summary>
/// Where a surface lies: bands of slope, height and wetness with soft edges, broken up by noise. Rules
/// apply in order, each covering the ones before, like layers of paint (the auto-material of Unreal and
/// Gaea, kept as data).
/// </summary>
public sealed record SurfaceRule(int Surface)
{
    /// <summary>Degrees from level.</summary>
    public float SlopeFrom = -999f, SlopeTo = 999f, SlopeSoft = 6f;
    /// <summary>Metres above the sea.</summary>
    public float HeightFrom = -9999f, HeightTo = 9999f, HeightSoft = 4f;
    /// <summary>Metres the height band wanders with noise.</summary>
    public float HeightNoise;
    /// <summary>Wetness, 0..1.</summary>
    public float FlowFrom = -99f, FlowTo = 99f, FlowSoft = 0.1f;
    /// <summary>Covers only patches this share of the ground (1 everywhere), by large or small noise.</summary>
    public float Patches = 1f;
    public bool FinePatches;
    public float Strength = 1f;
}

/// <summary>Turns a block of terrain into surface weights by a world's rules, then roads, rivers and paint.</summary>
public sealed class SurfaceClassifier(SurfaceRule[] rules, int seed)
{
    /// <summary>
    /// The weights at a sample, adding up to 1. <paramref name="slope"/> is rise over run.
    /// </summary>
    public void Weigh(TerrainBlock block, int i, float x, float z, float slope, Span<float> weights)
    {
        weights.Clear();
        var degrees = MathF.Atan(slope) * (180f / MathF.PI);
        var h = block.Height[i];
        var flow = block.Flow[i];
        var broad = Noise.Fbm(x / 61f, z / 61f, 3, seed + 31);
        var fine = Noise.Perlin(x / 6.5f, z / 6.5f, seed + 37);
        degrees += fine * 3f;
        foreach (var rule in rules)
        {
            var coverage = rule.Strength
                * Band(degrees, rule.SlopeFrom, rule.SlopeTo, rule.SlopeSoft)
                * Band(h + (broad + fine * 0.25f) * rule.HeightNoise, rule.HeightFrom, rule.HeightTo, rule.HeightSoft)
                * Band(flow, rule.FlowFrom, rule.FlowTo, rule.FlowSoft);
            if (coverage <= 0f)
                continue;
            if (rule.Patches < 1f)
            {
                var noise = (rule.FinePatches ? fine * 0.7f + broad * 0.5f : broad + fine * 0.2f) * 0.9f + 0.5f;
                coverage *= Noise.SmoothStep(1f - rule.Patches - 0.09f, 1f - rule.Patches + 0.09f, noise);
            }
            Cover(weights, rule.Surface, coverage);
        }
        if (block.RiverBed[i] > 0f)
            Cover(weights, Surface.Gravel, block.RiverBed[i]);
        if (block.Road[i] > 0f)
            Cover(weights, Surface.Path, Math.Clamp(block.Road[i] * 1.4f + fine * 0.25f * block.Road[i], 0f, 1f));
        if (block.PaintStrength[i] > 0f)
            Cover(weights, block.PaintSurface[i], block.PaintStrength[i]);
    }

    private static void Cover(Span<float> weights, int surface, float coverage)
    {
        coverage = Math.Clamp(coverage, 0f, 1f);
        for (int s = 0; s < weights.Length; ++s)
            weights[s] *= 1f - coverage;
        weights[surface] += coverage;
    }

    private static float Band(float value, float from, float to, float soft)
        => Noise.SmoothStep(from - soft, from + soft, value) * (1f - Noise.SmoothStep(to - soft, to + soft, value));
}

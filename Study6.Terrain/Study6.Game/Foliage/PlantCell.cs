using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game.Foliage;

/// <summary>A square of the world's plants, or of its grass.</summary>
public sealed class PlantCell(int x, int z, float size)
{
    /// <summary>Blocks along a cell's side, each choosing its own level of detail.</summary>
    public const int Blocks = 4;
    public const int BlockCount = Blocks * Blocks;

    public readonly int X = x, Z = z;
    public readonly float Size = size;
    public Vector3 Origin => new(X * Size, 0f, Z * Size);
    /// <summary>Instances sorted by species, then block; <see cref="Starts"/> says where each begins.</summary>
    public PlantInstance[] Instances = [];
    public int Count;
    public readonly int[] Starts = new int[(int)Species.Count * BlockCount + 1];
    public float MinHeight, MaxHeight;
    public VertexBuffer? Buffer;
    public int Version, BuiltVersion = -1;
    public bool Building;

    public bool Built => BuiltVersion >= 0;
}

/// <summary>What placing plants needs to know, shared by its jobs.</summary>
public sealed class PlantingPlan(TerrainWorld world, VisualStyle style)
{
    public readonly TerrainWorld World = world;
    public readonly VisualStyle Style = style;
    /// <summary>The middle colour of each surface, linear, for grass to match.</summary>
    public readonly Vector3[] Ground = Array.ConvertAll(world.Recipe.Palette,
        c => (Atmosphere.Linear(style.Recolor(c.Low)) + Atmosphere.Linear(style.Recolor(c.High))) * 0.5f);
}

/// <summary>
/// Plants one cell on a background thread: every try of a rule's jittered grid is a pure function of its
/// place, so a cell always grows the same, whoever asks and whatever its neighbours do.
/// </summary>
public sealed class PlantCellBuild(PlantingPlan plan, bool grass) : IBackgroundJob
{
    private readonly TerrainBlock _block = new();
    private readonly List<(int Key, PlantInstance Instance)> _grown = [];
    private int _x0, _z0;
    private volatile bool _done;

    public PlantCell? Cell;
    public int Version;
    public PlantInstance[] Instances = [];
    public int Count;
    public readonly int[] Starts = new int[(int)Species.Count * PlantCell.BlockCount + 1];
    public float MinHeight, MaxHeight;
    public bool Done => _done;

    public void Begin(PlantCell cell)
    {
        Cell = cell;
        Version = cell.Version;
        _done = false;
    }

    public void Run()
    {
        try
        {
            _grown.Clear();
            var world = plan.World;
            var cell = Cell!;
            float left = cell.X * cell.Size, near = cell.Z * cell.Size;
            // On the finest mesh's own grid, so plants stand on the triangles that are drawn.
            _x0 = (int)MathF.Floor(left / world.Spacing) - 1;
            _z0 = (int)MathF.Floor(near / world.Spacing) - 1;
            var size = (int)MathF.Ceiling(cell.Size / world.Spacing) + 4;
            var centre = world.Map.HeightAt(left + cell.Size * 0.5f, near + cell.Size * 0.5f);
            if (centre > -30f)
            {
                world.Build(_block, _x0 * world.Spacing, _z0 * world.Spacing, world.Spacing, size);
                if (grass)
                    GrowGrass(cell, left, near);
                else
                    GrowPlants(cell, left, near);
            }
            Pack(cell);
        }
        finally
        {
            _done = true;
        }
    }

    private struct Spot
    {
        public float Height, SlopeX, SlopeZ, Slope;
        public int Sample;
    }

    private Spot Stand(float x, float z)
    {
        var spacing = plan.World.Spacing;
        float gx = x / spacing - _x0, gz = z / spacing - _z0;
        int cx = (int)gx, cz = (int)gz, n = _block.Size;
        float fx = gx - cx, fz = gz - cz;
        var i = cz * n + cx;
        float a = _block.Height[i], d = _block.Height[i + n + 1], sx, sz;
        if (fx >= fz)
        {
            var b = _block.Height[i + 1];
            sx = b - a;
            sz = d - b;
        }
        else
        {
            var c = _block.Height[i + n];
            sx = d - c;
            sz = c - a;
        }
        var spot = new Spot { Height = a + sx * fx + sz * fz, SlopeX = sx / spacing, SlopeZ = sz / spacing, Sample = i + (fx > 0.5f ? 1 : 0) + (fz > 0.5f ? n : 0) };
        spot.Slope = MathF.Sqrt(spot.SlopeX * spot.SlopeX + spot.SlopeZ * spot.SlopeZ);
        return spot;
    }

    private void GrowPlants(PlantCell cell, float left, float near)
    {
        var recipe = plan.World.Recipe;
        Span<float> weights = stackalloc float[Surface.Count];
        for (int r = 0; r < recipe.Scatter.Length; ++r)
        {
            var rule = recipe.Scatter[r];
            var seed = recipe.Seed + 1000 + r * 17;
            var steepest = MathF.Tan(rule.SlopeTo * MathF.PI / 180f);
            var tint = plan.Style.Recolor(rule.Tint).ToVector3();
            var leaves = SpeciesTraits.All[(int)rule.Species].Leaves;
            int x0 = (int)MathF.Floor(left / rule.Spacing), x1 = (int)MathF.Floor((left + cell.Size) / rule.Spacing);
            int z0 = (int)MathF.Floor(near / rule.Spacing), z1 = (int)MathF.Floor((near + cell.Size) / rule.Spacing);
            for (int iz = z0; iz <= z1; ++iz)
            {
                for (int ix = x0; ix <= x1; ++ix)
                {
                    var x = (ix + 0.08f + 0.84f * Noise.Value(ix, iz, seed)) * rule.Spacing;
                    var z = (iz + 0.08f + 0.84f * Noise.Value(ix, iz, seed + 1)) * rule.Spacing;
                    if (x < left || z < near || x >= left + cell.Size || z >= near + cell.Size)
                        continue;
                    var chance = rule.Density;
                    var grove = Noise.Fbm(x / rule.ClumpScale, z / rule.ClumpScale, 3, seed + 2);
                    chance *= 1f - rule.Clumping * (1f - Noise.SmoothStep(-0.12f, 0.22f, grove + rule.Cover));
                    var roll = Noise.Value(ix, iz, seed + 3);
                    if (roll >= chance * (1f + MathF.Max(0f, rule.Wetness)))
                        continue;
                    var spot = Stand(x, z);
                    var i = spot.Sample;
                    if (spot.Height < rule.HeightFrom || spot.Height > rule.HeightTo - grove * 25f || spot.Slope > steepest
                        || _block.Growth[i] < 0.6f || _block.Water[i] > spot.Height - 0.15f || _block.Hole[i])
                        continue;
                    plan.World.Surfaces.Weigh(_block, i, x, z, spot.Slope, weights);
                    var suits = 0f;
                    var ground = Vector3.Zero;
                    for (int s = 0; s < weights.Length; ++s)
                    {
                        suits += weights[s] * rule.On[s];
                        ground += plan.Ground[s] * weights[s];
                    }
                    if (roll >= chance * suits * (1f + rule.Wetness * _block.Flow[i]))
                        continue;

                    var scale = rule.ScaleFrom + (rule.ScaleTo - rule.ScaleFrom) * Noise.Value(ix, iz, seed + 4);
                    var inverse = rule.Tilt / MathF.Sqrt(1f + spot.Slope * spot.Slope);
                    float Stray(int k) => 1f + (Noise.Value(ix, iz, seed + 5 + k) - 0.5f) * 2f * rule.TintVariation;
                    var shade = Stray(0);
                    var color = new Color(tint.X * shade * Stray(1), tint.Y * shade, tint.Z * shade * Stray(2)) { A = (byte)(Noise.Value(ix, iz, seed + 8) * 255f) };
                    var sink = rule.Sink * scale * SpeciesTraits.All[(int)rule.Species].Height + (rule.Tilt > 0f ? 0f : spot.Slope * 0.3f * scale);
                    Grow(cell, rule.Species, new PlantInstance
                    {
                        Position = new Vector3(x - left, spot.Height - sink, z - near),
                        Scale = scale,
                        Turn = PlantInstance.PackTurn(Noise.Value(ix, iz, seed + 9) * MathF.Tau, -spot.SlopeX * inverse, -spot.SlopeZ * inverse),
                        Tint = color,
                        Tip = leaves ? FarColor(Atmosphere.Linear(color), ground) : color,
                    });
                }
            }
        }
    }

    /// <summary>
    /// What a plant's colour becomes far away: halfway to the ground's, so a forest belongs to its hill. Only so
    /// much lighter than the plant, or snow would turn trees white.
    /// </summary>
    private static Color FarColor(Vector3 own, Vector3 ground)
    {
        static float Light(Vector3 c) => c.X * 0.21f + c.Y * 0.72f + c.Z * 0.07f;
        ground *= MathF.Min(1f, Light(own) * 1.7f / MathF.Max(Light(ground), 0.001f));
        return Gamma(Vector3.Lerp(own, ground, 0.5f));
    }

    private void Grow(PlantCell cell, Species species, in PlantInstance instance)
    {
        var block = cell.Size / PlantCell.Blocks;
        int bx = Math.Min(PlantCell.Blocks - 1, (int)(instance.Position.X / block)), bz = Math.Min(PlantCell.Blocks - 1, (int)(instance.Position.Z / block));
        _grown.Add(((int)species * PlantCell.BlockCount + bz * PlantCell.Blocks + bx, instance));
    }

    private void GrowGrass(PlantCell cell, float left, float near)
    {
        var recipe = plan.World.Recipe;
        var grass = recipe.Grass;
        var density = grass.Density * plan.Style.GrassDensity;
        if (density <= 0f)
            return;
        var seed = recipe.Seed + 5000;
        var step = 1f / MathF.Sqrt(density);
        var tip = Atmosphere.Linear(plan.Style.Recolor(grass.Tip));
        Color flowerA = plan.Style.Recolor(grass.FlowerA), flowerB = plan.Style.Recolor(grass.FlowerB);
        Span<float> weights = stackalloc float[Surface.Count];
        int x0 = (int)MathF.Floor(left / step), x1 = (int)MathF.Floor((left + cell.Size) / step);
        int z0 = (int)MathF.Floor(near / step), z1 = (int)MathF.Floor((near + cell.Size) / step);
        for (int iz = z0; iz <= z1; ++iz)
        {
            for (int ix = x0; ix <= x1; ++ix)
            {
                var x = (ix + Noise.Value(ix, iz, seed)) * step;
                var z = (iz + Noise.Value(ix, iz, seed + 1)) * step;
                if (x < left || z < near || x >= left + cell.Size || z >= near + cell.Size)
                    continue;
                var spot = Stand(x, z);
                var i = spot.Sample;
                if (spot.Slope > 1f || _block.Growth[i] < 0.35f || _block.Water[i] > spot.Height - 0.1f || _block.Hole[i])
                    continue;
                plan.World.Surfaces.Weigh(_block, i, x, z, spot.Slope, weights);
                float suits = 0f;
                var ground = Vector3.Zero;
                for (int s = 0; s < weights.Length; ++s)
                {
                    suits += weights[s] * grass.On[s];
                    ground += plan.Ground[s] * weights[s];
                }
                if (Noise.Value(ix, iz, seed + 2) >= suits * 1.15f)
                    continue;
                var patch = Noise.Fbm(x / 14f, z / 14f, 3, seed + 3);
                var lush = 0.72f + 0.5f * Noise.Value(ix, iz, seed + 4) + patch * 0.45f;
                var inverse = 1f / MathF.Sqrt(1f + spot.Slope * spot.Slope);
                var top = Vector3.Lerp(ground * 1.25f, tip, grass.TipAmount * (0.75f + patch * 0.8f));
                var flower = Noise.Value(ix, iz, seed + 5) < grass.Flowers * (1f + patch * 5f);
                var tipColor = flower ? (Noise.Perlin(x / 25f, z / 25f, seed + 6) > 0f ? flowerA : flowerB) : Gamma(top);
                tipColor.A = (byte)(Noise.Value(ix, iz, seed + 7) * 120f);
                var baseColor = Gamma(ground * (0.92f + 0.16f * Noise.Value(ix, iz, seed + 8)));
                baseColor.A = (byte)(Noise.Value(ix, iz, seed + 9) * 255f);
                _grown.Add((unchecked((int)(Noise.Hash(ix, iz, seed + 10) >> 1)), new PlantInstance
                {
                    Position = new Vector3(x - left, spot.Height - 0.03f, z - near),
                    Scale = lush * (0.45f + 0.55f * suits) * (flower ? 1.2f : 1f),
                    Turn = PlantInstance.PackTurn(Noise.Value(ix, iz, seed + 11) * MathF.Tau, -spot.SlopeX * inverse, -spot.SlopeZ * inverse),
                    Tint = baseColor,
                    Tip = tipColor,
                }));
            }
        }
    }

    private static Color Gamma(Vector3 linear) => new(MathF.Pow(linear.X, 1f / 2.2f), MathF.Pow(linear.Y, 1f / 2.2f), MathF.Pow(linear.Z, 1f / 2.2f));

    private void Pack(PlantCell cell)
    {
        // Plants by species and block; grass shuffled, so any first share of it is an even thinning.
        _grown.Sort(static (a, b) => a.Key.CompareTo(b.Key));
        Count = _grown.Count;
        if (Instances.Length < Count)
            Instances = new PlantInstance[Count + Count / 4];
        MinHeight = float.MaxValue;
        MaxHeight = float.MinValue;
        for (int i = 0; i < Count; ++i)
        {
            Instances[i] = _grown[i].Instance;
            MinHeight = MathF.Min(MinHeight, Instances[i].Position.Y);
            MaxHeight = MathF.Max(MaxHeight, Instances[i].Position.Y);
        }
        if (grass)
            return;
        var next = 0;
        for (int key = 0; key < Starts.Length; ++key)
        {
            while (next < Count && _grown[next].Key < key)
                ++next;
            Starts[key] = next;
        }
        Starts[^1] = Count;
    }
}

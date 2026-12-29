using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;

namespace Study6.Game.Foliage;

public enum Species : byte { Pine, Oak, Birch, DeadTree, Cactus, Bush, Rock, Boulder, Count }

/// <summary>What a species is like apart from its mesh, at scale 1.</summary>
public sealed record SpeciesTraits(float Radius, float Height, float NearRange, float MiddleRange, float FarRange, bool Trunk, bool Solid, bool Leaves)
{
    public static readonly SpeciesTraits[] All =
    [
        new(2.6f, 11f, 36f, 120f, 2600f, true, true, true),     // Pine
        new(4.2f, 9.5f, 36f, 120f, 2600f, true, true, true),    // Oak
        new(2.4f, 10f, 36f, 120f, 2600f, true, true, true),     // Birch
        new(2.2f, 6.5f, 42f, 120f, 900f, true, true, false),     // DeadTree
        new(1.2f, 4.6f, 40f, 120f, 900f, true, true, true),     // Cactus
        new(1.1f, 1.2f, 30f, 80f, 320f, false, false, true),    // Bush
        new(0.9f, 0.9f, 30f, 90f, 380f, false, true, false),     // Rock
        new(3.4f, 3.6f, 60f, 200f, 1800f, false, true, false),   // Boulder
    ];
}

/// <summary>
/// The plants and rocks, modelled in code at three levels of detail in one of three forms: crowns of
/// separate leaves, smooth lumps, or flat facets. Colours are near white where the world tints them.
/// </summary>
public sealed class PlantMeshes : IDisposable
{
    public const int Levels = 3;

    private readonly PlantMesh[,] _meshes = new PlantMesh[(int)Species.Count, Levels];
    /// <summary>Grass clumps: seven curved blades, seven simple ones, four single triangles.</summary>
    public readonly PlantMesh[] Grass = new PlantMesh[Levels];
    /// <summary>Solid shapes, three corners a triangle, at scale 1; empty for what can be walked through.</summary>
    public static readonly Vector3[][] Solids = BuildSolids();

    public PlantMesh this[Species species, int level] => _meshes[(int)species, level];

    public PlantMeshes(GraphicsDevice device, PlantForm form)
    {
        for (int s = 0; s < (int)Species.Count; ++s)
        {
            for (int level = 0; level < Levels; ++level)
                _meshes[s, level] = Model((Species)s, form, level).Build(device);
        }
        for (int level = 0; level < Levels; ++level)
            Grass[level] = GrassClump(level).Build(device);
    }

    private static PlantBuilder Model(Species species, PlantForm form, int level)
    {
        var b = new PlantBuilder();
        var flat = form == PlantForm.Faceted;
        switch (species)
        {
            case Species.Pine:
                Pine(b, form, level);
                if (form == PlantForm.Leafy && level < 2)
                    Boughs(b, level == 0 ? 440 : 120);
                break;
            case Species.Oak:
                Tree(b, form, level, 5, new Color(104, 82, 62), [(new(0f, 6.6f, 0f), 2.9f), (new(1.9f, 5.4f, 0.7f), 1.9f), (new(-1.7f, 5.6f, -0.8f), 2f), (new(0.2f, 5.2f, 1.9f), 1.7f), (new(-0.5f, 7.8f, -0.4f), 1.9f)], 0.36f);
                break;
            case Species.Birch:
                Tree(b, form, level, 7, new Color(216, 212, 200), [(new(0f, 7.6f, 0f), 1.8f), (new(0.7f, 5.9f, 0.3f), 1.5f), (new(-0.6f, 5.2f, -0.4f), 1.35f), (new(0.1f, 9f, 0.1f), 1.1f)], 0.17f);
                break;
            case Species.DeadTree: DeadTree(b, flat, level); break;
            case Species.Cactus: Cactus(b, flat, level); break;
            case Species.Bush:
                if (form == PlantForm.Leafy && level < 2)
                    Crown(b, new Vector3(0f, 0.55f, 0f), 0.85f, level == 0 ? 190 : 50, level == 0 ? 0.13f : 0.27f, 3, 0.3f);
                else
                    b.Lump(new Vector3(0f, 0.5f, 0f), new Vector3(0.95f, 0.75f, 0.9f), level == 0 ? 2 : 2 - level, 0.3f, 1.5f, 3, flat, 0.15f, Leaves);
                break;
            case Species.Rock:
                b.Lump(new Vector3(0f, 0.25f, 0f), new Vector3(0.95f, 0.62f, 0.75f), 2 - Math.Min(level, 2), 0.42f, 1.3f, 11, flat || level > 1, 0f, Stone);
                break;
            case Species.Boulder:
                b.Lump(new Vector3(0f, 1.2f, 0f), new Vector3(3.2f, 2.5f, 2.7f), 3 - level, 0.5f, 1.15f, 17, flat || level > 1, 0f, Stone);
                break;
        }
        return b;
    }

    /// <summary>Lighter where the sky reaches.</summary>
    private static Color Leaves(Vector3 n) => Grey(0.72f + 0.28f * n.Y);
    private static Color Stone(Vector3 n) => Grey(0.8f + 0.2f * n.Y);
    private static Color Grey(float v)
    {
        var c = (byte)(Math.Clamp(v, 0f, 1f) * 255f);
        return new Color(c, c, c);
    }

    private static float Random(int i, int salt) => Noise.Value(i, salt, 777);

    private static void Pine(PlantBuilder b, PlantForm form, int level)
    {
        var bark = new Color(96, 74, 58);
        if (level < 2)
            b.Limb(Vector3.Zero, new Vector3(0f, 9.6f, 0f), 0.3f, 0.05f, level == 0 ? 7 : 4, bark, form == PlantForm.Faceted, 0f, 0.2f);
        var tiers = level == 0 ? 8 : level == 1 ? 5 : 2;
        var sides = level == 0 ? 11 : level == 1 ? 7 : 5;
        if (form == PlantForm.Faceted)
            (tiers, sides) = level switch { 0 => (5, 8), 1 => (4, 6), _ => (2, 5) };
        for (int t = 0; t < tiers; ++t)
        {
            var u = t / (float)tiers;
            var bottom = 1.7f + u * 8.2f;
            var top = MathF.Min(11.2f, bottom + 9.5f / tiers * 1.55f);
            var radius = (2.55f - u * 2.1f) * (0.92f + 0.16f * Random(t, 1));
            var tip = new Vector3(0f, top, 0f);
            var shade = 0.66f + 0.3f * u;
            if (form == PlantForm.Leafy)
                radius *= 0.8f;   // the boughs below reach past it
            for (int k = 0; k < sides; ++k)
            {
                // Boughs hang from the trunk; every other rim point draws in, which gives the ragged edge.
                Vector3 Rim(int i, float reach, float hang)
                {
                    var wobble = 0.86f + 0.28f * Random(t * 31 + i % sides, 2);
                    var angle = (i + t * 0.37f) * MathF.Tau / sides;
                    return new Vector3(MathF.Cos(angle) * radius * reach * wobble, bottom - hang * wobble, MathF.Sin(angle) * radius * reach * wobble);
                }
                Vector3 a = Rim(k, 1f, 0.35f), c = Rim(k + 1, 1f, 0.35f);
                var middle = (a + c) * 0.5f * new Vector3(0.74f, 1f, 0.74f) + Vector3.Up * 0.28f;
                middle.Y = (a.Y + c.Y) * 0.5f + 0.28f;
                var outward = Vector3.Normalize(new Vector3(middle.X, radius * 0.75f, middle.Z));
                if (form == PlantForm.Faceted || level == 2)
                {
                    b.Facet(tip, a, c, Grey(shade + 0.1f * Random(t * 7 + k, 3)), 0.25f + u * 0.4f);
                    if (level < 2)
                        b.Facet(new Vector3(0f, bottom + 0.25f, 0f), c, a, Grey(shade * 0.6f), 0.25f);
                    continue;
                }
                Vector3 Lit(Vector3 p) => new Vector3(p.X, radius * 0.9f, p.Z);
                var dark = Grey(shade * 0.78f);
                int it = b.Vertex(tip, outward + Vector3.Up * 0.6f, dark, 0.2f + u * 0.4f);
                int ia = b.Vertex(a, Lit(a), Grey(shade + 0.12f), 0.35f + u * 0.4f);
                int im = b.Vertex(middle, outward, Grey(shade * 0.9f), 0.3f + u * 0.4f);
                int ic = b.Vertex(c, Lit(c), Grey(shade + 0.12f), 0.35f + u * 0.4f);
                b.Triangle(it, ia, im);
                b.Triangle(it, im, ic);
                var under = b.Vertex(new Vector3(0f, bottom + 0.35f, 0f), Vector3.Down, Grey(shade * 0.45f), 0.2f);
                var shaded = Grey(shade * 0.5f);
                int ua = b.Vertex(a, Vector3.Down + Lit(a) * 0.2f, shaded, 0.3f);
                int um = b.Vertex(middle, Vector3.Down, shaded, 0.3f);
                int uc = b.Vertex(c, Vector3.Down + Lit(c) * 0.2f, shaded, 0.3f);
                b.Triangle(under, um, ua);
                b.Triangle(under, uc, um);
            }
        }
    }

    /// <summary>Drooping sprays of needles all the way up, over the darker cones.</summary>
    private static void Boughs(PlantBuilder b, int count)
    {
        for (int i = 0; i < count; ++i)
        {
            var u = MathF.Pow((i + 0.5f) / count, 1.25f);
            var angle = i * 2.39996f + Random(i, 31) * 0.5f;
            var reach = (2.75f - 2.4f * u) * (0.82f + 0.34f * Random(i, 32));
            var outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var droop = 0.16f + 0.3f * Random(i, 33);
            var along = outward * reach * 0.36f - Vector3.Up * reach * 0.36f * droop;
            var centre = outward * reach * 0.66f + Vector3.Up * (1.75f + u * 9.1f - reach * droop * 0.66f + 0.25f * reach);
            var across = new Vector3(-outward.Z, 0f, outward.X) * (0.06f + 0.075f * reach);
            b.Leaf(centre, across, along, outward * 0.7f + Vector3.Up * 0.8f, Grey(0.6f + 0.26f * u + 0.2f * Random(i, 34)), 0.35f + 0.4f * u);
        }
    }

    private static void Tree(PlantBuilder b, PlantForm form, int level, int seed, Color bark, (Vector3 Centre, float Radius)[] crown, float girth)
    {
        var flat = form == PlantForm.Faceted;
        var fork = crown[0].Centre * 0.62f;
        if (level < 2)
        {
            b.Limb(new Vector3(0f, -0.3f, 0f), fork, girth, girth * 0.62f, level == 0 ? 8 : 4, bark, flat, 0f, 0.08f);
            for (int i = 0; i < (level == 0 ? crown.Length : 1); ++i)
                b.Limb(fork, crown[i].Centre, girth * 0.55f, girth * 0.12f, level == 0 ? 5 : 3, bark, flat, 0.08f, 0.25f);
        }
        else
            b.Limb(Vector3.Zero, crown[0].Centre, girth, girth, 3, bark, true);

        for (int i = 0; i < crown.Length; ++i)
        {
            var (centre, radius) = crown[i];
            if (form == PlantForm.Leafy && level < 2)
            {
                Crown(b, centre, radius, (int)((level == 0 ? 74f : 17f) * radius * radius * 0.72f), level == 0 ? 0.23f : 0.48f, seed + i, 0.35f);
                // Something solid behind the leaves, so the sky doesn't show through the middle.
                b.Lump(centre, new Vector3(radius * 0.74f), level == 0 ? 1 : 0, 0.2f, 1.4f, seed + i, false, 0.3f, n => Grey(0.42f + 0.2f * n.Y));
                continue;
            }
            if (level == 2 && i > 2)
                continue;
            b.Lump(centre, new Vector3(radius, radius * 0.86f, radius) * (level == 2 ? 1.1f : 1f), level == 0 ? 2 : level == 1 ? 1 : 0,
                0.3f, 1.7f, seed + i, flat, 0.3f, Leaves);
        }
    }

    /// <summary>Leaves over a ball, lit as the ball is, so the crown reads as one soft mass.</summary>
    private static void Crown(PlantBuilder b, Vector3 centre, float radius, int leaves, float size, int seed, float sway)
    {
        for (int i = 0; i < leaves; ++i)
        {
            // Evenly over the sphere (a golden spiral), then jittered.
            var y = 1f - (i + 0.5f) * 2f / leaves;
            var ring = MathF.Sqrt(1f - y * y);
            var angle = i * 2.39996f + Random(i, seed) * 0.6f;
            var d = new Vector3(MathF.Cos(angle) * ring, y, MathF.Sin(angle) * ring);
            var reach = radius * (0.72f + 0.36f * Random(i, seed + 20));
            var spin = Random(i, seed + 40) * MathF.Tau;
            var across = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.Up : Vector3.Right));
            var along = Vector3.Cross(d, across);
            var right = across * MathF.Cos(spin) + along * MathF.Sin(spin);
            var up = Vector3.Normalize(Vector3.Cross(d, right) + d * (Random(i, seed + 60) - 0.3f) * 0.9f);
            var s = size * (0.75f + 0.5f * Random(i, seed + 80));
            b.Leaf(centre + d * reach, right * s * 0.8f, up * s, d + Vector3.Up * 0.25f, Grey(0.62f + 0.24f * d.Y + 0.16f * Random(i, seed + 90)), sway);
        }
    }

    private static void DeadTree(PlantBuilder b, bool flat, int level)
    {
        var wood = Color.White;
        var sides = level == 0 ? 6 : 3;
        b.Limb(new Vector3(0f, -0.3f, 0f), new Vector3(0.2f, 3.2f, 0.1f), 0.3f, 0.19f, sides, wood, flat);
        b.Limb(new Vector3(0.2f, 3.2f, 0.1f), new Vector3(-0.15f, 6.4f, 0.3f), 0.19f, 0.03f, sides, wood, flat, 0f, 0.15f);
        for (int i = 0; i < (level == 0 ? 7 : level == 1 ? 4 : 2); ++i)
        {
            var angle = i * 2.4f + 0.4f;
            var from = new Vector3(0.1f, 2.1f + i * 0.55f, 0.15f);
            var elbow = from + new Vector3(MathF.Cos(angle) * 1f, 0.6f, MathF.Sin(angle) * 1f) * (1.25f - i * 0.1f);
            var end = elbow + new Vector3(MathF.Cos(angle + 0.7f) * 0.7f, 0.85f, MathF.Sin(angle + 0.7f) * 0.7f) * (1.2f - i * 0.1f);
            b.Limb(from, elbow, 0.1f, 0.06f, 3, wood, flat, 0f, 0.1f);
            if (level < 2)
                b.Limb(elbow, end, 0.06f, 0.012f, 3, wood, flat, 0.1f, 0.25f);
        }
    }

    private static void Cactus(PlantBuilder b, bool flat, int level)
    {
        var sides = level == 0 ? 10 : level == 1 ? 6 : 4;
        Color Skin(float v) => Grey(v);
        void Column(Vector3 from, Vector3 to, float radius)
        {
            b.Limb(from, to, radius, radius * 0.94f, sides, Skin(0.86f), flat);
            var axis = Vector3.Normalize(to - from);
            b.Limb(to, to + axis * radius * 0.7f, radius * 0.94f, radius * 0.45f, sides, Skin(0.96f), flat);
            b.Limb(to + axis * radius * 0.7f, to + axis * radius * 0.86f, radius * 0.45f, 0.001f, sides, Skin(1f), flat);
        }
        Column(new Vector3(0f, -0.2f, 0f), new Vector3(0f, 4.2f, 0f), 0.34f);
        Column(new Vector3(0.2f, 1.7f, 0f), new Vector3(0.95f, 1.9f, 0.05f), 0.2f);
        Column(new Vector3(0.95f, 1.8f, 0.05f), new Vector3(1f, 3.4f, 0.05f), 0.21f);
        Column(new Vector3(-0.2f, 2.2f, 0f), new Vector3(-0.8f, 2.35f, -0.1f), 0.17f);
        Column(new Vector3(-0.8f, 2.25f, -0.1f), new Vector3(-0.84f, 3.3f, -0.1f), 0.18f);
    }

    private static PlantBuilder GrassClump(int level)
    {
        var b = new PlantBuilder();
        var blades = level == 2 ? 4 : 7;
        for (int i = 0; i < blades; ++i)
        {
            var angle = i * 2.4f + Random(i, 5);
            var out_ = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var root = out_ * (0.05f + 0.27f * Random(i, 6));
            var facing = angle + 1.2f + Random(i, 7) * 2f;
            var side = new Vector3(MathF.Cos(facing), 0f, MathF.Sin(facing)) * (level == 2 ? 0.05f : 0.026f);
            var height = 0.6f + 0.4f * Random(i, 8);
            var lean = out_ * (0.12f + 0.2f * Random(i, 9));
            Vector3 At(float t) => root + lean * t * t + Vector3.Up * height * t;
            var segments = level == 0 ? 3 : level == 1 ? 2 : 1;
            var white = Color.White;
            int left = b.Vertex(root - side, out_, white, 0f), right = b.Vertex(root + side, out_, white, 0f);
            for (int s = 1; s <= segments; ++s)
            {
                var t = s / (float)segments;
                if (s == segments)
                {
                    var tip = b.Vertex(At(1f), out_, white, height);
                    b.Triangle(left, right, tip);
                    break;
                }
                var taper = 1f - t * 0.45f;
                int l = b.Vertex(At(t) - side * taper, out_, white, height * t), r = b.Vertex(At(t) + side * taper, out_, white, height * t);
                b.Triangle(left, right, r);
                b.Triangle(left, r, l);
                (left, right) = (l, r);
            }
        }
        return b;
    }

    private static Vector3[][] BuildSolids()
    {
        var solids = new Vector3[(int)Species.Count][];
        for (int s = 0; s < solids.Length; ++s)
        {
            var traits = SpeciesTraits.All[s];
            if (!traits.Solid)
            {
                solids[s] = [];
                continue;
            }
            var b = new PlantBuilder();
            if (traits.Trunk)
                b.Limb(new Vector3(0f, -0.5f, 0f), new Vector3(0f, MathF.Min(5f, traits.Height * 0.6f), 0f), 0.36f, 0.3f, 6, Color.White, true);
            else
                b = Model((Species)s, PlantForm.Faceted, (Species)s == Species.Boulder ? 2 : 1);
            // Clockwise as drawn, counter-clockwise as collided with.
            solids[s] = new Vector3[b.Indices.Count];
            for (int i = 0; i < b.Indices.Count; i += 3)
            {
                solids[s][i] = b.Vertices[b.Indices[i]].Position;
                solids[s][i + 1] = b.Vertices[b.Indices[i + 2]].Position;
                solids[s][i + 2] = b.Vertices[b.Indices[i + 1]].Position;
            }
        }
        return solids;
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes)
            mesh.Dispose();
        foreach (var mesh in Grass)
            mesh.Dispose();
    }
}

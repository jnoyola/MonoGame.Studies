using Microsoft.Xna.Framework;

namespace Study4.Game.Scene;

/// <summary>Part of the country, to be named on the map.</summary>
public readonly record struct Region(string Name, Vector3 Position);

/// <summary>
/// The country round the arena: grass, a river and its bridge, roads, a wood, hills and a hamlet. No one can go
/// there; it is a view, and what makes the map worth looking at. Seeded, so it is the same every time.
/// </summary>
public static class Surroundings
{
    private const float Reach = 64f, Paved = 14.8f;

    public static readonly Region[] Regions =
    [
        new("The Grey Tors", At(5f, -17.2f)), new("Thornwood", At(22f, 14f)), new("River Wend", At(-22.5f, 8f)), new("Millford", At(-9f, 18.2f)),
    ];

    /// <summary>A point as a map has it: metres east and south of the middle.</summary>
    private static Vector3 At(float east, float south, float up = 0f) => new(-east, up, -south);

    private static float River(float south) => -22f + 3.2f * MathF.Sin(south * 0.12f + 0.4f);
    private static float EastRoad(float east) => 2.6f * MathF.Sin((east - 13f) * 0.13f);
    private static float WestRoad(float east) => -1.8f * MathF.Sin((east + 14f) * 0.16f);

    public static void Add(SceneGeometryBuilder builder)
    {
        var random = new Random(11);
        Color grass = new(84, 104, 66), sand = new(150, 134, 98), water = new(58, 98, 128), dirt = new(134, 114, 84);
        for (float south = -Reach; south < Reach; south += 2f)
        {
            for (float east = -Reach; east < Reach; east += 2f)
            {
                var shade = 1f + 0.05f * MathF.Sin(east * 0.31f + 2f * MathF.Sin(south * 0.17f)) + random.NextSingle() * 0.04f;
                Quad(east, south, east + 2f, south + 2f, -0.09f, new Color((int)(grass.R * shade), (int)(grass.G * shade), (int)(grass.B * shade)));
            }
        }
        // Paving under the arena, broken off at the edge.
        for (float south = -Paved; south < Paved; south += 1.48f)
        {
            for (float east = -Paved; east < Paved; east += 1.48f)
            {
                var away = new Vector2(east + 0.74f, south + 0.74f).Length();
                var (column, row) = ((int)MathF.Round((east + Paved) / 1.48f), (int)MathF.Round((south + Paved) / 1.48f));
                var tone = ((column + row) & 1) == 0 ? new Color(96, 98, 112) : new Color(86, 88, 102);
                if (away < Paved - 1.1f)
                    Quad(east, south, east + 1.48f, south + 1.48f, 0f, tone);
                else if (away < Paved + 1.1f)
                {
                    // Tiles across the edge are broken: only their pieces inside the circle are left.
                    for (int i = 0; i < 64; ++i)
                    {
                        var (x, y) = (east + i % 8 * 0.185f, south + i / 8 * 0.185f);
                        if (new Vector2(x + 0.09f, y + 0.09f).Length() < Paved - 0.3f)
                            Quad(x, y, x + 0.185f, y + 0.185f, 0f, tone);
                    }
                }
            }
        }
        for (float s = -Reach; s < Reach; s += 1f)
        {
            Strip(s, 3.3f, -0.07f, sand);
            Strip(s, 2.3f, -0.05f, water);
        }
        for (float e = 13f; e < Reach; e += 1f)
        {
            Road(e, EastRoad);
            if (e < Reach - 1f)
                Road(-e - 1f, WestRoad);
        }
        // The west road crosses here.
        var crossing = River(WestRoad(-22f));
        builder.AddBox(At(crossing, WestRoad(crossing), -0.02f), new Vector3(7.4f, 0.24f, 2.6f), 0f, new Color(128, 96, 68));
        foreach (var side in (float[])[-1.2f, 1.2f])
            builder.AddBox(At(crossing, WestRoad(crossing) + side, 0.22f), new Vector3(7.4f, 0.5f, 0.16f), 0f, new Color(108, 80, 58));

        // The hills, higher and greyer the further back.
        foreach (var (east, south, radius, height) in ((float, float, float, float)[])
        [
            (-9f, -23.5f, 4.2f, 2.4f), (-2f, -26f, 6f, 4.2f), (4f, -22f, 3.6f, 2.1f),
            (9.5f, -26f, 6f, 4.6f), (15.5f, -22.5f, 4.4f, 2.9f), (21.5f, -26f, 5.5f, 3.6f),
            (-14f, -43f, 10f, 6.5f), (-1f, -45f, 12f, 9.5f), (12f, -47f, 11f, 8f),
            (25f, -44f, 12f, 9f), (38f, -40f, 10f, 6f), (-30f, -46f, 11f, 7f),
        ])
        {
            var far = MathHelper.Clamp((-south - 27f) / 20f, 0f, 1f);
            var turn = random.NextSingle() * 6f;
            Color tor = Color.Lerp(new(104, 108, 92), new(96, 100, 118), far), foot = Color.Lerp(new(98, 106, 84), new(92, 98, 110), far);
            builder.AddCone(At(east, south, -0.1f), radius, height, 9, turn, tor, rough: 0.16f);
            builder.AddCone(At(east + radius * 0.55f, south + radius * 0.35f, -0.1f), radius * 0.6f, height * 0.5f, 8, turn + 1f, foot, rough: 0.16f);
        }

        // The hamlet.
        foreach (var (east, south, turn) in ((float, float, float)[])
            [(-13f, 21f, 20f), (-8f, 20.5f, -12f), (-4f, 23.5f, 65f), (-13.5f, 27f, 80f), (-6f, 28.5f, 8f)])
        {
            builder.AddBox(At(east, south, -0.1f), new Vector3(2.6f, 1.7f, 2.2f), turn, new Color(168, 150, 124));
            builder.AddCone(At(east, south, 1.6f), 2.2f, 1.5f, 4, MathHelper.ToRadians(turn + 45f), new Color(148, 78, 58));
        }

        // The wood, thick in the middle, and trees here and there.
        for (int i = 0; i < 1500; ++i)
        {
            var wood = i < 900;
            var (angle, away) = (random.NextSingle() * MathF.Tau, MathF.Sqrt(random.NextSingle()));
            var (east, south) = wood
                ? (27f + MathF.Cos(angle) * away * 13f, 21f + MathF.Sin(angle) * away * 12f)
                : (random.NextSingle() * 2f * Reach - Reach, random.NextSingle() * 2f * Reach - Reach);
            var (size, tone) = (0.75f + random.NextSingle() * 0.5f, random.Next(-8, 9));
            // Clear of the arena, the river, the roads, the hills and the hamlet.
            if (i % (wood ? 5 : 4) != 0 || new Vector2(east, south).Length() < 18.5f || MathF.Abs(east - River(south)) < 4.6f
                || MathF.Abs(south - (east > 0f ? EastRoad(east) : WestRoad(east))) < 2.6f
                || south < -16f && MathF.Abs(east - 4f) < 36f || new Vector2(east + 9f, south - 23f).Length() < 9f)
                continue;
            builder.AddBox(At(east, south, -0.1f), new Vector3(0.28f, 1.1f, 0.28f) * size, 0f, new Color(96, 72, 54));
            builder.AddCone(At(east, south, 0.7f * size), 1.35f * size, 2.1f * size, 7, angle, new Color(58 + tone, 92 + tone, 60 + tone));
            builder.AddCone(At(east, south, 1.9f * size), 0.95f * size, 1.9f * size, 7, angle + 0.4f, new Color(68 + tone, 104 + tone, 66 + tone));
        }

        void Quad(float west, float north, float east, float south, float up, Color color) =>
            builder.AddQuad(At(west, north, up), At(east, north, up), At(east, south, up), At(west, south, up), Vector3.Up, color);
        void Strip(float s, float half, float up, Color color) =>
            builder.AddQuad(At(River(s) - half, s, up), At(River(s) + half, s, up),
                At(River(s + 1f) + half, s + 1f, up), At(River(s + 1f) - half, s + 1f, up), Vector3.Up, color);
        void Road(float e, Func<float, float> south) =>
            builder.AddQuad(At(e, south(e) - 1.1f, -0.03f), At(e + 1f, south(e + 1f) - 1.1f, -0.03f),
                At(e + 1f, south(e + 1f) + 1.1f, -0.03f), At(e, south(e) + 1.1f, -0.03f), Vector3.Up, dirt);
    }
}

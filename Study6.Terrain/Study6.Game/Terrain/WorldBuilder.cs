using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

/// <summary>
/// Makes a world from its recipe: raises land, erodes it, hollows lakes, traces rivers down the drainage
/// and routes a road between flat places. About a second; everything finer is evaluated on demand.
/// </summary>
public static class WorldBuilder
{
    /// <summary>What the simulation leaves behind.</summary>
    public sealed record Result(MacroMap Map, TerrainSpline[] Rivers, TerrainSpline[] Roads, Vector3 Start);

    public static Result Build(WorldRecipe recipe)
    {
        MacroMap map;
        if (recipe.Heightmap is { } path)
            map = MacroMap.FromRaw16(path, recipe.WorldSize, -40f, recipe.PeakHeight);
        else
        {
            map = new MacroMap(recipe.MacroResolution, recipe.WorldSize);
            Array.Fill(map.Water, TerrainBlock.Dry);
            Shape(recipe, map);
        }
        var erosion = new Erosion(map.Resolution, map.Cell);
        erosion.Route(map.Height, WorldRecipe.SeaLevel);
        DigLakes(recipe, map, erosion);
        erosion.Route(map.Height, WorldRecipe.SeaLevel);
        FillHollows(map, erosion);
        map.ComputeShore();
        map.ComputeCoast();
        for (int i = 0; i < map.Flow.Length; ++i)
        {
            // From a hectare or so (damp) up to a tenth of the map (a river).
            var most = recipe.WorldSize * recipe.WorldSize * 0.1f;
            map.Flow[i] = Noise.SmoothStep(0.25f, 1f, MathF.Log(erosion.Area[i] / 4000f) / MathF.Log(most / 4000f));
        }
        map.ComputeSlopes();
        var rivers = TraceRivers(recipe, map, erosion);
        var roads = RouteRoad(recipe, map, rivers, out var start);
        return new Result(map, rivers, roads, start);
    }

    /// <summary>Uplift from noise, then rounds of routing and carving, coarse grid first for speed.</summary>
    private static void Shape(WorldRecipe r, MacroMap target)
    {
        var n = r.MacroResolution / 2;
        var coarse = Erode(r, n, null, r.ErosionRounds);
        var fine = Erode(r, r.MacroResolution, MacroMap.FromHeights(coarse, n, r.WorldSize), Math.Max(2, r.ErosionRounds / 4));

        // To the recipe's height, by a high percentile rather than the one highest cell.
        var sorted = (float[])fine.Clone();
        Array.Sort(sorted);
        var peak = MathF.Max(1f, sorted[(int)(sorted.Length * 0.9985f)]);
        for (int i = 0; i < fine.Length; ++i)
        {
            var h = fine[i];
            if (h > 0f)
            {
                var t = h / peak;
                if (r.Plateau > 0f)
                    t += (Noise.SmoothStep(0.05f, 0.5f, t) * 0.8f + t * 0.2f - t) * r.Plateau;
                h = t * r.PeakHeight + 0.6f;
            }
            target.Height[i] = h;
        }
    }

    private static float[] Erode(WorldRecipe r, int n, MacroMap? from, int rounds)
    {
        var cell = r.WorldSize / n;
        var height = new float[n * n];
        var uplift = new float[n * n];
        var half = r.WorldSize * 0.5f;
        Parallel.For(0, n, z =>
        {
            for (int x = 0; x < n; ++x)
            {
                float wx = (x + 0.5f) * cell - half, wz = (z + 0.5f) * cell - half;
                // Bend the coordinates first (Quilez's domain warping), so shapes flow into each other.
                var bendX = Noise.Fbm(wx / r.LandScale + 5.2f, wz / r.LandScale + 1.3f, 3, r.Seed + 50) * 0.45f;
                var bendZ = Noise.Fbm(wx / r.LandScale - 7.1f, wz / r.LandScale + 8.8f, 3, r.Seed + 60) * 0.45f;
                float px = wx / r.LandScale + bendX, pz = wz / r.LandScale + bendZ;

                // Land where the noise is high, always sea at the map's edge.
                var edge = MathF.Max(MathF.Abs(wx), MathF.Abs(wz)) / half;
                var corner = MathF.Sqrt(wx * wx + wz * wz) / half;
                var rim = Noise.SmoothStep(0.62f, 0.97f, MathF.Max(edge, corner * 0.88f));
                var land = Noise.Fbm(px * 0.9f, pz * 0.9f, 5, r.Seed) + (r.LandAmount - 0.5f) * 1.5f - rim * 2.1f;
                var mountains = Noise.Fbm(px * 1.3f + 31f, pz * 1.3f, 4, r.Seed + 70) * 0.9f + 0.5f;
                mountains = MathF.Pow(Math.Clamp(mountains, 0f, 1f), r.Contrast);
                var i = z * n + x;
                uplift[i] = (r.Lowland + (1f - r.Lowland) * mountains) * Noise.SmoothStep(0f, 0.35f, land) + 0.01f;
                if (land <= 0f)
                    height[i] = MathF.Max(-46f, land * 90f);
                else if (from is not null)
                    height[i] = MathF.Max(0.1f, from.HeightAt(wx, wz)) + Noise.Perlin(wx / (cell * 4f), wz / (cell * 4f), r.Seed + 90) * 0.4f;
                else
                    height[i] = 0.1f + land * 3f + Noise.Value(x, z, r.Seed) * 0.5f;
            }
        });

        var erosion = new Erosion(n, cell);
        for (int round = 0; round < rounds; ++round)
        {
            erosion.Route(height, WorldRecipe.SeaLevel);
            erosion.Carve(height, uplift, r.RiverCutting, r.Talus, 6);
        }
        erosion.Route(height, WorldRecipe.SeaLevel);
        erosion.Settle(height, WorldRecipe.SeaLevel, r.Creep, r.Deposit * 0.6f, from is null ? 1 : 3);
        return height;
    }

    /// <summary>Hollows bowls into gentle, well-watered ground, as glaciers did; the next routing finds their outlets.</summary>
    private static void DigLakes(WorldRecipe r, MacroMap map, Erosion erosion)
    {
        if (r.Lakes == 0)
            return;
        map.ComputeSlopes();
        var n = map.Resolution;
        var chosen = new List<Vector2>();
        for (int attempt = 0; attempt < 6000 && chosen.Count < r.Lakes; ++attempt)
        {
            var x = (int)(Noise.Value(attempt, 1, r.Seed + 200) * (n - 40)) + 20;
            var z = (int)(Noise.Value(attempt, 2, r.Seed + 200) * (n - 40)) + 20;
            var i = z * n + x;
            if (map.Height[i] < 14f || map.Slope[i] > 0.2f || erosion.Area[i] < 60000f || erosion.Area[i] > 2.5e6f)
                continue;
            var at = new Vector2(map.ToWorld(x), map.ToWorld(z));
            if (chosen.Exists(c => Vector2.Distance(c, at) < r.WorldSize * 0.16f))
                continue;
            chosen.Add(at);
            var radius = 75f + Noise.Value(attempt, 3, r.Seed + 200) * 85f;
            var depth = 14f + radius * 0.06f;
            var reach = (int)MathF.Ceiling(radius * 1.6f / map.Cell);
            // Everything inside sinks to a bowl below the lowest ground of its rim.
            var rim = float.MaxValue;
            for (int k = 0; k < 24; ++k)
                rim = MathF.Min(rim, map.HeightAt(at.X + MathF.Cos(k * 0.2618f) * radius, at.Y + MathF.Sin(k * 0.2618f) * radius));
            for (int dz = -reach; dz <= reach; ++dz)
            {
                for (int dx = -reach; dx <= reach; ++dx)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 1 || cz < 1 || cx >= n - 1 || cz >= n - 1)
                        continue;
                    float wx = dx * map.Cell, wz = dz * map.Cell;
                    var wobble = 1f + Noise.Fbm((at.X + wx) / 70f, (at.Y + wz) / 70f, 2, r.Seed + 210) * 0.45f;
                    var d = MathF.Sqrt(wx * wx + wz * wz) / (radius * wobble);
                    if (d >= 1.5f)
                        continue;
                    var j = cz * n + cx;
                    var bowl = rim + 0.5f - depth * (1f - d * d);
                    var blend = 1f - Noise.SmoothStep(0.85f, 1.5f, d);
                    map.Height[j] += (MathF.Min(map.Height[j], bowl) - map.Height[j]) * blend;
                }
            }
        }
    }

    /// <summary>Hollows deep enough become lakes at their outlet's level; shallow pits are filled in.</summary>
    private static void FillHollows(MacroMap map, Erosion erosion)
    {
        const float deep = 4f;
        var n = map.Resolution;
        Array.Fill(map.Water, TerrainBlock.Dry);
        var region = new List<int>();
        var visited = new bool[n * n];
        var stack = new Stack<int>();
        for (int start = 0; start < visited.Length; ++start)
        {
            if (visited[start] || erosion.Filled[start] - map.Height[start] < 0.05f || map.Height[start] <= WorldRecipe.SeaLevel)
                continue;
            region.Clear();
            stack.Push(start);
            visited[start] = true;
            var deepest = 0f;
            var level = float.MaxValue;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                region.Add(i);
                deepest = MathF.Max(deepest, erosion.Filled[i] - map.Height[i]);
                level = MathF.Min(level, erosion.Filled[i]);
                int x = i % n, z = i / n;
                for (int k = 0; k < 4; ++k)
                {
                    var (nx, nz) = k switch { 0 => (x - 1, z), 1 => (x + 1, z), 2 => (x, z - 1), _ => (x, z + 1) };
                    if (nx < 0 || nz < 0 || nx >= n || nz >= n)
                        continue;
                    var j = nz * n + nx;
                    if (visited[j] || erosion.Filled[j] - map.Height[j] < 0.05f)
                        continue;
                    visited[j] = true;
                    stack.Push(j);
                }
            }
            if (deepest < deep || region.Count < 24)
            {
                foreach (var i in region)
                    map.Height[i] = erosion.Filled[i];
                continue;
            }
            foreach (var i in region)
            {
                int x = i % n, z = i / n;
                for (int dz = -2; dz <= 2; ++dz)
                {
                    for (int dx = -2; dx <= 2; ++dx)
                    {
                        int cx = Math.Clamp(x + dx, 0, n - 1), cz = Math.Clamp(z + dz, 0, n - 1);
                        var j = cz * n + cx;
                        if (erosion.Filled[j] - map.Height[j] >= 0.05f)
                        {
                            if (dx == 0 && dz == 0)
                                map.Water[j] = level;
                            continue;
                        }
                        // The shore: water runs in under it, and its outlet is dammed; a river cuts its own way out.
                        map.Height[j] = MathF.Max(map.Height[j], level + 0.6f);
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) < 2 && map.Water[j] <= TerrainBlock.Dry)
                            map.Water[j] = level;
                    }
                }
            }
        }
    }

    private static TerrainSpline[] TraceRivers(WorldRecipe r, MacroMap map, Erosion erosion)
    {
        var n = map.Resolution;
        const float source = 160000f;   // a river begins once this much ground drains into it
        var mouths = new List<int>();
        for (int i = 0; i < n * n; ++i)
        {
            if (map.Height[i] > WorldRecipe.SeaLevel && erosion.Area[i] > source * 3f && map.Height[erosion.Receiver[i]] <= WorldRecipe.SeaLevel)
                mouths.Add(i);
        }
        mouths.Sort((a, b) => erosion.Area[b].CompareTo(erosion.Area[a]));
        var rivers = new List<TerrainSpline>();
        foreach (var mouth in mouths.Take(r.Rivers))
        {
            // From the sea up the larger branch at every fork, then turned around to run downhill.
            var cells = new List<int> { erosion.Receiver[mouth] };
            var i = mouth;
            while (true)
            {
                cells.Add(i);
                int x = i % n, z = i / n, best = -1;
                for (int dz = -1; dz <= 1; ++dz)
                {
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        int cx = x + dx, cz = z + dz;
                        if (cx < 0 || cz < 0 || cx >= n || cz >= n)
                            continue;
                        var j = cz * n + cx;
                        if (j != i && erosion.Receiver[j] == i && (best < 0 || erosion.Area[j] > erosion.Area[best]))
                            best = j;
                    }
                }
                if (best < 0 || erosion.Area[best] < source)
                    break;
                i = best;
            }
            if (cells.Count < 24)
                continue;
            cells.Reverse();
            var points = new Vector3[cells.Count];
            var widths = new float[cells.Count];
            var level = float.MaxValue;
            for (int p = 0; p < points.Length; ++p)
            {
                var c = cells[p];
                var ground = MathF.Max(map.Height[c], map.Water[c]);
                level = MathF.Max(WorldRecipe.SeaLevel, MathF.Min(level, ground - (map.Water[c] > TerrainBlock.Dry ? 0f : 0.5f)));
                float wx = map.ToWorld(c % n), wz = map.ToWorld(c / n);
                // Loops across the flats, where a river wanders.
                var wander = map.Cell * 1.4f * (1f - Noise.SmoothStep(0.05f, 0.25f, map.Slope[c]));
                points[p] = new Vector3(wx + Noise.Perlin(wx / 60f, wz / 60f, r.Seed + 300) * wander, level,
                    wz + Noise.Perlin(wx / 60f, wz / 60f, r.Seed + 301) * wander);
                widths[p] = 1.6f + 0.0022f * MathF.Sqrt(erosion.Area[c]);
            }
            SmoothAlong(points, 4, levels: true);
            // Level with a lake until just past its rim, falling only from there, and never uphill.
            for (int p = 0; p < points.Length; ++p)
            {
                var lake = map.Water[cells[p]];
                if (lake <= TerrainBlock.Dry)
                    continue;
                points[p].Y = lake;
                if (p + 1 < points.Length && map.Water[cells[p + 1]] <= TerrainBlock.Dry)
                    points[++p].Y = lake;
            }
            for (int p = points.Length - 2; p >= 0; --p)
                points[p].Y = MathF.Max(points[p].Y, points[p + 1].Y);
            rivers.Add(new TerrainSpline(points, widths));
        }
        return [.. rivers];
    }

    private static void SmoothAlong(Vector3[] points, int passes, bool levels)
    {
        for (int pass = 0; pass < passes; ++pass)
        {
            var before = points[0];
            for (int p = 1; p + 1 < points.Length; ++p)
            {
                var here = points[p];
                var smooth = (before + here * 2f + points[p + 1]) * 0.25f;
                if (!levels)
                    smooth.Y = here.Y;
                before = here;
                points[p] = smooth;
            }
        }
    }

    /// <summary>
    /// Joins a few level places with the way that climbs least (A* with cost rising with the square of the
    /// grade), then grades it. The camera starts over its first stop.
    /// </summary>
    private static TerrainSpline[] RouteRoad(WorldRecipe r, MacroMap map, TerrainSpline[] rivers, out Vector3 start)
    {
        var n = map.Resolution;
        var stops = new List<int>();
        var half = map.Half;
        // Loosen the ask until places are found, so every world has a start.
        for (int ease = 0; ease < 6 && stops.Count < (r.Road ? 4 : 1); ++ease)
        {
            for (int attempt = 0; attempt < 4000 && stops.Count < (r.Road ? 4 : 1); ++attempt)
            {
                var x = (int)(Noise.Value(attempt, 11 + ease, r.Seed + 400) * (n - 60)) + 30;
                var z = (int)(Noise.Value(attempt, 12 + ease, r.Seed + 400) * (n - 60)) + 30;
                var i = z * n + x;
                if (map.Height[i] < 3f || map.Height[i] > r.PeakHeight * (0.25f + ease * 0.12f) || map.Slope[i] > 0.12f + ease * 0.1f || map.Water[i] > map.Height[i])
                    continue;
                if (stops.Exists(s => Math.Abs(s % n - x) + Math.Abs(s / n - z) < n * (0.2f - ease * 0.03f)))
                    continue;
                stops.Add(i);
            }
        }
        if (stops.Count == 0)
            stops.Add(n / 2 * n + n / 2);
        start = new Vector3(map.ToWorld(stops[0] % n), 0f, map.ToWorld(stops[0] / n));
        if (!r.Road || stops.Count < 2)
            return [];

        // Each stop to the nearest one not yet joined.
        for (int s = 1; s < stops.Count; ++s)
        {
            var from = stops[s - 1];
            stops.Sort(s, stops.Count - s, Comparer<int>.Create((a, b) => Gap(from, a).CompareTo(Gap(from, b))));
        }
        int Gap(int a, int b) => (a % n - b % n) * (a % n - b % n) + (a / n - b / n) * (a / n - b / n);

        var cells = new List<int>();
        for (int s = 0; s + 1 < stops.Count; ++s)
        {
            var leg = FindWay(map, stops[s], stops[s + 1]);
            if (leg.Count == 0)
                break;
            cells.AddRange(cells.Count > 0 ? leg.Skip(1) : leg);
        }
        if (cells.Count < 8)
            return [];
        var points = new Vector3[(cells.Count + 1) / 2];
        var widths = new float[points.Length];
        for (int p = 0; p < points.Length; ++p)
        {
            var c = cells[Math.Min(p * 2, cells.Count - 1)];
            points[p] = new Vector3(map.ToWorld(c % n), 0f, map.ToWorld(c / n));
            widths[p] = 2.1f;
        }
        SmoothAlong(points, 5, levels: false);
        for (int p = 0; p < points.Length; ++p)
            points[p].Y = MathF.Max(1.2f, map.HeightAt(points[p].X, points[p].Z));
        for (int pass = 0; pass < 10; ++pass)
        {
            for (int p = 1; p + 1 < points.Length; ++p)
                points[p].Y = (points[p - 1].Y + points[p].Y * 2f + points[p + 1].Y) * 0.25f;
        }
        // The first of it that isn't a ford.
        start = Array.Find(points, p => p.Y > 2f && !Array.Exists(rivers, river => Array.Exists(river.Points,
            w => Vector2.Distance(new Vector2(w.X, w.Z), new Vector2(p.X, p.Z)) < 22f)));
        if (start == Vector3.Zero)
            start = points[0];
        return [new TerrainSpline(points, widths)];
    }

    private static List<int> FindWay(MacroMap map, int from, int to)
    {
        var n = map.Resolution;
        var cost = new float[n * n];
        var came = new int[n * n];
        Array.Fill(cost, float.MaxValue);
        var open = new PriorityQueue<int, float>();
        cost[from] = 0f;
        came[from] = -1;
        open.Enqueue(from, 0f);
        while (open.TryDequeue(out var i, out _))
        {
            if (i == to)
                break;
            int x = i % n, z = i / n;
            for (int dz = -1; dz <= 1; ++dz)
            {
                for (int dx = -1; dx <= 1; ++dx)
                {
                    int cx = x + dx, cz = z + dz;
                    if ((dx == 0 && dz == 0) || cx < 1 || cz < 1 || cx >= n - 1 || cz >= n - 1)
                        continue;
                    var j = cz * n + cx;
                    var distance = map.Cell * (dx != 0 && dz != 0 ? 1.41421356f : 1f);
                    var grade = (map.Height[j] - map.Height[i]) / distance;
                    var step = distance * (1f + grade * grade * 220f + map.Slope[j] * 3f);
                    if (map.Height[j] < 1.5f || map.Water[j] > map.Height[j])
                        step += 4000f;
                    step += map.Flow[j] * distance * 2f;
                    var total = cost[i] + step;
                    if (total >= cost[j])
                        continue;
                    cost[j] = total;
                    came[j] = i;
                    float tx = to % n - cx, tz = to / n - cz;
                    open.Enqueue(j, total + MathF.Sqrt(tx * tx + tz * tz) * map.Cell);
                }
            }
        }
        var way = new List<int>();
        if (cost[to] == float.MaxValue)
            return way;
        for (var i = to; i >= 0; i = came[i])
            way.Add(i);
        way.Reverse();
        return way;
    }
}

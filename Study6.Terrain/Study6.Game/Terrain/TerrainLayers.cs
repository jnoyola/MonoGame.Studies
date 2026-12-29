namespace Study6.Game.Terrain;

/// <summary>The simulated land and its water, resampled smoothly from the coarse map.</summary>
public sealed class MacroLayer(MacroMap map, float seaLevel) : ITerrainLayer
{
    /// <summary>The sea is drawn a little way inland too, under the ground, so its edge is where the two cross.</summary>
    private const float ShoreMargin = 3f;

    public void Apply(TerrainBlock block)
    {
        var n = map.Resolution;
        for (int row = 0; row < block.Size; ++row)
        {
            var z = block.Z(row);
            var cellZ = Math.Clamp((int)MathF.Round(map.ToGrid(z)), 0, n - 1);
            for (int column = 0; column < block.Size; ++column)
            {
                var x = block.X(column);
                var i = row * block.Size + column;
                block.Height[i] = map.HeightAt(x, z);
                block.Flow[i] = map.Bilinear(map.Flow, x, z);
                var cellX = Math.Clamp((int)MathF.Round(map.ToGrid(x)), 0, n - 1);
                var lake = map.Water[cellZ * n + cellX];
                if (lake > TerrainBlock.Dry)
                    block.Water[i] = lake;
                else if (block.Height[i] < seaLevel + ShoreMargin)
                    block.Water[i] = seaLevel;
            }
        }
    }
}

/// <summary>What <see cref="DetailLayer"/> adds below the coarse map's resolution. Heights in metres.</summary>
public sealed record DetailSettings
{
    /// <summary>Broken ledges and ribs on steep ground.</summary>
    public float RockHeight = 9f, RockScale = 70f;
    /// <summary>Gentle bumps everywhere else.</summary>
    public float SoilHeight = 1.4f, SoilScale = 38f;
    /// <summary>Wind-blown ridges on flat, dry ground.</summary>
    public float DuneHeight, DuneScale = 90f;
    /// <summary>
    /// Benches of harder rock: 0 is none, 1 is flat treads with sheer risers, <see cref="TerraceStep"/> apart.
    /// </summary>
    public float Terraces, TerraceStep = 26f;
    /// <summary>Terraces begin above this height, so the lowland stays smooth.</summary>
    public float TerraceFrom = 8f;
}

/// <summary>
/// Detail finer than the simulation, shaped by what it found: rock ribs where it is steep, soft ground
/// where soil settles, dunes, and the benches of layered rock. This split of a simulated coarse shape and
/// analytic detail is how World Machine and Gaea terrains are finished, evaluated here on demand.
/// </summary>
public sealed class DetailLayer(MacroMap map, DetailSettings settings, float seaLevel, int seed) : ITerrainLayer
{
    public void Apply(TerrainBlock block)
    {
        var s = settings;
        for (int row = 0; row < block.Size; ++row)
        {
            var z = block.Z(row);
            for (int column = 0; column < block.Size; ++column)
            {
                var x = block.X(column);
                var i = row * block.Size + column;
                var h = block.Height[i];
                var slope = map.Bilinear(map.Slope, x, z);
                var steep = Noise.SmoothStep(0.25f, 0.9f, slope);
                // Nothing rough on beaches or along streams.
                var dry = Noise.SmoothStep(seaLevel, seaLevel + 6f, h) * (1f - 0.75f * block.Flow[i]);

                if (s.Terraces > 0f)
                {
                    // The benches wander a little in height, so they don't read as contour lines.
                    var wander = Noise.Fbm(x / 420f, z / 420f, 2, seed + 11) * s.TerraceStep * 0.8f
                        + Noise.Fbm(x / 60f, z / 60f, 2, seed + 13) * s.TerraceStep * 0.12f;
                    var level = (h + wander) / s.TerraceStep;
                    var tread = MathF.Floor(level);
                    var t = level - tread;
                    var riser = Noise.SmoothStep(0.62f, 0.86f, t) * 0.88f + t * 0.12f;
                    var benched = (tread + riser) * s.TerraceStep - wander;
                    h += (benched - h) * s.Terraces * Noise.SmoothStep(s.TerraceFrom, s.TerraceFrom + s.TerraceStep, h);
                }
                if (s.RockHeight > 0f && steep > 0f)
                    h += (Noise.Ridged(x / s.RockScale, z / s.RockScale, 5, seed + 1) - 0.35f) * s.RockHeight * steep * dry;
                if (s.SoilHeight > 0f)
                    h += Noise.Fbm(x / s.SoilScale, z / s.SoilScale, 4, seed + 2, 0.42f) * s.SoilHeight * (0.25f + 0.75f * dry);
                if (s.DuneHeight > 0f)
                    h += Dune(x, z) * s.DuneHeight * (1f - Noise.SmoothStep(0.08f, 0.3f, slope)) * dry;
                block.Height[i] += (h - block.Height[i]) * (1f - map.Bilinear(map.Shore, x, z));
            }
        }
    }

    /// <summary>A long windward rise and a short slip face, bent and broken by noise.</summary>
    private float Dune(float x, float z)
    {
        var bend = Noise.Fbm(x / 260f, z / 260f, 2, seed + 5) * 1.6f;
        var phase = (x * 0.86f + z * 0.5f) / settings.DuneScale + bend;
        var t = phase - MathF.Floor(phase);
        var profile = t < 0.72f ? Noise.SmoothStep(0f, 0.72f, t) : 1f - Noise.SmoothStep(0.72f, 1f, t);
        var strength = 0.45f + 0.55f * Noise.SmoothStep(-0.4f, 0.4f, Noise.Perlin(x / 170f, z / 170f, seed + 6));
        return profile * strength;
    }
}

/// <summary>A smooth line across the land: X and Z in the plane, Y its level, and a half width at each point.</summary>
public sealed class TerrainSpline(Microsoft.Xna.Framework.Vector3[] points, float[] halfWidths)
{
    public readonly Microsoft.Xna.Framework.Vector3[] Points = points;
    public readonly float[] HalfWidths = halfWidths;
}

/// <summary>
/// Rivers and roads: lines that reshape the ground beside them, as Unreal's Landscape Splines and Water
/// bodies do. A river cuts its bed and carries a water surface that only ever falls; a road is a level
/// way cut into slopes and banked over dips, giving way to rivers as a ford.
/// </summary>
public sealed class SplineLayer(TerrainSpline[] splines, bool river) : ITerrainLayer
{
    public void Apply(TerrainBlock block)
    {
        var any = false;
        foreach (var spline in splines)
        {
            for (int p = 0; p + 1 < spline.Points.Length; ++p)
                any |= Rasterize(block, spline, p, ref any);
        }
        if (!any)
            return;
        var count = block.Size * block.Size;
        for (int i = 0; i < count; ++i)
        {
            if (block.NearDistance[i] == float.MaxValue)
                continue;
            if (river)
                ApplyRiver(block, i);
            else
                ApplyRoad(block, i);
        }
    }

    private float Bank(float halfWidth) => river ? 6f + halfWidth * 2f : 9f;

    private bool Rasterize(TerrainBlock block, TerrainSpline spline, int p, ref bool started)
    {
        var a = spline.Points[p];
        var b = spline.Points[p + 1];
        float wa = spline.HalfWidths[p], wb = spline.HalfWidths[p + 1];
        var reach = MathF.Max(wa, wb);
        reach += Bank(reach);
        var x0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, b.X) - reach - block.OriginX) / block.Spacing));
        var x1 = Math.Min(block.Size - 1, (int)MathF.Floor((MathF.Max(a.X, b.X) + reach - block.OriginX) / block.Spacing));
        var z0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Z, b.Z) - reach - block.OriginZ) / block.Spacing));
        var z1 = Math.Min(block.Size - 1, (int)MathF.Floor((MathF.Max(a.Z, b.Z) + reach - block.OriginZ) / block.Spacing));
        if (x0 > x1 || z0 > z1)
            return false;
        if (!started)
        {
            Array.Fill(block.NearDistance, float.MaxValue, 0, block.Size * block.Size);
            started = true;
        }
        float dx = b.X - a.X, dz = b.Z - a.Z;
        var inverse = 1f / MathF.Max(1e-6f, dx * dx + dz * dz);
        for (int row = z0; row <= z1; ++row)
        {
            var pz = block.Z(row) - a.Z;
            for (int column = x0; column <= x1; ++column)
            {
                var px = block.X(column) - a.X;
                var t = Math.Clamp((px * dx + pz * dz) * inverse, 0f, 1f);
                float ex = px - dx * t, ez = pz - dz * t;
                var distance = MathF.Sqrt(ex * ex + ez * ez);
                var i = row * block.Size + column;
                if (distance >= reach || distance >= block.NearDistance[i])
                    continue;
                block.NearDistance[i] = distance;
                block.NearLevel[i] = a.Y + (b.Y - a.Y) * t;
                block.NearWidth[i] = wa + (wb - wa) * t;
            }
        }
        return true;
    }

    private void ApplyRiver(TerrainBlock block, int i)
    {
        float distance = block.NearDistance[i], level = block.NearLevel[i], half = block.NearWidth[i];
        var h = block.Height[i];
        var inLake = block.Water[i] > h + 0.4f;
        var bank = Bank(half);
        if (distance < half)
        {
            var t = distance / half;
            var bed = level - (0.5f + half * 0.16f) * (1f - t * t);
            block.Height[i] = inLake ? MathF.Min(h, bed) : bed;
            if (!inLake && block.Water[i] > level)
                block.Water[i] = level;
        }
        else if (!inLake)
        {
            var t = (distance - half) / bank;
            // Down to the water where the land is higher; a low bank to hold it in where it is lower.
            var cut = h >= level ? level + (h - level) * Noise.SmoothStep(0f, 1f, t)
                : level + 0.35f * MathF.Min(1f, t * 8f) + (h - level) * Noise.SmoothStep(0.35f, 1f, t);
            // A lake's rim holds, however low the river runs past it.
            var lake = block.Water[i];
            block.Height[i] = lake > level + 0.5f && h > lake ? MathF.Max(cut, MathF.Min(h, lake + 0.6f)) : cut;
        }
        if (distance < half + bank * 0.3f && block.Water[i] < level)
            block.Water[i] = level;
        block.RiverBed[i] = 1f - Noise.SmoothStep(0f, 1f, (distance - half) / (bank * 0.4f));
        block.Growth[i] *= 1f - block.RiverBed[i];
        block.Flow[i] = MathF.Max(block.Flow[i], block.RiverBed[i]);
    }

    private void ApplyRoad(TerrainBlock block, int i)
    {
        float distance = block.NearDistance[i], level = block.NearLevel[i], half = block.NearWidth[i];
        var ford = block.RiverBed[i];
        var blend = MathF.Max(Noise.SmoothStep(0f, 1f, (distance - half) / Bank(half)), ford);
        block.Height[i] = level + (block.Height[i] - level) * blend;
        var road = 1f - Noise.SmoothStep(half * 0.7f, half * 1.15f, distance);
        block.Road[i] = MathF.Max(block.Road[i], road * (1f - ford));
        block.Growth[i] *= Noise.SmoothStep(half, half + 1.2f, distance);
    }
}

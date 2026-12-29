using Microsoft.Xna.Framework;
using Study6.Game.Terrain;

namespace Study6.Game.Physics;

/// <summary>What is at a point on the ground.</summary>
public struct GroundSample
{
    public float Height;
    /// <summary>The surface that covers it most (<see cref="Terrain.Surface"/>).</summary>
    public int Surface;
    /// <summary>Height of the water surface, or <see cref="TerrainBlock.Dry"/>.</summary>
    public float Water;
    public bool Hole;

    public readonly float Depth => MathF.Max(0f, Water - Height);
}

/// <summary>
/// The ground as collision: the very triangles of the finest mesh, in tiles built when something comes
/// near and dropped when unused, so any number of actors can be anywhere in the world without the renderer
/// having loaded it. (Engines keep a separate collision heightfield per component the same way: PhysX's
/// PxHeightField under Unity's TerrainCollider and Unreal's landscape.) Game thread only.
/// </summary>
public sealed class TerrainCollider(TerrainWorld world) : IColliderSource
{
    private const int Cells = 32;
    private const int Vertices = Cells + 1;
    private const int MaxTiles = 256;

    private sealed class Tile
    {
        public int X, Z;
        public readonly float[] Height = new float[Vertices * Vertices];
        public readonly float[] Water = new float[Vertices * Vertices];
        public readonly byte[] Surface = new byte[Vertices * Vertices];
        public readonly bool[] Hole = new bool[Vertices * Vertices];
        public float Min, Max;
        public long Used;
    }

    private readonly Dictionary<(int, int), Tile> _tiles = [];
    private readonly TerrainBlock _block = new();
    private readonly float _spacing = world.Spacing;
    private readonly float _tileSize = world.Spacing * Cells;
    private Tile? _last;
    private long _clock;

    public int TileCount => _tiles.Count;

    private Tile TileAt(int x, int z)
    {
        if (_last is not null && _last.X == x && _last.Z == z)
            return _last;
        if (!_tiles.TryGetValue((x, z), out var tile))
        {
            if (_tiles.Count >= MaxTiles)
            {
                foreach (var candidate in _tiles.Values)
                {
                    if (tile is null || candidate.Used < tile.Used)
                        tile = candidate;
                }
                _tiles.Remove((tile!.X, tile.Z));
            }
            else
                tile = new Tile();
            tile.X = x;
            tile.Z = z;
            Fill(tile);
            _tiles[(x, z)] = tile;
        }
        tile.Used = ++_clock;
        _last = tile;
        return tile;
    }

    private void Fill(Tile tile)
    {
        // One more sample all round, for slopes at the edge.
        const int size = Vertices + 2;
        world.Build(_block, (tile.X * Cells - 1) * _spacing, (tile.Z * Cells - 1) * _spacing, _spacing, size);
        tile.Min = float.MaxValue;
        tile.Max = float.MinValue;
        Span<float> weights = stackalloc float[Surface.Count];
        for (int z = 0; z < Vertices; ++z)
        {
            for (int x = 0; x < Vertices; ++x)
            {
                var i = (z + 1) * size + x + 1;
                var o = z * Vertices + x;
                var h = _block.Height[i];
                tile.Height[o] = h;
                tile.Water[o] = _block.Water[i];
                tile.Hole[o] = _block.Hole[i];
                tile.Min = MathF.Min(tile.Min, h);
                tile.Max = MathF.Max(tile.Max, h);
                var dx = (_block.Height[i + 1] - _block.Height[i - 1]) / (2f * _spacing);
                var dz = (_block.Height[i + size] - _block.Height[i - size]) / (2f * _spacing);
                world.Surfaces.Weigh(_block, i, _block.X(x + 1), _block.Z(z + 1), MathF.Sqrt(dx * dx + dz * dz), weights);
                var most = 0;
                for (int s = 1; s < weights.Length; ++s)
                {
                    if (weights[s] > weights[most])
                        most = s;
                }
                tile.Surface[o] = (byte)most;
            }
        }
    }

    /// <summary>Forgets tiles over a changed area.</summary>
    public void Invalidate(Rectangle area)
    {
        for (int z = (int)MathF.Floor(area.Top / _tileSize); z <= (int)MathF.Floor(area.Bottom / _tileSize); ++z)
        {
            for (int x = (int)MathF.Floor(area.Left / _tileSize); x <= (int)MathF.Floor(area.Right / _tileSize); ++x)
                _tiles.Remove((x, z));
        }
        _last = null;
    }

    public GroundSample Sample(float x, float z)
    {
        float gx = x / _spacing, gz = z / _spacing;
        int cx = (int)MathF.Floor(gx), cz = (int)MathF.Floor(gz);
        int tx = (int)MathF.Floor(cx / (float)Cells), tz = (int)MathF.Floor(cz / (float)Cells);
        var tile = TileAt(tx, tz);
        float fx = gx - cx, fz = gz - cz;
        var i = (cz - tz * Cells) * Vertices + cx - tx * Cells;
        // The quad's two triangles meet along its (0,0)-(1,1) diagonal, as they are drawn.
        float a = tile.Height[i], d = tile.Height[i + Vertices + 1], slopeX, slopeZ;
        if (fx >= fz)
        {
            var b = tile.Height[i + 1];
            slopeX = b - a;
            slopeZ = d - b;
        }
        else
        {
            var c = tile.Height[i + Vertices];
            slopeX = d - c;
            slopeZ = c - a;
        }
        var near = i + (fx > 0.5f ? 1 : 0) + (fz > 0.5f ? Vertices : 0);
        return new GroundSample
        {
            Height = a + slopeX * fx + slopeZ * fz,
            Surface = tile.Surface[near],
            Water = tile.Water[near],
            Hole = tile.Hole[i],
        };
    }

    public void Gather(Vector3 min, Vector3 max, TriangleBuffer into)
    {
        int x0 = (int)MathF.Floor(min.X / _spacing), x1 = (int)MathF.Floor(max.X / _spacing);
        int z0 = (int)MathF.Floor(min.Z / _spacing), z1 = (int)MathF.Floor(max.Z / _spacing);
        for (int z = z0; z <= z1; ++z)
        {
            for (int x = x0; x <= x1; ++x)
            {
                var tile = TileAt((int)MathF.Floor(x / (float)Cells), (int)MathF.Floor(z / (float)Cells));
                if (tile.Min > max.Y || tile.Max < min.Y)
                    continue;
                AddQuad(tile, x, z, min.Y, max.Y, into);
            }
        }
    }

    private void AddQuad(Tile tile, int x, int z, float minY, float maxY, TriangleBuffer into, bool overHoles = false)
    {
        var i = (z - tile.Z * Cells) * Vertices + x - tile.X * Cells;
        if (tile.Hole[i] && !overHoles)
            return;
        float ha = tile.Height[i], hb = tile.Height[i + 1], hc = tile.Height[i + Vertices], hd = tile.Height[i + Vertices + 1];
        if (MathF.Min(MathF.Min(ha, hb), MathF.Min(hc, hd)) > maxY || MathF.Max(MathF.Max(ha, hb), MathF.Max(hc, hd)) < minY)
            return;
        float wx = x * _spacing, wz = z * _spacing;
        var a = new Vector3(wx, ha, wz);
        var b = new Vector3(wx + _spacing, hb, wz);
        var c = new Vector3(wx, hc, wz + _spacing);
        var d = new Vector3(wx + _spacing, hd, wz + _spacing);
        into.Add(a, d, b);   // counter-clockwise from above, so the cross product points up
        into.Add(a, c, d);
    }

    /// <summary>
    /// Walks the grid under a ray, cell by cell (Amanatides and Woo 1987), skipping whole tiles it passes
    /// above, and tests the two triangles of each cell it may touch.
    /// </summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit)
        => Raycast(origin, direction, maxDistance, overHoles: false, out hit);

    /// <param name="overHoles">Meet the ground that would be there where it is cut away, as a brush that mends it must.</param>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, bool overHoles, out RayHit hit)
    {
        hit = default;
        var end = origin + direction * maxDistance;
        int x = (int)MathF.Floor(origin.X / _spacing), z = (int)MathF.Floor(origin.Z / _spacing);
        int stepX = MathF.Sign(direction.X), stepZ = MathF.Sign(direction.Z);
        var deltaX = stepX != 0 ? _spacing / MathF.Abs(direction.X) : float.MaxValue;
        var deltaZ = stepZ != 0 ? _spacing / MathF.Abs(direction.Z) : float.MaxValue;
        var nextX = stepX != 0 ? ((x + (stepX > 0 ? 1 : 0)) * _spacing - origin.X) / direction.X : float.MaxValue;
        var nextZ = stepZ != 0 ? ((z + (stepZ > 0 ? 1 : 0)) * _spacing - origin.Z) / direction.Z : float.MaxValue;
        var t = 0f;
        while (t <= maxDistance)
        {
            var leave = MathF.Min(MathF.Min(nextX, nextZ), maxDistance);
            var tile = TileAt((int)MathF.Floor(x / (float)Cells), (int)MathF.Floor(z / (float)Cells));
            float y0 = origin.Y + direction.Y * t, y1 = origin.Y + direction.Y * leave;
            float low = MathF.Min(y0, y1), high = MathF.Max(y0, y1);
            if (low <= tile.Max + 0.01f && high >= tile.Min - 0.01f)
            {
                _cell.Clear();
                AddQuad(tile, x, z, low - 0.01f, high + 0.01f, _cell, overHoles);
                for (int k = 0; k < _cell.Count; ++k)
                {
                    if (!CollisionMath.SegmentTriangle(origin, end, _cell.A[k], _cell.B[k], _cell.C[k], out var s))
                        continue;
                    hit.Distance = s * maxDistance;
                    hit.Point = origin + direction * hit.Distance;
                    hit.Normal = Vector3.Dot(_cell.Normal[k], direction) > 0f ? -_cell.Normal[k] : _cell.Normal[k];
                    return true;
                }
            }
            if (leave >= maxDistance)
                return false;
            t = leave;
            if (nextX < nextZ)
            {
                x += stepX;
                nextX += deltaX;
            }
            else
            {
                z += stepZ;
                nextZ += deltaZ;
            }
        }
        return false;
    }

    private readonly TriangleBuffer _cell = new();
}

namespace Study6.Game.Terrain;

/// <summary>
/// The ground at any point, on the very triangles of the finest mesh: in tiles built when first asked about
/// and dropped when unused, whether or not the renderer has that ground loaded. Game thread only.
/// </summary>
public sealed class GroundSampler(TerrainWorld world)
{
    private const int Cells = 32;
    private const int Vertices = Cells + 1;
    private const int MaxTiles = 256;

    private sealed class Tile
    {
        public int X, Z;
        public readonly float[] Height = new float[Vertices * Vertices];
        public long Used;
    }

    private readonly Dictionary<(int, int), Tile> _tiles = [];
    private readonly TerrainBlock _block = new();
    private readonly float _spacing = world.Spacing;
    private Tile? _last;
    private long _clock;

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
        world.Build(_block, tile.X * Cells * _spacing, tile.Z * Cells * _spacing, _spacing, Vertices);
        Array.Copy(_block.Height, tile.Height, tile.Height.Length);
    }

    public float HeightAt(float x, float z)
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
        return a + slopeX * fx + slopeZ * fz;
    }
}

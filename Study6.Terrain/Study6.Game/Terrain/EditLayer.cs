using System.IO.Compression;
using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

public enum BrushKind { Raise, Lower, Smooth, Flatten, Paint, Hole, Clear, Restore }

/// <summary>A brush touch: where, how wide, how strongly, and what it does.</summary>
public struct BrushStroke
{
    public BrushKind Kind;
    public Vector2 Center;     // X, Z
    public float Radius;
    /// <summary>Metres for raising and lowering, 0..1 for the rest.</summary>
    public float Strength;
    /// <summary>Height to flatten to.</summary>
    public float Level;
    /// <summary>Surface to paint.</summary>
    public int Surface;
}

/// <summary>
/// The player's changes, the top of the stack: height offsets, painted surfaces, holes and cleared
/// foliage, kept only for the tiles that were touched. An untouched world costs nothing, and a save holds
/// only the edits. Changed on the game thread while workers read it, under a lock.
/// </summary>
public sealed class EditLayer : ITerrainLayer
{
    private const int Cells = 64;
    /// <summary>Metres between edit samples, whatever the mesh, so edits carry over from style to style.</summary>
    private const float Spacing = 1f;
    private const byte NoSurface = 255;
    private const int FormatVersion = 1;

    private sealed class Tile
    {
        public readonly float[] Offset = new float[Cells * Cells];
        public readonly byte[] Surface = new byte[Cells * Cells];
        public readonly byte[] Paint = new byte[Cells * Cells];
        public readonly byte[] Cleared = new byte[Cells * Cells];
        public readonly bool[] Hole = new bool[Cells * Cells];

        public Tile() => Array.Fill(Surface, NoSurface);
    }

    private readonly Dictionary<(int X, int Z), Tile> _tiles = [];
    private readonly ReaderWriterLockSlim _lock = new();
    private readonly TerrainBlock _before = new();

    private Tile? Find(int x, int z, out int cell)
    {
        int tx = Floor(x), tz = Floor(z);
        cell = (z - tz * Cells) * Cells + x - tx * Cells;
        return _tiles.GetValueOrDefault((tx, tz));
    }

    private static int Floor(int a) => a >= 0 ? a / Cells : (a - Cells + 1) / Cells;

    public void Apply(TerrainBlock block)
    {
        _lock.EnterReadLock();
        try
        {
            var tile = Cells * Spacing;
            foreach (var ((tx, tz), _) in _tiles)
            {
                // One sample beyond the tile interpolates toward it.
                float minX = tx * tile - Spacing, minZ = tz * tile - Spacing;
                var x0 = Math.Max(0, (int)MathF.Ceiling((minX - block.OriginX) / block.Spacing));
                var z0 = Math.Max(0, (int)MathF.Ceiling((minZ - block.OriginZ) / block.Spacing));
                // Up to but not including the next tile's own reach, so no sample is edited twice.
                for (int row = z0; row < block.Size && block.Z(row) < (tz + 1) * tile; ++row)
                {
                    for (int column = x0; column < block.Size && block.X(column) < (tx + 1) * tile; ++column)
                        ApplySample(block, column, row, tx, tz);
                }
            }
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    private void ApplySample(TerrainBlock block, int column, int row, int tx, int tz)
    {
        float gx = block.X(column) / Spacing, gz = block.Z(row) / Spacing;
        int x = (int)MathF.Floor(gx), z = (int)MathF.Floor(gz);
        // Owned by the tile of its lowest corner that exists; the others skip it.
        if (!Owns(x, z, tx, tz))
            return;
        float fx = gx - x, fz = gz - z;
        var i = row * block.Size + column;
        var strongest = 0f;
        var paint = 0f;
        for (int corner = 0; corner < 4; ++corner)
        {
            int cx = corner & 1, cz = corner >> 1;
            var weight = (cx == 0 ? 1f - fx : fx) * (cz == 0 ? 1f - fz : fz);
            if (weight <= 0f || Find(x + cx, z + cz, out var cell) is not { } t)
                continue;
            block.Height[i] += t.Offset[cell] * weight;
            block.Growth[i] *= 1f - t.Cleared[cell] / 255f * weight;
            var p = t.Paint[cell] / 255f * weight;
            if (p > 0f)
            {
                paint += p;
                if (p > strongest)
                {
                    strongest = p;
                    block.PaintSurface[i] = t.Surface[cell];
                }
            }
            if (corner == 0 && t.Hole[cell])
                block.Hole[i] = block.HasHoles = true;
        }
        if (paint > 0f)
            block.PaintStrength[i] = paint;
    }

    private bool Owns(int x, int z, int tx, int tz)
    {
        for (int corner = 0; corner < 4; ++corner)
        {
            var key = (Floor(x + (corner & 1)), Floor(z + (corner >> 1)));
            if (_tiles.ContainsKey(key))
                return key == (tx, tz);
        }
        return false;
    }

    /// <summary>
    /// Applies a brush, and returns the ground it changed. <paramref name="world"/> gives the heights before
    /// it, for smoothing and flattening.
    /// </summary>
    public Rectangle Apply(in BrushStroke stroke, TerrainWorld world)
    {
        var x0 = (int)MathF.Floor((stroke.Center.X - stroke.Radius) / Spacing) - 1;
        var z0 = (int)MathF.Floor((stroke.Center.Y - stroke.Radius) / Spacing) - 1;
        var size = (int)MathF.Ceiling(stroke.Radius * 2f / Spacing) + 4;
        if (stroke.Kind is BrushKind.Smooth or BrushKind.Flatten)
            world.Build(_before, x0 * Spacing, z0 * Spacing, Spacing, size);

        _lock.EnterWriteLock();
        try
        {
            for (int row = 1; row < size - 1; ++row)
            {
                for (int column = 1; column < size - 1; ++column)
                {
                    int x = x0 + column, z = z0 + row;
                    var offset = new Vector2(x * Spacing, z * Spacing) - stroke.Center;
                    var distance = offset.Length() / stroke.Radius;
                    if (distance >= 1f)
                        continue;
                    var falloff = 1f - Noise.SmoothStep(0.15f, 1f, distance);
                    var key = (Floor(x), Floor(z));
                    if (!_tiles.TryGetValue(key, out var tile))
                        _tiles[key] = tile = new Tile();
                    Find(x, z, out var cell);
                    var i = row * size + column;
                    switch (stroke.Kind)
                    {
                        case BrushKind.Raise:
                            tile.Offset[cell] += stroke.Strength * falloff;
                            break;
                        case BrushKind.Lower:
                            tile.Offset[cell] -= stroke.Strength * falloff;
                            break;
                        case BrushKind.Smooth:
                            var mean = (_before.Height[i - 1] + _before.Height[i + 1] + _before.Height[i - size] + _before.Height[i + size]) * 0.25f;
                            tile.Offset[cell] += (mean - _before.Height[i]) * Math.Min(1f, stroke.Strength * falloff);
                            break;
                        case BrushKind.Flatten:
                            tile.Offset[cell] += (stroke.Level - _before.Height[i]) * Math.Min(1f, stroke.Strength * falloff);
                            break;
                        case BrushKind.Paint:
                            if (tile.Surface[cell] != stroke.Surface)
                            {
                                tile.Surface[cell] = (byte)stroke.Surface;
                                tile.Paint[cell] = 0;
                            }
                            tile.Paint[cell] = (byte)Math.Min(255f, tile.Paint[cell] + 255f * stroke.Strength * falloff);
                            break;
                        case BrushKind.Hole:
                            tile.Hole[cell] = true;
                            break;
                        case BrushKind.Clear:
                            tile.Cleared[cell] = (byte)Math.Max(tile.Cleared[cell], 255f * Math.Min(1f, falloff * 2f));
                            break;
                        case BrushKind.Restore:
                            var keep = 1f - Math.Min(1f, stroke.Strength * falloff);
                            tile.Offset[cell] *= keep;
                            tile.Paint[cell] = (byte)(tile.Paint[cell] * keep);
                            tile.Cleared[cell] = (byte)(tile.Cleared[cell] * keep);
                            tile.Hole[cell] = false;
                            break;
                    }
                }
            }
        }
        finally
        {
            _lock.ExitWriteLock();
        }
        var reach = (int)MathF.Ceiling(size * Spacing);
        return new Rectangle((int)MathF.Floor(x0 * Spacing), (int)MathF.Floor(z0 * Spacing), reach, reach);
    }

    /// <summary>The squares that hold edits, in X and Z, for rebuilding what is over them.</summary>
    public Rectangle[] Areas()
    {
        const int size = (int)(Cells * Spacing);
        return [.. _tiles.Keys.Select(key => new Rectangle(key.X * size, key.Z * size, size, size))];
    }

    /// <summary>
    /// Written beside the old save, which it replaces only once it is whole and on the disk: whatever interrupts
    /// it, one of the two is left to load.
    /// </summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var unfinished = path + ".tmp";
        using (var file = File.Create(unfinished))
        {
            using (var writer = new BinaryWriter(new DeflateStream(file, CompressionLevel.Fastest, leaveOpen: true)))
                Write(writer);
            file.Flush(flushToDisk: true);
        }
        File.Move(unfinished, path, overwrite: true);
    }

    private void Write(BinaryWriter writer)
    {
        writer.Write(FormatVersion);
        writer.Write(Spacing);
        writer.Write(_tiles.Count);
        foreach (var ((x, z), tile) in _tiles)
        {
            writer.Write(x);
            writer.Write(z);
            foreach (var offset in tile.Offset)
                writer.Write(offset);
            writer.Write(tile.Surface);
            writer.Write(tile.Paint);
            writer.Write(tile.Cleared);
            foreach (var hole in tile.Hole)
                writer.Write(hole);
        }
    }

    /// <summary>Replaces the edits with saved ones; false, changing nothing, if there are none or the file is damaged.</summary>
    public bool Load(string path)
    {
        if (!File.Exists(path) || Read(path) is not { } loaded)
            return false;
        _lock.EnterWriteLock();
        try
        {
            _tiles.Clear();
            foreach (var (key, tile) in loaded)
                _tiles[key] = tile;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
        return true;
    }

    private static Dictionary<(int, int), Tile>? Read(string path)
    {
        using var reader = new BinaryReader(new DeflateStream(File.OpenRead(path), CompressionMode.Decompress));
        try
        {
            if (reader.ReadInt32() != FormatVersion || reader.ReadSingle() != Spacing)
                return null;
            var tiles = new Dictionary<(int, int), Tile>();
            for (int left = reader.ReadInt32(); left > 0; --left)
            {
                var key = (reader.ReadInt32(), reader.ReadInt32());
                var tile = new Tile();
                foreach (ref var offset in tile.Offset.AsSpan())
                    offset = reader.ReadSingle();
                reader.BaseStream.ReadExactly(tile.Surface);
                reader.BaseStream.ReadExactly(tile.Paint);
                reader.BaseStream.ReadExactly(tile.Cleared);
                foreach (ref var hole in tile.Hole.AsSpan())
                    hole = reader.ReadBoolean();
                tiles[key] = tile;
            }
            return tiles;
        }
        catch (Exception exception) when (exception is EndOfStreamException or InvalidDataException)
        {
            return null;
        }
    }
}

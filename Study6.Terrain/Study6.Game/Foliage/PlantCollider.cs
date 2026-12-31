using Microsoft.Xna.Framework;
using Study6.Game.Physics;

namespace Study6.Game.Foliage;

/// <summary>
/// Trees and rocks as collision, wherever anything moves and whatever the camera has loaded. Reads the
/// cells already planted for drawing; where there is none, or the ground has changed since, it plants the
/// one block it needs on the spot, as <see cref="TerrainCollider"/> does the ground under it. Game thread only.
/// </summary>
public sealed class PlantCollider(PlantCells plants) : IColliderSource
{
    private const int MaxBlocks = 256;

    /// <summary>One block's solid plants.</summary>
    private sealed class Block
    {
        public (int, int) Key;
        public PlantInstance[] Instances = [];
        /// <summary>Where each species ends.</summary>
        public readonly int[] Ends = new int[(int)Species.Count];
        public long Used;
    }

    private readonly Dictionary<(int, int), Block> _blocks = [];
    private readonly PlantCellBuild _build = new(grass: false);
    private readonly float _side = plants.CellSize / PlantCell.Blocks;
    private readonly TriangleBuffer _ray = new();
    private long _clock;

    /// <summary>Blocks planted for collision alone.</summary>
    public int BlockCount => _blocks.Count;

    /// <summary>Forgets blocks over a changed area.</summary>
    public void Invalidate(Rectangle area)
    {
        foreach (var key in _blocks.Keys)
        {
            var (x, z) = key;
            if (x * _side <= area.Right && (x + 1) * _side >= area.Left && z * _side <= area.Bottom && (z + 1) * _side >= area.Top)
                _blocks.Remove(key);   // allowed while going through a dictionary, unlike adding
        }
    }

    public void Gather(Vector3 min, Vector3 max, TriangleBuffer into)
    {
        const float reach = 6f;
        int x0 = (int)MathF.Floor((min.X - reach) / _side), x1 = (int)MathF.Floor((max.X + reach) / _side);
        int z0 = (int)MathF.Floor((min.Z - reach) / _side), z1 = (int)MathF.Floor((max.Z + reach) / _side);
        for (int bz = z0; bz <= z1; ++bz)
        {
            for (int bx = x0; bx <= x1; ++bx)
            {
                int cx = (int)MathF.Floor(bx / (float)PlantCell.Blocks), cz = (int)MathF.Floor(bz / (float)PlantCell.Blocks);
                var within = (bz - cz * PlantCell.Blocks) * PlantCell.Blocks + bx - cx * PlantCell.Blocks;
                var origin = new Vector3(cx * plants.CellSize, 0f, cz * plants.CellSize);
                if (plants.Find(cx, cz) is { Placed: true } cell)
                {
                    for (int s = 0; s < (int)Species.Count; ++s)
                    {
                        if (SpeciesTraits.All[s].Solid)
                            Add(cell.Instances, cell.Starts[s * PlantCell.BlockCount + within], cell.Starts[s * PlantCell.BlockCount + within + 1], s, origin, min, max, into);
                    }
                    continue;
                }
                var block = BlockAt(bx, bz, cx, cz, within);
                for (int s = 0, start = 0; s < (int)Species.Count; start = block.Ends[s++])
                    Add(block.Instances, start, block.Ends[s], s, origin, min, max, into);
            }
        }
    }

    private Block BlockAt(int x, int z, int cellX, int cellZ, int within)
    {
        if (!_blocks.TryGetValue((x, z), out var block))
        {
            if (_blocks.Count >= MaxBlocks)
            {
                foreach (var candidate in _blocks.Values)
                {
                    if (block is null || candidate.Used < block.Used)
                        block = candidate;
                }
                _blocks.Remove(block!.Key);
            }
            else
                block = new Block();
            block.Key = (x, z);
            Plant(block, cellX, cellZ, within);
            _blocks[(x, z)] = block;
        }
        block.Used = ++_clock;
        return block;
    }

    private void Plant(Block block, int cellX, int cellZ, int within)
    {
        _build.Begin(plants.Plan, cellX, cellZ, plants.CellSize, within);
        _build.Run();
        if (block.Instances.Length < _build.Count)
            block.Instances = new PlantInstance[_build.Count];
        var count = 0;
        for (int s = 0; s < (int)Species.Count; ++s)
        {
            if (SpeciesTraits.All[s].Solid)
            {
                int start = _build.Starts[s * PlantCell.BlockCount], end = _build.Starts[(s + 1) * PlantCell.BlockCount];
                Array.Copy(_build.Instances, start, block.Instances, count, end - start);
                count += end - start;
            }
            block.Ends[s] = count;
        }
    }

    private static void Add(PlantInstance[] instances, int start, int end, int species, Vector3 origin, Vector3 min, Vector3 max, TriangleBuffer into)
    {
        var traits = SpeciesTraits.All[species];
        for (int i = start; i < end; ++i)
        {
            ref var instance = ref instances[i];
            var at = origin + instance.Position;
            var radius = (traits.Trunk ? 0.5f : traits.Radius * 1.6f) * instance.Scale;
            if (at.X + radius < min.X || at.X - radius > max.X || at.Z + radius < min.Z || at.Z - radius > max.Z
                || at.Y - radius > max.Y || at.Y + traits.Height * 1.4f * instance.Scale < min.Y)
                continue;
            var solid = PlantMeshes.Solids[species];
            for (int k = 0; k < solid.Length; k += 3)
                into.Add(origin + instance.Place(solid[k]), origin + instance.Place(solid[k + 1]), origin + instance.Place(solid[k + 2]));
        }
    }

    /// <summary>Plants are met within the first 60 metres of a ray.</summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit)
    {
        hit = default;
        maxDistance = MathF.Min(maxDistance, 60f);
        var end = origin + direction * maxDistance;
        _ray.Clear();
        Gather(Vector3.Min(origin, end), Vector3.Max(origin, end), _ray);
        var best = 2f;
        for (int i = 0; i < _ray.Count; ++i)
        {
            if (!CollisionMath.SegmentTriangle(origin, end, _ray.A[i], _ray.B[i], _ray.C[i], out var t) || t >= best)
                continue;
            best = t;
            hit.Distance = t * maxDistance;
            hit.Point = origin + direction * hit.Distance;
            hit.Normal = Vector3.Dot(_ray.Normal[i], direction) > 0f ? -_ray.Normal[i] : _ray.Normal[i];
        }
        return best <= 1f;
    }
}

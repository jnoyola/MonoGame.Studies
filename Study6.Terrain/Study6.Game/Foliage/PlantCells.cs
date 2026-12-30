using Microsoft.Xna.Framework;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game.Foliage;

/// <summary>
/// The planted land: square cells of plants, or of grass, planted in the background around a point. Says
/// what grows where and draws nothing; <see cref="FoliageField"/> draws it, and <see cref="PlantCollider"/>
/// makes it solid. Game thread only.
/// </summary>
public sealed class PlantCells(TerrainWorld world, VisualStyle style, JobQueue jobs, float size, bool grass)
{
    private const int MaxInFlight = 16;

    private readonly Dictionary<(int, int), PlantCell> _cells = [];
    private readonly List<PlantCell> _wanted = [];
    private readonly List<PlantCellBuild> _building = [];
    private readonly Stack<PlantCellBuild> _free = new();
    private readonly List<(int, int)> _gone = [];
    private Comparison<PlantCell>? _byDistance;
    private Vector3 _eye;

    public float CellSize => size;
    /// <summary>What new cells are planted by.</summary>
    public PlantingPlan Plan { get; private set; } = new(world, style);
    /// <summary>Everything asked for last is planted.</summary>
    public bool Settled { get; private set; }

    /// <summary>Told of each cell newly planted in the current colours, and of each let go: for whoever draws them.</summary>
    public Action<PlantCell, PlantCellBuild>? Planted;
    public Action<PlantCell>? Forgotten;

    /// <summary>
    /// New colours. Everything goes on standing where it is: cells are planted again for how they look, and
    /// are as solid as before meanwhile.
    /// </summary>
    public void Restyle(VisualStyle newStyle) => Plan = new PlantingPlan(world, newStyle);

    public PlantCell? Find(int x, int z) => _cells.GetValueOrDefault((x, z));

    /// <summary>Plants what is missing or out of date within a range, and lists the cells there that can be drawn, nearest first.</summary>
    public void Update(Vector3 eye, float range, List<PlantCell> near)
    {
        _eye = eye;
        Finish();
        near.Clear();
        _wanted.Clear();
        var reach = (int)MathF.Ceiling(range / size);
        int ex = (int)MathF.Floor(eye.X / size), ez = (int)MathF.Floor(eye.Z / size);
        var half = world.Recipe.WorldSize * 0.5f;
        for (int z = ez - reach; z <= ez + reach; ++z)
        {
            for (int x = ex - reach; x <= ex + reach; ++x)
            {
                if ((x + 1) * size < -half || (z + 1) * size < -half || x * size > half || z * size > half)
                    continue;
                var dx = MathF.Max(0f, MathF.Max(x * size - eye.X, eye.X - (x + 1) * size));
                var dz = MathF.Max(0f, MathF.Max(z * size - eye.Z, eye.Z - (z + 1) * size));
                if (dx * dx + dz * dz > range * range)
                    continue;
                if (!_cells.TryGetValue((x, z), out var cell))
                    _cells[(x, z)] = cell = new PlantCell(x, z, size);
                if (cell.Buffer is not null && cell.Count > 0)
                    near.Add(cell);
                if (!cell.Building && (!cell.Placed || cell.BuiltPlan != Plan))
                    _wanted.Add(cell);
            }
        }
        // Near ones first: they hide what is behind them.
        near.Sort(_byDistance ??= (a, b) => Distance(a).CompareTo(Distance(b)));
        Settled = _wanted.Count == 0 && _building.Count == 0;
        if (_wanted.Count > 0)
            _wanted.Sort(_byDistance);
        for (int i = 0; i < _wanted.Count && _building.Count < MaxInFlight; ++i)
        {
            var build = _free.Count > 0 ? _free.Pop() : new PlantCellBuild(grass);
            build.Begin(_wanted[i], Plan);
            _wanted[i].Building = true;
            _building.Add(build);
            jobs.Add(build);
        }

        // Forget cells left well behind.
        if (_cells.Count > near.Count * 2 + 200)
        {
            foreach (var (key, cell) in _cells)
            {
                if (!cell.Building && Distance(cell) > range * 1.25f + size)
                {
                    Forgotten?.Invoke(cell);
                    _gone.Add(key);
                }
            }
            foreach (var key in _gone)
                _cells.Remove(key);
            _gone.Clear();
        }
    }

    private float Distance(PlantCell cell)
    {
        var dx = (cell.X + 0.5f) * size - _eye.X;
        var dz = (cell.Z + 0.5f) * size - _eye.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private void Finish()
    {
        for (int i = 0; i < _building.Count;)
        {
            var build = _building[i];
            if (!build.Done)
            {
                ++i;
                continue;
            }
            var cell = build.Cell!;
            cell.Building = false;
            cell.BuiltVersion = build.Version;
            cell.BuiltPlan = build.Plan;
            cell.Count = build.Count;
            cell.MinHeight = build.MinHeight;
            cell.MaxHeight = build.MaxHeight;
            if (build.Plan == Plan)
                Planted?.Invoke(cell, build);
            if (!grass)
            {
                // Kept for collision; the cell takes the build's array and gives it its own.
                (cell.Instances, build.Instances) = (build.Instances, cell.Instances);
                build.Starts.CopyTo(cell.Starts, 0);
            }
            build.Cell = null;
            _free.Push(build);
            _building.RemoveAt(i);
        }
    }

    /// <summary>The ground changed: what grows on it is planted again.</summary>
    public void Invalidate(Rectangle area)
    {
        foreach (var cell in _cells.Values)
        {
            if (cell.X * size <= area.Right && (cell.X + 1) * size >= area.Left && cell.Z * size <= area.Bottom && (cell.Z + 1) * size >= area.Top)
                ++cell.Version;
        }
    }

    /// <summary>Lets go of every cell's buffer, for whoever drew them.</summary>
    public void ReleaseBuffers()
    {
        foreach (var cell in _cells.Values)
        {
            cell.Buffer?.Dispose();
            cell.Buffer = null;
        }
    }
}

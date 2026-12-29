using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game.Foliage;

/// <summary>
/// The trees, rocks and grass around the camera: cells planted in the background, drawn instanced with a
/// level of detail per block. Trees reach kilometres out; grass grows
/// in small cells close by and thins with distance, its blades widening to keep the same cover (the
/// scheme of Ghost of Tsushima's grass; Wohllaib, GDC 2021, there on the GPU).
/// </summary>
public sealed class FoliageField : IDisposable
{
    private const float PlantCellSize = 128f;
    private const float GrassCellSize = 16f;
    private const int MaxInFlight = 16;
    /// <summary>Metres around the camera where plants may dissolve: a crown's width and more.</summary>
    private const float NearReach = 7f;

    private readonly GraphicsDevice _device;
    private readonly JobQueue _jobs;
    private readonly PlantMeshes _meshes;
    private readonly VisualStyle _style;
    private readonly WorldRecipe _recipe;
    private readonly PlantingPlan _plan;
    private readonly SceneEffect _effect;
    private readonly EffectTechnique _whole, _fading, _near, _grass, _shadow;
    private readonly EffectParameter? _cellOrigin, _inset, _wind, _fade, _viewport, _grassShape;

    private readonly Layer _plants;
    private readonly Layer _turf;
    private readonly VertexBufferBinding[] _streams = new VertexBufferBinding[2];
    private Vector3 _eye;

    /// <summary>How far plants and grass are drawn, metres.</summary>
    public float PlantRange = 2200f, GrassRange = 95f;
    public Vector2 WindDirection = Vector2.Normalize(new Vector2(0.8f, 0.6f));
    public float WindStrength = 1f, WindSpeed = 1f;

    public bool ShowPlants = true, ShowGrass = true;

    public int DrawnPlants { get; private set; }
    public int DrawnGrass { get; private set; }
    public bool Settled => _plants.Settled && _turf.Settled;

    public FoliageField(GraphicsDevice device, TerrainWorld world, VisualStyle style, JobQueue jobs, PlantMeshes meshes, SceneEffect effect)
    {
        _device = device;
        _jobs = jobs;
        _meshes = meshes;
        _style = style;
        _recipe = world.Recipe;
        _effect = effect;
        _plan = new PlantingPlan(world, style);
        _plants = new Layer(this, PlantCellSize, false);
        _turf = new Layer(this, GrassCellSize, true);
        _whole = effect.Technique("Plant");
        _fading = effect.Technique("PlantFading");
        _near = effect.Technique("PlantNear");
        _grass = effect.Technique("Grass");
        _shadow = effect.Technique("PlantShadow");
        _cellOrigin = effect["CellOrigin"];
        _inset = effect["Inset"];
        _wind = effect["Wind"];
        _fade = effect["Fade"];
        _viewport = effect["ViewportSize"];
        _grassShape = effect["GrassShape"];
    }

    /// <summary>A set of cells of one size, kept around the camera.</summary>
    private sealed class Layer(FoliageField field, float size, bool grass)
    {
        public readonly Dictionary<(int, int), PlantCell> Cells = [];
        public readonly List<PlantCell> Near = [];
        private readonly List<PlantCell> _wanted = [];
        private readonly List<PlantCellBuild> _building = [];
        private readonly Stack<PlantCellBuild> _free = new();
        private readonly Stack<VertexBuffer> _buffers = new();
        private readonly List<(int, int)> _gone = [];
        private Comparison<PlantCell>? _byDistance;
        public bool Settled;

        private float Distance(PlantCell cell)
        {
            var dx = (cell.X + 0.5f) * size - field._eye.X;
            var dz = (cell.Z + 0.5f) * size - field._eye.Z;
            return MathF.Sqrt(dx * dx + dz * dz);
        }

        public void Update(float range)
        {
            Finish();
            Near.Clear();
            _wanted.Clear();
            var eye = field._eye;
            var reach = (int)MathF.Ceiling(range / size);
            int ex = (int)MathF.Floor(eye.X / size), ez = (int)MathF.Floor(eye.Z / size);
            var half = field._recipe.WorldSize * 0.5f;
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
                    if (!Cells.TryGetValue((x, z), out var cell))
                        Cells[(x, z)] = cell = new PlantCell(x, z, size);
                    if (cell.Built && cell.Count > 0)
                        Near.Add(cell);
                    if (!cell.Building && !cell.Built)
                        _wanted.Add(cell);
                }
            }
            // Near ones first: they hide what is behind them.
            Near.Sort(_byDistance ??= (a, b) => Distance(a).CompareTo(Distance(b)));
            Settled = _wanted.Count == 0 && _building.Count == 0;
            if (_wanted.Count > 0)
                _wanted.Sort(_byDistance);
            for (int i = 0; i < _wanted.Count && _building.Count < MaxInFlight; ++i)
            {
                var build = _free.Count > 0 ? _free.Pop() : new PlantCellBuild(field._plan, grass);
                build.Begin(_wanted[i]);
                _wanted[i].Building = true;
                _building.Add(build);
                field._jobs.Add(build);
            }

            // Forget cells left well behind.
            if (Cells.Count > Near.Count * 2 + 200)
            {
                foreach (var (key, cell) in Cells)
                {
                    if (!cell.Building && Distance(cell) > range * 1.25f + size)
                    {
                        Release(cell);
                        _gone.Add(key);
                    }
                }
                foreach (var key in _gone)
                    Cells.Remove(key);
                _gone.Clear();
            }
        }

        private void Release(PlantCell cell)
        {
            if (cell.Buffer is not null && grass)
                _buffers.Push(cell.Buffer);
            else
                cell.Buffer?.Dispose();
            cell.Buffer = null;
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
                cell.Built = true;
                cell.Count = build.Count;
                cell.MinHeight = build.MinHeight;
                cell.MaxHeight = build.MaxHeight;
                if (build.Count > 0)
                {
                    if (cell.Buffer is null || cell.Buffer.VertexCount < build.Count)
                    {
                        Release(cell);
                        // Grass cells hold about the same each, so their buffers are passed on.
                        if (grass && _buffers.TryPeek(out var spare) && spare.VertexCount >= build.Count)
                            cell.Buffer = _buffers.Pop();
                        else
                            cell.Buffer = new DynamicVertexBuffer(field._device, PlantInstance.Declaration,
                                grass ? (build.Count + 255) / 256 * 256 : build.Count, BufferUsage.WriteOnly);
                    }
                    ((DynamicVertexBuffer)cell.Buffer).SetData(build.Instances, 0, build.Count, SetDataOptions.Discard);
                }
                if (!grass)
                    build.Starts.CopyTo(cell.Starts, 0);
                build.Cell = null;
                _free.Push(build);
                _building.RemoveAt(i);
            }
        }

        public void Dispose()
        {
            foreach (var cell in Cells.Values)
                cell.Buffer?.Dispose();
            foreach (var buffer in _buffers)
                buffer.Dispose();
        }
    }

    public void Update(Vector3 eye, bool wait = false)
    {
        _eye = eye;
        do
        {
            _plants.Update(PlantRange);
            _turf.Update(GrassRange);
            if (wait)
                _jobs.Wait();
        }
        while (wait && !Settled);
    }

    public void Draw(SceneFrame frame)
    {
        DrawnPlants = DrawnGrass = 0;
        _effect.Begin(frame);
        _wind?.SetValue(new Vector4(WindDirection, WindStrength, WindSpeed));
        _viewport?.SetValue(frame.Viewport);
        if (ShowGrass)
            DrawTurf(frame);
        if (!ShowPlants)
            return;
        foreach (var cell in _plants.Near)
        {
            if (!frame.Sees(cell.Origin + new Vector3(-6f, cell.MinHeight - 2f, -6f), cell.Origin + new Vector3(cell.Size + 6f, cell.MaxHeight + 18f, cell.Size + 6f)))
                continue;
            _cellOrigin?.SetValue(cell.Origin - frame.Eye);
            for (int s = 0; s < (int)Species.Count; ++s)
            {
                if (cell.Starts[s * PlantCell.BlockCount] != cell.Starts[(s + 1) * PlantCell.BlockCount])
                    DrawSpecies(cell, (Species)s, frame);
            }
        }
    }

    /// <summary>
    /// Runs of blocks at the same level go in one draw. Around the distance where levels change both are
    /// drawn, dithered into each other.
    /// </summary>
    private void DrawSpecies(PlantCell cell, Species species, SceneFrame frame)
    {
        var traits = SpeciesTraits.All[(int)species];
        var first = (int)species * PlantCell.BlockCount;
        int runLevel = -1, runStart = 0, runEnd = 0;
        for (int b = 0; b < PlantCell.BlockCount; ++b)
        {
            int start = cell.Starts[first + b], end = cell.Starts[first + b + 1];
            if (start == end)
                continue;
            var side = cell.Size / PlantCell.Blocks;
            var centre = cell.Origin + new Vector3(((b % PlantCell.Blocks) + 0.5f) * side, (cell.MinHeight + cell.MaxHeight) * 0.5f, ((b / PlantCell.Blocks) + 0.5f) * side);
            var distance = MathF.Max(0f, Vector3.Distance(centre, frame.Eye) - side * 0.5f);
            var (level, blend) = LevelAt(traits, distance);
            if (blend > 0f)
            {
                if (level < PlantMeshes.Levels)
                    DrawRun(cell, species, level, start, end, -blend);
                if (level + 1 < PlantMeshes.Levels)
                    DrawRun(cell, species, level + 1, start, end, blend);
                continue;
            }
            if (level >= PlantMeshes.Levels)
                continue;
            // Around the camera itself, blocks go alone: dissolving costs the GPU its early depth test.
            var beside = new Vector2(MathF.Abs(centre.X - frame.Eye.X), MathF.Abs(centre.Z - frame.Eye.Z));
            if (MathF.Max(beside.X, beside.Y) < side * 0.5f + NearReach)
            {
                DrawRun(cell, species, level, start, end, 1f, near: true);
                continue;
            }
            if (level == runLevel && start == runEnd)
            {
                runEnd = end;
                continue;
            }
            if (runLevel >= 0)
                DrawRun(cell, species, runLevel, runStart, runEnd, 1f);
            (runLevel, runStart, runEnd) = (level, start, end);
        }
        if (runLevel >= 0)
            DrawRun(cell, species, runLevel, runStart, runEnd, 1f);
    }

    /// <summary>The level at a distance, and how far it has given way to the next. Past the last: nothing.</summary>
    private static (int Level, float Blend) LevelAt(SpeciesTraits traits, float distance)
    {
        for (int level = 0; level < PlantMeshes.Levels; ++level)
        {
            var end = level switch { 0 => traits.NearRange, 1 => traits.MiddleRange, _ => traits.FarRange };
            if (distance < end * 0.88f)
                return (level, 0f);
            if (distance < end)
                return (level, (distance / end - 0.88f) / 0.12f);
        }
        return (PlantMeshes.Levels, 0f);
    }

    private void DrawRun(PlantCell cell, Species species, int level, int start, int end, float fade, bool near = false)
    {
        var technique = near ? _near : fade == 1f ? _whole : _fading;
        _effect.Effect.CurrentTechnique = technique;
        _fade?.SetValue(fade);
        Submit(_meshes[species, level], cell.Buffer!, start, end - start, technique);
        DrawnPlants += end - start;
    }

    private void Submit(PlantMesh mesh, VertexBuffer instances, int start, int count, EffectTechnique technique)
    {
        _streams[0] = new VertexBufferBinding(mesh.Vertices);
        _streams[1] = new VertexBufferBinding(instances, start, 1);
        _device.SetVertexBuffers(_streams);
        _device.Indices = mesh.Indices;
        technique.Passes[0].Apply();
        _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.Triangles, count);
    }

    private void DrawTurf(SceneFrame frame)
    {
        if (_turf.Near.Count == 0)
            return;
        _effect.Effect.CurrentTechnique = _grass;
        _device.RasterizerState = RasterizerState.CullNone;
        var height = _recipe.Grass.Height * _style.GrassHeight;
        foreach (var cell in _turf.Near)
        {
            var min = cell.Origin + new Vector3(-1f, cell.MinHeight - 0.5f, -1f);
            var max = cell.Origin + new Vector3(cell.Size + 1f, cell.MaxHeight + 1.5f, cell.Size + 1f);
            if (!frame.Sees(min, max))
                continue;
            var away = Vector3.Max(Vector3.Zero, Vector3.Max(min - frame.Eye, frame.Eye - max)).Length();
            if (away > GrassRange)
                continue;
            var share = 1f - 0.72f * Noise.SmoothStep(GrassRange * 0.12f, GrassRange * 0.8f, away);
            var level = away < 14f ? 0 : away < 38f ? 1 : 2;
            var count = Math.Max(1, (int)(cell.Count * share));
            _grassShape?.SetValue(new Vector4(height, _style.GrassWidth, GrassRange, 1f / MathF.Sqrt(share)));
            _cellOrigin?.SetValue(cell.Origin - frame.Eye);
            Submit(_meshes.Grass[level], cell.Buffer!, 0, count, _grass);
            DrawnGrass += count;
        }
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void DrawShadow(SceneFrame frame, SunShadows shadows, int cascade)
    {
        if (!ShowPlants)
            return;
        _effect.BeginShadow(frame, shadows.Matrices[cascade]);
        _wind?.SetValue(new Vector4(WindDirection, WindStrength, WindSpeed));
        _effect.Effect.CurrentTechnique = _shadow;
        var level = Math.Min(cascade, 2);
        foreach (var cell in _plants.Near)
        {
            var origin = cell.Origin - frame.Eye;
            if (!shadows.Casts(cascade, origin + new Vector3(-6f, cell.MinHeight, -6f), origin + new Vector3(cell.Size + 6f, cell.MaxHeight + 16f, cell.Size + 6f)))
                continue;
            _cellOrigin?.SetValue(origin);
            var side = cell.Size / PlantCell.Blocks;
            for (int s = 0; s < (int)Species.Count; ++s)
            {
                if (cascade == 3 && s is (int)Species.Bush or (int)Species.Rock)
                    continue;
                var traits = SpeciesTraits.All[s];
                _inset?.SetValue(traits.Trunk ? 0f : traits.Radius * 0.12f);
                int runStart = -1, runEnd = -1;
                for (int b = 0; b < PlantCell.BlockCount; ++b)
                {
                    int start = cell.Starts[s * PlantCell.BlockCount + b], end = cell.Starts[s * PlantCell.BlockCount + b + 1];
                    if (start == end)
                        continue;
                    var corner = origin + new Vector3((b % PlantCell.Blocks) * side - 5f, cell.MinHeight, (b / PlantCell.Blocks) * side - 5f);
                    if (!shadows.Casts(cascade, corner, corner + new Vector3(side + 10f, cell.MaxHeight - cell.MinHeight + 16f, side + 10f)))
                        continue;
                    if (start == runEnd)
                    {
                        runEnd = end;
                        continue;
                    }
                    if (runStart >= 0)
                        Submit(_meshes[(Species)s, level], cell.Buffer!, runStart, runEnd - runStart, _shadow);
                    (runStart, runEnd) = (start, end);
                }
                if (runStart >= 0)
                    Submit(_meshes[(Species)s, level], cell.Buffer!, runStart, runEnd - runStart, _shadow);
            }
        }
    }

    public void Dispose()
    {
        _jobs.Wait();
        _plants.Dispose();
        _turf.Dispose();
    }
}

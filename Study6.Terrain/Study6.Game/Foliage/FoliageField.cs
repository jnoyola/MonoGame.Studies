using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game.Foliage;

/// <summary>
/// Draws the trees, rocks and grass around the camera: cells planted in the background, instanced with a
/// level of detail per block. Trees reach kilometres out; grass grows in small cells close by and thins with
/// distance, its blades widening to keep the same cover (the
/// scheme of Ghost of Tsushima's grass; Wohllaib, GDC 2021, there on the GPU).
/// </summary>
public sealed class FoliageField : IDisposable
{
    private const float GrassCellSize = 16f;
    /// <summary>Metres around the camera where plants may dissolve: as far as it stands from its target, and a crown's width.</summary>
    private const float NearReach = 11f;
    private const int BenderCount = 8;

    private readonly GraphicsDevice _device;
    private readonly JobQueue _jobs;
    private readonly PlantMeshes _meshes;
    private readonly VisualStyle _style;
    private readonly WorldRecipe _recipe;
    private readonly SceneEffect _effect;
    private readonly EffectTechnique _whole, _fading, _near, _grass, _shadow;
    private readonly EffectParameter? _cellOrigin, _inset, _wind, _fade, _viewport, _grassShape, _benders, _watchedPoint;

    private readonly PlantCells _plants, _turf;
    private readonly List<PlantCell> _nearPlants = [], _nearTurf = [];
    private readonly Stack<VertexBuffer> _spare = new();
    private readonly VertexBufferBinding[] _streams = new VertexBufferBinding[2];
    private readonly Vector4[] _bend = new Vector4[BenderCount];
    private readonly Vector4[] _bendRelative = new Vector4[BenderCount];
    private int _nextBender;

    /// <summary>How far plants and grass are drawn, metres.</summary>
    public float PlantRange = 2200f, GrassRange = 95f;
    public Vector2 WindDirection = Vector2.Normalize(new Vector2(0.8f, 0.6f));
    public float WindStrength = 1f, WindSpeed = 1f;

    /// <summary>
    /// What the camera follows, if anything: leaves between the two dissolve, so walking under a tree
    /// never hides the character. Set each frame.
    /// </summary>
    public Vector3? Watched;

    public bool ShowPlants = true, ShowGrass = true;

    public int DrawnPlants { get; private set; }
    public int DrawnGrass { get; private set; }
    public bool Settled => _plants.Settled && _turf.Settled;

    /// <param name="plants">The trees and rocks, which outlast this: others go by them too.</param>
    public FoliageField(GraphicsDevice device, TerrainWorld world, PlantCells plants, VisualStyle style, JobQueue jobs, PlantMeshes meshes, SceneEffect effect)
    {
        _device = device;
        _jobs = jobs;
        _meshes = meshes;
        _style = style;
        _recipe = world.Recipe;
        _effect = effect;
        _plants = plants;
        _plants.Planted = (cell, build) => Upload(cell, build, grass: false);
        _plants.Forgotten = cell => Release(cell, grass: false);
        _turf = new PlantCells(world, style, jobs, GrassCellSize, grass: true)
        {
            Planted = (cell, build) => Upload(cell, build, grass: true),
            Forgotten = cell => Release(cell, grass: true),
        };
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
        _benders = effect["Benders"];
        _watchedPoint = effect["Watched"];
    }

    /// <summary>Takes a newly planted cell to the GPU.</summary>
    private void Upload(PlantCell cell, PlantCellBuild build, bool grass)
    {
        if (build.Count == 0)
            return;
        if (cell.Buffer is null || cell.Buffer.VertexCount < build.Count)
        {
            Release(cell, grass);
            // Grass cells hold about the same each, so their buffers are passed on.
            if (grass && _spare.TryPeek(out var spare) && spare.VertexCount >= build.Count)
                cell.Buffer = _spare.Pop();
            else
                cell.Buffer = new DynamicVertexBuffer(_device, PlantInstance.Declaration,
                    grass ? (build.Count + 255) / 256 * 256 : build.Count, BufferUsage.WriteOnly);
        }
        ((DynamicVertexBuffer)cell.Buffer).SetData(build.Instances, 0, build.Count, SetDataOptions.Discard);
    }

    private void Release(PlantCell cell, bool grass)
    {
        if (cell.Buffer is not null && grass)
            _spare.Push(cell.Buffer);
        else
            cell.Buffer?.Dispose();
        cell.Buffer = null;
    }

    public void Update(Vector3 eye, float dt, bool wait = false)
    {
        for (int i = 0; i < BenderCount; ++i)
            _bend[i].W = MathF.Max(0f, _bend[i].W - dt * 0.9f);   // springs back
        do
        {
            _plants.Update(eye, PlantRange, _nearPlants);
            _turf.Update(eye, GrassRange, _nearTurf);
            if (wait)
                _jobs.Wait();
        }
        while (wait && !Settled);
    }

    /// <summary>Pushes grass aside here for a moment. Close to the last push, moves that one along.</summary>
    public void Bend(Vector3 at, float radius)
    {
        for (int i = 0; i < BenderCount; ++i)
        {
            if (_bend[i].W > 0f && Vector3.DistanceSquared(new Vector3(_bend[i].X, _bend[i].Y, _bend[i].Z), at) < 0.16f)
            {
                _bend[i].W = MathF.Max(_bend[i].W, radius);
                return;
            }
        }
        _bend[_nextBender] = new Vector4(at, radius);
        _nextBender = (_nextBender + 1) % BenderCount;
    }

    /// <summary>The ground changed: its grass grows again.</summary>
    public void Invalidate(Rectangle area) => _turf.Invalidate(area);

    public void Draw(SceneFrame frame)
    {
        DrawnPlants = DrawnGrass = 0;
        _effect.Begin(frame);
        _wind?.SetValue(new Vector4(WindDirection, WindStrength, WindSpeed));
        _viewport?.SetValue(frame.Viewport);
        _watchedPoint?.SetValue(Watched is { } watched ? watched - frame.Eye : Vector3.Zero);
        if (ShowGrass)
            DrawTurf(frame);
        if (!ShowPlants)
            return;
        foreach (var cell in _nearPlants)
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
        if (_nearTurf.Count == 0)
            return;
        for (int i = 0; i < BenderCount; ++i)
            _bendRelative[i] = new Vector4(_bend[i].X - frame.Eye.X, _bend[i].Y - frame.Eye.Y, _bend[i].Z - frame.Eye.Z, _bend[i].W);
        _benders?.SetValue(_bendRelative);
        _effect.Effect.CurrentTechnique = _grass;
        _device.RasterizerState = RasterizerState.CullNone;
        var height = _recipe.Grass.Height * _style.GrassHeight;
        foreach (var cell in _nearTurf)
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
        foreach (var cell in _nearPlants)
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
        _plants.Planted = null;
        _plants.Forgotten = null;
        _plants.ReleaseBuffers();
        _turf.ReleaseBuffers();
        foreach (var buffer in _spare)
            buffer.Dispose();
    }
}

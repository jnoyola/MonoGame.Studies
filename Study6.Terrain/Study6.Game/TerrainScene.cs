using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Foliage;
using Study6.Game.Interaction;
using Study6.Game.Physics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game;

/// <summary>
/// The terrain as a game uses it: open a world in a style, move the camera, change the ground, ask what is
/// where, and draw. Holds the systems and calls them in order; the work stays in them.
/// </summary>
public sealed class TerrainScene : IDisposable
{
    private const float PlantCellSize = 128f;

    private readonly GraphicsDevice _device;
    private readonly JobQueue _jobs = new();
    private readonly Effect _mapWrite;
    private readonly SceneEffect _sky, _foliageEffect;
    private readonly VertexBuffer _screen;
    private readonly SceneTargets _targets;
    private readonly LensRenderer _lens;
    private readonly WaterlineFinder _waterline;
    private readonly Dictionary<WorldRecipe, WorldBuilder.Result> _built = [];
    private Task<WorldBuilder.Result>? _building;
    private WorldRecipe? _nextRecipe;
    private VisualStyle _nextStyle = VisualStyle.Natural;
    private PlantForm? _plantForm;
    private ITerrainLayer[] _layers = [], _nextLayers = [];

    public readonly LandscapeRenderer Renderer;
    public readonly SunShadows Shadows;
    public readonly SceneFrame Frame = new();
    public readonly SceneEffect StampEffect;
    public readonly TrackMap Tracks;
    public readonly Sea Sea = new();

    // The open world.
    public TerrainWorld World { get; private set; } = null!;
    public VisualStyle Style { get; private set; } = VisualStyle.Natural;
    public Landscape Landscape { get; private set; } = null!;
    /// <summary>What grows where: drawn by <see cref="Foliage"/>, solid through <see cref="Trunks"/>.</summary>
    public PlantCells Plants { get; private set; } = null!;
    public PlantCollider Trunks { get; private set; } = null!;
    public FoliageField Foliage { get; private set; } = null!;
    public PlantMeshes Meshes { get; private set; } = null!;
    public TerrainCollider Ground { get; private set; } = null!;
    public CollisionWorld Collision { get; private set; } = null!;

    /// <summary>The water the camera is at or under, as of <see cref="Prepare"/>.</summary>
    public CameraWater CameraWater { get; private set; }

    public bool IsOpen => World is not null;
    public bool IsBuilding => _building is not null;
    /// <summary>A new landscape is still loading: nothing to see or stand on yet.</summary>
    public bool IsLoading { get; private set; }
    /// <summary>Everything the camera needs is loaded.</summary>
    public bool Settled => Landscape.Settled && (!ShowFoliage || Foliage.Settled);
    public float Hour = 10f;

    // For comparing.
    public bool ShowFoliage = true, ShowShadows = true, ShowWater = true;

    public TerrainScene(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _mapWrite = content.Load<Effect>("Effects/MapWrite");
        _sky = new SceneEffect(content.Load<Effect>("Effects/Sky"));
        _foliageEffect = new SceneEffect(content.Load<Effect>("Effects/Foliage"));
        StampEffect = new SceneEffect(content.Load<Effect>("Effects/Tracks"));
        Renderer = new LandscapeRenderer(device, content);
        Tracks = new TrackMap(device);
        Frame.NoiseMap = SurfacePatterns.NoiseMap(device);
        _screen = new VertexBuffer(device, VertexPosition.VertexDeclaration, 3, BufferUsage.WriteOnly);
        _screen.SetData(new VertexPosition[] { new(new Vector3(-1f, -1f, 0f)), new(new Vector3(-1f, 3f, 0f)), new(new Vector3(3f, -1f, 0f)) });
        _targets = new SceneTargets(device);
        _lens = new LensRenderer(device, content, _screen);
        Shadows = new SunShadows(device, content.Load<Effect>("Effects/Wipe"), _screen);
        _waterline = new WaterlineFinder(this);
    }

    /// <summary>Starts opening a world in a style: simulated in the background the first time. See <see cref="TryFinishOpening"/>.</summary>
    /// <param name="layers">The game's own changes to the land, over rivers and roads and under the player's edits.</param>
    public void Open(WorldRecipe recipe, VisualStyle style, params ITerrainLayer[] layers)
    {
        _nextLayers = layers;
        _nextStyle = style;
        _nextRecipe = recipe;
        _building = _built.TryGetValue(recipe, out var result) ? Task.FromResult(result) : Task.Run(() => WorldBuilder.Build(recipe));
    }

    /// <summary>Swaps the new world in once it is ready; true on that frame.</summary>
    public bool TryFinishOpening(bool wait)
    {
        if (_building is null || (!wait && !_building.IsCompleted))
            return false;
        var result = _building.GetAwaiter().GetResult();
        _building = null;
        var recipe = _nextRecipe!;
        Style = _nextStyle;
        _built[recipe] = result;
        var changed = World is null || World.Recipe != recipe;
        if (changed || World!.Spacing != Style.MeshSpacing || !_nextLayers.SequenceEqual(_layers))
        {
            _layers = _nextLayers;
            var edits = changed ? null : World!.Edits;
            Foliage?.Dispose();
            Landscape?.Dispose();
            World = new TerrainWorld(recipe, result, Style.MeshSpacing, edits, _layers);
            Landscape = new Landscape(_device, World, _jobs, _mapWrite);
            Ground = new TerrainCollider(World);
            Plants = new PlantCells(World, Style, _jobs, PlantCellSize, grass: false);
            Trunks = new PlantCollider(Plants);
            Collision = new CollisionWorld(Ground, Trunks);
            Landscape.Hurry = IsLoading = true;
        }
        else
        {
            Foliage.Dispose();
            Plants.Restyle(Style);
        }
        if (changed)
        {
            Hour = recipe.Hour;
            Tracks.Clear();
        }
        if (_plantForm != Style.Plants)
        {
            Meshes?.Dispose();
            Meshes = new PlantMeshes(_device, Style.Plants);
            _plantForm = Style.Plants;
        }
        Foliage = new FoliageField(_device, World, Plants, Style, _jobs, Meshes, _foliageEffect);
        SetSea(changed ? recipe.Sea : Sea.State, now: true);
        Renderer.Dress(recipe, Style);
        Renderer.DressWater(_lens.Effect, recipe, Style);
        return changed;
    }

    /// <summary>Changes the sea, over a few seconds.</summary>
    public void SetSea(SeaState state, bool now = false) => Sea.Set(state, Style.MeshSpacing, World.Recipe.WorldSize, now);

    /// <summary>Height of the water's surface over a place at this moment, with its waves; what floats goes by this.</summary>
    public float WaterHeight(float x, float z, in GroundSample ground, out Vector2 lean)
    {
        lean = default;
        if (ground.Depth <= 0f)
            return ground.Water;
        var sea = Sea.At(x, z, ground.Depth, ground.Water, World.Map.CoastAt(x, z));
        lean = sea.Lean;
        return ground.Water + sea.Height;
    }

    /// <summary>Changes the ground: what is drawn, stood on and growing there follows, within a frame or two.</summary>
    public void Apply(in BrushStroke stroke) => Invalidate(World.Edits.Apply(in stroke, World));

    private void Invalidate(Rectangle area)
    {
        Landscape.Invalidate(area);
        Ground.Invalidate(area);
        Plants.Invalidate(area);
        Trunks.Invalidate(area);
        Foliage.Invalidate(area);
        Shadows.Refresh = true;
    }

    public void SaveEdits(string path) => World.Edits.Save(path);

    public bool LoadEdits(string path)
    {
        var before = World.Edits.Areas();
        if (!World.Edits.Load(path))
            return false;
        // What was edited goes back, what is edited comes in; the rest of the world stands.
        foreach (var area in before.Union(World.Edits.Areas()))
            Invalidate(area);
        return true;
    }

    /// <summary>
    /// Loads what the camera needs and draws shadows and tracks: everything that isn't the screen, which
    /// comes next, in <see cref="Draw"/>. <paramref name="wait"/> holds the frame until all of it is loaded.
    /// </summary>
    public void Prepare(Vector3 eye, Matrix view, Matrix projection, float time, float dt, bool wait, Action<int>? drawCasters)
    {
        Frame.SetCamera(eye, view, projection, _device.Viewport);
        Frame.Time = time;
        Frame.Style = Style;
        Frame.Air = Atmosphere.At(Hour, World.Recipe, Style);
        Frame.Visibility = World.Recipe.Visibility;
        Frame.Clouds = World.Recipe.CloudCover;

        Sea.Update(dt);
        Renderer.WaveReach = Sea.Highest;
        Renderer.Wash = 0.1f + MathF.Min(Sea.Breakers, 3.4f) * 0.22f;
        Landscape.Update(eye, wait);
        Foliage.Update(eye, dt, wait);
        if (IsLoading && Landscape.Settled && Foliage.Settled)
            Landscape.Hurry = IsLoading = false;
        CameraWater = ShowWater ? _waterline.Find(eye, dt) : default;
        Tracks.Draw(StampEffect.Effect, eye, dt);

        Shadows.Update(Frame, World.Map, wait);
        Shadows.Begin();
        for (int cascade = 0; cascade < SunShadows.Cascades; ++cascade)
        {
            if (!Shadows.Due[cascade])
                continue;
            Shadows.SetCascade(cascade);
            if (!ShowShadows)
                continue;
            Renderer.DrawShadow(Landscape, Frame, Shadows, cascade);
            if (ShowFoliage)
                Foliage.DrawShadow(Frame, Shadows, cascade);
            drawCasters?.Invoke(cascade);
        }
    }

    /// <summary>
    /// Draws the world to the screen. <paramref name="drawSolids"/> draws the game's own among it, and
    /// <paramref name="drawAir"/> what floats in front, over the water: dust and spray. It is given the scene
    /// without water, to be hidden by, when there is water; or nothing, when the depth buffer has it all.
    /// </summary>
    public void Draw(Action drawSolids, Action<Texture2D?> drawAir)
    {
        _targets.Begin();
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        Renderer.Draw(Landscape, Frame, Tracks);
        if (ShowFoliage)
            Foliage.Draw(Frame);
        drawSolids();

        // Behind everything drawn, so its pixels are only shaded where they show.
        _sky.Begin(Frame);
        _sky["InverseViewProjection"]?.SetValue(Matrix.Invert(Frame.ViewProjection));
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_screen);
        _sky.Effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, 1);
        var watered = ShowWater && Renderer.SeesWater(Landscape, Frame);
        if (watered)
        {
            _lens.BeginWater(_targets, Frame);
            Renderer.DrawWater(Landscape, Frame, _targets.Scene, Sea, CameraWater.Near);
        }
        drawAir(watered ? _targets.Scene : null);
        _lens.Draw(_targets, watered ? _targets.Watered : _targets.Scene, Frame, CameraWater);
    }

    /// <param name="alpha">How far the frame lies between the stones' last two steps, 0..1.</param>
    public void DrawStones(Stones stones, float alpha)
    {
        _foliageEffect.Begin(Frame);
        stones.Draw(_foliageEffect, Meshes, _foliageEffect.Technique("Plant"), Frame.Eye, alpha);
    }

    public void DrawStoneShadows(Stones stones, float alpha, int cascade)
    {
        _foliageEffect.BeginShadow(Frame, Shadows.Matrices[cascade]);
        _foliageEffect["Inset"]?.SetValue(0f);
        stones.Draw(_foliageEffect, Meshes, _foliageEffect.Technique("PlantShadow"), Frame.Eye, alpha);
    }

    public void Dispose()
    {
        Foliage?.Dispose();
        Landscape?.Dispose();
        Meshes?.Dispose();
        _jobs.Dispose();
        Renderer.Dispose();
        Shadows.Dispose();
        Tracks.Dispose();
        _targets.Dispose();
        _screen.Dispose();
        Frame.NoiseMap?.Dispose();
    }
}

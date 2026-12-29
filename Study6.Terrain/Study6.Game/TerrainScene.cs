using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;
using Study6.Game.Threading;

namespace Study6.Game;

/// <summary>
/// The terrain as a game uses it: open a world, move the camera, ask how high the ground is, and draw.
/// Holds the systems and calls them in order; the work stays in them.
/// </summary>
public sealed class TerrainScene : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly JobQueue _jobs = new();
    private readonly Effect _mapWrite;
    private readonly SceneEffect _sky;
    private readonly VertexBuffer _screen;
    private Task<WorldBuilder.Result>? _building;
    private WorldRecipe? _nextRecipe;
    private ITerrainLayer[] _layers = [], _nextLayers = [];

    public readonly LandscapeRenderer Renderer;
    public readonly SceneFrame Frame = new();

    // The open world.
    public TerrainWorld World { get; private set; } = null!;
    public Landscape Landscape { get; private set; } = null!;
    public GroundSampler Ground { get; private set; } = null!;

    public bool IsOpen => World is not null;
    public bool IsBuilding => _building is not null;
    /// <summary>A new landscape is still loading: nothing to see yet.</summary>
    public bool IsLoading { get; private set; }
    /// <summary>Everything the camera needs is loaded.</summary>
    public bool Settled => Landscape.Settled;

    public TerrainScene(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _mapWrite = content.Load<Effect>("Effects/MapWrite");
        _sky = new SceneEffect(content.Load<Effect>("Effects/Sky"));
        Renderer = new LandscapeRenderer(device, content);
        _screen = new VertexBuffer(device, VertexPosition.VertexDeclaration, 3, BufferUsage.WriteOnly);
        _screen.SetData(new VertexPosition[] { new(new Vector3(-1f, -1f, 0f)), new(new Vector3(-1f, 3f, 0f)), new(new Vector3(3f, -1f, 0f)) });
    }

    /// <summary>Starts opening a world: simulated in the background. See <see cref="TryFinishOpening"/>.</summary>
    /// <param name="layers">The game's own changes to the land, over rivers and roads.</param>
    public void Open(WorldRecipe recipe, params ITerrainLayer[] layers)
    {
        _nextLayers = layers;
        _nextRecipe = recipe;
        _building = Task.Run(() => WorldBuilder.Build(recipe));
    }

    /// <summary>Swaps the new world in once it is ready; true on that frame.</summary>
    public bool TryFinishOpening(bool wait)
    {
        if (_building is null || (!wait && !_building.IsCompleted))
            return false;
        var result = _building.GetAwaiter().GetResult();
        _building = null;
        var recipe = _nextRecipe!;
        _layers = _nextLayers;
        Landscape?.Dispose();
        World = new TerrainWorld(recipe, result, _layers);
        Landscape = new Landscape(_device, World, _jobs, _mapWrite);
        Ground = new GroundSampler(World);
        Landscape.Hurry = IsLoading = true;
        return true;
    }

    /// <summary>
    /// Loads what the camera needs: everything that isn't the screen, which comes next, in <see cref="Draw"/>.
    /// <paramref name="wait"/> holds the frame until all of it is loaded.
    /// </summary>
    public void Prepare(Vector3 eye, Matrix view, Matrix projection, bool wait)
    {
        Frame.SetCamera(eye, view, projection);

        Landscape.Update(eye, wait);
        if (IsLoading && Landscape.Settled)
            Landscape.Hurry = IsLoading = false;
    }

    /// <summary>Draws the world to the screen.</summary>
    public void Draw()
    {
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Black, 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        Renderer.Draw(Landscape, Frame);

        // Behind everything drawn, so its pixels are only shaded where they show.
        _sky.Begin(Frame);
        _sky["InverseViewProjection"]?.SetValue(Matrix.Invert(Frame.ViewProjection));
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SetVertexBuffer(_screen);
        _sky.Effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, 1);
    }

    public void Dispose()
    {
        Landscape?.Dispose();
        _jobs.Dispose();
        _screen.Dispose();
    }
}

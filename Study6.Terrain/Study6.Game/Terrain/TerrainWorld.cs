using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

/// <summary>
/// A world ready to be asked about: the stack of layers that makes its ground, and the rules that surface
/// it. Any square of it can be built at any spacing, from any thread; rendering, ground samples and foliage are
/// all built this way, and nothing but the coarse map stays in memory.
/// </summary>
public sealed class TerrainWorld
{
    private readonly ITerrainLayer[] _layers;

    public readonly WorldRecipe Recipe;
    public readonly MacroMap Map;
    public readonly SurfaceClassifier Surfaces;
    public readonly Vector3 Start;
    /// <summary>Metres between vertices of the finest mesh: the ground that is walked on.</summary>
    public readonly float Spacing;

    /// <param name="extra">A game's own layers, over rivers and roads.</param>
    public TerrainWorld(WorldRecipe recipe, WorldBuilder.Result built, float spacing, params ITerrainLayer[] extra)
    {
        Recipe = recipe;
        Map = built.Map;
        Spacing = spacing;
        Start = built.Start;
        Surfaces = new SurfaceClassifier(recipe.Rules, recipe.Seed);
        _layers =
        [
            new MacroLayer(Map, WorldRecipe.SeaLevel),
            new DetailLayer(Map, recipe.Detail, WorldRecipe.SeaLevel, recipe.Seed),
            new SplineLayer(built.Rivers, river: true),
            new SplineLayer(built.Roads, river: false),
            .. extra,
        ];
    }

    /// <summary>Evaluates a square of samples: <paramref name="size"/> along each side from an origin.</summary>
    public void Build(TerrainBlock block, float originX, float originZ, float spacing, int size)
    {
        block.Begin(originX, originZ, spacing, size);
        foreach (var layer in _layers)
            layer.Apply(block);
    }
}

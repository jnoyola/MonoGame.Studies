using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Physics;
using Study6.Game.Rendering;
using Study6.Game.Terrain;

namespace Study6.Game.Interaction;

/// <summary>
/// What the world does when it is touched: dust and splashes, rings on the water, thrown stones, and craters.
/// </summary>
public sealed class WorldEffects : IDisposable
{
    private const float StoneStep = 1f / 60f;
    private static readonly Color Water = new(225, 238, 245);

    private readonly TerrainScene _scene;
    private readonly Stones _stones;
    private readonly Puffs _puffs;
    private readonly SeaSpray _spray;
    private float _stoneTime;
    private int _nextRipple;

    public WorldEffects(GraphicsDevice device, TerrainScene scene)
    {
        _scene = scene;
        _stones = new Stones(device) { Burst = Explode, Splash = Splash, WaterHeight = (at, under) => scene.WaterHeight(at.X, at.Z, in under, out _) };
        _puffs = new Puffs(device);
        _spray = new SeaSpray(_puffs);
    }

    public void Update(Vector3 eye, float dt)
    {
        _stoneTime += dt;
        while (_stoneTime >= StoneStep)
        {
            _stoneTime -= StoneStep;
            _stones.Step(_scene.Collision, _scene.Ground, _scene.Tracks, StoneStep);
        }
        if (!_scene.IsBuilding && _scene.ShowWater)
            _spray.Update(_scene, eye);
        _puffs.Update(dt);
        foreach (ref var ripple in _scene.Renderer.Ripples.AsSpan())
        {
            ripple.Z += dt;
            ripple.W *= MathF.Exp(-dt * 1.3f);
        }
    }

    /// <summary>Throws a stone that rolls until it rests.</summary>
    public void ThrowStone(Vector3 from, Vector3 velocity) => _stones.Throw(from, velocity, 0.38f, 0f);

    /// <summary>Throws a small one that bursts soon after it touches something.</summary>
    public void ThrowBlast(Vector3 from, Vector3 velocity) => _stones.Throw(from, velocity, 0.16f, 0.7f);

    public void ClearStones() => _stones.Clear();

    /// <summary>Feet hitting the ground: dust in the surface's colour, or spray in water over them.</summary>
    /// <param name="ground">What is there, its water with the waves of the moment.</param>
    /// <param name="depth">Of that water over the feet.</param>
    public void Kick(Vector3 at, in GroundSample ground, float depth, int count)
    {
        if (depth > 0.05f)
        {
            _puffs.Burst(new Vector3(at.X, ground.Water, at.Z), count * 2, Water, 1.2f, 2.4f, 0.06f, 0.05f, 0.5f, 9f, 0.7f);
            return;
        }
        var traits = SurfaceTraits.All[ground.Surface];
        if (traits.Dust > 0f)
            _puffs.Burst(at + Vector3.Up * 0.05f, count, _scene.Style.Recolor(_scene.World.Recipe.Palette[ground.Surface].High), 0.5f, 0.6f, 0.13f, 0.5f, 0.8f, 0.4f, 0.4f * traits.Dust);
    }

    public void Ripple(Vector3 at, float strength)
    {
        _scene.Renderer.Ripples[_nextRipple] = new Vector4(at.X, at.Z, 0f, strength);
        _nextRipple = (_nextRipple + 1) % LandscapeRenderer.RippleCount;
    }

    public void Splash(Vector3 at, float strength)
    {
        Ripple(at, strength);
        _puffs.Burst(at, (int)(14 * strength), Water, 2f, 4.5f * strength, 0.09f, 0.1f, 0.8f, 9f, 0.75f);
    }

    /// <summary>A crater: the rim thrown up, the bowl dug, bare earth, and nothing left growing.</summary>
    public void Explode(Vector3 at)
    {
        var centre = new Vector2(at.X, at.Z);
        var under = _scene.Ground.Sample(at.X, at.Z);
        if (under.Depth > 1.5f)
            Splash(new Vector3(at.X, under.Water, at.Z), 2.5f);
        _scene.Apply(new BrushStroke { Kind = BrushKind.Raise, Center = centre, Radius = 6f, Strength = 0.7f });
        _scene.Apply(new BrushStroke { Kind = BrushKind.Lower, Center = centre, Radius = 3.8f, Strength = 2.5f });
        _scene.Apply(new BrushStroke { Kind = BrushKind.Paint, Center = centre, Radius = 5f, Strength = 0.95f, Surface = Surface.Dirt });
        _scene.Apply(new BrushStroke { Kind = BrushKind.Clear, Center = centre, Radius = 4.6f, Strength = 1f });
        var earth = _scene.Style.Recolor(_scene.World.Recipe.Palette[Surface.Dirt].Low);
        _puffs.Burst(at, 40, earth, 7f, 11f, 0.16f, 0.1f, 1.4f, 14f, 1f);
        _puffs.Burst(at, 26, new Color(120, 112, 104), 4f, 3f, 0.8f, 1.8f, 2.2f, 0.1f, 0.55f);
        _puffs.Burst(at, 12, new Color(255, 190, 90), 3f, 3f, 0.7f, 2.5f, 0.3f, 0f, 1f);
        _scene.Foliage.Bend(at, 7f);
    }

    public void DrawStones() => _scene.DrawStones(_stones, _stoneTime / StoneStep);

    public void DrawStoneShadows(int cascade) => _scene.DrawStoneShadows(_stones, _stoneTime / StoneStep, cascade);

    /// <param name="solids">See <see cref="Puffs.Draw"/>.</param>
    public void DrawAir(Texture2D? solids) => _puffs.Draw(_scene.StampEffect, _scene.Frame, solids);

    public void Dispose()
    {
        _stones.Dispose();
        _puffs.Dispose();
    }
}

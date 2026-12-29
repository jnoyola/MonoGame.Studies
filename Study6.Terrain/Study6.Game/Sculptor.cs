using Microsoft.Xna.Framework;
using Study6.Game.Cameras;
using Study6.Game.Rendering;
using Study6.Game.Terrain;

namespace Study6.Game;

/// <summary>Changes the ground with a brush aimed from a flying camera.</summary>
public sealed class Sculptor(TerrainScene scene, PlayerControls controls, FlyCamera camera)
{
    private const float Reach = 400f;

    private Vector3 _aim;
    private bool _aiming;
    private float _flattenTo;

    public BrushKind Brush { get; private set; } = BrushKind.Raise;
    /// <summary>The <see cref="Terrain.Surface"/> the brush paints.</summary>
    public int Surface { get; private set; } = Terrain.Surface.Path;
    public float Radius { get; private set; } = 8f;

    /// <summary>Where the brush would touch, to be drawn on the ground.</summary>
    public BrushRing Ring => new() { Center = _aim, Radius = Radius, Visible = _aiming };

    public void Update(float dt)
    {
        var s = controls.Store;
        var move = s.Value[controls.Move];
        var rise = (s.Held[controls.Up] ? 1f : 0f) - (s.Held[controls.Down] ? 1f : 0f);
        camera.Fly(s.Delta[controls.Look], new Vector3(move.X, rise, move.Y), s.Held[controls.Fast], dt);

        if (s.Pressed[controls.NextBrush])
            Brush = Brush == BrushKind.Clear ? BrushKind.Raise : Brush + 1;
        if (s.Pressed[controls.NextSurface])
            Surface = (Surface + 1) % Terrain.Surface.Count;
        if (s.Held[controls.Wider])
            Radius = MathF.Min(60f, Radius * (1f + dt * 1.5f));
        if (s.Held[controls.Narrower])
            Radius = MathF.Max(1.5f, Radius / (1f + dt * 1.5f));

        _aiming = scene.Ground.Raycast(camera.Eye, camera.Forward, Reach, overHoles: true, out var hit);
        _aim = hit.Point;
        if (!_aiming)
            return;
        if (s.Pressed[controls.Apply])
            _flattenTo = _aim.Y;
        if (s.Held[controls.Undo])
            Touch(BrushKind.Restore, dt);
        else if (s.Held[controls.Apply])
            Touch(Brush, dt);
    }

    private void Touch(BrushKind kind, float dt) => scene.Apply(new BrushStroke
    {
        Kind = kind,
        Center = new Vector2(_aim.X, _aim.Z),
        Radius = Radius,
        Strength = kind switch
        {
            BrushKind.Raise or BrushKind.Lower => dt * (3f + Radius * 0.6f),
            BrushKind.Smooth => MathF.Min(1f, dt * 14f),
            _ => MathF.Min(1f, dt * 5f),
        },
        Level = _flattenTo,
        Surface = Surface,
    });
}

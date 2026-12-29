using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// A round map with the hero in the middle: a picture of the ground, turned and shifted by the shader, and
/// marks drawn over it as shapes, so they stay upright and sharp. What is too far off waits at the rim.
/// </summary>
public sealed class Minimap : Element
{
    private const float Reach = 11f;    // metres from the middle to the rim

    private readonly Arena _arena;
    private readonly Encounter _game;
    private readonly Options _options;
    private readonly MapPictures _pictures;
    private readonly MapNotes _notes;
    private AtlasGlyph _arrow;
    private AtlasGlyph[] _kinds = [];

    public Minimap(Arena arena, Encounter game, Options options, MapPictures pictures, MapNotes notes)
    {
        (_arena, _game, _options, _pictures, _notes) = (arena, game, options, pictures, notes);
        (Width, Height) = (236f, 236f);
        Look = t => t.Badge;
        this.Bind(() => (arena.Moves, game.Target, game.Standing, options.MapTurns, notes.Version), (map, _) => map.InvalidatePaint());
    }

    protected override void OnAttached()
    {
        _arrow = Ui!.Atlas.Icon("arrow");
        _kinds = MarkKinds.Icons(Ui.Atlas);
    }

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var theme = Ui!.Theme;
        var inner = rect.Grow(-theme.Badge.BorderWidth - 2f);
        var radius = inner.Width * 0.5f;
        var up = _options.MapTurns ? _arena.Bearing : 0f;
        var hero = _arena.Player.Position;

        var middle = MarkKinds.OnPicture(hero);
        var span = new Vector2(Reach / (Arena.MapReach * 2f));
        var part = new Vector4(middle - span, middle.X + span.X, middle.Y + span.Y);
        batch.Image(_pictures.For(theme.DrawnMap), inner, radius, theme.MapTint, part, -up);
        // A shade towards the rim, and the rim's line.
        var ring = new BoxPaint { Radius = Corners.Round, Border = Color.Black.Alpha(0.28f), BorderWidth = 10f };
        batch.Box(inner, in ring);

        // Where something is: metres from the hero, turned as the map is, held inside the rim.
        Vector2 At(Vector3 world, float margin)
        {
            var bearing = Arena.BearingTo(hero, world) - up;
            var distance = MathF.Min(Vector2.Distance(new(world.X, world.Z), new(hero.X, hero.Z)) / Reach * radius, radius - margin);
            return inner.Centre + new Vector2(MathF.Sin(bearing), -MathF.Cos(bearing)) * distance;
        }

        foreach (var place in _arena.Places)
            Mark((MarkKind)place.Kind, place.Position);
        if (_notes.Waypoint is { } waypoint)
            Mark(MarkKind.Waypoint, waypoint);
        void Mark(MarkKind kind, Vector3 position)
        {
            var at = At(position, 17f) - new Vector2(0f, kind == MarkKind.Waypoint ? 10f : 0f);     // a pin stands on its point
            batch.Icon(in _kinds[(int)kind], new RectF(at.X - 13f, at.Y - 13f, 26f, 26f), MarkKinds.All[(int)kind].Color, 2f, Color.Black.Alpha(0.8f));
        }
        for (int i = 0; i < _arena.Enemies.Length; ++i)
        {
            if (!_game.Enemies[i].Alive)
                continue;
            var at = At(_arena.Enemies[i].Position, 10f);
            var targeted = i == _game.Target;
            var size = targeted ? 7.5f : 5f;
            var dot = new BoxPaint
            {
                Radius = Corners.Round, Fill = theme.Foe, Border = targeted ? Color.White : Color.Black.Alpha(0.7f), BorderWidth = targeted ? 2f : 1.5f,
            };
            batch.Box(new RectF(at.X - size, at.Y - size, size * 2f, size * 2f), in dot);
        }
        var self = new RectF(inner.Centre.X - 14f, inner.Centre.Y - 14f, 28f, 28f);
        batch.Icon(in _arrow, self, Color.White, 2f, Color.Black.Alpha(0.8f), -_arena.Player.Yaw - up);

        // North, on the rim.
        var north = rect.Centre + new Vector2(MathF.Sin(-up), -MathF.Cos(-up)) * (rect.Width * 0.5f - 4f);
        var badge = theme.Badge.Paint;
        (badge.BorderWidth, badge.Finish) = (2f, default);
        batch.Box(new RectF(north.X - 13f, north.Y - 13f, 26f, 26f), in badge);
        batch.TextCentred("N", north, theme.Strong with { Size = 17f }, theme.Accent);
            }
}

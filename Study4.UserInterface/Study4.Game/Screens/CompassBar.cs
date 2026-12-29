using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// A strip of the horizon: the half of it ahead of the camera, with the cardinal points, the places worth
/// finding and the opponents, each at its bearing. Marks fade towards the ends.
/// </summary>
public sealed class CompassBar : Element
{
    private const float HalfSpan = MathHelper.Pi * 0.55f;
    private static readonly string[] Points = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    private readonly Arena _arena;
    private readonly Encounter _game;
    private readonly MapNotes _notes;
    private AtlasGlyph[] _kinds = [];

    public CompassBar(Arena arena, Encounter game, MapNotes notes)
    {
        (_arena, _game, _notes) = (arena, game, notes);
        (Width, Height) = (620f, 46f);
        Look = t => t.Tray;
        this.Bind(() => (arena.Moves, game.Target, game.Standing, notes.Version), (bar, _) => bar.InvalidatePaint());
    }

    protected override void OnAttached() => _kinds = MarkKinds.Icons(Ui!.Atlas);

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var theme = Ui!.Theme;
        var strong = theme.Strong with { Size = 21f };
        var small = theme.Small with { Size = 15f };
        var opacity = batch.State.Opacity;

        // Every 15 degrees, a line or a letter.
        for (int i = 0; i < 24; ++i)
        {
            if (!Place(i * MathHelper.TwoPi / 24f, out var x))
                continue;
            if (i % 3 == 0)
            {
                var style = i % 6 == 0 ? strong : small;
                batch.TextCentred(Points[i / 3], new(x, rect.Centre.Y), in style, i == 0 ? theme.Accent : i % 6 == 0 ? batch.State.Ink : theme.InkMuted);
            }
            else
            {
                var line = new BoxPaint { Fill = theme.InkMuted.Alpha(0.7f) };
                batch.Box(new RectF(x - 1f, rect.Centre.Y - 5f, 2f, 10f), in line);
            }
        }
        foreach (var place in _arena.Places)
            Mark((MarkKind)place.Kind, place.Position);
        if (_notes.Waypoint is { } waypoint)
            Mark(MarkKind.Waypoint, waypoint);
        for (int i = 0; i < _arena.Enemies.Length; ++i)
        {
            if (!_game.Enemies[i].Alive || !Place(Arena.BearingTo(_arena.Player.Position, _arena.Enemies[i].Position), out var x))
                continue;
            var targeted = i == _game.Target;
            var size = targeted ? 6.5f : 4.5f;
            var dot = new BoxPaint { Radius = Corners.Round, Fill = theme.Foe, Border = targeted ? Color.White : Color.Black.Alpha(0.6f), BorderWidth = 1.5f };
            batch.Box(new RectF(x - size, rect.Bottom - 5f - size, size * 2f, size * 2f), in dot);
        }
        batch.State.Opacity = opacity;
        // Straight ahead.
        var ahead = new BoxPaint { Fill = theme.Accent, Radius = 1.5f };
        batch.Box(new RectF(rect.Centre.X - 1.5f, rect.Y - 5f, 3f, 11f), in ahead);

        void Mark(MarkKind kind, Vector3 position)
        {
            if (Place(Arena.BearingTo(_arena.Player.Position, position), out var x))
                batch.Icon(in _kinds[(int)kind], new RectF(x - 14f, rect.Centre.Y - 14f, 28f, 28f), MarkKinds.All[(int)kind].Color, 2f,
                    Color.Black.Alpha(0.8f));
        }

        // Where a bearing falls on the bar, and how faint it is there.
        bool Place(float bearing, out float x)
        {
            var part = MathHelper.WrapAngle(bearing - _arena.Bearing) / HalfSpan;
            x = rect.Centre.X + part * (rect.Width * 0.5f - 16f);
            batch.State.Opacity = opacity * Math.Clamp((1f - MathF.Abs(part)) * 4f, 0f, 1f);
            return batch.State.Opacity > 0f;
        }
    }
}

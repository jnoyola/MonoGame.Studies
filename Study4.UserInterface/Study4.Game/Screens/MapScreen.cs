using Microsoft.Xna.Framework;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The whole level: a map to pan and zoom, with named marks on it, and a legend that says what they are and
/// hides the kinds the player is not looking for. Pressing a mark or the ground sets a waypoint, which the
/// minimap and the compass show too.
/// </summary>
public sealed class MapScreen : BookScreen
{
    // As the legend lists them.
    private static readonly MarkKind[] Kinds =
        [MarkKind.Hero, MarkKind.Waypoint, MarkKind.Quest, MarkKind.Treasure, MarkKind.Supplies, MarkKind.Camp, MarkKind.Gate, MarkKind.Foe];
    private static readonly string[] Winds = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    private readonly Arena _arena;
    private readonly MapNotes _notes;
    private readonly MapView _view;
    private readonly Button _clear;
    private readonly Label _name = new("", t => t.Strong) { Width = Size.Grow(), Wrap = true };
    private readonly Label _where = new("", t => t.Small) { Width = Size.Grow(), Color = t => t.InkMuted };

    public MapScreen(GameMenus menus, Arena arena, MapPictures pictures, MapNotes notes) : base(menus, BookPage.Map, showsHero: false)
    {
        (_arena, _notes) = (arena, notes);
        _view = new MapView(arena, menus.Game, pictures, notes);
        _clear = menus.WithKey(new Button("Clear waypoint", () => notes.Waypoint = null) { Shortcut = Controls.ClearWaypoint });
        _clear.Bind(() => notes.Waypoint != null, (button, on) => button.Enabled = on);

        var legend = new ScrollView { Content = { Gap = 2f } };
        foreach (var kind in Kinds)
            legend.Content.Children.Add(new LegendRow(notes, kind));
        Build(new Row
        {
            Height = Size.Grow(), Align = Align.Stretch, Gap = 26f,
            Children =
            {
                _view,
                new Column
                {
                    Width = 350f, Gap = 10f,
                    Children =
                    {
                        new Label("LEGEND", t => t.Caption) { Color = t => t.InkMuted },
                        legend,
                        new Column { Look = t => t.Card, Padding = (20f, 14f), Gap = 2f, Children = { _name, _where } },
                        new Row
                        {
                            Gap = 10f, Padding = (6f, 0f),
                            Children =
                            {
                                new Label("Zoom", t => t.Strong) { Width = Size.Grow() },
                                KeyButton(Controls.ZoomOut, 1f / 1.4f), KeyButton(Controls.ZoomIn, 1.4f),
                            },
                        },
                        _clear,
                    },
                },
            },
        });
        FirstFocus = _view.Hero;
    }

    /// <summary>A button that says only which key it is on.</summary>
    private Element KeyButton(int action, float zoom) => new Row
    {
        Look = t => t.Button, Padding = (18f, 10f), Focusable = true, Shortcut = action, OnClick = () => _view.Zoom(zoom),
        Children = { new KeyPrompt(Controls.Store, action) },
    };

    public override void OnUpdated()
    {
        if (Ui == null)
            return;
        _view.Arrange();
        var mark = Ui.Input.Focused as MapMark;
        var at = mark?.Position ?? (Ui.Input.HasPointer && Ui.Input.Focused == _view ? _view.PointedAt : _arena.Player.Position);
        _name.Text = mark?.Name ?? (Ui.Input.Focused == _view ? "Set a waypoint here" : _view.Hero.Name);
        var hero = _arena.Player.Position;
        var metres = Vector3.Distance(at * new Vector3(1f, 0f, 1f), hero * new Vector3(1f, 0f, 1f));
        if (metres < 0.5f)
            _where.Text = "You are here";
        else
        {
            var wind = (int)MathF.Round(Arena.BearingTo(hero, at) / MathHelper.PiOver4);
            _where.Set((int)MathF.Round(metres), after: $" m {Winds[(wind + Winds.Length) % Winds.Length]}");
        }
    }

    /// <summary>A kind of mark, which pressing hides and shows.</summary>
    private sealed class LegendRow : Row
    {
        public LegendRow(MapNotes notes, MarkKind kind)
        {
            var (name, icon, color) = MarkKinds.All[(int)kind];
            (Look, Padding, Gap, Focusable) = (t => t.Item, (14f, 7f), 14f, true);
            OnClick = () => notes.Hidden[(int)kind] = !notes.Hidden[(int)kind];
            Icon sign, shown;
            Children.Add(sign = new Icon(icon, 30f) { Color = _ => color, Outline = 2f });
            Children.Add(new Label(name) { Width = Size.Grow() });
            Children.Add(shown = new Icon("check-mark", 22f) { Color = t => t.Accent });
            this.Bind(() => notes.Hidden[(int)kind], (_, hidden) => (sign.Opacity, shown.Opacity) = hidden ? (0.35f, 0f) : (1f, 1f));
        }
    }
}

/// <summary>
/// A picture of the ground with marks over it. The picture pans and zooms by choosing the part of it to draw,
/// and the marks by moving, so nothing is laid out again and they stay one size.
/// </summary>
public sealed class MapView : Element
{
    private const float Nearest = 11f, Whole = Arena.MapReach * 2f;    // metres from top to bottom

    private readonly Arena _arena;
    private readonly MapPictures _pictures;
    private readonly MapNotes _notes;
    private readonly List<MapMark> _marks = [];
    private readonly MapMark _waypoint;
    private readonly Ground _ground;
    // The view and where it is going: its middle, in metres east and south, and its height.
    private Vector2 _middle, _middleTo, _grabbed;
    private float _span = Whole, _spanTo = Whole;

    public MapMark Hero { get; }

    public MapView(Arena arena, Encounter game, MapPictures pictures, MapNotes notes)
    {
        (_arena, _pictures, _notes) = (arena, pictures, notes);
        (Width, Height, Clip) = (Size.Grow(), Size.Grow(), true);
        // The ground takes presses to pan and to set waypoints; keys go from mark to mark.
        (Focusable, PointerOnly, CanDrag) = (true, true, true);
        OnClick = () => notes.Waypoint = PointedAt;
        Children.Add(_ground = new Ground(this) { Width = Size.Grow(), Height = Size.Grow() });
        foreach (var place in arena.Places)
            Add(new MapMark((MarkKind)place.Kind, place.Name, place.Position, named: true));
        for (int i = 0; i < arena.Enemies.Length; ++i)
        {
            if (game.Enemies[i].Alive)
                Add(new MapMark(MarkKind.Foe, game.Enemies[i].Name, arena.Enemies[i].Position));
        }
        Hero = Add(new MapMark(MarkKind.Hero, game.Hero.Name, arena.Player.Position) { Turn = -arena.Player.Yaw });
        _waypoint = Add(new MapMark(MarkKind.Waypoint, "Waypoint", default));
        this.Bind(() => notes.Version, (map, _) => map._ground.InvalidatePaint());

        MapMark Add(MapMark mark)
        {
            _marks.Add(mark);
            Children.Add(mark);
            // A mark that has a waypoint on it already, or is one, clears it.
            mark.OnClick = () => notes.Waypoint = mark.Kind is MarkKind.Hero or MarkKind.Waypoint || notes.Waypoint == mark.Position ? null : mark.Position;
            mark.Highlighted = Reveal;
            return mark;
        }
    }

    /// <summary>The place under the pointer.</summary>
    public Vector3 PointedAt => MarkKinds.World(At(Ui!.Input.Pointer));

    private float UnitsPerMetre => Box.Height / _span;

    /// <summary>What is at a point of the screen, in the map's metres.</summary>
    private Vector2 At(Vector2 pixels) => _middle + (pixels - ScreenRect.Centre) / Ui!.PixelsPerUnit / UnitsPerMetre;

    /// <summary>Closer by a factor, about the middle.</summary>
    public void Zoom(float by) => Zoom(by, _middleTo);

    /// <summary>Closer by a factor, about a point that stays where it is.</summary>
    private void Zoom(float by, Vector2 about)
    {
        var before = _spanTo;
        _spanTo = _spanTo / by;
        Limit(ref _middleTo, ref _spanTo);
        _middleTo = about + (_middleTo - about) * (_spanTo / before);
        Limit(ref _middleTo, ref _spanTo);
        Wake();
    }

    /// <summary>Keeps the view on the picture.</summary>
    private void Limit(ref Vector2 middle, ref float span)
    {
        var aspect = Box.Width / MathF.Max(1f, Box.Height);
        span = Math.Clamp(span, Nearest, Whole / MathF.Max(1f, aspect));
        var room = new Vector2(MathF.Max(0f, Whole - span * aspect), MathF.Max(0f, Whole - span)) * 0.5f;
        middle = Vector2.Clamp(middle, -room, room);
    }

    /// <summary>With keys: brings a mark into the view.</summary>
    private void Reveal(MapMark mark)
    {
        if (Ui!.Input.HasPointer || Box.Height <= 0f)
            return;
        var half = new Vector2(Box.Width / Box.Height, 1f) * _spanTo * 0.36f;
        var at = MarkKinds.Flat(mark.Position);
        _middleTo = Vector2.Clamp(_middleTo, at - half, at + half);
        Limit(ref _middleTo, ref _spanTo);
        Wake();
    }

    protected internal override bool OnWheel(float notches)
    {
        Zoom(MathF.Pow(1.18f, notches), At(Ui!.Input.Pointer));
        return true;
    }

    protected internal override void OnPointerDown(Vector2 at) => _grabbed = At(Ui!.Input.Pointer);

    /// <summary>What was grabbed stays under the pointer.</summary>
    protected internal override void OnPointerDrag(Vector2 at)
    {
        _middle += _grabbed - At(Ui!.Input.Pointer);
        Limit(ref _middle, ref _span);
        (_middleTo, _spanTo) = (_middle, _span);
        _ground.InvalidatePaint();
    }

    protected internal override bool Step(float dt)
    {
        var states = base.Step(dt);
        var part = 1f - MathF.Exp(-14f * dt);
        _span += (_spanTo - _span) * part;
        _middle += (_middleTo - _middle) * part;
        var there = MathF.Abs(_spanTo - _span) < 0.005f && Vector2.DistanceSquared(_middle, _middleTo) < 1e-5f;
        if (there)
            (_span, _middle) = (_spanTo, _middleTo);
        _ground.InvalidatePaint();
        return states || !there;
    }

    /// <summary>Puts the marks where the view has them.</summary>
    public void Arrange()
    {
        if (Box.Height <= 0f)
            return;
        Limit(ref _middle, ref _span);
        Limit(ref _middleTo, ref _spanTo);
        if (_notes.Waypoint is { } waypoint)
            _waypoint.Position = waypoint;
        foreach (var mark in _marks)
        {
            mark.Visible = !_notes.Hidden[(int)mark.Kind] && (mark != _waypoint || _notes.Waypoint != null);
            mark.ShowsName = mark.Visible && mark.Focused;
            mark.Translate = Ui!.WholePixels(OnView(mark.Position) - new Vector2(MapMark.Side * 0.5f, MapMark.Side * (mark == _waypoint ? 0.82f : 0.5f)));
        }
        ArrangeNames();
    }

    /// <summary>
    /// Shows the names there is room for: one that would lie on another waits until the view is closer.
    /// </summary>
    private void ArrangeNames()
    {
        foreach (var mark in _marks)
        {
            if (!mark.Named || !mark.Visible || mark.ShowsName)
                continue;
            var room = true;
            foreach (var other in _marks)
                room &= other == mark || !other.ShowsName || !Overlap(mark.NameBox, other.NameBox);
            mark.ShowsName = room;
        }

        static bool Overlap(RectF a, RectF b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
    }

    private Vector2 OnView(Vector3 world) => Box.Size * 0.5f + (MarkKinds.Flat(world) - _middle) * UnitsPerMetre;

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var theme = Ui!.Theme;
        var half = rect.Size * 0.5f / UnitsPerMetre / Whole;
        var middle = new Vector2(0.5f) + _middle / Whole;
        batch.Image(_pictures.For(theme.DrawnMap), rect, 0f, theme.MapTint, new Vector4(middle - half, middle.X + half.X, middle.Y + half.Y));
    }

    /// <summary>
    /// What lies on the picture and under the marks, in an element of its own so the map's edge cuts it off.
    /// </summary>
    private sealed class Ground(MapView map) : Element
    {
        protected override void OnPaint(UiBatch batch, RectF rect) => map.PaintGround(batch, Ui!.Theme);
    }

    private void PaintGround(UiBatch batch, Theme theme)
    {
        // The country's names, spaced out and faint, under the marks.
        var style = theme.Heading with { Size = 25f, Spacing = 0.16f, Shadow = default };
        var ink = (theme.DrawnMap ? theme.Ink : Color.White).Alpha(0.72f);
        foreach (var region in Surroundings.Regions)
            batch.TextCentred(region.Name, OnView(region.Position), in style, ink, onBaseline: true);

        // The way to the waypoint, in dots.
        if (_notes.Waypoint is { } waypoint && !_notes.Hidden[(int)MarkKind.Waypoint])
        {
            var (from, to) = (OnView(_arena.Player.Position), OnView(waypoint));
            var length = Vector2.Distance(from, to);
            var dot = new BoxPaint
            {
                Radius = Corners.Round, Fill = MarkKinds.All[(int)MarkKind.Waypoint].Color, Border = Color.Black.Alpha(0.6f), BorderWidth = 1.5f,
            };
            for (var along = 28f; along < length - 24f; along += 16f)
            {
                var at = Vector2.Lerp(from, to, along / length);
                batch.Box(new RectF(at.X - 4f, at.Y - 4f, 8f, 8f), in dot);
            }
        }
    }

    /// <summary>Text on the map: ink if it is a drawn one.</summary>
    internal static TextStyle Lettering(Theme theme) => (theme.DrawnMap ? theme.Strong : theme.Overlay) with { Size = 19f };

    protected override void OnPaintOver(UiBatch batch, RectF rect)
    {
        var theme = Ui!.Theme;
        // A scale: the longest of a few round lengths that stays short on the screen.
        var metres = UnitsPerMetre * 10f < 260f ? 10 : UnitsPerMetre * 5f < 260f ? 5 : 2;
        var length = metres * UnitsPerMetre;
        var line = new BoxPaint { Fill = theme.DrawnMap ? theme.Ink : Color.White, Border = Color.Black.Alpha(theme.DrawnMap ? 0f : 0.7f), BorderWidth = 1.5f };
        batch.Box(new RectF(rect.X + 26f, rect.Bottom - 30f, length, 7f), in line);
        var style = Lettering(theme);
        var ink = theme.DrawnMap ? theme.Ink : Color.White;
        var says = metres switch { 10 => "10 m", 5 => "5 m", _ => "2 m" };
        batch.Text(Ui.Atlas.Face(style.Face), says, new Vector2(rect.X + 26f, rect.Bottom - 40f), in style, ink);
        var rose = Ui.Atlas.Icon("compass-rose");
        var corner = new RectF(rect.Right - 132f, rect.Y + 44f, 112f, 112f);
        batch.Icon(in rose, corner, ink.Alpha(0.85f), theme.DrawnMap ? 0f : 1.5f, Color.Black.Alpha(0.6f));
        style = style with { Size = 22f };
        batch.TextCentred("N", new(corner.Centre.X, corner.Y - 4f), in style, ink, onBaseline: true);
        var frame = new BoxPaint { Border = theme.Card.Border.A > 0 ? theme.Card.Border : theme.InkMuted.Alpha(0.5f), BorderWidth = 2f };
        batch.Box(rect, in frame);
    }
}

/// <summary>Something on the map: an icon the highlight can rest on, and its name.</summary>
public sealed class MapMark : Element
{
    public const float Side = 52f;
    private static readonly Style Style = new()
    {
        Radius = Corners.Round, Fill = Color.Black.Alpha(0f), Border = Color.White.Alpha(0f), BorderWidth = 3f,
        Focused = new() { Fill = Color.Black.Alpha(0.5f), Border = Color.White, Scale = 1.12f },
    };

    private readonly Icon _icon;
    private readonly Label _label;

    public MarkKind Kind { get; }
    public string Name { get; }
    public Vector3 Position { get; set; }
    public float Turn { init => _icon.Turn = value; }
    public Action<MapMark>? Highlighted { get; set; }

    /// <summary>Whether its name shows when there is room, not only while highlighted.</summary>
    public bool Named { get; }
    public bool ShowsName
    {
        get;
        set
        {
            field = value;
            _label.Opacity = value ? 1f : 0f;
        }
    }
    /// <summary>Where its name is on the map.</summary>
    public RectF NameBox => new(Translate.X + (Side - _label.Box.Width) * 0.5f, Translate.Y + Side, _label.Box.Width, _label.Box.Height);

    public MapMark(MarkKind kind, string name, Vector3 position, bool named = false)
    {
        (Kind, Name, Position, Named) = (kind, name, position, named);
        (Width, Height, Focusable, Look) = (Side, Side, true, _ => Style);
        var (_, icon, color) = MarkKinds.All[(int)kind];
        Children.Add(_icon = new Icon(icon, 34f) { Anchor = Anchors.Center, Color = _ => color, Outline = 2f });
        Children.Add(_label = new Label(name, MapView.Lettering)
        {
            Anchor = Anchors.Bottom, Offset = new(0f, 24f), Opacity = 0f, Color = t => t.DrawnMap ? t.Ink : Color.White,
        });
    }

    protected internal override void OnFocused() => Highlighted?.Invoke(this);
}

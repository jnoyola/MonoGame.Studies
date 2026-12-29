using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>Something to press: text, an icon, or both.</summary>
public class Button : Row
{
    public Button(string text, Action onClick, string? icon = null)
    {
        Look = t => t.Button;
        Padding = (24f, 13f);
        Gap = 14f;
        Focusable = true;
        OnClick = onClick;
        if (icon != null)
            Children.Add(new Icon(icon, 28f));
        Children.Add(new Label(text, t => t.Strong));
    }
}

/// <summary>
/// One line of a settings page: its name on the left and its control on the right. The whole line takes
/// the focus, so a gamepad moves between settings, not between their parts.
/// </summary>
public abstract class Setting : Row
{
    protected const float ControlWidth = 340f;

    protected Setting(string name)
    {
        Look = t => t.Item;
        Padding = (20f, 14f);
        Gap = 20f;
        Focusable = true;
        Children.Add(new Label(name) { Width = Size.Grow() });
    }

    /// <summary>Steps the value down (-1) or up (1).</summary>
    protected abstract void Move(int by);

    protected internal override bool OnNavigate(Point direction)
    {
        if (direction.X != 0)
            Move(direction.X);
        return direction.X != 0;
    }
}

/// <summary>A value picked by dragging, or in steps with left and right.</summary>
public sealed class SliderSetting : Setting
{
    private readonly Action<float> _set;
    private readonly float _min, _max, _step;
    private readonly Element _track;
    private readonly SliderTrack _bar;
    private float _value;

    /// <summary>Reads the value from the game and writes it back, so nothing else can fall out of step.</summary>
    public SliderSetting(string name, Func<float> get, Action<float> set, float min = 0f, float max = 1f, float step = 0.05f,
        string format = "P0") : base(name)
    {
        (_set, _min, _max, _step) = (set, min, max, step);
        _bar = new SliderTrack { Width = Size.Grow(), Height = Size.Grow() };
        _track = new Element { Width = ControlWidth - 90f, Height = 30f, Children = { _bar } };
        var number = new Label("", t => t.Strong with { Tabular = true }) { AlignText = 1f }.Wide(70f);
        Children.Add(_track);
        Children.Add(number);
        this.Bind(get, (_, value) =>
        {
            _value = value;
            _bar.Part = (value - min) / (max - min);
            number.Set(value, format);
        });
    }

    protected override void Move(int by) => Change(_value + by * _step);

    protected internal override void OnPointerDown(Vector2 at)
    {
        if (at.X > _track.Box.X - 15f)
            OnPointerDrag(at);
    }

    protected internal override void OnPointerDrag(Vector2 at) =>
        Change(_min + Math.Clamp((at.X - _track.Box.X) / _track.Box.Width, 0f, 1f) * (_max - _min));

    private void Change(float value) => _set(Math.Clamp(MathF.Round(value / _step) * _step, _min, _max));

    private sealed class SliderTrack : Element
    {
        public float Part { get; set => Repaint(ref field, value); }

        protected override void OnPaint(UiBatch batch, RectF rect)
        {
            var theme = Ui!.Theme;
            const float knob = 22f;
            var line = new RectF(rect.X, rect.Centre.Y - 4f, rect.Width, 8f);
            var track = theme.Track.Paint;
            batch.Box(line, in track);
            var x = Part * (rect.Width - knob);
            var fill = new BoxPaint { Fill = theme.Accent, Radius = theme.Track.Radius };
            batch.Box(line with { Width = x + knob * 0.5f }, in fill);
            var handle = theme.Knob.Paint;
            batch.Box(new RectF(x, rect.Centre.Y - knob * 0.5f, knob, knob), in handle);
        }
    }
}

/// <summary>On or off.</summary>
public sealed class ToggleSetting : Setting
{
    private readonly Action _flip;

    public ToggleSetting(string name, Func<bool> get, Action<bool> set) : base(name)
    {
        var state = new Label("", t => t.Strong) { AlignText = 1f, Color = t => t.InkMuted }.Wide(60f);
        var knob = new Switch { Width = 58f, Height = 30f };
        Children.Add(state);
        Children.Add(knob);
        _flip = () => set(!get());
        this.Bind(get, (_, on) =>
        {
            knob.Selected = on;
            state.Text = on ? "On" : "Off";
        });
    }

    protected override void Move(int by) => _flip();

    protected override void OnClicked() => _flip();

    /// <summary>The sliding switch: <see cref="Element.Selected"/> is on.</summary>
    private sealed class Switch : Element
    {
        private float _part = -1f;

        protected internal override bool Step(float dt)
        {
            var states = base.Step(dt);
            var target = Selected ? 1f : 0f;
            _part = _part < 0f ? target : _part + Math.Clamp(target - _part, -dt * 8f, dt * 8f);
            return states || _part != target;
        }

        protected override void OnPaint(UiBatch batch, RectF rect)
        {
            var theme = Ui!.Theme;
            var part = _part < 0f ? Selected ? 1f : 0f : Ease.OutQuad(_part);
            var track = theme.Track.Paint;
            track.Fill = Fill.Lerp(track.Fill, theme.Accent, part);
            batch.Box(rect, in track);
            var side = rect.Height - 8f;
            var knob = theme.Knob.Paint;
            batch.Box(new RectF(4f + part * (rect.Width - side - 8f), 4f, side, side), in knob);
        }
    }
}

/// <summary>One of a few named values, stepped through with left and right, or by pressing.</summary>
public sealed class ChoiceSetting : Setting
{
    private readonly Func<int> _get;
    private readonly Action<int> _set;
    private readonly int _count;
    private readonly Element _picker;

    public ChoiceSetting(string name, string[] names, Func<int> get, Action<int> set) : base(name)
    {
        (_get, _set, _count) = (get, set, names.Length);
        var value = new Label("", t => t.Strong) { Width = Size.Grow(), AlignText = 0.5f };
        var dots = new Row { Gap = 6f, Justify = Justify.Center };
        foreach (var _ in names)
        {
            dots.Children.Add(new Element
            {
                Width = 16f, Height = 4f,
                Look = t => t.Track with { BorderWidth = 0f, Fill = t.InkMuted.Alpha(0.35f), Selected = new() { Fill = t.Accent } },
            });
        }
        _picker = new Row
        {
            Width = ControlWidth, Gap = 8f,
            Children =
            {
                new Label("‹", t => t.Heading with { Face = "Bold" }) { Color = t => t.Accent },
                new Column { Width = Size.Grow(), Gap = 4f, Children = { value, dots } },
                new Label("›", t => t.Heading with { Face = "Bold" }) { Color = t => t.Accent },
            },
        };
        Children.Add(_picker);
        this.Bind(get, (_, index) =>
        {
            value.Text = names[index];
            for (int i = 0; i < dots.Children.Count; ++i)
                dots.Children[i].Selected = i == index;
        });
    }

    protected override void OnClicked()
    {
        // A pointer on the left half goes back.
        var rect = _picker.ScreenRect;
        Move(Ui!.Input.HasPointer && rect.Contains(Ui.Input.Pointer) && Ui.Input.Pointer.X < rect.Centre.X ? -1 : 1);
    }

    protected override void Move(int by) => _set((_get() + by + _count) % _count);
}

/// <summary>A row of tabs over the page each one shows.</summary>
public sealed class Tabs : Column
{
    private readonly Row _bar = new() { Gap = 6f };
    private readonly Element _pages = new() { Width = Size.Grow(), Height = Size.Grow() };

    public int Index { get; private set; } = -1;

    public Tabs()
    {
        Gap = 18f;
        Children.Add(_bar);
        Children.Add(_pages);
    }

    /// <summary>Puts prompts, or anything else, at the ends of the row.</summary>
    public Tabs(Element before, Element after) : this()
    {
        Children.Remove(_bar);
        Children.Remove(_pages);
        Children.Add(new Row { Gap = 14f, Children = { before, _bar, after } });
        Children.Add(_pages);
    }

    public Tabs Add(string name, Element page)
    {
        var index = _bar.Children.Count;
        _bar.Children.Add(new Row
        {
            Look = t => t.Tab, Padding = (22f, 10f), Focusable = true, OnClick = () => Show(index),
            Children = { new Label(name, t => t.Strong) },
        });
        page.Visible = false;
        _pages.Children.Add(page);
        if (index == 0)
            Show(0);
        return this;
    }

    public void Show(int index)
    {
        if (index == Index)
            return;
        for (int i = 0; i < _pages.Children.Count; ++i)
        {
            _pages.Children[i].Visible = i == index;
            _bar.Children[i].Selected = i == index;
        }
        var direction = Index < 0 ? 0 : MathF.Sign(index - Index);
        Index = index;
        _pages.Children[index].Play(Motion.FadeIn with { Duration = 0.22f, Translate = (new Vector2(direction * 30f, 0f), Vector2.Zero) });
    }

    /// <summary>The next page or the one before, with the highlight on its first control.</summary>
    public void Move(int by)
    {
        Show((Index + by + _pages.Children.Count) % _pages.Children.Count);
        if (Ui is { Input.HasPointer: false } ui && _pages.Children[Index].Children.Count > 0)
            ui.Input.FocusFirst(_pages.Children[Index]);
    }
}

/// <summary>
/// A window onto a longer column. The wheel scrolls it, and moving the highlight to something outside it
/// brings that into view. Scrolling draws the content elsewhere and lays nothing out.
/// </summary>
public sealed class ScrollView : Element
{
    private const float BarWidth = 6f;

    private float _target, _shown;

    public Column Content { get; } = new() { Width = Size.Grow() };

    public ScrollView()
    {
        (Width, Height, Clip) = (Size.Grow(), Size.Grow(), true);
        Padding = new Edges(0f, 0f, BarWidth + 12f, 0f);
        Children.Add(Content);
    }

    private float Range => MathF.Max(0f, Content.Box.Height + Padding.Vertical - Box.Height);

    protected internal override bool OnWheel(float notches)
    {
        ScrollBy(-notches * 110f);
        return true;
    }

    public void ScrollBy(float units) => ScrollTo(_target + units);

    public void ScrollTo(float position)
    {
        position = Math.Clamp(position, 0f, Range);
        if (position == _target)
            return;
        _target = position;
        Wake();
    }

    internal void Reveal(Element element)
    {
        // Where it is in the content, whatever the scroll.
        var top = 0f;
        for (var e = element; e != Content; e = e.Parent!)
            top += e.Box.Y;
        var margin = element.Box.Height * 0.6f;
        if (top - margin < _target)
            ScrollTo(top - margin);
        else if (top + element.Box.Height + margin > _target + Box.Height)
            ScrollTo(top + element.Box.Height + margin - Box.Height);
    }

    protected internal override bool Step(float dt)
    {
        var states = base.Step(dt);
        _target = Math.Clamp(_target, 0f, Range);
        _shown += (_target - _shown) * (1f - MathF.Exp(-18f * dt));
        if (MathF.Abs(_target - _shown) < 0.25f)
            _shown = _target;
        Content.Translate = Ui!.WholePixels(new Vector2(0f, -_shown));
        InvalidatePaint();   // the bar
        return states || _shown != _target;
    }

    protected override void OnPaintOver(UiBatch batch, RectF rect)
    {
        var range = Range;
        if (range <= 0f)
            return;
        var theme = Ui!.Theme;
        var track = new BoxPaint { Fill = theme.Track.Fill, Radius = theme.Track.Radius };
        var thumb = new BoxPaint { Fill = theme.Accent.Alpha(0.75f), Radius = theme.Track.Radius };
        var bar = new RectF(rect.Right - BarWidth, rect.Y, BarWidth, rect.Height);
        batch.Box(bar, in track);
        var length = MathF.Max(40f, rect.Height * rect.Height / (rect.Height + range));
        batch.Box(bar with { Y = bar.Y + (rect.Height - length) * (_shown / range), Height = length }, in thumb);
    }
}

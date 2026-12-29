using System.Collections;
using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// A node of the UI: a box that places its children, may have a look, and may react to the player. Build
/// screens by nesting them in object initializers, and set their properties at any time: each change
/// marks only what it affects to be laid out or drawn again.
/// </summary>
/// <remarks>
/// A retained tree, as Unity's UI Toolkit, Unreal's UMG and Godot's Controls are. Layout results
/// (<see cref="Box"/>) are relative to the parent; transforms (<see cref="Translate"/>,
/// <see cref="Scale"/>, <see cref="Opacity"/>) change the drawing only, never the layout.
/// </remarks>
public class Element
{
    // Placing the children.

    public Flow Flow { get; set => Layout(ref field, value); }
    /// <summary>Cells in a row of a <see cref="Flow.Grid"/>.</summary>
    public int Columns { get; set => Layout(ref field, value); } = 1;
    /// <summary>Space between children.</summary>
    public float Gap { get; set => Layout(ref field, value); }
    public Edges Padding { get; set => Layout(ref field, value); }
    public Align Align { get; set => Layout(ref field, value); }
    public Justify Justify { get; set => Layout(ref field, value); }

    // Being placed.

    public Size Width { get; set => Layout(ref field, value); }
    public Size Height { get; set => Layout(ref field, value); }
    public Vector2 MinSize { get; set => Layout(ref field, value); }
    public Vector2 MaxSize { get; set => Layout(ref field, value); } = new(float.PositiveInfinity);
    /// <summary>In a <see cref="Flow.Stack"/>: which point of the parent it holds to (<see cref="Anchors"/>).</summary>
    public Vector2 Anchor { get; set => Layout(ref field, value); }
    /// <summary>In a <see cref="Flow.Stack"/>: how far from its anchor.</summary>
    public Vector2 Offset { get; set => Layout(ref field, value); }
    /// <summary>A hidden element takes no space.</summary>
    public bool Visible { get; set => Layout(ref field, value); } = true;

    // Drawing.

    /// <summary>Picks the element's style from the theme, so a new theme restyles everything at once.</summary>
    public Func<Theme, Style>? Look { get; set { field = value; _styledFor = null; InvalidatePaint(); } }
    public float Opacity { get; set => Repaint(ref field, value); } = 1f;
    public float Scale { get; set => Repaint(ref field, value); } = 1f;
    public Vector2 Translate { get; set => Repaint(ref field, value); }
    /// <summary>Hides what children draw outside this element.</summary>
    public bool Clip { get; set => Repaint(ref field, value); }

    // Reacting.

    /// <summary>Whether the highlight can rest here, by pointer, keys or gamepad.</summary>
    public bool Focusable { get; set; }
    /// <summary>Lets a pointer pick the element up (<see cref="OnDragStart"/>).</summary>
    public bool CanDrag { get; set; }
    /// <summary>Clicked, or chosen with the submit button.</summary>
    public Action? OnClick { get; set; }

    // The tree.

    public Element? Parent { get; internal set; }
    public Ui? Ui { get; private set; }
    public ElementList Children { get; }
    /// <summary>Whatever the game wants to find this element by.</summary>
    public object? Tag { get; set; }

    // Results of the layout.

    /// <summary>The element's box, in UI units from its parent's top left corner.</summary>
    public RectF Box;
    /// <summary>The size its content asks for, padding included.</summary>
    internal Vector2 Natural;

    // States, each with how far it has set in (0 to 1).
    private bool _focused, _pressed, _selected, _enabled = true;
    private float _focus, _press, _select, _disable;
    internal bool Awake;
    /// <summary>A <see cref="Motion"/> is playing on it.</summary>
    internal bool Moving;
    private List<Binding>? _bindings;
    private Style? _style;
    private Theme? _styledFor;

    public Element() => Children = new ElementList(this);

    public bool Enabled { get => _enabled; set => SetState(ref _enabled, value); }
    public bool Selected { get => _selected; set => SetState(ref _selected, value); }
    public bool Focused { get => _focused; internal set => SetState(ref _focused, value); }
    public bool Pressed { get => _pressed; internal set => SetState(ref _pressed, value); }

    private void SetState(ref bool state, bool value)
    {
        if (state == value)
            return;
        state = value;
        Wake();
    }

    // Changing.

    /// <summary>The element's size or its children's places may change.</summary>
    public void InvalidateLayout() => Ui?.InvalidateLayout(this);

    /// <summary>The element looks different but stays where it is.</summary>
    public void InvalidatePaint() => Ui?.InvalidatePaint(this);

    private void Layout<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        InvalidateLayout();
    }

    protected void Repaint<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        InvalidatePaint();
    }

    /// <summary>Asks for <see cref="Step"/> every frame until it returns false.</summary>
    protected void Wake()
    {
        if (!Awake)
            Ui?.Wake(this);
    }

    /// <summary>Moves the element's own animations on; returns whether any still runs.</summary>
    protected internal virtual bool Step(float dt)
    {
        // Setting in is quicker than wearing off, so a pointer crossing a menu leaves a soft trail.
        var moving = Approach(ref _focus, _focused, dt, 0.07f, 0.16f)
            | Approach(ref _press, _pressed, dt, 0.04f, 0.14f)
            | Approach(ref _select, _selected, dt, 0.12f, 0.12f)
            | Approach(ref _disable, !_enabled, dt, 0.12f, 0.12f);
        InvalidatePaint();
        return moving;
    }

    private static bool Approach(ref float amount, bool on, float dt, float inTime, float outTime)
    {
        amount = on ? MathF.Min(1f, amount + dt / inTime) : MathF.Max(0f, amount - dt / outTime);
        return amount != (on ? 1f : 0f);
    }

    // Joining and leaving the UI.

    internal void Attach(Ui ui)
    {
        Ui = ui;
        if (_bindings != null)
        {
            foreach (var binding in _bindings)
                ui.Bindings.Add(binding);
        }
        // States set before joining show at once, without a transition.
        _select = _selected ? 1f : 0f;
        _disable = _enabled ? 0f : 1f;
        foreach (var child in Children)
            child.Attach(ui);
        OnAttached();
    }

    internal void Detach()
    {
        if (Ui is not { } ui)
            return;
        ui.Forget(this);
        if (_bindings != null)
        {
            foreach (var binding in _bindings)
                ui.Bindings.Remove(binding);
        }
        foreach (var child in Children)
            child.Detach();
        Awake = false;
        _focused = _pressed = false;
        _focus = _press = 0f;
        Ui = null;
    }

    /// <summary>The element joined a UI: its theme and fonts are there from now on.</summary>
    protected virtual void OnAttached() { }

    internal void AddBinding(Binding binding)
    {
        (_bindings ??= []).Add(binding);
        Ui?.Bindings.Add(binding);
    }

    // Input, for widgets to override. Points are in the element's own units.

    /// <summary>A direction was pressed while focused; true if the element used it, as a slider does left and right.</summary>
    protected internal virtual bool OnNavigate(Point direction) => false;
    protected internal virtual void OnFocused() { }
    protected internal virtual void OnPointerDown(Vector2 at) { }
    protected internal virtual void OnPointerDrag(Vector2 at) { }
    protected internal virtual void OnDragStart() { }
    /// <summary>Dropped, over another element or none.</summary>
    protected internal virtual void OnDragEnd(Element? over) { }
    protected virtual void OnClicked() => OnClick?.Invoke();

    internal void Click()
    {
        if (Enabled)
            OnClicked();
    }

    /// <summary>Scrolls whatever this is inside so it can be seen.</summary>
    public void Reveal()
    {
        for (var e = Parent; e != null; e = e.Parent)
            (e as ScrollView)?.Reveal(this);
    }

    // Layout and drawing, for widgets to override.

    /// <summary>
    /// The size of what the element draws itself, on one axis (0 is X). Widths are settled before heights
    /// are asked for, so text can wrap to <see cref="Box"/>'s width.
    /// </summary>
    protected internal virtual float MeasureContent(int axis) => 0f;

    /// <summary>Draws the element's own content over its box and under its children.</summary>
    protected virtual void OnPaint(UiBatch batch, RectF rect) { }

    /// <summary>Draws over the children.</summary>
    protected virtual void OnPaintOver(UiBatch batch, RectF rect) { }

    internal void Draw(UiBatch batch)
    {
        if (!Visible || Opacity <= 0f)
            return;
        var saved = batch.State;
        ref var state = ref batch.State;

        // Looked up once per theme, so a look may build its style on the spot (t => t.Slot with { ... }).
        if (_styledFor != Ui!.Theme)
        {
            _styledFor = Ui.Theme;
            _style = Look?.Invoke(_styledFor);
        }
        var style = _style;
        var paint = default(BoxPaint);
        var scale = Scale;
        var opacity = Opacity;
        if (style != null)
        {
            paint = style.Paint;
            var ink = style.Ink ?? state.Ink;
            style.Selected?.Apply(_select, ref paint, ref ink, ref scale, ref opacity);
            style.Focused?.Apply(Ease.OutQuad(_focus), ref paint, ref ink, ref scale, ref opacity);
            style.Pressed?.Apply(_press, ref paint, ref ink, ref scale, ref opacity);
            style.Disabled?.Apply(_disable, ref paint, ref ink, ref scale, ref opacity);
            state.Ink = ink;
        }
        state.Opacity *= opacity;
        Transform(ref state, scale);

        var rect = new RectF(0f, 0f, Box.Width, Box.Height);
        if (style != null)
            batch.Box(rect, in paint);
        OnPaint(batch, rect);
        if (Clip)
        {
            var min = state.Offset;
            var max = min + rect.Size * state.Scale;
            state.Clip = new Vector4(MathF.Max(state.Clip.X, min.X), MathF.Max(state.Clip.Y, min.Y),
                MathF.Min(state.Clip.Z, max.X), MathF.Min(state.Clip.W, max.Y));
        }
        for (int i = 0; i < Children.Count; ++i)
            Children[i].Draw(batch);
        if (Clip)
            state.Clip = saved.Clip;
        OnPaintOver(batch, rect);
        batch.State = saved;
    }

    /// <summary>Goes from the parent's space to this element's: its place, then its own movement about its centre.</summary>
    private void Transform(ref DrawState state, float scale)
    {
        state.Offset += (Box.Position + Translate) * state.Scale;
        if (scale != 1f)
        {
            state.Offset += Box.Size * (0.5f * (1f - scale) * state.Scale);
            state.Scale *= scale;
            state.Animating = true;
        }
        else if (Moving)
            state.Animating = true;
    }

    /// <summary>Where the element is on the screen, in pixels.</summary>
    public RectF ScreenRect
    {
        get
        {
            var state = new DrawState { Scale = Ui?.PixelsPerUnit ?? 1f };
            Compose(this, ref state);
            return new RectF(state.Offset.X, state.Offset.Y, Box.Width * state.Scale, Box.Height * state.Scale);

            static void Compose(Element element, ref DrawState state)
            {
                if (element.Parent != null)
                    Compose(element.Parent, ref state);
                element.Transform(ref state, element.Scale);
            }
        }
    }
}

/// <summary>An element's children. Adding one moves it into the parent's UI.</summary>
public sealed class ElementList(Element owner) : IEnumerable<Element>
{
    private readonly List<Element> _items = [];

    public int Count => _items.Count;
    public Element this[int index] => _items[index];

    public void Add(Element child)
    {
        child.Parent?.Children.Remove(child);
        child.Parent = owner;
        _items.Add(child);
        if (owner.Ui is { } ui)
            child.Attach(ui);
        owner.InvalidateLayout();
    }

    public void Remove(Element child)
    {
        if (!_items.Remove(child))
            return;
        child.Detach();
        child.Parent = null;
        owner.InvalidateLayout();
    }

    public void Clear()
    {
        for (int i = _items.Count - 1; i >= 0; --i)
            Remove(_items[i]);
    }

    public List<Element>.Enumerator GetEnumerator() => _items.GetEnumerator();
    IEnumerator<Element> IEnumerable<Element>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Children side by side.</summary>
public class Row : Element
{
    public Row() => (Flow, Align) = (Flow.Row, Align.Center);
}

/// <summary>Children one under the other.</summary>
public class Column : Element
{
    public Column() => (Flow, Align) = (Flow.Column, Align.Stretch);
}

/// <summary>Empty space that takes what its siblings leave.</summary>
public sealed class Spacer : Element
{
    public Spacer() => (Width, Height) = (Size.Grow(), Size.Grow());
}

/// <summary>Keeps its children clear of the screen's edges by the player's <see cref="Ui.SafeArea"/> (Unreal's Safe Zone).</summary>
public class SafeZone : Element
{
    public SafeZone() => (Width, Height) = (Size.Grow(), Size.Grow());

    protected internal override float MeasureContent(int axis)
    {
        var screen = Ui!.Root.Box.Size * Ui.SafeArea;
        Padding = (screen.X, screen.Y);
        return 0f;
    }
}

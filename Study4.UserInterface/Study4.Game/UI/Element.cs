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

    public Flow Flow { get; set => Content(ref field, value); }
    /// <summary>Cells in a row of a <see cref="Flow.Grid"/>.</summary>
    public int Columns { get; set => Content(ref field, value); } = 1;
    /// <summary>Space between children.</summary>
    public float Gap { get; set => Content(ref field, value); }
    public Edges Padding { get; set => Content(ref field, value); }
    public Align Align { get; set => Content(ref field, value); }
    public Justify Justify { get; set => Content(ref field, value); }

    // Being placed.

    public Size Width { get; set => Placing(ref field, value); }
    public Size Height { get; set => Placing(ref field, value); }
    public Vector2 MinSize { get; set => Placing(ref field, value); }
    public Vector2 MaxSize { get; set => Placing(ref field, value); } = new(float.PositiveInfinity);
    /// <summary>In a <see cref="Flow.Stack"/>: which point of the parent it holds to (<see cref="Anchors"/>).</summary>
    public Vector2 Anchor { get; set => Placing(ref field, value); }
    /// <summary>In a <see cref="Flow.Stack"/>: how far from its anchor.</summary>
    public Vector2 Offset { get; set => Placing(ref field, value); }
    /// <summary>A hidden element takes no space.</summary>
    public bool Visible { get; set => Placing(ref field, value); } = true;

    // Drawing.

    /// <summary>Picks the element's style from the theme, so a new theme restyles everything at once.</summary>
    public Func<Theme, Style>? Look { get; set { field = value; _styledFor = null; InvalidatePaint(); } }
    public float Opacity { get; set => Repaint(ref field, value); } = 1f;
    public float Scale { get; set => Repaint(ref field, value); } = 1f;
    public Vector2 Translate
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            // Its own drawing is as good as before, somewhere else: only what is around it is drawn again.
            Parent?.InvalidatePaint();
        }
    }
    /// <summary>Hides what children draw outside this element.</summary>
    public bool Clip { get; set => Repaint(ref field, value); }

    // Reacting.

    /// <summary>Whether the highlight can rest here, by pointer, keys or gamepad.</summary>
    public bool Focusable { get; set; }
    /// <summary>Only a pointer rests here, as on the ground of a map: keys and gamepads pass it by.</summary>
    public bool PointerOnly { get; init; }
    /// <summary>Up from the first control in it goes to the last, and down from the last to the first.</summary>
    public bool Wraps { get; init; }
    /// <summary>Lets a pointer pick the element up (<see cref="OnDragStart"/>).</summary>
    public bool CanDrag { get; set; }
    /// <summary>Clicked, or chosen with the submit button.</summary>
    public Action? OnClick { get; set; }
    /// <summary>
    /// The input that presses this from anywhere in the front screen (<see cref="UiInput.Shortcuts"/>).
    /// </summary>
    public int? Shortcut { get; init; }
    /// <summary>
    /// The menu input this button does the same as, though the screen or the highlight answers to it. It then
    /// only looks pressed.
    /// </summary>
    public MenuInput StandsFor { get; init; }

    // The tree.

    public Element? Parent { get; internal set; }
    public Ui? Ui { get; private set; }
    public ElementList Children { get; }

    // Results of the layout.

    /// <summary>The element's box, in UI units from its parent's top left corner.</summary>
    public RectF Box;
    /// <summary>The size its content asks for, padding included.</summary>
    internal Vector2 Natural;

    // States, each with how far it has set in (0 to 1).
    private bool _focused, _pressed, _selected, _enabled = true;
    private float _focus, _press, _select, _disable;
    private float _flash;       // seconds it still looks clicked
    private bool _flashed;      // it wears off quicker than a hover
    internal bool Awake;
    /// <summary>A <see cref="Motion"/> is playing on it.</summary>
    internal bool Moving;
    private List<Binding>? _bindings;
    private Style? _style;
    private static byte _lastSeed;
    private readonly byte _seed = _lastSeed += 97;
    private Theme? _styledFor;

    // What it drew last, to draw again as long as nothing in it changes. Places are relative to the
    // parent's, so they hold while the parent is itself repeated from frame to frame.
    private bool _dirty = true;
    private bool _drawn;
    private int _drawStart, _drawCount, _drawCulled;
    private Vector2 _drawOffset;
    private Vector4 _drawBounds;        // from the element's own offset
    private DrawState _drawState;
    private float _effectiveScale = 1f, _effectiveOpacity = 1f;
    internal bool LayoutDirty;
    internal bool IsDirty => _dirty;

    public Element() => Children = new ElementList(this);

    public bool Enabled { get => _enabled; set => SetState(ref _enabled, value); }
    public bool Selected { get => _selected; set => SetState(ref _selected, value); }
    public bool Focused { get => _focused; internal set => SetState(ref _focused, value); }
    public bool Pressed { get => _pressed; internal set => SetState(ref _pressed, value); }

    /// <summary>
    /// Looks as if it was clicked, for a moment: a key acts at once, so there is nothing else to see of it. If it
    /// closes the screen, that waits a moment to show it (<see cref="Screen.Lingers"/>).
    /// </summary>
    public void ShowPress()
    {
        (_flash, _flashed, _press, _focus) = (0.05f, true, 1f, 1f);
        InvalidatePaint();
        Wake();
    }

    private void SetState(ref bool state, bool value)
    {
        if (state == value)
            return;
        state = value;
        Wake();
    }

    // Changing.

    /// <summary>What is inside the element, and so perhaps its size, changed.</summary>
    public void InvalidateLayout()
    {
        // Even where every size comes out as it was, what is inside is different.
        InvalidatePaint();
        Ui?.InvalidateLayout(this);
    }

    /// <summary>The element looks different but stays where it is.</summary>
    public void InvalidatePaint()
    {
        for (var e = this; e != null; e = e.Parent)
            e._dirty = true;
    }

    /// <summary>Sets something its children are placed by.</summary>
    private void Content<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        InvalidateLayout();
    }

    /// <summary>Sets something its parent places it by.</summary>
    private void Placing<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        (Parent ?? this).InvalidateLayout();
    }

    /// <summary>The layout's result. Moving leaves the element's own drawing as it was; a new size doesn't.</summary>
    internal void SetBox(int axis, float position, float length)
    {
        ref var at = ref axis == 0 ? ref Box.X : ref Box.Y;
        ref var size = ref axis == 0 ? ref Box.Width : ref Box.Height;
        if (size != length)
        {
            size = length;
            InvalidatePaint();
        }
        if (at != position)
        {
            at = position;
            Parent?.InvalidatePaint();
        }
    }

    /// <summary>
    /// Whether nothing inside the element can change its size on an axis, so a layout can start at it
    /// (Flutter's relayout boundary).
    /// </summary>
    internal bool HasOwnLength(int axis)
    {
        var kind = (axis == 0 ? Width : Height).Kind;
        return Parent == null || kind == SizeKind.Fixed || kind != SizeKind.Fit && Parent.HasOwnLength(axis);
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
        _flash = MathF.Max(0f, _flash - dt);
        var flashes = _flash > 0f;
        var moving = flashes | Approach(ref _focus, _focused || flashes, dt, 0.07f, _flashed ? 0.07f : 0.16f)
            | Approach(ref _press, _pressed || flashes, dt, 0.04f, 0.07f)
            | Approach(ref _select, _selected, dt, 0.12f, 0.12f)
            | Approach(ref _disable, !_enabled, dt, 0.12f, 0.12f);
        _flashed &= moving;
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
        _drawn = false;
        _dirty = true;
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
        _focus = _press = _flash = 0f;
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

    /// <summary>
    /// A direction was pressed while focused; true if the element used it, as a slider does left and right.
    /// </summary>
    protected internal virtual bool OnNavigate(Point direction) => false;
    protected internal virtual void OnFocused() { }
    protected internal virtual void OnPointerDown(Vector2 at) { }
    protected internal virtual void OnPointerDrag(Vector2 at) { }
    /// <summary>
    /// The wheel turned over the element or something in it, in notches, up positive; true if it used it.
    /// </summary>
    protected internal virtual bool OnWheel(float notches) => false;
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

    /// <summary>Where a parent's drawing began, last frame and this one.</summary>
    internal struct DrawContext
    {
        /// <summary>The parent was drawn last frame, so what its children drew can be found there.</summary>
        public bool HasLast;
        public int LastStart, Start;
        public Vector2 LastOffset, Offset;
    }

    /// <summary>
    /// Draws the element and what is in it. A subtree in which nothing changed isn't visited: its run of
    /// last frame's instances is copied, moved if the element moved (Slate's invalidation, and UI
    /// Toolkit's dynamic transforms).
    /// </summary>
    internal void Draw(UiBatch batch, in DrawContext parent)
    {
        if (!Visible || Opacity <= 0f)
        {
            _drawn = false;
            return;
        }
        var saved = batch.State;
        ref var state = ref batch.State;
        var context = new DrawContext
        {
            HasLast = _drawn && parent.HasLast,
            LastStart = parent.LastStart + _drawStart,
            Start = batch.Count,
            LastOffset = parent.LastOffset + _drawOffset,
        };

        if (context.HasLast && !_dirty && Ui!.CanRepeat)
        {
            Transform(ref state, _effectiveScale);
            if (TryRepeat(batch, in state, ref context))
            {
                Remember(in parent, in context);
                batch.State = saved;
                return;
            }
            state = saved;
        }

        ++Ui!.ElementsDrawn;
        _dirty = false;
        var outerBounds = batch.Bounds;
        var outerCulled = batch.Culled;
        batch.Bounds = UiBatch.NoBounds;
        batch.Culled = 0;

        // Looked up once per theme, so a look may build its style on the spot (t => t.Slot with { ... }).
        if (_styledFor != Ui.Theme)
        {
            _styledFor = Ui.Theme;
            _style = Look?.Invoke(_styledFor);
        }
        var style = _style;
        var paint = default(BoxPaint);
        _effectiveScale = Scale;
        _effectiveOpacity = Opacity;
        if (style != null)
        {
            paint = style.Paint;
            var ink = style.Ink ?? state.Ink;
            style.Selected?.Apply(_select, ref paint, ref ink, ref _effectiveScale, ref _effectiveOpacity);
            style.Focused?.Apply(Ease.OutQuad(_focus), ref paint, ref ink, ref _effectiveScale, ref _effectiveOpacity);
            style.Pressed?.Apply(_press, ref paint, ref ink, ref _effectiveScale, ref _effectiveOpacity);
            style.Disabled?.Apply(_disable, ref paint, ref ink, ref _effectiveScale, ref _effectiveOpacity);
            state.Ink = ink;
        }
        state.Opacity *= _effectiveOpacity;
        Transform(ref state, _effectiveScale);
        state.Seed = _seed;
        // What it was drawn under; the opacity and ink are the parent's, as its own can only change with it.
        _drawState = state with { Opacity = saved.Opacity, Ink = saved.Ink };
        context.Offset = state.Offset;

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
            ++batch.Culled;   // its instances hold a clip that would have to move with them
        }
        for (int i = 0; i < Children.Count; ++i)
            Children[i].Draw(batch, in context);
        if (Clip)
            state.Clip = saved.Clip;
        OnPaintOver(batch, rect);

        _drawCount = batch.Count - context.Start;
        _drawCulled = batch.Culled;
        var bounds = batch.Bounds;
        var o = context.Offset;
        _drawBounds = bounds - new Vector4(o.X, o.Y, o.X, o.Y);
        batch.Bounds = outerBounds;
        batch.Culled += outerCulled;
        batch.Include(bounds);
        Remember(in parent, in context);
        batch.State = saved;
    }

    private void Remember(in DrawContext parent, in DrawContext context)
    {
        _drawn = true;
        _drawStart = context.Start - parent.Start;
        _drawOffset = context.Offset - parent.Offset;
    }

    /// <summary>
    /// Copies last frame's drawing if it would come out the same: under the same scale, opacity, ink and
    /// clip, and moved only by whole pixels. Something partly cut off by the clip can't be moved, because
    /// what was cut isn't there to copy.
    /// </summary>
    private bool TryRepeat(UiBatch batch, in DrawState state, ref DrawContext context)
    {
        if (state.Scale != _drawState.Scale || state.Opacity != _drawState.Opacity || state.Ink != _drawState.Ink
            || state.Clip != _drawState.Clip || state.Animating != _drawState.Animating)
            return false;
        var moved = state.Offset - context.LastOffset;
        var shift = new Vector2(MathF.Round(moved.X), MathF.Round(moved.Y));
        // By part of a pixel its edges would land differently. A float's error is not that.
        if (MathF.Abs(moved.X - shift.X) > 0.01f || MathF.Abs(moved.Y - shift.Y) > 0.01f)
            return false;
        // Measured from where it was really drawn, so errors don't add up from frame to frame.
        context.Offset = context.LastOffset + shift;
        var o = context.Offset;
        var bounds = _drawBounds + new Vector4(o.X, o.Y, o.X, o.Y);
        if (shift != Vector2.Zero && (_drawCulled > 0 || _drawCount > 0
            && (bounds.X < state.Clip.X || bounds.Y < state.Clip.Y || bounds.Z > state.Clip.Z || bounds.W > state.Clip.W)))
            return false;
        batch.Repeat(context.LastStart, _drawCount, shift);
        batch.Include(bounds);
        batch.Culled += _drawCulled;
        return true;
    }

    /// <summary>
    /// Goes from the parent's space to this element's: its place, then its own movement about its centre.
    /// </summary>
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
    public int IndexOf(Element child) => _items.IndexOf(child);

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

/// <summary>
/// Keeps its children clear of the screen's edges by the player's <see cref="Ui.SafeArea"/> (Unreal's Safe
/// Zone).
/// </summary>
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

using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;

namespace Study4.Game.UI;

/// <summary>
/// The UI as a whole: the root of the element tree, the theme, the scale, and the frame's work in order.
/// Call <see cref="Resize"/>, <see cref="Update"/> and <see cref="Draw"/> once a frame.
/// </summary>
public sealed class Ui
{
    /// <summary>
    /// Everything is laid out for a screen this size and scaled to the real one. A wider or taller screen
    /// has more room rather than bigger controls (Unity's Canvas Scaler, "scale with screen size").
    /// </summary>
    public static readonly Vector2 Reference = new(1920f, 1080f);

    private readonly UiBatch _batch;
    private readonly List<Element> _awake = [];
    private readonly List<Playing> _motions = [];
    private Point _screen;
    private bool _layoutDirty = true;

    private struct Playing
    {
        public Element Element;
        public Motion Motion;
        public float Time;      // negative while it waits
        public Action? Then;
    }

    /// <summary>The game's own layers, under every screen: nameplates, then the HUD.</summary>
    public Element Game { get; } = new() { Width = Size.Grow(), Height = Size.Grow() };
    /// <summary>The open menus and dialogs.</summary>
    public ScreenStack Screens { get; } = new();
    /// <summary>Over everything: what is being dragged.</summary>
    public Element Overlay { get; } = new() { Width = Size.Grow(), Height = Size.Grow() };
    public InputRouter Input { get; }

    /// <summary>Fills the screen; children anchor to its edges and draw in the order they were added.</summary>
    public Element Root { get; }
    public BindingList Bindings { get; } = new();
    public UiAtlas Atlas => _batch.Atlas;

    // The player's settings. Each takes effect at once.

    public Theme Theme { get; set { field = value; InvalidateLayout(Root); } }
    /// <summary>The player's size for the whole UI, on top of fitting the screen.</summary>
    public float UserScale { get; set { field = value; InvalidateLayout(Root); } } = 1f;
    /// <summary>The player's size for text alone; the layout makes room for it.</summary>
    public float TextScale { get; set { field = value; InvalidateLayout(Root); } } = 1f;
    /// <summary>The margin kept clear along the screen's edges, as a part of its size, for televisions that crop it.</summary>
    public float SafeArea { get; set { field = value; InvalidateLayout(Root); } } = 0.025f;
    /// <summary>Things fade in place instead of moving, for players whom motion makes unwell.</summary>
    public bool ReduceMotion { get; set; }

    public float PixelsPerUnit { get; private set; } = 1f;

    // Work done in the last frame, for the measurement tools.
    public int ElementsLaidOut { get; private set; }

    public Ui(UiBatch batch, Theme theme)
    {
        _batch = batch;
        Theme = theme;
        Input = new InputRouter();
        Root = new Element { Children = { Game, Screens, Overlay } };
        Root.Attach(this);
    }

    /// <summary>Handles the player's input, reads the game's data into the elements, and moves animations on.</summary>
    public void Update(in UiInput input, float dt)
    {
        // A screen opened since the last frame has no layout yet, so nothing in it can be pointed at.
        Layout();
        Input.Update(in input, Screens.Front, dt);
        Bindings.Poll();
        StepMotions(dt);
        for (int i = _awake.Count - 1; i >= 0; --i)
        {
            var element = _awake[i];
            if (element.Step(dt))
                continue;
            element.Awake = false;
            _awake.RemoveAt(i);
        }
    }

    /// <summary>Sets the size of the screen to lay out for, in pixels.</summary>
    public void Resize(int width, int height)
    {
        if (_screen == new Point(width, height))
            return;
        _screen = new Point(width, height);
        _layoutDirty = true;
    }

    /// <summary>Lays out the tree if anything in it changed.</summary>
    private void Layout()
    {
        if (!_layoutDirty || _screen == Point.Zero)
            return;
        PixelsPerUnit = MathF.Max(0.25f, MathF.Min(_screen.X / Reference.X, _screen.Y / Reference.Y) * UserScale);
        Root.Box = new RectF(0f, 0f, _screen.X / PixelsPerUnit, _screen.Y / PixelsPerUnit);
        LayoutPass.Run(Root);
        _layoutDirty = false;
    }

    /// <summary>Lays out what changed and draws the tree.</summary>
    public void Draw()
    {
        Layout();
        _batch.Begin();
        _batch.State.Scale = PixelsPerUnit;
        _batch.State.Ink = Theme.Ink;
        Root.Draw(_batch);
        _batch.Flush();
    }

    internal void InvalidateLayout(Element element) => _layoutDirty = true;

    internal void InvalidatePaint(Element element) { }

    internal void Wake(Element element)
    {
        element.Awake = true;
        _awake.Add(element);
    }

    internal void Forget(Element element)
    {
        if (element.Awake)
            _awake.Remove(element);
        StopMotion(element);
        Input.Forget(element);
    }

    private void StopMotion(Element element)
    {
        if (!element.Moving)
            return;
        element.Moving = false;
        for (int i = _motions.Count - 1; i >= 0; --i)
        {
            if (_motions[i].Element == element)
                _motions.RemoveAt(i);
        }
    }

    internal void Play(Element element, Motion motion, float delay, Action? then)
    {
        StopMotion(element);
        element.Moving = true;
        motion.Apply(element, 0f, ReduceMotion);
        _motions.Add(new Playing { Element = element, Motion = motion, Time = -delay, Then = then });
    }

    private void StepMotions(float dt)
    {
        for (int i = _motions.Count - 1; i >= 0; --i)
        {
            var playing = _motions[i];
            playing.Time += dt;
            _motions[i] = playing;
            if (playing.Time <= 0f)
                continue;
            var part = MathF.Min(1f, playing.Time / playing.Motion.Duration);
            playing.Motion.Apply(playing.Element, part, ReduceMotion);
            if (part < 1f)
                continue;
            _motions.RemoveAt(i);
            playing.Element.Moving = false;
            playing.Element.InvalidatePaint();   // at rest its edges settle on whole pixels
            playing.Then?.Invoke();
            i = Math.Min(i, _motions.Count);   // it may have removed others
        }
    }
}

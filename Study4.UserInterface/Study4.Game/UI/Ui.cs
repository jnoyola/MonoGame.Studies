using System.Diagnostics;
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
    private readonly List<Element> _layoutRoots = [];
    private Point _screen;
    private float _time;
    private bool _layoutAll = true;
    private bool _drawAll = true;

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

    public Theme Theme { get; set { field = value; InvalidateAll(); } }
    /// <summary>The player's size for the whole UI, on top of fitting the screen.</summary>
    public float UserScale { get; set { field = value; InvalidateAll(); } } = 1f;
    /// <summary>The player's size for text alone; the layout makes room for it.</summary>
    public float TextScale { get; set { field = value; InvalidateAll(); } } = 1f;
    /// <summary>
    /// The margin kept clear along the screen's edges, as a part of its size, for televisions that crop it.
    /// </summary>
    public float SafeArea { get; set { field = value; InvalidateAll(); } } = 0.025f;
    /// <summary>Things fade in place instead of moving, for players whom motion makes unwell.</summary>
    public bool ReduceMotion { get; set; }

    public float PixelsPerUnit { get; private set; } = 1f;

    /// <summary>
    /// Lays out only what a change can reach, and draws the rest from the last frame's instances. The picture
    /// is the same without it, only slower: turn it off to check that, or to measure what it saves.
    /// </summary>
    public bool KeepsWork { get; init; } = true;

    internal bool CanRepeat => KeepsWork && !_drawAll;

    // Work done in the last frame, for the measurement tools.
    public int ElementsLaidOut { get; internal set; }
    public int ElementsDrawn { get; internal set; }
    public float UpdateMilliseconds { get; private set; }
    public float LayoutMilliseconds { get; private set; }
    public float DrawMilliseconds { get; private set; }
    public float UploadMilliseconds { get; private set; }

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
        LayoutMilliseconds = 0f;
        ElementsLaidOut = 0;
        Layout();
        var start = Stopwatch.GetTimestamp();
        if (!ReduceMotion)
            _time = (_time + dt) % 3600f;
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
        Screens.Front?.OnUpdated();
        UpdateMilliseconds = Since(start);
    }

    /// <summary>
    /// The nearest place a whole number of pixels away. What moves by these stays as sharp as at rest, and
    /// is drawn again by copying, exactly.
    /// </summary>
    public Vector2 WholePixels(Vector2 units) =>
        new(MathF.Round(units.X * PixelsPerUnit) / PixelsPerUnit, MathF.Round(units.Y * PixelsPerUnit) / PixelsPerUnit);

    private static float Since(long start) => (float)Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    /// <summary>Sets the size of the screen to lay out for, in pixels.</summary>
    public void Resize(int width, int height)
    {
        if (_screen == new Point(width, height))
            return;
        _screen = new Point(width, height);
        InvalidateAll();
    }

    /// <summary>Lays out what changed, if anything did.</summary>
    private void Layout()
    {
        if (_screen == Point.Zero || !_layoutAll && _layoutRoots.Count == 0)
            return;
        var start = Stopwatch.GetTimestamp();
        if (_layoutAll || !KeepsWork)
        {
            PixelsPerUnit = MathF.Max(0.25f, MathF.Min(_screen.X / Reference.X, _screen.Y / Reference.Y) * UserScale);
            Root.Box = new RectF(0f, 0f, _screen.X / PixelsPerUnit, _screen.Y / PixelsPerUnit);
            ElementsLaidOut += LayoutPass.Run(Root);
        }
        else
        {
            for (int i = 0; i < _layoutRoots.Count; ++i)
            {
                if (_layoutRoots[i].Ui == this && !IsInsideAnother(_layoutRoots[i]))
                    ElementsLaidOut += LayoutPass.Run(_layoutRoots[i]);
            }
        }
        foreach (var root in _layoutRoots)
            root.LayoutDirty = false;
        _layoutRoots.Clear();
        _layoutAll = false;
        LayoutMilliseconds += Since(start);
    }

    /// <summary>Whether a layout that starts further up will do this one's work.</summary>
    private static bool IsInsideAnother(Element root)
    {
        for (var e = root.Parent; e != null; e = e.Parent)
        {
            if (e.LayoutDirty)
                return true;
        }
        return false;
    }

    /// <summary>Lays out what changed and draws the tree.</summary>
    public void Draw()
    {
        Layout();
        var start = Stopwatch.GetTimestamp();
        ElementsDrawn = 0;
        // Nothing changed anywhere: the graphics card still has the whole frame.
        var unchanged = CanRepeat && !Root.IsDirty;
        if (!unchanged)
        {
            _batch.Begin();
            _batch.State.Scale = PixelsPerUnit;
            _batch.State.Ink = Theme.SceneInk;
            Root.Draw(_batch, new Element.DrawContext { HasLast = true });
            _drawAll = false;
        }
        _batch.Time = _time;
        DrawMilliseconds = Since(start);
        start = Stopwatch.GetTimestamp();
        _batch.Flush(unchanged);
        UploadMilliseconds = Since(start);
    }

    /// <summary>Everything is laid out and drawn again: the theme, the screen or a setting changed.</summary>
    public void InvalidateAll()
    {
        _layoutAll = _drawAll = true;
        Root?.InvalidatePaint();
    }

    /// <summary>Finds how far up a change inside an element can be felt, and lays out from there.</summary>
    internal void InvalidateLayout(Element element)
    {
        while (!element.HasOwnLength(0) || !element.HasOwnLength(1))
            element = element.Parent!;
        if (element.LayoutDirty)
            return;
        element.LayoutDirty = true;
        _layoutRoots.Add(element);
    }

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

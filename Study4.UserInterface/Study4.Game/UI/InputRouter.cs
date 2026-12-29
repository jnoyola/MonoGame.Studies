using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// Turns the frame's input into focus, clicks, drags and scrolling within the front screen. There is one
/// highlight for every device: the pointer focuses what it is over, and keys and gamepads move the same
/// focus to the nearest element in the direction pressed.
/// </summary>
public sealed class InputRouter
{
    private const float RepeatDelay = 0.38f, RepeatInterval = 0.085f;
    private const float DragDistance = 8f;     // pixels
    /// <summary>How much worse a neighbour is for each unit it is out of line, against each unit it is away.</summary>
    private const float OutOfLineCost = 2.5f;

    private UiInput _input, _last;
    private bool _started;
    private Element? _scope;
    private Element? _pressed;
    private Vector2 _pressedAt;
    private bool _dragging;
    private bool _lostFocus;     // what had it left the UI
    private Point _direction;
    private float _repeat;
    private readonly List<Element> _candidates = [];

    public Element? Focused { get; private set; }

    public Vector2 Pointer => _input.Pointer;

    /// <summary>
    /// The player is choosing with the pointer. Keys and gamepads take over as soon as they are used, and
    /// the pointer as soon as it moves, so the highlight never waits for the device not in hand.
    /// </summary>
    public bool HasPointer { get; private set; }

    /// <summary>
    /// Handles a frame of input for one screen, the only one that gets any (a modal scope: Unreal
    /// CommonUI's activated widget, Unity's focus on the top panel).
    /// </summary>
    internal void Update(in UiInput input, Screen? screen, float dt)
    {
        _last = _started ? _input : input;
        _started = true;
        _input = input;
        if (!input.HasPointer || input.Navigate != Vector2.Zero || input.SubmitPressed || input.PreviousTabPressed || input.NextTabPressed)
            HasPointer = false;
        else if (input.Pointer != _last.Pointer || input.PointerHeld || input.Wheel != 0f)
            HasPointer = true;
        if (_scope != screen)
        {
            Release(cancelled: true);
            _scope = screen;
            Focus(screen is null ? null : screen.LastFocus ?? screen.FirstFocus ?? FirstIn(screen));
        }
        if (screen == null)
            return;

        screen.Lingers = false;
        UpdatePointer(screen);
        UpdateNavigation(screen, dt);
        UpdateSubmit(screen);
        if (_scope != screen)
            return;
        if (input.PreviousTabPressed)
            screen.OnTab(-1);
        if (input.NextTabPressed)
            screen.OnTab(1);
        if (input.Shortcuts != 0 && !screen.OnShortcuts(input.Shortcuts) && WithShortcut(screen, input.Shortcuts) is { } button)
        {
            ShowPress(button, screen);
            button.Click();
        }
        if (_scope != screen || screen.Ui == null)
            return;
        if (input.CancelPressed)
        {
            ShowPressOfStandIn(MenuInput.Cancel, screen);
            screen.OnCancel();
        }
    }

    private static void ShowPress(Element button, Screen screen)
    {
        button.ShowPress();
        screen.Lingers = true;
    }

    /// <summary>Shows the press on the button that <see cref="Element.StandsFor"/> an input, if there is one.</summary>
    private void ShowPressOfStandIn(MenuInput input, Screen screen)
    {
        _candidates.Clear();
        Collect(screen, pointerOnly: true);
        if (_candidates.Find(e => e.StandsFor == input) is { } button)
            ShowPress(button, screen);
    }

    private Element? WithShortcut(Element scope, ulong pressed)
    {
        _candidates.Clear();
        Collect(scope, pointerOnly: true);
        return _candidates.Find(e => e.Shortcut is { } shortcut && (pressed >> shortcut & 1) != 0);
    }

    /// <summary>Moves the highlight; null hides it.</summary>
    public void Focus(Element? element)
    {
        if (element != null && _scope is Screen screen)
            screen.LastFocus = element;
        if (Focused == element)
            return;
        if (Focused != null)
            Focused.Focused = Focused.Pressed = false;
        Focused = element;
        if (element == null)
            return;
        element.Focused = true;
        element.OnFocused();
    }

    /// <summary>Puts the highlight on the first control inside an element.</summary>
    public void FocusFirst(Element inside)
    {
        if (FirstIn(inside) is { } first)
            Focus(first);
    }

    /// <summary>An element left the UI: nothing may refer to it any more.</summary>
    internal void Forget(Element element)
    {
        if (Focused == element)
            (Focused, _lostFocus) = (null, true);
        if (_pressed == element)
            (_pressed, _dragging) = (null, false);
        if (_scope is Screen screen && screen.LastFocus == element)
            screen.LastFocus = null;
    }

    private void UpdatePointer(Element scope)
    {
        if (!HasPointer)
        {
            // The player went back to keys or a gamepad: bring the highlight back.
            if (!_input.HasPointer && _last.HasPointer && Focused == null)
                Focus(Recall(scope));
            return;
        }
        var moved = _input.Pointer != _last.Pointer;
        var pressed = _input.PointerHeld && !_last.PointerHeld;
        // Something else may have moved under a pointer at rest, as when a line is taken from a list.
        var lost = _lostFocus && Focused == null;
        _lostFocus = false;
        var over = moved || pressed || lost || _input.Wheel != 0f ? ElementAt(_input.Pointer) : null;
        if ((moved || pressed || lost) && _pressed == null)
            Focus(over);

        if (_input.Wheel != 0f)
            TurnWheel(scope, _input.Pointer, _input.Wheel);

        if (pressed && over != null)
        {
            _pressed = over;
            _pressedAt = _input.Pointer;
            over.Pressed = true;
            over.OnPointerDown(Local(over, _input.Pointer));
        }
        else if (_pressed is { } held && _input.PointerHeld)
        {
            if (moved)
                held.OnPointerDrag(Local(held, _input.Pointer));
            if (!_dragging && held.CanDrag && Vector2.Distance(_input.Pointer, _pressedAt) > DragDistance)
            {
                _dragging = true;
                held.OnDragStart();
            }
        }
        else if (_pressed != null && !_input.PointerHeld && _last.PointerHeld)
            Release(cancelled: false);
    }

    private void Release(bool cancelled)
    {
        if (_pressed is not { } element)
            return;
        var dragged = _dragging;
        (_pressed, _dragging) = (null, false);
        element.Pressed = false;
        var over = cancelled ? null : ElementAt(_input.Pointer);
        if (dragged)
            element.OnDragEnd(over);
        else if (over == element)
            element.Click();
        if (!cancelled && Focused != over && element.Ui != null)
            Focus(over);
    }

    private void UpdateNavigation(Element scope, float dt)
    {
        // One direction at a time: the stronger axis.
        var held = _input.Navigate;
        var direction = held.LengthSquared() < 0.01f ? Point.Zero
            : MathF.Abs(held.X) > MathF.Abs(held.Y) ? new Point(MathF.Sign(held.X), 0) : new Point(0, -MathF.Sign(held.Y));
        if (direction == Point.Zero)
        {
            _direction = direction;
            return;
        }
        var repeats = direction == _direction;
        if (repeats)
        {
            _repeat -= dt;
            if (_repeat > 0f)
                return;
            _repeat = RepeatInterval;
        }
        else
        {
            _direction = direction;
            _repeat = RepeatDelay;
        }

        if (Focused == null)
        {
            Focus(Recall(scope));
            return;
        }
        if (Focused.OnNavigate(direction))
            return;
        // Held down, it stops at the end; only a new press goes round.
        if ((Neighbour(scope, Focused, direction) ?? (repeats ? null : OtherEnd(Focused, direction))) is { } next)
        {
            Focus(next);
            next.Reveal();
        }
    }

    /// <summary>
    /// The control at the far end of the list this one is at the end of, if the list <see
    /// cref="Element.Wraps"/>.
    /// </summary>
    private Element? OtherEnd(Element from, Point direction)
    {
        var list = from.Parent;
        while (list is { Wraps: false })
            list = list.Parent;
        if (list == null || direction.Y == 0)
            return null;
        _candidates.Clear();
        Collect(list);
        return _candidates.Count == 0 ? null : direction.Y > 0 ? _candidates[0] : _candidates[^1];
    }

    private void UpdateSubmit(Screen screen)
    {
        if (Focused is not { } focused)
            return;
        if (_pressed == null && focused.Pressed != (_input.SubmitHeld && focused.Enabled))
            focused.Pressed = _input.SubmitHeld && focused.Enabled;
        if (!_input.SubmitPressed || !focused.Enabled)
            return;
        ShowPressOfStandIn(MenuInput.Submit, screen);
        ShowPress(focused, screen);
        focused.Click();
    }

    private Element? Recall(Element scope) => (scope as Screen)?.LastFocus is { } last && IsShown(last) ? last : FirstIn(scope);

    private static bool IsShown(Element element)
    {
        for (var e = element; e != null; e = e.Parent)
        {
            if (!e.Visible)
                return false;
        }
        return element.Ui != null;
    }

    private Element? FirstIn(Element scope)
    {
        _candidates.Clear();
        Collect(scope);
        return _candidates.Count > 0 ? _candidates[0] : null;
    }

    /// <param name="pointerOnly">Also what the highlight passes by without a pointer.</param>
    private void Collect(Element element, bool pointerOnly = false)
    {
        if (!element.Visible)
            return;
        if (element is { Focusable: true, Enabled: true } && (pointerOnly || !element.PointerOnly))
            _candidates.Add(element);
        for (int i = 0; i < element.Children.Count; ++i)
            Collect(element.Children[i], pointerOnly);
    }

    /// <summary>
    /// The nearest focusable element in a direction, ones in line with the focus before ones off to the
    /// side (Unity's automatic navigation, Godot's focus neighbours). No screen has to wire its own.
    /// </summary>
    private Element? Neighbour(Element scope, Element from, Point direction)
    {
        _candidates.Clear();
        Collect(scope);
        var a = from.ScreenRect;
        Element? best = null;
        var bestCost = float.MaxValue;
        foreach (var candidate in _candidates)
        {
            if (candidate == from)
                continue;
            var b = candidate.ScreenRect;
            float away, apart, offCentre;
            if (direction.X != 0)
            {
                if ((b.Centre.X - a.Centre.X) * direction.X <= 1f)
                    continue;
                away = MathF.Max(0f, direction.X > 0 ? b.X - a.Right : a.X - b.Right);
                apart = MathF.Max(0f, MathF.Max(b.Y - a.Bottom, a.Y - b.Bottom));
                offCentre = MathF.Abs(b.Centre.Y - a.Centre.Y);
            }
            else
            {
                if ((b.Centre.Y - a.Centre.Y) * direction.Y <= 1f)
                    continue;
                away = MathF.Max(0f, direction.Y > 0 ? b.Y - a.Bottom : a.Y - b.Bottom);
                apart = MathF.Max(0f, MathF.Max(b.X - a.Right, a.X - b.Right));
                offCentre = MathF.Abs(b.Centre.X - a.Centre.X);
            }
            var cost = away + apart * OutOfLineCost + offCentre * 0.1f;
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            best = candidate;
        }
        return best;
    }

    /// <summary>The focusable element drawn on top at a point of the screen, in the front screen.</summary>
    public Element? ElementAt(Vector2 pixels) => _scope == null ? null : Find(_scope, pixels);

    private static Element? Find(Element element, Vector2 pixels)
    {
        if (!element.Visible || element.Clip && !element.ScreenRect.Contains(pixels))
            return null;
        for (int i = element.Children.Count - 1; i >= 0; --i)
        {
            if (Find(element.Children[i], pixels) is { } found)
                return found;
        }
        return element.Focusable && element.Enabled && element.ScreenRect.Contains(pixels) ? element : null;
    }

    /// <summary>Offers the wheel to what is under the pointer, the innermost first, until something uses it.</summary>
    private static bool TurnWheel(Element element, Vector2 pixels, float notches)
    {
        if (!element.Visible || element.Clip && !element.ScreenRect.Contains(pixels))
            return false;
        for (int i = element.Children.Count - 1; i >= 0; --i)
        {
            if (TurnWheel(element.Children[i], pixels, notches))
                return true;
        }
        return element.ScreenRect.Contains(pixels) && element.OnWheel(notches);
    }

    /// <summary>A point of the screen in an element's own units.</summary>
    private static Vector2 Local(Element element, Vector2 pixels)
    {
        var rect = element.ScreenRect;
        return (pixels - rect.Position) * (element.Box.Width / MathF.Max(1f, rect.Width));
    }
}

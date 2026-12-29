using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// A menu or dialog that covers the game. It opens over the screen before it, takes all input while it is
/// in front, and gives it back when it closes, with the highlight where the player left it.
/// </summary>
public abstract class Screen : Element
{
    /// <summary>What is highlighted when the screen first opens; without one, its first control.</summary>
    public Element? FirstFocus { get; protected set; }
    internal Element? LastFocus;
    /// <summary>A key just pressed one of its buttons: if that closes it, it stays long enough to show which.</summary>
    internal bool Lingers;

    protected Screen()
    {
        (Width, Height) = (Size.Grow(), Size.Grow());
    }

    /// <summary>Darkens the game behind it.</summary>
    public bool Dims { get; protected init; } = true;

    /// <summary>
    /// A question about the screen before it, which stays in sight behind: it darkens that screen, not only the game.
    /// </summary>
    public bool IsDialog
    {
        get;
        protected init
        {
            field = value;
            Look = value ? t => t.Scrim : null;
        }
    }

    /// <summary>The screen came in: start its entrance.</summary>
    public virtual void OnOpened() => this.Play(Motion.FadeIn);

    /// <summary>Back, or Escape: leaves the screen unless it has something better to do.</summary>
    public virtual void OnCancel() => Close();

    /// <summary>
    /// Shortcuts were pressed (<see cref="UiInput.Shortcuts"/>): true keeps them from the screen's controls.
    /// </summary>
    public virtual bool OnShortcuts(ulong pressed) => false;

    /// <summary>Every frame it is in front, after input: for what follows the pointer or the highlight.</summary>
    public virtual void OnUpdated() { }

    /// <summary>The previous (-1) or next (1) tab was asked for.</summary>
    public virtual void OnTab(int direction) { }

    public void Close() => Ui?.Screens.Close(this);
}

/// <summary>
/// The open screens, the front one last (Unreal CommonUI's widget stacks). Pausing, showing the pointer
/// and hiding the HUD all follow from whether it is empty.
/// </summary>
public sealed class ScreenStack : Element
{
    private readonly List<Screen> _open = [];
    // One for the whole stack, so going from screen to screen doesn't flash the game behind.
    private readonly Element _scrim = new() { Width = Size.Grow(), Height = Size.Grow(), Look = t => t.Scrim, Opacity = 0f };
    private bool _dimmed;

    public ScreenStack()
    {
        (Width, Height) = (Size.Grow(), Size.Grow());
        Children.Add(_scrim);
    }

    /// <summary>The open screen of this kind, in front or behind.</summary>
    public T? Find<T>() where T : Screen => _open.FindLast(screen => screen is T) as T;

    public Screen? Front => _open.Count > 0 ? _open[^1] : null;
    public bool IsEmpty => _open.Count == 0;

    public void Open(Screen screen)
    {
        // The one behind stays, unseen, and its focus with it.
        if (Front is { } behind && !screen.IsDialog)
            behind.Play(Motion.FadeOut, then: () => behind.Visible = false);
        _open.Add(screen);
        Children.Add(screen);
        screen.OnOpened();
        Dim();
    }

    /// <summary>Opens a screen in place of the front one, as turning a page does.</summary>
    public void Replace(Screen screen)
    {
        if (Front is { } old)
        {
            _open.Remove(old);
            old.Play(Motion.FadeOut, then: () => Children.Remove(old));
        }
        _open.Add(screen);
        Children.Add(screen);
        screen.OnOpened();
        Dim();
    }

    private void Dim()
    {
        // A dialog darkens what is behind it by itself.
        var dim = _open.FindLast(screen => !screen.IsDialog) is { Dims: true };
        if (dim == _dimmed)
            return;
        _dimmed = dim;
        _scrim.Play(dim ? Motion.FadeIn : Motion.FadeOut);
    }

    public void Close(Screen screen)
    {
        if (!_open.Remove(screen))
            return;
        // Only the picture waits. The input is with the next screen, or the game, from now on.
        screen.Play(Motion.FadeOut, delay: screen.Lingers ? 0.05f : 0f, then: () => Children.Remove(screen));
        Dim();
        if (screen.IsDialog || Front is not { } next)
            return;
        next.Visible = true;
        next.Play(Motion.FadeIn);
    }
}

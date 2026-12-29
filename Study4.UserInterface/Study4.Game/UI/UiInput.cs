using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>The inputs that mean the same in every menu.</summary>
public enum MenuInput : byte { None, Submit, Cancel }

/// <summary>
/// What the player did this frame, in the UI's terms. The game fills it from its own input, so the UI
/// knows no devices or bindings.
/// </summary>
public struct UiInput
{
    /// <summary>In pixels.</summary>
    public Vector2 Pointer;
    public bool PointerHeld;
    /// <summary>In notches, up positive.</summary>
    public float Wheel;
    /// <summary>The direction held on keys, a d-pad or a stick, Y up.</summary>
    public Vector2 Navigate;
    public bool SubmitPressed, SubmitHeld, CancelPressed, PreviousTabPressed, NextTabPressed;
    /// <summary>
    /// Shortcuts pressed, a bit for each of up to 64 numbers of the game's own. One presses the control that
    /// has it (<see cref="Element.Shortcut"/>), so inputs can share a key as long as no screen has both.
    /// </summary>
    public ulong Shortcuts;
    /// <summary>The player is on mouse and keyboard, so the pointer shows and chooses.</summary>
    public bool HasPointer;
}

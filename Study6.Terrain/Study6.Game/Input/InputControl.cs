using Microsoft.Xna.Framework.Input;

namespace Study6.Game.Input;

/// <summary>Where a control's value comes from.</summary>
public enum InputSource : byte
{
    None,
    /// <summary>A keyboard key; <see cref="InputControl.Code"/> is a <see cref="Keys"/> value.</summary>
    Key,
    /// <summary>A mouse button; the code is a <see cref="MouseButton"/>.</summary>
    MouseButton,
    /// <summary>The mouse's movement since the last frame, in pixels: a displacement, not a rate.</summary>
    MouseDelta,
}

public enum MouseButton : byte { Left, Right, Middle, X1, X2 }

/// <summary>
/// One physical control: a key, a mouse button or the mouse's movement. Bindings name controls,
/// and the game never reads devices itself (cf. Unity Input System control paths, Unreal Enhanced Input's
/// FKey).
/// </summary>
public readonly record struct InputControl(InputSource Source, int Code)
{
    public static InputControl Key(Keys key) => new(InputSource.Key, (int)key);
    public static InputControl Mouse(MouseButton button) => new(InputSource.MouseButton, (int)button);
    public static InputControl MouseMovement => new(InputSource.MouseDelta, 0);
}

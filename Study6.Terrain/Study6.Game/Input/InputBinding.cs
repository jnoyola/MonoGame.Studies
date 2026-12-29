using Microsoft.Xna.Framework;

namespace Study6.Game.Input;

/// <summary>What an action's value is.</summary>
public enum InputActionKind : byte
{
    /// <summary>Held or not: 1 or 0 in X.</summary>
    Button,
    /// <summary>Two axes: four keys or the mouse's movement.</summary>
    Vector2,
}

/// <summary>How a binding turns its controls into an action value.</summary>
public enum InputBindingKind : byte
{
    /// <summary>One control: a key or a mouse button (a button action), or the mouse's movement (a vector).</summary>
    Control,
    /// <summary>Four controls as the directions of a vector, as WASD (Unity's 2D Vector composite).</summary>
    Composite,
}

/// <summary>
/// One binding of an action to controls, with a scale for sensitivity and inverted axes. Several
/// bindings can drive one action (a key and a mouse button); the strongest wins (cf. Unity Input System
/// bindings and processors, Unreal Enhanced Input mappings and modifiers).
/// </summary>
public struct InputBinding
{
    public int Action;
    public InputBindingKind Kind;

    /// <summary>The control, for <see cref="InputBindingKind.Control"/>.</summary>
    public InputControl Control;

    /// <summary>The four directions, for <see cref="InputBindingKind.Composite"/>.</summary>
    public InputControl Up, Down, Left, Right;

    /// <summary>Multiplies the value: sensitivity (degrees per pixel) or 1.</summary>
    public Vector2 Scale;

    public static InputBinding Button(int action, InputControl control) => new()
    {
        Action = action,
        Kind = InputBindingKind.Control,
        Control = control,
        Scale = Vector2.One,
    };

    public static InputBinding MouseDelta(int action, Vector2 scale) => new()
    {
        Action = action,
        Kind = InputBindingKind.Control,
        Control = InputControl.MouseMovement,
        Scale = scale,
    };

    public static InputBinding Keys(int action, InputControl up, InputControl down, InputControl left, InputControl right) => new()
    {
        Action = action,
        Kind = InputBindingKind.Composite,
        Up = up,
        Down = down,
        Left = left,
        Right = right,
        Scale = Vector2.One,
    };
}

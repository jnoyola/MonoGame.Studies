using Microsoft.Xna.Framework;

namespace Study3.Game.Input;

/// <summary>What an action's value is.</summary>
public enum InputActionKind : byte
{
    /// <summary>Held or not, with an analog value 0..1 in X (a trigger's pull).</summary>
    Button,
    /// <summary>Two axes: a stick, four keys or the mouse's movement.</summary>
    Vector2,
}

/// <summary>How a binding turns its controls into an action value.</summary>
public enum InputBindingKind : byte
{
    /// <summary>One control: a key, a button or a trigger (a button action), or a stick or the mouse (a vector).</summary>
    Control,
    /// <summary>Four controls as the directions of a vector, as WASD (Unity's 2D Vector composite).</summary>
    Composite,
}

/// <summary>Which part of a composite binding a control is, for rebinding one direction.</summary>
public enum CompositePart : byte { Up, Down, Left, Right }

/// <summary>
/// One binding of an action to controls, with its processing: dead zones and a response curve for
/// sticks and triggers, a scale for sensitivity, and inverted axes. Several bindings can drive one action
/// (keyboard and gamepad); the strongest wins (cf. Unity Input System bindings and processors, Unreal
/// Enhanced Input mappings and modifiers).
/// </summary>
public struct InputBinding
{
    public int Action;
    public InputBindingKind Kind;

    /// <summary>The control, for <see cref="InputBindingKind.Control"/>.</summary>
    public InputControl Control;

    /// <summary>The four directions, for <see cref="InputBindingKind.Composite"/>.</summary>
    public InputControl Up, Down, Left, Right;

    /// <summary>
    /// For sticks and triggers: deflection below the inner dead zone reads 0, above the outer reads 1,
    /// and in between is remapped to 0..1, radially for sticks so diagonals keep their direction (Unity's
    /// StickDeadzone defaults 0.125 and 0.925).
    /// </summary>
    public float InnerDeadZone, OuterDeadZone;

    /// <summary>
    /// Response curve: the remapped magnitude raised to this power. 1 is linear; above 1 gives fine aim
    /// near the centre and full speed at the edge, as shooters do for look (Apex Legends' and Halo's
    /// response curves).
    /// </summary>
    public float Exponent;

    /// <summary>Multiplies the value: sensitivity (degrees per pixel, degrees per second) or 1.</summary>
    public Vector2 Scale;

    public static InputBinding Button(int action, InputControl control) => new()
    {
        Action = action,
        Kind = InputBindingKind.Control,
        Control = control,
        InnerDeadZone = 0.2f,   // triggers read as a press past a fifth of their pull
        OuterDeadZone = 0.95f,
        Exponent = 1f,
        Scale = Vector2.One,
    };

    public static InputBinding Stick(int action, PadStick stick, float inner, float outer, float exponent, Vector2 scale) => new()
    {
        Action = action,
        Kind = InputBindingKind.Control,
        Control = InputControl.Stick(stick),
        InnerDeadZone = inner,
        OuterDeadZone = outer,
        Exponent = exponent,
        Scale = scale,
    };

    public static InputBinding MouseDelta(int action, Vector2 scale) => new()
    {
        Action = action,
        Kind = InputBindingKind.Control,
        Control = InputControl.MouseMovement,
        Exponent = 1f,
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
        Exponent = 1f,
        Scale = Vector2.One,
    };

    /// <summary>The binding's device: one binding never mixes devices.</summary>
    public readonly InputDevice Device => Kind == InputBindingKind.Composite ? Up.Device : Control.Device;

    public readonly InputControl Part(CompositePart part) => part switch
    {
        CompositePart.Up => Up,
        CompositePart.Down => Down,
        CompositePart.Left => Left,
        _ => Right,
    };

    public void SetPart(CompositePart part, InputControl control)
    {
        switch (part)
        {
            case CompositePart.Up: Up = control; break;
            case CompositePart.Down: Down = control; break;
            case CompositePart.Left: Left = control; break;
            default: Right = control; break;
        }
    }
}

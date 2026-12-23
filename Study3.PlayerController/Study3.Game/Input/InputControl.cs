using Microsoft.Xna.Framework.Input;

namespace Study3.Game.Input;

/// <summary>Where a control's value comes from.</summary>
public enum InputSource : byte
{
    None,
    /// <summary>A keyboard key; <see cref="InputControl.Code"/> is a <see cref="Keys"/> value.</summary>
    Key,
    /// <summary>A mouse button; the code is a <see cref="MouseButton"/>.</summary>
    MouseButton,
    /// <summary>A gamepad button; the code is a <see cref="Buttons"/> flag.</summary>
    PadButton,
    /// <summary>A gamepad trigger read as a button or an axis; the code is a <see cref="PadTrigger"/>.</summary>
    PadTrigger,
    /// <summary>A gamepad stick, two axes at once; the code is a <see cref="PadStick"/>.</summary>
    PadStick,
    /// <summary>The mouse's movement since the last frame, in pixels: a displacement, not a rate.</summary>
    MouseDelta,
}

public enum MouseButton : byte { Left, Right, Middle, X1, X2 }

public enum PadTrigger : byte { Left, Right }

public enum PadStick : byte { Left, Right }

/// <summary>The devices a player switches between; prompts follow the one used last.</summary>
public enum InputDevice : byte { KeyboardMouse, Gamepad }

/// <summary>
/// One physical control: a key, a button, a trigger, a stick or the mouse's movement. Bindings name
/// controls, and the game never reads devices itself (cf. Unity Input System control paths, Unreal
/// Enhanced Input's FKey).
/// </summary>
public readonly record struct InputControl(InputSource Source, int Code)
{
    public static readonly InputControl None = default;

    public static InputControl Key(Keys key) => new(InputSource.Key, (int)key);
    public static InputControl Mouse(MouseButton button) => new(InputSource.MouseButton, (int)button);
    public static InputControl Pad(Buttons button) => new(InputSource.PadButton, (int)button);
    public static InputControl Trigger(PadTrigger trigger) => new(InputSource.PadTrigger, (int)trigger);
    public static InputControl Stick(PadStick stick) => new(InputSource.PadStick, (int)stick);
    public static InputControl MouseMovement => new(InputSource.MouseDelta, 0);

    public bool IsNone => Source == InputSource.None;

    public InputDevice Device => Source is InputSource.PadButton or InputSource.PadTrigger or InputSource.PadStick
        ? InputDevice.Gamepad
        : InputDevice.KeyboardMouse;
}

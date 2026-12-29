using Microsoft.Xna.Framework.Input;

namespace Study4.Game.Input;

/// <summary>
/// Short display names of controls for prompts and menus, built once so drawing them allocates nothing.
/// Gamepad buttons use the Xbox layout's names.
/// </summary>
public static class ControlNames
{
    private static readonly string[] KeyNames = BuildKeyNames();
    private static readonly Dictionary<Buttons, string> PadNames = new()
    {
        [Buttons.A] = "A", [Buttons.B] = "B", [Buttons.X] = "X", [Buttons.Y] = "Y",
        [Buttons.LeftShoulder] = "LB", [Buttons.RightShoulder] = "RB",
        [Buttons.LeftStick] = "LS click", [Buttons.RightStick] = "RS click",
        [Buttons.Start] = "Menu", [Buttons.Back] = "View",
        [Buttons.DPadUp] = "D-pad up", [Buttons.DPadDown] = "D-pad down",
        [Buttons.DPadLeft] = "D-pad left", [Buttons.DPadRight] = "D-pad right",
    };
    private static readonly string[] MouseNames = ["Left click", "Right click", "Middle click", "Mouse 4", "Mouse 5"];

    public static string Name(InputControl control) => control.Source switch
    {
        InputSource.Key => (uint)control.Code < KeyNames.Length ? KeyNames[control.Code] : "?",
        InputSource.MouseButton => MouseNames[control.Code],
        InputSource.PadButton => PadNames.TryGetValue((Buttons)control.Code, out var name) ? name : "?",
        InputSource.PadTrigger => (PadTrigger)control.Code == PadTrigger.Left ? "LT" : "RT",
        InputSource.PadStick => (PadStick)control.Code == PadStick.Left ? "Left stick" : "Right stick",
        InputSource.MouseDelta => "Mouse",
        _ => "-",
    };

    /// <summary>A binding's controls: one name, or four for keys such as "W A S D".</summary>
    public static string Name(in InputBinding binding) => binding.Kind == InputBindingKind.Composite
        ? $"{Name(binding.Up)} {Name(binding.Left)} {Name(binding.Down)} {Name(binding.Right)}"
        : Name(binding.Control);

    private static string[] BuildKeyNames()
    {
        var names = new string[256];
        for (int i = 0; i < names.Length; ++i)
        {
            var key = (Keys)i;
            names[i] = key switch
            {
                >= Keys.D0 and <= Keys.D9 => ((char)('0' + (i - (int)Keys.D0))).ToString(),
                Keys.LeftShift => "Left Shift",
                Keys.RightShift => "Right Shift",
                Keys.LeftControl => "Left Ctrl",
                Keys.RightControl => "Right Ctrl",
                Keys.LeftAlt => "Left Alt",
                Keys.RightAlt => "Right Alt",
                Keys.Escape => "Esc",
                Keys.Back => "Backspace",
                Keys.OemTilde => "`",
                Keys.OemPlus => "+",
                Keys.OemMinus => "−",
                _ => key.ToString(),
            };
        }
        return names;
    }
}

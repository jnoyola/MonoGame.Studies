using Microsoft.Xna.Framework.Input;

namespace Study6.Game.Input;

/// <summary>
/// Short display names of controls for prompts and menus, built once so drawing them allocates nothing.
/// </summary>
public static class ControlNames
{
    private static readonly string[] KeyNames = BuildKeyNames();
    private static readonly string[] MouseNames = ["Left click", "Right click", "Middle click", "Mouse 4", "Mouse 5"];

    public static string Name(InputControl control) => control.Source switch
    {
        InputSource.Key => (uint)control.Code < KeyNames.Length ? KeyNames[control.Code] : "?",
        InputSource.MouseButton => MouseNames[control.Code],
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
                Keys.OemOpenBrackets => "[",
                Keys.OemCloseBrackets => "]",
                _ => key.ToString(),
            };
        }
        return names;
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study4.Game.Input;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The control an action is on, for the device in use, with what it does beside it. It changes the moment
/// the player picks up the other device, or rebinds the action.
/// </summary>
public sealed class KeyPrompt : Row
{
    private readonly Element _cap;
    private readonly Label _key;
    private Buttons _button;

    public KeyPrompt(InputStore controls, int action, string? does = null)
    {
        Gap = 10f;
        _key = new Label("", t => t.Small with { Face = "Bold", Size = 17f }) { AlignText = 0.5f, Anchor = Anchors.Center, Color = _ => Ink() };
        _cap = new Element { Padding = (8f, 0f), MinSize = new(30f, 30f), Children = { _key } };
        Children.Add(_cap);
        if (does != null)
            Children.Add(new Label(does, t => t.Overlay with { Face = "Medium" }));
        this.Bind(() => (controls.ActiveDevice, controls.BindingVersion), (_, now) =>
        {
            var index = controls.FindBinding(action, now.ActiveDevice);
            Visible = index >= 0;
            if (index < 0)
                return;
            ref readonly var binding = ref controls.Bindings[index];
            _button = binding.Control is { Source: InputSource.PadButton, Code: var code } && (Buttons)code is Buttons.A or Buttons.B or Buttons.X or Buttons.Y
                ? (Buttons)binding.Control.Code : 0;
            _cap.Look = _button == 0 ? t => t.Keycap : t => t.Keycap with { Radius = Corners.Round };
            _key.Text = ControlNames.Name(in binding);
        });
    }

    /// <summary>The face buttons keep their well-known colours.</summary>
    private Color Ink() => _button switch
    {
        Buttons.A => Paint.Rgb(0x8BE07A),
        Buttons.B => Paint.Rgb(0xFF8577),
        Buttons.X => Paint.Rgb(0x7FC0FF),
        Buttons.Y => Paint.Rgb(0xFFD75E),
        _ => Color.White,
    };
}

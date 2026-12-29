using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study4.Game.Input;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The control an action is on, for the device in use, with what it does beside it. It changes the moment
/// the player picks up the other device, or rebinds the action. One to be held is bigger, and fills round like a clock.
/// </summary>
public sealed class KeyPrompt : Row
{
    private readonly Cap _cap;
    private readonly Label _key;
    private Buttons _button;

    public KeyPrompt(InputStore controls, int action, string? does = null, Func<float>? held = null)
    {
        Gap = 10f;
        _key = new Label { AlignText = 0.5f, Anchor = Anchors.Center };
        _key.Type = held == null ? t => t.Small with { Face = "Bold", Size = 17f } : t => t.Overlay with { Face = "Bold", Size = 24f, OutlineWidth = 2f };
        _cap = new Cap { Padding = (8f, 0f), MinSize = new(held == null ? 30f : 48f), Children = { _key } };
        if (held != null)
            _cap.Bind(held, (cap, part) => cap.Part = part);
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
            _cap.IsRound = _button != 0;
            _cap.Look = _button == 0 ? t => t.Keycap : t => t.Keycap with { Radius = Corners.Round };
            _key.Color = _ => Ink();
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

    /// <summary>The key itself. As it is held, the accent spreads clockwise from the top behind its name.</summary>
    private sealed class Cap : Element
    {
        public bool IsRound;
        public float Part { get; set => Repaint(ref field, value); }

        protected override void OnPaint(UiBatch batch, RectF rect)
        {
            if (Part <= 0f)
                return;
            var cap = Ui!.Theme.Keycap.Paint;
            if (IsRound)
                cap.Radius = Corners.Round;
            var wound = cap;
            wound.Fill = Ui.Theme.SceneAccent;
            batch.Box(rect, in wound);
            // A sweep ends at the top, so it is the part still to go that is drawn with one.
            if (Part < 1f)
                batch.Box(rect, in cap, 1f - Part);
        }
    }
}

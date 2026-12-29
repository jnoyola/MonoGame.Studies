using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.Input;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// An ability on the bar: its icon under a sweep that uncovers it as it recharges, the seconds left, and
/// its key. A widget of the game's own: it draws what no stock widget does by overriding
/// <see cref="OnPaint"/>, and works in any layout.
/// </summary>
public sealed class AbilitySlot : Element
{
    private readonly Ability _ability;
    private readonly Label _seconds;
    private AtlasGlyph _icon;
    private float _sweep;
    private bool _affordable = true;

    public AbilitySlot(Encounter game, Ability ability, InputStore controls, int action)
    {
        _ability = ability;
        Look = t => t.Slot;
        (Width, Height) = (82f, 82f);
        _seconds = new Label("", t => t.Strong with { Size = 32f, Tabular = true, Outline = Color.Black.Alpha(0.8f), OutlineWidth = 2f })
        {
            Width = 82f, AlignText = 0.5f, Anchor = Anchors.Center, Visible = false,
        };
        Children.Add(_seconds);
        Children.Add(new KeyPrompt(controls, action) { Anchor = Anchors.Bottom, Offset = new(0f, 17f) });

        this.Bind(() => ability.Remaining, (_, left) => Repaint(ref _sweep, left / ability.Cooldown));
        this.Bind(() => (int)MathF.Ceiling(ability.Remaining), (_, seconds) =>
        {
            _seconds.Visible = seconds > 0;
            _seconds.Set(seconds);
        });
        this.Bind(() => game.Mana >= ability.Cost, (_, enough) => Repaint(ref _affordable, enough));
        this.Bind(() => ability.Remaining <= 0f, (_, ready) => { if (ready) this.Play(Motion.Punch); });
    }

    protected override void OnAttached() => _icon = Ui!.Atlas.Icon(_ability.Icon);

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var radius = Ui!.Theme.Slot.Radius;
        var face = new BoxPaint
        {
            Fill = _affordable ? new Fill(Paint.Rgb(_ability.Top), Paint.Rgb(_ability.Bottom)) : new Fill(Paint.Rgb(0x59627A), Paint.Rgb(0x2B3040)),
            Radius = radius, Border = Color.White.Alpha(0.25f), BorderWidth = 1.5f,
        };
        batch.Box(rect.Grow(-3f), in face);
        batch.Icon(in _icon, rect.Grow(-15f), Paint.Rgb(0xFFFBF2, _affordable ? 1f : 0.5f), 2f, Color.Black.Alpha(0.35f));
        if (_sweep > 0f)
        {
            var cover = new BoxPaint { Fill = Paint.Rgb(0x06080F, 0.74f), Radius = radius };
            batch.Box(rect.Grow(-3f), in cover, _sweep);
        }
    }
}

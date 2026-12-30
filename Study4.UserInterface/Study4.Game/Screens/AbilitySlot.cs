using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.Input;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// An ability on the bar: its icon under a sweep that uncovers it as it recharges, the seconds left, and its
/// key. It lights up when used, and shakes its head in red when it can't be. A widget of the game's own: it
/// draws what no stock widget does by overriding <see cref="OnPaint"/>, and works in any layout.
/// </summary>
public sealed class AbilitySlot : Element
{
    private const float UsedTime = 0.4f, RefusedTime = 0.32f;
    private static readonly Motion PressIn = new() { Duration = 0.3f, Curve = Ease.OutBack, Scale = (0.84f, 1f) };

    private readonly AbilityDefinition _spell;
    private readonly Label _seconds;
    private AtlasGlyph _icon;
    private float _sweep;
    private bool _affordable = true;
    private float _used, _refused;      // seconds left of each answer

    public AbilitySlot(Encounter game, Ability ability, InputStore controls, int action)
    {
        _spell = ability.Definition;
        Look = t => t.Slot;
        (Width, Height) = (82f, 82f);
        _seconds = new Label("", t => t.Strong with { Size = 32f, Tabular = true, Outline = Color.Black.Alpha(0.8f), OutlineWidth = 2f })
        {
            Width = 82f, AlignText = 0.5f, Anchor = Anchors.Center, Visible = false,
        };
        Children.Add(_seconds);
        Children.Add(new KeyPrompt(controls, action) { Anchor = Anchors.Bottom, Offset = new(0f, 17f) });

        this.Bind(() => ability.Remaining, (_, left) => Repaint(ref _sweep, left / ability.Definition.Cooldown));
        this.Bind(() => (int)MathF.Ceiling(ability.Remaining), (_, seconds) =>
        {
            _seconds.Visible = seconds > 0;
            _seconds.Set(seconds);
        });
        this.Bind(() => game.Mana >= ability.Definition.Cost, (_, enough) => Repaint(ref _affordable, enough));
        this.Bind(() => ability.Casts, (_, casts) =>
        {
            if (casts == 0)
                return;
            (_used, _refused) = (UsedTime, 0f);
            this.Play(PressIn);
            Wake();
        });
        this.Bind(() => ability.Refusals, (_, refusals) =>
        {
            if (refusals == 0)
                return;
            _refused = RefusedTime;
            Wake();
        });
        this.Bind(() => ability.Remaining <= 0f, (_, ready) => { if (ready) this.Play(Motion.Punch); });
    }

    protected internal override bool Step(float dt)
    {
        var states = base.Step(dt);
        _used = MathF.Max(0f, _used - dt);
        var refused = _refused > 0f;
        _refused = MathF.Max(0f, _refused - dt);
        if (refused)
        {
            // Side to side, less and less.
            var left = _refused / RefusedTime;
            Translate = Ui!.ReduceMotion ? Vector2.Zero : Ui.WholePixels(new(MathF.Sin((1f - left) * MathF.Tau * 2.5f) * 7f * left, 0f));
        }
        return states || _used > 0f || _refused > 0f;
    }

    protected override void OnAttached() => _icon = Ui!.Atlas.Icon(_spell.Icon);

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var radius = Ui!.Theme.Slot.Radius;
        if (_used > 0f)
        {
            // A glow in its own colour, and a ring that spreads from it.
            var left = _used / UsedTime;
            var spread = Ui.ReduceMotion ? 6f : 4f + 18f * Ease.OutCubic(1f - left);
            var ring = new BoxPaint
            {
                Radius = radius.TopLeft + spread, Border = Paint.Rgb(_spell.Top).Alpha(left), BorderWidth = 1f + 4f * left,
                Shadow = new Shadow(Paint.Rgb(_spell.Top).Alpha(0.8f * left), 26f),
            };
            batch.Box(rect.Grow(spread), in ring);
        }
        var face = new BoxPaint
        {
            Fill = _affordable ? new Fill(Paint.Rgb(_spell.Top), Paint.Rgb(_spell.Bottom)) : new Fill(Paint.Rgb(0x59627A), Paint.Rgb(0x2B3040)),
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

    protected override void OnPaintOver(UiBatch batch, RectF rect)
    {
        if (_used <= 0f && _refused <= 0f)
            return;
        var radius = Ui!.Theme.Slot.Radius;
        var flash = MathF.Pow(_used / UsedTime, 2f);
        var no = _refused / RefusedTime;
        var harm = Ui.Theme.Harm;
        var own = Paint.Rgb(_spell.Top);
        var over = _refused > 0f
            ? new BoxPaint { Fill = harm.Alpha(0.3f * no), Border = harm.Alpha(MathF.Min(1f, no * 2f)), BorderWidth = 4f, Radius = radius }
            : new BoxPaint { Fill = new Fill(Paint.Mix(own, Color.White, 0.65f).Alpha(flash), own.Alpha(flash)), Radius = radius };
        batch.Box(rect.Grow(-3f), in over);
    }
}

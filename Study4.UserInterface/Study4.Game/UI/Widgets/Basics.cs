using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;

namespace Study4.Game.UI;

/// <summary>An icon from the atlas, square, in the colour of the text around it unless it has its own.</summary>
public sealed class Icon : Element
{
    private AtlasGlyph _glyph;

    public string? Name { get; set { field = value; Find(); InvalidatePaint(); } }
    public Func<Theme, Fill>? Color { get; set { field = value; InvalidatePaint(); } }
    /// <summary>A dark line round the icon, so it stands out from a bright background.</summary>
    public float Outline { get; set => Repaint(ref field, value); }
    /// <summary>Clockwise, in radians.</summary>
    public float Turn { get; set => Repaint(ref field, value); }

    public Icon() { }
    public Icon(string? name, float size) => (Name, Width, Height) = (name, size, size);

    protected override void OnAttached() => Find();

    private void Find()
    {
        if (Ui != null && Name != null)
            _glyph = Ui.Atlas.Icon(Name);
    }

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        if (Name == null)
            return;
        var side = MathF.Min(rect.Width, rect.Height);
        var square = new RectF(rect.Centre.X - side * 0.5f, rect.Centre.Y - side * 0.5f, side, side);
        batch.Icon(in _glyph, square, Color?.Invoke(Ui!.Theme) ?? batch.State.Ink, Outline, Microsoft.Xna.Framework.Color.Black.Alpha(0.75f), Turn);
    }
}

/// <summary>A texture: a portrait, a map, a render target.</summary>
public sealed class Image : Element
{
    public Texture2D? Texture { get; set { field = value; InvalidatePaint(); } }
    public float Radius { get; set => Repaint(ref field, value); }

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        if (Texture != null)
            batch.Image(Texture, rect, Radius);
    }
}

/// <summary>
/// A bar filled to a value: health, mana, progress. What it loses stays lit for a moment and then drains,
/// so a hit reads as an amount.
/// </summary>
public class Bar : Element
{
    private const float DrainDelay = 0.35f, DrainSpeed = 0.9f, FillSpeed = 1.6f;

    private float _value = 1f;
    private float _shown = 1f, _lost = 1f, _wait;

    public Func<Theme, Fill> Color { get; set { field = value; InvalidatePaint(); } } = t => t.Health;
    /// <summary>How full, 0 to 1.</summary>
    public float Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0f, 1f);
            if (_value == value)
                return;
            if (value < _value)
            {
                _shown = MathF.Min(_shown, value);   // a loss shows at once
                _wait = DrainDelay;
            }
            _value = value;
            if (Ui == null)
                _shown = _lost = value;
            Wake();
        }
    }

    public Bar() => Look = t => t.Bar.Track;

    /// <summary>Shows a value with no animation, such as when the bar turns to another character.</summary>
    public void Jump(float value)
    {
        _value = _shown = _lost = Math.Clamp(value, 0f, 1f);
        InvalidatePaint();
    }

    protected internal override bool Step(float dt)
    {
        var states = base.Step(dt);
        _shown = MathF.Min(_value, _shown + FillSpeed * dt);
        _wait -= dt;
        _lost = _wait > 0f ? _lost : MathF.Max(_shown, _lost - DrainSpeed * dt);
        if (_lost < _shown)
            _lost = _shown;
        return states || _shown < _value || _lost > _shown;
    }

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        var theme = Ui!.Theme;
        var style = theme.Bar;
        var inner = rect.Grow(-style.Inset);
        var paint = new BoxPaint { Radius = style.Radius, Corner = style.Corner, Finish = style.Finish };
        // Never narrower than it is tall, so round ends stay round.
        var least = style.Corner == CornerShape.Round ? MathF.Min(inner.Height, style.Radius.TopLeft * 2f) : 0f;
        if (_lost > _shown)
        {
            paint.Fill = theme.Lost;
            batch.Box(inner with { Width = MathF.Max(least, inner.Width * _lost) }, in paint);
        }
        if (_shown > 0f)
        {
            paint.Fill = Color(theme);
            batch.Box(inner with { Width = MathF.Max(least, inner.Width * _shown) }, in paint);
        }
        if (style.Segment > 0f)
        {
            // Gaps cut across the bar, so its length can be counted.
            var gap = new BoxPaint { Fill = style.Track.Fill.Top };
            for (var x = inner.X + style.Segment; x < inner.Right - 3f; x += style.Segment)
                batch.Box(new RectF(x, inner.Y, 2f, inner.Height), in gap);
        }
    }
}

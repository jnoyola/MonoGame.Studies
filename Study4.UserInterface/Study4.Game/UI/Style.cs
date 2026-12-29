using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// The look of an element's box, and how it changes while the element is focused, pressed, selected or
/// disabled. The changes blend in and out on their own (USS pseudo-classes and transitions in Unity's UI
/// Toolkit, Unreal's button styles).
/// </summary>
public sealed record Style
{
    public Fill Fill { get; init; }
    public Color Border { get; init; }
    public float BorderWidth { get; init; }
    public Corners Radius { get; init; }
    public CornerShape Corner { get; init; }
    /// <summary>What it seems to be made of.</summary>
    public Finish Finish { get; init; }
    /// <summary>A thin second line this far inside the box.</summary>
    public float InnerLine { get; init; }
    public Ornament Ornament { get; init; }
    public Shadow Shadow { get; init; }
    public bool Glass { get; init; }
    /// <summary>The colour of the text and icons inside, unless they set their own.</summary>
    public Color? Ink { get; init; }

    public StyleChange? Selected { get; init; }
    public StyleChange? Focused { get; init; }
    public StyleChange? Pressed { get; init; }
    public StyleChange? Disabled { get; init; }

    public BoxPaint Paint => new() { Fill = Fill, Border = Border, BorderWidth = BorderWidth, Radius = Radius, Shadow = Shadow, Glass = Glass,
        Corner = Corner, Finish = Finish, InnerLine = InnerLine, Ornament = Ornament };
}

/// <summary>What a state changes; the rest stays as it is.</summary>
public sealed record StyleChange
{
    public Fill? Fill { get; init; }
    public Color? Border { get; init; }
    public float? BorderWidth { get; init; }
    public Shadow? Shadow { get; init; }
    public Color? Ink { get; init; }
    public float Scale { get; init; } = 1f;
    public float Opacity { get; init; } = 1f;

    /// <summary>Applies the change in part: <paramref name="amount"/> goes from 0 to 1 as the state sets in.</summary>
    internal void Apply(float amount, ref BoxPaint paint, ref Color ink, ref float scale, ref float opacity)
    {
        if (amount <= 0f)
            return;
        var target = paint;
        target.Fill = Fill ?? paint.Fill;
        target.Border = Border ?? paint.Border;
        target.BorderWidth = BorderWidth ?? paint.BorderWidth;
        target.Shadow = Shadow ?? paint.Shadow;
        paint = BoxPaint.Lerp(in paint, in target, amount);
        ink = UI.Paint.Mix(ink, Ink ?? ink, amount);
        scale *= MathHelper.Lerp(1f, Scale, amount);
        opacity *= MathHelper.Lerp(1f, Opacity, amount);
    }
}

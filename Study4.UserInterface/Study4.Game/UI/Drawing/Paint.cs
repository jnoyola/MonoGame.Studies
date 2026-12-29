using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>A fill, one colour or a gradient from top to bottom.</summary>
public readonly record struct Fill(Color Top, Color Bottom)
{
    public static readonly Fill None = Color.Transparent;
    public bool IsVisible => Top.A > 0 || Bottom.A > 0;

    public static implicit operator Fill(Color color) => new(color, color);

    public static Fill Lerp(Fill a, Fill b, float t) => new(Paint.Mix(a.Top, b.Top, t), Paint.Mix(a.Bottom, b.Bottom, t));
}

/// <summary>
/// A soft copy of a box behind it: dark and lower for a shadow, coloured and centred for a glow (CSS
/// box-shadow, Figma's drop shadow).
/// </summary>
public readonly record struct Shadow(Color Color, float Blur, float OffsetY = 0f, float Spread = 0f)
{
    public static Shadow Lerp(Shadow a, Shadow b, float t) => new(Paint.Mix(a.Color, b.Color, t),
        MathHelper.Lerp(a.Blur, b.Blur, t), MathHelper.Lerp(a.OffsetY, b.OffsetY, t), MathHelper.Lerp(a.Spread, b.Spread, t));
}

public enum CornerShape : byte { Round, Cut, Scooped }

/// <summary>
/// What a box seems to be made of: a greyscale tile over its colours, wear at its edge, and light on its
/// border. All of it is the pixel shader's work on the same quad, so it costs no draw call. Lengths are in UI units.
/// </summary>
/// <param name="Material">A picture in Assets/Materials, by its file's name.</param>
/// <param name="Strength">How far the tile lightens and darkens the colours, 0 to 1.</param>
/// <param name="Tile">The side of one repeat.</param>
public readonly record struct Finish(string Material, float Strength, float Tile = 320f)
{
    /// <summary>How far the edge is worn away, at most: torn paper, a dry brush.</summary>
    public float Ragged { get; init; }
    /// <summary>How dark it gets towards the edge, 0 to 1.</summary>
    public float Burn { get; init; }
    /// <summary>Light and shadow on the border, 0 to 1, as if it stood up from the box.</summary>
    public float Bevel { get; init; }
    /// <summary>The tile drifts, like smoke.</summary>
    public bool Flows { get; init; }
}

/// <summary>An icon in each corner of a box, turned to fit it. The file is drawn for the top left one.</summary>
public readonly record struct Ornament(string Icon, float Size, Fill Fill, float Inset = 0f);

/// <summary>How a box is drawn: everything but where.</summary>
public struct BoxPaint
{
    public Fill Fill;
    public Color Border;
    public float BorderWidth;
    public Corners Radius;
    public CornerShape Corner;
    public Finish Finish;
    /// <summary>A thin second line this far inside the box; 0 for none.</summary>
    public float InnerLine;
    public Ornament Ornament;
    public Shadow Shadow;
    /// <summary>Blurs the scene behind the box, with the fill as its tint.</summary>
    public bool Glass;

    public static BoxPaint Lerp(in BoxPaint a, in BoxPaint b, float t) => new()
    {
        Fill = Fill.Lerp(a.Fill, b.Fill, t),
        Border = Paint.Mix(a.Border, b.Border, t),
        BorderWidth = MathHelper.Lerp(a.BorderWidth, b.BorderWidth, t),
        Radius = t < 0.5f ? a.Radius : b.Radius,
        Shadow = Shadow.Lerp(a.Shadow, b.Shadow, t),
        Glass = a.Glass || b.Glass,
        // A state changes a box's colours, not what it is made of.
        Corner = a.Corner,
        Finish = a.Finish,
        InnerLine = a.InnerLine,
        Ornament = a.Ornament,
    };
}

/// <summary>How text is set: its face, its size and what is drawn around each letter. Sizes are in UI units.</summary>
public readonly record struct TextStyle(string Face, float Size)
{
    /// <summary>Extra space after each letter, in ems.</summary>
    public float Spacing { get; init; }
    /// <summary>The distance between baselines, in ems.</summary>
    public float LineHeight { get; init; } = 1.3f;
    /// <summary>Every digit as wide as the others, so a counting number doesn't jitter.</summary>
    public bool Tabular { get; init; }
    public Color Outline { get; init; }
    public float OutlineWidth { get; init; }
    /// <summary>A soft copy under the letters, so text over the scene stays readable.</summary>
    public Color Shadow { get; init; }
}

public static class Paint
{
    /// <summary>A colour from 0xRRGGBB, with an opacity. Never premultiplied: the shader does that last.</summary>
    public static Color Rgb(uint rgb, float alpha = 1f) =>
        new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)MathF.Round(alpha * 255f));

    public static Color Alpha(this Color color, float alpha) =>
        new(color.R, color.G, color.B, (byte)MathF.Round(Math.Clamp(alpha, 0f, 1f) * color.A));

    /// <summary>
    /// Blends two colours; one that is fully transparent takes the other's hue, so fades don't pass through
    /// black.
    /// </summary>
    public static Color Mix(Color a, Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        if (a.A == 0) a = new Color(b.R, b.G, b.B, (byte)0);
        else if (b.A == 0) b = new Color(a.R, a.G, a.B, (byte)0);
        return new Color(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));
    }
}

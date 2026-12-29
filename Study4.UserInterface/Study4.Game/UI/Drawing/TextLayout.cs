using Study4.ContentFramework.Models;

namespace Study4.Game.UI;

/// <summary>One line of laid-out text: its characters and its width in ems.</summary>
public struct TextLine
{
    public int Start, Length;
    public float Width;
}

/// <summary>Measures text and breaks it into lines, in ems, so one layout serves every size.</summary>
public static class TextLayout
{
    /// <summary>The width of a line in ems, kerning and spacing included.</summary>
    public static float Measure(FontFace face, ReadOnlySpan<char> text, in TextStyle style)
    {
        var width = 0f;
        var previous = -1;
        for (int i = 0; i < text.Length; ++i)
        {
            var glyph = face.GlyphOf(text[i]);
            width += Before(face, previous, glyph, in style) + Advance(face, text[i], glyph, in style);
            previous = glyph;
        }
        return width;
    }

    /// <summary>The space between two letters, in ems.</summary>
    public static float Before(FontFace face, int previous, int glyph, in TextStyle style) =>
        previous < 0 ? 0f : style.Spacing + (style.Tabular ? 0f : face.Kern(previous, glyph));

    /// <summary>How far a letter moves the pen, in ems: every digit the same in tabular text.</summary>
    public static float Advance(FontFace face, char c, int glyph, in TextStyle style) =>
        style.Tabular && char.IsAsciiDigit(c) ? face.Glyphs[face.GlyphOf('0')].Advance : face.Glyphs[glyph].Advance;

    /// <summary>
    /// Breaks text at spaces so no line is wider than <paramref name="maxWidth"/> ems, and at line feeds.
    /// A word wider than that keeps a line of its own. Returns the number of lines, at most what
    /// <paramref name="lines"/> holds.
    /// </summary>
    public static int Wrap(FontFace face, ReadOnlySpan<char> text, in TextStyle style, float maxWidth, Span<TextLine> lines)
    {
        var count = 0;
        var start = 0;
        while (start <= text.Length && count < lines.Length)
        {
            var width = 0f;
            var previous = -1;
            var breakAt = -1;           // the last space that fits
            var breakWidth = 0f;
            var i = start;
            for (; i < text.Length && text[i] != '\n'; ++i)
            {
                if (text[i] == ' ')
                {
                    breakAt = i;
                    breakWidth = width;
                }
                var glyph = face.GlyphOf(text[i]);
                var next = width + Before(face, previous, glyph, in style) + Advance(face, text[i], glyph, in style);
                if (next > maxWidth && breakAt >= 0 && text[i] != ' ')
                    break;
                width = next;
                previous = glyph;
            }
            var ended = i >= text.Length || text[i] == '\n';
            var end = ended ? i : breakAt;
            lines[count++] = new TextLine { Start = start, Length = end - start, Width = ended ? width : breakWidth };
            if (ended && i >= text.Length)
                break;
            start = end + 1;
        }
        return count;
    }
}

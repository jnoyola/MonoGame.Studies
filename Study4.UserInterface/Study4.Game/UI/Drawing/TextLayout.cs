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
    public static float Measure(FontFace face, ReadOnlySpan<char> text, float spacing)
    {
        var width = 0f;
        var previous = -1;
        for (int i = 0; i < text.Length; ++i)
        {
            var glyph = face.GlyphOf(text[i]);
            if (previous >= 0)
                width += face.Kern(previous, glyph) + spacing;
            width += face.Glyphs[glyph].Advance;
            previous = glyph;
        }
        return width;
    }

    /// <summary>
    /// Breaks text at spaces so no line is wider than <paramref name="maxWidth"/> ems, and at line feeds.
    /// A word wider than that keeps a line of its own. Returns the number of lines, at most what
    /// <paramref name="lines"/> holds.
    /// </summary>
    public static int Wrap(FontFace face, ReadOnlySpan<char> text, float spacing, float maxWidth, Span<TextLine> lines)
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
                var next = width + face.Glyphs[glyph].Advance + (previous >= 0 ? face.Kern(previous, glyph) + spacing : 0f);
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

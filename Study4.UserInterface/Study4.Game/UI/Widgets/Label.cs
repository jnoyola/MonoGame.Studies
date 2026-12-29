using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;

namespace Study4.Game.UI;

/// <summary>
/// Text, on one line or wrapped. It holds its own characters, so setting numbers makes no garbage, and
/// text that comes out as wide as before is drawn again without a new layout.
/// </summary>
public class Label : Element
{
    private char[] _text = [];
    private int _length;
    private TextLine[] _lines = new TextLine[1];
    private int _lineCount;
    private float _width;           // of the widest line, in ems, before wrapping
    private TextStyle _style;
    private FontFace? _face;

    /// <summary>Picks the text style from the theme.</summary>
    public Func<Theme, TextStyle> Type { get; set { field = value; InvalidateLayout(); } } = t => t.Body;

    /// <summary>The text's own colour; without one it takes the colour of the element it is in.</summary>
    public Func<Theme, Fill>? Color { get; set { field = value; InvalidatePaint(); } }

    /// <summary>Breaks lines at the element's width, which must come from outside: a length, or grow.</summary>
    public bool Wrap { get; set { field = value; InvalidateLayout(); } }

    /// <summary>Where the lines sit across the element, 0 left to 1 right.</summary>
    public float AlignText { get; set => Repaint(ref field, value); }

    public Label() { }
    public Label(string text) => Text = text;
    public Label(string text, Func<Theme, TextStyle> type) => (Text, Type) = (text, type);

    /// <summary>
    /// Holds a width that grows with the player's text size but not with the text, for numbers that change:
    /// what is beside them stays still.
    /// </summary>
    public Label Wide(float width) => this.Bind(() => Ui!.TextScale, (l, scale) => l.Width = width * scale);

    public ReadOnlySpan<char> Characters => _text.AsSpan(0, _length);

    public string Text { get => new(_text, 0, _length); set => Set(value.AsSpan()); }

    public void Set(ReadOnlySpan<char> text)
    {
        if (text.SequenceEqual(Characters))
            return;
        if (_text.Length < text.Length)
            _text = new char[Math.Max(16, text.Length * 2)];
        text.CopyTo(_text);
        _length = text.Length;
        var before = _width;
        if (_face != null && !Wrap)
            MeasureLine();
        // The same width, or one that isn't the text's to decide, leaves everything around it where it is.
        if (_face == null || Wrap || (Width.Kind != SizeKind.Fixed && MathF.Abs(before - _width) > 0.001f))
            InvalidateLayout();
        else
            InvalidatePaint();
    }

    /// <summary>Sets a number, or anything else that formats into characters, without making a string.</summary>
    public void Set<T>(T value, string format = "", string before = "", string after = "") where T : ISpanFormattable
    {
        Span<char> text = stackalloc char[128];
        before.CopyTo(text);
        value.TryFormat(text[before.Length..], out var written, format, System.Globalization.CultureInfo.CurrentCulture);
        after.CopyTo(text[(before.Length + written)..]);
        Set(text[..(before.Length + written + after.Length)]);
    }

    private void MeasureLine()
    {
        _width = TextLayout.Measure(_face!, Characters, in _style);
        _lines[0] = new TextLine { Start = 0, Length = _length, Width = _width };
        _lineCount = 1;
    }

    protected internal override float MeasureContent(int axis)
    {
        if (axis == 0)
        {
            _style = Type(Ui!.Theme);
            _style = _style with { Size = _style.Size * Ui.TextScale };
            _face = Ui.Atlas.Face(_style.Face);
            MeasureLine();
            return _width * _style.Size;
        }
        if (Wrap)
        {
            var width = MathF.Max(1f, Box.Width - Padding.Horizontal) / _style.Size + 0.001f;
            while ((_lineCount = TextLayout.Wrap(_face!, Characters, in _style, width, _lines)) == _lines.Length && _lines.Length < 64)
                Array.Resize(ref _lines, _lines.Length * 2);
        }
        return _lineCount * _style.LineHeight * _style.Size;
    }

    protected override void OnPaint(UiBatch batch, RectF rect)
    {
        if (_length == 0 || _face == null)
            return;
        var fill = Color?.Invoke(Ui!.Theme) ?? batch.State.Ink;
        var inner = rect.Shrink(Padding);
        var lineHeight = _style.LineHeight * _style.Size;
        // Capitals and digits, which most labels are, sit in the middle of their line.
        var baseline = inner.Y + (inner.Height - lineHeight * _lineCount) * 0.5f + (lineHeight + _face.CapHeight * _style.Size) * 0.5f;
        for (int i = 0; i < _lineCount; ++i)
        {
            ref readonly var line = ref _lines[i];
            var text = _text.AsSpan(line.Start, line.Length);
            var width = line.Width * _style.Size;
            if (width > inner.Width + 0.5f && !Wrap)
                PaintShortened(batch, text, inner, baseline, fill);
            else
                batch.Text(_face, text, new Vector2(inner.X + (inner.Width - width) * AlignText, baseline), in _style, fill);
            baseline += lineHeight;
        }
    }

    /// <summary>Draws as much as fits, and an ellipsis.</summary>
    private void PaintShortened(UiBatch batch, ReadOnlySpan<char> text, RectF inner, float baseline, Fill fill)
    {
        Span<char> shortened = stackalloc char[Math.Min(text.Length, 255) + 1];
        for (int length = shortened.Length - 1; length > 0; --length)
        {
            text[..length].CopyTo(shortened);
            shortened[length] = '…';
            if (TextLayout.Measure(_face!, shortened[..(length + 1)], in _style) * _style.Size > inner.Width)
                continue;
            batch.Text(_face!, shortened[..(length + 1)], new Vector2(inner.X, baseline), in _style, fill);
            return;
        }
    }
}

using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace Study4.Content.Fonts;

/// <summary>
/// Reads the filled paths of a simple SVG icon: every path command, without transforms, strokes or other
/// shapes. A path that only draws the background square is skipped, as icon sets often start with one.
/// </summary>
public static class SvgPath
{
    /// <summary>The icon's outline and its view box's side (icons are square).</summary>
    public static (Outline Outline, float Size) Load(string file)
    {
        var svg = XDocument.Load(file).Root!;
        var box = svg.Attribute("viewBox")!.Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        var size = float.Parse(box[2], CultureInfo.InvariantCulture);
        var outline = new Outline();
        foreach (var path in svg.Descendants().Where(e => e.Name.LocalName == "path"))
        {
            var data = path.Attribute("d")!.Value;
            if (data != $"M0 0h{box[2]}v{box[3]}H0z")
                Parse(data, outline);
        }
        return (outline, size);
    }

    private static void Parse(string data, Outline outline)
    {
        var at = 0;
        var command = 'M';
        var lastControl = Vector2.Zero;
        var lastCommand = ' ';
        var start = Vector2.Zero;
        var pen = Vector2.Zero;

        while (SkipSeparators(data, ref at))
        {
            if (char.IsLetter(data[at]))
                command = data[at++];
            var relative = char.IsLower(command);
            Vector2 Point() => new Vector2(Number(data, ref at), Number(data, ref at)) + (relative ? pen : Vector2.Zero);

            var kind = char.ToUpperInvariant(command);
            switch (kind)
            {
                case 'M':
                    pen = start = Point();
                    outline.MoveTo(pen);
                    command = relative ? 'l' : 'L';   // further pairs are lines
                    break;
                case 'L':
                    outline.LineTo(pen = Point());
                    break;
                case 'H':
                    outline.LineTo(pen = new Vector2(Number(data, ref at) + (relative ? pen.X : 0f), pen.Y));
                    break;
                case 'V':
                    outline.LineTo(pen = new Vector2(pen.X, Number(data, ref at) + (relative ? pen.Y : 0f)));
                    break;
                case 'C':
                case 'S':
                {
                    // A smooth curve's first control mirrors the last one's second.
                    var c1 = kind == 'C' ? Point() : lastCommand is 'C' or 'S' ? pen * 2f - lastControl : pen;
                    var c2 = Point();
                    var p = Point();
                    outline.CubicTo(c1, c2, p);
                    (lastControl, pen) = (c2, p);
                    break;
                }
                case 'Q':
                case 'T':
                {
                    var c = kind == 'Q' ? Point() : lastCommand is 'Q' or 'T' ? pen * 2f - lastControl : pen;
                    var p = Point();
                    outline.QuadraticTo(c, p);
                    (lastControl, pen) = (c, p);
                    break;
                }
                case 'A':
                {
                    var radii = new Vector2(Number(data, ref at), Number(data, ref at));
                    var rotation = Number(data, ref at);
                    var large = Flag(data, ref at);
                    var sweep = Flag(data, ref at);
                    var p = Point();
                    Arc(outline, pen, radii, rotation, large, sweep, p);
                    pen = p;
                    break;
                }
                case 'Z':
                    outline.Close();
                    pen = start;
                    break;
                default:
                    throw new NotSupportedException($"SVG path command '{command}'.");
            }
            lastCommand = kind;
        }
        outline.Close();
    }

    /// <summary>
    /// An elliptical arc by its end points, turned into its centre and angles (SVG 1.1, appendix F.6).
    /// </summary>
    private static void Arc(Outline outline, Vector2 from, Vector2 radii, float rotationDegrees, bool large, bool sweep, Vector2 to)
    {
        var rx = MathF.Abs(radii.X);
        var ry = MathF.Abs(radii.Y);
        if (rx == 0f || ry == 0f || from == to)
        {
            outline.LineTo(to);
            return;
        }
        var (sin, cos) = MathF.SinCos(rotationDegrees * MathF.PI / 180f);
        var half = (from - to) / 2f;
        var p = new Vector2(cos * half.X + sin * half.Y, -sin * half.X + cos * half.Y);
        var stretch = p.X * p.X / (rx * rx) + p.Y * p.Y / (ry * ry);
        if (stretch > 1f)
        {
            rx *= MathF.Sqrt(stretch);
            ry *= MathF.Sqrt(stretch);
        }
        var denominator = rx * rx * p.Y * p.Y + ry * ry * p.X * p.X;
        var k = MathF.Sqrt(MathF.Max(0f, (rx * rx * ry * ry - denominator) / denominator)) * (large == sweep ? -1f : 1f);
        var c = new Vector2(k * rx * p.Y / ry, -k * ry * p.X / rx);
        var centre = new Vector2(cos * c.X - sin * c.Y, sin * c.X + cos * c.Y) + (from + to) / 2f;
        var a0 = MathF.Atan2((p.Y - c.Y) / ry, (p.X - c.X) / rx);
        var a1 = MathF.Atan2((-p.Y - c.Y) / ry, (-p.X - c.X) / rx);
        var delta = a1 - a0;
        if (sweep && delta < 0f) delta += MathF.Tau;
        if (!sweep && delta > 0f) delta -= MathF.Tau;

        const int steps = 24;
        for (int i = 1; i <= steps; ++i)
        {
            var (s, co) = MathF.SinCos(a0 + delta * i / steps);
            var e = new Vector2(co * rx, s * ry);
            outline.LineTo(i == steps ? to : centre + new Vector2(cos * e.X - sin * e.Y, sin * e.X + cos * e.Y));
        }
    }

    private static bool SkipSeparators(string data, ref int at)
    {
        while (at < data.Length && (char.IsWhiteSpace(data[at]) || data[at] == ','))
            ++at;
        return at < data.Length;
    }

    /// <summary>An arc's flag: a single digit, which may run straight into the next number.</summary>
    private static bool Flag(string data, ref int at)
    {
        SkipSeparators(data, ref at);
        return data[at++] == '1';
    }

    private static float Number(string data, ref int at)
    {
        SkipSeparators(data, ref at);
        var begin = at;
        if (data[at] is '+' or '-')
            ++at;
        var point = false;
        while (at < data.Length)
        {
            var c = data[at];
            if (char.IsDigit(c)) { }
            else if (c == '.' && !point) point = true;
            else if (c is 'e' or 'E') { if (data[at + 1] is '+' or '-') ++at; }
            else break;
            ++at;
        }
        return float.Parse(data.AsSpan(begin, at - begin), CultureInfo.InvariantCulture);
    }
}

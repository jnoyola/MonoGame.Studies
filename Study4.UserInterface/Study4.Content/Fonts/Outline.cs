using System.Numerics;

namespace Study4.Content.Fonts;

/// <summary>
/// A filled shape as closed contours of line segments, curves flattened, Y down. Overlaps fill by the
/// non-zero winding rule, as fonts and SVG paths expect.
/// </summary>
public sealed class Outline
{
    private const int CurveSteps = 10;

    public readonly List<(Vector2 A, Vector2 B)> Segments = [];
    private Vector2 _start, _pen;
    private bool _open;

    public Vector2 Pen => _pen;
    public bool IsEmpty => Segments.Count == 0;

    public void MoveTo(Vector2 p)
    {
        Close();
        _start = _pen = p;
        _open = true;
    }

    public void LineTo(Vector2 p)
    {
        if (p != _pen)
            Segments.Add((_pen, p));
        _pen = p;
        _open = true;
    }

    public void QuadraticTo(Vector2 c, Vector2 p) =>
        CubicTo(_pen + (c - _pen) * (2f / 3f), p + (c - p) * (2f / 3f), p);

    public void CubicTo(Vector2 c1, Vector2 c2, Vector2 p)
    {
        var a = _pen;
        for (int i = 1; i <= CurveSteps; ++i)
        {
            var t = i / (float)CurveSteps;
            var u = 1f - t;
            LineTo(i == CurveSteps ? p : a * (u * u * u) + c1 * (3f * u * u * t) + c2 * (3f * u * t * t) + p * (t * t * t));
        }
    }

    public void Close()
    {
        if (_open)
            LineTo(_start);
        _open = false;
    }

    public (Vector2 Min, Vector2 Max) Bounds()
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var (a, b) in Segments)
        {
            min = Vector2.Min(min, Vector2.Min(a, b));
            max = Vector2.Max(max, Vector2.Max(a, b));
        }
        return (min, max);
    }

    /// <summary>
    /// The signed distance from each texel's centre to the outline, exact, written as a byte: 0.5 on the
    /// outline, 1 at <paramref name="spread"/> texels inside, 0 as far outside.
    /// </summary>
    /// <param name="scale">Texels per outline unit.</param>
    /// <param name="origin">The outline point at the field's top-left corner.</param>
    public byte[] DistanceField(int width, int height, float scale, Vector2 origin, float spread)
    {
        var field = new byte[width * height];
        // Segments too short to survive the scaling have no direction, and nothing to add.
        var segments = Segments
            .Select(s => (A: (s.A - origin) * scale, B: (s.B - origin) * scale))
            .Where(s => Vector2.DistanceSquared(s.A, s.B) > 1e-9f)
            .ToArray();

        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; ++x)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                var nearest = float.MaxValue;
                var winding = 0;
                foreach (var (a, b) in segments)
                {
                    var ab = b - a;
                    var t = Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
                    nearest = MathF.Min(nearest, Vector2.DistanceSquared(p, a + ab * t));
                    if (a.Y <= p.Y != b.Y <= p.Y && a.X + (p.Y - a.Y) / ab.Y * ab.X > p.X)
                        winding += ab.Y > 0f ? 1 : -1;
                }
                var distance = MathF.Sqrt(nearest) * (winding != 0 ? 1f : -1f);
                field[y * width + x] = (byte)MathF.Round(Math.Clamp(0.5f + distance / (2f * spread), 0f, 1f) * 255f);
            }
        });
        return field;
    }
}

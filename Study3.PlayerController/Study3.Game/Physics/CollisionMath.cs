using Microsoft.Xna.Framework;

namespace Study3.Game.Physics;

/// <summary>
/// Closest-point queries between points, segments and triangles (Ericson, Real-Time Collision Detection,
/// 5.1.5 and 5.1.9; Möller and Trumbore 1997 for segment against triangle). A capsule is a segment with
/// a radius, so its distance to a triangle is the segment's minus the radius.
/// </summary>
public static class CollisionMath
{
    private const float Epsilon = 1e-9f;

    public static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
            return a;

        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
            return b;

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            return a + ab * (d1 / (d1 - d3));

        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
            return c;

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            return a + ac * (d2 / (d2 - d6));

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));

        var denominator = 1f / (va + vb + vc);
        return a + ab * (vb * denominator) + ac * (vc * denominator);
    }

    /// <summary>Closest points of segments p1q1 and p2q2; returns their squared distance.</summary>
    public static float ClosestSegmentSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        var a = Vector3.Dot(d1, d1);
        var e = Vector3.Dot(d2, d2);
        var f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= Epsilon && e <= Epsilon)
        {
            s = t = 0f;
        }
        else if (a <= Epsilon)
        {
            s = 0f;
            t = MathHelper.Clamp(f / e, 0f, 1f);
        }
        else
        {
            var c = Vector3.Dot(d1, r);
            if (e <= Epsilon)
            {
                t = 0f;
                s = MathHelper.Clamp(-c / a, 0f, 1f);
            }
            else
            {
                var b = Vector3.Dot(d1, d2);
                var denominator = a * e - b * b;
                s = denominator != 0f ? MathHelper.Clamp((b * f - c * e) / denominator, 0f, 1f) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = MathHelper.Clamp(-c / a, 0f, 1f);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = MathHelper.Clamp((b - c) / a, 0f, 1f);
                }
            }
        }
        c1 = p1 + d1 * s;
        c2 = p2 + d2 * t;
        return Vector3.DistanceSquared(c1, c2);
    }

    /// <summary>Whether segment pq crosses the triangle (either side), and where along it (0..1).</summary>
    public static bool SegmentTriangle(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0f;
        var direction = q - p;
        var e1 = b - a;
        var e2 = c - a;
        var h = Vector3.Cross(direction, e2);
        var det = Vector3.Dot(e1, h);
        if (MathF.Abs(det) < Epsilon)
            return false;
        var inverse = 1f / det;
        var s = p - a;
        var u = Vector3.Dot(s, h) * inverse;
        if (u < 0f || u > 1f)
            return false;
        var qv = Vector3.Cross(s, e1);
        var v = Vector3.Dot(direction, qv) * inverse;
        if (v < 0f || u + v > 1f)
            return false;
        t = Vector3.Dot(e2, qv) * inverse;
        return t >= 0f && t <= 1f;
    }

    /// <summary>
    /// Closest points of segment pq and triangle abc; returns their squared distance (0 if they cross).
    /// The minimum is where the segment crosses the triangle, or at an end of the segment against the
    /// triangle, or between the segment and an edge.
    /// </summary>
    public static float ClosestSegmentTriangle(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c, out Vector3 onSegment, out Vector3 onTriangle)
    {
        if (SegmentTriangle(p, q, a, b, c, out var crossing))
        {
            onSegment = onTriangle = p + (q - p) * crossing;
            return 0f;
        }

        onSegment = p;
        onTriangle = ClosestPointOnTriangle(p, a, b, c);
        var best = Vector3.DistanceSquared(p, onTriangle);

        if (q != p)
        {
            var tq = ClosestPointOnTriangle(q, a, b, c);
            var dq = Vector3.DistanceSquared(q, tq);
            if (dq < best)
            {
                best = dq;
                onSegment = q;
                onTriangle = tq;
            }
        }

        Edge(p, q, a, b, ref best, ref onSegment, ref onTriangle);
        Edge(p, q, b, c, ref best, ref onSegment, ref onTriangle);
        Edge(p, q, c, a, ref best, ref onSegment, ref onTriangle);
        return best;
    }

    private static void Edge(Vector3 p, Vector3 q, Vector3 e0, Vector3 e1, ref float best, ref Vector3 onSegment, ref Vector3 onTriangle)
    {
        var d = ClosestSegmentSegment(p, q, e0, e1, out var cs, out var ct);
        if (d < best)
        {
            best = d;
            onSegment = cs;
            onTriangle = ct;
        }
    }
}

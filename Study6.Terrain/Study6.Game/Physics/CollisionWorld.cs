using Microsoft.Xna.Framework;

namespace Study6.Game.Physics;

/// <summary>Where a sweep stopped.</summary>
public struct SweepHit
{
    /// <summary>How far along the motion the shape stopped, 0..1, one skin short of touching.</summary>
    public float Fraction;
    /// <summary>
    /// The contact normal, from the surface toward the shape: the face's normal on a face, rounded on an
    /// edge or corner (the direction to slide along).
    /// </summary>
    public Vector3 Normal;
    /// <summary>The touched triangle's own normal: whether it is floor or wall (Unreal's ImpactNormal vs Normal).</summary>
    public Vector3 FaceNormal;
    public Vector3 Point;
    public int Triangle;
}

public struct RayHit
{
    public float Distance;
    public Vector3 Point;
    public Vector3 Normal;
}

/// <summary>Triangles gathered for one query, with what the tests need of each. Grows, never shrinks.</summary>
public sealed class TriangleBuffer
{
    public Vector3[] A = new Vector3[256], B = new Vector3[256], C = new Vector3[256];
    public Vector3[] Normal = new Vector3[256], Min = new Vector3[256], Max = new Vector3[256];
    public int Count;

    public void Clear() => Count = 0;

    public void Add(Vector3 a, Vector3 b, Vector3 c)
    {
        if (Count == A.Length)
        {
            var size = Count * 2;
            Array.Resize(ref A, size);
            Array.Resize(ref B, size);
            Array.Resize(ref C, size);
            Array.Resize(ref Normal, size);
            Array.Resize(ref Min, size);
            Array.Resize(ref Max, size);
        }
        var normal = Vector3.Cross(b - a, c - a);
        A[Count] = a;
        B[Count] = b;
        C[Count] = c;
        Normal[Count] = normal.LengthSquared() > 0f ? Vector3.Normalize(normal) : Vector3.Up;
        Min[Count] = Vector3.Min(a, Vector3.Min(b, c));
        Max[Count] = Vector3.Max(a, Vector3.Max(b, c));
        ++Count;
    }
}

/// <summary>Something solid that can say which of its triangles are near.</summary>
public interface IColliderSource
{
    void Gather(Vector3 min, Vector3 max, TriangleBuffer into);
    bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit);
}

/// <summary>
/// Everything solid, with the queries a kinematic character and a camera need: a swept capsule or sphere,
/// penetration recovery and rays. Where Study 3's holds a fixed list of triangles, this one asks
/// its sources (the ground, the trees and rocks) for those near each query, so the world can be any size
/// and change while it is played. Queries allocate nothing and share scratch state, so they run on one
/// thread.
/// </summary>
public sealed class CollisionWorld(params IColliderSource[] sources)
{
    private const int MaxSweepIterations = 24;

    private readonly TriangleBuffer _near = new();
    private Vector3[] _a = [], _b = [], _c = [], _normal = [], _min = [], _max = [];

    private int Gather(Vector3 min, Vector3 max)
    {
        _near.Clear();
        foreach (var source in sources)
            source.Gather(min, max, _near);
        (_a, _b, _c, _normal, _min, _max) = (_near.A, _near.B, _near.C, _near.Normal, _near.Min, _near.Max);
        return _near.Count;
    }

    /// <summary>
    /// Sweeps a capsule (the segment from <paramref name="bottom"/> to <paramref name="top"/>, both sphere
    /// centres, with a radius) along <paramref name="motion"/> and finds the first triangle it would touch,
    /// stopping <paramref name="skin"/> short. Triangles it already overlaps but is moving away from are
    /// ignored, so a shape resting against a wall can slide off it.
    /// </summary>
    public bool SweepCapsule(Vector3 bottom, Vector3 top, float radius, Vector3 motion, float skin, out SweepHit hit)
    {
        hit = default;
        var length = motion.Length();
        if (length < 1e-7f)
            return false;

        var reach = new Vector3(radius + skin);
        var min = Vector3.Min(Vector3.Min(bottom, top), Vector3.Min(bottom + motion, top + motion)) - reach;
        var max = Vector3.Max(Vector3.Max(bottom, top), Vector3.Max(bottom + motion, top + motion)) + reach;

        var found = false;
        hit.Fraction = float.MaxValue;
        var count = Gather(min, max);
        for (int i = 0; i < count; ++i)
        {
            if (!Overlaps(min, max, _min[i], _max[i]))
                continue;
            if (!SweepTriangle(i, bottom, top, radius, motion, skin, out var t, out var normal, out var point))
                continue;
            // Ties (an edge shared by a floor and a wall) go to the more upward-facing triangle, so
            // standing on a ledge counts as floor.
            if (t < hit.Fraction - 1e-5f
                || (t < hit.Fraction + 1e-5f && _normal[i].Y > hit.FaceNormal.Y))
            {
                hit.Fraction = MathF.Min(t, hit.Fraction);
                hit.Normal = normal;
                hit.FaceNormal = _normal[i];
                hit.Point = point;
                hit.Triangle = i;
                found = true;
            }
        }
        return found;
    }

    public bool SweepSphere(Vector3 centre, float radius, Vector3 motion, float skin, out SweepHit hit)
        => SweepCapsule(centre, centre, radius, motion, skin, out hit);

    /// <summary>
    /// Conservative advancement: under pure translation the distance between two convex shapes is a convex
    /// function of time, so its tangent never overestimates how soon they meet. Each step advances to
    /// where the tangent reaches the skin; on a flat face that is exact in one step.
    /// </summary>
    private bool SweepTriangle(int i, Vector3 bottom, Vector3 top, float radius, Vector3 motion, float skin,
        out float t, out Vector3 normal, out Vector3 point)
    {
        t = 0f;
        normal = Vector3.Up;
        point = Vector3.Zero;
        for (int iteration = 0; iteration < MaxSweepIterations; ++iteration)
        {
            var offset = motion * t;
            var distanceSquared = CollisionMath.ClosestSegmentTriangle(bottom + offset, top + offset, _a[i], _b[i], _c[i], out var onSegment, out point);
            var distance = MathF.Sqrt(distanceSquared);
            normal = ContactNormal(i, distance, onSegment, point);
            var gap = distance - radius;
            var closing = -Vector3.Dot(motion, normal);   // how fast the gap shrinks per unit of t
            if (gap <= skin + 1e-4f)
            {
                // Touching: a hit if moving in, otherwise free to move (sliding along or away). Triangles are
                // one-sided (PhysX culls mesh back faces in sweeps unless asked not to): a capsule on a
                // ledge, its centre a hair short of the edge, is behind the side face below it, and that
                // face's edge must not stop it walking off.
                if (Vector3.Dot(onSegment - point, _normal[i]) < 0f)
                    return false;
                return closing > 1e-6f;
            }
            if (closing <= 1e-6f)
                return false;   // the gap only grows from here
            t += (gap - skin) / closing;
            if (t > 1f)
                return false;
        }
        return true;   // still closing in after many steps (grazing an edge): stop here, never through
    }

    private Vector3 ContactNormal(int i, float distance, Vector3 onSegment, Vector3 onTriangle)
    {
        if (distance > 1e-5f)
            return (onSegment - onTriangle) / distance;
        // The segment crosses the triangle: push out along the face, on the side the segment's point is.
        return _normal[i];
    }

    /// <summary>
    /// How far to move a capsule so that it overlaps nothing, leaving a skin: the deepest overlap is pushed
    /// out first, a few times over (cf. PhysX ComputePenetration, Unreal's ResolvePenetration). Returns
    /// whether it overlapped.
    /// </summary>
    public bool ComputePenetration(Vector3 bottom, Vector3 top, float radius, float skin, out Vector3 push)
    {
        push = Vector3.Zero;
        for (int iteration = 0; iteration < 4; ++iteration)
        {
            var b = bottom + push;
            var t = top + push;
            var reach = new Vector3(radius + skin);
            var min = Vector3.Min(b, t) - reach;
            var max = Vector3.Max(b, t) + reach;
            var deepest = 0f;
            var direction = Vector3.Zero;
            var count = Gather(min, max);
            for (int i = 0; i < count; ++i)
            {
                if (!Overlaps(min, max, _min[i], _max[i]))
                    continue;
                var distance = MathF.Sqrt(CollisionMath.ClosestSegmentTriangle(b, t, _a[i], _b[i], _c[i], out var onSegment, out var onTriangle));
                var depth = radius + skin * 0.5f - distance;
                if (depth > deepest)
                {
                    deepest = depth;
                    direction = ContactNormal(i, distance, onSegment, onTriangle);
                }
            }
            if (deepest <= 0f)
                break;
            push += direction * (deepest + skin * 0.5f);
        }
        return push != Vector3.Zero;
    }

    /// <summary>The first surface a ray meets (either side), within a distance.</summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit)
    {
        hit = default;
        var found = false;
        foreach (var source in sources)
        {
            if (!source.Raycast(origin, direction, maxDistance, out var candidate))
                continue;
            hit = candidate;
            maxDistance = candidate.Distance;   // anything further is hidden
            found = true;
        }
        return found;
    }

    private static bool Overlaps(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax)
        => aMin.X <= bMax.X && aMax.X >= bMin.X
        && aMin.Y <= bMax.Y && aMax.Y >= bMin.Y
        && aMin.Z <= bMax.Z && aMax.Z >= bMin.Z;
}

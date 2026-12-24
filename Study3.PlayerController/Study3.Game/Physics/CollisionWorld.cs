using Microsoft.Xna.Framework;

namespace Study3.Game.Physics;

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

/// <summary>
/// Static level geometry as triangles in a uniform grid over the ground plane, with the queries a
/// kinematic character and a camera need: a swept capsule or sphere, penetration recovery and rays.
/// Built once at load; queries allocate nothing. (The query set of Unity's CharacterController and
/// Unreal's CharacterMovementComponent, which sweep a capsule through PhysX; Unity Physics names its
/// equivalent CollisionWorld.) Queries share scratch state, so they run on one thread.
/// </summary>
public sealed class CollisionWorld
{
    private const int MaxSweepIterations = 24;

    private readonly Vector3[] _a, _b, _c, _normal, _min, _max;
    private readonly int _count;

    // The grid: cells of CellSize over XZ; each cell's triangles are a range of one array.
    private readonly float _cellSize;
    private readonly Vector2 _origin;
    private readonly int _cellsX, _cellsZ;
    private readonly int[] _cellStart;
    private readonly int[] _cellTriangles;

    // Each triangle's last query, so a triangle in several cells is tested once per query.
    private readonly int[] _stamp;
    private int _query;

    public int TriangleCount => _count;

    public CollisionWorld(IReadOnlyList<Vector3> triangleCorners, float cellSize = 2f)
    {
        _count = triangleCorners.Count / 3;
        _a = new Vector3[_count];
        _b = new Vector3[_count];
        _c = new Vector3[_count];
        _normal = new Vector3[_count];
        _min = new Vector3[_count];
        _max = new Vector3[_count];
        _stamp = new int[_count];
        _cellSize = cellSize;

        var worldMin = new Vector3(float.MaxValue);
        var worldMax = new Vector3(float.MinValue);
        for (int i = 0; i < _count; ++i)
        {
            var a = triangleCorners[i * 3];
            var b = triangleCorners[i * 3 + 1];
            var c = triangleCorners[i * 3 + 2];
            _a[i] = a;
            _b[i] = b;
            _c[i] = c;
            var normal = Vector3.Cross(b - a, c - a);
            _normal[i] = normal.LengthSquared() > 0f ? Vector3.Normalize(normal) : Vector3.Up;
            _min[i] = Vector3.Min(a, Vector3.Min(b, c));
            _max[i] = Vector3.Max(a, Vector3.Max(b, c));
            worldMin = Vector3.Min(worldMin, _min[i]);
            worldMax = Vector3.Max(worldMax, _max[i]);
        }

        _origin = new Vector2(worldMin.X, worldMin.Z);
        _cellsX = Math.Max(1, (int)MathF.Ceiling((worldMax.X - worldMin.X) / cellSize));
        _cellsZ = Math.Max(1, (int)MathF.Ceiling((worldMax.Z - worldMin.Z) / cellSize));
        _cellStart = new int[_cellsX * _cellsZ + 1];

        // Count, then fill: each triangle goes in every cell its bounds overlap.
        for (int pass = 0; pass < 2; ++pass)
        {
            var cursor = pass == 1 ? (int[])_cellStart.Clone() : null;
            for (int i = 0; i < _count; ++i)
            {
                CellRange(_min[i], _max[i], out var x0, out var z0, out var x1, out var z1);
                for (int z = z0; z <= z1; ++z)
                {
                    for (int x = x0; x <= x1; ++x)
                    {
                        var cell = z * _cellsX + x;
                        if (pass == 0)
                            ++_cellStart[cell + 1];
                        else
                            _cellTriangles![cursor![cell]++] = i;
                    }
                }
            }
            if (pass == 0)
            {
                for (int cell = 0; cell < _cellsX * _cellsZ; ++cell)
                    _cellStart[cell + 1] += _cellStart[cell];
                _cellTriangles = new int[_cellStart[^1]];
            }
        }
        _cellTriangles ??= [];
    }

    public Vector3 FaceNormal(int triangle) => _normal[triangle];

    private void CellRange(Vector3 min, Vector3 max, out int x0, out int z0, out int x1, out int z1)
    {
        x0 = Math.Clamp((int)MathF.Floor((min.X - _origin.X) / _cellSize), 0, _cellsX - 1);
        z0 = Math.Clamp((int)MathF.Floor((min.Z - _origin.Y) / _cellSize), 0, _cellsZ - 1);
        x1 = Math.Clamp((int)MathF.Floor((max.X - _origin.X) / _cellSize), 0, _cellsX - 1);
        z1 = Math.Clamp((int)MathF.Floor((max.Z - _origin.Y) / _cellSize), 0, _cellsZ - 1);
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
        ++_query;
        CellRange(min, max, out var x0, out var z0, out var x1, out var z1);
        for (int z = z0; z <= z1; ++z)
        {
            for (int x = x0; x <= x1; ++x)
            {
                var cell = z * _cellsX + x;
                for (int k = _cellStart[cell]; k < _cellStart[cell + 1]; ++k)
                {
                    var i = _cellTriangles[k];
                    if (_stamp[i] == _query)
                        continue;
                    _stamp[i] = _query;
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
            ++_query;
            CellRange(min, max, out var x0, out var z0, out var x1, out var z1);
            for (int z = z0; z <= z1; ++z)
            {
                for (int x = x0; x <= x1; ++x)
                {
                    var cell = z * _cellsX + x;
                    for (int k = _cellStart[cell]; k < _cellStart[cell + 1]; ++k)
                    {
                        var i = _cellTriangles[k];
                        if (_stamp[i] == _query)
                            continue;
                        _stamp[i] = _query;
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
                }
            }
            if (deepest <= 0f)
                break;
            push += direction * (deepest + skin * 0.5f);
        }
        return push != Vector3.Zero;
    }

    /// <summary>The first triangle a ray meets (either side), within a distance.</summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit)
    {
        hit = default;
        var end = origin + direction * maxDistance;
        var min = Vector3.Min(origin, end);
        var max = Vector3.Max(origin, end);
        var best = 2f;
        var found = -1;
        ++_query;
        CellRange(min, max, out var x0, out var z0, out var x1, out var z1);
        for (int z = z0; z <= z1; ++z)
        {
            for (int x = x0; x <= x1; ++x)
            {
                var cell = z * _cellsX + x;
                for (int k = _cellStart[cell]; k < _cellStart[cell + 1]; ++k)
                {
                    var i = _cellTriangles[k];
                    if (_stamp[i] == _query)
                        continue;
                    _stamp[i] = _query;
                    if (!Overlaps(min, max, _min[i], _max[i]))
                        continue;
                    if (CollisionMath.SegmentTriangle(origin, end, _a[i], _b[i], _c[i], out var t) && t < best)
                    {
                        best = t;
                        found = i;
                    }
                }
            }
        }
        if (found < 0)
            return false;
        hit.Distance = best * maxDistance;
        hit.Point = origin + direction * hit.Distance;
        hit.Normal = Vector3.Dot(_normal[found], direction) > 0f ? -_normal[found] : _normal[found];
        return true;
    }

    private static bool Overlaps(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax)
        => aMin.X <= bMax.X && aMax.X >= bMin.X
        && aMin.Y <= bMax.Y && aMax.Y >= bMin.Y
        && aMin.Z <= bMax.Z && aMax.Z >= bMin.Z;
}

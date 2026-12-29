using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Terrain;

namespace Study6.Game.Foliage;

/// <summary>A corner of a plant's mesh.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PlantVertex(Vector3 position, Vector3 normal, Color color)
{
    public Vector3 Position = position, Normal = normal;
    /// <summary>Alpha is how much the wind moves it, or its height on a blade of grass.</summary>
    public Color Color = color;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.Color, 0));
}

/// <summary>A mesh being put together from triangles.</summary>
public sealed class PlantBuilder
{
    public readonly List<PlantVertex> Vertices = [];
    public readonly List<ushort> Indices = [];

    /// <summary>
    /// Grey vertices take the plant's own tint; coloured ones (bark) keep their colour, marked by an odd sway.
    /// </summary>
    public int Vertex(Vector3 position, Vector3 normal, Color color, float sway)
    {
        var own = color.R != color.G || color.G != color.B;
        color.A = (byte)(((int)(Math.Clamp(sway, 0f, 1f) * 254f) & ~1) | (own ? 1 : 0));
        Vertices.Add(new PlantVertex(position, Vector3.Normalize(normal), color));
        return Vertices.Count - 1;
    }

    public void Triangle(int a, int b, int c)
    {
        Indices.Add((ushort)a);
        Indices.Add((ushort)b);
        Indices.Add((ushort)c);
    }

    /// <summary>A flat triangle, clockwise from outside.</summary>
    public void Facet(Vector3 a, Vector3 b, Vector3 c, Color color, float sway)
    {
        var n = Vector3.Cross(c - a, b - a);
        if (n.LengthSquared() < 1e-12f)
            return;
        Triangle(Vertex(a, n, color, sway), Vertex(b, n, color, sway), Vertex(c, n, color, sway));
    }

    /// <summary>Both sides of a flat quad, lit by a chosen normal, for leaves.</summary>
    public void Leaf(Vector3 centre, Vector3 right, Vector3 up, Vector3 normal, Color color, float sway)
    {
        // A diamond reads as foliage where a square reads as confetti.
        int a = Vertex(centre - up, normal, color, sway), b = Vertex(centre - right, normal, color, sway);
        int c = Vertex(centre + up, normal, color, sway), d = Vertex(centre + right, normal, color, sway);
        Triangle(a, b, c);
        Triangle(a, c, d);
        Triangle(a, c, b);
        Triangle(a, d, c);
    }

    /// <summary>A tapering tube.</summary>
    public void Limb(Vector3 from, Vector3 to, float radiusFrom, float radiusTo, int sides, Color color, bool flat, float swayFrom = 0f, float swayTo = 0f)
    {
        var axis = Vector3.Normalize(to - from);
        var side = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var other = Vector3.Cross(axis, side);
        Vector3 Around(int k)
        {
            var angle = k * MathF.Tau / sides;
            return side * MathF.Cos(angle) + other * MathF.Sin(angle);
        }
        for (int k = 0; k < sides; ++k)
        {
            Vector3 d0 = Around(k), d1 = Around(k + 1);
            Vector3 a = from + d0 * radiusFrom, b = from + d1 * radiusFrom, c = to + d0 * radiusTo, d = to + d1 * radiusTo;
            if (flat)
            {
                Facet(a, b, c, color, swayFrom);
                Facet(b, d, c, color, swayFrom);
                continue;
            }
            int ia = Vertex(a, d0, color, swayFrom), ib = Vertex(b, d1, color, swayFrom), ic = Vertex(c, d0, color, swayTo), id = Vertex(d, d1, color, swayTo);
            Triangle(ia, ib, ic);
            Triangle(ib, id, ic);
        }
    }

    /// <summary>
    /// A sphere of triangles pushed in and out by noise: crowns, bushes and rocks. <paramref name="shade"/>
    /// colours by direction.
    /// </summary>
    public void Lump(Vector3 centre, Vector3 radii, int detail, float roughness, float frequency, int seed, bool flat, float sway, Func<Vector3, Color> shade)
    {
        var points = new List<Vector3>();
        var faces = new List<(int, int, int)>();
        var t = (1f + MathF.Sqrt(5f)) / 2f;
        foreach (var p in new Vector3[] { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) })
            points.Add(Vector3.Normalize(p));
        int[] f = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        for (int i = 0; i < f.Length; i += 3)
            faces.Add((f[i], f[i + 1], f[i + 2]));
        for (int d = 0; d < detail; ++d)
        {
            var middle = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!middle.TryGetValue(key, out var m))
                {
                    m = points.Count;
                    points.Add(Vector3.Normalize(points[a] + points[b]));
                    middle[key] = m;
                }
                return m;
            }
            var next = new List<(int, int, int)>();
            foreach (var (a, b, c) in faces)
            {
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.Add((a, ab, ca));
                next.Add((b, bc, ab));
                next.Add((c, ca, bc));
                next.Add((ab, bc, ca));
            }
            faces = next;
        }
        var placed = new Vector3[points.Count];
        for (int i = 0; i < placed.Length; ++i)
        {
            var p = points[i];
            var bump = Noise.Fbm(p.X * frequency + p.Y * 0.7f * frequency + seed * 3.7f, p.Z * frequency - p.Y * 0.8f * frequency, 3, seed);
            placed[i] = centre + p * radii * (1f + bump * roughness);
        }
        var normals = new Vector3[placed.Length];
        foreach (var (a, b, c) in faces)
        {
            var n = Vector3.Cross(placed[b] - placed[a], placed[c] - placed[a]);
            normals[a] += n;
            normals[b] += n;
            normals[c] += n;
        }
        if (flat)
        {
            foreach (var (a, b, c) in faces)
                Facet(placed[a], placed[c], placed[b], shade(Vector3.Normalize(normals[a] + normals[b] + normals[c])), sway);
            return;
        }
        var start = Vertices.Count;
        for (int i = 0; i < placed.Length; ++i)
            Vertex(placed[i], normals[i], shade(Vector3.Normalize(normals[i])), sway);
        foreach (var (a, b, c) in faces)
            Triangle(start + a, start + c, start + b);
    }

    public PlantMesh Build(GraphicsDevice device)
    {
        var vertices = new VertexBuffer(device, PlantVertex.Declaration, Vertices.Count, BufferUsage.WriteOnly);
        vertices.SetData(Vertices.ToArray());
        var indices = new IndexBuffer(device, IndexElementSize.SixteenBits, Indices.Count, BufferUsage.WriteOnly);
        indices.SetData(Indices.ToArray());
        return new PlantMesh(vertices, indices);
    }
}

public sealed class PlantMesh(VertexBuffer vertices, IndexBuffer indices) : IDisposable
{
    public readonly VertexBuffer Vertices = vertices;
    public readonly IndexBuffer Indices = indices;
    public readonly int Triangles = indices.IndexCount / 3;

    public void Dispose()
    {
        Vertices.Dispose();
        Indices.Dispose();
    }
}

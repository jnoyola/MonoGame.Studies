using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.Game.Physics;

namespace Study5.Game.Rendering;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct VertexPositionNormalColor(Vector3 position, Vector3 normal, Color color) : IVertexType
{
    public Vector3 Position = position;
    public Vector3 Normal = normal;
    public Color Color = color;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.Color, 0));

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>
/// Builds static level geometry from boxes, ramps and stairs, once, into both the collision world's
/// triangles and a vertex-coloured mesh, so what is drawn is exactly what is collided with (a level
/// editor's brushes, as in Unreal's BSP and ProBuilder blockouts).
/// </summary>
public sealed class SceneGeometryBuilder
{
    private readonly List<Vector3> _collision = [];
    private readonly List<VertexPositionNormalColor> _vertices = [];

    /// <summary>A quad seen from the side <paramref name="outward"/> points to; its corners in order around it.</summary>
    public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color color, bool collide = true)
    {
        AddTriangle(a, b, c, outward, color, collide);
        AddTriangle(a, c, d, outward, color, collide);
    }

    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color color, bool collide = true)
    {
        // Collision triangles wind counter-clockwise seen from outside (their normal points out); MonoGame
        // culls counter-clockwise faces, so drawn ones wind the other way.
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
            (b, c) = (c, b);
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-14f)
            return;   // tapered to nothing
        normal.Normalize();
        if (collide)
        {
            _collision.Add(a);
            _collision.Add(b);
            _collision.Add(c);
        }
        _vertices.Add(new(a, normal, color));
        _vertices.Add(new(c, normal, color));
        _vertices.Add(new(b, normal, color));
    }

    /// <summary>Collision only: a flat square of ground.</summary>
    public void AddGroundCollision(float halfSize)
    {
        var h = halfSize;
        _collision.AddRange([new(-h, 0f, -h), new(-h, 0f, h), new(h, 0f, h), new(-h, 0f, -h), new(h, 0f, h), new(h, 0f, -h)]);
    }

    /// <summary>Collision only: a quad facing <paramref name="outward"/>, never drawn.</summary>
    public void AddCollisionQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
            (b, d) = (d, b);
        _collision.AddRange([a, b, c, a, c, d]);
    }

    /// <summary>
    /// A bar along +Y with a rectangular section that changes from one end to the other: (X, Z) half sizes.
    /// Weapons are made of these. Drawn only.
    /// </summary>
    public void AddBar(float bottom, float top, Vector2 atBottom, Vector2 atTop, Color color, float z = 0f)
    {
        Vector3 P(float x, float zz, bool up) => new(x * (up ? atTop.X : atBottom.X), up ? top : bottom, z + zz * (up ? atTop.Y : atBottom.Y));
        AddQuad(P(1, -1, false), P(1, 1, false), P(1, 1, true), P(1, -1, true), Vector3.Right, color, collide: false);
        AddQuad(P(-1, -1, false), P(-1, 1, false), P(-1, 1, true), P(-1, -1, true), Vector3.Left, color, collide: false);
        AddQuad(P(-1, 1, false), P(1, 1, false), P(1, 1, true), P(-1, 1, true), Vector3.Backward, color, collide: false);
        AddQuad(P(-1, -1, false), P(1, -1, false), P(1, -1, true), P(-1, -1, true), Vector3.Forward, color, collide: false);
        AddQuad(P(-1, -1, true), P(1, -1, true), P(1, 1, true), P(-1, 1, true), Vector3.Up, color, collide: false);
        AddQuad(P(-1, -1, false), P(1, -1, false), P(1, 1, false), P(-1, 1, false), Vector3.Down, color, collide: false);
    }

    /// <summary>A box standing on <paramref name="bottomCentre"/>, turned about +Y.</summary>
    public void AddBox(Vector3 bottomCentre, Vector3 size, float yawDegrees, Color color)
    {
        var rotation = Matrix.CreateRotationY(MathHelper.ToRadians(yawDegrees));
        var h = size * 0.5f;
        var centre = bottomCentre + Vector3.Up * h.Y;
        Vector3 Corner(float x, float y, float z) => centre + Vector3.Transform(new Vector3(x * h.X, y * h.Y, z * h.Z), rotation);
        Vector3 Axis(Vector3 v) => Vector3.TransformNormal(v, rotation);

        AddQuad(Corner(-1, 1, -1), Corner(-1, 1, 1), Corner(1, 1, 1), Corner(1, 1, -1), Vector3.Up, color);
        if (bottomCentre.Y > 1e-3f)
            AddQuad(Corner(-1, -1, -1), Corner(1, -1, -1), Corner(1, -1, 1), Corner(-1, -1, 1), Vector3.Down, color);
        var side = Shade(color, 0.9f);
        AddQuad(Corner(1, -1, -1), Corner(1, 1, -1), Corner(1, 1, 1), Corner(1, -1, 1), Axis(Vector3.Right), side);
        AddQuad(Corner(-1, -1, -1), Corner(-1, -1, 1), Corner(-1, 1, 1), Corner(-1, 1, -1), Axis(Vector3.Left), side);
        AddQuad(Corner(-1, -1, 1), Corner(1, -1, 1), Corner(1, 1, 1), Corner(-1, 1, 1), Axis(Vector3.Backward), side);
        AddQuad(Corner(-1, -1, -1), Corner(-1, 1, -1), Corner(1, 1, -1), Corner(1, -1, -1), Axis(Vector3.Forward), side);
    }

    public CollisionWorld BuildCollision() => new(_collision);

    public StaticMesh BuildMesh(GraphicsDevice device) => new(device, _vertices);

    private static Color Shade(Color color, float amount) => new((int)(color.R * amount), (int)(color.G * amount), (int)(color.B * amount));
}

/// <summary>A static vertex-coloured, lit mesh in one vertex buffer: one draw.</summary>
public sealed class StaticMesh : IDisposable
{
    private readonly VertexBuffer _buffer;
    private readonly int _triangles;

    public StaticMesh(GraphicsDevice device, List<VertexPositionNormalColor> vertices)
    {
        _buffer = new VertexBuffer(device, VertexPositionNormalColor.Declaration, vertices.Count, BufferUsage.WriteOnly);
        _buffer.SetData(vertices.ToArray());
        _triangles = vertices.Count / 3;
    }

    /// <summary>Draws with whatever effect is applied.</summary>
    public void Draw(GraphicsDevice device)
    {
        device.SetVertexBuffer(_buffer);
        device.DrawPrimitives(PrimitiveType.TriangleList, 0, _triangles);
    }

    public void Dispose() => _buffer.Dispose();
}

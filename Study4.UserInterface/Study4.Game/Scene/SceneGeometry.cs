using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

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
/// Builds static level geometry from boxes, cones and quads, once, into a vertex-coloured mesh.
/// </summary>
public sealed class SceneGeometryBuilder
{
    private readonly List<VertexPositionNormalColor> _vertices = [];

    /// <summary>
    /// A quad seen from the side <paramref name="outward"/> points to; its corners in order around it.
    /// </summary>
    public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color color)
    {
        AddTriangle(a, b, c, outward, color);
        AddTriangle(a, c, d, outward, color);
    }

    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color color)
    {
        // MonoGame culls counter-clockwise faces, so the drawn triangle winds the other way from its normal.
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
            (b, c) = (c, b);
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        _vertices.Add(new(a, normal, color));
        _vertices.Add(new(c, normal, color));
        _vertices.Add(new(b, normal, color));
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

    /// <summary>A cone with flat sides: a tree, a hill, a roof.</summary>
    /// <param name="rough">How uneven its foot is and how far its top leans, as a part of the radius.</param>
    public void AddCone(Vector3 bottomCentre, float radius, float height, int sides, float turn, Color color, float rough = 0f)
    {
        var top = bottomCentre + new Vector3(MathF.Sin(turn * 5f) * rough * radius, height, MathF.Cos(turn * 3f) * rough * radius);
        Vector3 Corner(int i)
        {
            var angle = turn + i * MathF.Tau / sides;
            return bottomCentre + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * radius * (1f + rough * MathF.Sin(i % sides * 2.4f + turn * 7f));
        }
        for (int i = 0; i < sides; ++i)
            AddTriangle(Corner(i), Corner(i + 1), top, (Corner(i) + Corner(i + 1)) * 0.5f - bottomCentre + Vector3.Up * 0.01f, color);
    }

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

    public void Draw(GraphicsDevice device, BasicEffect effect)
    {
        device.SetVertexBuffer(_buffer);
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawPrimitives(PrimitiveType.TriangleList, 0, _triangles);
        }
    }

    public void Dispose() => _buffer.Dispose();
}

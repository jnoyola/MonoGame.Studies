using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study3.Game.Physics;

namespace Study3.Game.Rendering;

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
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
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

    /// <summary>A ground of square tiles in two shades: a texture for judging speed, as motion needs.</summary>
    public void AddCheckerGround(float halfSize, float tile, Color light, Color dark)
    {
        var tiles = (int)(halfSize * 2f / tile);
        for (int z = 0; z < tiles; ++z)
        {
            for (int x = 0; x < tiles; ++x)
            {
                var x0 = -halfSize + x * tile;
                var z0 = -halfSize + z * tile;
                AddQuad(new(x0, 0f, z0), new(x0 + tile, 0f, z0), new(x0 + tile, 0f, z0 + tile), new(x0, 0f, z0 + tile),
                    Vector3.Up, ((x + z) & 1) == 0 ? light : dark, collide: false);
            }
        }
        // Collision: two triangles for the whole ground.
        var h = halfSize;
        _collision.AddRange([new(-h, 0f, -h), new(-h, 0f, h), new(h, 0f, h), new(-h, 0f, -h), new(h, 0f, h), new(h, 0f, -h)]);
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

    /// <summary>
    /// A ramp rising from its low edge at <paramref name="lowEdgeCentre"/> along the yaw's direction (+Z at
    /// yaw 0) to <paramref name="height"/> over <paramref name="length"/>: its slope is atan(height/length).
    /// </summary>
    public void AddRamp(Vector3 lowEdgeCentre, float width, float length, float height, float yawDegrees, Color color)
    {
        var rotation = Matrix.CreateRotationY(MathHelper.ToRadians(yawDegrees));
        var hw = width * 0.5f;
        Vector3 P(float x, float y, float z) => lowEdgeCentre + Vector3.Transform(new Vector3(x, y, z), rotation);
        Vector3 Axis(Vector3 v) => Vector3.TransformNormal(v, rotation);

        var lowLeft = P(-hw, 0, 0);
        var lowRight = P(hw, 0, 0);
        var highLeft = P(-hw, height, length);
        var highRight = P(hw, height, length);
        var backLeft = P(-hw, 0, length);
        var backRight = P(hw, 0, length);
        var slopeNormal = Axis(Vector3.Normalize(new Vector3(0f, length, -height)));
        AddQuad(lowLeft, lowRight, highRight, highLeft, slopeNormal, color);
        var side = Shade(color, 0.9f);
        AddQuad(backLeft, highLeft, highRight, backRight, Axis(Vector3.Backward), side);
        AddTriangle(lowLeft, highLeft, backLeft, Axis(Vector3.Left), side);
        AddTriangle(lowRight, backRight, highRight, Axis(Vector3.Right), side);
    }

    /// <summary>Solid stairs rising along the yaw's direction from <paramref name="start"/>.</summary>
    public void AddStairs(Vector3 start, float width, float rise, float run, int steps, float yawDegrees, Color color)
    {
        var rotation = Matrix.CreateRotationY(MathHelper.ToRadians(yawDegrees));
        for (int i = 0; i < steps; ++i)
        {
            var offset = Vector3.Transform(new Vector3(0f, 0f, run * (i + 0.5f)), rotation);
            AddBox(start + offset, new Vector3(width, rise * (i + 1), run), yawDegrees, i % 2 == 0 ? color : Shade(color, 0.94f));
        }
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

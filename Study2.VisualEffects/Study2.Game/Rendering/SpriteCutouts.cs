using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// Sprite outlines fitted to their shapes (particle cutouts): instead of a full quad, each sprite draws a
/// convex polygon of <see cref="Corners"/> corners around the part of its mask that can show, so the GPU
/// skips the empty texels around it. Sprite cost is the pixels covered (DESIGN_performance.md), and the
/// smoke masks fill about a third of their quads. Cf. Unreal's particle cutouts (bounding geometry of 4 or
/// 8 vertices fitted to each SubUV frame's opacity at import) and Persson's particle trimming.
/// <para>
/// Each outline is a k-DOP: the tightest polygon whose sides face fixed, evenly spaced directions (with 4
/// corners the trimmed rectangle, with 8 an octagon), rather than searching for the smallest polygon:
/// simpler, always convex, and covering every visible texel by construction. 8 corners measured best (the
/// extra vertices cost nothing measurable). Shapes are in sprite UV space (-1..1, y up): shape 0 is the
/// round sprite (no mask, the unit circle), then every mask cell sprites use. The vertex shader reads the
/// corners from a constant array (Particle.fx Cutouts). Load time only.
/// </para>
/// </summary>
// TODO: fit the outlines in a content processor at build time and load them with the masks (cf. Unreal
// computing cutouts at texture import), with the particle-mesh build, in the effect-assets work after 2.4.
public sealed class SpriteCutouts : IDisposable
{
    /// <summary>Corners per outline (Particle.fx CUTOUT_CORNERS): even, at least 4.</summary>
    public const int Corners = 8;
    /// <summary>Outlines, at most (Particle.fx MAX_CUTOUTS).</summary>
    public const int MaxShapes = 16;

    private readonly List<(int Mask, int Variants, int Base)> _registered = [];
    private readonly Vector4[] _table = new Vector4[MaxShapes * Corners / 2];
    private int _shapeCount;
    private VertexBuffer? _vertices;
    private IndexBuffer? _indices;

    /// <summary>Every outline's corners, two to a Vector4 (xy, zw), for Particle.fx Cutouts.</summary>
    public Vector4[] Table => _table;

    public SpriteCutouts()
    {
        // Shape 0: the round sprite, whose field (1 - |uv|) is zero outside the unit circle.
        var circle = new Vector2[64];
        for (int i = 0; i < circle.Length; ++i)
        {
            var a = MathHelper.TwoPi * i / circle.Length;
            // Slightly outside the circle, so the polygon between the samples still contains it.
            circle[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) / MathF.Cos(MathF.PI / circle.Length);
        }
        AddShape(circle);
    }

    /// <summary>
    /// The first outline of a mask's cells (an atlas mask split into <paramref name="variants"/> cells
    /// across), fitting them on first use; -1 for no mask: the round sprite's, 0.
    /// </summary>
    public int Register(SpriteAtlas atlas, int mask, int variants)
    {
        if (mask < 0)
            return 0;
        variants = Math.Max(variants, 1);
        foreach (var r in _registered)
            if (r.Mask == mask && r.Variants == variants)
                return r.Base;
        var first = _shapeCount;
        var cell = atlas.Cell(mask);
        var points = new List<Vector2>();
        for (int v = 0; v < variants; ++v)
        {
            points.Clear();
            int x0 = cell.X + cell.Width * v / variants, x1 = cell.X + cell.Width * (v + 1) / variants;
            float w = x1 - x0, h = cell.Height;
            for (int y = cell.Y; y < cell.Bottom; ++y)
                for (int x = x0; x < x1; ++x)
                {
                    if (!atlas.IsCovered(x, y))
                        continue;
                    // A bilinear read sees this texel from up to a texel past its centre on either side.
                    float tx = x - x0, ty = y - cell.Y;
                    for (int c = 0; c < 4; ++c)
                    {
                        var px = Math.Clamp(tx + (c & 1) * 2f - 0.5f, 0f, w);
                        var py = Math.Clamp(ty + (c >> 1) * 2f - 0.5f, 0f, h);
                        points.Add(new Vector2(px / w * 2f - 1f, 1f - py / h * 2f));   // to sprite UV, y up
                    }
                }
            AddShape(points.Count > 0 ? points.ToArray() : [Vector2.Zero]);
        }
        _registered.Add((mask, variants, first));
        return first;
    }

    private void AddShape(Vector2[] points)
    {
        if (_shapeCount == MaxShapes)
            throw new InvalidOperationException($"More than {MaxShapes} sprite outlines (mask cells); raise SpriteCutouts.MaxShapes and MAX_CUTOUTS.");
        // Sides facing evenly spaced directions, each pushed out to the farthest point; each corner is where
        // two neighbouring sides meet. Kept inside the quad (the axis-facing sides are among them).
        Span<Vector2> normals = stackalloc Vector2[Corners];
        Span<float> reach = stackalloc float[Corners];
        for (int i = 0; i < Corners; ++i)
        {
            var a = MathHelper.TwoPi * i / Corners;
            normals[i] = new Vector2(MathF.Cos(a), MathF.Sin(a));
            reach[i] = float.MinValue;
            foreach (var p in points)
                reach[i] = MathF.Max(reach[i], Vector2.Dot(Vector2.Clamp(p, -Vector2.One, Vector2.One), normals[i]));
        }
        for (int i = 0; i < Corners; ++i)
        {
            int j = (i + 1) % Corners;
            // Solve n_i . c = r_i, n_j . c = r_j.
            var det = normals[i].X * normals[j].Y - normals[i].Y * normals[j].X;
            var corner = new Vector2(
                (reach[i] * normals[j].Y - reach[j] * normals[i].Y) / det,
                (normals[i].X * reach[j] - normals[j].X * reach[i]) / det);
            corner = Vector2.Clamp(corner, -Vector2.One, Vector2.One);
            var slot = _shapeCount * Corners + i;
            ref var pair = ref _table[slot / 2];
            if ((slot & 1) == 0) { pair.X = corner.X; pair.Y = corner.Y; }
            else { pair.Z = corner.X; pair.W = corner.Y; }
        }
        ++_shapeCount;
    }

    /// <summary>Creates the shared outline geometry: corner numbers 0..Corners-1, a fan of triangles.</summary>
    public void Initialize(GraphicsDevice device)
    {
        var numbers = new float[Corners];
        for (int i = 0; i < Corners; ++i)
            numbers[i] = i;
        _vertices = new VertexBuffer(device, CornerDeclaration, Corners, BufferUsage.WriteOnly);
        _vertices.SetData(numbers);
        var fan = new short[(Corners - 2) * 3];
        for (int t = 0; t < Corners - 2; ++t)
        {
            fan[t * 3] = 0;
            fan[t * 3 + 1] = (short)(t + 1);
            fan[t * 3 + 2] = (short)(t + 2);
        }
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, fan.Length, BufferUsage.WriteOnly);
        _indices.SetData(fan);
    }

    private static readonly VertexDeclaration CornerDeclaration =
        new(new VertexElement(0, VertexElementFormat.Single, VertexElementUsage.Position, 0));

    /// <summary>Draws <paramref name="instanceCount"/> sprites from the instance buffer in slot 1 of <paramref name="vertexBuffers"/>.</summary>
    public void DrawInstanced(Effect effect, VertexBufferBinding[] vertexBuffers, int instanceCount)
    {
        Debug.Assert(_vertices is not null && _indices is not null);
        var device = effect.GraphicsDevice;
        vertexBuffers[0] = new VertexBufferBinding(_vertices);
        device.SetVertexBuffers(vertexBuffers);
        device.Indices = _indices;
        var passes = effect.CurrentTechnique.Passes;
        for (int i = 0; i < passes.Count; ++i)
        {
            passes[i].Apply();
            device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, Corners - 2, instanceCount);
        }
    }

    public void Dispose()
    {
        _vertices?.Dispose();
        _indices?.Dispose();
    }
}

using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// Stand-in targets for effects that strike something: a slim post rising from the ground with a ball on
/// top, centred on each target point. Opaque scenery, lit with LitModel.fx like the campfire logs, so
/// the effects' lights play on it. The mesh is built once, procedurally; every marker is the same mesh
/// moved to its target.
/// </summary>
public sealed class TargetMarkers(Vector3[] targets) : IDisposable
{
    private const float PostRadius = 0.05f;
    private const float BallRadius = 0.16f;
    private const int Segments = 12;
    private const int Rings = 8;

    private static readonly Color PostColor = new(112, 86, 64);    // weathered wood
    private static readonly Color BallColor = new(206, 200, 188);  // pale stone

    private Effect? _effect;
    private VertexBuffer? _vertices;
    private IndexBuffer? _indices;
    private int _primitiveCount;

    /// <summary>The targets it was made with.</summary>
    public int Capacity => targets.Length;

    /// <summary>How many of the targets, from the first, are drawn.</summary>
    public int Count { get; set; } = targets.Length;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly struct MarkerVertex(Vector3 position, Vector3 normal, Color color) : IVertexType
    {
        public readonly Vector3 Position = position;
        public readonly Vector3 Normal = normal;
        public readonly Color Color = color;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.Color, 0));

        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    /// <summary>Builds the marker mesh for targets <paramref name="height"/> above the ground (load time).</summary>
    public void Initialize(GraphicsDevice device, Effect litModelEffect, float height)
    {
        _effect = litModelEffect;
        var vertices = new List<MarkerVertex>();
        var indices = new List<short>();

        // Post: an open cylinder from the ground to the ball.
        for (int s = 0; s <= Segments; ++s)
        {
            var a = MathHelper.TwoPi * s / Segments;
            var n = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            vertices.Add(new MarkerVertex(n * PostRadius, n, PostColor));
            vertices.Add(new MarkerVertex(n * PostRadius + new Vector3(0f, height, 0f), n, PostColor));
        }
        for (int s = 0; s < Segments; ++s)
        {
            var i = (short)(2 * s);
            indices.AddRange([i, (short)(i + 1), (short)(i + 2), (short)(i + 1), (short)(i + 3), (short)(i + 2)]);
        }

        // Ball: a UV sphere at the target point.
        var first = vertices.Count;
        var centre = new Vector3(0f, height, 0f);
        for (int r = 0; r <= Rings; ++r)
        {
            var polar = MathHelper.Pi * r / Rings;
            for (int s = 0; s <= Segments; ++s)
            {
                var a = MathHelper.TwoPi * s / Segments;
                var n = new Vector3(MathF.Sin(polar) * MathF.Cos(a), MathF.Cos(polar), MathF.Sin(polar) * MathF.Sin(a));
                vertices.Add(new MarkerVertex(centre + n * BallRadius, n, BallColor));
            }
        }
        for (int r = 0; r < Rings; ++r)
        {
            for (int s = 0; s < Segments; ++s)
            {
                var i = (short)(first + r * (Segments + 1) + s);
                var below = (short)(i + Segments + 1);
                indices.AddRange([i, (short)(i + 1), below, (short)(i + 1), (short)(below + 1), below]);
            }
        }

        _vertices = new VertexBuffer(device, MarkerVertex.Declaration, vertices.Count, BufferUsage.WriteOnly);
        _vertices.SetData(vertices.ToArray());
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Count, BufferUsage.WriteOnly);
        _indices.SetData(indices.ToArray());
        _primitiveCount = indices.Count / 3;
    }

    public void Draw(in SceneLighting lighting, PointLightList lights, DecalList decals, Vector3 cameraPosition, Matrix viewProjection)
    {
        if (_effect is null || _vertices is null || _indices is null)
            return;
        var device = _effect.GraphicsDevice;
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;   // winding-agnostic: the mesh is closed, so the back never shows
        lighting.Apply(_effect);
        lights.Apply(_effect);
        decals.Apply(_effect);
        _effect.Parameters["ViewProj"].SetValue(viewProjection);
        _effect.Parameters["CameraPosition"].SetValue(cameraPosition);
        device.SetVertexBuffer(_vertices);
        device.Indices = _indices;
        for (int i = 0; i < Count; ++i)
        {
            var target = targets[i];
            _effect.Parameters["World"].SetValue(Matrix.CreateTranslation(target.X, 0f, target.Z));
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _primitiveCount);
            }
        }
        device.RasterizerState = RasterizerState.CullCounterClockwise;
    }

    public void Dispose()
    {
        _vertices?.Dispose();
        _indices?.Dispose();
    }
}

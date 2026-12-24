using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// Stand-in targets for effects that strike something: a slim post rising from the ground with a ball on
/// top, centred on each target point. Opaque scenery, lit with LitModel.fx like the campfire logs, so
/// the effects' lights play on it. The mesh is built once, procedurally; every marker is the same mesh
/// moved to its target, all drawn in one instanced draw.
/// </summary>
public sealed class TargetMarkers(Vector3[] targets) : IDisposable
{
    private const float PostRadius = 0.05f;
    private const float BallRadius = 0.16f;
    private const int Segments = 12;
    private const int Rings = 8;

    private static readonly Color PostColor = new(112, 86, 64);    // weathered wood
    private static readonly Color BallColor = new(206, 200, 188);  // pale stone

    private LitModel? _mesh;
    private readonly Matrix[] _worlds = new Matrix[targets.Length];

    /// <summary>The targets it was made with.</summary>
    public int Capacity => targets.Length;

    /// <summary>Builds the marker mesh for targets <paramref name="height"/> above the ground (load time).</summary>
    public void Initialize(GraphicsDevice device, Effect litModelEffect, float height)
    {
        var vertices = new List<LitModel.Vertex>();
        var indices = new List<short>();

        // Post: an open cylinder from the ground to the ball.
        for (int s = 0; s <= Segments; ++s)
        {
            var a = MathHelper.TwoPi * s / Segments;
            var n = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            vertices.Add(new LitModel.Vertex(n * PostRadius, n, PostColor));
            vertices.Add(new LitModel.Vertex(n * PostRadius + new Vector3(0f, height, 0f), n, PostColor));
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
                vertices.Add(new LitModel.Vertex(centre + n * BallRadius, n, BallColor));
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

        _mesh = new LitModel(device, litModelEffect, [.. vertices], [.. indices.Select(i => (int)i)], targets.Length);
        for (int i = 0; i < targets.Length; ++i)
            _worlds[i] = Matrix.CreateTranslation(targets[i].X, 0f, targets[i].Z);
    }

    /// <summary>Draws the first <paramref name="count"/> targets' markers, in one draw, after <see cref="LitModel.ApplyFrame"/>.</summary>
    public void Draw(int count) =>
        // Winding-agnostic: the mesh is closed, so the back never shows.
        _mesh?.Draw(_worlds.AsSpan(0, Math.Min(count, _worlds.Length)), RasterizerState.CullNone);

    public void Dispose()
    {
        _mesh?.Dispose();
    }
}

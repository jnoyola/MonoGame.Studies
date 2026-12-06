using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Particles;

/// <summary>
/// Mesh variants for mesh particles, packed into one position-only vertex/index buffer. Each mesh
/// part of the source model becomes one variant, centred and scaled to fit a unit-diameter sphere,
/// so a particle's Size is its world size whatever units the asset was authored in.
/// </summary>
public sealed class ParticleMeshSet : IDisposable
{
    public readonly record struct Variant(int StartIndex, int PrimitiveCount);

    private ParticleMeshSet(VertexBuffer vertices, IndexBuffer indices, Variant[] variants)
    {
        Vertices = vertices;
        Indices = indices;
        Variants = variants;
    }

    public VertexBuffer Vertices { get; }
    public IndexBuffer Indices { get; }
    public Variant[] Variants { get; }

    /// <summary>Reads positions from any vertex layout (load-time only; allocates).</summary>
    public static ParticleMeshSet FromModel(GraphicsDevice device, Model model)
    {
        var bones = new Matrix[model.Bones.Count];
        model.CopyAbsoluteBoneTransformsTo(bones);

        var positions = new List<Vector3>();
        var indices = new List<int>();
        var variants = new List<Variant>();
        foreach (var mesh in model.Meshes)
        {
            var transform = bones[mesh.ParentBone.Index];
            foreach (var part in mesh.MeshParts)
            {
                var local = ReadPositions(part, transform);
                var partIndices = ReadIndices(part);

                // Normalize: centre on the bounding box, scale the bounding sphere to radius 0.5.
                var box = BoundingBox.CreateFromPoints(local);
                var centre = (box.Min + box.Max) * 0.5f;
                var radius = 0f;
                foreach (var p in local)
                    radius = MathF.Max(radius, Vector3.Distance(p, centre));
                var scale = radius > 0f ? 0.5f / radius : 1f;

                var baseVertex = positions.Count;
                foreach (var p in local)
                    positions.Add((p - centre) * scale);
                variants.Add(new Variant(indices.Count, partIndices.Length / 3));
                foreach (var i in partIndices)
                    indices.Add(baseVertex + i);
            }
        }

        var vb = new VertexBuffer(device, typeof(VertexPosition), positions.Count, BufferUsage.WriteOnly);
        vb.SetData(positions.Select(p => new VertexPosition(p)).ToArray());
        var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Count, BufferUsage.WriteOnly);
        ib.SetData(indices.ToArray());
        return new ParticleMeshSet(vb, ib, variants.ToArray());
    }

    private static Vector3[] ReadPositions(ModelMeshPart part, Matrix transform)
    {
        var declaration = part.VertexBuffer.VertexDeclaration;
        var stride = declaration.VertexStride;
        var element = declaration.GetVertexElements().First(e => e.VertexElementUsage == VertexElementUsage.Position);
        var bytes = new byte[part.NumVertices * stride];
        part.VertexBuffer.GetData(part.VertexOffset * stride, bytes, 0, bytes.Length);
        var result = new Vector3[part.NumVertices];
        for (int v = 0; v < result.Length; ++v)
        {
            var o = v * stride + element.Offset;
            var p = new Vector3(BitConverter.ToSingle(bytes, o), BitConverter.ToSingle(bytes, o + 4), BitConverter.ToSingle(bytes, o + 8));
            result[v] = Vector3.Transform(p, transform);
        }
        return result;
    }

    private static int[] ReadIndices(ModelMeshPart part)
    {
        var count = part.PrimitiveCount * 3;
        var result = new int[count];
        if (part.IndexBuffer.IndexElementSize == IndexElementSize.SixteenBits)
        {
            var shorts = new short[count];
            part.IndexBuffer.GetData(part.StartIndex * 2, shorts, 0, count);
            for (int i = 0; i < count; ++i)
                result[i] = (ushort)shorts[i];
        }
        else
        {
            part.IndexBuffer.GetData(part.StartIndex * 4, result, 0, count);
        }
        return result;
    }

    public void Dispose()
    {
        Vertices.Dispose();
        Indices.Dispose();
    }
}

/// <summary>Per-instance data for <c>MeshParticle.fx</c>.</summary>
public struct MeshParticleVertex : IVertexType
{
    public static readonly VertexDeclaration VertexDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(28, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(40, VertexElementFormat.Color, VertexElementUsage.Color, 0)
    );

    readonly VertexDeclaration IVertexType.VertexDeclaration => VertexDeclaration;

    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public Color Color;
}

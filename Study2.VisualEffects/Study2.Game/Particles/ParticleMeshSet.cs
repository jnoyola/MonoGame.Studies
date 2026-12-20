using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Particles;

/// <summary>
/// Mesh variants for mesh particles. Each mesh part of the source model becomes one variant, centred and
/// scaled to fit a unit-diameter sphere, so a particle's Size is its world size whatever units the asset
/// was authored in. One instanced draw covers every variant (vertex pulling): the variants' positions go
/// to the shader as a constant array, and each triangle corner of the draw holds, per variant, which
/// position it is; the vertex shader picks its instance's variant. Each instance draws as many corners as
/// the largest variant has, the smaller ones padded with zero-area triangles (MeshParticle.fx).
/// </summary>
public sealed class ParticleMeshSet : IDisposable
{
    /// <summary>Positions of all the variants together, at most (MeshParticle.fx MAX_MESH_POSITIONS).</summary>
    public const int MaxPositions = 160;
    /// <summary>Variants of one set, at most: the corner's position numbers are four Byte4s.</summary>
    public const int MaxVariants = 16;

    private ParticleMeshSet(VertexBuffer corners, IndexBuffer indices, Vector4[] positions, int variantCount, int primitiveCount)
    {
        Corners = corners;
        Indices = indices;
        Positions = positions;
        VariantCount = variantCount;
        PrimitiveCount = primitiveCount;
    }

    /// <summary>Per triangle corner, its position's number in each variant (<see cref="MeshCornerVertex"/>).</summary>
    public VertexBuffer Corners { get; }
    public IndexBuffer Indices { get; }
    /// <summary>Every variant's welded positions (xyz); number 0 is the origin, for padding corners.</summary>
    public Vector4[] Positions { get; }
    public int VariantCount { get; }
    /// <summary>Triangles one instance draws: the largest variant's.</summary>
    public int PrimitiveCount { get; }

    /// <summary>Reads positions from any vertex layout (load-time only; allocates).</summary>
    public static ParticleMeshSet FromModel(GraphicsDevice device, Model model)
    {
        var bones = new Matrix[model.Bones.Count];
        model.CopyAbsoluteBoneTransformsTo(bones);

        var positions = new List<Vector4> { Vector4.Zero };
        var variants = new List<int[]>();   // each variant's corners, as numbers into positions
        foreach (var mesh in model.Meshes)
        {
            var transform = bones[mesh.ParentBone.Index];
            foreach (var part in mesh.MeshParts)
            {
                var (local, partIndices) = Weld(ReadPositions(part, transform), ReadIndices(part));

                // Normalize: centre on the bounding box, scale the bounding sphere to radius 0.5.
                var box = BoundingBox.CreateFromPoints(local);
                var centre = (box.Min + box.Max) * 0.5f;
                var radius = 0f;
                foreach (var p in local)
                    radius = MathF.Max(radius, Vector3.Distance(p, centre));
                var scale = radius > 0f ? 0.5f / radius : 1f;

                var first = positions.Count;
                foreach (var p in local)
                    positions.Add(new Vector4((p - centre) * scale, 0f));
                variants.Add(partIndices.Select(i => first + i).ToArray());
            }
        }
        if (positions.Count > MaxPositions || variants.Count > MaxVariants)
            throw new InvalidOperationException(
                $"Particle mesh has {variants.Count} parts and {positions.Count} distinct positions; at most {MaxVariants} and {MaxPositions}.");

        var cornerCount = variants.Max(v => v.Length);
        var corners = new MeshCornerVertex[cornerCount];
        Span<byte> numbers = stackalloc byte[MaxVariants];
        for (int c = 0; c < cornerCount; ++c)
        {
            numbers.Clear();   // past a variant's last corner: the origin
            for (int v = 0; v < variants.Count; ++v)
                if (c < variants[v].Length)
                    numbers[v] = (byte)variants[v][c];
            corners[c] = new MeshCornerVertex(numbers);
        }
        var vb = new VertexBuffer(device, typeof(MeshCornerVertex), cornerCount, BufferUsage.WriteOnly);
        vb.SetData(corners);
        var ib = new IndexBuffer(device, IndexElementSize.SixteenBits, cornerCount, BufferUsage.WriteOnly);
        ib.SetData(Enumerable.Range(0, cornerCount).Select(c => (short)c).ToArray());
        return new ParticleMeshSet(vb, ib, positions.ToArray(), variants.Count, cornerCount / 3);
    }

    /// <summary>
    /// Merges vertices at the same position: exporters split vertices per face for normals and UVs, which
    /// a position-only mesh doesn't keep (facet normals come from derivatives in the shader), so welding
    /// loses nothing and fits more variants in the position array (cf. meshoptimizer's index generation).
    /// </summary>
    // TODO: move the weld (and the whole particle-mesh build: normalizing, corner tables) into a content
    // processor, so it runs once at content build time and the game loads ready-made data (cf. Unity's
    // "Weld Vertices" import setting). Fold into the effect-assets-in-the-Content-builder work after 2.4.
    private static (Vector3[] Positions, int[] Indices) Weld(Vector3[] positions, int[] indices)
    {
        var unique = new List<Vector3>();
        var lookup = new Dictionary<Vector3, int>();
        var remap = new int[positions.Length];
        for (int v = 0; v < positions.Length; ++v)
        {
            if (!lookup.TryGetValue(positions[v], out var index))
            {
                lookup[positions[v]] = index = unique.Count;
                unique.Add(positions[v]);
            }
            remap[v] = index;
        }
        var welded = new int[indices.Length];
        for (int i = 0; i < indices.Length; ++i)
            welded[i] = remap[indices[i]];
        return (unique.ToArray(), welded);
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
        Corners.Dispose();
        Indices.Dispose();
    }
}

/// <summary>A triangle corner for <c>MeshParticle.fx</c>: its position's number in each of up to 16 variants.</summary>
public readonly struct MeshCornerVertex : IVertexType
{
    public static readonly VertexDeclaration VertexDeclaration = new(
        new VertexElement(0, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
        new VertexElement(4, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 1),
        new VertexElement(8, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 2),
        new VertexElement(12, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 3)
    );

    readonly VertexDeclaration IVertexType.VertexDeclaration => VertexDeclaration;

    public readonly uint Variants0To3, Variants4To7, Variants8To11, Variants12To15;

    public MeshCornerVertex(ReadOnlySpan<byte> numbers)
    {
        Variants0To3 = Pack(numbers, 0);
        Variants4To7 = Pack(numbers, 4);
        Variants8To11 = Pack(numbers, 8);
        Variants12To15 = Pack(numbers, 12);
    }

    private static uint Pack(ReadOnlySpan<byte> n, int i) => (uint)(n[i] | n[i + 1] << 8 | n[i + 2] << 16 | n[i + 3] << 24);
}

/// <summary>Per-instance data for <c>MeshParticle.fx</c>.</summary>
public struct MeshParticleVertex : IVertexType
{
    public static readonly VertexDeclaration VertexDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(28, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(40, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(44, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 3)
    );

    readonly VertexDeclaration IVertexType.VertexDeclaration => VertexDeclaration;

    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public Color Color;
    /// <summary>Which of the mesh set's variants this instance shows.</summary>
    public float Variant;
}

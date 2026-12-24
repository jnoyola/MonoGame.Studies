using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// An opaque, vertex-coloured mesh lit with LitModel.fx (the scene light, the effects' point lights and
/// decals, like the ground), drawn instanced: every copy of it in a frame is one draw, each copy's world
/// transform a per-instance vertex. The mesh is baked at load into one vertex and index buffer (a
/// <see cref="Model"/>'s parts with their bone transforms applied), so copies differ only by the instance
/// transform. Repeated props drawn this way are Unity's GPU instancing and Unreal's instanced static meshes.
/// No per-frame allocation.
/// </summary>
public sealed class LitModel : IDisposable
{
    /// <summary>A mesh vertex: what LitModel.fx reads.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct Vertex(Vector3 position, Vector3 normal, Color color) : IVertexType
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

    /// <summary>A copy's world transform: the affine matrix's first three columns (the fourth is 0, 0, 0, 1).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Instance : IVertexType
    {
        public Vector4 Column0, Column1, Column2;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 5),
            new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 6),
            new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 7));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private readonly Effect _effect;
    private readonly VertexBuffer _vertices;
    private readonly IndexBuffer _indices;
    private readonly int _primitiveCount;
    private readonly Instance[] _instances;
    private readonly DynamicVertexBuffer _instanceBuffer;
    private readonly VertexBufferBinding[] _bindings = new VertexBufferBinding[2];

    /// <summary>A mesh of triangles (load time only), drawn up to <paramref name="capacity"/> times a draw.</summary>
    public LitModel(GraphicsDevice device, Effect effect, Vertex[] vertices, int[] indices, int capacity)
    {
        _effect = effect;
        _vertices = new VertexBuffer(device, Vertex.Declaration, vertices.Length, BufferUsage.WriteOnly);
        _vertices.SetData(vertices);
        if (vertices.Length <= ushort.MaxValue + 1)
        {
            _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
            _indices.SetData(Array.ConvertAll(indices, i => (short)i));
        }
        else
        {
            _indices = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
            _indices.SetData(indices);
        }
        _primitiveCount = indices.Length / 3;
        _instances = new Instance[Math.Max(capacity, 1)];
        _instanceBuffer = new DynamicVertexBuffer(device, Instance.Declaration, _instances.Length, BufferUsage.WriteOnly);
        _bindings[0] = new VertexBufferBinding(_vertices);
        _bindings[1] = new VertexBufferBinding(_instanceBuffer, 0, 1);
    }

    /// <summary>
    /// Bakes <paramref name="model"/>'s parts into one mesh, each under its bone's absolute transform (load
    /// time only; allocates). Vertices without a colour are white.
    /// </summary>
    public static LitModel FromModel(GraphicsDevice device, Effect effect, Model model, int capacity)
    {
        var bones = new Matrix[model.Bones.Count];
        model.CopyAbsoluteBoneTransformsTo(bones);
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        foreach (var mesh in model.Meshes)
        {
            var bone = bones[mesh.ParentBone.Index];
            foreach (var part in mesh.MeshParts)
            {
                var baseVertex = vertices.Count;
                ReadVertices(part, bone, vertices);
                foreach (var i in ReadIndices(part))
                    indices.Add(baseVertex + i);
            }
        }
        return new LitModel(device, effect, [.. vertices], [.. indices], capacity);
    }

    /// <summary>The most copies one draw takes.</summary>
    public int Capacity => _instances.Length;

    /// <summary>Sets what every lit model drawn this frame shares, once, before their draws.</summary>
    public static void ApplyFrame(Effect effect, in SceneLighting lighting, PointLightTextures lights, DecalTextures decals,
        Vector3 cameraPosition, Matrix viewProjection)
    {
        lighting.Apply(effect);
        lights.Apply(effect);
        decals.Apply(effect);
        effect.Parameters["ViewProj"].SetValue(viewProjection);
        effect.Parameters["CameraPosition"].SetValue(cameraPosition);
    }

    /// <summary>
    /// Draws a copy at each of <paramref name="worlds"/> (up to <see cref="Capacity"/>; affine, uniform
    /// scale), opaque and writing depth, after <see cref="ApplyFrame"/>. A null
    /// <paramref name="rasterizer"/> keeps the device's.
    /// </summary>
    public void Draw(ReadOnlySpan<Matrix> worlds, RasterizerState? rasterizer = null)
    {
        var count = Math.Min(worlds.Length, _instances.Length);
        if (count == 0)
            return;
        for (int i = 0; i < count; ++i)
        {
            ref readonly var w = ref worlds[i];
            _instances[i] = new Instance
            {
                Column0 = new Vector4(w.M11, w.M21, w.M31, w.M41),
                Column1 = new Vector4(w.M12, w.M22, w.M32, w.M42),
                Column2 = new Vector4(w.M13, w.M23, w.M33, w.M43),
            };
        }
        _instanceBuffer.SetData(_instances, 0, count, SetDataOptions.Discard);

        var device = _effect.GraphicsDevice;
        var previousRasterizer = device.RasterizerState;
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        if (rasterizer is not null)
            device.RasterizerState = rasterizer;
        device.SetVertexBuffers(_bindings);
        device.Indices = _indices;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0, _primitiveCount, count);
        }
        device.RasterizerState = previousRasterizer;
    }

    private static void ReadVertices(ModelMeshPart part, Matrix bone, List<Vertex> output)
    {
        var declaration = part.VertexBuffer.VertexDeclaration;
        var stride = declaration.VertexStride;
        var elements = declaration.GetVertexElements();
        var position = elements.First(e => e.VertexElementUsage == VertexElementUsage.Position);
        var normal = elements.First(e => e.VertexElementUsage == VertexElementUsage.Normal);
        var color = elements.FirstOrDefault(e => e.VertexElementUsage == VertexElementUsage.Color && e.UsageIndex == 0);
        var hasColor = color.VertexElementUsage == VertexElementUsage.Color;
        var bytes = new byte[part.NumVertices * stride];
        part.VertexBuffer.GetData(part.VertexOffset * stride, bytes, 0, bytes.Length);
        for (int v = 0; v < part.NumVertices; ++v)
        {
            var o = v * stride;
            var p = Vector3.Transform(ReadVector3(bytes, o + position.Offset), bone);
            var n = Vector3.Normalize(Vector3.TransformNormal(ReadVector3(bytes, o + normal.Offset), bone));
            var c = !hasColor ? Color.White
                : color.VertexElementFormat == VertexElementFormat.Color
                    ? new Color(bytes[o + color.Offset], bytes[o + color.Offset + 1], bytes[o + color.Offset + 2], bytes[o + color.Offset + 3])
                : color.VertexElementFormat == VertexElementFormat.Vector4
                    ? new Color(new Vector4(ReadVector3(bytes, o + color.Offset), BitConverter.ToSingle(bytes, o + color.Offset + 12)))
                : new Color(ReadVector3(bytes, o + color.Offset));
            output.Add(new Vertex(p, n, c));
        }
    }

    private static Vector3 ReadVector3(byte[] bytes, int offset) =>
        new(BitConverter.ToSingle(bytes, offset), BitConverter.ToSingle(bytes, offset + 4), BitConverter.ToSingle(bytes, offset + 8));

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
        _vertices.Dispose();
        _indices.Dispose();
        _instanceBuffer.Dispose();
    }
}

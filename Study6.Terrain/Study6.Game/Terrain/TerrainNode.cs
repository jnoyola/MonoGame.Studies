using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Threading;

namespace Study6.Game.Terrain;

/// <summary>Sizes shared by every landscape node.</summary>
public static class NodeLayout
{
    /// <summary>Quads along a node's side, at every level.</summary>
    public const int Quads = 64;
    public const int Vertices = Quads + 1;
    /// <summary>Map texels per quad: lighting and materials keep detail the mesh drops.</summary>
    public const int TexelsPerQuad = 2;
    /// <summary>A node's maps hold its samples and one more all round, so filtering at the edge has its neighbour.</summary>
    public const int MapSize = Quads * TexelsPerQuad + 3;
    /// <summary>Grid vertices, then a skirt of the four edges again.</summary>
    public const int MeshVertices = Vertices * Vertices + Vertices * 4;
}

/// <summary>A node vertex's own data; its place in the grid is in a buffer all nodes share.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct NodeVertex
{
    public float Height;
    /// <summary>Height of the next coarser level's surface here: what the vertex settles to before its node is replaced.</summary>
    public float CoarseHeight;
    public float Water;
    /// <summary>Distance to the sea's coast, positive on the water, and the direction it grows in: how breakers run.</summary>
    public Vector3 Coast;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2));
}

/// <summary>A texel of a node's three maps, sent as vertices (see <see cref="NodeUploader"/>).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct NodeTexel
{
    /// <summary>Normal X and Z, openness (0 marks a hole), and the depth of water, as a square root.</summary>
    public Color Shape;
    /// <summary>Weights of the first and last four surfaces.</summary>
    public Color WeightsA, WeightsB;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(4, VertexElementFormat.Color, VertexElementUsage.Color, 1),
        new VertexElement(8, VertexElementFormat.Color, VertexElementUsage.Color, 2));
}

/// <summary>
/// Builds one node's vertices and maps on a background thread. Pooled: its arrays are reused.
/// </summary>
public sealed class NodeBuild(TerrainWorld world) : IBackgroundJob
{
    public const float DeepestWater = 40f;

    private readonly TerrainBlock _block = new();
    public readonly NodeVertex[] Mesh = new NodeVertex[NodeLayout.MeshVertices];
    public readonly NodeTexel[] Texels = new NodeTexel[NodeLayout.MapSize * NodeLayout.MapSize];
    public TerrainNode? Node;
    public int Version;
    public float MinHeight, MaxHeight, WaterLevel;
    public bool HasWater, HasHoles;
    private volatile bool _done;
    public bool Done => _done;

    public void Begin(TerrainNode node)
    {
        Node = node;
        Version = node.Version;
        _done = false;
    }

    public void Run()
    {
        try
        {
            Build();
        }
        finally
        {
            _done = true;
        }
    }

    private void Build()
    {
        const int size = NodeLayout.MapSize;
        const int n = NodeLayout.Vertices;
        const int step = NodeLayout.TexelsPerQuad;
        var node = Node!;
        var spacing = node.Size / NodeLayout.Quads / step;
        world.Build(_block, node.X - spacing, node.Z - spacing, spacing, size);
        var height = _block.Height;

        MinHeight = float.MaxValue;
        MaxHeight = float.MinValue;
        HasWater = false;
        HasHoles = _block.HasHoles;
        WaterLevel = float.MinValue;
        for (int z = 0; z < n; ++z)
        {
            for (int x = 0; x < n; ++x)
            {
                var i = (z * step + 1) * size + x * step + 1;
                var h = height[i];
                MinHeight = MathF.Min(MinHeight, h);
                MaxHeight = MathF.Max(MaxHeight, h);

                // The coarser mesh keeps every second vertex; between them it runs straight along its edges and
                // its quads' diagonal (which leans the same way as here).
                int ox = (x & 1) * step, oz = (z & 1) * step * size;
                var coarse = ox == 0 && oz == 0 ? h : (height[i - ox - oz] + height[i + ox + oz]) * 0.5f;

                var level = _block.Water[i];
                var wet = level > TerrainBlock.Dry;
                if (wet && level > h)
                {
                    HasWater = true;
                    WaterLevel = MathF.Max(WaterLevel, level);
                }
                ref var vertex = ref Mesh[z * n + x];
                vertex.Height = h;
                vertex.CoarseHeight = coarse;
                vertex.Water = wet ? level : h - 2f;
                vertex.Coast = world.Map.CoastAt(node.X + x * spacing * step, node.Z + z * spacing * step);
            }
        }
        var skirt = n * n;
        for (int k = 0; k < n; ++k)
        {
            Mesh[skirt + k] = Mesh[k];
            Mesh[skirt + n + k] = Mesh[(n - 1) * n + k];
            Mesh[skirt + 2 * n + k] = Mesh[k * n];
            Mesh[skirt + 3 * n + k] = Mesh[k * n + n - 1];
        }

        Span<float> weights = stackalloc float[Surface.Count];
        for (int z = 0; z < size; ++z)
        {
            int up = z > 0 ? size : 0, down = z < size - 1 ? size : 0;
            for (int x = 0; x < size; ++x)
            {
                var i = z * size + x;
                int left = x > 0 ? 1 : 0, right = x < size - 1 ? 1 : 0;
                var h = height[i];
                var dx = (height[i + right] - height[i - left]) / ((left + right) * spacing);
                var dz = (height[i + down] - height[i - up]) / ((up + down) / size * spacing);
                var slope = MathF.Sqrt(dx * dx + dz * dz);
                var inverse = 1f / MathF.Sqrt(1f + slope * slope);

                // How far the ground curves up around the point: creases gather shade.
                var bowl = (height[i + right] + height[i - left] + height[i + down] + height[i - up]) * 0.25f - h;
                var open = Math.Clamp(1f - bowl / spacing * 1.1f, 0.35f, 1f);

                world.Surfaces.Weigh(_block, i, _block.X(x), _block.Z(z), slope, weights);
                var depth = _block.Water[i] - h;
                ref var texel = ref Texels[i];
                texel.Shape = new Color(
                    ToByte(-dx * inverse * 0.5f + 0.5f), ToByte(-dz * inverse * 0.5f + 0.5f),
                    _block.Hole[i] ? (byte)0 : ToByte(open),
                    depth > 0f ? ToByte(MathF.Sqrt(MathF.Min(1f, depth / DeepestWater))) : (byte)0);
                texel.WeightsA = new Color(ToByte(weights[0]), ToByte(weights[1]), ToByte(weights[2]), ToByte(weights[3]));
                texel.WeightsB = new Color(ToByte(weights[4]), ToByte(weights[5]), ToByte(weights[6]), ToByte(weights[7]));
            }
        }
    }

    private static byte ToByte(float value) => (byte)(Math.Clamp(value, 0f, 1f) * 255f + 0.5f);
}

/// <summary>A node's memory on the GPU, handed from node to node as the camera moves.</summary>
public sealed class NodeSlot : IDisposable
{
    public readonly DynamicVertexBuffer Mesh;
    public readonly RenderTarget2D Shape, WeightsA, WeightsB;
    public readonly RenderTargetBinding[] Targets;
    public readonly VertexBufferBinding[] Streams = new VertexBufferBinding[2];

    public NodeSlot(GraphicsDevice device, VertexBuffer grid)
    {
        Mesh = new DynamicVertexBuffer(device, NodeVertex.Declaration, NodeLayout.MeshVertices, BufferUsage.WriteOnly);
        Shape = Map(device);
        WeightsA = Map(device);
        WeightsB = Map(device);
        Targets = [new(Shape), new(WeightsA), new(WeightsB)];
        Streams[0] = new VertexBufferBinding(grid);
        Streams[1] = new VertexBufferBinding(Mesh);
    }

    private static RenderTarget2D Map(GraphicsDevice device) => new(device, NodeLayout.MapSize, NodeLayout.MapSize,
        true, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

    public void Dispose()
    {
        Mesh.Dispose();
        Shape.Dispose();
        WeightsA.Dispose();
        WeightsB.Dispose();
    }
}

/// <summary>A square of the landscape at one level of detail: level 0 is the finest.</summary>
public sealed class TerrainNode(int level, float x, float z, float size)
{
    public readonly int Level = level;
    public readonly float X = x, Z = z, Size = size;
    public TerrainNode[]? Children;
    public NodeSlot? Slot;
    /// <summary>Counts edits under this node; the one its slot was built from.</summary>
    public int Version, BuiltVersion;
    /// <summary>From the camera, when last drawn.</summary>
    public float Distance;
    public bool Building;
    public int LastUsed;
    public float MinHeight, MaxHeight, WaterLevel;
    public bool HasWater, HasHoles;

    public bool Ready => Slot is not null;
    public bool Stale => Slot is null || BuiltVersion != Version;

    /// <summary>The four nodes one level finer; made on first need.</summary>
    public TerrainNode[] Split()
    {
        if (Children is not null)
            return Children;
        var half = Size * 0.5f;
        Children =
        [
            new(Level - 1, X, Z, half), new(Level - 1, X + half, Z, half),
            new(Level - 1, X, Z + half, half), new(Level - 1, X + half, Z + half, half),
        ];
        return Children;
    }

    public float DistanceTo(Vector3 point)
    {
        var dx = MathF.Max(0f, MathF.Max(X - point.X, point.X - X - Size));
        var dz = MathF.Max(0f, MathF.Max(Z - point.Z, point.Z - Z - Size));
        var dy = MathF.Max(0f, MathF.Max(MinHeight - point.Y, point.Y - MaxHeight));
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

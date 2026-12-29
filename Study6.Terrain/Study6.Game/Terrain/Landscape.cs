using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Threading;

namespace Study6.Game.Terrain;

/// <summary>
/// The drawn ground: a quadtree of equal grids, small ones near the camera and each level out twice the
/// size, so detail on screen stays even from the character's feet to the horizon. Vertices settle onto the
/// next coarser surface before their node is replaced (Strugar, "Continuous Distance-Dependent Level of
/// Detail for Rendering Heightmaps", 2010), so levels change with no pop and no cracks. Nodes are built
/// in the background; until all four children of a node are ready, the node itself stands in for them.
/// </summary>
public sealed class Landscape : IDisposable
{
    /// <summary>A node splits when the camera is nearer than this many times its size.</summary>
    public const float SplitRange = 2.5f;
    /// <summary>Share of a level's range at which its vertices begin to settle.</summary>
    public const float MorphStart = 0.8f;
    private const int MaxInFlight = 24;
    private const int UploadsPerFrame = 3;

    private readonly GraphicsDevice _device;
    private readonly TerrainWorld _world;
    private readonly JobQueue _jobs;
    private readonly NodeUploader _uploader;
    private readonly VertexBuffer _grid;
    private readonly TerrainNode _root;
    private readonly List<TerrainNode> _wanted = [];
    private readonly List<TerrainNode> _resident = [];
    private readonly Stack<NodeSlot> _freeSlots = new();
    private readonly Stack<NodeBuild> _freeBuilds = new();
    private readonly List<NodeBuild> _building = [];
    private Comparison<TerrainNode>? _urgency;
    private Vector3 _eye;
    private int _frame;

    /// <summary>The mesh every node is drawn with: its grid, and the skirt that hides hairline gaps.</summary>
    public readonly IndexBuffer Indices;
    /// <summary>Triangles of the grid alone, first in <see cref="Indices"/>, for water.</summary>
    public const int GridTriangles = NodeLayout.Quads * NodeLayout.Quads * 2;
    public readonly int Triangles;
    /// <summary>Every other vertex of the grid: a quarter of the triangles, for shadow maps and distant water.</summary>
    public readonly IndexBuffer CoarseIndices;
    public const int CoarseTriangles = GridTriangles / 4;

    /// <summary>The nodes that make up the ground this frame, whichever way the camera looks.</summary>
    public readonly List<TerrainNode> Active = [];
    /// <summary>Metres across the whole quadtree, centred on the world.</summary>
    public float Size => _root.Size;
    public VertexBufferBinding GridStream => new(_grid);
    public int ResidentNodes => _resident.Count;
    public int NodesInFlight => _building.Count;
    /// <summary>Every node the camera needs is in place.</summary>
    public bool Settled { get; private set; }
    /// <summary>Stops choosing nodes, to fly around and look at the last choice.</summary>
    public bool Frozen;
    /// <summary>Behind a loading screen: uploads as fast as nodes are built.</summary>
    public bool Hurry;

    public Landscape(GraphicsDevice device, TerrainWorld world, JobQueue jobs, Effect mapWrite)
    {
        _device = device;
        _world = world;
        _jobs = jobs;
        _uploader = new NodeUploader(device, mapWrite);

        // The root holds the world with sea all round it.
        var size = NodeLayout.Quads * world.Spacing;
        var level = 0;
        while (size < world.Recipe.WorldSize * 1.5f)
        {
            size *= 2f;
            ++level;
        }
        _root = new TerrainNode(level, -size * 0.5f, -size * 0.5f, size) { MinHeight = -50f, MaxHeight = world.Recipe.PeakHeight };

        const int n = NodeLayout.Vertices;
        const int q = NodeLayout.Quads;
        var vertices = new VertexPosition[NodeLayout.MeshVertices];
        for (int z = 0; z < n; ++z)
        {
            for (int x = 0; x < n; ++x)
                vertices[z * n + x] = new VertexPosition(new Vector3(x / (float)q, 0f, z / (float)q));
        }
        var indices = new ushort[q * q * 6 + q * 4 * 6];
        var i = 0;
        for (int z = 0; z < q; ++z)
        {
            for (int x = 0; x < q; ++x)
            {
                var a = z * n + x;
                Triangle(a, a + 1, a + n + 1);
                Triangle(a, a + n + 1, a + n);
            }
        }
        for (int side = 0; side < 4; ++side)
        {
            for (int k = 0; k < n; ++k)
            {
                var edge = side switch { 0 => k, 1 => (n - 1) * n + k, 2 => k * n, _ => k * n + n - 1 };
                var skirt = n * n + side * n + k;
                vertices[skirt] = vertices[edge];
                vertices[skirt].Position.Y = 1f;   // marks it as hanging down
                if (k == q)
                    continue;
                var next = side < 2 ? edge + 1 : edge + n;
                // Facing away from the node.
                if (side is 0 or 3)
                {
                    Triangle(edge, skirt, next);
                    Triangle(next, skirt, skirt + 1);
                }
                else
                {
                    Triangle(edge, next, skirt);
                    Triangle(next, skirt + 1, skirt);
                }
            }
        }
        void Triangle(int a, int b, int c)
        {
            indices[i++] = (ushort)a;
            indices[i++] = (ushort)b;
            indices[i++] = (ushort)c;
        }
        Triangles = indices.Length / 3;
        _grid = new VertexBuffer(device, VertexPosition.VertexDeclaration, vertices.Length, BufferUsage.WriteOnly);
        _grid.SetData(vertices);
        Indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        Indices.SetData(indices);

        var coarse = new ushort[CoarseTriangles * 3];
        i = 0;
        for (int z = 0; z < q; z += 2)
        {
            for (int x = 0; x < q; x += 2)
            {
                int a = z * n + x, d = a + 2 * n + 2;
                ReadOnlySpan<int> quad = [a, a + 2, d, a, d, a + 2 * n];
                foreach (var corner in quad)
                    coarse[i++] = (ushort)corner;
            }
        }
        CoarseIndices = new IndexBuffer(device, IndexElementSize.SixteenBits, coarse.Length, BufferUsage.WriteOnly);
        CoarseIndices.SetData(coarse);
    }

    /// <summary>
    /// Chooses the frame's nodes, uploads a few that were finished and requests what is missing, coarse
    /// before fine and near before far. Uploading leaves render targets bound.
    /// </summary>
    public void Update(Vector3 eye, bool wait = false)
    {
        ++_frame;
        if (!Frozen)
            _eye = eye;
        Finish(wait);
        Choose();
        while (wait && !Settled)
        {
            Finish(true);
            Choose();
        }
    }

    private void Choose()
    {
        _wanted.Clear();
        Active.Clear();
        Want(_root);
        if (_root.Ready)
            Visit(_root);
        Settled = _wanted.Count == 0 && _building.Count == 0;
        if (_wanted.Count == 0)
            return;
        _wanted.Sort(_urgency ??= (a, b) =>
        {
            // A missing node leaves the ground coarse; a stale one is an edit someone is watching: both by
            // level first, so there is always something to stand in, but edits near the camera at once.
            var order = (b.Ready ? 1 : 0).CompareTo(a.Ready ? 1 : 0);
            if (order == 0)
                order = a.Ready ? a.Level.CompareTo(b.Level) : b.Level.CompareTo(a.Level);
            return order != 0 ? order : a.DistanceTo(_eye).CompareTo(b.DistanceTo(_eye));
        });
        for (int i = 0; i < _wanted.Count && _building.Count < MaxInFlight; ++i)
        {
            var node = _wanted[i];
            var build = _freeBuilds.Count > 0 ? _freeBuilds.Pop() : new NodeBuild(_world);
            build.Begin(node);
            node.Building = true;
            _building.Add(build);
            _jobs.Add(build);
        }
    }

    private void Want(TerrainNode node)
    {
        node.LastUsed = _frame;
        if (node.Stale && !node.Building)
            _wanted.Add(node);
    }

    private void Visit(TerrainNode node)
    {
        if (node.Level > 0 && node.DistanceTo(_eye) < node.Size * SplitRange)
        {
            var children = node.Split();
            var ready = true;
            foreach (var child in children)
            {
                if (!child.Ready)
                {
                    // Until its own heights are known, its parent's bound them.
                    child.MinHeight = node.MinHeight;
                    child.MaxHeight = node.MaxHeight;
                }
                Want(child);
                ready &= child.Ready;
            }
            if (ready)
            {
                foreach (var child in children)
                    Visit(child);
                return;
            }
        }
        Active.Add(node);
    }

    private void Finish(bool wait)
    {
        if (wait)
            _jobs.Wait();
        var uploads = 0;
        for (int i = 0; i < _building.Count;)
        {
            var build = _building[i];
            if (!build.Done || (!wait && uploads >= (Hurry ? MaxInFlight : UploadsPerFrame)))
            {
                ++i;
                continue;
            }
            var node = build.Node!;
            if (node.Slot is null)
            {
                node.Slot = TakeSlot();
                _resident.Add(node);
            }
            _uploader.Upload(build, node.Slot);
            node.Building = false;
            node.BuiltVersion = build.Version;
            node.MinHeight = build.MinHeight;
            node.MaxHeight = build.MaxHeight;
            node.WaterLevel = build.WaterLevel;
            node.HasWater = build.HasWater;
            node.HasHoles = build.HasHoles;
            ++uploads;
            build.Node = null;
            _freeBuilds.Push(build);
            _building.RemoveAt(i);
        }
    }

    /// <summary>A free slot; one from a node not needed for a while once enough are held; or a new one.</summary>
    private NodeSlot TakeSlot()
    {
        if (_freeSlots.Count > 0)
            return _freeSlots.Pop();
        const int keep = 320;
        if (_resident.Count >= keep)
        {
            var oldest = -1;
            for (int i = 0; i < _resident.Count; ++i)
            {
                if (_resident[i].LastUsed < _frame - 30 && !_resident[i].Building
                    && (oldest < 0 || _resident[i].LastUsed < _resident[oldest].LastUsed))
                    oldest = i;
            }
            if (oldest >= 0)
            {
                var slot = _resident[oldest].Slot!;
                _resident[oldest].Slot = null;
                _resident[oldest] = _resident[^1];
                _resident.RemoveAt(_resident.Count - 1);
                return slot;
            }
        }
        return new NodeSlot(_device, _grid);
    }

    /// <summary>Marks everything over a changed area to be built again; what is shown stays until then.</summary>
    public void Invalidate(Rectangle area) => Invalidate(_root, area);

    private static void Invalidate(TerrainNode node, Rectangle area)
    {
        // A node also reads a texel past its edge.
        var margin = node.Size / NodeLayout.Quads;
        if (area.Right < node.X - margin || area.Left > node.X + node.Size + margin
            || area.Bottom < node.Z - margin || area.Top > node.Z + node.Size + margin)
            return;
        ++node.Version;
        if (node.Children is null)
            return;
        foreach (var child in node.Children)
            Invalidate(child, area);
    }

    /// <summary>Where a level's vertices start settling, and one over the distance they take.</summary>
    public static Vector2 MorphRange(TerrainNode node)
    {
        var end = node.Size * 2f * SplitRange;
        return new Vector2(end * MorphStart, 1f / (end * (1f - MorphStart)));
    }

    public void Dispose()
    {
        _jobs.Wait();
        foreach (var node in _resident)
            node.Slot!.Dispose();
        foreach (var slot in _freeSlots)
            slot.Dispose();
        _uploader.Dispose();
        _grid.Dispose();
        Indices.Dispose();
        CoarseIndices.Dispose();
    }
}

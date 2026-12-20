using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study2.Game.Rendering;

/// <summary>
/// The view cut into clusters (screen tiles by depth slices) and, for one kind of item (lights, decals),
/// the list of items whose bounding sphere touches each cluster, so a pixel evaluates only the items near
/// it (clustered forward shading). Items are binned on the CPU each frame, then written to two float
/// render targets the shaders read (<see cref="ClusterTargets"/>): each cluster's range, and the index lists
/// four to a texel. Every kind shares the grid; each keeps its own lists. Olsson, Billeter and Assarsson, "Clustered Deferred and
/// Forward Shading" (HPG 2012); CPU binning and 16 exponential slices as in Persson, "Practical Clustered
/// Shading" (SIGGRAPH 2015, Avalanche), with Unity HDRP's 32-pixel tiles; separate lists per kind in one
/// grid (lights, decals, probes) as in Sousa and Geffroy, "The Devil is in the Details" (SIGGRAPH 2016,
/// id). A cluster over its limit drops entries, which shows as pieces of decals or light popping in and
/// out, so tiles are small enough that a dense crowd at 720p stays under the limits. No per-frame
/// allocation. The CPU half: binning touches no GPU resource, so a frame's bins are made on the game thread
/// (one set per RenderPacket) while the render thread draws the last frame's.
/// </summary>
public sealed class ClusterBins(int maxPerCluster)
{
    public const int TileSize = 32;
    public const int DepthSlices = 16;

    // Slices are exponential in view depth between these distances (nearer is slice 0, beyond is the last).
    private const float SliceNear = 1f;
    private const float SliceFar = 500f;

    // The index lists, four indices to a texel, in a target this wide.
    public const int IndexTargetWidth = 1024;
    public const int IndexTargetHeight = 64;
    public const int MaxIndices = IndexTargetWidth * IndexTargetHeight * 4;

    /// <summary>Most clusters a frame writes: tiles of a 4K view.</summary>
    public const int MaxClusters = (3840 / TileSize) * (2160 / TileSize + 1) * DepthSlices;

    /// <summary>Most quads <see cref="Write"/> queues.</summary>
    public const int MaxQuads = MaxClusters + MaxIndices / 4;

    private int[] _clusterCount = [];
    private Vector2[] _clusterRange = [];
    private readonly float[] _indices = new float[MaxIndices];
    private int _used;
    private int _tilesX, _tilesY;
    private Vector3 _eye;
    private Vector3 _forward;
    private static readonly float SliceScale = DepthSlices / MathF.Log(SliceFar / SliceNear);

    /// <summary>Entries dropped this frame: a cluster over its limit, or the index lists full.</summary>
    public int Overflow { get; private set; }

    /// <summary>The grid binned for: screen tiles across and down.</summary>
    public int TilesX => _tilesX;
    public int TilesY => _tilesY;

    /// <summary>The ranges of the staging <see cref="Write"/> queued: the clusters, then the index lists.</summary>
    public int ClustersStart { get; private set; }
    public int IndicesStart { get; private set; }
    public int End { get; private set; }

    /// <summary>A float render target for data, kept between frames where it isn't rewritten.</summary>
    public static RenderTarget2D DataTarget(GraphicsDevice device, int width, int height, SurfaceFormat format) =>
        new(device, width, height, false, format, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

    /// <summary>
    /// Lists items <c>0 .. spheres.Length - 1</c> (xyz centre, w radius) in every cluster of a view of
    /// <paramref name="width"/> by <paramref name="height"/> pixels that their sphere touches, each
    /// cluster's in item order (so a cluster's items apply in the order they were added).
    /// </summary>
    public void Bin(ReadOnlySpan<Vector4> spheres, Matrix view, Matrix projection, int width, int height)
    {
        var inverse = Matrix.Invert(view);
        _eye = inverse.Translation;
        _forward = inverse.Forward;
        var tilesX = (width + TileSize - 1) / TileSize;
        var tilesY = (height + TileSize - 1) / TileSize;
        if (tilesX != _tilesX || tilesY != _tilesY)
        {
            // A new view size (load or resize only): the grid (its target follows, ClusterTargets).
            _tilesX = tilesX;
            _tilesY = tilesY;
            _clusterCount = new int[tilesX * tilesY * DepthSlices];
            _clusterRange = new Vector2[_clusterCount.Length];
        }

        var tiles = tilesX * tilesY;
        Array.Clear(_clusterCount);
        Overflow = 0;
        _used = 0;
        // Count each cluster's items, then lay out the lists, then fill them in item order.
        for (int pass = 0; pass < 2; ++pass)
        {
            if (pass == 1)
            {
                for (int c = 0; c < _clusterCount.Length; ++c)
                {
                    var count = Math.Min(Math.Min(_clusterCount[c], maxPerCluster), MaxIndices - _used);
                    Overflow += _clusterCount[c] - count;
                    _clusterRange[c] = new Vector2(_used, 0f);   // y counts up as the lists fill
                    _used += count;
                    _clusterCount[c] = count;                     // now each list's capacity
                }
            }
            for (int i = 0; i < spheres.Length; ++i)
            {
                if (!Bounds(spheres[i], view, projection, width, height, out var x0, out var x1, out var y0, out var y1, out var s0, out var s1))
                    continue;
                for (int s = s0; s <= s1; ++s)
                {
                    for (int y = y0; y <= y1; ++y)
                    {
                        for (int x = x0; x <= x1; ++x)
                        {
                            var c = s * tiles + y * tilesX + x;
                            if (pass == 0)
                            {
                                ++_clusterCount[c];
                                continue;
                            }
                            ref var range = ref _clusterRange[c];
                            if (range.Y < _clusterCount[c])
                            {
                                _indices[(int)range.X + (int)range.Y] = i;
                                ++range.Y;
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Queues the clusters that list anything (the rest are cleared to empty) and the index lists.</summary>
    public void Write(GpuDataStaging writer)
    {
        var tiles = _tilesX * _tilesY;
        ClustersStart = writer.QuadCount;
        for (int c = 0; c < _clusterRange.Length; ++c)
        {
            if (_clusterRange[c].Y > 0f)
                writer.Write(c % tiles, c / tiles, tiles, DepthSlices, new Vector4(_clusterRange[c], 0f, 0f));
        }
        IndicesStart = writer.QuadCount;
        for (int t = 0; t * 4 < _used; ++t)
        {
            var e = t * 4;
            var four = new Vector4(_indices[e], e + 1 < _used ? _indices[e + 1] : 0f, e + 2 < _used ? _indices[e + 2] : 0f, e + 3 < _used ? _indices[e + 3] : 0f);
            writer.Write(t % IndexTargetWidth, t / IndexTargetWidth, IndexTargetWidth, IndexTargetHeight, four);
        }
        End = writer.QuadCount;
    }

    /// <summary>
    /// The clusters a sphere touches: the screen tiles under its view-space bounding box's projection and
    /// the depth slices it spans. False if it is wholly behind the camera or off screen.
    /// </summary>
    private bool Bounds(Vector4 sphere, Matrix view, Matrix projection, int width, int height,
        out int x0, out int x1, out int y0, out int y1, out int s0, out int s1)
    {
        var center = Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), view);
        var r = sphere.W;
        var nearZ = -center.Z - r;   // view depth, in front of the camera positive
        var farZ = -center.Z + r;
        x0 = x1 = y0 = y1 = s0 = s1 = 0;
        if (farZ <= 0f)
            return false;
        s0 = Slice(nearZ);
        s1 = Slice(farZ);

        if (nearZ <= 0.05f)
        {
            // The sphere reaches the camera: it may cover any of the screen.
            x1 = _tilesX - 1;
            y1 = _tilesY - 1;
            return true;
        }
        // The box's corners projected (perspective: nearer corners spread wider), conservative for the sphere.
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int corner = 0; corner < 8; ++corner)
        {
            var p = center + new Vector3((corner & 1) == 0 ? -r : r, (corner & 2) == 0 ? -r : r, (corner & 4) == 0 ? -r : r);
            var w = -p.Z;
            var ndcX = (projection.M11 * p.X + projection.M31 * p.Z) / w;
            var ndcY = (projection.M22 * p.Y + projection.M32 * p.Z) / w;
            minX = MathF.Min(minX, ndcX);
            maxX = MathF.Max(maxX, ndcX);
            minY = MathF.Min(minY, ndcY);
            maxY = MathF.Max(maxY, ndcY);
        }
        if (maxX < -1f || minX > 1f || maxY < -1f || minY > 1f)
            return false;
        // To pixels, y down (as the pixel position the shaders read), then to tiles.
        x0 = Math.Clamp((int)((minX * 0.5f + 0.5f) * width) / TileSize, 0, _tilesX - 1);
        x1 = Math.Clamp((int)((maxX * 0.5f + 0.5f) * width) / TileSize, 0, _tilesX - 1);
        y0 = Math.Clamp((int)((0.5f - maxY * 0.5f) * height) / TileSize, 0, _tilesY - 1);
        y1 = Math.Clamp((int)((0.5f - minY * 0.5f) * height) / TileSize, 0, _tilesY - 1);
        return true;
    }

    private int Slice(float viewDepth) =>
        Math.Clamp((int)MathF.Floor(MathF.Log(MathF.Max(viewDepth, SliceNear) / SliceNear) * SliceScale), 0, DepthSlices - 1);

    /// <summary>Sets the grid these bins were made for (tiles, slices, eye) on an effect that declares it.</summary>
    public void ApplyGrid(Effect effect, int itemTextureWidth)
    {
        effect.Parameters["ClusterGrid"]?.SetValue(new Vector4(_tilesX, _tilesY, DepthSlices, TileSize));
        // Slice = log(depth) * x + y, clamped; z = 1 / the item texture's width; w = 1 / the index texture's width.
        effect.Parameters["ClusterDepth"]?.SetValue(new Vector4(SliceScale, -MathF.Log(SliceNear) * SliceScale, 1f / itemTextureWidth, 1f / IndexTargetWidth));
        effect.Parameters["ClusterTexel"]?.SetValue(new Vector2(1f / (_tilesX * _tilesY), 1f / IndexTargetHeight));
        effect.Parameters["ClusterEye"]?.SetValue(_eye);
        effect.Parameters["ClusterForward"]?.SetValue(_forward);
    }
}

/// <summary>
/// The GPU half of <see cref="ClusterBins"/>: the two render targets one kind of item's bins are drawn into
/// (each cluster's range; the index lists), and setting them on effects. Render thread only.
/// </summary>
public sealed class ClusterTargets(int itemTextureWidth, string clusterTextureName, string indexTextureName) : IDisposable
{
    private RenderTarget2D? _clusterTarget;   // x first index, y count; column = screen tile, row = depth slice
    private RenderTarget2D? _indexTarget;     // item indices, four to a texel, row by row
    private GraphicsDevice? _device;
    private ClusterBins? _bins;               // the bins last drawn

    public void Initialize(GraphicsDevice device)
    {
        _device = device;
        _indexTarget = ClusterBins.DataTarget(device, ClusterBins.IndexTargetWidth, ClusterBins.IndexTargetHeight, SurfaceFormat.Vector4);
    }

    /// <summary>Draws a frame's bins (queued by <see cref="ClusterBins.Write"/>, uploaded by the writer) into the targets.</summary>
    public void Draw(GpuDataWriter writer, ClusterBins bins)
    {
        var device = _device ?? throw new InvalidOperationException("Initialize first.");
        var width = bins.TilesX * bins.TilesY;
        if (_clusterTarget is null || _clusterTarget.Width != width)
        {
            // A new view size (load or resize only).
            _clusterTarget?.Dispose();
            _clusterTarget = ClusterBins.DataTarget(device, width, ClusterBins.DepthSlices, SurfaceFormat.Vector2);
        }
        writer.Draw(_clusterTarget, bins.ClustersStart, bins.IndicesStart, clear: true);
        writer.Draw(_indexTarget!, bins.IndicesStart, bins.End, clear: false);
        _bins = bins;
    }

    /// <summary>Sets this kind's cluster textures and the grid of the bins last drawn on an effect that declares them.</summary>
    public void Apply(Effect effect)
    {
        if (_clusterTarget is null || _bins is null)
            return;
        effect.Parameters[clusterTextureName]?.SetValue(_clusterTarget);
        effect.Parameters[indexTextureName]?.SetValue(_indexTarget);
        _bins.ApplyGrid(effect, itemTextureWidth);
    }

    public void Dispose()
    {
        _clusterTarget?.Dispose();
        _indexTarget?.Dispose();
    }
}

namespace Study6.Game.Terrain;

/// <summary>
/// A square grid of terrain samples being built: every channel the <see cref="ITerrainLayer"/> stack
/// writes. The same block serves a landscape node at any level of detail, a collision tile and a cell of
/// trees, so what is drawn, walked on and planted always agree. Reused between builds.
/// </summary>
public sealed class TerrainBlock
{
    /// <summary>Marks a sample with no water.</summary>
    public const float Dry = -10000f;

    /// <summary>Samples along each side.</summary>
    public int Size;
    /// <summary>World position of the first sample, and metres between samples.</summary>
    public float OriginX, OriginZ, Spacing;

    public float[] Height = [];
    /// <summary>Height of the water surface, or <see cref="Dry"/>. Reaches a little under the shore.</summary>
    public float[] Water = [];
    /// <summary>How much water drains through, 0..1 on a log scale: damp valley floors, stream beds.</summary>
    public float[] Flow = [];
    /// <summary>0..1: surfaced by a road; and the bed of a river.</summary>
    public float[] Road = [], RiverBed = [];
    /// <summary>A painted surface and how strongly it covers what the rules chose.</summary>
    public byte[] PaintSurface = [];
    public float[] PaintStrength = [];
    /// <summary>1 lets foliage grow, 0 keeps it clear.</summary>
    public float[] Growth = [];
    public bool[] Hole = [];
    public bool HasHoles;

    /// <summary>Scratch for layers: distance to and values of the nearest spline.</summary>
    internal float[] NearDistance = [], NearLevel = [], NearWidth = [];

    public float X(int column) => OriginX + column * Spacing;
    public float Z(int row) => OriginZ + row * Spacing;

    public void Begin(float originX, float originZ, float spacing, int size)
    {
        (OriginX, OriginZ, Spacing, Size) = (originX, originZ, spacing, size);
        var count = size * size;
        if (Height.Length < count)
        {
            Height = new float[count];
            Water = new float[count];
            Flow = new float[count];
            Road = new float[count];
            RiverBed = new float[count];
            PaintSurface = new byte[count];
            PaintStrength = new float[count];
            Growth = new float[count];
            Hole = new bool[count];
            NearDistance = new float[count];
            NearLevel = new float[count];
            NearWidth = new float[count];
        }
        Array.Clear(Height, 0, count);
        Array.Fill(Water, Dry, 0, count);
        Array.Clear(Flow, 0, count);
        Array.Clear(Road, 0, count);
        Array.Clear(RiverBed, 0, count);
        Array.Fill(Growth, 1f, 0, count);
        HasHoles = false;
        Array.Clear(Hole, 0, count);
        Array.Clear(PaintStrength, 0, count);
    }
}

/// <summary>
/// One step of the terrain's making, applied in order to a block: the simulated land, its detail, rivers
/// and roads, then the player's edits. Non-destructive, as Unreal's Landscape Edit Layers are: any layer
/// can change and the ones above still apply. Must be a pure function of position (so neighbouring
/// blocks and levels of detail match) and safe to call from several threads.
/// </summary>
public interface ITerrainLayer
{
    void Apply(TerrainBlock block);
}

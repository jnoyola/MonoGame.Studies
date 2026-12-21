using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

/// <summary>
/// Ribbon data: each ribbon emitter's strips, each a fixed-capacity ring buffer in one shared point pool,
/// reserved when the emitter registers, so the order along a ribbon is the storage order (no per-frame
/// sort) and nothing is allocated per frame. Data only: <see cref="RibbonSystem"/> lays, steps and builds
/// the strips.
/// </summary>
public sealed class RibbonStore
{
    // Reserved when ribbon emitters register: the showcase's ten effects take 46 strips and 5,568 points,
    // so the showcase and a crowd of 1000 take about 4,650 strips and 563,000 points.
    public const int MaxStrips = 4864;
    public const int MaxPoints = 572_000;
    /// <summary>Points of one strip after curve subdivision.</summary>
    public const int MaxSamples = 2048;
    /// <summary>Vertices every ribbon can draw in a frame (two per sample, two more joining strips): one upload.</summary>
    public const int MaxVertices = 262144;

    public readonly Particle[] Points = new Particle[MaxPoints];
    /// <summary>Distance the strip's source had travelled when each point was laid (pins tiled UVs to the world).</summary>
    public readonly float[] PointDistance = new float[MaxPoints];
    public int PointsReserved;
    public int StripsReserved;

    // Per strip: its range of the pool, the ring (oldest point and count), and its source.
    public readonly int[] StripStart = new int[MaxStrips];
    public readonly int[] StripCapacity = new int[MaxStrips];
    public readonly int[] StripTail = new int[MaxStrips];
    public readonly int[] StripCount = new int[MaxStrips];
    public readonly short[] StripEmitter = new short[MaxStrips];
    /// <summary>Still fed by its emitter: the head follows the emitter. Detached strips only age out.</summary>
    public readonly bool[] StripAttached = new bool[MaxStrips];
    public readonly float[] StripDistance = new float[MaxStrips];
    public readonly Vector3[] StripLastLaid = new Vector3[MaxStrips];
    public readonly float[] StripSeed = new float[MaxStrips];

    // Per emitter: its strips and the one it is feeding (-1 = none).
    public readonly short[] EmitterFirstStrip = new short[ParticleStore.MaxEmitters];
    public readonly short[] EmitterActiveStrip = new short[ParticleStore.MaxEmitters];
    public readonly short[] EmitterNextStrip = new short[ParticleStore.MaxEmitters];

    /// <summary>Points dropped from full strips, and strips recycled while still alive: a budget too small.</summary>
    public int PointsDropped;
    public int StripsRecycled;

    /// <summary>Reserves a ribbon emitter's strips in the pool (registration, load time only).</summary>
    public void Reserve(short emitterId, RibbonSettings ribbon)
    {
        var points = ribbon.Strips * ribbon.PointsPerStrip;
        if (ribbon.Strips < 1 || ribbon.PointsPerStrip < 2)
            throw new ArgumentException("A ribbon needs at least one strip of two points.", nameof(ribbon));
        if (StripsReserved + ribbon.Strips > MaxStrips || PointsReserved + points > MaxPoints)
            throw new InvalidOperationException($"Out of ribbon storage ({MaxStrips} strips, {MaxPoints} points); raise the budget.");

        EmitterFirstStrip[emitterId] = (short)StripsReserved;
        EmitterActiveStrip[emitterId] = -1;
        EmitterNextStrip[emitterId] = 0;
        for (int i = 0; i < ribbon.Strips; ++i)
        {
            var strip = StripsReserved++;
            StripStart[strip] = PointsReserved;
            StripCapacity[strip] = ribbon.PointsPerStrip;
            StripEmitter[strip] = emitterId;
            PointsReserved += ribbon.PointsPerStrip;
        }
    }

    /// <summary>An emitter feeding no strip, starting from its first.</summary>
    public void ResetEmitter(short emitterId)
    {
        EmitterActiveStrip[emitterId] = -1;
        EmitterNextStrip[emitterId] = 0;
    }

    /// <summary>An emitter's strips emptied and detached, and the emitter reset.</summary>
    public void ClearEmitter(short emitterId, RibbonSettings ribbon)
    {
        for (int s = 0; s < ribbon.Strips; ++s)
        {
            StripCount[EmitterFirstStrip[emitterId] + s] = 0;
            StripAttached[EmitterFirstStrip[emitterId] + s] = false;
        }
        ResetEmitter(emitterId);
    }
}

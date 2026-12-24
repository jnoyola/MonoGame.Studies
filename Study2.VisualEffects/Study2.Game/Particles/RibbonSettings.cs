namespace Study2.Game.Particles;

/// <summary>How the texture's U coordinate runs along a ribbon (<see cref="RibbonSettings.UVMode"/>).</summary>
public enum RibbonUVMode : byte
{
    /// <summary>
    /// The texture spans the whole ribbon once, U = 0 at the head to 1 at the tail, so it stretches as
    /// the ribbon grows. Cf. Unity Trail Renderer Texture Mode "Stretch", Niagara UV0 "Scaled Uniformly".
    /// </summary>
    Stretch = 0,

    /// <summary>
    /// The texture repeats every <see cref="RibbonSettings.TileLength"/> world units, pinned to the points
    /// where they were laid down, so it stays put in the world as the ribbon grows (optionally scrolled
    /// by <see cref="RibbonSettings.UVScroll"/>). Cf. Unity Texture Mode "Tile", Niagara UV0 "Tiled Distance".
    /// </summary>
    TileByDistance = 1,
}

/// <summary>
/// Draws an emitter's particles as ribbons instead of sprites: each ribbon (strip) is a connected,
/// camera-facing band through its points in the order they were laid down. A moving emitter lays a
/// point every <see cref="PointSpacing"/> units while it emits; the ribbon's head follows the emitter
/// exactly every frame, and when the emitter stops (or teleports) the strip detaches and lives on until
/// its last point dies. Points are ordinary particles: they keep moving after they're laid down (drag,
/// gravity, turbulence) and take the emitter's curves over their age (width from Size.X, colour, erosion,
/// heat). Every point in a strip shares the emitter's <see cref="ParticleEmitter.Lifetime"/> (no
/// randomness), so points die oldest first and a strip shrinks from its tail without holes.
/// Storage is fixed at registration: <see cref="Strips"/> ring buffers of <see cref="PointsPerStrip"/>
/// points each. Cf. Unity VFX Graph Particle Strips (Strip Capacity, Particle Per Strip Count), Niagara's
/// Ribbon Renderer, Unity's Trail Renderer.
/// </summary>
public sealed record RibbonSettings
{
    /// <summary>
    /// Ribbons alive at once: emitting plus still fading after detaching. Starting a new one when all are
    /// in use recycles the oldest.
    /// </summary>
    public int Strips { get; init; } = 2;

    /// <summary>
    /// Points one ribbon can hold. A trail needs about Lifetime × the source's top speed / PointSpacing,
    /// plus two; when full, the oldest point is dropped (the tail shortens early).
    /// </summary>
    public int PointsPerStrip { get; init; } = 32;

    /// <summary>World distance the emitter moves between laid points (cf. Unity Min Vertex Distance).</summary>
    public float PointSpacing { get; init; } = 0.5f;

    /// <summary>
    /// Curve segments drawn between two points: the ribbon passes through its points along a centripetal
    /// Catmull-Rom spline, so a curving path stays smooth with sparse points (cf. Niagara's ribbon
    /// tessellation). 1 = straight segments.
    /// </summary>
    public int Subdivisions { get; init; } = 3;

    /// <summary>
    /// Width multiplier along the ribbon, 0 = head to 1 = tail, on top of Size.X over each point's age:
    /// the taper (cf. Unity Trail Renderer Width curve).
    /// </summary>
    public FloatCurve WidthAlongStrip { get; init; } = 1f;

    /// <summary>
    /// How far each point moves (drift from turbulence, acceleration, inherited velocity) along the
    /// ribbon, 0 = head to 1 = tail, by the point's place in its strip: 0 pins it, so a ribbon can sway
    /// in the middle while its ends stay fixed (a thread tied at both ends, a tether, a vine at its
    /// root). Cf. Unity VFX Graph strips' particle index in strip and Niagara's normalized ribbon link
    /// order, used to drive per-particle forces along a ribbon.
    /// </summary>
    public FloatCurve MotionAlongStrip { get; init; } = 1f;

    public RibbonUVMode UVMode { get; init; }

    /// <summary><see cref="RibbonUVMode.TileByDistance"/>: world units per texture repeat.</summary>
    public float TileLength { get; init; } = 1f;

    /// <summary>
    /// <see cref="RibbonUVMode.TileByDistance"/>: texture repeats per second the pattern flows along the
    /// ribbon (positive = toward the head), e.g. energy streaming through a beam.
    /// </summary>
    public float UVScroll { get; init; }

    /// <summary>
    /// The whole ribbon fades as one: its points don't age while the emitter feeds the strip, and when the
    /// strip detaches they all start aging together over the emitter's Lifetime (instead of each dying
    /// Lifetime after it was laid, so the ribbon shrinks from its tail). For trails that should hang in
    /// the air for an effect's whole duration, then dissipate together. Cf. fading a Niagara ribbon by an
    /// emitter- or system-level age rather than per-particle age.
    /// </summary>
    public bool FadeTogether { get; init; }
}

using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

public enum ParticleOrientationMode : byte
{
    /// <summary>
    /// Always faces the camera.
    /// Good for round or volumetric particles, e.g. smoke.
    /// </summary>
    CameraFacing = 0,

    /// <summary>
    /// Locked to a specific axis, then rotates to face the camera.
    /// Good for round or volumetric particles that have a direction, e.g. sparks.
    /// </summary>
    CameraFacingAxisLocked = 1,

    /// <summary>
    /// Always faces the camera's viewing angle, instead of directly toward the camera.
    /// Good for flat or planar particles, e.g. floating icons.
    /// </summary>
    ViewAligned = 2,

    /// <summary>
    /// Locked to a specific axis, then rotates to face the camera's viewing angle.
    /// Good for flat or planar particles that have direction, e.g. flames.
    /// </summary>
    ViewAlignedAxisLocked = 3,

    /// <summary>
    /// Fixed in the world, perpendicular to the particle's emission direction (flat on the ground
    /// for an upward emitter with no spread). Good for ground rings, ripples and glows.
    /// Cf. Unity's Render Alignment "Local"/"World", Niagara's sprite Facing Mode "Custom Facing Vector".
    /// </summary>
    WorldAligned = 4,
}

/// <summary>How mesh particles are rotated (<see cref="ParticleEmitter.MeshOrientation"/>).</summary>
public enum MeshOrientation : byte
{
    /// <summary>Spin by Rotation about a random per-particle axis (tumbling debris).</summary>
    Tumble = 0,
    /// <summary>
    /// The mesh's local up (+Y) points along the particle's emission direction; Rotation rolls it
    /// about that axis. Cf. Niagara Mesh Renderer Facing Mode "Velocity", Unity Renderer Render
    /// Alignment "Velocity" for meshes.
    /// </summary>
    AlongDirection = 1,
}

/// <summary>Where lit sprites take their normals from (<see cref="ParticleEmitter.VolumeNormalShape"/>).</summary>
public enum VolumeNormalShape : byte
{
    /// <summary>Each sprite is its own camera-facing hemisphere.</summary>
    None = 0,
    /// <summary>Normals point out from a sphere around the emitter position.</summary>
    Sphere = 1,
    /// <summary>Normals point out from a vertical cylinder through the emitter position.</summary>
    Cylinder = 2,
}

/// <summary> Four colours for stepped heat bands, from the coolest (outer) to the hottest (core). </summary>
public readonly struct HeatPalette(Color outer, Color mid, Color inner, Color core)
{
    public readonly Color Outer = outer;
    public readonly Color Mid = mid;
    public readonly Color Inner = inner;
    public readonly Color Core = core;
}

public struct ParticleEmitter
{
    public ParticleEmitter()
    {
        IsActive = true;
        EdgeHardness = 1.0f;
        SoftDistance = DefaultSoftDistance;
        OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked;
    }

    public bool IsActive;

    public ParticleOrientationMode OrientationMode;

    /// <summary>
    /// Axis-locked modes: blend each particle's alignment axis from its velocity (0) toward the emitter's
    /// <see cref="Direction"/> (1), so stretched sprites follow their motion but keep a preferred
    /// orientation, e.g. flame tongues that sway with turbulence yet stay upright. Cf. Niagara's sprite
    /// Custom Alignment vector, set from a blend of velocity and a fixed axis.
    /// </summary>
    public float AlignmentBias;

    public Matrix World;
    public required Vector3 Position
    {
        readonly get => World.Translation;
        set => World.Translation = value;
    }
    /// <summary>Centre of the emission cone (World.Forward: spawning emits around it).</summary>
    public required Vector3 Direction
    {
        readonly get => World.Forward;
        set
        {
            if (value == Vector3.Up)
            {
                World = Matrix.CreateWorld(World.Translation, value, Vector3.Right);
            }
            else
            {
                World = Matrix.CreateWorld(World.Translation, value, Vector3.Up);
            }
        }
    }

    public Vector3 Velocity;

    /// <summary>
    /// When true, game code sets <see cref="Position"/> every frame and the emitter does not
    /// integrate <see cref="Velocity"/> itself (Velocity is then only used for inheritance).
    /// </summary>
    public bool IsPositionDriven;

    /// <summary>
    /// Emitter position at the end of the previous update, used to spread spawns along the
    /// path travelled during a frame. Cleared via <see cref="HasLastPosition"/> on teleport.
    /// </summary>
    public Vector3 LastPosition;
    public bool HasLastPosition;

    /// <summary>
    /// Set by whatever drives the emitter when it (re)starts at <see cref="LastPosition"/> part-way
    /// through a frame and has already moved on to <see cref="Position"/> (e.g. a projectile launched
    /// mid-frame): a ribbon emitter ends its strip and begins the next exactly at
    /// <see cref="LastPosition"/>. Cleared by the next update.
    /// </summary>
    public bool Restarted;

    /// <summary>Full cone angle (radians) around <see cref="Direction"/>.</summary>
    public required float Spread;

    /// <summary>
    /// Particles spawn this far out along their emission direction, i.e. on a sphere/cone shell of this
    /// radius moving outward along its normal. Cf. Unity's Sphere/Cone shape radius, Niagara's
    /// Sphere Location + Add Velocity from Point.
    /// </summary>
    public float ShapeRadius;

    /// <summary>
    /// Emit only along the cone's surface (angle Spread/2 from Direction) instead of anywhere inside it.
    /// With Direction up and Spread pi this is a flat ring along the ground. Cf. Unity's Cone shape
    /// "Emit from: Base/Volume" edge, Niagara's Cone Velocity.
    /// </summary>
    public bool EmitFromConeEdge;

    /// <summary>
    /// With <see cref="ShapeRadius"/>: spawn on a flat ring of that radius in the plane perpendicular to
    /// <see cref="Direction"/> (at the emission direction's azimuth) instead of along the direction, so
    /// placement and aim are independent: e.g. flames across a log bed, all aimed up.
    /// Cf. Unity's Circle/Donut shape, Niagara's Shape Location (Ring).
    /// </summary>
    public bool ShapeRing;
    public float EmissionFrequency;
    public required float EmissionRate
    {
        readonly get => 1f / EmissionFrequency;
        set => EmissionFrequency = 1f / value;
    }
    public float AccumulatedEmissionTime;

    public FloatCurve Speed;
    public float SpeedRandomness;
    public float VelocityInheritanceFactor;
    /// <summary>
    /// Exponential decay rate (1/s) of each particle's inherited velocity. Particles leave with the
    /// emitter, then settle into world space; total forward drift is at most inherited speed / Drag.
    /// </summary>
    public float Drag;
    public Vector3 WorldAcceleration;

    /// <summary>
    /// Collide with the horizontal plane y = <see cref="GroundHeight"/>: a falling particle stops there
    /// (sitting on it by about a third of its height), or rebounds (<see cref="Bounce"/>), and on
    /// stopping loses <see cref="CollisionLifetimeLoss"/> of its lifetime. Cf. Unity's Collision module
    /// (Planes), Niagara's Collision module.
    /// </summary>
    public bool GroundCollision;
    public float GroundHeight;

    /// <summary>
    /// Fraction of a particle's lifetime lost when it hits the ground (1 = dies on contact, e.g.
    /// droplets). Cf. Unity's Collision module Lifetime Loss, Niagara's Collision "Kill Particle".
    /// </summary>
    public float CollisionLifetimeLoss;

    /// <summary>
    /// With <see cref="GroundCollision"/>: fraction of the vertical speed kept on each ground hit
    /// (0 = stop dead, the default). A particle keeps bouncing while its rebound speed exceeds
    /// <see cref="BounceRestSpeed"/>, then rests. Cf. Unity's Collision module Bounce, Niagara's
    /// Collision Restitution.
    /// </summary>
    public float Bounce;

    /// <summary>
    /// With <see cref="Bounce"/>: fraction of the horizontal speed (and spin) lost on each hit.
    /// Cf. Unity's Collision module Dampen, Niagara's Collision Friction.
    /// </summary>
    public float BounceDampen;

    /// <summary>Rebound speed (u/s) below which a bouncing particle comes to rest instead.</summary>
    public const float BounceRestSpeed = 1.2f;

    /// <summary>
    /// Continuous radial velocity per unit of distance from the emitter axis (<see cref="Position"/>
    /// along <see cref="Direction"/>), in 1/s; negative pulls
    /// particles toward the axis throughout their life, e.g. a fire drawn into a point by its own
    /// rising air. Scaling with distance makes the pull fade at the axis, so particles settle onto it
    /// instead of crossing and jittering. Cf. Unity's Velocity over Lifetime Radial, Niagara's Point
    /// Attraction Force.
    /// </summary>
    public float RadialPull;

    /// <summary>
    /// Turbulence: a spatially coherent noise force sampled at each particle's position
    /// (cf. Unity's Noise module, Niagara's Curl Noise Force). Strength is acceleration (u/s^2),
    /// Frequency is noise cycles per world unit, ScrollSpeed moves the field over time (u/s).
    /// The resulting velocity is damped by <see cref="Drag"/>.
    /// </summary>
    public float TurbulenceStrength;
    public float TurbulenceFrequency;
    public float TurbulenceScrollSpeed;

    /// <summary>
    /// Sprites: rotation in the sprite's own plane, in radians (a 2D sprite rotation, cf. Unity's
    /// Start Rotation, Niagara's Sprite Rotation); for <see cref="ParticleOrientationMode.WorldAligned"/>
    /// sprites on the ground it turns them clockwise seen from above. Tumbling meshes spin by it about
    /// their random axis; <see cref="MeshOrientation.AlongDirection"/> meshes roll by it.
    /// </summary>
    public float Rotation;
    public float RotationRandomness;
    public float RotationSpeed;
    public float RotationSpeedRandomness;

    public required Vector2Curve Size;
    public Vector2 SizeRandomness;
    /// <summary>
    /// Per-particle size multiplier, uniform in [1 - r/2, 1 + r/2], applied to the whole Size curve
    /// (so a curve that ends at 0 still reaches 0). Cf. Unity's random Start Size times Size over Lifetime.
    /// </summary>
    public float SizeScaleRandomness;

    public required ColorCurve Color;
    public Color ColorRandomness;

    /// <summary>
    /// Draw this emitter's particles as one flat layer: each pixel takes only one particle, so
    /// overlaps don't stack alpha into darker knots. Uses the stencil buffer (one value per emitter, so
    /// each is its own draw); best with hard edges. Also the rule for concave or self-overlapping
    /// translucent meshes, which would otherwise show their own inner layers; convex ones use
    /// <see cref="TranslucentMesh"/>.
    /// </summary>
    public bool SingleLayer;

    public float EdgeHardness
    {
        get;
        set => field = MathF.Min(value, 0.9999f); // The shader produces NaN if exactly 1.0.
    }
    /// <summary> 0 = plain radial falloff; 1 = edge shape fully modulated by noise. </summary>
    public float NoiseStrength;
    /// <summary> Noise frequency across the particle (UV spans -1..1). </summary>
    public float NoiseScale;
    /// <summary>
    /// Alpha-erosion threshold over normalized age (0 = intact). The shape dissolves from its
    /// weakest (outer/noisy) parts inward with a hard edge set by EdgeHardness.
    /// </summary>
    public FloatCurve Erosion;

    public required float Lifetime;
    public float LifetimeRandomness;

    /// <summary>
    /// Toon fire: colour each particle in stepped bands from <see cref="HeatPalette"/> by how deep
    /// a pixel is inside the (eroded) shape, scaled by <see cref="Heat"/> over normalized age.
    /// Overrides the particle colour's RGB; its alpha still applies.
    /// </summary>
    public bool HeatBands;
    public HeatPalette HeatPalette;
    public FloatCurve Heat;

    /// <summary>
    /// Shade by the scene light and the effects' point lights, with <see cref="Color"/> as the albedo,
    /// for physical matter (smoke, dust, spray); emissive effects leave it off. Sprites are lit as
    /// camera-facing hemispheres. Overrides <see cref="HeatBands"/>. Cf. Unity URP Particles/Lit vs
    /// Unlit, Unreal lit vs unlit translucency.
    /// </summary>
    public bool Lit;

    /// <summary>
    /// &gt; 0 on a <see cref="Lit"/> particle: it also glows by its temperature (<see cref="Heat"/>
    /// over normalized age, ~0..1, hotter toward the inside of the shape), through a smooth ramp of
    /// <see cref="HeatPalette"/> at this HDR intensity. Where hot it is fire (emissive, blooms); as it
    /// cools the lit <see cref="Color"/> albedo takes over, so one puff burns and then becomes its own
    /// smoke. Cf. the temperature + density channels of baked explosion flipbooks (EmberGen, Houdini
    /// pyro) and Unreal's Blackbody node.
    /// </summary>
    public float Incandescence;

    /// <summary>
    /// &gt; 0: the particle is light, not matter: unlit, blended additively and scaled to this HDR
    /// intensity. Above 1 its brightest parts bloom (see PostProcessStack) and saturated colours
    /// clip toward a white-hot core. For energy: sparks, embers, magic. Cf. Unity Particles/Unlit
    /// Additive with an HDR colour, Unreal additive emissive materials.
    /// </summary>
    public float Emissive;

    /// <summary>
    /// With <see cref="Emissive"/>: how much the light also covers what's behind it (0 = purely
    /// additive; 1 = a premultiplied blend, opaque where the shape is solid). Additive light only
    /// brightens, so over a bright background a saturated colour washes toward pastel; some opacity
    /// keeps it. Cf. Unity's Premultiply particle blend mode, Unreal translucent materials with both
    /// emissive and opacity.
    /// </summary>
    public float EmissiveOpacity;

    /// <summary>
    /// Not 0: the particle is invisible and refracts the scene behind it instead (screen-space
    /// distortion; cf. Unreal refraction/distortion materials, Unity URP Particles "Distortion"). It
    /// draws only into the post-process distortion buffer. The sprite's shape field acts as a height:
    /// the background shifts along its slope by up to about this many world units, so it shrinks with
    /// distance like the geometry does. The round shape is a smooth lens bump: positive magnifies (a
    /// bulge, a shock shell), negative pinches (space pulled inward). With a <see cref="TextureAsset"/>
    /// the mask is the height, e.g. a ring for a shockwave. Particle alpha and erosion scale it over life.
    /// </summary>
    public float Distortion;

    /// <summary>
    /// Content path of a shape mask: its red channel replaces the round falloff as the particle's
    /// shape field, so erosion, edge hardness and heat all work on it.
    /// </summary>
    public string? TextureAsset;

    /// <summary>
    /// <see cref="TextureAsset"/> is a horizontal strip of this many masks; each particle uses one,
    /// picked at random, so a cloud never repeats one silhouette (cf. Unity Texture Sheet Animation
    /// random frame, Niagara SubUV random index). 0 or 1 = a single mask.
    /// </summary>
    public int TextureVariants;

    /// <summary>
    /// Content path of a model whose mesh parts are drawn as this emitter's particles (one variant per
    /// particle, picked by its seed) instead of sprites. Size.X scales the mesh's width and depth,
    /// Size.Y its height. Opaque meshes draw with the scene's opaque geometry; with
    /// <see cref="SingleLayer"/> or <see cref="Emissive"/> they draw with the translucent particles
    /// (single-layer: front faces only, one fragment per pixel per emitter, using Color's alpha).
    /// Lit meshes shade per facet with Color as the albedo; unlit ones take <see cref="HeatPalette"/>
    /// bands by facet lighting. Cf. Niagara's Mesh Renderer, Unity's Mesh render mode.
    /// </summary>
    public string? MeshAsset;

    /// <summary>
    /// Draw this emitter's particles as ribbons through its points, in the order they were laid down,
    /// instead of as sprites; see <see cref="RibbonSettings"/>. Size.X is the ribbon's width.
    /// </summary>
    public RibbonSettings? Ribbon;

    /// <summary>
    /// Mesh particles: blend by the colour's alpha with the translucent particles instead of drawing
    /// solid in the opaque pass. Front faces only, after a depth prepass, so only the nearest mesh
    /// surface in each pixel is shaded and nearer meshes stay in front in any draw order; the meshes'
    /// depth hides particles drawn after them behind it. For convex meshes (cf. a Translucent blend mode
    /// in Unreal, a Transparent surface in Unity, with HDRP's Transparent Depth Prepass).
    /// </summary>
    public bool TranslucentMesh;

    /// <summary>How mesh particles are rotated; see <see cref="Particles.MeshOrientation"/>.</summary>
    public MeshOrientation MeshOrientation;

    /// <summary>
    /// Mesh particles: offset added to the (unit-diameter, centred) mesh before scaling and rotation,
    /// so the particle position becomes another point of the mesh: (0, 0.5, 0) puts a tall mesh's base
    /// on the particle, so it grows out of the ground as it scales. Cf. Niagara Mesh Renderer Pivot
    /// Offset (mesh space), Unity Renderer module Pivot.
    /// </summary>
    public Vector3 MeshPivot;

    /// <summary>
    /// Lit sprites with a <see cref="TextureAsset"/>: strength of the normal bend derived from the mask's
    /// gradient, so each lump of a puff is lit on its own (height-to-normal, cf. Unreal
    /// NormalFromHeightmap; normal-mapped lit smoke in Unity/Unreal). 0 = off.
    /// </summary>
    public float MaskBump;

    /// <summary>
    /// Lit sprites: strength of a highlight from the key light (Blinn-Phong), 0 = off. Wet matter reads
    /// as liquid by its glints. Cf. Unity URP Particles/Lit Specular, Unreal lit translucency.
    /// </summary>
    public float Specular;

    /// <summary>Lit sprites with <see cref="Specular"/>: 0 = broad sheen .. 1 = tight glint
    /// (exponent 2^(2 + 8 * Smoothness)), cf. Unity Smoothness.</summary>
    public float Smoothness;

    /// <summary>
    /// Lit sprites: forward scattering of the key light through thin matter, so backlit spray, foam and
    /// water glow at their thin edges instead of going grey (0 = off, ~1-3 typical). Barré-Brisebois
    /// and Bouchard, GDC 2011, "Approximating Translucency for a Fast, Cheap and Convincing
    /// Subsurface Scattering Look" (Frostbite).
    /// </summary>
    public float Transmission;

    /// <summary>
    /// Lit sprites: the ambient term of the same translucency model (light reaching the viewer through
    /// thin matter from all around), which keeps water and froth bright on their shadow side. 0 = off.
    /// </summary>
    public float TransmissionAmbient;

    /// <summary>
    /// Lit sprites: Fresnel (Schlick) reflection of the sky colour, for liquids (0 = off .. 1). Water
    /// reads by reflection and glints more than by diffuse shading; diffuse-lit white water reads as smoke.
    /// </summary>
    public float Reflectivity;

    /// <summary>
    /// Soft particles: sprites fade out over this distance in front of the opaque scene behind them (the
    /// ground, logs, rocks), so they meet it in a soft line instead of a hard cut. 0 = off, for sprites
    /// meant to lie on a surface (world-aligned ground rings and marks), which would otherwise fade
    /// into it entirely. Cf. Unity's Soft Particles (fade distances), Unreal's DepthFade (Fade Distance).
    /// </summary>
    public float SoftDistance;

    /// <summary>
    /// <see cref="SoftDistance"/> for a new emitter. Engines default to about 1 m (Unity Far Fade 1, Unreal
    /// DepthFade 100 cm, Godot Proximity Fade 1.0) for artists to tune down; here 0.8 faded the base of
    /// fires out of their logs and 0.2 barely showed, so 0.4.
    /// </summary>
    public const float DefaultSoftDistance = 0.4f;

    /// <summary>
    /// Lit sprites: take normals from one shared volume around the emitter position instead of each
    /// sprite's own hemisphere, so many particles shade as one mass (one sun side, one rim). Cf. Unreal
    /// Cascade's Emitter Normals Mode (Spherical / Cylindrical), Unity's renderer Normal Direction.
    /// </summary>
    public VolumeNormalShape VolumeNormalShape;

    /// <summary>With <see cref="VolumeNormalShape"/>: the volume's radius (larger = flatter, more
    /// camera-facing shading across it).</summary>
    public float VolumeNormalRadius;

    /// <summary>With <see cref="VolumeNormalShape"/>: blend from the sprite's own normal (0) to the
    /// volume normal (1); the remainder keeps some per-particle form.</summary>
    public float VolumeNormalAmount;

    /// <summary>
    /// Draw order between emitters (lower first). Within an emitter, particles are sorted by the
    /// emitter's own rules. Read when the emitter registers. Cf. Niagara's Sort Order Hint, Unity's
    /// renderer sorting order.
    /// </summary>
    public int SortOrder;
}

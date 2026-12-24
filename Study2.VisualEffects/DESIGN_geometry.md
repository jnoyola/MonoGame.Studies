# Design: Geometry (Stage 2.3)

The techniques behind stage 2.3, why each one is there, and the shipping-engine or published precedent it
follows. Where our implementation differs from the standard one, the entry says so and names the standard
alternative.

## Mesh particles

### Instanced meshes per particle
- **What:** An emitter can draw each particle as a mesh (`MeshAsset`) instead of a sprite. Each mesh asset
  holds several variants, and every particle picks one from its seed. Live particles are counting-sorted by
  variant and drawn with one hardware-instanced call per variant (`ParticleMeshSet`, `MeshParticle.fx`).
- **Why:** Rocks and ice shards are solid. A sprite of a rock reads as a cut-out as soon as it tumbles.
  Real geometry catches the key light and the effects' point lights the way the logs do.
- **Precedent:** Niagara's **Mesh Renderer** (several meshes per renderer, chosen per particle with
  `MeshIndex`); Unity Particle System **Render Mode: Mesh** with several meshes and Mesh Distribution;
  Unity VFX Graph **Output Particle Mesh**. All of them draw the particles of one mesh as an instanced batch.

### Opaque meshes in the opaque pass
- **What:** Opaque mesh particles draw with the scene's other opaque geometry, after the logs and before
  every translucent effect, writing depth. Translucent (`TranslucentMesh`) or emissive meshes draw in
  the translucent order with the other particles.
- **Why:** Opaque rocks then hide the dust and sparks behind them and need no sorting. Translucent ice
  needs the blended pass.
- **Precedent:** In every engine a mesh particle's material decides its pass: an opaque material renders
  in Unreal's base pass or Unity's opaque queue, a translucent one in the sorted translucency pass.

### Translucent meshes: front faces after a depth prepass
- **What:** A `TranslucentMesh` emitter (the frost spikes) culls back faces and draws twice: first into
  depth only, then its colour where it is the nearest surface (depth test less-or-equal, no write). Its
  instances stay grouped by mesh variant, unsorted. Concave or self-overlapping translucent meshes use
  the single-layer stencil instead (stage 2.1), which keeps one fragment per pixel within the mesh too.
- **Why:** A convex mesh with its back faces culled shows one surface per pixel, so only overlaps
  between meshes need resolving. Unsorted instances got that wrong: whichever spike drew first claimed
  the pixel, so a far spike could cover a near one. The prepass puts the nearest in front in any draw
  order, across emitters too, and keeps the per-variant instanced draws. The stencil gave each emitter
  its own state change and draw. The meshes' depth hides particles drawn after them and behind them;
  at the ice's opacity (0.84) that reads correctly.
- **Precedent:** Unity HDRP's Transparent Depth Prepass on transparent materials; back-face culling is
  the default for translucent materials in Unreal and Unity. The standard alternative, sorting the
  instances back to front (Niagara's and Unity's mesh sort modes), would split each variant's instanced
  draw.
- **Culling convention:** MonoGame's front faces are clockwise, as XNA's, so back faces are culled with
  `CullCounterClockwise`. The single-layer mesh path had culled clockwise, which kept only the back faces.

### Orientation and pivot
- **What:** A mesh either tumbles (a random axis, spun by `RotationSpeed`) or aligns its long axis with
  its velocity (`MeshOrientation`). `MeshPivot` moves the mesh's origin, e.g. so a spike grows out of the
  ground from its base.
- **Precedent:** Niagara Mesh Renderer **Facing Mode: Velocity** and Unity **Render Alignment: Velocity**;
  Unity's 3D Start Rotation with Rotation over Lifetime for tumbling; Unity's mesh **Pivot** and Niagara's
  **Pivot Offset**.

## Ground collision

### Bounce off the ground plane
- **What:** A particle that reaches the ground keeps a fraction of its velocity (`Bounce`), mirrored up,
  and loses some of its sideways speed (`BounceDampen`). Below a minimum speed (`BounceRestSpeed`) it comes
  to rest. Each bounce restarts the particle's ballistic arc from the contact point, so its gravity and
  drag curves stay valid after the bounce.
- **Why:** Rocks that land and stop dead look glued to the floor. One short hop and a settle sells their
  weight.
- **Precedent:** Unity Particle System **Collision** module, **Planes** mode: Bounce, Dampen and Min
  Kill Speed. Niagara's **Collision** module: Restitution, Friction and resting below a speed threshold.
- **Difference:** Only the ground plane. Engines also collide with world geometry, via the depth buffer
  or distance fields on the GPU (Niagara's Scene Depth and Distance Field collision) or physics queries
  on the CPU.

### Depth bias for sprites on the ground
- **What:** World-aligned sprites that lie flat on the ground draw with a small negative depth bias (a
  constant plus a slope-scaled term).
- **Why:** Without it they z-fight with the ground: a crack sprite showed in stripes up close and
  disappeared in the distant overview.
- **Precedent:** Hardware polygon offset (Direct3D `DepthBias`/`SlopeScaledDepthBias`, OpenGL
  `glPolygonOffset`), exposed as Unity ShaderLab's `Offset` and used for exactly this: coplanar decals and
  ground effects.

## Decals

### Forward decals evaluated per pixel
- **What:** Each frame, effects add their live decals to a fixed-capacity list (`DecalList`, 16 slots).
  The ground and lit-model shaders loop over the list for every pixel (`Decals.fxh`). A decal is a box
  projected straight down. Pixels inside it take the decal's colour into their albedo before lighting, so
  the scene and effect lights shade the mark like the ground under it. The decal's emission is added
  after lighting.
- **Why:** Cracks, scorch marks and frost follow the ground, light correctly and never z-fight, which
  flat sprites can't promise on uneven or lit surfaces. Applying decals to albedo is what makes a scorch
  mark darken under a flickering campfire light rather than glowing on top of it.
- **Precedent:** Godot 4's **Decal** node (forward+ renderer: decals evaluated in the forward pass from
  an atlas); id Software's clustered forward decals in DOOM (2016) (Tiago Sousa and Jean Geffroy, "The
  devil is in the details: idTech 666", SIGGRAPH 2016).
- **Difference:** Every pixel tests every decal in the list; Godot and DOOM first bin decals into
  screen-space clusters so each pixel tests only those that touch it. Clustering is the standard next
  step if the list grows; stage 2.4 took it (`DESIGN_performance.md`: up to 1024 decals, binned in the
  lights' clusters). A deferred renderer applies decals as screen-space boxes into the G-buffer
  instead (Unreal's deferred decals, Unity URP's DBuffer and Screen Space decals). That is the renderer
  choice for a later stage, so the effect-facing API (`DecalLayer`, `DecalList.Add`) holds no
  renderer-specific state.

### Decal atlas with mips
- **What:** All decal masks share one texture: a 4×4 grid of 256-pixel slots, each mask resampled into
  its slot at load. Each slot has box-filtered mips. The shader samples the atlas with explicit
  gradients (`tex2Dgrad`): it takes the surface's screen-space derivatives once, before the decal loop,
  and turns them into each decal's UV gradients. The box projection is linear, so these are exact.
- **Why:** One texture means one sampler for any number of decal types in the per-pixel loop. Mips stop
  the mark from shimmering in the distant overview. Implicit derivatives can't be used inside the loop:
  the four pixels of a 2×2 quad that crosses a cluster's depth-slice boundary walk different decal
  lists, so at the same iteration they sample different decals, and the hardware picks a wrong mip for
  that quad. This showed as a 2-pixel line through a decal along the slice boundary. An explicit
  level (`tex2Dlod`) would also avoid it, but on DesktopGL MojoShader drops the level in pixel shaders
  and samples with implicit derivatives, while `tex2Dgrad` comes through (`GL_ARB_shader_texture_lod`).
- **Precedent:** DOOM (2016) samples its clustered decals from an atlas with gradients computed before
  the loop (Sousa and Geffroy, SIGGRAPH 2016); Godot 4 samples its decal atlas with explicit gradients
  too.

### Normal and depth fade
- **What:** A decal fades on surfaces that turn away from straight up, and toward the top and bottom of
  its box.
- **Why:** A box projection otherwise smears the mask down vertical sides (the logs' ends), and cuts
  off hard where a surface leaves the box.
- **Precedent:** Godot Decal **Normal Fade** and **Upper/Lower Fade**; Unity URP Decal Projector **Angle
  Fade** and the fade by projection depth.

### Mask, erosion and density
- **What:** A decal's mask is a gradient, not a cut-out. A threshold animated over the decal's life
  (`Erosion`) decides which part of it shows, with an edge whose softness is set by `EdgeHardness`: a crack
  spreads from its centre, frost recedes to its thickest patches, a scorch grows out from under the blast
  and later burns away from its ragged edge. `MaskDensity` makes the opacity follow the mask, so a scorch
  is charred solid at the centre and thins to streaks the ground shows through.
- **Why:** The mark has to read as made by the effect over time. Popping on and fading uniformly reads as
  a sticker.
- **Precedent:** The same gradient-mask (alpha) erosion the particles use (see the stage 2.1 design doc),
  applied to decals as Unreal does with its **DecalLifetimeOpacity** material node and Unity VFX Graph
  with **Output Decal** driven by particle attributes over life. Opacity from the mask is every engine's
  decal-alpha behaviour.

### Glowing decals
- **What:** A decal can emit light (`EmissionColor` × `Emission` over life), e.g. ground still glowing
  after a fireball. The glow has its own threshold on the same mask (`GlowErosion`), held at or above the
  decal's erosion, and its own soft edge (`GlowSoftness`). As the threshold rises, the glow shrinks toward
  the centre of the mark and grades from the glow colour into the char.
- **Why:** Hot ground cools from its edges in, faster than the soot fades. Using the same mask keeps the
  glow inside the mark without a second texture.
- **Precedent:** Godot Decal **Emission** texture and energy; Unreal decal materials' Emissive output.
  The second threshold on the same mask is our own: **experimental**. The standard alternative is a
  separate emission texture whose opacity is animated.

### One decal per impact
- **What:** Each trigger of an effect starts its own set of decals at the trigger point, independent of
  later triggers. An effect keeps up to four plays alive, the oldest replaced first. The newest marks are
  added to the list first, so if the list is full the freshest ones survive.
- **Why:** A mark should outlast the next hit, as scorch marks do in games. A shared single decal
  would jump to the new impact.
- **Precedent:** Unreal's **SpawnDecalAtLocation** per hit and Niagara's decal renderer (one decal per
  particle); pooled decal projectors with oldest-first recycling in Unity (the URP Decal Projector manual
  recommends limiting and reusing them).

### Orientation convention
- **What:** A decal's yaw rotates it counterclockwise seen from above, as `Matrix.CreateRotationY` does.
  At yaw 0 the top of the mask image points toward +Z, which matches world-aligned sprites, so a mask
  looks the same on a sprite or a decal.
- **Why:** One convention across the engine's transform, its sprites and its decals means an effect
  author never has to flip or rotate a texture to move it between them.
- **Precedent:** MonoGame/XNA's right-handed `Matrix.CreateRotationY`. Engine decals likewise take their
  orientation from the projector's transform (Godot's Decal node, Unity's Decal Projector), so the
  mask follows the same rotation convention as everything else in the scene.

## Ribbons

### Strips of particles in fixed ring buffers
- **What:** An emitter with `RibbonSettings` lays its particles into strips and draws each strip as one
  connected, camera-facing band instead of separate sprites. While the emitter moves and emits, it lays
  a point every `PointSpacing` along its path, born part-way through the frame like interpolated sprite
  spawning. The ribbon's head is drawn exactly at the emitter every frame, so it never lags its source.
  When the emitter stops or teleports, the strip detaches and lives on until its points die. Points are
  ordinary particles: they keep drag, gravity and turbulence, and take the emitter's curves over their
  age. Each strip is a ring buffer in one shared point pool, reserved when the emitter registers.
- **Why:** A trail is the path a fast thing took. Sprites spawned along the path break into beads at
  speed, while a band through the same points stays continuous at any frame rate. Ring buffers keep the
  points in order along the ribbon, so drawing needs no sort and nothing is allocated per frame. Every
  point shares one lifetime, so a strip shrinks from its tail without holes.
- **Precedent:** Unity VFX Graph **Particle Strips** (Strip Capacity, Particle Per Strip Count), Niagara's
  **Ribbon Renderer**, Unity's **Trail Renderer** (Min Vertex Distance).

### Centripetal Catmull-Rom between points
- **What:** The band passes through its points along a centripetal Catmull-Rom spline, with
  `Subdivisions` curve segments between each pair. Its knots are spaced by the square root of the
  distance between points.
- **Why:** Points can stay sparse while a curving path still looks smooth. The centripetal form neither
  overshoots nor loops where spacing is uneven, which it always is at the live head.
- **Precedent:** Niagara's ribbon tessellation; Yuksel, Schaefer and Keyser, "Parameterization and
  applications of Catmull-Rom curves" (2011). With `Subdivisions = 1` the band runs straight between
  points: lightning uses that to keep its corners sharp.

### Width and UVs along the ribbon
- **What:** `WidthAlongStrip` scales width by position along the ribbon, from 0 at the head to 1 at the
  tail, on top of each point's size over its age. The texture either stretches over the whole ribbon or
  repeats every `TileLength` world units. Tiled UVs are pinned to where each point was laid, so the
  pattern stays put in the world, and can scroll along it (`UVScroll`).
- **Precedent:** Unity Trail Renderer **Width** curve and **Texture Mode** Stretch and Tile; Niagara
  ribbon **UV0** Scaled Uniformly and Tiled Distance.

### Fading together
- **What:** With `FadeTogether`, a strip's points don't age while the emitter feeds it. When it
  detaches, they all start aging together over the emitter's lifetime.
- **Why:** A seeker's thread should hang in the air for the whole volley and then dissipate as one,
  instead of being eaten from its tail while the bolt is still flying.
- **Precedent:** Fading a ribbon by an emitter- or system-level age instead of per-particle age, as Niagara
  ribbons commonly do: points with long lifetimes are killed or faded when the emitter finishes.

### Motion along the ribbon
- **What:** `MotionAlongStrip` scales how far each point moves (turbulence, acceleration, inherited
  velocity) by its place in the strip, from 0 at the head to 1 at the tail. 0 pins a point.
- **Why:** It lets a ribbon sway in the middle while its ends stay where the bolt left and landed: a
  thread tied at both ends, a tether, a vine at its root. In the end Magic Missile keeps its threads
  almost still, so this mostly guards the launch and impact points against the little drift they have.
- **Precedent:** Unity VFX Graph's particle index in strip and Niagara's normalized ribbon link order,
  used to drive per-particle forces along a ribbon.

### Turbulence that moves the ribbon together
- **What:** A ribbon's turbulence is gentler and broader than a puff's (the smoke trails use strength 6
  at frequency 0.25, where puffs use 8 at 0.4), so neighbouring points move nearly together. Across its
  width the band keeps the side it had at the sample before, rather than flipping when the tangent turns
  through the view direction.
- **Why:** With fine, strong turbulence one point overtook the next, the band folded over itself and
  showed as a dark, twisted sliver, worst seen from above. Broad turbulence keeps the points in order.
  Keeping the side continuous makes a ribbon that curls edge-on narrow there instead of turning inside
  out.
- **Precedent:** Ribbon noise sampled smoothly along the length (Niagara curl noise on ribbon particles,
  Unity VFX Graph strips); a twist-free frame along a curve (parallel transport, as trail and ribbon
  renderers keep their sides: Unity Trail Renderer's View alignment, Niagara's ribbon facing).

### Restarting mid-frame
- **What:** Whatever drives an emitter sets `Restarted` when the emitter starts again at `LastPosition`
  part-way through a frame and has already moved on, such as a bolt launched mid-frame. The ribbon ends
  its strip and begins the next exactly at that point, then lays points along the distance already
  travelled.
- **Why:** Without it, a bolt launched between frames starts its trail where it happens to be at the
  frame's end, so trails from one launch point visibly start in different places.
- **Precedent:** Niagara's **Interpolated Spawning** and the same sub-frame spawn the sprites already use;
  this extends it to the first point of a new strip.

### Strips laid whole
- **What:** `BurstStrip` lays a complete strip through a list of points at once: it has no live head, and
  its points share one birth, so they live and fade together.
- **Why:** A lightning arc exists all at once; it is not the trail of anything moving.
- **Precedent:** Niagara beam emitters and Unity VFX Graph strips spawned in a single burst.

## Glowing colour over a light background
- **What:** `EmissiveOpacity` makes emissive particles cover part of what's behind them, from 0 (purely
  additive) to 1 (a premultiplied blend, opaque where the shape is solid).
- **Why:** Additive light only brightens. Over the light ground and sky, Magic Missile's pale blue washed
  out to white; some opacity keeps the colour.
- **Precedent:** Unity's **Premultiply** particle blend mode; Unreal translucent materials with both
  emissive and opacity.

## Seeking projectiles

### Live steering at a fixed step
- **What:** A seeking bolt (`SeekingPath`) flies at constant speed and steers with Reynolds' wander plus
  seek. The wander turns it at random, with some memory (`WanderPersistence`). The seek pulls its heading
  toward the target:
  - weakly at first, held on a leash (`HomingBase`) so it can't wander off;
  - harder as the flight goes on (`HomingStart`, `HomingRate`);
  - harder still up close (`HomingCloseRange`), so it never ends up orbiting the target.

  A height band (`MinHeight`, `MaxHeight`) turns it back toward level flight, and `VerticalWander` keeps
  it mostly horizontal. It steers during the flight toward wherever the target is now, in fixed steps
  of 1/128 of the nominal `FlightTime`, independent of the frame rate. The simulation runs up to one
  step ahead and the head is drawn between the last two steps. A bolt lands when it reaches its target,
  and its trail stays where it struck, even if the target moves on.
- **Why:** Darts that wander, double back and then home in read as magic hunting its target. Constant
  speed keeps every dart equally fast. When the path was instead retimed to land at a fixed time, a
  looping dart raced while a straight one crawled. Steering live follows a moving target. An earlier
  version simulated the whole flight at launch, which flew to where the target used to be. The fixed
  step keeps flights identical at any frame rate for the same seed and target motion.
- **Precedent:** Craig Reynolds, "Steering Behaviors For Autonomous Characters" (GDC 1999): wander and
  seek; homing as in Unreal's `ProjectileMovementComponent` (Homing Target, Homing Acceleration).
  Fixed-step simulation drawn between steps: Glenn Fiedler, "Fix Your Timestep!" (2004).

### Volleys
- **What:** A `VolleyDefinition` fires several seeking bolts at up to eight targets:
  - **Launch sides:** each bolt leaves on its own side of a fan (`FanArc`).
  - **Spacing:** bolts launch `Interval` apart, and each lands whenever it catches its target.
  - **Target order:** bolts go to targets round-robin (ABCAB) or grouped (AABBC) (`VolleyTargetOrder`).

  `MoveTarget` moves a target mid-volley: bolts in flight steer after it, and later bolts set off
  toward its new place. When `HoldTrailsAfterImpact` is set, threads stay in the air after each bolt lands and are released
  together when the last one has landed.
- **Why:**
  - **Spacing:** with even launches the darts feel like one rhythm. Spacing by hit made the release
    uneven, and it can't be exact against live steering, since a flight's length isn't known until it
    lands.
  - **Target order:** round-robin shows every target being struck early. Both orders stay as data, since
    the choice is a game-design one.
- **Precedent:** Volleys of missiles fired at a fixed interval are the norm for this spell type, as in
  World of Warcraft's Arcane Missiles (one missile per channel tick). Spreading hits over several targets
  is a design choice, not an engine technique.

## Chain lightning

### Arcs by midpoint displacement
- **What:** Each link of the chain is an arc between two points. The line is halved six times, and each
  new midpoint is pushed sideways at random by an offset that shrinks every level (`Jaggedness`,
  `Roughness`). Each arc is drawn twice with `BurstStrip`: a thin white-hot core and a wide faint glow.
- **Why:** Lightning is jagged at every scale. Halving gives that from a handful of numbers, with no
  texture.
- **Precedent:** Fournier, Fussell and Carpenter, "Computer Rendering of Stochastic Models" (1982); the
  noise on Unreal Cascade's beam emitters and Niagara beams.

### Hops and re-strikes
- **What:** The bolt reaches each next target `HopDelay` after the last. Each link re-strikes in a new
  shape every `RestrikeInterval` for `LinkDuration`, so for a moment the whole chain flickers at once. A
  link's first strike fires its impact burst and a flickering light at the target.
- **Why:** The short hop delay makes the bolt read as jumping from target to target, and re-striking
  gives real lightning's flicker.
- **Precedent:** Beam emitters that re-randomise their noise on an interval (Cascade beam **Noise
  Frequency** and update rate, Niagara beams re-spawned per tick).

### Seeded random per strike
- **What:** Each strike draws its shape from a fresh `XorShiftRandom`, seeded by cast, link and strike
  number. It's a value type with a 32-bit state, and its seed is scrambled with an integer-hash finalizer
  first.
- **Why:** Re-seeding is free and allocates nothing. The same seed always strikes the same way, so
  replays and captures are identical. Neighbouring seeds don't start alike.
- **Precedent:** George Marsaglia, "Xorshift RNGs" (Journal of Statistical Software, 2003); Thomas Wang's
  32-bit integer hash for the scramble.

## Soft particles

### Fade against the scene's depth
- **What:** Sprites and ribbons fade out over `SoftDistance` in front of the opaque surface behind
  them: alpha × saturate(gap / `SoftDistance`), where the gap is the distance from the particle back to
  that surface along the pixel's ray. New emitters default to 0.4 m. Sprites meant to lie on a surface
  (world-aligned ground rings and marks) set it to 0. This replaces the earlier `GroundFade`, which only
  knew about a flat ground at one height.
- **Why:** Without it, a sprite that passes into the ground, a log or a rock is cut along a hard
  straight line that gives away the flat card. With it, flames and glow sink into the logs and dust
  settles around the rocks.
  - **Default 0.4 m:** 0.8 m faded the base of the fire out of its logs, so it seemed to float; 0.2 m
    barely differed from hard.
  - **Distance per emitter:** big smoke and small sparks want different fades, so each emitter can set
    its own.
- **Precedent:** Tristan Lorach, "Soft Particles" (NVIDIA, 2007); Unity's **Soft Particles** (URP
  Particles shaders' Near and Far Fade); Unreal's **DepthFade** material node; Godot's **Proximity
  Fade**. All three engines default to about 1 m as a starting point that artists tune down. The
  standard next step is a fade relative to each particle's size, which Unreal materials often build by
  scaling DepthFade by the particle radius.

### Scene depth written by the opaque pass
- **What:** The opaque pass (ground, logs, target posts, opaque mesh particles) draws into two targets
  at once: the colour, and a 32-bit float target holding each pixel's distance from the camera, cleared
  to far. The translucent pass binds only the colour target and reads the distance as a texture.
  Distance from the camera is cheap to compute in every shader. Along one pixel's ray, the difference
  between two such distances is the gap between the surfaces.
- **Why:** MonoGame can't bind its depth buffer as a texture, so the depth has to be written as a
  colour. Writing it alongside the colour costs no extra draws. A depth pre-pass would draw every
  opaque mesh twice.
- **Precedent:** Engines that can read the hardware depth buffer copy or sample it instead (Unity URP's
  Copy Depth pass, Unreal's SceneDepth). Writing linear depth to a render target of its own is what
  renderers did where the depth buffer couldn't be read, as in CryEngine 2 (Martin Mittring, "Finding
  Next Gen: CryEngine 2", SIGGRAPH 2007). It also matches how deferred renderers carry depth in their
  G-buffer.
- **Reading it back:** Each particle pixel reads the distance at its own position on the target
  (`VPOS`, `SV_Position` in later shader models). No matrix or interpolator is needed, and this is how
  Unreal (`PixelPosition`) and Godot (`FRAGCOORD`) find a pixel's screen position. The pixel position is
  rounded down and centred on its texel, which holds whether a platform reports a pixel's corner or its
  centre. Projecting the world position again in the pixel shader was rejected. MonoGame's effect
  compiler trims a matrix to the registers the shader uses. A partly used matrix then breaks the pixel
  shader's other parameters on DesktopGL. Passing the projection as separate vectors avoids that, but it
  adds a projection and a divide to every particle pixel, and it measured slower. Carrying the clip
  position through interpolators costs the same as `VPOS` but uses up spare interpolator slots.
- **Difference:** Direct3D needs feature level 9.3 or higher for the second target. Distortion sprites and the
  campfire's flame shader don't fade yet.

## Randomness per emitter
- **What:** Each emitter draws its particles' randomness from its own `XorShiftRandom` sequence. The
  sequence is seeded when the emitter registers, from a scene seed and the emitter's slot, and it lives
  in an engine-side array beside the emitters, so effect definitions never see it. Ribbon points and
  strips draw from their emitter's sequence too.
- **Why:** With one shared sequence, anything that changed how many particles one effect spawned, or
  when, changed every other effect's particles: a homing bolt landing a moment later re-rolled the frost
  sparks. Per-emitter sequences keep each effect's look independent of the rest of the scene, so
  side-by-side comparisons isolate the change being judged.
- **Precedent:** Unity's Particle System per-system **Random Seed**; Niagara's per-emitter **Random Seed**
  with **Deterministic Random**. The standard next step, once spawning goes parallel or to the GPU, is a
  counter-based generator that hashes the emitter's seed with each particle's spawn index and keeps no
  state at all (Salmon et al., "Parallel Random Numbers: As Easy as 1, 2, 3", SC 2011).

## Sources
- [Niagara Mesh Renderer reference](https://dev.epicgames.com/documentation/en-us/unreal-engine/render-module-reference-for-niagara-effects-in-unreal-engine)
- [Unity Particle System: Renderer module (Mesh render mode, alignment, pivot)](https://docs.unity3d.com/Manual/PartSysRendererModule.html)
- [Unity HDRP: Lit shader, transparency inputs (Transparent Depth Prepass)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@latest/index.html?subfolder=/manual/Lit-Shader.html)
- [Unity Particle System: Collision module](https://docs.unity3d.com/Manual/PartSysCollisionModule.html)
- [Unity ShaderLab: Offset command](https://docs.unity3d.com/Manual/SL-Offset.html)
- [Godot 4: Using decals](https://docs.godotengine.org/en/stable/tutorials/3d/using_decals.html)
- [Godot 4: Decal class reference](https://docs.godotengine.org/en/stable/classes/class_decal.html)
- [The devil is in the details: idTech 666 (Sousa and Geffroy, SIGGRAPH 2016)](https://advances.realtimerendering.com/s2016/index.html)
- [DOOM (2016) graphics study (Courrèges)](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- [Unity URP Decal Projector](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@latest/index.html?subfolder=/manual/renderer-feature-decal.html)
- [Unreal Engine: Decal materials and DecalLifetimeOpacity](https://dev.epicgames.com/documentation/en-us/unreal-engine/decal-actors-in-unreal-engine)
- [Unity Trail Renderer](https://docs.unity3d.com/Manual/class-TrailRenderer.html)
- [Parameterization and applications of Catmull-Rom curves (Yuksel, Schaefer and Keyser, 2011)](https://www.cemyuksel.com/research/catmullrom_param/)
- Andrew J. Hanson and Hui Ma, "Parallel Transport Approach to Curve Framing" (Indiana University, 1995)
- [Unity standard particle shaders: blend modes](https://docs.unity3d.com/Manual/StandardParticleShaders.html)
- [Steering Behaviors For Autonomous Characters (Reynolds, GDC 1999)](https://www.red3d.com/cwr/steer/gdc99/)
- [Fix Your Timestep! (Fiedler, 2004)](https://gafferongames.com/post/fix_your_timestep/)
- [Unreal Engine: UProjectileMovementComponent](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/GameFramework/UProjectileMovementComponent)
- [Computer Rendering of Stochastic Models (Fournier, Fussell and Carpenter, 1982)](https://dl.acm.org/doi/10.1145/358523.358553)
- [Xorshift RNGs (Marsaglia, 2003)](https://www.jstatsoft.org/article/view/v008i14)
- [Parallel Random Numbers: As Easy as 1, 2, 3 (Salmon et al., SC 2011)](https://www.thesalmons.org/john/random123/papers/random123sc11.pdf)
- [Soft Particles (Lorach, NVIDIA, 2007)](https://developer.download.nvidia.com/whitepapers/2007/SDK10/SoftParticles_hi.pdf)
- [Unreal Engine: Depth material expressions (DepthFade)](https://dev.epicgames.com/documentation/en-us/unreal-engine/depth-expressions-in-unreal-engine)
- [Godot: BaseMaterial3D (Proximity Fade)](https://docs.godotengine.org/en/stable/classes/class_basematerial3d.html)
- [Finding Next Gen: CryEngine 2 (Mittring, SIGGRAPH 2007)](https://advances.realtimerendering.com/s2007/index.html)
- [HLSL semantics (VPOS, SV_Position)](https://learn.microsoft.com/en-us/windows/win32/direct3dhlsl/dx-graphics-hlsl-semantics)
- [Unreal Engine: Coordinates material expressions (PixelPosition)](https://dev.epicgames.com/documentation/en-us/unreal-engine/coordinates-material-expressions-in-unreal-engine)
- [Godot: Spatial shaders (FRAGCOORD)](https://docs.godotengine.org/en/stable/tutorials/shaders/shader_reference/spatial_shader.html)

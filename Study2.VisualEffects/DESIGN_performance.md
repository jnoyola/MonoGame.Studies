# Design: Performance (Stage 2.4)

The techniques behind stage 2.4, why each one is there, and the shipping-engine or published precedent it
follows. Where our implementation differs from the standard one, the entry says so and names the standard
alternative.

## The load

### A crowd of the showcase's effects
- **What:** R adds a crowd to the scene: 100, 250, 500 or 1000 copies of the showcase's ten effects,
  interleaved on a 40 by 25 grid 4 u apart, filled from the centre. The camera fits the whole patch on
  screen from about 37 degrees down (steeper than Study 1's 25, so the wide patch fills more of the
  screen's height). Each copy fires on the shared cycle at its own phase (spread by the golden ratio), so
  the load is steady rather than peaking on one frame. E plays one kind alone everywhere, to single out its cost. Travelling
  effects fly short paths within their own place.
- **Why:** Optimizations are judged on real content under a heavy, repeatable load, not on a synthetic
  test. A crowd of the same effects is what a busy fight looks like, and soloing one kind shows where the
  time goes.
- **Precedent:** Study 1's 1000-character crowd. Engines profile effects in place, with a breakdown per
  system or emitter: Unreal's Niagara Debugger (performance per system and emitter) and Unity's Profiler
  particle markers.
- **Difference:** The crowd is a fixed testbed in the scene, not a level a designer builds.

### The Profile build configuration
- **What:** `Profile` is the Release build with the measurement tools compiled in (`Directory.Build.props`).
  Every number comes from it; Release ships without the tools.
- **Why:** Debug code is unoptimized, so its costs mislead, and Release has no instruments.
- **Precedent:** Unity's Development Build (an optimized player with the profiler attached) and Unreal's
  Test configuration (near-shipping, with profiling).

## Draw calls

### Batching by emitter template
- **What:** Every emitter belongs to a batch: the emitters registered from the same template (the same
  emitter of the same kind of effect, in every place it stands) share one, so its instances can draw
  together: in one draw when order doesn't matter (opaque meshes, distortion), and in runs of neighbours
  in the back-to-front order when it does (see Draw order between effects).
  The one per-instance value the shader needs, the centre for lit volume normals, travels with each
  particle's vertex. One effect alone has one emitter per batch, so it draws exactly as before.
- **Why:** A crowd of a hundred fireballs drew each emitter once per fireball: over 6500 draws a frame, and
  the CPU cost of a draw call dominated the frame.
- **Precedent:** Batching by material and render state: Unity's dynamic batching and SRP Batcher, Unreal's
  automatic instancing of mesh draws. Niagara draws each emitter's renderer once for all its particles.
- **Difference:** Engines batch by material automatically at draw time; here the template is known when
  effects register, so the batches are fixed at load.

### Batches matched by render settings
- **What:** An emitter whose template has no batch yet joins any batch that renders exactly as it does
  (the same settings the draw reads: texture or mesh, shading, sort order), so emitters that differ
  only in how they spawn and move share a batch, even within one effect or across kinds. Frost Nova's
  three spike rings, for example, are now one batch, which its draw order turns into one run. Single-layer
  emitters keep their own batches: each single-layer draw blends once as one layer, so merging two would
  flatten layers that the effect stacks.
- **Why:** The template key kept apart emitters that render the same. In the 1000-effect crowd at 720p,
  draws fell from about 3,140 to 1,600 a frame (translucent runs from about 1,100 to 730), and drawing
  from 3.7 to 2.5 ms, about 0.7 µs a draw: the frame went from 10.4 to 9.3 ms at 720p and from 11.7 to
  10.7 ms at 4K on one thread. With the game thread on, the frame stays the same (7.5 ms at 720p), because
  the game thread sets it; the render thread gains slack. Where merged sprites interleave, they now sort back to front
  together instead of one emitter after another, a change of a few pixels in a frame.
- **Precedent:** Batching by material rather than by object: Unity's SRP Batcher and dynamic batching
  group draws that share a shader and its settings, and Unreal's mesh draw pipeline merges draws with
  identical state.
- **Not done:** Nothing further here: a mesh emitter's variants now draw in one call (see One draw for
  all of a mesh's variants).

### One draw for all of a mesh's variants (experimental)
- **What:** A mesh emitter draws all its variants (the ice's six spike shapes, the rocks' six stones) in
  one instanced draw per run, two with the depth prepass, instead of one per variant. The variants'
  positions, welded, go to the shader as a constant array; each triangle corner of the draw stores, per
  variant, which position it is, and the vertex shader picks its instance's variant (vertex pulling).
  Each instance draws as many triangles as the largest variant has; the smaller ones pad with zero-area
  triangles at the origin. Instances are no longer sorted by variant, so gathering them is one pass.
  Welding is lossless here because the mesh keeps positions only (facet normals come from derivatives):
  the exported parts split vertices per face, about 60 per shape for 13 distinct positions.
- **Why:** Mesh draws were about half the draw calls in the 1000-effect crowd. Draws fell from about
  1,600 to 830 a frame. Measured in one session with joining across effects still on (since removed;
  see Draw order between effects): draws 1,290 to 640, drawing 2.3 to 1.9 ms, the frame 9.85 to 9.4 ms
  at 720p on one thread and 13.6 to 13.0 ms at 4K, which is GPU-bound. Frames match except where single-layer ice overlaps itself (0.01% of pixels):
  its first fragment wins, and instances now draw in particle order rather than grouped by shape.
- **Precedent:** Emil Persson's merge-instancing (Avalanche Studios, SIGGRAPH 2012) draws different
  meshes in one instanced call by fetching vertices in the vertex shader. The array lookup by a
  per-vertex index is the bone palette of matrix-palette skinning (MonoGame's SkinnedEffect).
- **Standard alternative:** Multi-draw indirect, one sub-draw per variant from one call
  (glMultiDrawElementsIndirect, D3D12 ExecuteIndirect), which MonoGame doesn't expose. Merge-instancing
  fetches from a buffer or texture, but MonoGame's OpenGL effect compiler (MojoShader) rejects texture
  samplers in vertex shaders, so the positions sit in constants: at most 160 distinct positions and 16
  variants per mesh set, checked at load. Larger meshes would need multi-draw or a draw per variant.
- **Rejected:** Drawing every variant's triangles for every instance and collapsing the ones not its own
  (a per-vertex variant index compared in the shader). It saved the same CPU, but the GPU still set up
  and discarded the other variants' triangles, about a million a frame, and at 4K the frame got 0.3 to
  0.5 ms slower; welding didn't help, since the cost was triangles, not vertices.

### One upload per frame, discarding the last
- **What:** All sprite vertices are built into one array and uploaded once per frame, discarding the buffer's
  previous contents. Ribbons do the same with their own buffer. Mesh particles, uploaded per draw, write
  each draw after the frame's earlier ones in one buffer, discarded only at the frame's first.
- **Why:** Uploading per draw into the same buffer made the driver keep a copy for every draw still in
  flight, so its memory grew with the number of draws before levelling off. One upload per frame keeps
  memory flat at what the game allocates.
- **Precedent:** Buffer renaming: Direct3D's `Map` with `D3D11_MAP_WRITE_DISCARD`, OpenGL buffer orphaning
  (the OpenGL wiki's Buffer Object Streaming); `D3D11_MAP_WRITE_NO_OVERWRITE` for appending within a
  frame.

### Ribbon strips joined into one draw
- **What:** A ribbon batch's strips (every instance of a ribbon template) are written as one triangle strip,
  joined by repeating the vertex on either side of each join; the triangles across a join have no area.
- **Why:** Each strip was its own draw call.
- **Precedent:** Degenerate triangles to join strips, the standard way to draw many triangle strips in one
  call (Direct3D's Triangle Strips documentation).
- **Difference:** The joins flip the winding, which matters only because ribbons draw both faces anyway.

### One material for all sprites
- **What:** Every batch's render settings, which used to be set as shader parameters before each draw, are a
  row of a float texture (the material table), and the sprite masks are packed into one atlas at load,
  texels copied exactly with a border of repeated edge texels. Each sprite vertex carries its batch's row
  and its orientation mode; one sprite technique picks the orientation per vertex and the pixel shader reads
  the settings it needs (only the lit and heat rows when they apply). Adjacent translucent runs of plain
  sprites in the back-to-front order then draw as one. Single-layer sprites (their own stencil value),
  ribbons and meshes still draw on their own. Sprites lying on the ground are pulled a fraction of their
  distance toward the camera in the vertex stage instead of a rasterizer depth bias, so they need no state
  of their own.
- **Why:** After batching by template, the crowd still drew about 3,000 translucent runs a frame, each a
  draw call and a dozen parameter changes; the CPU cost per draw was about 1.3 microseconds. Now about
  950. The order within each run is kept, so the image is the same to rounding: masks sampled from the
  atlas differ in the last bits of their filtering weights. The ground pull moves ground sprites a few
  centimetres where the old depth bias, a constant in depth-buffer units, moved distant ones about a unit,
  through the rocks resting on them.
- **Precedent:** One shader with per-particle material data read from buffers or textures (Niagara and
  Unity VFX Graph GPU particles read attributes per particle; "uber shader" material tables). Atlases of a
  scene's sprites so different textures batch (Unity's Sprite Atlas, SubUV texture sheets). Niagara's sprite
  renderer Camera Offset moves sprites toward the camera in the vertex stage.
- **Difference:** MonoGame on OpenGL has no buffer textures and no texture reads in the vertex stage, so the
  table is a float texture read per pixel, and what the vertex stage needs (the orientation mode) travels in
  the vertex.

### Instanced scenery and flame quads
- **What:** The campfire logs and the target markers are each baked at load into one mesh (a model's parts
  under their bone transforms) and drawn instanced, one draw for every copy in the frame, each copy's world
  transform a per-instance vertex; the frame's lighting parameters are set once for both. The flame-shader
  quads (the toon campfire's flame, the toon fireball's head) carry their transform and all their shader
  settings as per-instance vertex data handed to the pixel shader, so every flame sharing a mask is one
  draw: two in the crowd.
- **Why:** In the crowd each log, each flame and each marker was its own draw with its own parameter
  uploads: about 900 of the frame's 3,960 draws. Now about 3,050; on one thread the 720p frame went from
  12.3 to 11.8 ms. With the shared sprite material, the 1000-effect frame now takes 9.0 ms at 720p with
  the game thread (11.8 on one thread) and 17.7 ms at 4K (17.0 on one thread), where the GPU is the
  limit. The flames are opaque (alpha-clipped,
  depth-written), so drawing them grouped by mask rather than in order changes nothing; the image differs
  in a few pixels a frame at flame band edges, from rounding of the interpolated settings.
- **Precedent:** Hardware instancing of repeated props (Unity's GPU instancing, Unreal's Instanced Static
  Mesh component), with per-instance material values (Unity's per-instance properties, Unreal's
  per-instance custom data).
- **Difference:** The vertex stage on MonoGame's OpenGL can't read textures or buffers, so the per-instance
  values are vertex attributes, passed to the pixel shader through interpolators (constant over each quad).

## Sorting

### Radix sort of particle indices
- **What:** Each frame the particles are put back to front by sorting their indices on the squared distance's
  bits (a non-negative float's bits order as the float does): a least-significant-digit radix sort, four
  passes of eight bits. The particles themselves stay where they are. Each particle's emitter is noted in a
  compact array during the same pass, so gathering by run never reads the large particles out of order.
- **Why:** Sorting the particles themselves, each about 170 bytes, by comparison moved far more memory than
  sorting 4-byte keys, and a radix sort is linear in the count.
- **Precedent:** Radix sorts for particle depth order: Niagara's GPU sort and AMD FidelityFX Parallel Sort;
  Pierre Terdiman, "Radix Sort Revisited" (float keys).

### Draw order between effects
- **What:** Each effect instance (the emitters registered together as one effect) is placed back to front
  by the distance to the centre of its particles' bounds, gathered during the sort pass; its emitters draw
  in their sort order within it. Consecutive draws of one batch in that order merge into one draw (a
  run), each with its particles back to front. Opaque meshes and distortion keep one draw per template.
- **Why:** Drawing by template alone, in a fixed order, let an effect behind another draw over it (a
  fireball's explosion over the nearer campfire smoke). Translucency only blends correctly back to front.
- **Precedent:** Unity sorts transparent renderers by distance, batching only adjacent draws; Unreal sorts
  translucent primitives by their bounds; Niagara's Sort Order Hint orders emitters within a system.
- **Difference:** Particles sort within each run, not across effects, so two effects that interpenetrate
  still layer as wholes, as in Unity and Unreal.
- **Not done:** Joining a draw into an earlier run of its batch when nothing drawn in between shares a
  pixel with it (Godot 3's 2D item reordering, with a screen grid instead of a lookahead). It was built
  and matched the frames pixel for pixel, but once a mesh's variants drew in one call it saved only about
  0.3 ms of drawing for 0.1 ms of overlap work in the 1000-effect crowd, and it made every renderer's
  screen bounds a correctness rule: a draw reaching past its bounds would blend out of order. Not worth
  it below about 0.5 ms.

### Shader parameters looked up once
- **What:** The particle shaders' parameters are looked up by name once at load and kept; values shared by
  every mesh draw in a frame (camera, lighting) are set once per frame.
- **Why:** MonoGame finds a parameter by name with a linear search, and each draw set about fifteen.
- **Precedent:** Unity's `Shader.PropertyToID`; Unreal's shader parameter bindings resolved at compile
  time.

## Threads

### Particle work as parallel jobs
- **What:** Simulation, building sprite vertices, simulating ribbon points and building ribbon strips run as
  parallel jobs on `ParallelWorkers` (see below). The particle pool stays one array: each job takes fixed slices of it and touches only its own items, so
  the result is identical on any number of threads. Spawning and removing dead particles stay on the
  game thread, which runs the jobs (see below); uploading is the render thread's. Ribbon strips are laid out before building, so each strip knows its range, and each
  slice has its own scratch memory. Jobs are made at load and reused.
- **Why:** The remaining frame cost was per-particle arithmetic on one core.
- **Precedent:** Unity's particle system C# jobs (`IJobParticleSystemParallelFor`) over the particle arrays;
  Niagara's CPU emitters on the task graph. Neither makes particles entities: particles are born and die
  too often for structural changes to pay.
- **Difference:** Dead particles are removed after the parallel step, each replaced by the last particle in
  the same order as removing them while stepping, so the pool (and so the frame) matches the serial result.

### Our own parallel-for: workers that spin before sleeping, and a caller that helps
- **What:** `ParallelWorkers` keeps one worker thread per other core. A run hands out numbered slices from
  one counter (tagged with the run's number, so a late worker can never take a slice of the next run); the
  calling thread takes slices too, then spins until the last one is done. Idle workers spin for 0.5 ms
  before sleeping on a semaphore, so the jobs within one frame find them awake; a run after a longer gap
  wakes the sleepers. Nothing is allocated per run.
- **Why:** On Arch's scheduler (ZeroAllocJobScheduler), each job's slices were all done about 0.7 ms after
  dispatch, but `JobHandle.Complete` returned about 1.5 ms later: four jobs a frame left the game thread
  waiting about 5.7 ms of a 20 ms frame. Taking slices on the game thread and spinning on our own counter
  didn't help, since `Complete` still waited on the scheduler. Benchmarks run jobs back to back with the
  workers awake, so they don't show this; a game frame alternates short bursts with idle time. The new
  workers cut the frame at 1000 effects from 20.4 to 14.7 ms with identical results. The wait belongs to the
  scheduler's `IJobParallelFor` path: Arch's own parallel queries (Study 1's animation) don't show it, paced
  or uncapped. Run on these workers over the query's chunks, they gain about 0.25 ms (5% of Study 1's
  uncapped CPU frame).
- **Precedent:** Unity's job system (workers spin, then sleep on a semaphore; `JobHandle.Complete` runs jobs
  on the waiting thread; Unity's 2022.2 job system work cut exactly this wake-up and sleep overhead) and
  Unreal's task graph (the waiting thread helps).
- **Difference:** One run at a time from one thread, with no dependencies between jobs: the frame runs its
  jobs in sequence. Arch is still the ECS in Study 1; only its scheduler is replaced here.

### A game thread and a render thread, a frame apart
- **What:** The simulation and everything its drawing needs run on a game thread (`FrameThread`). It
  prepares each frame into a render packet: the view, the particle draw runs with their sprite, ribbon and
  mesh vertices built, the lights and decals binned, the flame quads and the logs. MonoGame's main thread,
  which owns the OpenGL context, is the render thread. It uploads and draws the frame before from the
  other packet while the game thread simulates the next, then waits for it. It never reads the simulation:
  each batch's emitter render settings are copied at load, and the per-frame part (a volume normal's
  centre) goes through the packet. Lights and decals are split into a CPU half (in the packet, binned on
  the game thread) and a GPU half (render thread only). Input is applied between frames, while the game
  thread is idle. Two packets, allocated at load: nothing is allocated per frame.
- **Why:** The frame was the sum of simulation, draw preparation and draw submission on one thread. At
  1000 effects (720p) it now takes 11.5 ms instead of 14.9, with the render thread busy 7.4 ms instead of
  14.8 and the game thread about 9.7; at 1440p it takes 13.5 ms instead of 15.5, and at 4K, now bound by
  the GPU, 17.4 instead of 18.3. The image is the same, pixel for pixel, shown one frame later.
- **Precedent:** Unreal's game and render threads, the render thread a frame behind, with each primitive's
  per-frame dynamic data handed over (scene proxies); Destiny's extract step, which copies game state into
  render data (Tatarchuk, GDC 2015); Naughty Dog's per-frame data with several frames in flight (Gyrling,
  GDC 2015).
- **Difference:** Only one frame in flight, and the packet is copied out rather than built from
  persistent proxies (the effects here change every frame). It costs one frame of latency and the second
  packet's memory, about 70 MB (vertex arrays, and the light and decal data queued for upload).
- **Switchable, off by default:** without it, everything runs on the main thread in turn, through the same
  packet: the same image a frame sooner, at the cost of the two threads' sum. T turns the game thread on.
  Off is the default so no game gets latency or concurrency it didn't choose, as Godot defaults to one
  thread; drawing changes are verified in both modes so the threaded path doesn't rot. The game thread
  suits CPU-bound frames where both halves have real work. It doesn't pay where latency matters more than
  throughput (fighting, rhythm and competitive games, VR, unless input and the camera are re-read late), in
  light scenes (the showcase alone costs about 1.3 ms), where the GPU is the limit (the gain falls to 5% at
  4K while the latency stays), on machines with few cores or platforms without threads, or while
  debugging. Engines make it a setting for the same reasons: Unreal's `-onethread`, Unity's Multithreaded
  Rendering player setting, Godot's rendering thread model.
- **Not done:** Double-buffering the simulation itself, so the render thread draws from last frame's copy.
  Every piece of state the draw reads would need two copies kept in step, including long-lived emitters
  and slots, and nothing would stop draw code from reading the wrong one.

## Simulation

### Turbulence from a baked vector lattice
- **What:** The turbulence force samples a vector field baked once at load: three decorrelated value-noise
  channels at each point of a 32-cubed lattice that tiles, blended between the eight surrounding points
  with the same smooth weights. Before, each sample hashed the eight corners of each channel separately.
  The field's statistics (strength, smoothness, channels uncorrelated) are unchanged; the particular
  pattern differs. Effects set their drift with forces (the campfire's breeze) and use turbulence that is
  fine and scrolls quickly, so it wavers along the plume instead of pushing it one way, and no effect
  depends on which pattern the lattice holds.
- **Why:** Turbulence was about half of particle simulation time. A sample now costs about a quarter to a
  third as much (eight cached loads instead of 24 hashes), and the lattice (384 KB) stays in cache. It
  repeats every 80 units at the frequencies in use, far wider than an effect.
- **Precedent:** Unreal's vector fields and Unity VFX Graph's Vector Field Force: tiling baked 3D vector
  grids that particles sample. Perlin's reference noise likewise repeats its lattice (period 256).
- **Difference:** Baked at load from the same hash rather than authored in a DCC tool. Curl noise (Bridson
  2007) could be baked into the same lattice at no extra per-particle cost if clumping becomes visible.

### Effects spawned and released at runtime, from pools, as entities
- **What:** Effects are created and destroyed while the game runs. Everything costly an effect needs (its
  emitters and their batches, ribbon storage, textures, meshes, the effect object) is built at load as a
  pool of instances per kind, sized from content: as many of each kind as the testbed plays at once.
  Spawning takes a free instance, resets its emitters to the kind's registered ones, places it, and creates
  an Arch entity for it. Stopping tags the entity: it emits nothing more and its particles play out, then
  the entity is destroyed and the instance returns to its pool. Lights, decals and flame quads end when
  the effect stops. Per-frame work reads flat lists of the live effects and their emitters (and each
  order-independent batch's live emitters), kept up to date as effects spawn, stop and are released:
  each change costs only that effect's emitters, and a frame with no changes costs nothing. Effects that
  aren't playing cost nothing, and churn costs only what changed.
- **Handles:** Spawning returns an `EffectHandle`: the instance and which use of it this is (its
  generation, counted up at every release). Once the effect is over the handle refers to nothing, so
  stopping it twice, or late, can't stop whatever plays in that instance by then.
- **One-shots:** An effect that has fired everything, and whose lights and decals are over, is stopped by
  `StopFinished`, and released like any other once its particles die. The caller can spawn it and forget
  it. The testbed's own effects replay on a cycle in one instance, so they never finish.
- **Limits:** A pool that runs dry takes back a stopping instance of its kind early, cutting its
  particles short. The world's chunks and recycled ids are sized at load, so spawning, stopping and
  releasing allocate nothing.
- **Why:** A game creates and destroys effects all the time, so a fixed set of effects shown or hidden
  doesn't fit. Registering emitters while the game runs would change batches and render settings under the
  render thread, and allocate. Pooling keeps all of that at load. Entities give the live set its
  iteration without a hand-kept list, and they're how anything that moves an effect (attaching it, its
  position and velocity) will reach it, through the same ECS path as the rest of the game. Particles stay
  in the pooled buffers, not entities: thousands are born and die each frame.
- **Precedent:** Niagara's component pool (components prepared once, reset and reused, released
  automatically when the system completes) and Deactivate (spawning stops, live particles finish); Unity's
  ObjectPool and ParticleSystem.Stop with StopEmitting. Niagara effect types cap instances and cull the
  oldest. Niagara's pool can release a component by itself when it completes (AutoRelease), and Unity's Stop
  Action acts once a system has stopped and its particles have died. Per-slot generation counters are Weissflog's
  "Handles are the better pointers". Niagara and VFX Graph also keep particles in per-emitter buffers. Archetype ECS (Arch, Unity
  Entities) iterates live entities by chunk and filters by tag components.
- **Difference:** Arch is used for storage and queries only. The per-frame loops read the lists above,
  not its chunks (re-gathering them every frame cost more than keeping them up to date), and parallel work
  stays on our own workers (see Threads). Arch's job scheduler was
  slower here. Iteration order follows the entities' history (removal moves the last entity into the
  gap), which is still deterministic for the same inputs: each emitter keeps its own random sequence, so
  order never picks randomness.

## Content

### Smoke trails as ribbons
- **What:** Both fireballs' smoke trails are ribbons (two strips each, 72 points 0.4 u apart, three
  curve segments between points, the texture tiled by distance) instead of 400 puffs a second. The
  ribbons keep each trail's colour, growth over age and noise. The toon trail keeps its hard
  single-layer edge, and the incandescent trail its soft lit gas.
- **Why:** The trail puffs were about 20k of the 1000-effect crowd's 70k particles, the largest share of
  any one layer. A ribbon draws the same path from far fewer points, and stays continuous where puffs
  bead at speed. In the crowd, particles fell from 70k to 50k and the frame from 11.5 to 10.4 ms at 720p
  and from 12.9 to 11.7 ms at 4K (one thread, measured back to back). Simulation got about 1.3 ms
  faster; drawing got about 0.15 ms slower, because each ribbon breaks a run of sprites (about 960 to
  1,080 translucent draws).
- **Precedent:** Trails as ribbons or strips rather than spawned sprites: Niagara's Ribbon Renderer,
  Unity VFX Graph Particle Strips and the Trail Renderer. Profiling effects in place and trimming the
  largest emitter first, as Niagara's debugger and Unity's profiler are used.
- **Not done:** Trimming the incandescent impact's late smoke (fewer puffs, or smaller ones at the end of
  their life). It looked nearly the same and measured no faster: the crowd is bound by the CPU at 4K, not
  by smoke overdraw.

## Lighting

### Clustered forward lights and decals
- **What:** The view is cut into 32-pixel screen tiles and 16 depth slices, exponential in view depth
  (`ClusterBins`). Each frame the CPU lists every light in each cluster its sphere's bounding box touches
  (up to 1024 lights, 32 per cluster), and likewise every decal by its box's bounding sphere (up to 1024,
  32 per cluster), each kind in its own lists and in the order it was added. A lit pixel finds its cluster
  from its pixel position and view depth and evaluates only that cluster's lights and decals. The light
  falloff reaches exactly zero at a light's radius and a decal covers only its box, so leaving them out of
  farther clusters changes nothing.
- **Why:** The crowd lights hundreds of campfires, fireballs and strikes and leaves hundreds of scorches,
  cracks and frost rings. The 8-light and 16-decal lists kept only a few, so most of the crowd's fires
  cast no light and most marks never showed, and evaluating hundreds of either at every pixel would cost
  far more than the few that reach it.
- **Precedent:** Olsson, Billeter and Assarsson, "Clustered Deferred and Forward Shading" (HPG 2012);
  binning on the CPU as Avalanche did for Just Cause 3 (Emil Persson, "Practical Clustered Shading",
  SIGGRAPH 2015: 64-pixel tiles, 16 exponential slices) and id for Doom 2016 (Tiago Sousa and Jean Geffroy,
  "The Devil is in the Details", SIGGRAPH 2016). Unity URP's Forward+ and Godot 4's Forward+ renderers.
  32-pixel tiles as in Unity HDRP's clustered lighting.
- **Difference:** The lists reach the shaders as float textures (item data, each cluster's range, and
  the index lists four to a texel), since MonoGame's shader model has no structured buffers. The per-pixel
  loops run a fixed count and branch past the unused entries instead of breaking out: a `break` out of a
  pixel shader loop never exits on DesktopGL (MojoShader), so each pixel read on into the next cluster's
  lists.

### Cluster size and limits: nothing dropped in a dense crowd
- **What:** Tiles are 32 pixels (they were 64) and a cluster holds up to 32 decals (it was 16); lights
  keep 32.
- **Why:** A cluster over its limit drops entries, and which ones depends on what was added first, so in
  the 1000-effect crowd pieces of decals, cut to the tile's shape, popped in and out along bands of the
  view (at 720p, about 445 decal entries and 32 light entries dropped every frame). Far away, one 64-pixel
  tile covers many effects at nearly the same depth. Smaller tiles split them: no light is dropped (at
  most one entry, in about 1% of frames), and decals, whose spheres span several slices so that more
  slices barely help, fit within 32. The limit is paid by every pixel (the loops run a fixed count), so
  raising it isn't free in general: 64 lights cost about 2 ms a frame at 4K. 32 decals cost nothing
  measurable, and the smaller tiles make 4K about 2 ms faster on the GPU (shorter lists per pixel) for
  about 1.4 ms more CPU binning there, where the GPU is the limit.
- **Not done:** A fixed grid of tiles whatever the resolution (as Doom 2016 sizes its clusters) keeps the
  CPU cost flat, but at 4K its 94-pixel tiles made the GPU slower than 32-pixel tiles.

### Deferred lighting, switchable against forward
- **What:** L switches the opaque surfaces (ground, grid, logs, target posts) to a deferred path. They
  write a G-buffer: their emission into the HDR scene (whose depth buffer every later pass shares), their
  distance from the camera into the scene-distance target, albedo after decals (8-bit) and normals (half
  float). One full-screen pass then adds albedo times light: the scene light and the clustered point
  lights, through the same shader functions as forward, at the position rebuilt from the pixel's view ray
  and distance. Opaque mesh particles and all translucency stay forward. The two paths render the same
  image to within 8-bit rounding of the albedo.
- **Why:** To compare the two standard ways to light many lights on the same content. Deferred separates
  lighting cost from scene complexity (each lit pixel is shaded once, whatever its overdraw); forward
  avoids the G-buffer's bandwidth and keeps materials free. Here the opaque surfaces are cheap and seen
  once each, and the cost is in translucent particles, which no deferred renderer lights deferred, so
  forward stays the default.
- **Precedent:** Unity URP's rendering paths (Forward, Forward+, Deferred) chosen per project; Unreal's
  deferred renderer with translucency lit forward, and its forward option. G-buffer layout in the spirit of
  Unreal's GBufferA (normal) and GBufferB (albedo).
- **Difference:** The normals are half float, not 10:10:10:2 (MonoGame's `Rgba1010102` doesn't render on
  DesktopGL). Materials with more than albedo (the lit particles' specular, transmission and reflection)
  are forward only.
- **Not done:** Classic light volumes (each light drawn as its own shape, adding into the scene). They
  avoid the cluster lists but re-read the G-buffer and blend once per covering light, and the crowd's
  lights overlap heavily; the bandwidth this costs is why tiled and clustered lighting replaced them
  (Andersson, GDC 2011).

### Translucency lighting volume
- **What:** Point lights reach lit particles through a grid of 64 by 64 by 64 cells fitted to the lit
  particles' bounds, instead of each pixel looping over its cluster's lights. Each frame the GPU draws every
  light into the grid's slices it reaches (one instanced quad per light and slice), adding up colour and a
  luminance-weighted direction in two half-float textures; the slices are tiled 8 to a row in a 2D
  target. A particle pixel samples the grid at its own position (trilinear, four reads) and lights its
  own normal with two-band spherical harmonics: a light of colour C from direction l gives
  C (1/4 + n.l / 2). Cell sizes are powers of two and the grid's corner snaps to whole cells, so the grid
  stays put as the bounds move and lighting doesn't shimmer. The sun and key light stay per pixel. Ribbons
  use it too.
- **Why:** Under the overdraw of smoke, the per-pixel light loop was the costliest work on the GPU: at 4K
  the 1000-effect frame went from 29.8 ms, bound by the GPU, to 16.6 ms, bound by the CPU, at no CPU cost.
  The smoke near a campfire comes out within half a level of the per-pixel colour on average. Lights blur
  over a cell (about 0.6 u in the showcase, 4 u across in the crowd), which shows only as slightly dimmer
  highlights where a light touches smoke.
- **Precedent:** Unreal's translucency lighting volume (64 cells a side by default, an ambient and a
  directional texture, lights injected on the GPU, sampled by translucent materials per pixel or per
  vertex; snapped to whole cells). The directional term as the first two bands of the clamped cosine
  (Ramamoorthi and Hanrahan 2001).
- **Difference:** One grid fitted to the lit particles instead of Unreal's two cascades placed by distance
  from the camera, so a spread-out scene gets coarser cells; slices tiled into a 2D target, since MonoGame
  has no 3D render targets on OpenGL; each texture filled in its own pass, since with two targets bound
  only the second blended on DesktopGL. Unreal's default is the non-directional variant (one texture);
  this keeps the directional one, so lights shade each puff's near side.
- **Not done:** Lighting each particle on the CPU from its cluster's lights (one colour and direction per
  particle, in its vertex): it cost about 1.3 ms of CPU at 720p, and vertex shaders can't read textures on
  DesktopGL to do it on the GPU.

### Per-frame data written by drawing
- **What:** The light and decal textures are render targets, written each frame by drawing one-texel quads
  whose vertices carry the values (`GpuDataWriter`, `DataWrite.fx`), from one vertex upload. The quads are
  queued on the game thread (`GpuDataStaging`) and drawn on the render thread.
- **Why:** On desktop OpenGL, MonoGame's `Texture2D.SetData` ends with `GL.Finish`, so every texture
  upload makes the CPU wait for the GPU to finish all its queued work, about a millisecond a frame here.
  Drawing into a render target doesn't wait.
- **Precedent:** Writing data by rendering it, the route on APIs without buffer textures or unsynchronized
  uploads (GPU particle systems on OpenGL ES 2 and WebGL 1 keep their state in float textures written by
  draws). **Experimental** as a general upload path; the standard alternative is a mapped buffer or
  texture written without synchronization (D3D's `WRITE_DISCARD`, GL pixel buffer objects), which MonoGame
  doesn't expose.

## Pixels

### Sprites at full resolution
- **What:** Translucent sprites draw at the scene's own resolution, with their full shading.
- **Why:** At 4K the 1000-effect crowd spends about 4.4 ms of GPU time on sprites, and that cost is the
  pixels they cover, not their shading: turning off lighting, the translucency volume, soft particles,
  mask bumps, gloss or procedural noise each changed the frame by less than run-to-run noise (the mask
  reads cost about 0.4 ms), and discarding fragments that add nothing saved nothing. So cheaper shading
  isn't worth trading looks for; covering fewer pixels is the only lever.
- **Not done:** Drawing sprites at half resolution and upsampling them over the scene (Unreal's separate
  translucency screen percentage, Unity HDRP's low-resolution transparents; Cantlay, GPU Gems 3 ch. 23,
  with a depth-aware upsample). Built and compared: it saved 2.2 ms of 14.2 at 4K, but the difference
  showed on close inspection (softer fireball puffs, fainter small sparks), and low-resolution particles
  composite after all the others, so they draw over full-resolution effects in front of them. Neither
  engine enables it by default.

### Sprite outlines fitted to their masks (cutouts)
- **What:** Each sprite draws an octagon around the part of its mask that can show instead of a full quad.
  The outlines are fitted at load to every mask cell sprites use (and the unit circle of the round
  sprite), grown by a texel for bilinear reads and kept inside the quad, and reach the vertex shader as a
  constant array; each sprite carries its first outline and its count, and picks the one of the mask cell
  its seed selects. The octagon's sides face fixed directions (a k-DOP): always convex and covering every
  texel that can show, so the image is unchanged but for rounding.
- **Why:** Sprite cost at 4K is the pixels covered, and the smoke masks fill about a third of their quads.
  The crowd went from 14.0 to 12.3 ms at 4K; four corners (the trimmed rectangle) saved 1.4 ms, and the
  extra vertices of eight cost nothing measurable.
- **Precedent:** Unreal's particle cutouts (bounding geometry of 4 or 8 vertices fitted to each SubUV frame
  at import); Persson's particle trimming.
- **Difference:** Fixed side directions instead of a search for the smallest polygon: simpler and always
  valid, at some area. Ring masks (shock, ripple) keep their holes, as with any convex outline.

### Scene distance kept as a second target
- **What:** The opaque pass keeps writing each pixel's distance to a target of its own beside the colour
  (DESIGN_geometry.md, Scene depth written by the opaque pass), rather than the translucent pass
  reading the depth buffer.
- **Why:** MonoGame still can't sample its depth buffer (checked through 3.8.7-preview.1) and has no
  compute shaders to copy it, so there is no alternative to switch to. Leaving the second target unbound
  during the opaque pass (cleared to far, so the particles drew the same) didn't change the 4K crowd's
  frame (9.3–9.4 ms either way): the write costs nothing measurable.
- **Precedent:** Sampling or copying the hardware depth (Unity URP's Copy Depth, Unreal's SceneDepth)
  where it can be read; a linear-depth target of its own where it can't (CryEngine 2).
- **Not done:** Revisit when MonoGame can sample depth or run compute shaders (compute is planned for 4.0).

## Code structure

### Engine code as stores and systems
- **What:** The effects engine is two kinds of class. Stores hold the collections that last: flat arrays
  and simple accessors, with setup at load but no per-frame logic (particles and emitters, ribbon strips,
  batches, the effect pools and live lists, the particle renderer's resources). Systems do the per-frame
  work over the stores and keep nothing between frames but scratch (effect lifecycle, particle simulation,
  ribbons, draw order, vertex building, rendering). What one step of a frame hands the next is plain data
  named for what it is: the frame's draw lists, and the render packet the render thread draws from. Each
  system takes the stores and frame data it reads and writes in its constructor.
  The game creates them once and calls each system in order; what the game's effects do stays in the
  game, keyed by pool index, so the engine has no game types.
- **Why:** The frame is passes over the same shared arrays (simulation, sorting and vertex building all
  read the particles), and one class split across files gave every pass access to every field, with
  nothing saying what each one owns or needs. Separate classes state it, and can move into a library.
  The arrays stay flat and the loops stay over them, so the split costs nothing per frame.
- **Precedent:** Unity Entities and Bevy: data in components and resources, behaviour in systems run in
  order. Overwatch's ECS: systems hold no state, data lives in components and singletons.
- **Difference:** The standard alternative is a subsystem or server per feature that owns its data behind
  an interface (Godot's servers, Unreal's subsystems). That fits private data; here most passes need the
  same particle arrays, so shared stores fit better.

## Sources
- Iain Cantlay, "High-Speed, Off-Screen Particles" (GPU Gems 3, ch. 23)
- Unreal Engine documentation: separate translucency and its screen percentage
- Unity HDRP documentation: low resolution transparency
- Unreal Engine documentation: particle cutouts
- Emil Persson, "Particle Trimming" (humus.name, 2009)
- [Unreal Engine: Niagara Debugger](https://dev.epicgames.com/documentation/en-us/unreal-engine/niagara-debugger-for-unreal-engine)
- [Unity Manual: Profiler overview](https://docs.unity3d.com/Manual/Profiler.html)
- [Unity Manual: Development Build (Build Settings)](https://docs.unity3d.com/Manual/BuildSettings.html)
- [Unreal Engine: Build Configurations Reference](https://dev.epicgames.com/documentation/en-us/unreal-engine/build-configurations-reference-for-unreal-engine)
- [Unity Manual: Dynamic batching](https://docs.unity3d.com/Manual/dynamic-batching.html)
- [Unity Manual: Scriptable Render Pipeline Batcher](https://docs.unity3d.com/Manual/SRPBatcher.html)
- [Unreal Engine: Mesh Drawing Pipeline (automatic instancing)](https://dev.epicgames.com/documentation/en-us/unreal-engine/mesh-drawing-pipeline-in-unreal-engine)
- [Unity Manual: GPU instancing](https://docs.unity3d.com/Manual/GPUInstancing.html)
- [Unreal Engine: Instanced Static Mesh Component](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/Components/UInstancedStaticMeshComponent)
- [Unreal Engine: Niagara render module reference (Ribbon Renderer)](https://dev.epicgames.com/documentation/en-us/unreal-engine/render-module-reference-for-niagara-effects-in-unreal-engine)
- [Unity Manual: Trail Renderer](https://docs.unity3d.com/Manual/class-TrailRenderer.html)
- Unity Visual Effect Graph documentation: Particle Strips
- [Microsoft Learn: D3D11_MAP (WRITE_DISCARD)](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/ne-d3d11-d3d11_map)
- [OpenGL Wiki: Buffer Object Streaming](https://www.khronos.org/opengl/wiki/Buffer_Object_Streaming)
- [Microsoft Learn: Triangle Strips (Direct3D 9)](https://learn.microsoft.com/en-us/windows/win32/direct3d9/triangle-strips)
- [AMD FidelityFX Parallel Sort](https://gpuopen.com/fidelityfx-parallel-sort/)
- Pierre Terdiman, "Radix Sort Revisited" (2000)
- [Unity Scripting API: IJobParticleSystemParallelFor](https://docs.unity3d.com/ScriptReference/ParticleSystemJobs.IJobParticleSystemParallelFor.html)
- Ola Olsson, Markus Billeter and Ulf Assarsson, "Clustered Deferred and Forward Shading" (HPG 2012)
- Emil Persson, "Practical Clustered Shading" (SIGGRAPH 2015, Avalanche Studios)
- Tiago Sousa and Jean Geffroy, "The Devil is in the Details: idTech 666" (SIGGRAPH 2016)
- [Unity URP: Deferred rendering path](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/manual/rendering/deferred-rendering-path.html)
- [Unreal Engine: Forward Shading Renderer](https://dev.epicgames.com/documentation/en-us/unreal-engine/forward-shading-renderer-in-unreal-engine)
- [Unity URP: Forward+ rendering path](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/manual/rendering/forward-plus-rendering-path.html)
- [MonoGame source: Texture2D.OpenGL.cs (GL.Finish after uploads)](https://github.com/MonoGame/MonoGame/blob/develop/MonoGame.Framework/Platform/Graphics/Texture2D.OpenGL.cs)
- Johan Andersson, "DirectX 11 Rendering in Battlefield 3" (GDC 2011; tiled deferred)
- [Unreal Engine: Vector Fields](https://dev.epicgames.com/documentation/en-us/unreal-engine/vector-fields-in-unreal-engine)
- [Unity VFX Graph: Vector Field Force](https://docs.unity3d.com/Packages/com.unity.visualeffectgraph@17.0/manual/Block-VectorFieldForce.html)
- Ken Perlin, "Improving Noise" (SIGGRAPH 2002)
- Robert Bridson, Jim Houriham and Marcus Nordenstam, "Curl-Noise for Procedural Fluid Flow" (SIGGRAPH 2007)
- [Unity Manual: Transparent sorting and render queues](https://docs.unity3d.com/Manual/SL-SubShaderTags.html)
- [Unity Manual: UI canvas batching (Optimizing Unity UI)](https://learn.unity.com/tutorial/optimizing-unity-ui)
- [Godot Engine 3.x documentation: Optimization using batching (item reordering)](https://docs.godotengine.org/en/3.6/tutorials/performance/batching.html)
- Emil Persson, "Graphics Gems for Games: Findings from Avalanche Studios" (SIGGRAPH 2012, Advances in Real-Time Rendering; merge-instancing)
- [Unreal Engine API: UNiagaraComponentPool](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Plugins/Niagara/UNiagaraComponentPool)
- [Unreal Engine API: ENCPoolMethod](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Plugins/Niagara/ENCPoolMethod)
- [Unity Scripting API: ParticleSystem.MainModule.stopAction](https://docs.unity3d.com/ScriptReference/ParticleSystem.MainModule-stopAction.html)
- Andre Weissflog, ["Handles are the better pointers"](https://floooh.github.io/2018/06/17/handles-vs-pointers.html) (2018)
- [Unreal Engine: Niagara Effect Types (scalability, instance culling)](https://dev.epicgames.com/documentation/en-us/unreal-engine/scalability-and-best-practices-for-niagara)
- [Unity Scripting API: ObjectPool](https://docs.unity3d.com/ScriptReference/Pool.ObjectPool_1.html)
- [Unity Scripting API: ParticleSystemStopBehavior.StopEmitting](https://docs.unity3d.com/ScriptReference/ParticleSystemStopBehavior.StopEmitting.html)
- [Unity Entities: Enableable components](https://docs.unity3d.com/Packages/com.unity.entities@1.0/manual/components-enableable.html)
- [Arch ECS (genaray/Arch)](https://github.com/genaray/Arch)
- [MonoGame API: SkinnedEffect](https://docs.monogame.net/api/Microsoft.Xna.Framework.Graphics.SkinnedEffect.html)
- [OpenGL Wiki: Vertex Rendering (indirect and multi-draw)](https://www.khronos.org/opengl/wiki/Vertex_Rendering)
- [meshoptimizer (index generation, vertex deduplication)](https://github.com/zeux/meshoptimizer)
- [Unity Scripting API: Shader.PropertyToID](https://docs.unity3d.com/ScriptReference/Shader.PropertyToID.html)
- [Arch ECS](https://github.com/genaray/Arch) and [ZeroAllocJobScheduler](https://github.com/genaray/ZeroAllocJobScheduler)
- [Unity: Improving job system performance scaling in 2022.2, part 2: Overhead](https://unity.com/en/blog/engine-platform/improving-job-system-performance-2022-2-part-2)
- [Unity Scripting API: JobHandle.Complete](https://docs.unity3d.com/ScriptReference/Unity.Jobs.JobHandle.Complete.html)
- [Unreal Engine: Threaded Rendering](https://dev.epicgames.com/documentation/en-us/unreal-engine/threaded-rendering-in-unreal-engine)
- Natalya Tatarchuk, "Destiny's Multithreaded Rendering Architecture" (GDC 2015)
- Christian Gyrling, "Parallelizing the Naughty Dog Engine Using Fibers" (GDC 2015)
- Unreal Engine documentation: Lit Translucency (the translucency lighting volume and its lighting modes)
- Ravi Ramamoorthi and Pat Hanrahan, "An Efficient Representation for Irradiance Environment Maps" (SIGGRAPH 2001)
- [Unity Entities: Systems](https://docs.unity3d.com/Packages/com.unity.entities@1.0/manual/systems-intro.html)
- [Bevy: Resources](https://docs.rs/bevy/latest/bevy/ecs/system/struct.Res.html)
- Timothy Ford, "Overwatch Gameplay Architecture and Netcode" (GDC 2017)
- [Godot Engine: Optimization using Servers](https://docs.godotengine.org/en/stable/tutorials/performance/using_servers.html)

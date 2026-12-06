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
  in their sort order within it. Consecutive draws of one template in that order merge into one draw (a
  run), each with its particles back to front. Opaque meshes and distortion keep one draw per template.
- **Why:** Drawing by template alone, in a fixed order, let an effect behind another draw over it (a
  fireball's explosion over the nearer campfire smoke). Translucency only blends correctly back to front.
- **Precedent:** Unity sorts transparent renderers by distance, batching only adjacent draws; Unreal sorts
  translucent primitives by their bounds; Niagara's Sort Order Hint orders emitters within a system.
- **Difference:** Particles sort within each run, not across effects, so two effects that interpenetrate
  still layer as wholes, as in Unity and Unreal.
- **Not done:** Merging draws that don't overlap on screen, by sorting on an overlap layer, then template
  (Unity UI's canvas batching). In a crowd of interleaved effects nearly every pair of same-template draws
  has another effect between them on screen, so it merged few draws and its overlap pass cost more than
  they did. One material for all sprites (an atlas and a per-emitter settings table) would let every
  sprite sort per particle and draw together; that is the alternative if draw count matters.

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
  the result is identical on any number of threads. Spawning, removing dead particles and uploading stay
  on the main thread. Ribbon strips are laid out before building, so each strip knows its range, and each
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

### Per-frame data written by drawing
- **What:** The three light textures are render targets, written each frame by drawing one-texel quads
  whose vertices carry the values (`GpuDataWriter`, `DataWrite.fx`), from one vertex upload.
- **Why:** On desktop OpenGL, MonoGame's `Texture2D.SetData` ends with `GL.Finish`, so every texture
  upload makes the CPU wait for the GPU to finish all its queued work, about a millisecond a frame here.
  Drawing into a render target doesn't wait.
- **Precedent:** Writing data by rendering it, the route on APIs without buffer textures or unsynchronized
  uploads (GPU particle systems on OpenGL ES 2 and WebGL 1 keep their state in float textures written by
  draws). **Experimental** as a general upload path; the standard alternative is a mapped buffer or
  texture written without synchronization (D3D's `WRITE_DISCARD`, GL pixel buffer objects), which MonoGame
  doesn't expose.

## Sources
- [Unreal Engine: Niagara Debugger](https://dev.epicgames.com/documentation/en-us/unreal-engine/niagara-debugger-for-unreal-engine)
- [Unity Manual: Profiler overview](https://docs.unity3d.com/Manual/Profiler.html)
- [Unity Manual: Development Build (Build Settings)](https://docs.unity3d.com/Manual/BuildSettings.html)
- [Unreal Engine: Build Configurations Reference](https://dev.epicgames.com/documentation/en-us/unreal-engine/build-configurations-reference-for-unreal-engine)
- [Unity Manual: Dynamic batching](https://docs.unity3d.com/Manual/dynamic-batching.html)
- [Unity Manual: Scriptable Render Pipeline Batcher](https://docs.unity3d.com/Manual/SRPBatcher.html)
- [Unreal Engine: Mesh Drawing Pipeline (automatic instancing)](https://dev.epicgames.com/documentation/en-us/unreal-engine/mesh-drawing-pipeline-in-unreal-engine)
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
- [Unity Scripting API: Shader.PropertyToID](https://docs.unity3d.com/ScriptReference/Shader.PropertyToID.html)
- [Arch ECS](https://github.com/genaray/Arch) and [ZeroAllocJobScheduler](https://github.com/genaray/ZeroAllocJobScheduler)
- [Unity: Improving job system performance scaling in 2022.2, part 2: Overhead](https://unity.com/en/blog/engine-platform/improving-job-system-performance-2022-2-part-2)
- [Unity Scripting API: JobHandle.Complete](https://docs.unity3d.com/ScriptReference/Unity.Jobs.JobHandle.Complete.html)

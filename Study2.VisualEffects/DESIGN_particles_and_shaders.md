# Design: Particles and Shaders (Stage 2.1)

The techniques behind stage 2.1, why each one is there, and the shipping-engine or published precedent it
follows. Where our implementation differs from the standard one, the entry says so and names the standard
alternative.

## Particle simulation

### Data-driven emitters
- **What:** Every emitter is a value (`ParticleEmitter`): rate, lifetime, cone emission, speed, size,
  colour and erosion as curves over normalised age, plus drag, gravity and turbulence. Effects are built
  by configuring emitters, not by writing per-effect code.
- **Precedent:** Niagara emitters and modules; Unity's Particle System modules (Emission, Shape,
  Size/Colour over Lifetime).

### Inherited velocity with drag
- **What:** A trail particle inherits part of the projectile's velocity, and that inherited velocity
  decays as `v *= exp(-Drag * dt)`. Total forward drift is capped at `inherit * v / Drag`.
- **Why:** The trail leaves with the fireball, then settles and hangs in the air instead of chasing it
  into the impact.
- **Precedent:** Niagara **Inherit Velocity** and **Drag** modules; Unity **Inherit Velocity** and
  **Limit Velocity over Lifetime** (drag).

### Turbulence force
- **What:** Each particle accumulates a velocity from a scrolling 3D noise field, damped by its drag.
  `Noise` is a deterministic, allocation-free 3D value noise with three decorrelated channels.
- **Why:** The trail is straight right behind the fireball and curls more downstream, the way a real
  smoke trail does. An earlier sine wiggle of the spawn point read as mechanical and had no precedent, so
  it was replaced.
- **Precedent:** Unity **Noise** module (strength, frequency, scroll speed); Niagara **Curl Noise Force**.
- **Difference:** Value noise, not curl noise. Curl noise is divergence-free, so particles don't clump;
  it's the upgrade if clumping shows up.

### Interpolated spawning
- **What:** Emitters can be position-driven: the game moves the emitter and the system interpolates
  spawns between last frame's position and this one. A particle born part-way through a frame starts at
  a negative age and gets a partial first update for only the time it has existed.
- **Why:** Without it, a fast projectile's trail breaks into one dash per frame, and a projectile's sparks
  appear ahead of its head. With it, the trail is continuous at any speed and frame rate.
- **Precedent:** Niagara emitter setting **Interpolated Spawning** ("does a partial update at spawn
  time").

### Bursts
- **What:** An impact is a list of burst layers (`BurstLayer`: emitter, count, aim, whether it inherits
  the projectile's velocity), all fired on the impact frame.
- **Precedent:** Niagara **Spawn Burst Instantaneous**; Unity Emission module **Bursts**.

### Spells as data
- **What:** A projectile spell is a definition (`ProjectileDefinition`: flight, flame, trail emitters,
  impact layers) run by one `ProjectileEffect`. A new spell in the same family is a new definition, not
  new code.
- **Precedent:** Niagara System assets; Unity prefabs and ScriptableObjects.
- **Difference:** Definitions are C# factory methods (`SpellDefinitions`). Engines author them as asset
  files; moving them to content files is the follow-up.

### Prewarm at load
- **What:** At load, `Game.PrewarmParticles` spawns a few particles per registered emitter, simulates
  one step and draws them, then restores every bit of state it touched.
- **Why:** The first spell otherwise hitched by about 14 ms (JIT of the particle paths, plus first-draw
  GPU setup), which a player feels as a stutter on their first cast. Pre-JIT through
  `RuntimeHelpers.PrepareMethod` was tried and rejected: it slows startup by hundreds of milliseconds and
  misses generic instantiations and all GPU setup.
- **Precedent:** Unity `ShaderVariantCollection.WarmUp`; Unreal PSO precaching (5.1+); Godot 4.4 pipeline
  precompilation; firing pooled effects behind a loading screen.

## Particle rendering

### Sprite orientation modes
- **What:** `CameraFacing`, `ViewAligned`, and axis-locked versions of each, which stretch the sprite
  along its velocity (sparks, wisps).
- **Precedent:** Niagara sprite renderer **Facing Mode** and **Alignment** (velocity-aligned); Unity
  Renderer module modes **Billboard**, **Stretched Billboard**, and render alignment **View** vs
  **Facing**.

### Draw order and depth
- **What:** Opaque geometry draws first, then particles, depth-tested but not depth-writing
  (`DepthRead`). Each emitter has a `SortOrder`, and particles are sorted for transparency.
- **Why:** The campfire's flame has to come out from between the logs, not sit behind or on top of them.
- **Precedent:** The opaque-then-transparent order of every engine; Unity particle shaders' ZTest on /
  ZWrite off, Unreal translucency; Niagara **Sort Order Hint** and Unity **sorting order** between
  emitters.

### Toon erosion
- **What:** Each particle has a seed into per-particle noise, and an `Erosion` curve raises a threshold
  over its life, cut with a hard smoothstep. Puffs fray into wisps and dissolve instead of fading as soft
  blobs.
- **Why:** Hard-edged toon flame next to soft blurry smoke clashes; eroded smoke matches it.
- **Precedent:** Alpha erosion is the standard stylized technique (hard smoothstep for fire, softer for
  smoke), driven in engines through a material plus a per-particle dynamic parameter.
- **Difference:** Our noise is procedural (hashed value noise). Engines erode against an authored noise
  or cloud **texture**, which gives artists control of the shape; that's the standard alternative.

### Heat bands
- **What:** Fire puffs are coloured from a stepped palette by how deep a pixel sits inside the eroded
  shape, times a `Heat` curve over life, so puffs cool from the inside out.
- **Precedent:** Step-band toon fire, as in stylized fireball breakdowns; the same banding as our flame
  shader, so the explosion and the flame share one colour language.

### Single-layer smoke
- **What:** A `SingleLayer` emitter draws with a stencil test: the first particle to cover a pixel claims
  it, and later ones are rejected. Each emitter has its own stencil value, so it rejects only its own
  overlaps. Coverage is binary (alpha-clipped), so translucency comes only from the particle colour, and
  the youngest particles draw first so the freshest puff claims each pixel.
- **Why:** Overlapping translucent puffs stack into dark knots, and the trail reads as a string of beads.
  One flat layer reads as a single cel-shaded cloud.
- **Precedent:** The stencil technique for preventing double blending of overlapping translucent shadows
  (Kilgard, NVIDIA), and the same NotEqual/Replace setup in Unity shaders; youngest-first matches Unity's
  **Youngest in Front** sort mode and Niagara's custom sort by normalised age.
- **Alternative considered:** Drawing the smoke to an offscreen buffer and compositing it at uniform
  opacity ("macro translucency"). It costs a render target and a composite pass per effect.

## Flame shader

### Animated billboard flame from a packed RGB mask
- **What:** The fireball's head and the campfire's flame are each a single billboard
  (`FireBillboardEffect2.fx`). Scrolling noise eats away a painted mask, and the result is coloured in
  stepped heat bands. The mask packs three channels: R solidity (where flame may exist), G baseline heat,
  B looseness (how far a noise warp may move that part of the mask). One shader with one parameter set
  covers both flames.
- **Why:** A flame's silhouette, hot core and motion are art-directed by painting a mask, not by
  simulating hundreds of particles.
- **Precedent:** Noise-eroded, step-coloured stylized fire in a material (Unreal and Unity stylized fire
  tutorials); channel packing of masks (Unity HDRP Mask Map, Unreal packed ORM textures); domain warping
  of a lookup by a noise field (Quilez).
- **Difference:** A palette texture instead of the HSV ramp would allow non-monotone palettes. It isn't
  needed for fire.

## Known debt (for stage 2.4)
- `DrawParticles` sorts all particles as large structs every frame, loops over every particle once per
  emitter, and uploads vertex data once per emitter. Engines store particles per emitter, sort keys
  rather than structs, and batch draws by render mode.

## Sources
- [Niagara emitter settings: Interpolated Spawning](https://dev.epicgames.com/documentation/unreal-engine/emitter-settings-reference-for-niagara-effects-in-unreal-engine)
- [Niagara Particle Update group: Drag, Curl Noise Force](https://dev.epicgames.com/documentation/en-us/unreal-engine/particle-update-group-reference-for-niagara-effects-in-unreal-engine)
- [Niagara Particle Spawn group](https://dev.epicgames.com/documentation/en-us/unreal-engine/particle-spawn-group-reference-for-niagara-effects-in-unreal-engine)
- [Niagara render module reference: sort modes](https://dev.epicgames.com/documentation/unreal-engine/render-module-reference-for-niagara-effects-in-unreal-engine)
- [Unity Renderer module: render modes and sort modes](https://docs.unity3d.com/Manual/PartSysRendererModule.html)
- [Improving Shadows and Reflections via the Stencil Buffer (Kilgard, NVIDIA)](https://developer.download.nvidia.com/assets/gamedev/docs/stencil.pdf)
- [Unity forum: constant transparency when overlapping (stencil NotEqual/Replace)](https://discussions.unity.com/t/shader-that-remains-the-same-transparency-when-overlapping-using-for-shadows/586597)
- [Particle Macro Translucency (Real Time VFX)](https://realtimevfx.com/t/particle-macro-translucency/24859)
- [Real-Time Rendering of Cartoon Smoke and Clouds (McGuire & Fein, NPAR 2006)](https://casual-effects.com/research/McGuire2006Smoke/smoke-NPAR06.pdf)
- [How are these fire & smoke effects made? (Real Time VFX)](https://realtimevfx.com/t/how-are-these-fire-smoke-effects-made/11922): hard vs soft smoothstep erosion
- [Smoke dissolve texture (Real Time VFX)](https://realtimevfx.com/t/smoke-dissolve-texture/1135): erosion against a noise texture
- [Tutorial: Stylized Fire Effect in UE4 (80.lv)](https://80.lv/articles/tutorial-stylized-fire-effect-in-ue4)
- [Stylized Fireball shot (Real Time VFX)](https://realtimevfx.com/t/stylized-fireball-shot/3352): step-band colour across projectile and impact
- [Stylized Frag Launcher Explosion breakdown (Real Time VFX)](https://realtimevfx.com/t/stylized-frag-launcher-explosion-overwatch-inspiration-breakdown-posted/1894?page=2): impact layer order and timing
- [Domain warping (Inigo Quilez)](https://iquilezles.org/articles/warp/)

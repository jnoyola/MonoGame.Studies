# MonoGame.Studies

A series of studies in MonoGame. Building up game techniques and tools one step at a time.

## Study 1: Animated 3D Character

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 1.1** | [study-1.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-1.1) | - |
| **Stage 1.2** | [study-1.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-1.2) | [study-1.1>1.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-1.1...study-1.2) |
| **Stage 1.3** | [study-1.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-1.3) | [study-1.2>1.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-1.2...study-1.3) |

### Stage 1.1: Skinned Low-Poly Character

<p align="center">
<img src="./Docs/Images/study-1.1.png" width="600" />
</p>

We start with rendering a skinned 3D character with simple skeletal animations.
In MonoGame this can be done using the built-in `SkinnedEffect` for textured models.
However, we are going to use a low-poly, flat-shaded character which looks best with vertex coloring.
The built-in `BasicEffect` can handle vertex coloring, but does not handle skeletal animations.
Thus we will need a new custom effect to render our animated vertex-colored character.

This study includes the following:
1. Processing and importing a skinned vertex-colored GLTF model
2. Processing and importing GLTF animations
3. Applying animations to compute bone transforms
4. Rendering the character with vertex colors and bone transforms

### Stage 1.2: Blended Animations

<p align="center">
<img src="./Docs/Images/study-1.2.png" width="600" />
</p>

This stage adds a lot of complexity to the animation definitions, animation player, and state.
We are no longer limited to playing a single animation on the character's entire skeleton, but can now
blend animations across different parts of the skeleton. Layers are designed to be defined for a game's
specific needs, but are demonstrated here with 2 override layers (base and upper body) and one additive
layer (which can stack multiple fine adjustments).

This study includes the following:
1. Content structures for animation metadata, layer definitions, and bone masks
2. Sampling and blending multiple override and additive layers
3. Five new animations to demonstrate the various types of blending

### Stage 1.3: Performance

<p align="center">
<img src="./Docs/Images/study-1.3.png" width="600" />
</p>

This stage dives into performance optimizations that reduce pose calculation time and crank up frames per
second. Depending on hardware, these optimizations could provide 5x increase in performance for a large
number of animated characters.

This study includes the following:
1. A testbed for performance, animating 1000 individual characters with layered animations
2. Pruning animation channels that are not animated
3. Parallelism via multithreaded ECS

## Study 2: Visual Effects

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 2.1** | [study-2.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-2.1) | - |
| **Stage 2.2** | [study-2.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-2.2) | [study-2.1>2.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-2.1...study-2.2) |
| **Stage 2.3** | [study-2.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-2.3) | [study-2.2>2.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-2.2...study-2.3) |
| **Stage 2.4** | [study-2.4](https://github.com/jnoyola/MonoGame.Studies/tree/study-2.4) | [study-2.3>2.4](https://github.com/jnoyola/MonoGame.Studies/compare/study-2.3...study-2.4) |

Each stage adds one layer of an effects engine, and its showcase holds only effects that need that layer,
one per technique. The full effect library (every effect and variant built along the way) lives in a
separate repo for use in a real game.

### Stage 2.1: Particles and Shaders

<p align="center">
<img src="./Docs/Images/study-2.1.png" width="600" />
</p>

We start with the two building blocks of real-time effects: particle systems and effect shaders. A fireball
flies in and bursts next to a campfire, both in a toon style. The fireball's head and the campfire's flame are
each a single billboard animated entirely by a shader, while everything around them (the smoke trail, sparks,
the explosion and embers) is particles. All the shading is drawn on: puffs erode into wisps, and fire is
coloured in stepped heat bands rather than lit.

This study includes the following:
1. A CPU particle system with data-driven emitters: curves over lifetime, cone emission, drag, inherited velocity, and turbulence
2. Instanced sprite rendering in camera-facing and axis-locked modes, sorted for transparency
3. Toon shading in the particle shader: noise erosion, stepped heat bands, and single-layer smoke via the stencil buffer
4. Projectiles and impacts as data: a flight path with trail emitters that spawn smoothly at any speed, and layered bursts on impact
5. An animated flame shader driven by a packed RGB mask, used for both the fireball's head and the campfire

### Stage 2.2: Lighting

<p align="center">
<img src="./Docs/Images/study-2.2.png" width="600" />
</p>

Next the scene gets a light, and the effects are lit by it. The effects stand in two staggered rows. In
front, the fireball and campfire are rebuilt as burning matter, whose puffs glow by temperature in HDR and
bloom, then cool into their own lit smoke; the toon originals from 2.1 stand behind them for comparison, and
both fires cast flickering light on the ground and the logs. Further along, an arcane blink pinches space in around the caster, then
snaps it back as a refracting shockwave, and behind it a water geyser erupts as glossy lit water with white
froth. The one-shot effects peak on the same beat.

This study includes the following:
1. Scene lighting shared by every surface: a key light, sky and ground ambient, and fog, with the ground lit to match the background exactly
2. Point lights cast by effects, with intensity and flicker over their life, on the ground, models and lit particles
3. Lit particles: normals from mask gradients and shared volumes, mask variants, and liquid shading (glints, translucency, Fresnel)
4. HDR rendering with threshold bloom, emissive particles, and incandescent particles that burn and cool into smoke
5. Screen-space distortion, and timed burst layers for effects that play out over time

### Stage 2.3: Geometry

<p align="center">
<img src="./Docs/Images/study-2.3.png" width="600" />
</p>

Then the effects gain real geometry and start touching the scene. An earth slam cracks the ground and
throws lit rocks that tumble and bounce, and a frost nova bursts into ice shards while hoarfrost spreads
over the ground and melts back. The fireball now trails a ribbon of flame and leaves a scorch mark. Along
the rows, a volley of magic missiles weaves to its targets on thin looping threads, and a chain lightning
bolt leaps from target to target, re-striking in a new shape every few frames. Smoke and mist no longer cut
hard lines where they meet the ground and the rocks: they fade softly into them.

This study includes the following:
1. Mesh particles: instanced, lit models drawn in the opaque pass, with ground collision, bounce and tumble
2. Decals on the ground: a mask atlas with erosion to reveal and melt marks, and glowing decals
3. Ribbons: strips of points in fixed ring buffers, smoothed with Catmull-Rom, for trails and for lightning laid whole
4. Seeking projectiles steered live at a fixed step, launched in volleys, and chained bolts that hop and re-strike
5. Soft particles that fade against the scene's depth, and seeded randomness per emitter so effects replay the same

### Stage 2.4: Performance

<p align="center">
<img src="./Docs/Images/study-2.4.png" width="600" />
</p>

Finally the showcase becomes a crowd: up to 1000 of its effects play at once, with about 50,000 particles,
500 ribbons, 370 point lights and hundreds of decals, and every translucent draw kept in back-to-front order.
This stage measures where the frame goes and takes it apart piece by piece. Depending on hardware, these
optimizations could provide a 4x increase in performance for a crowd of 1000 effects. On an RTX 2080 and
an i7-9700K at 1440p full screen, the crowd of 1000 runs at about 110 fps, or about 130 fps with the game
thread a frame ahead.

This study includes the following:
1. A testbed for performance, playing the showcase's effects in crowds of 100 to 1000, with HUD toggles to compare forward and deferred lighting
2. Effects spawned and released at runtime from pools, each an Arch entity while it lives, so effects that aren't playing cost nothing
3. Batched draws by emitter template, one vertex upload per frame, and ribbons joined into one draw
4. One material for all sprites, through a mask atlas and a table of material settings, so neighbouring sprites of different effects share a draw
5. Particle simulation and vertex building as parallel jobs on our own worker threads, a radix sort of particles, and a game thread running a frame ahead of the render thread
6. Clustered forward lights and decals, with a deferred path to compare, and per-frame data written by drawing instead of texture uploads
7. A translucency lighting volume, so particles are lit per pixel without looping over lights
8. Turbulence from a baked noise lattice instead of noise evaluated per particle
9. Sprite outlines fitted to their masks, so the GPU skips the empty pixels around each sprite

## Future Studies

Control Schemes, UI

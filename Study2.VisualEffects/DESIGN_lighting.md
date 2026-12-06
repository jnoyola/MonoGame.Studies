# Design: Lighting (Stage 2.2)

The techniques behind stage 2.2, why each one is there, and the shipping-engine or published precedent it
follows. Where our implementation differs from the standard one, the entry says so and names the standard
alternative.

## Scene lighting

### Key light and hemispheric ambient
- **What:** `SceneLighting` is one directional key light and an ambient term that blends a sky colour and
  a ground colour by how far a normal faces up. Every lit surface (ground, models, particles) shades with
  the same functions (`LightingFunctions.fxh`). Glossy surfaces (water, ice) reflect the background
  colour as their sky.
- **Why:** Effects only look like they belong in a scene when they're lit by the same light as it. One
  shared model keeps smoke, water and logs consistent with the ground under them.
- **Precedent:** Unity's Environment Lighting **Gradient** mode (sky, equator and ground colours) and
  Unreal's **Sky Light** for ambient; the single directional "sun" of both engines.
- **Difference:** No shadows and no image-based ambient. Engines use shadow maps and a sky probe or
  cubemap; this scene has nothing to cast shadows on that would read. No distance fog: stage 2.2 had
  it, fading the far ground into the background, but the scene is a lit stage like Study 1's, and fog
  washed out the stage 2.4 crowd seen from far away. Without it the reference grid simply ends, as Study
  1's does, sized to what it frames.

### Ground albedo solved from the background
- **What:** The ground's albedo is computed (`SceneLighting.AlbedoFor`) so that, once lit, it is exactly
  the slate-grey background colour.
- **Why:** The floor meets the backdrop with no visible horizon seam, as the unlit scene of stage 2.1 did,
  while still catching point lights and shading the effects' light pools.
- **Precedent:** None as a named feature: it is the inverse of the lighting equation for one known
  normal. **Experimental.** The standard alternative is a real sky or backdrop behind the ground.

### Lit opaque geometry
- **What:** The campfire logs draw with `LitModel.fx`: vertex colours as albedo, shaded by the scene light
  and the effects' point lights.
- **Precedent:** Forward-lit opaque materials in every engine.

## HDR and bloom

### HDR scene target with threshold bloom
- **What:** The scene renders into a half-float target. A soft-knee threshold at 1.0 extracts only light
  brighter than white, which blooms through a 13-tap downsample chain and a tent-filtered upsample chain,
  then composites over the scene.
- **Why:** Glow is opt-in. Everything authored in 0..1 (ground, smoke, water) is untouched; only emissive
  light above 1 blooms, so fire and magic glow without washing out the scene.
- **Precedent:** Jimenez, "Next Generation Post Processing in Call of Duty: Advanced Warfare" (SIGGRAPH
  2014), the scheme Unity URP and Unreal bloom follow; Unity's soft-knee threshold.
- **Difference:** No tone mapping or auto exposure: the scene stays in a fixed 0..1 range apart from
  emissive highlights. Engines tone map (ACES or similar) as standard.

## Point lights cast by effects

### Effect lights
- **What:** An effect can carry an `EffectLightDefinition`: colour, radius, intensity over life and a
  noise flicker. The campfires and the fireballs (in flight, then a brief flash on impact) light the
  ground, the logs and lit particles around them.
- **Why:** A fire that doesn't light its surroundings reads as a sticker. The flash on impact sells the
  explosion's energy more than any particle does.
- **Precedent:** Niagara's **Light Renderer**; Unity's Particle System **Lights** module.

### Light list and falloff
- **What:** Each frame the scene gathers up to 8 point lights, keeping the brightest when more are lit.
  Falloff is inverse-square, windowed to reach exactly zero at the light's radius.
- **Why:** A fixed-size list keeps shading cost bounded and the frame free of allocations. The window
  stops lights from popping at their radius.
- **Precedent:** Unity URP's forward per-object light limit (8 additional lights); the windowed
  inverse-square falloff from Karis, "Real Shading in Unreal Engine 4" (SIGGRAPH 2013).
- **Difference:** Every lit pixel loops over the whole list. Engines with many lights use tiled or
  clustered light culling; the standard upgrade if effect lights multiply. Stage 2.4 made that upgrade
  (clustered forward shading, `DESIGN_performance.md`): up to 1024 lights, each pixel evaluating only
  those near it.

## Lit particles

### Lit sprites
- **What:** A `Lit` emitter shades each sprite as a camera-facing hemisphere, so it has a lit side and a
  shadow side, using the particle colour as albedo.
- **Why:** Smoke and water are matter, and matter is lit. Unlit grey smoke on a lit scene looked pasted on.
- **Precedent:** Unity URP **Particles/Lit**; Unreal lit translucency with a spherical (normal-mapped)
  billboard.

### Normals from masks and volumes
- **What:** With `MaskBump`, normals tilt by the gradient of the shape mask, so each lump of a puff is lit
  on its own. With `VolumeNormalShape`, normals blend toward one shared sphere or vertical cylinder around
  the emitter, so a cloud or a water jet shades as one mass with one lit side.
- **Why:** Per-sprite hemispheres alone make a cloud read as a pile of balls, and a water column as a stack
  of beads.
- **Precedent:** Unreal's **NormalFromHeightmap** and normal-mapped lit smoke flipbooks; Unreal Cascade's
  **Emitter Normals Mode** (spherical, cylindrical); Unity's renderer **Normal Direction**.

### Mask variants
- **What:** A mask texture can be a strip of variants; each particle picks one from its seed.
- **Why:** A cloud of identical silhouettes reads as repeated stamps.
- **Precedent:** Unity **Texture Sheet Animation** with a random start frame; Niagara SubUV random index.

### Emissive particles
- **What:** An `Emissive` emitter is unlit light: premultiplied additive, scaled into HDR so it blooms.
- **Precedent:** Unity **Particles/Unlit** additive with an HDR colour; Unreal additive emissive materials.

### Incandescence
- **What:** A lit puff with `Incandescence` also glows by temperature: its heat curve over life, hotter
  toward the inside of its shape, drives a smooth HDR ramp through a palette. Where hot it is fire; as it
  cools, its lit smoke albedo shows through.
- **Why:** A real fireball's flame is burning matter that becomes its own smoke. Cross-fading a separate
  fire layer into a separate smoke layer showed the seam.
- **Precedent:** The temperature and density channels of baked explosion flipbooks (EmberGen, Houdini
  Pyro); Unreal's **Blackbody** material node; incandescence in Maya and Arnold materials.
- **Difference:** Engines usually read temperature from a baked simulation flipbook. Ours derives it from
  the sprite's shape field and a heat curve, so no simulation bake is needed.

### Liquid shading
- **What:** Lit sprites can add a Blinn-Phong highlight from the key light (`Specular`, `Smoothness`),
  light scattered through thin matter (`Transmission`, from the key and ambient), and a Fresnel reflection
  of the sky (`Reflectivity`).
- **Why:** Water reads by its glints, its transmitted colour and its reflective rims, not by diffuse
  shading. Diffuse-lit white water read as smoke.
- **Precedent:** Unity URP Particles/Lit **Specular** and **Smoothness**; Barré-Brisebois and Bouchard,
  "Approximating Translucency for a Fast, Cheap and Convincing Subsurface Scattering Look" (GDC 2011,
  Frostbite); Schlick's Fresnel approximation, standard in engine water shading.
- **Difference:** The reflection is the background colour, since the scene has no sky. Engines reflect a
  sky cubemap or a reflection probe.

### Soft ground contact
- **What:** `GroundFadeDistance` fades sprites out over a short distance above the ground plane.
- **Why:** Foam and spray otherwise show a hard line where their quads cut into the ground.
- **Precedent:** The flat-ground case of depth-fade soft particles (Unity **Soft Particles**, Unreal
  **DepthFade**).
- **Difference:** Analytic against one plane. The general version reads the scene depth buffer; it comes
  with stage 2.3's geometry.

## Screen-space distortion

### Distortion pass
- **What:** A `Distortion` emitter is invisible. Its particles draw signed screen-space offsets into a
  half-float buffer after the scene, and the final composite samples the scene and the bloom through
  those offsets. The sprite's shape field acts as a height, and the offset follows its slope, in world
  units projected to the screen, so the bend shrinks with distance.
- **Why:** Arcane Blink pinches space in as the caster gathers and snaps it back as a shockwave.
  Refraction sells energy that a glow alone can't.
- **Precedent:** Unreal's distortion pass (refraction materials accumulate offsets, then one pass applies
  them); Unity URP Particles **Distortion**.
- **Difference:** Applying the offsets to the bloom lookup too, inside the composite, approximates
  distorting the bloomed image without an extra full-resolution pass.

## Particle motion and emission added this stage

### Timed bursts
- **What:** A burst layer can fire after a delay, repeat for a number of cycles at an interval, and spawn
  at an offset. Sustained effects (the geyser's column) are many short cycles.
- **Precedent:** Unity Emission module bursts (**Time**, **Cycles**, **Interval**); Niagara **Spawn
  Burst Instantaneous** with a spawn time.

### Emission shapes
- **What:** `ShapeRing` spawns on a ring around the emitter's axis, independent of the aim;
  `EmitFromConeEdge` emits only along the cone's surface; `SizeScaleRandomness` scales each particle's
  whole size curve.
- **Precedent:** Unity **Circle/Donut** shapes and Niagara **Shape Location** (ring); Unity's Cone shape
  edge and Niagara **Cone Velocity**; Unity's random **Start Size** times **Size over Lifetime**.

### Radial pull
- **What:** `RadialPull` adds a velocity toward the emitter's axis, proportional to the distance from it,
  so it fades to nothing on the axis.
- **Why:** The incandescent campfire's flames fanned outward into a flat top. Pulled in as they rise and
  shrinking over their life, they taper into points.
- **Precedent:** Unity Velocity over Lifetime **Radial**; Niagara **Point Attraction Force**.

### Alignment bias
- **What:** `AlignmentBias` blends a stretched sprite's axis from its velocity toward the emitter's
  direction.
- **Why:** Turbulence occasionally laid flame tongues sideways; biased, they sway but stay upright.
- **Precedent:** Niagara sprite **Custom Alignment**, set from a blend of velocity and a fixed axis.

### Ground collision
- **What:** `GroundCollision` stops a falling particle on the ground plane and takes
  `CollisionLifetimeLoss` of its life, so droplets vanish on contact.
- **Precedent:** Unity **Collision** module (planes, **Lifetime Loss**); Niagara **Collision** with Kill
  Particle.
- **Difference:** One plane, no bounce. Bounce and collision with scene geometry come in stage 2.3.

### World-aligned sprites
- **What:** `WorldAligned` lays a sprite in the plane perpendicular to its emission direction, flat on
  the ground for an upward emitter: the geyser's ripples, the blink's ground shockwave.
- **Precedent:** Unity render alignment **World/Local**; Niagara **Custom Facing Vector**.

## Prewarm at load
- **What:** `Game.Prewarm` now draws the whole scene at load twice: once with a few particles from every
  emitter, which covers every particle permutation, the distortion pass and its composite, and once
  without, which covers the plain composite.
- **Why:** The first frame otherwise hitched on first use of the ground, logs and post-processing, on top
  of the particle paths stage 2.1 already warmed.
- **Precedent:** Unity `ShaderVariantCollection.WarmUp`; Unreal PSO precaching.

## Known debt (for stage 2.4)
- The particle shader is one uber-shader that branches on per-emitter uniforms (lit, incandescent,
  emissive, liquid). Engines compile a variant per feature combination, so a pixel only pays for what its
  material uses.
- Every lit particle pixel loops over all 8 point-light slots.
- The showcase replays its one-shot effects on a fixed cycle, each offset so their peaks coincide. A
  game triggers them from gameplay; the row is also the unit a stress test repeats.

## Sources
- [Next Generation Post Processing in Call of Duty: Advanced Warfare (Jimenez, SIGGRAPH 2014)](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
- [Real Shading in Unreal Engine 4 (Karis, SIGGRAPH 2013)](https://cdn2.unrealengine.com/Resources/files/2013SiggraphPresentationsNotes-26915738.pdf)
- [Approximating Translucency for a Fast, Cheap and Convincing Subsurface Scattering Look (Barré-Brisebois and Bouchard, GDC 2011)](https://www.ea.com/frostbite/news/approximating-translucency-for-a-fast-cheap-and-convincing-subsurface-scattering-look)
- [Unity Particle System: Lights module](https://docs.unity3d.com/Manual/PartSysLightsModule.html)
- [Unity Particle System: Collision module](https://docs.unity3d.com/Manual/PartSysCollisionModule.html)
- [Unity Particle System: Velocity over Lifetime module](https://docs.unity3d.com/Manual/PartSysVelOverLifeModule.html)
- [Unity Particle System: Emission module (bursts)](https://docs.unity3d.com/Manual/PartSysEmissionModule.html)
- [Unity Particle System: Texture Sheet Animation module](https://docs.unity3d.com/Manual/PartSysTexSheetAnimModule.html)
- [Niagara Particle Update group reference](https://dev.epicgames.com/documentation/en-us/unreal-engine/particle-update-group-reference-for-niagara-effects-in-unreal-engine)
- [Niagara render module reference](https://dev.epicgames.com/documentation/unreal-engine/render-module-reference-for-niagara-effects-in-unreal-engine)

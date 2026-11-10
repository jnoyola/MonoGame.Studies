# Handoff: MonoGame fireball VFX (shader + particles)

Paste this into Claude Code at the root of the game repo. Everything below is the context from a browser chat where Claude acted as a "visual feedback loop" middleman (user ran captures, Claude analysed screenshots numerically). In Claude Code you can drop the middleman: build, capture, measure and iterate directly.

## 0. Who/what
- User is building a MonoGame game/engine, flat-shaded low-poly stylised art. Camera (0,20,-40), FOV 45.
- Goal: a fireball (plus campfire, torch/candle, arcane pulse later) that looks good IN FAST MOTION, from one shader driven by a mask.
- Fireball flight: 0.4 s from (25,1,-25) to (8,1,-8) (~60 u/s). Screenshots are 1280x720; ~95 px per world unit at the chase camera.
- User's standing preferences: wants results driven by measurement, not guesses; likes the rounded banded flame ("Option 1"); faceted/triangular versions were tried and rejected; does not want blur in the flame shader; WarpStrength 0.15 chosen.

## 1. Shader state (DONE, working in engine)
File: `FireBillboardEffect.fx` (deliverable, in the kit). Techniques:
- `FireBillboard` = user's original, unchanged.
- `FireBillboardHeat` = mask-driven. Mask channels (black = neutral everywhere): **R solidity** (cutoff = 1-R), **G baseline heat**, **B looseness** (0 = pinned head, smooth long ramp up the tail).
- `heat = (G + HeatTurbulence * X) * STEPS`, X = depth^2 (depth model; `HeatMix` blends toward raw-noise model).
- Warp: mask lookup displaced by flowing noise `uv + looseness * disp`; clip-noise sampled at the unwarped uv. `float2 WarpStrength`, `WarpScale`, `WarpSpeed`; alternatives `WarpRadial`, `WarpSwirl` (default off).
- Fireball settings: mask `fireball_mask.png` (128x384), quad Scale 2.0x4.0, HeatTurbulence 0.4, WarpStrength (0.15,0), WarpScale 0.35, WarpSpeed 0.3.
- Campfire: `campfire_mask_packed.png`, HeatTurbulence 1.0, all warp = 0 (reproduces original).
- Mask load: uncompressed Color, no mipmaps, no premultiply, LinearClamp.
- Latest in-engine captures confirm: clean head, no slivers, tail moves. One small rectangular notch on the lower tail in one frame (watch, not acted on).
- Known limits: palette is an HSV linear ramp (cannot do non-monotone palettes; a palette texture is not built); shader clamps to <=1 so no HDR bloom yet; arcane-pulse look unresolved.

## 2. Particle system facts (user's code)
- `Particle.fx`: instanced quads, 4 orientation techniques. Pixel shader: `alpha = smoothstep(1.0, EdgeHardness, length(UV))` (UV = quad pos*2, so radius 1), colour premultiplied. EdgeHardness must be < 1; ~0 = soft, ~0.9 = nearly flat disc with short rim.
- Blend `AlphaBlend`, `DepthStencilState.None`, one draw call per emitter, instanced.
- Spawn: direction = Vector3.Forward rotated by theta = (rand-0.5)*Spread (so Spread = full cone angle) and random phi, then `TransformNormal(emitter.World)`. Position = emitter.Position. Size = curve(0)+SizeRandomFactor (a constant offset +/-0.5*SizeRandomness, so large randomness swamps small start sizes).
- Update: `velocity = Direction*Speed + InheritedVelocity`; Orientation is only recomputed when WorldAcceleration != 0; `velocity += WorldAcceleration * Age` (not a true integral). Emitter.Position += Velocity*dt; `EmissionRate = 0` means the fireball code spawns particles.
- Uses `Random.Shared` (should be a seedable `_rng` for reproducible captures).
- The user confirmed the fireball code sets `Velocity` on both emitters 7 and 8.

### Original emitters (before this session)
Smoke (7): Up, Spread Pi, Speed 2 (+/-0.5), inherit 0, Size 0.1->6, SizeRandomness 1, colour (30,30,30) alpha 0->35@0.1->20@0.6->0, EdgeHardness 0.3, Lifetime 0.25, CameraFacing.
Sparks (8): Forward, Spread Pi, Speed 14->10 (+/-2.5), inherit 0, Size (0.5,0.05)->(0.4,0.0025), colour white->orange->red all alpha 255, EdgeHardness 0.5, Lifetime 0.15, CameraFacingAxisLocked.

## 3. Measurements so far (from user screenshots, bg (112,128,144), 95 px/unit)
| Measure (~0.3 s) | Original | After 1st change (inherit 0.7, bigger/lower alpha) | Target |
|---|---|---|---|
| Smoke pixels | ~125k | 41k (55k at 0.38 s) | < 30k |
| Smoke peak darkness | 30/255 | 33/255 | ~15 |
| Smoke gap behind flame | open | closed | none |
| Cream shards ahead of head | yes | still there, ~25-55 px past tip, every frame | none |
Why: with inheritance 0 the smoke stayed in world space (born tiny/transparent, big only after the flame had flown ~9 units away). Shards ahead = sparks spawn at the emitter position, which sits ~0.4 u ahead of the visible head tip; they are age-0 cream and the quad is centred on the spawn point. Spawn offset was suggested but apparently not applied.
Corrections made in chat: sparks do NOT need WorldAcceleration to align (they fly straight along spawn direction); the smoke "vertical banding" is negligible (+/-0.4/255).

## 4. Design conclusions (research + analysis)
Sources: Real Time VFX critique threads, 80.lv UE5 fireball breakdown, 80.lv Zelda-style VFX article (could not view the image results; no claims about specific games were verified).
- Head first: strongest contrast, brightest, internal structure; tip is the read point.
- Edge style must match: hard-edged flame + soft blurry smoke clashes (this is why the user dislikes the current smoke). Soft shapes only as a background layer behind sharp ones.
- Smoke: expands fast then slowly, does NOT shrink; fade by alpha; slight upward lift; can linger longer than fire; colour warm -> cool; supporting role, must not dominate (an earlier mock "option A" was too dark/heavy; "option B" lighter weight was nearer right).
- Sparks/embers: bright as the fire at birth, many more, short-lived; they are the best speed cue in fast motion.
- In motion the eye integrates frames: averaging captures showed the current soft smoke and small sparks nearly vanish while head/silhouette dominate. Judge by temporally averaged consecutive frames, not single stills.
- Charge-up/launch flash and an impact burst carry a lot of readability (not built). Constant speed "coasts": ease-in the flight. Add glow/bloom/point light on the head (not built; shader clamps at 1).

## 5. LATEST INSTRUCTIONS / code to apply (untested, not compiled)
### 5a. Emitters
```csharp
_particleEmitters[7] = new ParticleEmitter
{
    Position = FireballStartPosition,                  // overwritten per frame by SetTrailEmitters
    Direction = Vector3.Backward,                      // overwritten per frame (reverse of flight)
    Spread = 0.5f,
    Speed = new FloatCurve(1f),
    SpeedRandomness = 1f,
    VelocityInheritanceFactor = 0.7f,
    WorldAcceleration = new Vector3(0f, 5f, 0f),
    Size = new Vector2Curve(
        new Vector2(0.7f, 0.7f),
        new Vector2Curve.Key(0.3f, new Vector2(1.3f, 1.3f)),
        new Vector2(1.7f, 1.7f)),
    SizeRandomness = new Vector2(0.4f, 0.4f),
    RotationRandomness = MathHelper.Pi,
    Color = new ColorCurve(
        new Color(95, 70, 64, 210),
        new ColorCurve.Key(0.25f, new Color(78, 76, 92, 215)),
        new ColorCurve.Key(0.75f, new Color(70, 74, 94, 190)),
        new Color(70, 74, 94, 0)),
    EdgeHardness = 0.9f,
    Lifetime = 0.36f,
    LifetimeRandomness = 0.06f,
    EmissionRate = 0,
    OrientationMode = ParticleOrientationMode.CameraFacing,
};

_particleEmitters[8] = new ParticleEmitter
{
    Position = FireballStartPosition,
    Direction = Vector3.Backward,
    Spread = 1.2f,
    Speed = new FloatCurve(9f, 2f),
    SpeedRandomness = 4f,
    VelocityInheritanceFactor = 0.6f,
    Size = new Vector2Curve(
        new Vector2(0.32f, 0.09f),
        new Vector2Curve.Key(0.6f, new Vector2(0.24f, 0.06f)),
        new Vector2(0.14f, 0.02f)),
    SizeRandomness = new Vector2(0.08f, 0.02f),
    Color = new ColorCurve(
        new Color(255, 250, 230, 255),
        new ColorCurve.Key(0.2f, new Color(255, 200, 90, 255)),
        new ColorCurve.Key(0.7f, new Color(255, 120, 50, 255)),
        new Color(255, 70, 40, 0)),
    ColorRandomness = new Color(0, 15, 10, 0),
    EdgeHardness = 0.85f,
    Lifetime = 0.22f,
    LifetimeRandomness = 0.2f,
    EmissionRate = 0,
    OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
};
```
### 5b. Per-frame spawn position/direction/velocity (call before UpdateParticleEmitters)
```csharp
private void SetTrailEmitters(Vector3 headPos, Vector3 flightDir, Vector3 flightVelocity)
{
    var back = -Vector3.Normalize(flightDir);
    ref var smoke = ref _particleEmitters[7];
    smoke.Position = headPos + back * 3.2f;   // inside the flame tail
    smoke.Direction = back;                   // ASSUMPTION: assigning Direction rebuilds World
    smoke.Velocity = flightVelocity;
    ref var sparks = ref _particleEmitters[8];
    sparks.Position = headPos + back * 1.2f;  // behind the tip: removes shards ahead of the head
    sparks.Direction = back;
    sparks.Velocity = flightVelocity;
}
```
If `Direction` is a plain field, rebuild `World` from it the same way the emitter does at creation.
### 5c. Emission counts (fireball code): smoke 1/frame at 60 fps, sparks 3/frame.
### 5d. Ease-in flight (velocity must be the derivative of the position curve)
```csharp
float t = Math.Clamp(elapsed / FlightDuration, 0f, 1f);   // 0.4f
float e = MathF.Pow(t, 1.6f);
Vector3 headPos = Vector3.Lerp(startPos, endPos, e);
Vector3 flightVelocity = (endPos - startPos) * (1.6f * MathF.Pow(t, 0.6f) / FlightDuration);
Vector3 flightDir = Vector3.Normalize(endPos - startPos);
SetTrailEmitters(headPos, flightDir, flightVelocity);
```
### 5e. Fallbacks
- If `Vector2Curve.Key` doesn't compile: plain two-point curves (smoke 0.7 -> 1.7; sparks (0.32,0.09) -> (0.14,0.02)).
- Draw order: smoke must be drawn BEFORE the flame (otherwise the plume lies over the flame tail). Check where particles are drawn relative to the billboard.

## 6. Verification workflow to run next (replaces the browser middleman)
1. Build a capture harness (fixed 1/60 timestep, seeded RNG, chase camera `eye = p + side*8 + up*1.5`, look at `p - dir*1.5`; reset() must call StartFireball). Render frames k = 0..24 as `test_000.png`..`test_024.png`, plus a head-on set.
2. Measure per frame (script exists in spirit; bg (112,128,144); warm px = R-B>40; smoke = darker than bg and not warm; flame body = largest warm component): smoke pixel count and peak darkness, smoke left extent, count of warm blobs and warm px ahead of the head, spark px.
3. Build the temporal average of consecutive frames (e.g. frames 8..24) as the "what the eye sees" check; confirm the head/silhouette dominates and sparks/plume still register.
4. Targets: smoke < 30k px, peak darkness ~15/255 (compact, hard-edged, supporting weight), no warm px ahead of the head, sparks visible in the averaged image.
5. Iterate emitter values from the numbers; then tackle impact burst, launch flash, head glow/bloom (shader HDR >1), and optionally a palette texture and smoke erosion.

## 7. Open items / caveats
- HLSL for `FireBillboardHeat` was never compiled by Claude; all earlier numbers came from a numpy port. It does work in the user's engine per their captures.
- Emitter changes in section 5 are UNTESTED estimates; expect to tune smoke alpha/size and spark Spread after the first capture.
- Mock-ups of the plume (hard-edged cartoon trail) were composited over a captured frame, not engine renders.
- `ParticleEffect`/`Particle.fx` has only radial falloff; stepped alpha or noise erosion for smoke would need a shader change.
- Deliverables from the chat (download these): FireBillboardEffect.fx, fireball_mask.png, fireball_mask_layers.ora, heat_mask_kit.zip (layers/*.png per channel, campfire_mask_packed.png, packer scripts, INTEGRATION.txt), plus comparison images.

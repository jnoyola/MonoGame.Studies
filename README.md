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

## Study 3: Player Controller

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 3.1** | [study-3.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-3.1) | - |
| **Stage 3.2** | [study-3.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-3.2) | [study-3.1>3.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-3.1...study-3.2) |
| **Stage 3.3** | [study-3.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-3.3) | [study-3.2>3.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-3.2...study-3.3) |
| **Stage 3.4** | [study-3.4](https://github.com/jnoyola/MonoGame.Studies/tree/study-3.4) | [study-3.3>3.4](https://github.com/jnoyola/MonoGame.Studies/compare/study-3.3...study-3.4) |

Each stage adds one part of controlling a third-person character: how it moves, how the player sets the
controls, how the camera behaves, and how the character meets the ground. Number keys switch each technique
off and on, to compare with and without in motion. The character, its animations and the animation runtime
come from Study 1.

### Stage 3.1: Character Controller

<p align="center">
<img src="./Docs/Images/study-3.1.png" width="600" />
</p>

We start with a character that moves well. A kinematic capsule runs, jumps, climbs stairs and slides along
walls across a test course of ledges, ramps, stairs, gaps, walls and a tunnel. Input is read as actions, so
keyboard and mouse or a gamepad both work, and the on-screen prompts follow whichever the player touched
last. The simulation runs at a fixed 120 Hz and is drawn between steps, a third-person camera follows on a
spring arm that stops short of walls, and the run animation plays at the speed the character moves.

This study includes the following:
1. Input actions and maps, with composite bindings, radial dead zones, response curves, and prompts for the device in use
2. A kinematic capsule controller: collide and slide, walkable slopes, stepping up ledges, ground snapping, and penetration recovery
3. A collision world of triangles in a grid, with capsule sweeps by conservative advancement
4. Movement feel: acceleration and braking, walk, run and sprint, jumps defined by height and time, variable jump height, coyote time and jump buffering
5. A fixed 120 Hz simulation, interpolated for rendering
6. A follow camera on a spring arm, with smoothed following and wall avoidance
7. The run animation played at the speed the feet move, and a blob shadow
8. A test course, with number keys that switch techniques off to compare with and without

### Stage 3.2: Input Settings

<p align="center">
<img src="./Docs/Images/study-3.2.png" width="600" />
</p>

Next the player gets control of the controls. A pause menu rebinds every action on keyboard and gamepad,
swapping bindings when a control is already in use, and saves them between runs. It also holds the options
players expect: inverted look, swapped sticks, look speeds, and sprint held or toggled. The menu has its own
action map, so the press that opens or closes it never also acts in the game.

This study includes the following:
1. A pause menu on its own action map, with held navigation that repeats
2. Interactive rebinding of every action and each direction of movement, swapping on conflict
3. Bindings saved as JSON by action name, and a reset to defaults
4. Inverted look, swapped sticks, mouse and stick look speeds, and sprint held, toggled or by device

### Stage 3.3: Camera

<p align="center">
<img src="./Docs/Images/study-3.3.png" width="600" />
</p>

Then the camera gains the behaviour that makes it feel directed rather than attached. It holds its height
through a jump instead of bobbing, turns gently to follow when the player leaves it alone, and leads the run
so more of the frame is ahead. When walls push it in close, the character dithers out instead of filling the
view.

This study includes the following:
1. Holding the camera's height through jumps, while still following falls
2. Gentle auto-follow that always yields to the player
3. Look-ahead along the character's velocity
4. A dithered character fade near the camera, as an engine setting, with a separate shader technique so the opaque draw costs nothing extra

### Stage 3.4: Foot Placement

<p align="center">
<img src="./Docs/Images/study-3.4.png" width="600" />
</p>

Finally the character meets the ground. The body rises smoothly up stairs instead of popping up a step at a
time, each foot stands on the surface under it, and planted feet stay put in the world while the body moves
and turns over them. None of it needs authored data: standing height, planting and the knee's bend all come
from the animation clips.

This study includes the following:
1. Step smoothing between the simulated capsule and the drawn character
2. Foot placement: a ground trace per foot, hips lowered for the lower planted foot, and two-bone leg IK about the animation's own knee hinge
3. Foot locking, which holds planted feet in place and releases them as the animation lifts them

## Future Studies

UI, Special Effects

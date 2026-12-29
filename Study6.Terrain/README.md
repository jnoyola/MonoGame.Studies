# Study 6: Terrain

[All studies](../README.md)

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 6.1** | [study-6.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.1) | - |
| **Stage 6.2** | [study-6.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.2) | [study-6.1>6.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-6.1...study-6.2) |
| **Stage 6.3** | [study-6.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.3) | [study-6.2>6.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-6.2...study-6.3) |
| **Stage 6.4** | [study-6.4](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.4) | [study-6.3>6.4](https://github.com/jnoyola/MonoGame.Studies/compare/study-6.3...study-6.4) |
| **Stage 6.5** | [study-6.5](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.5) | [study-6.4>6.5](https://github.com/jnoyola/MonoGame.Studies/compare/study-6.4...study-6.5) |
| **Stage 6.6** | [study-6.6](https://github.com/jnoyola/MonoGame.Studies/tree/study-6.6) | [study-6.5>6.6](https://github.com/jnoyola/MonoGame.Studies/compare/study-6.5...study-6.6) |

Each stage adds one part of a large outdoor world: the land itself, what covers it, the water around it,
what grows on it, what happens when something touches it, and keeping all of it fast. Four worlds and four
visual styles are plain data, and any world works in any style. Number keys switch techniques off and on, to
compare with and without in motion. The character comes from Study 1, and movement, input and the camera come
from Study 3.

```
dotnet run --project Study6.Terrain/Study6.Game.DesktopGL
```

| On foot | Keyboard and mouse |
| ------- | ------------------ |
| Move, look | WASD, mouse |
| Jump | Space |
| Sprint, walk | Left Shift, Left Ctrl |
| Throw a blast that leaves a crater | F or left click |
| Roll a stone | G or right click |
| Respawn | R |

| Sculpting | Keyboard and mouse |
| --------- | ------------------ |
| Fly, look, faster | WASD, mouse, Left Shift |
| Up, down | Space, Left Ctrl |
| Brush, restore the original | F or left click, G or right click |
| Next tool: raise, lower, smooth, flatten, paint, hole, clear | Q |
| Next surface to paint | E |
| Narrower, wider | Z, X |

| Any time | Keyboard |
| -------- | -------- |
| Sculpt or walk | Tab |
| Next world, next style | F1, F2 |
| Next sea: still, calm, breezy, rough | F3 |
| Time of day | [ and ] |
| Save, load edits | F5, F9 |
| Show or freeze levels of detail; shadows, plants, grass, water, footprints; let time pass; let the character walk off ledges | 1 to 9 |

Options go after `--`, as in `dotnet run --project Study6.Terrain/Study6.Game.DesktopGL -- --world 2 --hour 18`:

| Option | |
| ------ | - |
| `--world 0` to `3`, `--style 0` to `3`, `--hour 0` to `24` | Where, how and when to start |
| `--sea 0` to `3` | Still, calm, breezy or rough, instead of the world's own |
| `--tour` | Fly over the world by itself |
| `--size 16` | Make every world this many kilometres across (1 to 32) |
| `--heightmap land.raw` | Use your own land: a square 16-bit little-endian RAW file, as World Machine, Gaea, Unity and Unreal export |

## Stage 6.1: Landscape

<p align="center">
<img src="../Docs/Images/study-6.1.png" width="600" />
</p>

We start with land that looks as if water made it. A short simulation raises mountains and lets rivers carve
them, which leaves valleys that drain to the sea, lakes in the hollows and a road between flat places. Finer
detail isn't stored: it is worked out where it is needed, by a stack of layers. The same stack serves the mesh
under your feet, the mountains on the horizon, collision and tree placement, so they always agree.

This study includes the following:
1. Mountains and valleys from uplift and river erosion, or an imported heightmap
2. Rivers, lakes and a road that shape the ground around them
3. Heights as an ordered stack of layers, evaluated at any place and any spacing, with room for a game's own layers
4. A quadtree of levels of detail that blend into each other, with no pops or cracks
5. Streaming on background threads, with coarser ground standing in until finer ground is ready, and uploads that never
   make the CPU wait for the GPU
6. Drawing relative to the camera, for steady precision in large worlds

## Stage 6.2: Surfaces and Styles

<p align="center">
<img src="../Docs/Images/study-6.2.png" width="600" />
</p>

Next the land gets its materials and its look. Rules of slope, height and wetness lay eight surfaces, from
meadow to cliff to snow. A visual style then decides how everything is drawn: natural, painted, low poly or
inked. The picture shows the Canyon world in low poly. A style is one record of settings, so a new one
needs no new code.

This study includes the following:
1. Eight surfaces placed by rules, blended by their relief so that stones show through grass
2. Patterns made in code, and cliffs textured from the sides so they don't smear
3. Four worlds (Highlands, Isles, Canyon and Tundra) and four styles, in any combination
4. Day and night, with haze, clouds, a moon and stars
5. Shadows at two scales: cascades near the camera, and a horizon map for mountains at any distance

## Stage 6.3: Water

<p align="center">
<img src="../Docs/Images/study-6.3.png" width="600" />
</p>

Water comes next. Sea, lakes and rivers use the land's own mesh, so they meet it exactly at the shore and
follow when it is dug. The sea is the sum of a few large waves out in the open, and of breakers that come in along
every beach. The swimmer and anything else afloat ride the same waves that are drawn.

This study includes the following:
1. Water that bends and colours what is under it, mirrors what stands over it, and gathers foam at the shore
2. Four kinds of sea as plain data: still, calm, breezy and rough
3. Breakers that slow down, pitch over and crash on a beach, whichever way it faces
4. Rolling seas with white caps and spray, and foam that doesn't repeat when seen from above
5. A camera that can be under water, or half in and half out

## Stage 6.4: Foliage

<p align="center">
<img src="../Docs/Images/study-6.4.png" width="600" />
</p>

Then things grow. Each species has a rule for the ground it likes, and a cell of the world always grows the
same plants, so nothing about them needs saving. Every plant is modelled in code in three forms, so forests
follow the visual style too.

This study includes the following:
1. Eight species of trees, plants and rocks placed by rules of surface, slope, height and wetness
2. Instanced drawing with three levels of detail, dithered into each other
3. Trees out to 2.2 km, and grass around the camera that thins with distance while keeping its cover
4. Wind
5. Leaves that dissolve around the camera

## Stage 6.5: Interaction

<p align="center">
<img src="../Docs/Images/study-6.5.png" width="600" />
</p>

Now the world answers back. The character walks on exactly the triangles that are drawn, wades and swims, and
slows down in sand and snow. Blasts leave craters, stones roll downhill and cut ruts, and a sculpting mode
reshapes anything while it is on screen. All of it writes to one layer of edits, which saves only what changed.

This study includes the following:
1. Collision for any number of moving things anywhere, whether or not that ground is drawn
2. Surfaces that change speed and grip, and raise dust
3. Wading, swimming, splashes and ripples
4. Cliffs to fall from, or to be kept from by a switch
5. Footprints and ruts that fill in again
6. Raising, lowering, smoothing, flattening, painting, clearing plants, and holes that can be fallen through
7. Grass that bends away from whatever passes, and leaves that dissolve between the camera and the character
8. Craters that use the same brushes, and edits that save, load and carry over between styles

## Stage 6.6: Performance

<p align="center">
<img src="../Docs/Images/study-6.6.png" width="600" />
</p>

Finally we measure it. The picture has over 50,000 trees and rocks in view, and takes under 7 ms to draw on an
Apple M2 at 1600×900. On the same machine, a fast flight over any of the four worlds holds 60 frames a second at
about 3 ms of CPU time per frame. On foot in the forest, with the frame rate uncapped, a frame takes about 5 ms.
A world 16 km across, with 16 times the area, runs at the same 60.

This study includes the following:
1. A repeatable flight over every world, with counts and timings
2. Far shadows redrawn in turns, from coarser ground
3. Far water drawn with fewer triangles
4. No garbage once everything in view has loaded

The design decisions, with their precedents, measurements and limits:
[landscape](DESIGN_landscape.md), [surfaces and styles](DESIGN_surfaces_and_styles.md),
[water](DESIGN_water.md), [foliage](DESIGN_foliage.md), [interaction](DESIGN_interaction.md), [performance](DESIGN_performance.md).

# Performance: design decisions

Where the time goes, what keeps it low, and what was measured. All numbers are from an Apple M2 (macOS, OpenGL, MonoGame 3.8.6) at 1600×900, in the `Profile` build. No other machine or graphics driver has been tried.

## Measurements

**A flight over each world.** `--tour` flies low at 55 m/s and streams everything the study can draw. The display runs at 60 Hz. The start-up and loading screens are left out.

| World | Frame interval, mean | CPU per frame, median / 95% / 99% | Most plants | Most triangles | Most draws |
| ----- | -------------------- | --------------------------------- | ----------- | -------------- | ---------- |
| Highlands, 24 s | 16.8 ms | 3.0 / 3.9 / 4.3 ms | 50,937 | 4.4 M | 1,162 |
| Isles, rough sea, 21 s | 16.8 ms | 2.7 / 3.5 / 3.9 ms | 2,986 | 2.6 M | 907 |
| Canyon, 14 s | 16.8 ms | 2.8 / 4.0 / 12.8 ms | 979 | 2.3 M | 1,043 |
| Tundra, 18 s | 16.8 ms | 2.5 / 3.2 / 3.7 ms | 20,395 | 2.6 M | 836 |
| Highlands at 16 km, 20 s | 16.8 ms | 3.7 / 4.4 / 4.8 ms | 51,178 | 6.1 M | 1,217 |

**Uncapped,** at the natural style:

| View | Per frame | CPU's share |
| ---- | --------- | ----------- |
| On foot in Highlands, 51,400 plants (4.0 M triangles) | 5.2 ms | 2.3 ms |
| The same, with plants off | 4.0 ms | |
| High over Highlands, 53,600 plants (the picture in the README) | 6.6 ms | 2.2 ms |
| The same, with plants off | 5.7 ms | |
| Low over a calm bay in Isles, water filling most of the view | 5.5 ms | 1.8 ms |
| The same, with water off | 3.0 ms | 1.2 ms |
| Out at sea in Isles, rough | 5.8 ms | 2.0 ms |
| The same, with water off | 3.5 ms | 1.3 ms |
| Under the surface in Isles | 4.4 ms | 1.7 ms |

The GPU sets the pace. Water costs about 2.4 ms where it fills the view, and nothing where none is in sight. Fifty thousand plants cost about 1 ms, since most are far away and only a few triangles each.

**Garbage:** none in frames that load nothing. A frame that asks for new ground or plants allocates under 1 KB, typically.

**Making a world:** about 0.3 s for 4 km and 1 s for 8 or 16 km, in the background. The first of a run takes about twice as long while code compiles. Loading what is in view takes about 1 to 2.5 s in all.

**Memory on the GPU:** about 330 KB per node, by calculation. A 4 km world holds about 600 nodes, or 195 MB; a 16 km world about 850, or 280 MB. Three maps per node are most of it, and compressing them would be the first saving.

**Hitches that remain.**
- A few frames in each flight take 12 to 35 ms, when nodes arrive in a bunch and new GPU memory is allocated for them.
- Every seven seconds or so a frame takes about 0.3 s. It is not specific to this study: the profiles of Studies 2 to 5 on the same machine show it too, at the same interval. Its cause isn't known.

## What keeps it fast

**Nothing waits for the GPU.** `Texture2D.SetData` on OpenGL waits for all drawing to finish. A node's maps are sent as vertices instead, one per texel, and drawn into its textures in one pass (Study 2's "Per-frame data written by drawing"). **Experimental**; the standard is a staging buffer, which MonoGame doesn't expose.

**Shadows draw no more than they must.** Drawing every cascade each frame from the full mesh would make them the largest cost of all: a flight over forest takes 30 to 34 ms per frame that way. Together, these hold it at 60 a second:
- The two far cascades are drawn in turns, each every fourth frame. They stand still in the world meanwhile. Unreal and Unity's HDRP can update far cascades less often in the same way.
- Terrain in the three wider cascades uses every other vertex, a quarter of the triangles. It is sunk by about its own error, or it would shade the finer ground it falls on.
- Each cascade clears only its own quarter of the atlas, by drawing, since a clear would wipe all four.
- Plants are drawn near to far, and use a coarser level in each wider cascade.

**Water shades only what shows, and samples only what can be seen.** Each of these was measured by switching it on and off within one run:
- Reflections follow each ray in 8 long strides, then close in on what they hit. Out on a rough sea there are none, since it would break any picture up.
- Water is drawn into a second target, which costs less than setting the scene aside and returning to it.
- Past the nearest ring its mesh uses every other vertex.
- Small waves are sampled without anisotropic filtering, and shadows from four texels, not nine. Neither shows on a moving surface.
- The second target starts with depth, worked out from the stored distances, and nodes are drawn near to far. Water behind hills and waves is never shaded.

**The horizon sweep runs on a worker.** It takes about 17 ms, too long for a frame while the sun moves. The last one serves until the next is ready.

**One buffer per node, one index buffer for all.** Drawing a node is a few parameters and one call. The grid is shared, and only heights differ.

**The sky is drawn last,** where nothing else has been.

**`Optimize` is on in every configuration,** including Debug. The terrain is all arithmetic, and unoptimised it streams too slowly to judge. Unreal's DebugGame configuration keeps its engine optimised for the same reason.

## Growing it

- **A larger world** adds about one level of nodes for each doubling. Draws and memory grow slowly, as the 16 km flight shows.
- **A weaker machine:** `Landscape.SplitRange`, `FoliageField.PlantRange` and `GrassRange`, a style's `GrassDensity` and the size of the cascades are the settings that matter most.
- **Many more plants** would need placement and culling on the GPU, as in Horizon Zero Dawn and Ghost of Tsushima. MonoGame has no compute shaders on OpenGL.

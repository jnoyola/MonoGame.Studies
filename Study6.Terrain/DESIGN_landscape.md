# Landscape: design decisions

A large outdoor world that looks shaped by water, streams as the camera moves, and can change while it is played. Each decision below says what was chosen, why, and where the precedent comes from. Pieces without a shipping precedent are marked **experimental**, with the standard alternative named.

## Making the land

**Simulate the coarse shape, compute the detail.** Noise alone gives hills, but not valleys that join up and lead to the sea. A simulated map gives those, but storing it finely enough to walk on takes gigabytes. So the world is simulated once at 8 m per cell (512² cells for 4 km), and everything finer is a function of position. World Machine and Gaea terrains are finished in the same two steps, with the detail baked. Here it is evaluated on demand.

**Erosion by the stream power law.**
- Each round routes water downhill over the whole map, adds up the area each cell drains, and cuts each cell toward its outlet in proportion.
- It is solved implicitly in one sweep from the sea upward, so nine rounds are enough. Droplet simulations need hundreds of thousands of drops for a similar result.
- Water finds its way out of hollows by Priority-Flood, which also tells how deep a lake would stand in each.
- It runs at half resolution first, then finishes at full resolution.
- Sources: Braun and Willett (2013) for the solver; Cordonnier et al., "Large Scale Terrain Generation from Tectonic Uplift and Fluvial Erosion" (2016); Barnes, Lehman and Mulla, "Priority-Flood" (2014).

**What the simulation learned is kept.** The drained area places rivers, wet ground and the plants that like it. Hollows deep enough become lakes at their outlet's level. Rivers start as traces down the drainage, so they always run downhill.

**The road takes the easy way.** A* joins level places with a cost that rises with the square of the grade, then the way is graded. The player starts at its first stop.

**Or bring your own land.** A recipe can name a square 16-bit RAW heightmap instead (`--heightmap`). Lakes, rivers, the road, surfaces and plants are worked out from it in the same way.

## Heights as a stack of layers

**One ordered stack, evaluated anywhere.** An `ITerrainLayer` changes a block of samples: the simulated map, then detail, rivers, roads, a game's own layers, and last the player's edits. A block can be anywhere and at any spacing, on any thread.
- One stack serves drawing at every level of detail, collision, and plant placement. They can't disagree, because there is only one definition of the ground.
- Nothing is baked, so changing a layer means evaluating again only where it applies.
- Precedent: Unreal's non-destructive Landscape Edit Layers and Landscape Splines. Those are combined on the GPU into stored heightmaps; here nothing is stored.
- The cost is evaluation: one block of 70² samples takes 1 to 2 ms on a worker thread.
- A layer must be a pure function of position. Neighbouring blocks and levels meet only because they compute the same value at the same place.

**Water shapes the ground around it.** A river cuts its bed, slopes its banks to the water where the land is higher, and builds a low bank where it is lower. A lake keeps a rim, and fine detail fades out at its shore. Without that, noise a metre high opens gaps that water stands in like a wall.

## Drawing it

**A quadtree of equal grids that morph (CDLOD).**
- Every node is 64×64 quads. The finest are 64 m across, and each level out is twice the size, so detail on screen stays even. A 4 km world has eight levels, and about 130 nodes are drawn.
- Before a node is replaced by a coarser one, its vertices slide onto the coarser surface. Levels change with no pop, and neighbours meet with no cracks.
- Source: Strugar, "Continuous Distance-Dependent Level of Detail for Rendering Heightmaps" (2010).
- Geometry clipmaps (Losasso and Hoppe, 2004) are the main alternative. A quadtree culls better, and a sculpted node can be rebuilt by itself.

**Each node carries both of its surfaces.** CDLOD reads heights from a texture in the vertex shader. Here each vertex holds its own height and the coarser surface's height at that place. Vertex texture reads are the least reliable part of `vs_3_0` through MonoGame, and collision needs the same numbers on the CPU anyway.

**Maps finer than the mesh.** Each node also has three small textures at two texels per quad: normal, openness and water depth, then the weights of eight surfaces. Lighting keeps the detail a coarse mesh drops. Far mountains look rugged on triangles tens of metres wide.

**Skirts are a last resort.** Matching edges can still differ by a pixel's rounding, so a short skirt hangs from each node's edge. Nodes with holes have none, because it would show through the hole.

**Relative to the camera.** Positions reach the GPU relative to the eye, with the subtraction done on the CPU. Floats lose a centimetre of precision tens of kilometres out, which shows as trembling. Unreal calls this translated world space.

## Streaming

**Workers build, the game thread uploads.** All but two cores run low-priority threads that take the most urgent node, coarse before fine and near before far. At most 24 are in flight, so a turn of the camera never waits behind old requests. Three nodes at most are uploaded per frame.

**There is always ground.** A node is replaced by its children only when all four are ready. Outrunning the streaming shows softer hills, never a hole.

**Edits swap in whole.** An edited node keeps its old mesh until the new one is ready, a frame or two later. Edits near the camera go first.

## Limits

- One height per place: no overhangs or caves. A hole can be cut for a cave mesh to stand in, as in Unity and Unreal, but the study has no such mesh.
- A few river mouths drop more steeply than real ones: of all river samples, between 0 and 22 in each world fall more than 1.5 m at once.
- The coarse map stays in memory. At 1024² it takes about 20 MB, whatever the size of the world. A world beyond about 32 km would need it split into tiles.

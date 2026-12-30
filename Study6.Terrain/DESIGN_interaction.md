# Interaction: design decisions

Everything that touches the ground: walking, swimming, stones, blasts and a sculpting brush. Each decision below says what was chosen, why, and where the precedent comes from.

## Collision

**The drawn triangles are the solid ones.** `TerrainCollider` evaluates the layer stack at the finest mesh's spacing and splits quads along the same diagonal. Feet neither float nor sink.

**Tiles are built where something asks.** A tile of 32×32 quads is evaluated at the first query and kept until 256 newer ones push it out. It doesn't depend on what is drawn, so a stone can land a kilometre away. Unity's TerrainCollider and Unreal's landscape keep a separate collision heightfield too, but loaded with the terrain.

**One world of sources.** The collision world asks its sources (the ground, then trees and rocks) for the few triangles near each query, where Study 3's holds a fixed list. Its queries are the same, so the character controller and camera work on either.

**Trees and rocks are solid wherever something asks,** like the ground, however far away the camera is and while a new style is loading. Drawing and collision both read one placement (`PlantCells`).
- Where a cell is already planted, collision reads it. Elsewhere `PlantCollider` plants only the 32 m block it needs, on the spot, and keeps the last 256. The rules give the same plants either way. A block takes a fraction of a millisecond, where a whole cell takes several.
- Precedent: in Unity, trees collide through the [Terrain Collider](https://docs.unity.com/en-us/engine/current/manual/physics-section/physics-overview/collision-section/collider-shapes/terrain-colliders/class-terrain-collider), which is built from the terrain's data and not from what is drawn.

**A floor under the floor.** Something that falls through a hole and far below the ground is put back on the nearest solid ground, or removed if it is a stone.

## Underfoot

**Surfaces change how it feels.** Sand and snow slow the character, snow and gravel grip less, and a path is a little faster than a meadow. Soft surfaces take prints, and dry ones raise dust.

**Prints are remembered as marks and drawn into one texture.** A 64 m window around the camera at 1024² holds up to 700 marks, which fill in over 90 seconds. It is drawn again only when something changes. The ground shader reads it as a dent. Precedent: the deformable snow of Batman: Arkham Origins and Rise of the Tomb Raider. Those move the surface itself; here the dent is in the lighting only, since the mesh is 1 m apart.

**Water has three depths.** The character wades, slowed by depth. Past 1.3 m it floats and swims, and it climbs out where the bottom rises. Afloat it rides the waves, carried up and down with the water. Splashes and ripples come from the same few events. There is no swimming animation for this character, so it leans forward and uses its run.

**Ledges are open, and can be guarded.** `CharacterSettings.CanWalkOffLedges` is on, so the character can run off a cliff and fall. The name is Unreal's, whose character movement has the same setting; games without climbing or falling usually place invisible walls by hand instead.
- Off, a drop deeper than `MaxLedgeDrop` (1.2 m) stops the character, who slides along the edge rather than sticking to it. Jumping doesn't get past it either, which goes further than Unreal's setting.
- The edge is found from the ground, not marked by a designer, so it follows sculpting and craters. Slopes that can be walked can still be jumped down.
- Checked with 1,200 simulated runs of 8 s beside cliffs in three worlds, half of them jumping. Unguarded, 351 fell, by up to 275 m. Guarded, the deepest descent was 3 m, down a series of low banks.
- It guards walking and jumping. A swimmer isn't guarded, and one already over an edge is left to fall.

**Foot placement is Study 3's,** and works on slopes unchanged.

## Changing the ground

**One layer holds every edit.** `EditLayer` is the top of the stack: height offsets, painted surfaces, holes and cleared plants, in tiles of 64 m that exist only where something was touched.
- An untouched world costs nothing, and a save holds only the edits, compressed. A few brush strokes took 1.3 KB.
- A save is written to a second file, which then replaces the old one, so a crash while saving leaves the old save readable. Microsoft [describes this](https://learn.microsoft.com/en-us/windows/win32/fileio/deprecation-of-txf) as the common approach for documents.
- Restoring means fading an edit out, so the original land is always underneath.
- Precedent: sculpting in Unity's and Unreal's terrain tools, there while editing rather than while playing.

**The game uses the same brushes.** A crater is four strokes: raise the rim, dig the bowl, paint bare earth, clear plants. Anything a designer can do, a game event can do.

**One call tells everyone.** `TerrainScene.Apply` marks the changed area for the mesh, collision, plants and shadows. Collision follows at once, and the picture within a frame or two.

**Holes** are cells of the edit layer with no ground. Only nodes that contain one use the shader that discards pixels. The brush can aim at the missing ground, so that a hole can be filled in again.

**Stones** are spheres swept through the same collision. They bounce, roll with each surface's grip, sink slowly in water, and wake when the ground under them is dug away. They step 60 times a second and are drawn between steps, as the character is. They don't push each other; that would need a physics engine.

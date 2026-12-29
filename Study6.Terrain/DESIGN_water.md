# Water: design decisions

Sea, lakes and rivers: how they are drawn, how they move, and what floats on them. Each decision below says what was chosen, why, and where the precedent comes from. What water costs is in [performance](DESIGN_performance.md).

## The surface

**Drawn on the landscape's own nodes, after everything solid.** Water uses the node's grid at the water's height, and knows its depth from the same vertices that draw the ground, so it thins to nothing exactly where the two meet. It follows edits: dig beside a lake and it fills the hole.

**It reads the finished scene.** Solid surfaces write their distance beside their colour. The water is drawn into a second target that starts as a copy of the first, and from the first it:
- bends what is behind the surface, and leaves alone what stands in front;
- takes out light for every metre looked through, red first, or whatever the water's own colour lacks;
- puts foam round anything that stands in it, not only along the shore.

Precedent: Unreal's Single Layer Water and Unity HDRP's water work from the same two inputs.

**It mirrors what is on screen,** by following each reflected ray across the picture (screen-space reflections, McGuire and Mara, 2014). What is off screen can't be mirrored, and there it falls back to the sky. Planar reflections would need a second drawing of the world.

**Its patterns are made in code,** in one texture: small waves summed from 56 sines, the light those waves really gather on the bottom, found by sending rays through them, and lacy foam.

## The sea

**The sea has waves of two kinds,** and `SeaState` holds the settings of both: Still, Calm, Breezy and Rough. Each world has its own, and one eases into another.
- **Outside, twelve Gerstner waves** added together, from 170 m long down to under 5 m. They gather water toward their crests, which makes them sharp, with broad troughs, and wind pushes high crests over. Where a crest is drawn together too far, it breaks into a white cap, and the foam trails behind it. Slow changes in height bring the large waves in sets, and end each crest somewhere along its length. The waves, their directions and their speeds never change, only their heights do.
- **Along a shore, breakers.** A map of the distance to the coast says when each arrives, so they always come in along the beach, whichever way it faces. Real waves slow down in shallow water, and these bunch up in the same way. Where the water is little deeper than they are high, they steepen, pitch over toward the beach and fall, leave foam to drift, and run up the sand. They take over where the open sea dies away, over the last 70 m, so they have to be large enough to carry on from it, or a gale would have a calm strip along every coast. A rough sea has 13 m waves outside and breakers of up to 7.5 m, which break far out as well as on the sand.
- **Spray** flies off both, and up from rock where a breaker meets it. Each step looks at 48 random places near the camera, so its cost has a limit.

**Foam must not repeat from above.** One tiled pattern shows as a grid of the same patches from a height. So where foam gathers comes from noise at three sizes, laid at different angles, each bending the next, and from the waves themselves. The sun's glitter spreads into a soft sheen with distance, since a far pixel holds many waves; as sharp glints it would show the tiles again.

Precedent: Gerstner waves are the usual choice for games without a compute shader. Sea of Thieves sums many more by Fourier transform (Tessendorf, 2001), which `Sea` could be changed to without touching the rest. The mesh moves sideways as well as up, so a breaker can lean out over its own foot, but a hollow tube would need a mesh of its own.

**Whatever floats rides the waves you see.** `Sea.At` works out the same sums on the CPU for the swimmer, stones, splashes and the camera's waterline. Lakes get only a little of the waves, and rivers with them.

## The camera, styles and distance

**The camera can be under water, or half under.** The last pass asks for each pixel whether its own spot on the lens is below the surface, using the same waves as the mesh. That gives a waterline across the view, with the water's colour, haze, shafts of light and caustics only below it. Where a breaker folds over there are three surfaces on one plumb line, so the camera counts those above it: an odd number means it is in the water, an even one that it is in the air under the lip. From underneath, the world above shows through a round window overhead (Snell's window), and the rest of the surface mirrors the water.

**Styles change it too:** steps of colour, foam, strength of ripples, and flat facets in low poly.

**Rivers and lakes are painted onto far ground,** where nodes are too coarse to hold them as meshes.

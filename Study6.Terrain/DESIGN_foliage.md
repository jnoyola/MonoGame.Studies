# Foliage: design decisions

Trees, rocks and grass over the whole world, placed by rule and drawn by the thousand. Each decision below says what was chosen, why, and where the precedent comes from. **Experimental** marks what goes beyond established practice, with the standard named beside it.

## Where things grow

**Rules, not painted instances.** A `ScatterRule` names a species, the surfaces it likes, limits of slope and height, a taste for wet or dry ground, how much it gathers into groves, and how much of the land those groves cover. A jittered grid is tried, and the tries that suit the ground are kept. Precedent: Unreal's procedural foliage and Horizon Zero Dawn's placement (van Muijden, "GPU-Based Procedural Placement in Horizon Zero Dawn", GDC 2017), which runs on the GPU.

**A pure function of place.** The same cell always grows the same plants, whoever asks and in whatever order. Nothing about them is saved or sent anywhere. Edits only say where they are cleared.

**Planted on the drawn ground.** A cell evaluates the same layer stack as the mesh, at the same spacing, so nothing floats or sinks. An edit replants the cells it touches.

## Modelled in code

**Eight species, three levels of detail, three forms.** The forms are separate leaves, rounded crowns and flat facets, chosen by the style. Modelling them in code keeps the study free of assets and shows that one placement can wear any look. A game would load authored models into the same `PlantMesh`.

**One tint per plant, bark excepted.** Vertices are near white and take the instance's tint; bark keeps its own colour. One spare bit of the vertex's wind value marks which is which.

## Drawing thousands

**Instanced by cell, with levels by block.** Plants live in 128 m cells and grass in 16 m cells. A plant cell is sorted by species, then by 4×4 blocks. Each block picks its level by distance, and runs of blocks at the same level go in one draw. Sorting happens once, when the cell is planted; nothing is uploaded again as the camera moves.

**Levels dither into each other.** Around the changeover both are drawn, one with each half of a dither pattern, so together they cover every pixel once. Unity and Unreal do the same (LOD cross-fade, dithered LOD transitions).

**Far trees are simple meshes, not pictures.** Impostors are the standard for this. A far pine here is ten triangles and already takes the light, the style and its own tint; an impostor would need baking for each style.

**Far trees move toward the colour of the ground.** With the colours that suit a close view, a forest seen from high up is dark specks on bright grass: its tint is cooler, shade is painted into the meshes, and the sun meets mostly steep sides. Between 60 and 700 m, three things ease in:
- The tint moves halfway to the colour of the ground the tree stands on, worked out when it is planted. It can't get much brighter than the tree's own, or trees on snow would turn white.
- The light treats the crown partly as if it faced up, as a whole forest does.
- The painted shade fades a little.

Close trees keep their full colour. This was tuned by eye, not taken from a published method.

**Grass thins and widens.** With distance fewer clumps are drawn and their blades grow wider, so the ground stays as covered. At 95 m they have shrunk into it. Grass is lit by the ground's normal and takes the ground's colour at its root, so the edge doesn't show. Source: Wohllaib, "Procedural Grass in 'Ghost of Tsushima'" (GDC 2021), there with blades made on the GPU.

## Alive

**Wind in two parts:** a slow lean of the whole plant and a quick flutter at its ends, with waves rolling over grass. This is the usual vertex animation, as in Sousa, "Vegetation Procedural Animation and Shading in Crysis" (GPU Gems 3, 2007).

**Grass bends away from what passes.** The last eight places something moved push blades aside and spring back.

**Leaves dissolve in front of the character.** Near a tree a follow camera ends up inside the crown. Leaves around the camera, and those between it and the character, dissolve by dither. Only blocks within 11 m of the camera use that shader, because discarding pixels costs the GPU its early depth test. Shadows stay whole.

**Trunks and rocks are solid, crowns and bushes aren't.** The collision world asks for the few near each query, whether or not they are drawn (see [Interaction](DESIGN_interaction.md)).

## Limits

- Trees can't be felled; they can only be cleared by an edit.
- Bushes and small rocks stop at 320 to 380 m. That is visible if you look for it on open slopes.
- In the low-poly style a little grass can overlap the path's edge, because facets are wider than the path's border.

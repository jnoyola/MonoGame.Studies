# Surfaces and styles: design decisions

What covers the land, how it is lit, and how one world can be drawn in very different ways. Each decision below says what was chosen, why, and where the precedent comes from. **Experimental** marks what goes beyond established practice, with the standard named beside it.

## World and style are separate

**A world never says how it is drawn, and a style never says what is there.** `WorldRecipe` holds the land, the rules for surfaces and plants, the palette and the air. `VisualStyle` holds the mesh spacing, patterns, steps of light, grading, plant form and water. Any of the four worlds opens in any of the four styles. Both are records of settings, so a new one starts as `with { … }` on an old one.

**What makes the four styles:**

| Style | Ground | Light | Plants |
| ----- | ------ | ----- | ------ |
| Natural | Detailed patterns with relief | Smooth, filmic | Separate leaves |
| Painted | Dabs of a broad brush | Two soft steps, blue shade, bright edges | Rounded crowns |
| Low poly | Flat triangles 5 m wide, no textures | Smooth on flat faces | Faceted |
| Inked | Faint dabs, contour lines | One hard step, a palette pulled toward paper | Rounded crowns |

Painted follows The Legend of Zelda: Breath of the Wild and Studio Ghibli's backgrounds. Low poly matches Study 1's characters.

**Low poly is a real mesh, not a filter.** The style asks for 5 m between vertices, and collision and plants use the same spacing. The character stands on the facets that are seen. Edits are kept at their own 1 m spacing, so they carry over between styles.

## Surfaces

**Eight slots, placed by rules.** Bands of slope, height and wetness with soft, noisy edges are applied in order like coats of paint. Roads, river beds and painted ground go on top. This is the auto-material of Unreal and Gaea, kept as data. The slot decides how the ground behaves underfoot; the palette and style decide how it looks.

**Relief decides who shows at a border.** Blending by weight alone fades grass into stone like a ghost. Comparing weight plus relief lets grass keep to the cracks. Source: Mishkinis, "Advanced Terrain Texture Splatting" (2013); now standard in Unity's and Unreal's terrain shaders.

**Only surfaces that are present are sampled.** Most pixels hold one to three of the eight, and the shader branches past the rest.

**Cliffs are textured from the sides.** Rock uses two projections instead of the usual three, because the top of a rock is nearly always another surface.

**Patterns are made in code, in one texture each.** It holds a normal, relief and tone, and the palette gives the colour. A surface costs one sample, and a world can be recoloured freely. Authored textures fit if they are packed the same way.

**Variation at large scale.** Soft patches of lighter and darker ground hide the tiling from a distance.

## Light and air

**Shadows at two scales.**
- Near the camera, four cascades of 1536² reach 13, 42, 130 and 420 m to each side. They move in whole texels so edges don't crawl. Source: Engel, "Cascaded Shadow Maps" (2006); the standard of Unity and Unreal.
- Beyond them, a horizon map holds, for each point of the coarse map, the height below which the sun is hidden. One sweep across the map away from the sun fills it.
- **The second part is experimental.** It descends from horizon mapping (Max, 1988), which stores many directions; this stores only the sun's. The standards are a distant cascade (Unity) or distance field shadows (Unreal). It costs one texture sample at any distance, and mountains shade whole valleys at sunset. It resolves 8 m, so it suits mountains and not trees.

**One set of light for everything.** Ground, plants, water and the character include the same `Common.fxh`: sun, sky, shadows, clouds, haze and grading. A style changes them all together. The scene is drawn as light into a half-float target, and one last pass (`Lens.fx`) grades it to the screen. Bloom would fit there.

**Edges are smoothed afterwards,** by FXAA (Lottes, 2009), not by MSAA. Water needs the distance to each pixel, and MonoGame's OpenGL targets can't hold it when multisampled (below). FXAA costs less and catches edges inside textures too, but it can't recover detail thinner than a pixel, such as distant grass. The usual next step is temporal antialiasing.

**Haze takes the sky's colour behind it,** thicker near the ground. Distant land fades into the sky it stands against.

**Creases gather shade.** Each node's map stores how far the ground curves up around a point. That is a cheap stand-in for ambient occlusion, which the study doesn't have.

## MonoGame on OpenGL

Limits that shaped the shaders, for anyone changing them:
- A `float4x4` whose last column is never used gets three registers, but MonoGame writes four, over whatever parameter comes next. Use `float4 rows[3]` or `float4x3`. Leaving out the third column in a pixel shader shifted the colours that followed in the same way.
- An array of vectors shorter than a matrix gets the wrong registers when both are in one shader: the compiler puts the largest first, MonoGame puts arrays first. Make one array longer than four.
- An array indexed in a vertex shader's loop may not translate ("relative address needs replicate swizzle"). Add `[unroll]`.
- A multisampled render target is always 8 bits a channel, whatever format is asked for. A half-float target has to do without MSAA.
- Byte vertex attributes arrive as 0 to 1 only under `VertexElementUsage.Color`. Under `TextureCoordinate` they arrive as 0 to 255.
- `tex2Dlod` in a pixel shader loses its level.
- `tex2D` inside a `[branch]` doesn't compile; pass the gradients with `tex2Dgrad`.

# Design: Shapes and Text (Stage 4.1)

The techniques behind stage 4.1, why each one is there, and the shipping-engine or published precedent it
follows. Where our implementation differs from the standard one, the entry says so.

## Shapes

### Boxes computed in the shader
- **What:** A box is one quad. The pixel shader finds each pixel's distance to the rounded rectangle and
  derives everything from it: the edge, antialiased across one pixel, a radius per corner, the border and the
  shadow. A sweep hides the part of a box before an angle, for cooldowns and rings.
- **Why:** Sharp at any size and resolution, with no artwork to make or load, and every property can animate.
- **Precedent:** Unreal's Slate rounded box brush, and Zed's GPUI, which draws rectangles, shadows and glyphs as
  instanced quads. The distance function is Inigo Quilez's.
- **Standard alternative:** Nine-sliced textures (Unity's sliced sprites, Unreal's box brushes). They suit
  frames painted by an artist. Ours get their grit from materials, below, and keep every size and state from
  one description.
- **Difference:** A shadow is a smooth step over the box's distance, not a true Gaussian. The difference shows only
  where a blur is wide next to the box, so the corners are rounded by the blur to hide it.

### Materials
- **What:** A box can have a `Finish`: a tileable greyscale picture that lightens and darkens its colours. The
  same picture wears the edge away (torn paper, a dry brush, a bar smeared along its trough), breaks up a
  darkening towards the edge, and goes with a bevel that lights the border from the top left. Corners can be
  round, cut or scooped. A tile can drift, for smoke.
- **Why:** Flat boxes in other colours still look like one theme. The picture is anchored to the box and
  starts at another place for each element, so a grid of slots doesn't repeat one scratch.
- **How:** Eight pictures share two 512 by 512 textures, one to a colour channel, and every box has the number
  of its own, so all of it stays in the one draw call. The pipeline levels each scan to a median of middle
  grey.
- **In motion:** The tile's size goes to the shader as a whole float. Packed into a byte, in steps of 8
  pixels, it made the paper jump about while a dialog grew.
- **Precedent:** Material brushes in Unreal's UMG, which put masks and tiling noise on a widget; overlay and
  mask textures in Unity's UI shaders. Channel packing is common for terrain and character masks.
- **Difference:** One fixed set of effects instead of a material graph per widget, which would each break the batch.
- **Cost:** Two more texture samples for every pixel of UI, and 8 bytes more for each quad. On the CPU, 1000
  unit frames took 0.67 ms against 0.62 before. The time on the GPU wasn't measured.

### Corner ornaments
- **What:** An SVG drawn for the top left corner, mirrored to the other three by swapping its texture coordinates.
- **Precedent:** What nine-slicing does for corners, but from the icon atlas, sharp at any size and in the
  theme's colours.

### Everything in one draw call
- **What:** Boxes, shadows, glyphs, icons and glass are the same 84-byte instance with a different kind. They
  share one technique and are drawn in the order they were added. Only a change of image texture starts
  another draw: the portrait and the minimap are the HUD's two. Clipping moves the quad's corners in the
  vertex shader, so a scrolled list needs no scissor and no extra draw.
- **Why:** UI must be drawn strictly in order, which breaks batches wherever a texture or shader changes: a list
  of icons with text would alternate between two.
- **Precedent:** Unity's UI Toolkit draws with one "uber" shader and a shared vertex buffer for the same reason.
- **Difference:** The shader computes all kinds' samples for every pixel, which costs the GPU a little to save
  the CPU a lot. Clips are rectangles only: no rounded or shaped masks.

### Whole pixels at rest
- **What:** Box edges, borders and text baselines are rounded to whole pixels, unless the element is moving or
  scaling.
- **Why:** An edge between two pixels is a grey blur, and small text on a fractional baseline looks uneven. While
  something slides, though, rounding makes it stutter.
- **Precedent:** Slate's and WPF's pixel snapping.

## Text and icons

### Signed distance fields
- **What:** The atlas stores each glyph's distance to its outline, not its picture. The shader turns the distance
  into coverage at the size drawn. Outlines and soft shadows come from the same field.
- **Why:** One texture serves every size, from 13 units to a title, at every resolution, and text can scale and pop
  without being rasterized again.
- **Precedent:** Chris Green, "Improved Alpha-Tested Magnification for Vector Textures and Special Effects"
  (Valve, SIGGRAPH 2007). TextMesh Pro and UI Toolkit in Unity, and Godot's and Unreal's distance field fonts.
- **Standard alternative:** Glyphs rasterized per size, hinted by the platform, are crisper for long small text.
  Multi-channel fields (Viktor Chlumsky's msdfgen) keep corners sharp when hugely magnified; ours round off
  slightly, which shows only well beyond the sizes used here.

### Fonts and SVGs read by our own pipeline
- **What:** The content pipeline reads the outlines of the TrueType fonts, their kerning pairs and the SVG
  paths, and computes exact distances to their lines and curves. Nine font faces share three colour channels
  and the icons take the fourth, so all text and icons are in one 2048 by 2048 texture (16 MB). The list is a
  small JSON file.
- **Why:** MonoGame's SpriteFont bakes one size of one face into each texture. No native tool needs installing.
- **Precedent:** msdf-atlas-gen and TextMesh Pro's font assets do this job.
- **Not done:** Characters beyond Western European languages, right-to-left text, and shaping (Arabic, Devanagari).
  A game that needs those should use HarfBuzz and an atlas filled at runtime.

## The scene behind

### Frosted glass
- **What:** The scene is drawn to a texture, which is halved four times and doubled back up with a few filtered
  samples each time. Glass panels sample the result at their own place on the screen. Nothing is blurred
  when the theme has no glass.
- **Why:** Panels stay readable over anything while keeping the scene's colours. One blur serves every panel.
- **Precedent:** Marius Bjørge, "Bandwidth-Efficient Rendering" (SIGGRAPH 2015); Unreal's Background Blur widget.
- **Difference:** Glass shows the scene but not other UI underneath it, which would need a blur per layer.

### Antialiasing on the scene, not the UI
- **What:** The scene's texture has 4x MSAA. On macOS, or where the texture can't be multisampled, its copy to the
  screen smooths edges with FXAA instead. The UI is drawn over the result either way.
- **Why:** MSAA smooths edges better and leaves textures sharp. On macOS, though, paced runs with it stalled for
  about a quarter of a second every few hundred frames. Timing the steps put the stall between the end of the scene
  and the first blur pass, where MonoGame resolves the samples. Without multisampling there were no stalls in 4,900
  frames. We haven't established why the driver does it. Windows (GeForce RTX 2080) doesn't stall.
- **Precedent:** MSAA in Unreal's forward renderer; Timothy Lottes, FXAA (NVIDIA, 2009). Engines draw the UI after
  antialiasing, so text isn't blurred.
- **Difference:** This is the short form of FXAA. It leaves an occasional speck on small, detailed shapes, such as
  the faces of distant characters, that multisampling averages away.

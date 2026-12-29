# Design: Performance (Stage 4.4)

The techniques behind stage 4.4, why each one is there, what each one saves, and the shipping-engine precedent
it follows.

## The load

### A crowd of unit frames
- **What:** R adds 100, 250, 500 or 1000 unit frames over the game. Each is ten elements with icons, a name, a
  health bar and a number, bound to a unit of its own. N sets what they do. *Moving*: every frame drifts and a
  60th of them lose health each frame, like nameplates in a battle. *Changing*: only the health changes, like
  raid frames. *Still*: nothing does, like an open menu.
- **Why:** A real HUD is too small to measure. Each motion lets the UI keep something else from the last
  frame. When still, everything. When changing, all but a few bars and numbers. When moving, the drawing of
  each frame but not its place, which is where a technique that only skips unchanged frames would save
  nothing. An engine can be fast at one and slow at another, so a single number would hide it.
- **Precedent:** Studies 1 and 2's crowds.

### How it was measured
- **What:** The `Profile` build (Release with the measurement tools) on an Apple M2 laptop on battery, 1920 by
  1080, paced at 60 frames a second. For the table, both techniques were switched together every second within
  one 19 s run per motion, leaving 364 to 416 frames on each side. Times are CPU only. The switch is gone
  since, as both techniques are standard; `--no-reuse` starts the game without them.
- **Why:** A paced game leaves the processor idle, so it changes speed: the same work measured up to twice as
  slow from one run to the next. Switching within a run gives both sides the same conditions. Trust the
  ratios and the counts of elements more than the milliseconds.
- **Not measured:** GPU time, and any machine but this one.

## Results

1000 unit frames, about 23,000 quads in one draw call. UI time is updating, layout, drawing and upload together.

| | UI, median (ms) | UI, 95th percentile (ms) | Whole frame, median (ms) | Elements drawn | Elements laid out |
| --- | --- | --- | --- | --- | --- |
| Moving, off | 1.29 | 2.13 | 1.59 | 9,103 | 9,126 |
| Moving, on | **0.48** | 0.81 | 0.78 | 1,388 | 9 |
| Changing, off | 1.30 | 1.82 | 1.51 | 9,103 | 9,126 |
| Changing, on | **0.38** | 0.54 | 0.60 | 1,388 | 9 |
| Still, off | 0.95 | 1.55 | 1.18 | 9,103 | 0 |
| Still, on | **0.19** | 0.27 | 0.44 | 17 | 0 |

With both on and the crowd moving, the UI takes about 0.06 ms for 100 frames, 0.11 for 250 and 0.25 for 500. The HUD
alone takes 0.02 to 0.03 ms with them on or off: a normal HUD doesn't need either.

The table is from before the materials, the minimap and the compass. To see what they cost, both versions ran
the moving crowd one after the other, on a day when the laptop ran slower: 1.89 ms before and 1.92 after with
both techniques off, and 0.62 and 0.67 with them on.

Later, with the paper theme as the default and the laptop slower still, separate Debug runs of `--no-reuse`
and the normal game gave 8.6 and 2.1 ms for the moving crowd: layout went from 3.8 to 0.02 ms, and drawing
from 4.6 to 1.7. The HUD alone took 0.10 ms.

With the hero's figure on the equipment page, a Debug run gave the UI 0.10 ms there and 0.07 ms on the HUD,
and the page made no garbage once settled. Drawing the figure isn't in the UI's time. The whole frame's CPU
time was 0.34 ms with it and 0.28 ms on the HUD. The page then still drew lines from the slots to the figure,
which are gone since.

## Techniques

### Retained drawing
- **What:** Each element remembers which run of last frame's instances it drew. If nothing in it changed, the run is
  copied instead of visiting its elements, and shifted if it moved. If nothing changed anywhere, the graphics
  card's copy of the whole frame is drawn again.
- **Why:** Most of an interface is the same as in the frame before. In the changing crowd it takes the drawing
  step from 0.74 to 0.25 ms.
- **Precedent:** Slate's invalidation panels and global invalidation, and UI Toolkit, which regenerates only
  the vertices of changed elements.
- **Difference:** Engines keep vertices on the GPU and patch ranges. We copy runs into a new buffer and upload
  all of it, which is simpler and keeps one draw call in order. The upload is about 0.08 ms for 23,000 quads.
- **Standard alternative:** Drawing parts of the UI to a texture (Unreal's Retainer Box) also saves GPU time,
  at the cost of memory and blending through the texture.

### What can be copied
- **What:** A run is used only under the same scale, opacity, colour and clip, and moved only by whole pixels.
  If it moved and any of it is cut off by a clip, it is drawn again, because the cut-off part isn't there to
  copy.
- **Why:** The result has to be the same picture. We compared 264 frames of the HUD, menus, inventory, themes
  and crowd, drawn with and without both techniques. 241 were identical. In the others, up to 768 pixels
  differed by one step of 255, from rounding. With the materials, minimap and dialogs added, 180 more frames
  gave the same result, and so did 172 with the equipment and the map. With the hero's figure and the new map,
  all of 590 were identical. With the chest, 340 of 350 were, and the rest differed by one step in up to 27
  pixels. The comparison had first found three bugs: a wrapped label that kept its old text, rows missing
  after a scroll, and icons resting half a pixel off.
- **For widgets:** What follows the world should move by `ui.WholePixels`. By a fraction it is still right,
  but drawn anew.

### Partial layout
- **What:** A change climbs to the nearest element whose size its content can't affect, and layout runs from
  there. Text that comes out as wide as before needs none.
- **Why:** One number in one frame laid out all 9,126 elements, every frame: 0.5 ms. Now it lays out about nine.
- **Example:** The gold count goes from 980 to 1,020. Its label gets wider, so its row must place the coin
  again. The row is in a panel of fixed width, so the panel can't change, nor can anything outside it, and
  layout stops there.
- **Precedent:** Flutter's relayout boundaries and Slate's layout invalidation.
- **For widgets:** Fixed, percentage and growing sizes stop a change from spreading. A long chain of `Fit` doesn't.

### No garbage
- **What:** Frames in which no screen or notice opens or closes allocate nothing. Styles are looked up once
  per element and theme.
- **Why:** The garbage collector's pauses show as hitches. Building a style on the spot for every element had
  cost about 7 KB a frame.
- **Limit:** Opening a screen allocates, as it builds its elements (about 150 KB for the inventory, the
  largest), and so, a little, does each loot notice.

## Not done

- **Changing bars:** With 1000 frames, about 1,400 elements are still visited each frame, one for every unit
  frame and the rest inside those whose bars are moving. A flatter structure would save a little more, at the
  price of the tree's simplicity.
- **Virtualized lists:** A list creates every row, seen or not. That suits an inventory; an auction house with
  thousands of rows should recycle the few that show, as UI Toolkit's `ListView` does.
- **Threads:** All of it runs on the main thread. At half a millisecond for 1000 frames, there was no reason
  to split it.

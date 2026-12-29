# Design: Layout and Widgets (Stage 4.2)

The techniques behind stage 4.2, why each one is there, and the shipping-engine precedent each follows.
Where our implementation differs from the standard one, the entry says so.

## The tree

### A retained tree, declared in C#
- **What:** A screen is a tree of `Element` objects nested in object initializers. The objects stay, and setting a
  property at any time marks what has to be laid out or drawn again.
- **Why:** The code reads in the shape of the screen, with the compiler, completion and refactoring that go
  with C#, and a widget is just a class. Keeping the tree is what makes focus, animation and stage 4.4's
  savings possible.
- **Precedent:** Retained trees: Unity's UI Toolkit, Unreal's UMG and Slate, Godot's Controls. Declared in code:
  Slate, Flutter and SwiftUI.
- **Standard alternative:** Immediate mode (Dear ImGui) is quicker for tools, but leaves layout, animation and
  gamepad focus to be solved per screen. Markup (UXML, XAML) allows a visual editor, at the cost of a second
  language.
- **Not done:** No editor and no reloading of a screen while it runs, beyond what .NET Hot Reload offers.

### Layout by flow
- **What:** An element places its children in a row, column, grid, wrapping row or stack. Each length is
  fixed, fits its content, takes a share of what is left, or is a percentage. One pass sizes widths from the
  leaves up and hands them out from the root down; a second does the same for heights, so text wraps at its
  final width. Each step visits an element once.
- **Why:** Nothing is positioned by hand, so longer names, larger text and other languages move their neighbours
  instead of running over them.
- **Precedent:** Flexbox (UI Toolkit uses it through Yoga), Unreal's box slots, Godot's containers, Figma's auto
  layout, and Nic Barker's Clay for the order of the passes.
- **Difference:** Simpler than flexbox: no shrinking in proportion, and no margins (gaps and
  padding cover them). A limit on a growing child isn't handed back to its siblings.

### Anchors and a reference resolution
- **What:** Lengths are in units of a 1920 by 1080 screen, scaled by whichever side is tighter. In a stack a child
  holds to one point of its parent, so the HUD's parts stay at their edges.
- **Why:** The same layout fills 4:3 and 21:9: a wider screen gets more room, not bigger controls.
- **Precedent:** Unity's Canvas Scaler ("Scale With Screen Size") and anchors, and Unreal's DPI curve and anchors.
- **Difference:** Where a layout has to change rather than stretch, it is a binding: on a narrow screen, or at
  a large size, the compass and the target's frame move below the hero and the map because the top has no room
  for all.

### Sizes the player sets
- **What:** Interface size (80 to 135%), text size alone (90 to 150%) and a margin at the screen's edges, each
  applied at once.
- **Why:** Text that is readable on a desk isn't across a room, and some televisions crop the picture.
- **Precedent:** Xbox Accessibility Guideline 101 (text display) and Unreal's Safe Zone.
- **Limit:** The hardest combination, both at their largest in a 1024 by 768 window, keeps every control and value
  readable, but the quest tracker then covers part of the scene.

## Looks

### Themes by purpose
- **What:** A theme names styles by use (`Panel`, `Button`, `Slot`, `Caption`). Elements pick one with a
  function of the theme. Six ship: Chronicle (ink on torn paper, the default), Ember (frosted glass),
  Ironbound (soot and iron), Astral (smoke and scrollwork), Signal (cut corners and bars in segments), and
  High contrast, with black panels, white lines and no glass.
- **Why:** No screen holds a colour, so a theme can change everything while it is open, including shape and font.
- **Detail:** Chronicle's panels are pale and its text dark, which nothing over the scene could use. So a
  theme has separate inks for panels and for the scene, and item colours come in a deeper set for pale panels.
- **Precedent:** Godot's Theme, Unity's theme style sheets, Unreal CommonUI's style assets.
- **Difference:** Styles are C# records and `with` expressions rather than sheets with selectors, so an element's
  look is always where the element is.

### States that blend
- **What:** A style lists only what focus, press, selection and disabling change. Each state fades in and out over
  70 to 160 ms, slower out than in.
- **Precedent:** USS pseudo-classes with transitions in UI Toolkit.

## Data

### Bindings that poll
- **What:** `Bind` pairs a function that reads a value with one that applies it. All are read once a frame,
  and only a changed value is applied.
- **Why:** The game's data needs no events or base classes and never refers to the UI. Reading a value costs
  far less than drawing it: 2,000 bindings take a few hundredths of a millisecond.
- **Precedent:** UI Toolkit's runtime data binding polls unless told otherwise, as did UMG's property bindings.
- **Standard alternative:** Events (MVVM, UMG's viewmodels) cost nothing while nothing changes, and suit data
  that is expensive to read.

### Numbers without garbage
- **What:** Labels hold their own characters and format numbers into them. Changing digits have equal widths, so
  a counting number doesn't shake and doesn't need a new layout.
- **Precedent:** TextMesh Pro's `SetText` with numeric arguments, and tabular figures in typography.

### Widgets that draw themselves
- **What:** The minimap and the compass bar are one element each that draws every mark in `OnPaint`, instead
  of an element per mark. The map is one picture of the ground; the shader turns and shifts it, and the marks
  are drawn over it upright. Far places wait at the rim.
- **The picture:** Any with north up that covers a known square will do, such as a painting. The study makes
  two when it loads: the level seen from above, and the same as an ink drawing, for the paper theme. The map
  screen uses the same pair, larger.
- **The drawing:** Ink where the colour of the ground changes, over a thin wash of that colour on paper. The
  level has hills, a river, roads, a wood and a hamlet outside the arena, so there is something to draw. They
  are scenery: nobody can walk there.
- **Why:** Every mark moves whenever the player does, so there is nothing to keep between frames, and layout
  has no part in it. They are drawn again only when someone moved or the camera turned.
- **Precedent:** Custom painting: Slate's `OnPaint`, UI Toolkit's `generateVisualContent`, Godot's `_draw`.
- **Standard alternative:** A camera that renders the map every frame, which shows changes in the level but
  costs a scene. This picture would go stale if the ground changed.

### Things that follow the world
- **What:** Nameplates and damage numbers are ordinary elements moved by `Translate`, which changes only the
  drawing. Nameplates move by whole pixels. Damage numbers come from a fixed pool.
- **Precedent:** UI Toolkit's `DynamicTransform` hint, and widget pools in Unreal.
- **Not done:** Nameplates don't avoid each other, or hide behind walls.

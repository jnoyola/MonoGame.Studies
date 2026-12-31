# Study 4: User Interface

[All studies](../README.md)

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 4.1** | [study-4.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-4.1) | - |
| **Stage 4.2** | [study-4.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-4.2) | [study-4.1>4.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-4.1...study-4.2) |
| **Stage 4.3** | [study-4.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-4.3) | [study-4.2>4.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-4.2...study-4.3) |
| **Stage 4.4** | [study-4.4](https://github.com/jnoyola/MonoGame.Studies/tree/study-4.4) | [study-4.3>4.4](https://github.com/jnoyola/MonoGame.Studies/compare/study-4.3...study-4.4) |

The sections below describe the finished study. The materials, minimap, compass, equipment, map and chest were
added after the stages were built, so they are only in study-4.4, which `main` matches.

Each stage adds one part of a game's interface: how it is drawn, how it is laid out, how the player gets
around in it, and what it costs. It is written from scratch in C# and one shader, and screens are plain C#
too. A small fight plays itself behind it, so there is always something to show. The character, its
animations and the animation runtime come from Study 1, and the input actions from Study 3.

| Key | |
| --- | --- |
| WASD, ← and → | Run, turn the camera |
| 1–5, Tab | Use an ability, change target |
| F | Held, opens the chest when beside it; pressed again, takes all that is in it |
| I, O, M, Esc | Inventory, equipment, map (the same key again closes it), pause menu |
| C, F, V, X | In the inventory: split a stack, equip, compare, drop. In the equipment, V compares and X takes off |
| +, −, X | On the map: zoom, clear the waypoint. Or the wheel, and drag to move it |
| Arrows or WASD, Space or Enter, Tab or Esc, Q and E | In menus: move, choose, back and turn the page; or a mouse, or a gamepad |
| G, T | Gallery of shapes and text, next theme |
| R | Performance test, no part of the game: a crowd of 100 to 1000 unit frames, then none |
| N | What the crowd does: *moves*, *changes* (health only) or is *still*. Each needs different work redone |

## Building a screen

A screen is a tree of elements, nested in object initializers. This is a whole one:

```csharp
public sealed class CampScreen : Screen
{
    public CampScreen(Hero hero) => Children.Add(new Column
    {
        Anchor = Anchors.Center, Width = 480f, Padding = 32f, Gap = 14f, Look = t => t.Panel,
        Children =
        {
            new Label("Campfire", t => t.Title),
            new Row
            {
                Gap = 10f,
                Children =
                {
                    new Icon("coins", 24f) { Color = t => t.Accent },
                    new Label("Gold") { Width = Size.Grow() },
                    new Label("", t => t.Strong).Bind(() => hero.Gold, (label, gold) => label.Set(gold, "N0")),
                },
            },
            new Bar { Height = 24f }.Bind(() => hero.HealthPart, (bar, part) => bar.Value = part),
            new Button("Rest", hero.Rest, "healing"),
            new Button("Leave", Close),
        },
    });
}

ui.Screens.Open(new CampScreen(hero));
```

That is all it takes to work with a mouse, keys and a gamepad, at any resolution, text size and theme.

- **Place** children with a `Row`, `Column`, grid, wrapping row or stack, and a `Gap`, `Padding` and `Align`.
  A stack holds each child to an `Anchor`. Lengths are in units of a 1920 by 1080 screen: a number,
  `Size.Fit`, `Size.Grow()` or `Size.Percent(0.5f)`.
- **Style** by naming a part of the theme (`Look = t => t.Panel`), changed on the spot if needed
  (`t => t.Panel with { Radius = 4f }`). Hover, press and selection are part of the style and blend by themselves.
- **Theme** with one palette in `UI/Themes.cs`. A `Finish` makes a box of a material: `new Finish("scratched",
  0.4f) { Ragged = 6f, Burn = 0.4f, Bevel = 0.7f }` is worn at the edge, darker towards it, and lit on its
  border. An `Ornament` puts an icon in its corners.
- **Bind** a value from the game to an element. It is read every frame and applied only when it changed, so
  the game raises no events and never mentions the UI.
- **Animate** with `element.Play(Motion.Pop)`, or a motion of your own. Motions change only the drawing.
- **Extend** by deriving from `Element`: `MeasureContent` for its size, `OnPaint` to draw, `Step` to animate and
  `OnNavigate`, `OnPointerDrag` or `OnClicked` to react. Setting a property marks what has to be done again; a
  field of your own does too, through `Repaint(ref field, value)`.
- **Move** things that follow the world with `Translate`, by `ui.WholePixels(...)`, and they are redrawn by copying.

The game drives it with three calls a frame, `Resize`, `Update` and `Draw`, and fills in one `UiInput` struct.
Fonts and icons are listed in `Assets/Fonts/ui.uiatlas`; an SVG dropped into `Assets/Icons` becomes an icon by
its file's name (save `ui.uiatlas` again, or the build doesn't notice a new file), and a tileable 512 by 512
PNG in `Assets/Materials` a material (eight fit).

## Stage 4.1: Shapes and Text

<p align="center">
<img src="../Docs/Images/study-4.1.png" width="600" />
</p>

We start with what everything else is drawn from. One shader draws rounded boxes, borders, soft shadows, text,
icons, cooldown sweeps and frosted glass, computing each shape from its distance, so nothing is an image made
for one size. Grit comes from tiling greyscale scans, which the same shader lays over any shape and uses to
wear its edges. All of it goes in order into a single draw call. Text and icons come from one texture of
distance fields, which the content pipeline builds from the font and SVG files.

This study includes the following:
1. An instanced quad batch: every kind of shape in one draw call, in order, with clipping
2. Boxes with a radius per corner, gradients, borders, shadows, glows and sweeps
3. A content pipeline that turns TrueType fonts and SVG icons into one atlas of signed distance fields, with kerning
4. Text that stays sharp at any size, with outlines, shadows, letter spacing and digits of equal width
5. Materials: grain, torn and brushed edges, scorching, bevels, cut and scooped corners, and mirrored corner ornaments
6. Frosted glass from a dual-filter blur of the scene, and antialiasing on the scene under the UI

## Stage 4.2: Layout and Widgets

<p align="center">
<img src="../Docs/Images/study-4.2.png" width="600" />
</p>

Next the shapes become an interface. Elements form a tree that lays itself out, in units that scale to the
screen, with the HUD held to its edges and nameplates and damage numbers following the world. Colours, fonts
and boxes come from a theme by name, so six looks, from torn paper to frosted glass and iron plate, swap while
everything is running.

<p align="center">
<img src="../Docs/Images/study-4.themes.png" width="800" />
</p>

This study includes the following:
1. An element tree in plain C#, with rows, columns, grids, wrapping rows and anchored stacks, sized to fit, fixed, by share or by percent
2. Scaling from a reference resolution, for any aspect ratio, with the player's own interface and text sizes and safe margins
3. Themes that name every style by its use, with hover, press, selected and disabled states that blend
4. Bindings that read the game each frame and act only on a change, without garbage
5. A HUD: unit frames with bars that trail what was lost, auras, a quest tracker, abilities with cooldowns that answer when used or refused, loot notices
6. Nameplates, pooled damage numbers and a prompt for what is in reach, that follow the world
7. A minimap that turns with the view, and a compass bar, each a widget that draws itself

## Stage 4.3: Screens and Input

<p align="center">
<img src="../Docs/Images/study-4.3.png" width="600" />
</p>

Then the player gets to use it. Menus open over each other on a stack, and only the front one listens. There is
one highlight, which a mouse, keys or a gamepad all move, and the on-screen prompts follow the device in hand.
Screens slide and fade in without holding up the player, and the settings act as they are changed.

<p align="center">
<img src="../Docs/Images/study-4.map.png" width="600" />
</p>

<p align="center">
<img src="../Docs/Images/study-4.loot.png" width="600" />
</p>

This study includes the following:
1. A stack of screens that takes over input, pauses the game and restores the highlight on the way back
2. One focus for every device, moved to the nearest control in the direction pressed, with no wiring per screen
3. Motions on opacity, place and scale, staggered lists, and a setting for reduced motion
4. Buttons, sliders, toggles, choices, tabs and scrolling lists that keep the highlight in view
5. An inventory rearranged by dragging or by gamepad, where stacks split and merge the same way
6. An equipment screen laid out round the hero, armour on one side, weapons and jewellery on the other, with a figure to turn and to drop gear on, that shows what every change would do, and puts any two things side by side
7. A chest to loot, thing by thing or all at once, each compared with what is worn
8. A map of the country around, drawn in ink from the level itself, to pan and zoom, with named places, a legend that hides what isn't wanted, and a waypoint shared with the minimap and compass
9. A pause menu and a settings screen
10. Dialogs that darken the screen before them, and shortcuts shown on the buttons they press

## Stage 4.4: Performance

<p align="center">
<img src="../Docs/Images/study-4.4.png" width="600" />
</p>

Finally the interface meets a crowd: up to 1000 unit frames, about 9,000 elements and 23,000 quads. Two techniques
from the big engines keep unchanged work from being done again: elements that didn't change are copied from
the last frame, and a change lays out only the part of the tree it can reach. On an Apple M2 at 1080p, the UI's
CPU time for the 1000 frames falls from 1.3 to 0.4–0.5 ms while they move and change, and from 0.95 to 0.2 ms when
they are still. The HUD alone takes about 0.03 ms.

This study includes the following:
1. A testbed of 100 to 1000 bound unit frames that move, change or rest, with counts and timings on the HUD
2. Retained drawing: unchanged parts of the tree copied from the last frame, and nothing rebuilt when nothing changed
3. Partial layout, from the nearest element whose size its content can't affect
4. No garbage in settled frames

Both techniques are always on, as in those engines, and change nothing that can be seen. To compare, start the
game with `--no-reuse`, which does all the work again every frame.

The design decisions, with their precedents and measurements:
[shapes and text](DESIGN_shapes_and_text.md), [layout and widgets](DESIGN_layout_and_widgets.md),
[screens and input](DESIGN_screens_and_input.md), [performance](DESIGN_performance.md).

## Credits

- Fonts: [Barlow](https://github.com/jpt/barlow), Marcellus, Chakra Petch, Crimson Text, IM Fell English and
  Pirata One, under the SIL Open Font License (`Assets/Fonts`).
- Icons: [game-icons.net](https://game-icons.net) by Lorc, Delapouite, Sbed and Skoll, under CC BY 3.0
  (`Assets/Icons/LICENSE.txt`).
- Materials: [ambientCG](https://ambientcg.com), under CC0 (`Assets/Materials/LICENSE.txt`).

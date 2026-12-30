# Design: Screens and Input (Stage 4.3)

The techniques behind stage 4.3, why each one is there, and the shipping-engine precedent each follows.
Where our implementation differs from the standard one, the entry says so.

## Screens

### A stack of screens
- **What:** Opening a screen puts it in front of the one before. Only the front one gets input. Closing it
  shows the one behind, with the highlight where the player left it. The game pauses and hides its HUD while
  the stack isn't empty.
- **Why:** Back always means the same thing, and a dialog can open from anywhere without knowing what is under it.
- **Precedent:** Unreal CommonUI's activatable widget stacks, as used in Lyra.
- **Detail:** One scrim belongs to the stack, not to each screen, so moving between screens doesn't flash the
  game behind.

### Dialogs over screens
- **What:** A question (splitting a stack, dropping something precious) is a screen marked `IsDialog`: the one
  before it stays in sight, darkened, and gets no input.
- **Why:** The player can still see what the question is about.
- **Precedent:** CommonUI's modal layer, over its menu layer.

### Shortcuts on the buttons they press
- **What:** An element can have a `Shortcut`. The input presses it from anywhere in the front screen, and the
  button shows the key or gamepad button. Two controls may share a key if no screen has both.
- **Why:** On a gamepad, going to a button for each thing dropped would be slow. Drawing, enabling and
  pressing stay in one place.
- **Feedback:** A button pressed by its key flashes as if clicked. The key acts at once, so the flash goes on
  for a moment after. A screen it closes stays 0.05 s before it fades, in the picture only: the game or the
  screen behind already has the input. Close and Take do this too, though it is the screen that answers to Tab
  and the highlight to Space (`StandsFor`).
- **Precedent:** CommonUI's bound action buttons.

### Pages of a book
- **What:** Equipment, inventory and map are screens on one base, `BookScreen`, which gives them their tabs.
  Turning a page replaces the front screen instead of opening another over it. A page's key opens it, turns to
  it from another page, and closes it.
- **Why:** Back leaves the book at once, however many pages were turned.
- **Precedent:** The tabbed menus of The Witcher 3 and Assassin's Creed.

### Separate actions for menus
- **What:** The game's input actions turn off and the menu's turn on when the first screen opens. The game
  fills a `UiInput` struct from them, so the UI knows no keys or buttons.
- **Why:** The press that closes a menu never also attacks, and rebinding needs nothing from the UI.
- **Precedent:** Study 3's action maps, after Unity's Input System and Unreal's Enhanced Input contexts.

## Focus

### One highlight for every device
- **What:** The pointer focuses what it is over. Keys and gamepads move the same focus. Whichever was used
  last is in charge, and the prompts show its buttons.
- **Why:** A separate hover and focus put two highlights on screen when the player switches device.
- **Precedent:** CommonUI's input methods, and most console games that also ship on PC.

### Directions found from the layout
- **What:** A direction moves to the nearest control that way, counting distance out of line 2.5 times as much as
  distance along it. A held direction repeats after 0.38 s, every 0.085 s. Lists scroll to keep the focus in view.
- **Why:** Screens don't list neighbours, so a control added in the middle of one just works.
- **Precedent:** Unity's automatic navigation, Godot's focus neighbours, Slate's directional navigation.
- **Exceptions:** A control can answer a direction itself in `OnNavigate`, as the slots round the hero do.
- **Wrapping:** A list marked `Wraps`, as the pause menu is, goes round: up from Resume is Quit. A held
  direction stops at the end, and only a new press goes round. Other screens stop at their ends, where more
  controls or a scroll may be expected.

### The same inventory by mouse and gamepad
- **What:** A thing is dragged by mouse, or chosen and then put down with the same button that picked it up.
  Both end in one call. A mouse click only selects: the details then hold still while the pointer crosses
  other places to reach the buttons. Put on more of the same, a stack merges.
- **The same:** Two things are the same if their definitions have the same ID, whatever they are called. The
  definition (`ItemLibrary`) holds what never changes; an `Item` holds only its definition and how many.
  Precedent: Lyra's
  [item definitions and instances](https://dev.epicgames.com/documentation/en-us/unreal-engine/lyra-inventory-and-equipment-in-unreal-engine).
- **Splitting:** Goes the same way: drag from the Split button, or press it, and put the part somewhere. Only
  then does a dialog ask how many, so it can show both stacks as they would be. Over something else the part
  stays in hand; Back puts it down.
- **Why:** Dragging has no equivalent on a gamepad, and a virtual cursor is slower than a grid.

### Slots round the hero
- **What:** The equipment is a paper doll: the hero in the middle, between two columns of slots. Armour is on
  the left, from the head down to the feet. On the right are the main hand and the off hand, then after a gap
  the neck and two rings. Dragging the figure turns it. Dropping something anywhere on the figure puts it in
  the slot it fits, and dragging a slot's gear off the figure takes it off.
- **Why:** One column in the order of the body is read in one pass, and each piece is about level with where
  it is worn. Weapons are what changes most, so they are high up and next to the list of what could replace
  them. An empty slot is seen at once. The whole figure is easier to hit than a slot.
- **Precedent:** Final Fantasy XIV has armour on the left, accessories on the right, and the weapon apart from
  both at the top. Diablo IV has the same two columns, with tall weapon slots of their own below them. Path of
  Exile 2 puts tall weapon slots high on both sides. Baldur's Gate also takes a thing dropped on the portrait.
- **Tried first:** Armour on both sides had to be hunted for. Weapons under the armour looked as if they
  belonged to the feet. Lines from each slot to its part of the body added clutter, with both rings pointing
  at one hand, and said little that the order and names of the slots don't.
- **The figure:** The hero again, as posed in the game, drawn to a texture while the page is open. It is drawn
  at about twice its size on a 1080p screen, because resolving a multisampled texture every frame stalled on
  macOS.
- **Keys and gamepad:** Slots name their own neighbours. The general rule (see "Directions found from the
  layout") sent Right from the helmet to a tab, which was closer than the slot across the figure.
- **Two rings:** A ring fits either hand. In the inventory it goes on the free one, or else replaces the
  first; on this page, in the slot that is chosen or that it is dropped on.
- **At large sizes:** The slots shrink to fit the height, and leave out their names when there is no room. The
  figure gets narrower, and the text beside it scrolls.
- **Limit:** Only a pointer can turn the figure. Every weapon leaves the off hand free, even a bow or a staff.

### Equipment that shows the difference first
- **What:** Choosing a slot lists what fits it, each with its gains and losses. Highlighting one shows the
  hero's totals as they would be, and pressing it swaps. In the inventory, details compare with what is worn.
  On both pages, Compare puts the two side by side.
- **Why:** The question is always "is this better?", so the answer shouldn't need a swap to find out.
- **Precedent:** World of Warcraft's compare tooltips, and the previewed totals in Diablo and Destiny.
- **Where Compare is:** On the highlighted row of the equipment's list, not beside the list. Highlighting a
  row previews it, so on the way to a button elsewhere the pointer would lose the row or pick another. Keys
  and gamepads press it by its shortcut.
- **Chevrons:** A change is a chevron up or down and by how much, green or red. The direction is easier to see
  than a small minus, and still reads without the colour. No chevron stands for a whole item: most gain one
  thing and lose another.
- **Limit:** Gear changes the numbers here, not the hero's model or the fight.

### Looting a chest
- **What:** Beside the chest, a prompt over it names the button. Holding that for a second opens a list of
  what is inside, with the details of the highlighted thing and how it compares with what is worn. Pressing
  one takes it; Take all empties the chest and closes it. What is left stays there for later.
- **Why:** Most of the time the player wants everything, so on a keyboard the same key opens the chest and
  takes all: F held, then F. The list is for a look first, or a full bag.
- **Precedent:** The loot windows of The Witcher 3 and Skyrim, which list what is inside and have a button for
  all of it.
- **Holding:** The key in the prompt fills clockwise, and winds back if let go early. A stray press in a fight
  doesn't open a menu, and a key still held when the list opens takes nothing until it is pressed again. Once
  the lid is up, 0.15 s is enough.
- **Buttons:** Close, Take and Take all each show their key, so keys and gamepads never have to leave the list
  for them.
- **The prompt:** It follows the chest on screen. When the chest is in reach but out of view, it waits at the edge.
- **After a take:** The highlight goes to what moved up, by keys and gamepad and under a pointer at rest, so
  the next press takes the next thing.
- **In the world:** The lid stays up, the gold is gone, and the chest leaves the maps and the compass once it
  is empty. It can still be opened, and says so in the prompt and inside, so the player needn't wonder whether
  they missed something.
- **Limit:** One chest, which doesn't fill again until the game restarts.

### Marks on a map
- **What:** The map is one element that draws a part of a picture, and its marks are elements over it that
  only move. A pointer pans, zooms and sets a waypoint anywhere. Keys and gamepads go from mark to mark, and
  the view follows.
- **Why:** Marks are controls like any other, so the highlight, the prompts and pressing work without anything
  of their own.
- **Names:** The names of places show while there is room. One that would lie on another waits until the view
  is closer or its mark is highlighted.
- **Difference:** Many console games give the map a cursor to push about. Ours can set a waypoint only on a
  mark by gamepad.

### The harmless answer first
- **What:** A question that loses something opens with the highlight on "Stay" or "Keep it". Only epic and
  legendary things ask before they are dropped.

## Motion

### Motions change only the drawing
- **What:** A motion runs opacity, place and scale along a curve. The layout never sees it. Screens accept input
  while they are still moving.
- **Why:** An animated layout costs a new one each frame, and a menu that waits for its entrance feels slow
  the tenth time.
- **Precedent:** UMG's render transforms and UI Toolkit's transitions on `translate` and `scale`.
- **Durations:** 0.14 to 0.36 s, starting fast and settling. Leaving is quicker than arriving.

### Reduced motion
- **What:** Things fade in place instead of sliding or popping, and damage numbers barely rise.
- **Precedent:** The reduced motion settings of iOS, Windows and the web (`prefers-reduced-motion`).
- **Limit:** The study's camera still swings round when the inventory opens.

## Not done

- Settings last until the game closes; Study 3 shows saving them. The audio sliders control nothing, as the
  study has no sound.
- No rebinding screen (Study 3 has one), text entry, tooltips or context menus.
- No screen reader support.

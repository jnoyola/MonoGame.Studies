# Input Settings: design decisions

A pause menu where the player rebinds every action on keyboard and gamepad and sets how the controls feel, saved between runs. Each decision below says what was chosen, why, and where the precedent comes from.

**The menu is its own action map.** Opening the menu turns the Gameplay and Study maps off and the Menu map on, so the same keys navigate the menu that move the character in play. This follows Unity's action maps and Unreal's mapping contexts.

**A press never acts twice across a switch.** A map turned off drops its pending presses. A map turned on makes each of its button actions wait for its control to be released first, so the Escape or Start press that closed the menu doesn't also act in the game. Unity's Input System does the same when an action is enabled while its control is held.

**Menu navigation repeats while held.** Holding a direction moves once, then repeats after a delay at a steady rate, as Unity UI's input module does (a 0.5 s delay and 0.1 s rate by default). The stick navigates only past half its throw, so it steps cleanly.

**Rebinding listens for the next control, and swaps on conflict.**
- Choosing an action waits for the next key, mouse button, gamepad button or trigger and binds it. Each part of a composite (forward, back, left, right) is bound on its own.
- If the control is already bound to another action in the same map, the two bindings swap, so no control does two things and no action is ever left unbound.
- This is Unity's interactive rebinding with conflict handling, and the rebind screens of Destiny and Apex Legends.

**Saved as JSON by action name.** Bindings are written to the player's local app data and read at start. They are keyed by action name, so adding an action later keeps a player's file valid; its default bindings are filled in. Unity's Input System saves binding overrides as JSON the same way (`SaveBindingOverridesAsJson`).

**The options players expect.**
- Invert look up/down, and swap sticks (southpaw).
- Mouse look speed (degrees per pixel) and stick look speed (degrees per second, pitch at two thirds of yaw).
- Sprint held, toggled, or by device (held on keyboard, toggled on gamepad).
- Reset to defaults.
- These are the remapping and input options of the Xbox Accessibility Guidelines (XAG 107 and 108). A toggled sprint ends when the player stops, as most games do, so it never surprises on the next move.

**Prompts follow the bindings.** The on-screen prompts show each action's current binding on the device in use, and rebuild their text only when a binding, the device or the sprint mode changes.

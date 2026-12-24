# Camera: design decisions

The follow camera's behaviour beyond following: it holds still through jumps, turns gently to follow, leads the run, and fades the character out when walls push it close. Each decision below says what was chosen, why, and where the precedent comes from.

**The camera holds its height through a jump.**
- In the air the pivot stays at the take-off height unless the character rises well above it (1.4 m) or falls below it. A jump doesn't bob the camera, and a fall is followed.
- In the air the height is smoothed a little more (0.2 s) than on the ground.
- Sources: John Nesky, "50 Game Camera Mistakes" (GDC 2014), on not following jumps; Super Mario 64 and Super Mario Odyssey hold the camera through a jump.
- Toggle 4 turns the hold off.

**Auto-follow behind a character moving sideways.**
- After the player hasn't touched look for 1 s, the camera turns toward behind a character moving sideways.
- It turns at 2.5 times the rate the character circles the camera, so the swing is obvious within a stride. It is proportional to the sideways speed, so it eases off as the camera comes round, and any look input stops it at once.
- Sources: Cinemachine's recentering; Breath of the Wild's follow behaviour; Nesky on never fighting the player.
- Toggle 5 turns it off.

**Look-ahead.** The pivot leads horizontal velocity by 0.12 s (up to 0.8 m, smoothed over 0.45 s), so more of the frame is ahead of a running character. The pivot's offset from the character is collided before the arm, so a pivot leading the character along a wall can't put the view inside it. Sources: Cinemachine's Framing Transposer lookahead; Itay Keren, "Scroll Back: The Theory and Practice of Cameras in Side-Scrollers" (GDC 2015). Toggle 6 turns it off.

**The character fades when the camera gets close.**
- When the arm closes in against a wall, the character is dithered out with a 4×4 ordered-dither pattern. It starts at 1.3 m and is fully hidden at 0.7 m, so the camera never shows the inside of the head.
- Dithering avoids sorting transparent skinned meshes and keeps the depth buffer valid.
- Source: Unreal's dithered opacity mask (`DitherTemporalAA`), used for camera-near fades in many UE titles; Unity URP's dither fade.
- A camera setting, off by default (`FadeTargetWhenClose`); the study turns it on because the test course has walls and a tunnel. What decides it is whether the camera can be pushed into the character, not the camera style: open levels, or a camera that rises over obstacles, never need it; tight interiors with a close or over-the-shoulder camera do.
- Two shader techniques: the opaque one, used whenever the character isn't fading, has no dither test, and the dithered one is used only while it fades. A shader that can discard pixels stops some GPUs from rejecting hidden pixels before shading them, so the cost is paid only during a fade.

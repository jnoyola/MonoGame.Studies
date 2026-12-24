# Character Controller: design decisions

A third-person character that feels good to move, on keyboard and mouse or a gamepad: input read as actions, a kinematic capsule that walks slopes, stairs and ledges, jumps that feel fair, a follow camera that stops at walls, and an animated character drawn at the speed it moves. Each decision below says what was chosen, why, and where the precedent comes from. Pieces without a shipping precedent are marked **experimental**, with the standard alternative named.

## Input

**Actions, not keys.** Gameplay reads named actions (Move, Look, Jump, Sprint…), never devices. Bindings map controls to actions, and several bindings can drive one action (keyboard and gamepad together). This is the model of Unity's Input System (actions, bindings, composites) and Unreal's Enhanced Input (input actions, mapping contexts). It's what makes rebinding, device switching and prompts possible without touching gameplay code.

**Action maps.** Actions belong to maps that can be turned on and off as a whole: here Gameplay and Study (the study's own toggles). This follows Unity's action maps and Unreal's mapping contexts.

**Composite bindings.** WASD is one 2D binding made of four parts, not four actions, as in Unity's 2D Vector composite. Opposite keys cancel out, and the result is clamped to length 1, so diagonals aren't faster.

**When bindings disagree, the strongest value wins, and mouse deltas add up.** A stick at rest must not mask held keys, so each action takes its strongest binding (Unity's "disambiguation" by magnitude). Mouse movement is a delta, not a level, so every mouse binding adds into Look.

**Dead zones are radial with remapping, plus a response curve.**
- A stick's inner dead zone is applied to the vector's length, not per axis. Per-axis dead zones snap diagonals onto the axes.
- What's left is remapped from 0 to 1, so the smallest movement past the dead zone is still a small value rather than a jump.
- An outer dead zone reaches full value before the physical edge, because worn sticks don't reach 1.
- Look gets a squared response curve (fine aim near the centre, fast turns at the edge); Move stays linear.
- Sources: Josh Sutphin, "Doing Thumbstick Dead Zones Right" (2013); Unreal's `FInputDeadZone` (radial) and `FInputResponseCurve`; Unity's StickDeadzone processor.
- MonoGame's own dead zone is turned off (`GamePadDeadZone.None`) so these are the only ones applied.

**Presses aren't lost between fixed steps.** Input is read once per rendered frame, but the simulation steps at 120 Hz. A press is counted and kept until a step consumes it, so a tap shorter than one frame still jumps, and a slow frame never drops one. This is Quake and Source's usercmd model, where the client samples input and the simulation consumes commands, and the reason Unity's Input System recommends "process in fixed update" with buffered events.

**The active device follows the last real use.**
- Prompts show the device the player last touched, as the Xbox and PlayStation guidelines require.
- Moving the mouse a few pixels or the stick past a threshold switches the device; noise doesn't.
- Sprint is held on a keyboard and toggled on a gamepad, where holding a stick click is tiring. This is the default in many shooters (Apex Legends, Call of Duty) and is recommended by the Xbox Accessibility Guidelines (XAG 107: input).

**Mouse look reads the cursor's change in position and recentres it.** MonoGame has no raw mouse input, so the delta is the position change since the last frame, and the cursor is then set back to the window centre with `Mouse.SetPosition`. This is the standard approach where raw input isn't available (SDL's warp-mouse relative mode). The first frame after capture is ignored, because its delta measures where the cursor happened to be.
- The cursor is recentred only once it strays 32 pixels from the centre, not every frame. MonoGame's SDL backend reports the position from motion events that arrive after the warp, and these can be a pixel off. Recentring every frame banked each stray pixel as look, and the camera crept by about 0.7° a second with the mouse untouched. Measuring from the last reading cancels a pixel that reads off and back.
- The standard alternative is raw mouse input, as Unreal, Unity's Input System and SDL's relative mouse mode use. It also skips the desktop's pointer acceleration. MonoGame 3.8.6 doesn't expose it.

## Character controller

**A kinematic capsule, not a physics body.** The character is moved by code that sweeps a capsule through the world and slides it along what it hits. It is never pushed by a solver. Kinematic controllers give exact, repeatable control over speeds, slopes and steps, and that is what character feel needs. Unreal's CharacterMovementComponent, Unity's CharacterController and Godot's CharacterBody3D all work this way.

**Collide and slide, with creases.**
- Each step moves as far as the sweep allows, removes the part of the move that goes into the surface, and continues with the rest, up to four times.
- If a slide along the second plane would push back into the first, the move follows the line where the two planes meet instead. This stops jitter in inside corners.
- This is Quake's `PM_SlideMove` (clip velocity, two-plane crease) and Unreal's `SlideAlongSurface` and `TwoWallAdjust`.
- Walking on a floor keeps the velocity. Any other blocking surface removes the velocity going into it, so speed-driven animation and the camera see the run actually happening. In a crease the velocity is clipped to the crease too, as Quake does, so a character wedged in a corner stops instead of running on the spot.

**Walls are walls while walking.** On the ground, a surface too steep to stand on is treated as vertical, so the character slides along it but never climbs it. Unreal does the same in `PhysWalking` (walls flattened against "can't walk on").

**Floors are judged by angle, using the face normal and the contact normal together.** A surface is a floor if its slope is within 46° (Unreal's `WalkableFloorAngle`, default 44.77°). A capsule touching an edge gets a rounded contact normal, which may be a floor when the face isn't, or the other way round. So the face normal decides, and edge contacts also need a mostly upward contact normal. This follows Unreal's `IsWalkable` on the impact normal plus its `FFindFloorResult` line trace for the real surface.

**Step up: up, across, down.**
- An edge low enough (0.4 m) is climbed in three moves. The character moves up by the step height, then across, then back down onto the step.
- The step is rejected if it lands on something that isn't a floor.
- The move across has a minimum length. Otherwise a move cut short by the step's own edge would never get on top of it at low speed.
- Sources: Unreal's `StepUp`, Quake's `PM_StepSlideMove`, and Philippe St-Amand's Kinematic Character Controller for Unity, whose minimum step distance is the same idea.

**Ground snap and settling.**
- While walking, the character is swept down by up to 0.45 m each step to stay on the ground going down slopes and stairs, instead of launching off every edge. This follows Unreal's `MaxStepHeight` floor check and Unity's `snapToGround`.
- After landing on an edge with only the capsule's rim touching, a ray from the centre lifts the feet onto the floor underneath when it's within reach, so the character doesn't stand half-sunk into a platform edge.

**No climbing steep slopes by jumping into them.** Sliding along a steep surface in the air may rise no more than the move intended. Otherwise a jump into a steep slope rides up it and onto the top. This is Unreal's `HandleSlopeBoosting`.

**Penetration recovery.** At the start of each step the capsule is pushed out of anything it overlaps, along the shortest way out. This is Unreal's `ResolvePenetration` and the "depenetration" step every kinematic controller has.

**Collision world: a triangle soup in a flat grid.**
- Level geometry is triangles bucketed into a 2D grid over the ground plane, packed into one array (a compressed-sparse-row layout).
- A query stamps the triangles it has visited, so one that spans several cells is tested once.
- It is the simplest structure that keeps queries O(nearby) on a mostly flat course. Bounding-volume hierarchies are the general standard (Bullet, PhysX, Jolt), and a real game would use one.

**Capsule sweeps by conservative advancement.**
- A capsule moving in a straight line can safely advance by (distance − skin) / closing speed and test again. The distance between two convex shapes changes as a convex function of the translation, so the step can't skip past a contact.
- A hit chooses the most upward face among ties, so a capsule landing on a box edge sees the top face, not the side.
- Triangles are one-sided: contact from behind a face's plane doesn't count. Otherwise a capsule standing on a ledge, its centre just short of the edge, touches the side face below and is stopped from walking off. PhysX culls mesh back faces in sweeps the same way unless `eMESH_BOTH_SIDES` is set.
- Sources: Mirtich, "Conservative advancement"; Ericson, *Real-Time Collision Detection* (closest points between segment and triangle, chapter 5); Bullet's `btContinuousConvexCollision`.

## Movement feel

**Speed: acceleration, braking and friction that turns the velocity.**
- On the ground the velocity accelerates toward the stick's direction.
- When the player changes direction, friction turns the existing velocity toward the new heading instead of sliding sideways.
- With the stick released, braking stops the character quickly.
- In the air the player keeps 35% control, so a jump can be steered but not reversed.
- This is Unreal's `CalcVelocity` (acceleration, ground friction applied to direction changes, braking deceleration, `AirControl`).

**Walk, run and sprint.** Walk is 2 m/s, run 5.5 m/s and sprint 8 m/s. Analog stick deflection scales speed continuously, and Ctrl is a walk modifier on keyboard. Unreal's third-person template runs at 5 m/s with analog speed scaling the same way.

**Turning.** The body turns toward its movement at up to 720°/s rather than snapping, so quick reversals read as a pivot. This follows Unreal's `bOrientRotationToMovement` with its `RotationRate` (500°/s in Epic's UE5 third-person template).

**Jump defined by height and time.**
- The designer sets the jump's apex height (1.25 m) and the time to reach it (0.38 s). Gravity and jump speed are derived from them.
- Falling uses 1.5× gravity, so the arc is snappy rather than floaty.
- Releasing the button early uses 2.6× gravity, so a tap is a hop and a hold is a full jump (variable jump height).
- Terminal fall speed is capped at 30 m/s.
- Sources: Kyle Pittman, "Math for Game Programmers: Building a Better Jump" (GDC 2016); Super Mario Bros. and most platformers since for the variable height.

**Coyote time and jump buffering.** A jump pressed up to 0.1 s after walking off a ledge still works (coyote time). A jump pressed up to 0.12 s before landing fires on landing (buffering). Both forgive timing the player perceives as correct. Sources: Celeste (Maddy Thorson's "Celeste & Forgiveness"), and Pittman's GDC talk.

**Fixed 120 Hz simulation, interpolated for rendering.**
- Movement steps at a fixed 1/120 s for deterministic results at any frame rate.
- Each frame draws the character between the last two steps by the leftover fraction of a step, so motion is smooth at any refresh rate.
- 120 Hz keeps the input-to-motion delay well under a frame at 60 Hz. Rocket League runs its physics at 120 Hz for this reason.
- Sources: Glenn Fiedler, "Fix Your Timestep!"; Jared Cone, "It IS Rocket Science! The Physics of Rocket League Detailed" (GDC 2018).

**Look is applied per frame, and movement uses the camera's yaw each step.** Camera look is applied at the display's rate, so mouse and stick look are never quantised to simulation steps. Each simulation step reads the camera's current yaw to turn the stick into a world direction, the way Quake and Source send view angles with each usercmd.

## Camera

**A spring arm on a pivot.** The camera sits at the end of an arm (4.2 m) from a pivot at shoulder height (1.5 m). The player's look sets the arm's yaw and pitch, and walls shorten the arm. This is Unreal's `USpringArmComponent` and Cinemachine's 3rd Person Follow.

**The player's own look is never smoothed.** Mouse and stick look turn the camera directly. Smoothing between the hand and the view adds lag the player feels as heaviness. Source: John Nesky, "50 Game Camera Mistakes" (GDC 2014).

**Stick look ramps up at the edge.** After the right stick has been held at its edge for 0.15 s, turn speed ramps up to 1.7× over 0.35 s. Fast 180s are possible without making small aim adjustments twitchy. This follows Apex Legends' look ramp-up and the turn acceleration in Halo and Destiny.

**The pivot follows smoothly, and differently on each axis.**
- Across the ground the pivot follows closely (0.05 s).
- Vertically it's smoother (0.12 s), hiding the pop of stairs and steps.
- Smoothing is critically damped (SmoothDamp), framerate independent. Source: Lowe, "Critically Damped Ease-In/Ease-Out Smoothing", Game Programming Gems 4 (Unity's `SmoothDamp`).
- The height may never trail its goal by more than 0.5 m. Smoothing hides small pops, but on a long fall it lets the character slide down the frame, which reads as floaty. Unreal's spring arm caps its lag the same way (`CameraLagMaxDistance`).

**Wall avoidance.**
- A sphere swept from the character's own pivot along the arm shortens it at once when it hits.
- It lengthens again smoothly (0.35 s), so the camera never pops back out through a wall.
- The probe starts at the unsmoothed pivot because the smoothed one can lag into geometry. This follows Unreal's spring arm, which probes from its unlagged origin.
- The smoothed pivot's own offset from the character is collided first, so a pivot trailing the character along a wall can't put the view inside it. This follows Cinemachine's 3rd Person Follow, which resolves each segment of its rig in turn.

## Character

**The body and what's drawn are kept apart.** The simulated capsule is stepped by the movement system; the animated model is drawn from it, interpolated between steps. Unreal's Character pairs its movement component's state with its skeletal mesh the same way, and Godot's physics interpolation guidance keeps the drawn node separate from the body.

**The run plays at the speed the feet move.**
- The run clip's playback rate is ground speed divided by the clip's own stride speed, kept between 0.55× and 1.7×, so feet don't slide.
- The clip's stride speed is measured at load from the planted foot's velocity. Only frames where the foot is on the ground count.
- The same measurement gives the model's forward direction.
- This follows Unreal's stride and speed warping and Unity's root-speed-matched blend trees. The clip is in place, so the feet are measured instead of root motion.
- Missing clips (walk, sprint, jump, fall, land) would come from a blend space by speed, as in Unreal Lyra's locomotion. The run is slowed almost to a stop in the air as a placeholder.

**No lean into turns.** A procedural roll of the whole skeleton looked wrong on this run, which is a jog clip played faster, and tilting the whole body (feet included) is the weakest form of the effect. Games with a convincing lean get it from animation: authored turn clips and additive lean poses on the spine, blended by turn rate or acceleration (Unreal Lyra, the Advanced Locomotion System; Rockstar's and Naughty Dog's locomotion). That is the way to add it, with run and sprint clips. Drive it from how hard the path curves (the acceleration across the velocity), not how fast the body spins, or a 180° reversal leans fully to one side; and fade it in with speed, so a jog stays upright.

**Experimental: the mesh is lowered on slopes.** On a slope the capsule touches downhill of its centre, so its bottom floats above the ground under the feet by r·(1/cos θ − 1), and the mesh is drawn that much lower. The standard is foot placement (Unreal's and Unity's foot IK), which does this per foot.

**A blob shadow.** A soft dark disc is projected straight down onto the surface under the character, found with a raycast. It shows the landing point in the air, which is a key cue for platforming. This was standard on the N64 and PS2 (Super Mario 64, Jak and Daxter) and is still used for readability alongside real shadows (Super Mario Odyssey).

## Test course and study toggles

The course is built to exercise each rule:
- ledges at 0.15–0.85 m, either side of the step height
- ramps at 15°, 30°, 45° and 55°
- stairs with 18, 35 and 50 cm risers
- platforms across 2–5 m gaps
- a 6 m tower to drop from
- a tunnel with a low beam
- pillars that come between the camera and the player
- a long wall and a sharp inside corner
- a low wall round the edge

Number keys switch features off one at a time, for comparing with and without: 1 is coyote time and jump buffering, 2 variable jump height and 3 render interpolation.

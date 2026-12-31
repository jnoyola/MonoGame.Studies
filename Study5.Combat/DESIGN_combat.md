# Combat: design decisions

Each decision below says what was chosen, why, and where the precedent comes from. **Experimental** marks what goes beyond established practice, with the standard named beside it.

## The fight as data

**One kind of fighter.** The player and every enemy are entities with the same components, moved by the same systems. Only who fills in `FighterIntent` differs: the buttons, a brain, or the demo player. A tag, `PlayerControlled`, says whom the player controls. `Side` says only who fights whom, so an ally could stand on the player's side without being mistaken for them. An enemy can do nothing the player's systems don't already handle, and a new enemy is a `FighterDefinition` and some moves.

**The order of a step.** Clocks, intents, actions, movement, hits, projectiles, damage, then what follows a death. The simulation runs at 120 Hz (Study 3) and is drawn between steps. Systems hand each other work through fixed buffers in `CombatStore`. Entities change archetype (dying, spawning) only after the queries over them have finished.

**The fight never knows about its presentation.** `CombatSimulation` creates the fighters and steps the fight with no graphics device, model or picture, so it could run on a server.
- It reports cues (hit, parry, telegraph), and effects, camera, sound and HUD each decide what to make of them. Source: Unreal's Gameplay Ability System separates gameplay cues the same way.
- `FighterVisuals` gives a body to each fighter it finds in the fight, from a pool, and takes it back once the fighter is gone. Source: [Photon Quantum's entity views](https://doc.photonengine.com/quantum/current/manual/entityview), which appear and go with the simulation's entities while the simulation isn't aware of them.

**Definitions have IDs.** Fighters and moves are fixed definitions with an ID that stays the same when a name or a number changes, and what a fight changes is kept in components. Two definitions with the same ID are refused at load. The finisher is a move whose hit says so (`HitProfile.Finishing`), not one the systems recognise.

**Moves are data.** A `MoveDefinition` holds the weapon's path, the windows (active, turning, cancels), the hit and what it chains into. Sources: Unreal's anim montages and notifies; fighting games' frame data.

## Weight

**Clips fitted to the timing.** The slash, backhand, overhead, bolt, nova, the brute's slam and the hexer's bolt are clips from Meshy's library.
- A `ClipTrack` says which moment of the clip belongs to which moment of the move. The move's timing stays the one tuned for play, and the clip speeds up or slows down to strike on it. Precedent: play rates and sections in Unreal's montages.
- When content is built, `ClipBaker` reads the hands' path out of the clip into keys, saved as `weapon_paths`. The game loads those and never samples a skeleton to fight, and the hit test, the trail and the picture still share one path. Precedent: [Photon's Quantum Animator sample](https://doc.photonengine.com/quantum/current/technical-samples/quantum-animator-sample/overview), whose baker extracts the motion of bones from clips for hitboxes in the simulation.
- Changing a move or a clip bakes the paths again on the next build.
- The clips were made with empty hands, whose fists point a sword at odd angles. So the clip says where the hand goes, and the sword's direction is worked out from the arm.
- In a one-handed cut the blade trails the forearm, opposite to its travel, and whips forward as the blow lands. The edge is on the knuckles' side of a fist, so a trailing blade leads with its edge. `CutBaker` does this in the same build step, so hits, trail and picture still share one path.
- An overhead keeps a written arc. Its elbows flare out and the knuckles with them, so the handle turns in the grip until the edge faces the arc.
- The feet follow the clip's stance but step in the world, because an attack's lunge varies in length.

**Holding a weapon.** The handle lies in the channel of the closed fist, measured from the finger bones. To point the weapon further forward the wrist bends and the handle slants across the palm, each within what a hand does. A run or an idle would swing the sword through the body, so there it is carried in a pose of its own. Outside a move the hands hang from the shoulders: a hand held at a point in space made the elbow take up the whole stride, and snapped it straight when out of reach. The arm takes about half of the run clip's own swing from the shoulder, and the blade follows a moment later, so it seems to weigh something. Last of all, the weapon turns aside from its holder's trunk, head and legs, which are capsules. Captures publish the wrist's bend, the depth inside the body and the edge's angle to its travel as metrics.

**Weapon paths without clips. Experimental.**
- The whirl, thrust, finisher and the raider's attacks are still a few key poses of the weapon and trunk. Arms and legs follow by inverse kinematics.
- The standard is authored or captured clips, which carry detail that key poses don't. Source for the approach: David Rosen, "An Indie Approach to Procedural Animation" (GDC 2014), on Overgrowth.

**Swept hits.** The blade is tested in slices between its last pose and this one, against each body as a capsule. A single overlap test per frame lets a fast swing pass through someone. Precedent: Unreal's weapon traces between socket positions.

**Hit stop on each fighter's own clock.** Both fighters freeze on contact for 0.06 s (light) to 0.13 s (heavy), longer on a kill, while everyone else keeps moving. Freezing the whole world is simpler, but in a crowd it stutters. Sources: Street Fighter II; Masahiro Sakurai's talks on hit stop. Toggle 1.

**Camera.** Shake is the square of a trauma value that drains steadily (Squirrel Eiserloh, "Juicing Your Cameras With Math", GDC 2016). A separate kick follows the blade's direction. Kick and zoom are capped, because one nova can land on a whole crowd and each hit asks for its own. Toggle 2.

**Buffering and cancels.** A press waits 0.28 s for its chance, and recovery can be cut into the next attack, a dodge, a block or a step. The wind-up can also be abandoned for a dodge, so a swing never traps the player in front of a blow. Sources: Devil May Cry, Street Fighter. Toggles 5 and 6. With the same button presses, `Inputs/chain.input` lands the full chain with everything on, and only the last heavy with everything off.

## Aiming and defending

**Aim assist.** An attack picks the enemy nearest the direction the player pushes, turns to them, and sizes its step to arrive in reach. Sources: Batman: Arkham's freeflow combat; Unreal's motion warping. Toggle 7.

**The dodge is a roll.** One forward clip serves every direction: the body turns to where the dodge goes, and a dodge backward plays it in reverse, over the back, with the eyes on the enemy.
- The arms are the clip's alone. Holding the sword in a written pose while the body turned over is what used to bend the wrist.
- The clip outlasts the dodge by 0.14 s while the legs come back under, and an attack out of the dodge cuts it short.

**Perfect dodge.** A blow met in the first 0.26 s of a dodge slows enemies to 22% for 1.5 s, while the player keeps full speed. Source: Bayonetta's Witch Time.

**The spot a dodge left. Experimental.** A dodge covers over a metre before the blow it answers arrives, so tested against the body alone a perfect dodge would count as a miss. Early in a dodge the blow is tested against where the dodge began. A common alternative is a wider trigger volume around the player.

**Parry.** A block raised within 0.2 s of the blow parries it, staggers the attacker for 1.5 s and earns a pip. Each parry opens the window for the next. Source: Sekiro's deflect.

**Finisher.** A parry, a broken poise or a fully charged blow leaves an enemy open, shown by a gold mark that closes as the chance runs out. Heavy then runs them through and cuts them down.
- It deals 150 damage: it kills anything but a fresh brute.
- The victim is held in a state of its own and the two follow one timeline, so the blow lands on time instead of by the blade's sweep. Precedent: Unreal's paired contextual animations.
- Nothing can hurt the player during it, and no enemy starts an attack. Without that, a crowd would punish using it.
- The camera swings to the side and moves in as a layer over the follow camera, so the player gets back the view they had. Toggle 2. It doesn't avoid other enemies, so in a crowd one can stand in front of it.
- Sources: Sekiro's deathblow, God of War's stun finisher.

**No jump.** Space dodges. Nothing in the arena needs a jump, and an air game would need its own moves.

## Enemies

**Attack turns.** One to three enemies may attack at once, with a gap between starts. The rest circle and keep apart. Those in the player's view go first. Sources: the "kung fu circle" of Kingdoms of Amalur (Game AI Pro); attack tokens in DOOM (2016).

**Telegraphs.** Every wind-up is held long enough to read and marked by a glint and a sound. White can be parried, red can't.

**Poise.** Light enemies flinch at every blow. The brute only staggers when its poise runs out, and then for twice as long, which gives a slow, dangerous enemy an opening. Source: Dark Souls' poise and Sekiro's posture.

**Ragdolls.** Fifteen points held at bone length (Thomas Jakobsen, "Advanced Character Physics", GDC 2001), thrown from the pose the fighter died in. The standard today is rigid bodies with joint limits in a physics engine. This is far smaller, but limbs can bend in ways a joint wouldn't, and bodies don't collide with each other.

## Rendering and sound

**One character for everyone.** Hero and enemies share one armoured fighter, told apart by tint, size, weapon and the light in the visor. The armour is pale so a tint reads clearly.
- Made with Meshy: concept picture, 12,683 triangles, a 2048 texture, and a rig with Mixamo's bone names.
- `Tools/convert_character.py` turns the download into the study's assets. It carries Study 1's idle and run over by each bone's turn from its bind pose, copies Meshy's clips, closes the fists, and marks the visor in the texture's alpha.
- Meshy's casts use the right hand, which holds the sword here. The script mirrors them, so magic is the free hand's.
- The visor is found by where each texel lies on the model, so the script would need new heights for another helmet.

**4x MSAA, with FXAA on macOS.** Fast blades and thin seams in the floor need detail finer than a pixel, which multisampling has and FXAA (Timothy Lottes, 2009) can only blur. Precedent: Unreal's forward renderer.
- On a Mac (DesktopGL) the game stalled for 0.24 to 0.3 s every 7 to 15 s with a multisampled scene, even with nobody fighting, and never without. The cause inside the driver isn't known. It doesn't happen on Windows (GeForce RTX 2080). So the Mac gets FXAA in a last pass, as does any machine that can't multisample.
- MonoGame's OpenGL samples hold 8 bits a channel, whatever format is asked for. Light would be cut off at 1, and nothing would bloom. `MultisampledTarget` gives them half floats by calling OpenGL through MonoGame's internals. **Experimental**: the standard is an engine that passes the format on. If a new version of MonoGame moves those internals, the game falls back to FXAA.
- Samples are averaged before tone mapping, so an edge against something very bright is smoothed less. The usual remedy is to weigh each sample by its brightness (Brian Karis, "Tone Mapping", 2013), which needs a resolve in a shader. MonoGame offers none.

**Placeholder sound.** All sounds are synthesised at load from noise and sines. A game would layer recordings.

## Performance

- Fighters are posed on one thread. At 2.5 ms a frame for a crowd of 48, spreading the work over threads (Study 1) isn't worth its complexity.
- Everything a fight needs is made at load. `CombatSimulation` creates and removes a crowd (`FighterFactory.Warm`) so Arch already has storage for each kind of entity, the fallen included. Sounds play through voices made in advance, as `SoundEffect.Play` allocates each time.
- `--demo --crowd` replays the same fight every run, for measuring before and after a change.

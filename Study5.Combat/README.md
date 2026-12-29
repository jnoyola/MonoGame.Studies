# Study 5: Combat

[All studies](../README.md)

| Stage | Branch | Diff to Previous |
| ----- | ------ | ---------------- |
| **Stage 5.1** | [study-5.1](https://github.com/jnoyola/MonoGame.Studies/tree/study-5.1) | - |
| **Stage 5.2** | [study-5.2](https://github.com/jnoyola/MonoGame.Studies/tree/study-5.2) | [study-5.1>5.2](https://github.com/jnoyola/MonoGame.Studies/compare/study-5.1...study-5.2) |
| **Stage 5.3** | [study-5.3](https://github.com/jnoyola/MonoGame.Studies/tree/study-5.3) | [study-5.2>5.3](https://github.com/jnoyola/MonoGame.Studies/compare/study-5.2...study-5.3) |

Each stage adds one part of a third-person fight: the player's own moves, then enemies to aim them at, then a
crowd. Every fighter is an entity in an [Arch](https://github.com/genaray/Arch) world, the player included. The
animation runtime comes from Study 1, the effects and post-processing build on Study 2, and movement, input and the
camera come from Study 3.

```
dotnet run --project Study5.Combat/Study5.Game.DesktopGL
```

It opens on waves of enemies. To open on something else, add one of these after `--`, as in
`dotnet run --project Study5.Combat/Study5.Game.DesktopGL -- --duel`:

| Option | |
| ------ | --- |
| `--alone` | The player and nobody else |
| `--training` | Dummies that stand still |
| `--duel` | A raider and a brute who come back for more, to practise the parry and the dodge on |
| `--crowd` | 48 enemies at once |
| `--demo` | The game plays itself; works with the others |

| Action | Keyboard and mouse | Gamepad |
| ------ | ------------------ | ------- |
| Move, look | WASD, mouse | Left stick, right stick |
| Sprint | Left Shift | Left stick click |
| Attack | Left click | X |
| Heavy (hold to charge) | Right click | Y |
| Finish an enemy marked in gold | Right click | Y |
| Dodge | Space | A |
| Block, or parry on time | Q | LB |
| Bolt (1 energy) | E | RB |
| Nova (2 energy) | F | B |
| Lock on | Tab | Right stick click |
| Next mode: waves, training, duel, crowd | T | D-pad up |
| Restart | R | View |
| Menu, to change any of these | Esc | Menu |

Number keys switch each technique off and on, to compare with and without in motion: 1 hit stop, 2 camera shake and
kick, 3 hit reactions, 4 trails, sparks and light, 5 input buffering, 6 cancels, 7 aim assist, 8 slow motion, 9 sound.

Decisions, precedents and what is experimental: [DESIGN_combat.md](DESIGN_combat.md).

## Stage 5.1: Basic Combat

<p align="center">
<img src="../Docs/Images/study-5.1.png" width="600" />
</p>

We start with the player alone, and moves that feel good before there is anyone to hit. Three light attacks chain
into each other and into a heavy overhead that can be charged. Every attack is the path of its weapon, read from an
animation clip or written as a few key poses, and the same path moves the hands and draws the trail. Run with
`--alone` to see it as it is here.

This study includes the following:
1. Attacks as data: key poses of the weapon, timing windows, and what they chain into
2. Clips fitted to each attack's timing, and written weapon paths where there is no clip, posed through inverse
   kinematics
3. A weapon held as a hand can hold it: in the fist, edge first through a cut, clear of the body, and swaying with
   the stride
4. Input buffering, and cancels out of an attack's recovery
5. A dodge that rolls in any direction, and a thrust out of it
6. A block to hold, which the next stage turns into a parry when it is raised in time

## Stage 5.2: Targeting

<p align="center">
<img src="../Docs/Images/study-5.2.png" width="600" />
</p>

Next come enemies to fight. Attacks turn to the one the player is pushing toward and stretch their step to reach,
and what the blade touches is what gets hit. Raiders, brutes and hexers circle the player and take turns to attack,
each with a wind-up and a glint that says what is coming: white can be parried, red must be dodged. A dodge at the
last moment slows every enemy down, and a parry leaves the attacker open to a finisher.

This study includes the following:
1. Soft targeting by direction and distance, attack steps sized to arrive at striking distance, and a lock-on camera
   that frames both fighters
2. Swept hits: the blade's whole path between steps is tested, so a fast swing can't pass through someone
3. Hit stop on each fighter's own clock, so only the two involved freeze
4. Feedback from one list of events: sparks, light, body jolt, camera shake and kick, damage numbers, sound
5. Parries that chain on the rhythm of a flurry, a perfect dodge that slows time for enemies alone, and a finisher:
   two fighters in one move, with its own camera framing
6. Enemy brains that fill in the same intent as the player's buttons, and take turns, favouring enemies the player
   can see
7. Telegraphs, poise, and armour that a staggering blow has to break
8. Ragdolls, thrown from the pose and by the blow that killed
9. Energy earned by fighting well, spent on a homing bolt or a nova that throws back everyone near
10. Training dummies, a duel to practise in, and five waves, then the last again with more raiders each time

## Stage 5.3: Performance

<p align="center">
<img src="../Docs/Images/study-5.3.png" width="600" />
</p>

Last, a crowd of 48 enemies, all fighting at once. The fight allocates almost nothing once running: entities'
storage, bodies, sounds and effects are all made at load.

| Crowd of 48, Profile build | |
| --- | --- |
| Frame, CPU: median | 2.5 ms |
| Frame, CPU: 95th / 99th percentile | 3.3 / 6.9 ms |
| Allocated by the game over 37 s after warm-up | 432 B |

Measured on a Mac at 1280x720 over 40 s of the demo player fighting. CPU time only; GPU time isn't measured. The
percentiles include the first use of each effect, and other programs were open.

## Credits

- Character and attack, roll, hit and spell animations: generated with [Meshy](https://www.meshy.ai) (`Study5.Content/Assets/Models/README.txt`).
- Idle and run: Study 1's, carried over to this character.

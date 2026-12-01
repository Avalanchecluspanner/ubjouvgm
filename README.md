# Third-person gore sandbox (Unity 6)

A third-person action game foundation where the player and every NPC share one humanoid rig, one damage model, one ragdoll and one blood system. Nobody is invulnerable, including you.

This README covers everything built so far and is updated as each system lands.

## Quick start

1. **Install Unity 6000.6.11f1** (Unity 6.6) from Unity Hub → Installs → Install Editor. Newer 6000.6 patches are fine.
2. **Create a project**: Unity Hub → New project → Editor 6000.6.11f1 → template **Universal 3D**. Close Unity once it has opened.
3. **Copy `Assets/_Project`** from this repository into the new project's `Assets` folder. Keep the template's own `Packages` and `ProjectSettings`.
4. **Reopen the project.** The first import takes a few minutes. When it finishes, the project builds the character prefabs, the blood assets and `Assets/_Project/Scenes/Arena.unity`, and opens that scene by itself.
5. **Press Play.**

If the Arena scene does not appear, run **Game → Setup → 3. Build Arena Scene** and read the Console: every reason a step can fail is logged there in plain words.

### Controls
| Input | Action |
|---|---|
| WASD / mouse | Move / look |
| Left Shift | Sprint (not with an injured leg) |
| Right mouse | Aim |
| Left mouse | Fire |
| 1–8 | Pistol, rifle, shotgun, sniper, SMG, knife, axe, bat |
| Esc | Free the cursor |
| R | Restart (after death, or when you cannot get up) |

## What is in this build

| System | State |
|---|---|
| **Player** | Third-person humanoid, over-the-shoulder camera. Same damage, bleeding, ragdoll and blood as NPCs. Leg hits slow and limp you, losing both legs puts you on the floor for good, hurt arms wreck your aim, death is a ragdoll in a pool of your own blood and a game-over screen. |
| **Damage** | 17 body zones, organs (brain, heart, lungs, liver, spine), armor, penetration through bodies, five wound types, bleeding and blood volume, pain, crippling, severing, Alive → Incapacitated → Dying → Dead. |
| **Blood** | 50–200 droplet bursts per hit, exit-wound sprays that paint whatever is behind the victim, stuck spatter wherever droplets land, red mist, pulsing arterial spurts, blood painted on the victim's and bystanders' models that spreads and runs downward, floor pools that grow with the blood actually lost, merge and never disappear. |
| **Ragdoll** | Capsule/sphere body per bone fitted to each model's proportions, per-joint limits, impulse at the exact hit point, knock-down and blended get-up for characters that are still alive. |
| **Aiming** | Procedural: head and chest turn to the target and both hands come up along the line of fire. A crippled arm hangs. |
| **NPCs** | Armed, turn to face you and shoot back in bursts; their own injuries degrade their aim. |

**Not built yet** (next, in this order): the full arsenal with weapon models in the hands, recoil, casings and pickups; gibs and dismembered limbs as separate bodies; ragdoll extras (muscle tension, dislocation, distance LOD, vehicles); destructible environment; AI behaviours (cover, crawl, flee, panic); facial reactions and cloth; audio; camera feel (shake, hit-stop, slow-mo, lens blood) and post-processing.

## Included characters and animations

The project ships with six adult characters and four animation clips from the [Microsoft Rocketbox Avatar Library](https://github.com/microsoft/Microsoft-Rocketbox) (MIT licence, copy in `Assets/_Project/Art/Rocketbox-LICENSE.md`).

| Folder in `Art/Characters` | Role | Triangles |
|---|---|---|
| `Player_Male_Adult_08` | Player | 7,364 |
| `Military_Male_01` | NPC | 15,387 |
| `Police_Male_01` | NPC | 8,687 |
| `Security_Male_01` | NPC | 9,515 |
| `Business_Male_01` | NPC | 7,435 |
| `Construction_Male_01` | NPC | 10,260 |

Each has an 81-bone skeleton and 175 facial blend shapes (the 52 ARKit shapes plus visemes and expressions). Textures were converted from the library's 2048 TGA files: body colour and normal at 2048, everything else at 1024, and the specular maps repacked into URP mask maps.

`Art/Animations` holds `Idle`, `Walking`, `Running` and `Injured Walk`. There is no crawl or aiming clip in the library, so aiming is procedural and a character with both legs destroyed stays down.

**These are working stand-ins, not the final art target.** They are textured, rigged humans, but at 7k–15k triangles they are far below an 80k–150k production spec, and all six are average male builds.

### Using better models

Anything Humanoid dropped into `Art/Characters` becomes a full character on the next **Game → Setup → 3. Build Arena Scene**: ragdoll, damage zones, organs and blood are fitted to its own proportions. A file with `player` in its name becomes the player.

| Source | Cost | Body types | Face shapes | Notes |
|---|---|---|---|---|
| [Character Creator 4](https://www.reallusion.com/character-creator/) with [CC/iC Unity Tools (URP)](https://github.com/soupday/cc_unity_tools_URP) | Paid | Morph sliders: thin, average, muscular, obese, elderly | Full FACS/ARKit set | Closest match to the full spec, including wardrobe. |
| [MPFB 2 (MakeHuman for Blender)](https://github.com/makehumancommunity/mpfb2) | Free, CC0 output | Weight, muscle and age sliders | Face shape keys | Apply one subdivision level before export to reach 80k+ triangles. |
| [Mixamo](https://www.mixamo.com) | Free (Adobe account) | Fixed set | None | Also a source of crawl and aiming clips. |

- Models whose textures are named after their materials (`<material>_color`, `_normal`, `_mask`) get materials built for them. Anything else keeps the materials Unity imported.
- Extra animation clips go in `Art/Animations` and are matched by the words `idle`, `walk`, `run`/`jog`, `injured`/`limp`, `crawl` and `aim` in the file name. Adding a crawl clip turns crawling on.
- Name a file by body type (`thin`, `muscular`, `obese`, `elder`) and the ragdoll gets a matching body mass.

## What to check in Play Mode

1. **You are a full body in third person.** The camera sits over the right shoulder and pulls in next to walls.
2. **Hold right mouse.** Your character turns to the camera's direction and raises both hands along the line of fire.
3. **Shoot an NPC in the chest with the rifle (2).** Blood bursts from the entry, a heavier spray leaves the back and paints the backdrop wall, the body drops as a ragdoll pushed along the shot, and a pool starts under it and keeps growing.
4. **Headshot.** Larger spray plus a red mist; instant death.
5. **Keep shooting a body on the floor.** It jerks at the bone you hit, bleeds, and its pool grows.
6. **Empty the SMG (5) into a group in front of a wall.** The wall layers up with spatter; standing neighbours get blood on their models.
7. **Kill everyone.** Pools under bodies spread into each other; the floor behind the ranks should be mostly red. Pools are still there minutes later.
8. **Stand in the open and get shot in the leg.** You slow down and the limp blends in, the status line shows BLEEDING, blood runs down your leg and drips onto the floor where you walk.
9. **Take several hits.** You collapse as a ragdoll. If the damage was survivable you get back up after a couple of seconds; if not, the screen drains to red with the cause of death.
10. **Axe (7) to the same arm twice at close range.** The limb is destroyed and severed in the damage model and an arterial fountain pulses from the stump. (The limb mesh itself does not detach until the gib system lands.)
11. **Stats window** (Game view → Stats): all stuck spatter is one batch, all pools one batch, droplets one, mist one.

## Tuning

- **Blood System** object in the scene: `Gore Scale` (overall amount), `Pool Volume Scale` (how much floor each lost millilitre covers), budgets for decals (2048), pools (256) and droplets (500).
- **Data assets** in `Assets/_Project/Data`: body zones and organs, wound profiles, armor, weapons. Created with tuned defaults and never overwritten by the tools.
- **Ragdoll**: `Character Ragdoll` on each prefab (knock-down impulse, get-up blend). Joint limits are generated by `HumanoidRigBuilder`.
- **Aim**: `Character Aim IK` on each prefab (reach, blend speed, maximum angle).

## Layout

```
Assets/_Project/
  Art/Characters/       Six Rocketbox characters (FBX + textures); add your own here
  Art/Animations/       Idle, Walking, Running, Injured Walk; add your own here
  Scripts/Core/         Event bus, layers
  Scripts/Damage/       Damage model (data + runtime)
  Scripts/Weapons/      Weapon data, ballistic trace
  Scripts/Characters/   Rig builder, ragdoll, aim IK, player, camera, NPC gunner, game over
  Scripts/Gore/         Blood system, decal/pool batches, particles, atlas generator, blood on models
  Shaders/              Blood Surface, Blood Particle, Character (URP)
  Editor/               Setup, import rules, animator/prefab/scene builders, first-open build, ZIP export
  Tests/EditMode/       Damage model tests (Window → General → Test Runner)
  Generated/            Built by the tools: prefabs, animator, materials, blood atlas
```

The shaders are written for the Universal Render Pipeline (URP 17.6, which ships with Unity 6.6). In a Built-in or HDRP project they render pink, and the scene builder stops with a message if no URP asset is active.

## Verification status

- **Shaders:** all three compile with the DirectX shader compiler against the URP 17.6 shader library source, in 18 stage and lighting-keyword combinations (shadows, cascades, additional lights, clustered lighting, fog). Unity's own shader importer has not run on them.
- **C#:** compiles against Unity runtime and editor libraries, but those are older than Unity 6. The Unity 6 physics property names were confirmed in the 6000.6 scripting reference and the Input System calls against the Input System 1.20.1 source, not compiled against them.
- **Art:** the model files were inspected (mesh, materials, skeleton, blend shapes, scale). They have not been imported by Unity here, so the automatic Humanoid mapping of this skeleton is unconfirmed; the build logs a clear error per model if it fails.
- **Not done:** nothing has been opened or played in a Unity editor. If something breaks, send the first red line from the Console.

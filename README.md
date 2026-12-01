# Third-person gore sandbox (Unity 6)

A third-person action game foundation where the player and every NPC share one humanoid rig, one damage model, one ragdoll and one blood system. Nobody is invulnerable, including you.

This README covers everything built so far and is updated as each system lands.

## What is in this build

| System | State |
|---|---|
| **Player** | Third-person humanoid, over-the-shoulder camera. Same damage, bleeding, ragdoll and blood as NPCs. Leg hits slow and limp you, both legs gone means crawling, hurt arms wreck your aim, death is a ragdoll in a pool of your own blood and a game-over screen. |
| **Damage** | 17 body zones, organs (brain, heart, lungs, liver, spine), armor, penetration through bodies, five wound types, bleeding and blood volume, pain, crippling, severing, Alive → Incapacitated → Dying → Dead. |
| **Blood** | 50–200 droplet bursts per hit, exit-wound sprays that paint whatever is behind the victim, stuck spatter wherever droplets land, red mist, pulsing arterial spurts, blood painted on the victim's and bystanders' models that spreads and runs downward, floor pools that grow with the blood actually lost, merge and never disappear. |
| **Ragdoll** | Capsule/sphere body per bone fitted to each model's proportions, per-joint limits, impulse at the exact hit point, knock-down and blended get-up for characters that are still alive. |
| **NPCs** | Armed, turn to face you and shoot back in bursts; their own injuries degrade their aim. |

**Not built yet** (next, in this order): the full arsenal with weapon models, recoil, casings and pickups; gibs and dismembered limbs as separate bodies; ragdoll extras (muscle tension, dislocation, distance LOD, vehicles); destructible environment; AI behaviours (cover, crawl, flee, panic); facial reactions and cloth; audio; camera feel (shake, hit-stop, slow-mo, lens blood) and post-processing.

## Character models: read this first

**The repository contains no character art, and code cannot generate it.** An 80k–150k triangle human with PBR skin, a 60+ bone rig and FACS blend shapes is authored content. The project is built so that any Humanoid model you drop in becomes a complete character automatically: ragdoll, damage zones, organs and blood are fitted to its own proportions. What you see in game is exactly as good as the model you import.

There is deliberately no stand-in geometry: the scene builder refuses to run until at least one real model is present.

Sources that meet the spec:

| Source | Cost | Body types | Face shapes | Notes |
|---|---|---|---|---|
| [Character Creator 4](https://www.reallusion.com/character-creator/) with [CC/iC Unity Tools (URP)](https://github.com/soupday/cc_unity_tools_URP) | Paid | Morph sliders: thin, average, muscular, obese, elderly | Full FACS/ARKit set | Closest match to the full spec, including wardrobe. Export FBX for Unity. |
| [MPFB 2 (MakeHuman for Blender)](https://github.com/makehumancommunity/mpfb2) | Free, CC0 output | Weight, muscle and age sliders | Face shape keys | Apply one subdivision level before export to reach 80k+ triangles. Export FBX with the game-engine rig. |
| [Mixamo](https://www.mixamo.com) characters | Free (Adobe account) | Fixed set | None | Fastest way to see the systems running. Below the triangle and face spec. |

Name the files by body type (`thin`, `muscular`, `obese`, `elder` in the file name) and the ragdoll gets a matching body mass. A file with `player` in its name becomes the player; otherwise the first model is used.

## Setup

### 1. Install Unity
Unity Hub → **Installs → Install Editor** → **6000.6.11f1** (Unity 6.6, the newest Unity 6 release as of 2026-12-01). Add **Windows Build Support (IL2CPP)** if you want to make builds. Newer 6000.6 patches are fine.

### 2. Create the project
Unity Hub → **New project** → Editor 6000.6.11f1 → template **Universal 3D** → create it, then close Unity.

All shaders here are written for the Universal Render Pipeline (URP 17.6, which ships with Unity 6.6). In a Built-in or HDRP project they render pink, and the scene builder stops with a message if no URP asset is active. Input goes through the Input System package that the template already includes.

### 3. Add this repository
Copy `Assets/_Project` into the new project's `Assets` folder. Keep the template's own `Packages` and `ProjectSettings`. Reopen the project and wait for the Console to show 0 errors.

On open, the layers `Character`, `Hitbox` and `Gib` are created and two empty folders appear:
`Assets/_Project/Art/Characters` and `Assets/_Project/Art/Animations`.

### 4. Import in this order

1. **Animations first** → `Assets/_Project/Art/Animations`.
   From [Mixamo](https://www.mixamo.com): pick any character, then download each of these as **FBX for Unity, Without Skin**, and name the files as shown:

   | File name | Mixamo search term | Required |
   |---|---|---|
   | `Idle.fbx` | idle | Yes |
   | `Walking.fbx` | walking (tick **In Place**) | Yes (or Running) |
   | `Running.fbx` | running (tick **In Place**) | Recommended |
   | `Injured Walk.fbx` | injured walk (tick **In Place**) | Recommended: used for limping |
   | `Crawling.fbx` | crawling (tick **In Place**) | Recommended: used when both legs are gone |
   | `Rifle Aiming Idle.fbx` | rifle aiming idle | Recommended: upper-body aim pose |

   Any other animation pack works too: clips are matched by the words `idle`, `walk`, `run`/`jog`, `injured`/`limp`, `crawl` and `aim` in the file or clip name.

2. **Character models second** → `Assets/_Project/Art/Characters` (FBX with its textures, or a ready prefab).
   For Character Creator, import the CC/iC Unity Tools package first, build the character with it, then put the resulting prefab in this folder.

Both folders import as Humanoid automatically, with readable meshes (needed for blood on the model) and blend shapes kept. If you added files before the scripts compiled, run **Game → Characters → Re-apply Import Settings**.

Check each model once: select it → **Rig** tab → Animation Type should be **Humanoid** with a tick next to **Configure**. A cross means the skeleton could not be mapped; open Configure and fix the bones.

### 5. Build and play
**Game → Setup → 3. Build Arena Scene**. This applies the project settings, builds the shared Animator, turns every model into a Player/NPC prefab, bakes the 4096 blood atlas, and creates and opens `Assets/_Project/Scenes/Arena.unity` with the player and 12 armed NPCs. Press **Play**.

Re-run it whenever you add models or animations.

### Controls
| Input | Action |
|---|---|
| WASD / mouse | Move / look |
| Left Shift | Sprint (not with an injured leg) |
| Right mouse | Aim |
| Left mouse | Fire |
| 1–8 | Pistol, rifle, shotgun, sniper, SMG, knife, axe, bat |
| Esc | Free the cursor |
| R (after death) | Restart |

## What to check in Play Mode

1. **You are a full body in third person.** The camera sits over the right shoulder and pulls in next to walls.
2. **Shoot an NPC in the chest with the rifle (2).** Blood bursts from the entry, a heavier spray leaves the back and paints the backdrop wall, the body drops as a ragdoll pushed along the shot, and a pool starts under it and keeps growing.
3. **Headshot.** Larger spray plus a red mist; instant death.
4. **Keep shooting a body on the floor.** It jerks at the bone you hit, bleeds, and its pool grows.
5. **Empty the SMG (5) into a group in front of a wall.** The wall layers up with spatter; standing neighbours get blood on their models.
6. **Kill everyone.** Pools under bodies spread into each other; the floor behind the ranks should be mostly red. Pools are still there minutes later.
7. **Stand in the open and get shot in the leg.** You slow down and the limp blends in, the status line shows BLEEDING, blood runs down your leg and drips onto the floor where you walk.
8. **Take several hits.** You collapse as a ragdoll. If the damage was survivable you get back up after a couple of seconds; if not, the screen drains to red with the cause of death.
9. **Axe (7) to the same arm twice at close range.** The limb is destroyed and severed in the damage model and an arterial fountain pulses from the stump. (The limb mesh itself does not detach until the gib system lands.)
10. **Stats window** (Game view → Stats): all stuck spatter is one batch, all pools one batch, droplets one, mist one.

## Tuning

- **Blood System** object in the scene: `Gore Scale` (overall amount), `Pool Volume Scale` (how much floor each lost millilitre covers), budgets for decals (2048), pools (256) and droplets (500).
- **Data assets** in `Assets/_Project/Data`: body zones and organs, wound profiles, armor, weapons. Created with tuned defaults and never overwritten by the tools.
- **Ragdoll**: `Character Ragdoll` on each prefab (knock-down impulse, get-up blend). Joint limits are generated by `HumanoidRigBuilder`.
- **Skin**: materials are switched to `Game/Character` at runtime. Materials whose name contains skin, body, head, face, arm or leg get subsurface scattering.

## Layout

```
Assets/_Project/
  Scripts/Core/         Event bus, layers
  Scripts/Damage/       Damage model (data + runtime)
  Scripts/Weapons/      Weapon data, ballistic trace
  Scripts/Characters/   Rig builder, ragdoll, player, camera, NPC gunner, game over
  Scripts/Gore/         Blood system, decal/pool batches, particles, atlas generator, blood on models
  Shaders/              Blood Surface, Blood Particle, Character
  Editor/               Setup, import rules, animator/prefab/scene builders, ZIP export
  Tests/EditMode/       Damage model tests (Window → General → Test Runner)
  Art/                  Your models and animations (not in the repository)
  Generated/            Built by the tools: prefabs, animator, blood atlas, materials
```

## Verification status

- **Shaders:** all three compile with the DirectX shader compiler against the URP 17.6 shader library source, in 18 stage and lighting-keyword combinations (shadows, cascades, additional lights, clustered lighting, fog). Unity's own shader importer has not run on them.
- **C#:** compiles against Unity runtime and editor libraries, but those are older than Unity 6. The three Unity 6 physics property names and the Input System calls were checked by name against the Unity 6 documentation and the Input System 1.20.1 source, not compiled against them.
- **Not done:** nothing has been opened or played in a Unity editor. The editor tools and the in-game behaviour above are untested. Start with step 5 and report the first Console error if there is one.

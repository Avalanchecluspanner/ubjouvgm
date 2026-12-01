# Project Setup, Test Scene, Configuration, Verification and Packaging

This guide takes you from nothing installed to a playable test range and a shareable ZIP. Everything here matches the code in this repository. Steps for systems that aren't built yet are marked **⏳ system N**.

**Quick path:** install Unity **6000.3.29f1** → create a project from the **Universal 3D** template → copy this repository into it (section 1.3) → open it. The first open generates the data assets and `TestRange` scene automatically → press **Play**.

---

## 1. Project setup from zero

### 1.1 Exact versions

| Item | Version | Why |
|---|---|---|
| Unity Editor | **6000.3.29f1** (Unity 6.3 LTS, released 2026-11-20) | Current LTS line, supported through Dec 2027 (Personal/Pro). Unity 6.0 LTS standard support has ended, and 6.6 is a Supported (non-LTS) update. |
| Unity Hub | latest 3.x | |
| Render pipeline | URP **17.3.0** (ships with 6000.3) | GPU-driven VFX Graph blood, URP decals, and it suits a GTX 1060 / RX 580 better than HDRP |
| IDE | Visual Studio 2022 Community (Windows) or JetBrains Rider 2025.x | |

`ProjectSettings/ProjectVersion.txt` pins `m_EditorVersion: 6000.3.29f1`, so Hub offers to install exactly that version. Newer **6000.3.x** patches are safe to use. Moving to a different minor version (6.4 and later) is an upgrade: test it on a branch first.

### 1.2 Unity Hub modules to tick

Installs → **Install Editor** → 6000.3.29f1 → modules:

- ✅ **Microsoft Visual Studio Community 2022** (Windows; skip if you use Rider)
- ✅ **Windows Build Support (IL2CPP)**: needed for release builds on Windows. Mono is always included.
- ✅ **Documentation**: offline manual
- ☐ **Linux Build Support (IL2CPP / Mono)**, **Mac Build Support**: only if you ship there
- ❌ Android, iOS, WebGL, visionOS: not needed

### 1.3 Create the project (URP-ready)

Unity can open this repository directly. Without committed `ProjectSettings/` (only `ProjectVersion.txt` is committed), though, it would start on the Built-in pipeline. The template route gives you correctly configured URP assets.

1. Hub → **New project** → Editor **6000.3.29f1** → template **Universal 3D** → name it (for example `ProjectCarnage`) → **Create**. Close Unity once it opens.
2. Copy from this repository into the new project folder, overwriting when asked:
   - `Assets/_Project/` (all code, tests and tools)
   - `Packages/manifest.json` (replaces the template's; exact versions are in section 6)
   - `tools/`, `docs/`, `README.md`, `README.txt`, `.gitignore`
3. Delete the template samples: `Assets/TutorialInfo/`, `Assets/Readme.asset`, and `Assets/Scenes/SampleScene.unity` (optional).
4. Reopen the project in Hub. Packages resolve (about 2–5 minutes on first open). Then:
   - The Console must show **0 errors**.
   - `FirstOpenBootstrap` generates `Assets/_Project/Data/**` and `Assets/_Project/Scenes/TestRange.unity`, then opens it.
5. Make this folder the git repository, or copy `ProjectSettings/`, `Assets/Settings/` (the template's URP assets), `Packages/packages-lock.json` and every new `.meta` file back into the repository and **commit them**. From then on, anyone who clones it gets URP and correct GUIDs with no template step.

> `.meta` files hold the GUIDs that scenes and assets use to reference each other. Always commit them. A ZIP or clone without them opens with broken references.

### 1.4 Project Settings to change (once)

| Where | Setting | Value | Reason |
|---|---|---|---|
| Player → Other Settings | **Active Input Handling** | **Both** | Sandbox input works with either backend; the gameplay input map comes with the player controller |
| Player → Other Settings | Api Compatibility Level | .NET Standard 2.1 | Default |
| Player → Other Settings | Scripting Backend | Mono (dev) / IL2CPP (release builds) | |
| Player → Other Settings | Color Space | Linear | Template default; required for correct PBR skin and blood |
| Time | **Fixed Timestep** | **0.0166667** (60 Hz) | Default 0.02 (50 Hz) makes fast ragdoll impacts tunnel and jitter. Unity has no `Physics.QuoteFixedStep`; this is the setting. |
| Time | Maximum Allowed Timestep | 0.05 | Caps physics catch-up after a hitch |
| Physics | Default Solver Iterations / Velocity Iterations | **8 / 2** | Stable joint chains; distant ragdolls lower `Rigidbody.solverIterations` (⏳ system 2) |
| Physics | Bounce Threshold | 1 | Less micro-bounce on settling bodies |
| Physics | Auto Sync Transforms | Off | Default; keep it off for performance |
| Physics | Layer Collision Matrix | see below | |
| Tags and Layers | User layers | 6 `Player`, 7 `NPC`, 8 `Ragdoll`, 9 `Debris`, 10 `Gib`, 11 `Water` | Reserved now so prefabs don't need re-layering later. Turn off `Gib × Gib` and `Debris × Debris`. |
| Quality | Render Pipeline Asset | `PC_RPAsset` (from template) for High/Ultra | |
| URP Renderer (`PC_Renderer`) | **Add Renderer Feature → Decal**, Technique **Automatic** | | Required for blood decals (⏳ system 3). Harmless to add now. |
| URP Asset | Depth Texture ✅, Opaque Texture ✅ | | Needed by soft blood particles and wet-look shaders |

### 1.5 Folder structure

```
<Project>/
├─ Assets/
│  ├─ _Project/                    ← everything we own (leading underscore sorts it first)
│  │  ├─ Scripts/
│  │  │  ├─ Core/                  Game.Core      – EventBus, shared infrastructure
│  │  │  ├─ Damage/                Game.Damage    – Data/ (ScriptableObjects), Runtime/ (components)
│  │  │  ├─ Weapons/               Game.Weapons   – WeaponProfile, BallisticTrace
│  │  │  └─ Sandbox/               Game.Sandbox   – test-range harness (placeholder player, blood, ragdoll)
│  │  ├─ Editor/                   Game.Editor    – data/scene generators, ZIP exporter, first-open bootstrap
│  │  ├─ Tests/EditMode/           Game.Damage.Tests
│  │  ├─ Data/                     generated ScriptableObjects (Damage/, Weapons/, Materials/)
│  │  ├─ Scenes/                   TestRange.unity (+ future levels)
│  │  ├─ Art/  Audio/  VFX/  Prefabs/   ← created as later systems land
│  ├─ Settings/                    URP pipeline and renderer assets (from template)
│  └─ ThirdParty/                  Asset Store imports (see 1.6). Keep them out of _Project.
├─ Packages/manifest.json          exact UPM versions (section 6)
├─ ProjectSettings/                committed
├─ docs/  tools/  README.md  README.txt
```

Each code folder is an **assembly definition**, so one edit doesn't recompile everything. Dependency direction: `Core ← Damage ← Weapons ← Sandbox ← Editor`. Nothing references `Sandbox` except `Editor`.

### 1.6 Import order (no dependency errors)

Each step must finish with **0 Console errors** before the next.

1. **UPM packages**: these resolve automatically from `Packages/manifest.json` on open. Nothing to import by hand.
2. **Project code**: compiles once the packages exist. The `Unity.InputSystem` reference only takes effect when that package is installed, via the version define in the asmdef.
3. **Generated data and scene**: automatic on first open, or **Game → Setup → 1 / 2**.
4. **Optional Asset Store packages.** None are required: the project compiles and plays without them.
   1. **Odin Inspector and Serializer** (Sirenix). Editor tooling only, no dependencies. Import first so later inspectors pick it up.
   2. **Final IK** (RootMotion). Base RootMotion code that PuppetMaster builds on.
   3. **PuppetMaster** (RootMotion). Import **after** Final IK. If the importer lists shared `RootMotion` files as changed, keep the newer version. Decided in system 2.
   4. **Hot Reload for Unity**: editor tooling, any time.

   Import into `Assets/ThirdParty/` where the package allows it, and record the exact version you import in the table in section 6.2. Paid Asset Store content is licensed per seat: **exclude it from ZIPs you share outside licensed seats** (section 5.4).

---

## 2. Test scene assembly

### 2.1 Automatic (recommended)

**Game → Setup → 2. Build Test Scene** (or just open the project the first time). It creates `Assets/_Project/Scenes/TestRange.unity` and adds it to Build Settings at index 0. The scene contains:

| Object | Components | Notes |
|---|---|---|
| `Sun` | Light (Directional, soft shadows, 1.3 intensity, warm white, rotation 50/-30/0) | `RenderSettings.sun` |
| Ambient | Trilight sky (0.55, 0.62, 0.72) / equator (0.42, 0.42, 0.40) / ground (0.20, 0.18, 0.16), default skybox | No baked GI needed for the range |
| `Environment` | 50 × 50 m ground plane, backstop wall at z = 16, wood crate, 5 cm metal plate | Surfaces for system 4's material penetration |
| `NPCs/NPC_Unarmored` | see 2.2 | x = -1.2, z = 8, facing the player |
| `NPCs/NPC_Armored (vest + helmet)` | the same, plus `ArmorLoadout` (SoftVest, Helmet) | x = +1.2, z = 8 |
| `Blood Emitter (sandbox)` | ParticleSystem + `SandboxBloodEmitter` | Renderer material `M_BloodParticle` |
| `Player Camera` | Camera (FOV 70, near 0.05), AudioListener, `SandboxPlayer` | 8 weapons in slots 1–8 |

### 2.2 Manual (what to drag onto what, in order)

Do it by hand once to learn the wiring. Order matters where noted.

**Lighting and environment**
1. *GameObject → Light → Directional Light* → rename `Sun` → Rotation (50, -30, 0), Shadow Type **Soft Shadows**.
2. *Window → Rendering → Lighting → Environment*: Source **Gradient**, colors as in the table above.
3. *GameObject → 3D Object → Plane* → Scale (5, 1, 5) → material `M_Ground`. Add cubes for the wall, crate and plate.

**NPC with full ragdoll** (sandbox capsule rig. Real rigged characters come in ⏳ system 5; the component order is the same.)
1. Create an empty `NPC` at (0, 0, 8), rotation Y 180. **Add `CharacterHealth` first**: every `HitZone` added later finds it automatically in its `Reset()`.
2. Assign **Body** = `Body_Human` and **Damage Settings** = `DamageSettings`.
3. Build the bone hierarchy (`Pelvis` → `Abdomen` → `Chest` → `Neck` → `Head`; `Chest` → `UpperArm_L/R` → `LowerArm_L/R`; `Pelvis` → `Thigh_L/R` → `Calf_L/R`). On **each bone**, in this order:
   1. **CapsuleCollider** (sizes from `SandboxNpcBuilder.Bones`: radius, height, and direction X for pelvis/abdomen/chest, Y for the rest)
   2. **Rigidbody**: mass from the table (total about 75 kg), **Is Kinematic ✅** while standing
   3. **CharacterJoint** on every bone except `Pelvis`: Connected Body = parent bone, Anchor at the joint, Axis (1,0,0), Swing Axis (0,0,1), limits from the table, Enable Projection ✅, Enable Preprocessing ❌
   4. **HitZone**: set Region (`Pelvis`, `LowerTorso`, `UpperTorso`, `Neck`, `Head`, `UpperArmLeft`…)

   With a real rig, *GameObject → 3D Object → Ragdoll…* (Ragdoll Wizard) creates steps 1–3 from Humanoid bones. Replace its box colliders on pelvis and chest with capsules, then add `HitZone`s.
4. Add organ volumes: on `Head`, `Neck`, `Chest` and `Abdomen`, add a child empty with **OrganVolume** (Organ, Region, Local Start/End, Radius):

   | Bone | Organ | Region | Start → End (local m) | Radius |
   |---|---|---|---|---|
   | Head | Brain | Head | (0, 0.03, 0) → same | 0.07 |
   | Neck | SpineCervical | Neck | (0, -0.06, -0.02) → (0, 0.06, -0.02) | 0.02 |
   | Chest | Heart | UpperTorso | (-0.03, 0, 0.03) → same | 0.05 |
   | Chest | LungLeft | UpperTorso | (-0.09, -0.04, 0) → (-0.09, 0.08, 0) | 0.055 |
   | Chest | LungRight | UpperTorso | (0.09, -0.04, 0) → (0.09, 0.08, 0) | 0.055 |
   | Chest | SpineThoracolumbar | UpperTorso | (0, -0.12, -0.1) → (0, 0.12, -0.1) | 0.025 |
   | Abdomen | SpineThoracolumbar | LowerTorso | (0, -0.12, -0.1) → (0, 0.12, -0.1) | 0.025 |
   | Abdomen | Liver | LowerTorso | (0.06, 0.03, 0.03) → same | 0.07 |

   Select the object to see the red gizmo capsules.
5. On the `NPC` root, add **DeathSequenceController** (Reactions = `DeathReactions`; leave Animator empty for now) and then **SandboxRagdoll** (leave Bodies empty and it collects them).
6. Optional: add **ArmorLoadout** with `Armor_SoftVest` and `Armor_Helmet` to make the armored variant.

**Weapon (player)**
1. Create a Camera at (0, 1.65, 0), tag `MainCamera`, and add an AudioListener.
2. Add **SandboxPlayer** → **Weapons** (size 8): drag `Weapon_Pistol`, `Weapon_Rifle`, `Weapon_Shotgun`, `Weapon_Sniper`, `Weapon_SMG`, `Weapon_Knife`, `Weapon_Axe`, `Weapon_Bat` in that order. Then set **Tracer Material** = `M_Tracer`, and **Npc Body / Damage / Reactions / Skin** for the N key.

**Blood emitter**
1. *GameObject → Effects → Particle System* → rename `Blood Emitter`.
2. Add **SandboxBloodEmitter**. With **Auto Configure ✅** it sets the ParticleSystem modules in code: world space, gravity, collision kills particles, no emission (bursts only).
3. ParticleSystemRenderer → Material = `M_BloodParticle`.

Save as `Assets/_Project/Scenes/TestRange.unity`.

---

## 3. Configuration (ScriptableObject data)

Create them all with **Game → Setup → 1. Create Default Data Assets**, or by hand from **Create → Game → …**. The generator never overwrites an existing asset, so your tuning is safe. All values below are the shipped defaults.

### 3.1 `DamageSettings` (Create → Game → Damage → Damage Settings)
| Field | Value |
|---|---|
| Wound Profiles | the 5 `Wound_*` assets (Incision, Puncture, Blunt, Explosive, Fire) |

### 3.2 `WoundProfile` × 5 (Create → Game → Damage → Wound Profile, then ⋮ → *Apply Defaults For Current Type*)

| Field | Puncture | Incision | Blunt | Explosive | Fire |
|---|---|---|---|---|---|
| Distance Falloff (x = dist / effective range) | (0,1) (1,0.7) (2,0.4) | flat 1 | flat 1 | ease (0,1)→(1,0) | flat 1 |
| Angle Sensitivity | 0.5 | 0.3 | 0.6 | 0 | 0 |
| Penetration Scale | 1 | 0.35 | 0 | 0 | 0 |
| Trauma Depth (m) | 0.03 | 0 | 0.07 | 0.1 | 0 |
| Trauma Organ Damage Fraction | 0.1 | 0 | 0.3 | 0.2 | 0 |
| External Bleed Per Damage (ml/s) | 0.6 | 1.0 | 0.08 | 0.8 | 0 |
| Burn Duration / DPS | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 | 4 s / 5 |
| Fragment Rolls / Chance / Fraction | 0 | 0 | 0 | 3 / 0.2 / 0.5 | 0 |
| Can Sever / Sever Damage Fraction | ❌ | ✅ 0.8 | ❌ | ✅ 0.5 | ❌ |
| Pain Multiplier | 1 | 1.2 | 1.4 | 1.5 | 2 |
| Impulse Multiplier | 1 | 0.6 | 1.5 | 2 | 0 |

### 3.3 `BodyDefinition` — `Body_Human` (Create → Game → Damage → Body Definition; filled automatically)

**Blood and pain:** Total Blood 5000 ml · Incapacitated at 30% loss · Lethal at 45% loss · Clot Rate 0.02/s · Internal Clot 0 · Pain Incapacitation Threshold 120 · Pain Recovery Fraction 0.5 · Pain Decay 10/s · Vital Zone Dying Duration 6–14 s.

**Zones**

| Region | HP | Dmg × | Thickness m | Bleed × | Pain × | Vital | Instant kill | Cripple ≤ | Sever (stump ml/s) |
|---|---|---|---|---|---|---|---|---|---|
| Head | 40 | 1.0 | 0.18 | 1.2 | 1.5 | ✅ | ✅ | – | – |
| Neck | 35 | 1.0 | 0.12 | 2.0 | 1.2 | ✅ | – | – | ✅ 250 (decapitation) |
| UpperTorso | 120 | 1.0 | 0.25 | 1.0 | 1.0 | ✅ | – | – | – |
| LowerTorso | 100 | 1.0 | 0.22 | 1.0 | 1.1 | ✅ | – | – | – |
| Pelvis | 90 | 0.9 | 0.22 | 1.2 | 1.2 | – | – | 20% | – |
| UpperArm L/R | 50 | 0.8 | 0.10 | 0.8 | 0.9 | – | – | 25% | ✅ 90 |
| LowerArm L/R | 40 | 0.7 | 0.08 | 0.7 | 0.9 | – | – | 25% | ✅ 60 |
| Hand L/R | 25 | 0.6 | 0.05 | 0.5 | 1.0 | – | – | 25% | ✅ 30 |
| Thigh L/R | 60 | 0.8 | 0.15 | 1.4 | 1.0 | – | – | 25% | ✅ 150 |
| Calf L/R | 45 | 0.7 | 0.10 | 0.9 | 1.0 | – | – | 25% | ✅ 80 |
| Foot L/R | 30 | 0.6 | 0.08 | 0.6 | 1.0 | – | – | 25% | ✅ 40 |

**Organs**

| Organ | HP | Dmg × | Internal bleed ml/s | On destroyed | Dying s |
|---|---|---|---|---|---|
| Brain | 10 | 5 | 0 | InstantDeath | – |
| Heart | 20 | 3 | 80 | Dying | 8 |
| LungLeft / LungRight | 30 | 1.5 | 15 | None (bleeds) | – |
| Liver | 30 | 2 | 35 | None (bleeds) | – |
| SpineCervical | 20 | 2 | 5 | InstantDeath | – |
| SpineThoracolumbar | 25 | 2 | 5 | Paralysis | – |

### 3.4 `ArmorDefinition` (Create → Game → Damage → Armor Definition)

| Field | Armor_SoftVest | Armor_Helmet |
|---|---|---|
| Coverage | UpperTorso, LowerTorso | Head |
| Rating (m flesh-equivalent) | 0.4 | 0.5 |
| vs Incision / Puncture / Blunt / Explosive / Fire | 1 / 1 / 0.5 / 0.7 / 0.3 | same |
| Absorption | 0.3 | 0.35 |
| Blunt Transfer | 0.25 | 0.3 |
| Ricochet Angle | 75° | 75° |
| Max Durability / Loss per Damage | 100 / 0.5 | 100 / 0.5 |

Rule of thumb: a round is stopped when `weapon penetration × cos(angle) ≤ rating × effectiveness × durability`. So the pistol (0.35) is stopped by both pieces, while the rifle (0.70) and sniper (1.20) go through.

### 3.5 `WeaponProfile` (Create → Game → Weapons → Weapon Profile)

| Field | Pistol 9mm | Rifle 5.56 | Shotgun 12ga | Sniper .308 | SMG 9mm | Knife | Axe | Baseball Bat |
|---|---|---|---|---|---|---|---|---|
| Weapon Class / Fire Mode | Pistol / Single | Rifle / Auto | Shotgun / Single | Sniper / Single | SMG / Auto | Melee / Melee | Melee / Melee | Melee / Melee |
| Damage (per projectile) | 35 | 45 | 14 × 9 pellets | 110 | 26 | 30 | 60 | 40 |
| Wound Type | Puncture | Puncture | Puncture | Puncture | Puncture | Puncture | Incision | Blunt |
| Impulse (N·s) | 40 | 70 | 25 | 150 | 30 | 10 | 80 | 120 |
| Bleed Multiplier | 1.0 | 1.0 | 1.2 | 1.0 | 1.0 | 1.5 | 1.3 | 1.0 |
| Effective Range (m) | 50 | 300 | 25 | 800 | 40 | 0 | 0 | 0 |
| Max Range (m) | 250 | 800 | 80 | 1200 | 200 | 1.8 | 2.0 | 2.0 |
| Muzzle Velocity (m/s) | 370 | 940 | 400 | 820 | 360 | 1000 | 1000 | 1000 |
| Gravity Scale | 1 | 1 | 1 | 1 | 1 | 0 | 0 | 0 |
| Spread (° half-angle) | 0.6 | 0.25 | 4 | 0.05 | 1.2 | 0 | 0 | 0 |
| Penetration Power (m) | 0.35 | 0.70 | 0.20 | 1.20 | 0.30 | 0.15 | 0.40 | 0 |
| Max Penetrations | 3 | 3 | 3 | 3 | 3 | 3 | 3 | 3 |
| Rounds / Minute | 400 | 750 | 70 | 40 | 900 | 120 | 50 | 70 |
| Magazine / Reload (s) | 15 / 1.6 | 30 / 2.2 | 6 / 3.0 | 5 / 2.8 | 30 / 2.0 | – | – | – |

The melee weapons use the same trace with a 2 m reach. Arc-based melee hitboxes, explosives (grenade, molotov, C4) and improvised weapons are ⏳ system 4.

### 3.6 `DeathReactionTable` — `DeathReactions`

| Entry | State | Regions | Wounds | Animator state | Takeover | Delay |
|---|---|---|---|---|---|---|
| Headshot | Dead | Head, Neck | Puncture | Death_Headshot | AfterDelay | 0.25 s |
| Blown apart | Dead | All | Explosive | – | Immediate | – |
| Clutch chest | Dying | Upper/LowerTorso | All | Dying_ClutchChest | OnDeath | – |
| Crawl | Dying | Legs, Pelvis | All | Dying_Crawl | OnDeath | – |
| Burning | Dying | All | Fire | Dying_Burning | AfterDelay | 3 s |
| Generic dying | Dying | All | All | Dying_Generic | AfterDelay | 1.5 s |
| Generic death | Dead | All | All | Death_Generic | AfterDelay | 0.9 s |

The animator state names are placeholders until the NPC Animator exists (⏳ system 5). Until then, the controller hands straight over to the ragdoll.

---

## 4. Verification checklist (Play Mode)

**Before Play:**
1. Console shows **0 errors** after opening.
2. *Window → General → Test Runner → EditMode → Run All*: **14 tests pass** (EventBus 2, DamageCalculator 6, CharacterHealth 6).
3. Open `TestRange` and press **Play**. Expect the HUD at top-left, a crosshair, and `active health sims: 2` at the bottom.

**Controls:** LMB fire · 1–8 weapons · WASD move · Q/E down/up · Shift fast · **R** respawn all · **N** spawn NPC (grid) · **K** kill all · Esc frees the cursor.

The HUD shows the last hit (region, damage, penetration depth, organs, flags) and **live** status for the last target: state, blood %, bleed ml/s, pain, Dying countdown, limb function, cause of death.

Each row lists what you should see now (✅) and the extra checks that land with later systems (⏳).

| # | Action | Verify ✅ now | ⏳ later |
|---|---|---|---|
| 4 | **1 Pistol** → head of `NPC_Unarmored` | Region Head, organs **Brain**, flags include **Headshot, Killed, Overpenetrated**; state **Dead**, cause **BrainDestroyed**; large blood spray (head is 2× volume); body collapses, head pushed back by the impulse | Head snap-back blended from animation (2), pain/death sound (7), witnesses react (6), slow-mo on kill (8), blood decal on the wall behind (3) |
| 5 | Press **R** | Both NPCs stand up at full health; HUD shows Alive, blood 100% | |
| 6 | **1 Pistol** → center of chest (unarmored) | Organs **Heart, SpineThoracolumbar**; state **Dying** with an ~8 s countdown; collapses (paralysis); bleed ≈ 100 ml/s; after the countdown → **Dead, OrganFailure** | Clutch-chest dying animation before ragdoll (5) |
| 7 | **R**, then **1 Pistol** ×3 → same thigh | Region ThighLeft/Right; **Crippled** flag on the 2nd shot, zone destroyed on the 3rd; that leg reads **0.00**; still **Alive**, bleeding ≈ 65 ml/s | Limp/crawl blend (5), AI changes behaviour (6) |
| 8 | Wait and watch the HUD | About 30 s later: **Incapacitated** (collapses at 30% blood loss). About 1 min later: **Dead, BloodLoss**. (Two shots alone plateau just below the lethal loss, and clotting saves the NPC: that is intended.) | Growing blood pool under the body (3) |
| 9 | **R**, **1 Pistol** → `NPC_Armored` chest | Flags **ArmorBlocked**, damage ≈ 8, tiny blood puff; **Alive** | Metal impact sound (7), armor-hit spark VFX (3) |
| 10 | **1 Pistol** → `NPC_Armored` head (helmet) | **ArmorBlocked**; Brain may be bruised but not destroyed; **Alive** | |
| 11 | **2 Rifle** → `NPC_Armored` chest | Flags **ArmorPenetrated, OrganHit**; Heart hit → **Dying** | |
| 12 | Line up two NPCs (aim at one, press **N** to spawn another 5 m in front), **4 Sniper** through both chests | First hit shows **Overpenetrated**; **both** NPCs go down; tracer ends past the second body | Material penetration through the crate and plate (4) |
| 13 | **R**, **7 Axe** ×2 → same upper arm (walk within 2 m) | 1st hit: Crippled, arm 0.00. 2nd hit: **Severed**, heavy stump bleed, fast incapacitation | Limb detaches as a gib with its own blood trail (3), weapon dropped when it's the weapon arm (4/5) |
| 14 | **8 Bat** → head | Wound Blunt; **Dead** (BrainDestroyed via blunt trauma, or VitalZoneDestroyed); small blood | Bone-crack sound (7) |
| 15 | **6 Knife** → chest | Puncture depth 15 cm; Heart hit → **Dying** | Stab animation and melee arc (4) |
| 16 | **3 Shotgun** at 8 m | Pellets spread across the whole body (several regions); many small bursts | |
| 17 | Shoot a **corpse** | Flags **CorpseHit**; blood still sprays, body is pushed; state unchanged | |
| 18 | **N** ×30 (stand back, Shift+S), then **K** | 30 NPCs in a 6-wide grid all collapse together. Check *Window → Analysis → Profiler*: Physics ≤ 4 ms, total frame ≤ 16.6 ms on a GTX 1060-class GPU; `HealthTickRunner.Update` **0 B GC Alloc** (the sandbox HUD's `OnGUI` allocates; ignore it) | Distance-based solver iterations, sleeping and freezing (2); 30+ active ragdolls at 60 fps target |
| 19 | **5 SMG** sprayed into the crowd for 3 s | Blood never exceeds 800 live particles or 200 new ones per frame (Particle System inspector → *Particles* count while selected) | VFX Graph GPU blood, 200+ particles, 100+ batched decals (3) |
| 20 | Explosives, fire, AI, audio, HUD, save | – | ⏳ systems 4, 6, 7, 8, 9: rows will be added as each lands |

---

## 5. Packaging into a ZIP

### 5.1 What goes in, what stays out

| Include | Why |
|---|---|
| `Assets/` **with all `.meta` files** | Content and GUIDs |
| `Packages/manifest.json` and `Packages/packages-lock.json` | Exact package versions, reproducible |
| `ProjectSettings/` (whole folder) | URP assignment, input, physics, layers, `ProjectVersion.txt` |
| `README.txt` (+ `README.md`, `docs/` optional) | How to open it |

| Exclude | Why |
|---|---|
| `Library/` | Machine-specific import cache, often several GB. Unity rebuilds it on first open (about 3–10 minutes). **Do not ship a "minimal Library"**: partial caches cause stale-import bugs and save almost no time. |
| `Temp/`, `Logs/`, `obj/`, `UserSettings/`, `MemoryCaptures/`, `Recordings/`, `Build(s)/` | Generated, per-user, or large |
| `*.csproj`, `*.sln`, `.vs/`, `.idea/`, `.vscode/` | Regenerated by the IDE integration |
| `.git/`, `.DS_Store`, `Thumbs.db`, `desktop.ini`, `__MACOSX/` | VCS and OS junk |
| Paid Asset Store folders (`Assets/ThirdParty/<Vendor>`) | Licence: only share with people who own a seat |

### 5.2 Structure (one top-level folder)

```
ProjectCarnage_20261201_1040.zip
└─ ProjectCarnage/
   ├─ Assets/
   ├─ Packages/
   ├─ ProjectSettings/
   └─ README.txt
```

Unzipping gives one folder. Hub → **Add → Add project from disk** → select that folder → open → `TestRange` is already open (or *Game → Setup → 3. Open Test Scene*) → **Play**.

### 5.3 Three ways to build it

1. **In the Editor:** *Game → Package → Export Project ZIP…* saves open scenes and assets, asks for a path and writes the ZIP using the rules above.
2. **CI / batch mode:**
   `Unity -batchmode -quit -projectPath <project> -executeMethod Game.Editor.ProjectPackager.ExportFromCommandLine -zipPath <out.zip>`
3. **Without Unity** (macOS/Linux/WSL/Git Bash): `tools/package-project.sh [out.zip]`

Before sharing, **run the generators once** (open the project), so the `Data/` assets, the scene and their `.meta` files exist and the recipient can press Play immediately. Then test the ZIP: unzip it into a fresh folder, open it, check for 0 errors, run the checklist rows 3–4.

### 5.4 Leaving out licensed assets

Delete or move `Assets/ThirdParty/<Vendor>` before exporting, or export from a branch without them. The project still compiles because nothing in `_Project` depends on paid packages. Recipients import their own copies following section 1.6.

### 5.5 `README.txt` template

The repository root contains `README.txt`, which ships inside the ZIP. Edit the name, date and contact.

---

## 6. Dependencies

### 6.1 UPM packages (`Packages/manifest.json`, exact versions for 6000.3.29f1)

| Package | Version | Used for |
|---|---|---|
| com.unity.render-pipelines.universal | **17.3.0** | Rendering; decals; pulls in com.unity.shadergraph 17.3.0 |
| com.unity.visualeffectgraph | **17.3.0** | GPU blood and gore particles (system 3) |
| com.unity.inputsystem | **1.20.1** | Player input (sandbox uses it when enabled) |
| com.unity.ai.navigation | **2.0.17** | NavMesh, dynamic obstacles (system 6) |
| com.unity.animation.rigging | **1.4.1** | Procedural aim, limp and weapon IK (systems 4/5) |
| com.unity.cinemachine | **3.1.8** | Camera, impulse-based screen shake (system 8) |
| com.unity.timeline | **1.8.13** | Death and kill-cam sequences |
| com.unity.ugui | **2.0.0** | HUD (system 8) |
| com.unity.test-framework | **1.6.0** | EditMode/PlayMode tests |
| com.unity.memoryprofiler | **1.2.1** | GC and memory checks |
| com.unity.performance.profile-analyzer | **1.5.0** | Frame-time comparisons for the 30-ragdoll budget |
| com.unity.ide.visualstudio | **2.0.29** | VS integration |
| com.unity.ide.rider | **3.1.1** | Rider integration |
| com.unity.modules.* | **1.0.0** | ai, animation, assetbundle, audio, director, imageconversion, imgui, jsonserialize, particlesystem, physics, physics2d, screencapture, terrain, terrainphysics, ui, uielements, umbra, unitywebrequest (+assetbundle/audio/texture/www), vehicles, video, wind |

Transitive dependencies (shadergraph, burst, mathematics, collections, render-pipelines.core and others) are resolved by Unity and pinned in `Packages/packages-lock.json` after the first open. **Commit that lock file.**

Versions are the newest releases compatible with Unity 6000.3, checked against packages.unity.com and the 6000.3 manual on 2026-12-01. URP, VFX Graph, Shader Graph, uGUI and Test Framework are editor-locked core packages; the versions above are the ones 6000.3 ships.

### 6.2 Asset Store (optional; none required to compile or play)

| Asset | Publisher | Required? | System | Version imported |
|---|---|---|---|---|
| Odin Inspector and Serializer | Sirenix | No | Tooling | _record on import_ |
| Final IK | RootMotion | No (decided in system 2) | 2, 5 | _record on import_ |
| PuppetMaster | RootMotion | No (decided in system 2) | 2 | _record on import_ |
| Hot Reload for Unity | The Naughty Cult | No | Tooling | _record on import_ |

Asset Store packages aren't UPM-versioned, so record the version you import in this table. Use the newest release whose store page lists Unity 6.3 support.

### 6.3 Machine requirements
- **Editor:** Windows 10/11 64-bit, macOS (Apple silicon or Intel) or Ubuntu 22.04/24.04, as listed in Unity's [6000.3 system requirements](https://docs.unity3d.com/6000.3/Documentation/Manual/system-requirements.html). 16 GB RAM recommended; 10 GB free disk space for the Library.
- **Target GPU:** NVIDIA GTX 1060 6 GB / AMD RX 580 8 GB or better, DX11/DX12/Vulkan/Metal.

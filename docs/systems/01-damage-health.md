# 01 — Damage & Health System

Everything else (blood, ragdoll, AI, audio, animation, HUD) reacts to this system and never calls into it, except to deal damage.

Code: `Assets/_Project/Scripts/Damage` (assembly `Game.Damage`), event bus in `Assets/_Project/Scripts/Core` (`Game.Core`).
Tests: `Assets/_Project/Tests/EditMode` (run them from Unity's **Window → General → Test Runner → EditMode**).

## 1. Architecture

**Patterns**

| Pattern | Where | Why |
|---|---|---|
| Data-driven ScriptableObjects | `BodyDefinition`, `WoundProfile`, `DamageSettings`, `ArmorDefinition`, `DeathReactionTable` | Designers can tune everything without recompiling. One body asset is shared by all NPCs of that build. |
| Component-per-bone routing | `HitZone` on each ragdoll collider | A raycast hit goes straight to its region. It reuses the ragdoll's own capsules, so there are no extra hitbox colliders. |
| Pure function core | `DamageCalculator` (static, stateless) | Falloff, angle, armor and penetration math can be unit-tested without a scene. |
| Explicit state machine | `VitalState`: Alive → Incapacitated → Dying → Dead | Forward-only, except recovery from Incapacitated to Alive. Several escalations in one hit are reported as a single transition. |
| Batched ticking | `HealthTickSystem` (10 Hz, scaled time) | One loop instead of N `Update()` calls. Slow-mo also slows bleeding. |
| Typed struct event bus | `EventBus<T>` plus local C# events on `CharacterHealth` | No allocations and decoupled. Per-NPC listeners use the local event; managers use the global bus. |
| Deferred events | Inside `CharacterHealth.ApplyDamage` / `Simulate` | Listeners always see a fully updated character. Order: Damage → OrganDestroyed → ZoneStatusChanged → VitalStateChanged. |

**Class diagram**

```mermaid
classDiagram
    direction LR
    class IDamageable { <<interface>> +ApplyDamage(in DamageInfo) DamageResult }
    class HitZone { BodyRegion region; Rigidbody Body }
    class OrganVolume { OrganType organ; capsule localStart/End/radius }
    class CharacterHealth {
      +ApplyDamage(in DamageInfo, HitZone)
      +Simulate(dt)
      +GetLimbFunction(LimbGroup)
      +CaptureSnapshot()/RestoreSnapshot()
      event Damaged / VitalStateChanged / ZoneStatusChanged / OrganDestroyed
    }
    class DamageCalculator { <<static>> ComputeHit(); ResolveOrganHits() }
    class ArmorLoadout { TryGetArmor(); ApplyWear() }
    class DeathSequenceController { plays death anim → RagdollRequestEvent }
    class HealthTickSystem { <<static>> 10 Hz Simulate() }
    class BodyDefinition { <<SO>> zones, organs, blood, pain }
    class WoundProfile { <<SO>> falloff, penetration, bleed, burn, sever }
    class DamageSettings { <<SO>> WoundProfile per WoundType }
    class ArmorDefinition { <<SO>> coverage, rating, per-wound effectiveness }
    class DeathReactionTable { <<SO>> (state, region, wound) → anim + takeover }
    class EventBus~T~ { <<static>> Subscribe/Raise }

    IDamageable <|.. HitZone
    HitZone --> CharacterHealth : routes hit
    CharacterHealth --> DamageCalculator
    CharacterHealth --> ArmorLoadout
    CharacterHealth --> BodyDefinition
    CharacterHealth --> DamageSettings
    DamageSettings --> WoundProfile
    ArmorLoadout --> ArmorDefinition
    CharacterHealth o-- OrganVolume
    HealthTickSystem --> CharacterHealth : Simulate
    DeathSequenceController --> CharacterHealth : listens
    DeathSequenceController --> DeathReactionTable
    CharacterHealth ..> EventBus~T~ : raises
```

**Hit pipeline** (`CharacterHealth.ApplyDamage`)

1. **Weapon** raycasts, gets an `IDamageable` from the collider and builds a `DamageInfo` (amount, wound type, point, direction, normal, impulse, penetration power, distance and effective range, bleed multiplier).
2. **Distance falloff** comes from `WoundProfile.distanceFalloff`, evaluated at `distance / effectiveRange` (blast radius for explosives).
3. **Impact angle** is `cos(angle to normal)`, blended in by the profile's `angleSensitivity`. It scales both damage and penetration.
4. **Armor** covering the region:
   - A glancing puncture ricochets.
   - If penetration is at or below the armor's stopping power, the hit is stopped and turns into blunt trauma (`bluntTransfer`). That trauma reaches only half the normal depth and is scaled by `bluntTransfer`, so a stopped pistol round bruises but doesn't kill through a helmet.
   - Otherwise penetration is reduced and damage is partly absorbed.
   - Every hit wears down durability.
5. **Zone damage** is multiplied by the zone's `damageMultiplier`. Penetration is clamped to zone thickness, and anything left over is reported back as `RemainingPenetration` so the weapon can continue the trace (wall bang, or one bullet through two NPCs).
6. **Organs**: the wound channel (point → point + direction × depth) is tested against capsule `OrganVolume`s. These are pure math, not physics colliders. Blunt hits reach `traumaDepth` and deal a fraction of the damage. Explosives also roll random fragment hits.
7. **Secondary effects**:
   - external bleeding (ml/s) per zone
   - internal bleeding per damaged organ
   - burning (damage over time) for fire
   - pain
   - crippling at a health threshold
   - severing a limb plus everything below it, with heavy bleeding from the stump
8. **Vital state**:
   - instant death: brain, cervical spine, destroyed head, decapitation
   - Dying with a timer: heart, or a destroyed torso or neck zone
   - Incapacitated: thoracolumbar spine (paralysis), heavy pain, or 30% blood loss
   - Dead: 45% blood loss
9. **Events** fire (see section 5).

`Simulate(dt)` runs at 10 Hz. It drains blood (external bleeding clots exponentially; internal bleeding doesn't by default), applies burns, decays pain, counts down the Dying timer, and re-evaluates state. Corpses keep draining, so a blood pool can size itself from the remaining volume.

**Death states and animation.** `DeathSequenceController` picks the most specific entry from the `DeathReactionTable` for the vital state, region and wound type, with weighted random among ties. It crossfades to that Animator state, then raises `RagdollRequestEvent` according to the entry's takeover mode:
- `AfterDelay`: after a set delay
- `Immediate`: straight away (explosives)
- `OnDeath`: only when the character actually dies, so a dying NPC can keep crawling first

The request carries the last hit's body, point and impulse, so the ragdoll's first physics step applies them.

## 2. Code map

| File | Role |
|---|---|
| `Core/EventBus.cs` | `EventBus<T>`, `GameEventHandler<T>(in T)`, `EventBusRegistry` (clears on play-mode entry; safe with domain reload off) |
| `Damage/Data/DamageEnums.cs` | Regions, masks, wound/organ types, flags, distal/limb helpers |
| `Damage/Data/BodyDefinition.cs` | Zones, organs, blood and pain physiology; **Populate Human Defaults** context menu |
| `Damage/Data/WoundProfile.cs` | Per-wound behaviour; **Apply Defaults For Current Type** context menu |
| `Damage/Data/DamageSettings.cs` | Wound type → profile lookup |
| `Damage/Data/ArmorDefinition.cs`, `Runtime/ArmorLoadout.cs` | Armor data and worn armor with durability |
| `Damage/Data/DeathReactionTable.cs` | Death and dying animation selection |
| `Damage/Runtime/DamageInfo.cs` | `DamageInfo`, `DamageResult`, `IDamageable` |
| `Damage/Runtime/DamageEvents.cs` | `DamageEvent`, `VitalStateChangedEvent`, `ZoneStatusChangedEvent`, `OrganDestroyedEvent`, `RagdollRequestEvent`, `DeathCause` |
| `Damage/Runtime/DamageCalculator.cs` | Pure hit math and segment–capsule tests |
| `Damage/Runtime/CharacterHealth.cs` | Per-character state, state machine, events, save snapshot |
| `Damage/Runtime/HitZone.cs`, `OrganVolume.cs` | Per-bone routing and organ capsules |
| `Damage/Runtime/HealthTickSystem.cs` | Batched 10 Hz ticker |
| `Damage/Runtime/DeathSequenceController.cs` | Death animation to ragdoll hand-off |
| `Damage/Runtime/HealthSnapshot.cs` | `JsonUtility`-friendly checkpoint data |

**Dealing damage from a weapon:**

```csharp
if (Physics.Raycast(muzzle.position, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore)
    && hit.collider.TryGetComponent<IDamageable>(out var target))
{
    var info = DamageInfo.Create(weapon.damage, WoundType.Puncture, hit.point, dir, hit.normal);
    info.Impulse = weapon.impulse;
    info.PenetrationPower = weapon.penetration;
    info.Distance = hit.distance;
    info.EffectiveRange = weapon.effectiveRange;
    info.Instigator = owner;
    info.Source = weapon;
    var result = target.ApplyDamage(info);
    if (result.RemainingPenetration > 0f) { /* continue trace from the exit point */ }
}
```

**NPC prefab setup**

1. On the root, add `CharacterHealth` and assign a `BodyDefinition` and `DamageSettings`. Optionally add `ArmorLoadout` and `DeathSequenceController`.
2. On each ragdoll bone collider, add `HitZone` and set its region. Unity's Ragdoll Wizard gives about 11 bones. Add neck, hands and feet if you want those as separate zones. Otherwise map them to the nearest zone.
3. Add `OrganVolume`s on the head bone (brain), the chest bone (heart, both lungs, thoracic spine), the spine or hips bone (liver, lower thoracolumbar spine) and the neck bone (cervical spine). The gizmos show them when selected. Rough adult sizes in meters:

   | Organ | Radius | Shape |
   |---|---|---|
   | Brain | 0.07 | sphere |
   | Heart | 0.05 | sphere, slightly left of center |
   | Lungs | 0.06 | capsule, 0.15 long |
   | Liver | 0.07 | sphere, right side |
   | Spine | 0.025 | capsule along the bone, toward the back |

4. Create the assets from **Create → Game → Damage → …**. New assets come pre-filled with tuned defaults.

## 3. Asset recommendations

The damage model is custom by design. No Store package models organs, penetration and bleed-out at this level, and owning it keeps the data model the rest of the game builds on under your control.

- **Odin Inspector and Serializer** (Sirenix): table views for the zone and organ arrays, validation, and live tuning in play mode. Optional; the code works with the default inspector.
- **Hot Reload for Unity**: fast iteration while tuning wound profiles.
- **Unity Test Framework** (`com.unity.test-framework`): included in Unity templates. Runs the EditMode tests here.
- **Profiler, Memory Profiler and Profile Analyzer** (Unity packages): use these to confirm the zero-allocation hit path stays that way.
- **PuppetMaster** (RootMotion): the likely choice for system 2. `HitZone` goes directly on its muscle colliders, and `RagdollRequestEvent` / `DamageEvent.Impulse` map onto its pin weights and muscle impulses.
- Alternative bus: **Soap – ScriptableObject Architecture Pattern** if designers want to wire events in the inspector. The struct bus here stays the hot path; SO channels suit low-frequency gameplay events.

## 4. Performance budget

| Cost | Estimate | Notes |
|---|---|---|
| One hit (`ApplyDamage`) | ~2–5 µs | 1 armor lookup, ≤ about 5 segment–capsule tests, struct events, **0 B GC** (delegates are cached and events are passed by `in`) |
| 100 hits in one frame (shotgun volley on a crowd) | < 0.5 ms | Listener cost dominates (blood/audio). Those systems must pool and rate-limit, not this one. |
| Physiology tick | ~0.3 µs per NPC per tick at 10 Hz | 100 NPCs ≈ 0.003 ms per frame on average |
| Memory per NPC | about 0.6 KB of runtime arrays plus 2 small event buffers | All allocated once in `EnsureInitialized`, then reused through pooling (`ResetHealth`) |
| Physics | **0 extra colliders** | Hit zones are the ragdoll colliders; organs are math only |

**Scaling.**
- Keep `broadcastGlobally` on, but give per-NPC listeners (ragdoll, animator, NPC AI brain) the local events so global listeners stay few.
- Raise `HealthTickSystem.TickInterval` to 0.2 s if you ever reach several hundred NPCs.
- Pooled NPCs call `ResetHealth()`, `ArmorLoadout.RestoreDurability()` and `DeathSequenceController.ResetSequence()`.

## 5. Integration points

| Event / API | Consumer | Uses |
|---|---|---|
| `DamageEvent` (global) | **Blood (3)** | `Point`, `Normal`, `Direction`, `WoundType`, `Region`, `BleedRateAdded` → spray size; `Flags.Headshot` → big spray; `CorpseHit` still bleeds |
| `DamageEvent` (local) | **Ragdoll (2)** | `HitBody.AddForceAtPosition(Impulse, Point, ForceMode.Impulse)`. Region picks the hit reaction: head snaps back, leg staggers, chest pushes the whole body. |
| `DamageEvent` (global) | **Audio (7)** | Wound type, region and distance select flesh/bone/armor impact sounds; `ArmorBlocked` / `Ricochet` select metal |
| `DamageEvent` (local) | **AI (6)** | `Instigator` and `-Direction`: turn toward the shooter. `Pain01` drives the pain response. |
| `DamageEvent` (target is player) | **HUD (8)** | Vignette, screen shake, red flash; `Killed` triggers slow-mo |
| `ZoneStatusChangedEvent` | **Animation (5)**, **Weapons (4)**, **Gore (3)** | Crippled leg → limp/crawl blend through `GetLimbFunction`; crippled or severed weapon arm → drop weapon; `Severed` → spawn limb gib and stump VFX; `Burning` → fire VFX |
| `OrganDestroyedEvent` | **Gore (3)**, **Audio (7)** | Organ gibs, gurgle or death rattle |
| `VitalStateChangedEvent` | **AI (6)** group behaviour, **Audio (7)** death sounds, **DeathSequenceController** | Witnesses panic or flee when `Current == Dead` |
| `RagdollRequestEvent` | **Ragdoll (2)** | Blend to ragdoll and apply the carried impulse on the first physics step |
| `BloodVolume01`, `GetExternalBleedRate(region)` | **Blood (3)** | Drip rate and blood-pool growth |
| `CaptureSnapshot` / `RestoreSnapshot` | **Save (9)** | JSON checkpoint; restore is silent |
| `IDamageable` | **Destructibles / vehicles (2)** | Same interface, so weapons treat everything uniformly |

## 6. Known limits and next steps

- Organ placement is per prefab. A rig-builder editor tool (planned with system 2's ragdoll builder) will auto-place `HitZone`s and `OrganVolume`s from Humanoid bone mapping.
- Armor durability isn't in `HealthSnapshot` yet. That is deferred to the save system (9), which will snapshot `ArmorLoadout` alongside it.
- Damage over time (burns) doesn't raise `DamageEvent`, to avoid spamming 10 Hz events. Systems poll `ZoneStatus.Burning`.
- Note for system 10: Unity has no `Physics.QuoteFixedStep`. The physics step is `Time.fixedDeltaTime` (**Project Settings → Time → Fixed Timestep**). Solver iterations are `Physics.defaultSolverIterations` and per-body `Rigidbody.solverIterations`.

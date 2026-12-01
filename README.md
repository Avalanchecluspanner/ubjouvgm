# Physics-driven 3D action game (Unity 6 LTS)

A 3D action game built around visceral, physics-driven realism: per-body-part damage, an active ragdoll, blood and gore, and ballistics.

## Getting started

1. Install **Unity 6 LTS** with Unity Hub.
2. **Add project from disk** → select this repository folder. Unity generates `ProjectSettings/`, `Packages/` and `Library/` on first open. Commit `ProjectSettings/` and `Packages/` afterwards.
3. Run the tests from **Window → General → Test Runner → EditMode**.

## Layout

```
Assets/_Project/
  Scripts/Core/      Game.Core: event bus and shared infrastructure
  Scripts/Damage/    Game.Damage: damage and health system (Data/ ScriptableObjects, Runtime/ components)
  Tests/EditMode/    EditMode unit tests
docs/systems/        One design doc per system: architecture, assets, performance budget, integration
```

## Systems roadmap

| # | System | Status |
|---|---|---|
| 1 | Damage & Health | ✅ [docs](docs/systems/01-damage-health.md) |
| 2 | Ragdoll & Physics | next |
| 3 | Blood & Gore | |
| 4 | Weapons | |
| 5 | NPC Models, Rigging & Animation | |
| 6 | AI | |
| 7 | Audio | |
| 8 | UI / HUD | |
| 9 | General Architecture (bus ✅, pooling, save) | partial |
| 10 | Performance targets | |

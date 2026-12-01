# Physics-driven 3D action game (Unity 6 LTS)

A 3D action game built around visceral, physics-driven realism: per-body-part damage, an active ragdoll, blood and gore, and ballistics.

## Getting started

Full guide: **[docs/SETUP.md](docs/SETUP.md)**. It covers exact versions, project settings, test-scene assembly, data configuration, the Play Mode checklist, ZIP packaging and dependencies.

1. Install **Unity 6000.3.29f1** (Unity 6.3 LTS) with Unity Hub.
2. Create a project from the **Universal 3D** template, then copy this repository's `Assets/_Project`, `Packages/manifest.json`, `tools/` and `docs/` into it (SETUP §1.3).
3. Open it. The first open generates the data assets and the `TestRange` scene. Press **Play**.
4. Run the tests from **Window → General → Test Runner → EditMode**.
5. Share it with **Game → Package → Export Project ZIP…** or `tools/package-project.sh`.

## Layout

```
Assets/_Project/
  Scripts/Core/      Game.Core: event bus and shared infrastructure
  Scripts/Damage/    Game.Damage: damage and health system (Data/ ScriptableObjects, Runtime/ components)
  Scripts/Weapons/   Game.Weapons: WeaponProfile data, ballistic trace
  Scripts/Sandbox/   Game.Sandbox: test-range harness (placeholder player, blood, ragdoll)
  Editor/            Game.Editor: data and scene generators, ZIP exporter
  Tests/EditMode/    EditMode unit tests
docs/systems/        One design doc per system
tools/               Command-line packaging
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

=====================================================================
  <PROJECT NAME> — physics-driven action prototype
  Build date: <YYYY-MM-DD>        Contact: <name / email>
=====================================================================

WHAT THIS IS
  A Unity project. The test range shows per-body-part damage (organs,
  armor, bleeding, dismemberment), ballistic weapons, blood and ragdolls.

PREREQUISITES
  - Unity Hub 3.x
  - Unity Editor 6000.3.29f1 (Unity 6.3 LTS). Hub offers to install it
    when you open the project. Newer 6000.3.x patches also work.
    Hub modules: Windows Build Support (IL2CPP) for builds; Visual
    Studio 2022 or JetBrains Rider for code.
  - OS: Windows 10/11 64-bit, macOS, or Ubuntu 22.04/24.04
  - GPU: NVIDIA GTX 1060 6 GB / AMD RX 580 8 GB or better
    (DirectX 11/12, Vulkan or Metal)
  - 16 GB RAM recommended; about 10 GB free disk space (Unity rebuilds
    its Library cache on first open)

HOW TO OPEN
  1. Unzip. You get a single folder: <PROJECT NAME>/
  2. Unity Hub -> Projects -> Add -> "Add project from disk" -> pick that
     folder.
  3. Open it. The first import takes about 3-10 minutes (packages are
     downloaded and the Library is rebuilt). The Console must show
     0 errors.
  4. The TestRange scene opens automatically. If it doesn't:
     menu Game -> Setup -> 3. Open Test Scene.
  5. Press Play.

CONTROLS (test range)
  Left mouse   fire                 1-8   switch weapon
  WASD         move                 Q/E   down / up
  Shift        move faster          R     respawn all NPCs
  N            spawn an NPC         K     kill all NPCs (ragdoll test)
  Esc          free / lock cursor

  The top-left panel shows the last hit: body part, damage, organs hit,
  armor, and the target's live blood, pain and limb state.

TROUBLESHOOTING
  - Pink materials: the URP asset isn't assigned. Check Edit -> Project
    Settings -> Graphics / Quality -> Render Pipeline Asset.
  - Mouse or keys do nothing: click the Game view, then check
    Project Settings -> Player -> Active Input Handling = Both.
  - Missing scene or data: menu Game -> Setup -> 1, then 2.
  - Compile errors after a Unity upgrade: use 6000.3.x (see above).

NOT INCLUDED
  - Library/, Temp/, Logs/ (Unity regenerates them)
  - Paid Asset Store packages. If the project lists any as required in
    docs/SETUP.md section 6.2, import your own licensed copies.

More detail: docs/SETUP.md (setup, configuration, verification
checklist, packaging).

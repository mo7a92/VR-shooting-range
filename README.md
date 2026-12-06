# VR Shooting Range (Meta Quest 2) — university project

A standalone VR shooting-range simulator for the Meta Quest 2 built with **Unity 6.3 LTS**, **URP**,
**OpenXR** and the **XR Interaction Toolkit 3.3.2**: five lanes, three weapons (pistol, rifle, SMG) with
distinct handling, pooled projectiles with drop and time of flight, bullseye and moving/pop-up targets,
three play modes with world-space VR menus, teleport + snap-turn comfort locomotion.

The project was written in a cloud session and then verified with the real Unity 6000.3.27f1 editor in a
container: it imports and compiles, the generated scene/prefabs/settings are committed, EditMode (34) and
PlayMode (63) tests pass, and both a Quest 2 APK and a Windows x64 PCVR player build (`TEST_RESULTS.md`,
`FINAL_QA_REPORT.md`). Headset testing is still pending.

**V3 (PCVR + QA):** the same project runs on Windows through OpenXR (Meta Quest 2 via Virtual Desktop / VDXR or
SteamVR, Index/Vive/G2/WMR controllers bound), with a separate high-end graphics preset (HDR, 4-cascade soft shadows,
SSAO, ACES + bloom), a desktop spectator camera for OBS (first/third person, fixed tripod, 16:9, F1–F6), and an
automated test suite that drives the whole game through scripted XR interactors (weapons, hands, projectiles,
targets, modes, UI, stress and a full launch-to-restart session).

**V2 premium upgrade:** weapons have simulated weight and balance (inertia lag, sag, sway, two-point aiming with a
support hand, grip-dependent recoil and haptics), visible animated hands follow the controllers and snap to per-weapon
grip anchors, shell casings eject, and the range was rebuilt with CC0 PBR materials, booths, baffles and reverb.
Art is a mix of CC0 photoscanned/game-ready assets (Poly Haven, OpenGameArt), procedurally generated textures and synthesised
audio, all redistributable (`ASSET_CREDITS.md`). Screenshots: `Docs/Screenshots/final_v7` (before the overhaul: `before_v3`).

## Quick start (Windows)
1. Install Unity Hub + Unity 6.3 LTS with *Android Build Support, OpenJDK, Android SDK & NDK Tools*.
2. Clone this repo (branch `claude/determined-feynman-nc2t0l` or merged `main`), open the folder in Unity Hub.
3. Open `Assets/Scenes/ShootingRange.unity` (already generated); *VR Range → Validate Project* should be green.
4. *VR Range → Build → Build Quest 2 APK* (or `Tools\Windows\build_apk.ps1`), then
   `Tools\Windows\install_apk.ps1` with the Quest 2 connected in Developer Mode.

Full beginner steps: **`LOCAL_HANDOFF.md`**. Requirements: `PROJECT_SPEC.md`. Status: `PROJECT_PROGRESS.md`.
What was and was not tested: `TEST_RESULTS.md`.

## Repository layout
```
Assets/Scripts     runtime code (VRRange.Runtime): weapons, ballistics, targets, scoring, modes, UI, audio
Assets/Editor      generators + settings automation (VRRange.Editor), menu "VR Range"
Assets/Art, Audio  generated meshes/textures/signs/audio (+ generators in Tools/AssetGen)
Assets/Samples     XRI Starter Assets sample (official rig, input actions, locomotion)
Assets/Tests       EditMode unit tests (ballistics, scoring, grades)
Tools/Windows      PowerShell: run_setup, build_apk, install_apk, logcat
Tools/CloudCompileCheck  Roslyn-based compile validation used in the cloud (no Unity needed)
```

## Controls (Quest 2 Touch, also through Virtual Desktop / SteamVR on PC)
Grip = grab/drop weapon · Trigger = fire / press UI buttons · A/X = drop the magazine · B/Y = semi/auto (sniper: work the bolt) ·
Left stick = teleport · Right stick = snap turn.

- **0.5.0 armory wall:** every weapon hangs on the armory wall on the left (between the booths and the counter) above its
  name plate; a dropped weapon returns to its hook.
- **Manual reload (0.5.0 - 0.5.2):** A/X drops the magazine (it keeps its rounds). Take a fresh one from the tray on your
  shooting bench (a magazine for every weapon, refilled automatically) or grip the pouch on your hip, and push it up into
  the magwell; an amber ghost magazine shows where it goes as you bring it close. The hand holds it like a real reload
  (feed end up, nose forward). 0.5.2: the sniper has a detachable box magazine too; after loading an empty sniper, work
  the bolt (B/Y) to chamber a round.
- **0.5.1 ammo counter:** the counter on the weapon hides while you aim and shows when you lower or tilt the gun, after a
  reload, or when it is empty.
- **0.5.1 touch:** touch the booth tablet with your index fingertip (a free hand points when it comes near), or point the
  ray at it and pull the trigger.
- **Heavy weapons (0.5.0, 0.5.2):** the rifle, AKM and sniper fired one-handed are torn out of the hand after a short,
  unpredictable string of shots. Use both hands.
- **0.5.2 challenges:** the Challenges tablet page explains each difficulty: Accuracy targets at 5 / 10 / 15 m (Easy /
  Medium / Hard), Moving Targets faster, wider and quicker pop-ups, with a higher score multiplier.
- **0.5.0 booth tablets:** the tablet in each booth is the menu: Free Practice (target type, distance, motion, speed),
  Challenges, Results, Radio and Help.

- **Support hand:** grip the rifle's handguard or the front of the SMG with your other hand to steady it (two-point aim,
  less recoil). On the **pistol** the second hand cups the shooting hand; it steadies the gun and, if the shooting hand lets
  go, the pistol passes to it instead of dropping. Only the shooting hand's trigger fires.
- **Weight:** every weapon has it. One-handed, the rifle leans down, trails fast moves and climbs hard under auto fire;
  the SMG less so; the pistol stays quick with a little inertia. Two hands make each of them steady.
- **Floor height (PC runtimes):** rest a controller on the floor and click both thumbsticks for 1 s, or press
  PageUp / PageDown (±2 cm) and Home (reset) on the keyboard. The offset is remembered.

**Ballistics (real-world figures for the modelled guns):** pistol 9×19 mm 360 m/s · M4A1 5.56 mm 885 m/s, 800 rpm ·
Micro Uzi 9 mm 350 m/s, 1,200 rpm; gravity ×1 (drop at 25 m: ~2.4 cm pistol, ~4 mm rifle). Tunable on the assets in
`Assets/Settings/`.

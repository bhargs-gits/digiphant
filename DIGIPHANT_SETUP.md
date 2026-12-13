# DIGIPHANT_SETUP

Living record of the actual setup. Update after every change.

## Environment

| Item | Value |
| --- | --- |
| Machine | Apple Silicon Mac (M5), macOS |
| Unity | 6000.6.10f1 (reference: 6000.6.0f1) |
| Render pipeline | URP 17.6.0, Universal 3D template |
| Input | Input System 1.20.1 |
| Python | 3.12 to 3.14, picked by `setup_mac.sh` (reference: 3.14) |
| Tracking deps | mediapipe 0.10.35, opencv-contrib-python 4.14.0.94 (starter pins, unchanged) |
| Starter | https://github.com/kommanderpi/studentstarter, commit `4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f` |

## Layout

```
ABA_P2/          project root and git repo (bhargs-gits/digiphant)
  Assets/DigiPhant/          copied from starter with original .meta files (tracked)
  Assets/Elephant/           copied from starter by setup_mac.sh (ignored)
  Assets/StudentWork/        team scenes and scripts (tracked)
  DigiPhantStarter/          starter clone, pinned commit (ignored)
    Tracking/.venv/          Python env Unity launches (ignored)
  Recordings/                local recordings (ignored, upload to Drive)
```

Unity's launcher and recorder resolve `../DigiPhantStarter/Tracking/.venv/bin/python` from `Assets`, so the starter must stay at that path.

## Changes from the template and starter

- Project created from the Unity 6000.6.10f1 Universal 3D template; `productName` set to `ABA_P2`, new `productGUID`.
- `Assets/DigiPhant` and `DigiPhant.meta` copied unmodified. No metadata regenerated.
- Team scene `Assets/StudentWork/Scenes/ABA_P2.unity` is a byte copy of the reference scene with a new scene GUID. It is build scene 0; the reference scene is listed but disabled.
- `.gitignore`: Unity template plus the `STUDENT_GIT.md` entries.
- No changes to tracking code, mappings or calibration yet. Default 3-person roles apply.
- `.gitignore`: added `/Recordings/` (the recorder writes `../Recordings` from `Assets`, capital R; `/recordings/` alone misses it on case-sensitive file systems).
- Merged from Alex's local setup (2026-11-29), see "Savannah course" and "Camera permission" below:
  - `Assets/SavannahCourse/` + `.meta` imported unchanged from the starter at `4e6dab5`.
  - Course injected into the team scene; backup `Assets/StudentWork/Scenes/ABA_P2_BeforeSavannah.unity` (byte-identical to the scene before injection, which was itself a byte copy of the reference scene).
  - `Assets/StudentWork/Editor/CameraPermission.cs` added (editor-only).

## Run

1. `bash setup_mac.sh` (once per machine).
2. Open the project in Unity Hub, open the team scene, press Play. Unity starts the bridge and shows the preview.
3. Pick 3 people, Seated / upper body or Full body, then Camera. Click **Set neutral pose (10 seconds)** and hold still.
4. Stop Play to stop the bridge Unity started.
5. Recovery: wrong person on a part, use **Reassign people** then recalibrate. Drift, recalibrate. Emergency, turn off **Enable locomotion** or stop Play.

## Restore from a fresh checkout

Clone this repo, run `bash setup_mac.sh`. It clones the starter at the pinned commit, copies `Elephant/` and `Elephant.meta` into Assets without touching tracked files, builds the venv and checks the pose model and elephant checksums.

## Verification log

Static and automated (2026-11-28, Linux sandbox, fresh copy of this repo):
- `setup_mac.sh` ran end to end with Python 3.13: deps installed, `pip check` clean, MediaPipe 0.10.35 and OpenCV 4.14.0 import.
- Checksums: 97 files checked, 0 problems.
- Supplied Python tests: 11 passed.
- Every asset GUID referenced by the team scene resolves to a `.meta` in Assets (package GUIDs aside).

On Alex's Mac (2026-11-24, same Unity 6000.6.10f1 / URP 17.6, Python 3.12.13 venv, same starter commit; project was then named `DigitalTwin_TDF` and merged into this repo on 2026-11-29):
- Unity import and script compilation: no compile errors.
- Play launched the bridge; camera opened after the macOS permission fix below. Camera preview image itself not yet confirmed by eye.
- Unity lists camera 0 = MacBook Pro Camera, 1 = iPhone (Continuity Camera). Index 0 kept; if the preview shows the phone, set **DigiPhant Controls → DigiPhantCameraPreview → Camera Index** to 1.
- Savannah validation tokens all OK (see below).
- Supplied Python tests: 11 passed.

Not yet verified (needs the Mac, Unity and a camera):
- [ ] `setup_mac.sh` on the Mac itself
- [x] Unity import with no compile errors (Alex's Mac). Pink materials: not yet checked by eye
- [x] Play launches the bridge (Alex's Mac, after camera permission fix). Preview image: confirm by eye
- [ ] Test sliders move every body part
- [ ] Solo neutral calibration drives the elephant
- [ ] Three-person calibration and roles
- [ ] Short recording exports a playable MP4
- [x] Savannah course injected (DigiPhant > Savannah > Inject Course into Open Scene) as stand-in until the instructor course is supplied
- [ ] Course walked in Play mode (see boundary limitation)
- [ ] Merged project opened in Unity after the merge (scene, course and CameraPermission compile)

## Savannah course

- Source: `DigiPhantStarter/SavannahCourse` at starter commit `4e6dab5`, imported unchanged with all `.meta` files to `Assets/SavannahCourse` (no GUID collisions). Verified by the package on Unity 6000.6.3f1 + URP; compatible with 6000.6.10f1, no material changes.
- Integration point: the single `DigiPhant.DigiPhantLocomotion` in the scene; course anchored at its `travelRoot` (elephant start, origin). Adds root `Savannah Course [layout 4]`.
- Injected with **DigiPhant > Savannah > Inject Course into Open Scene**. Controls, mappings, camera, tracking and locomotion settings unchanged (diffed).
- Validation (Editor log): `SAVANNAH_BUNDLE_OK`, `SAVANNAH_VALIDATION_OK` (deterministic, seed 20261005, 18 trees, 4 landmarks, 144 units of route within a 60 x 60 stage), `SAVANNAH_SCENE_COPY_OK`, `SAVANNAH_INJECTION_OK`. Temporary validation folders removed by the tool.
- To swap in the instructor's course later: open the backup scene or delete the `Savannah Course [layout 4]` root object.

**Movement-boundary limitation (not changed, team decision):** `SAVANNAH_BOUNDARY_CHECK: existing travel radius is 15; reaching the full course may need 30.` The elephant is clamped within 15 units of its start, so the outer route and finish arch can't be reached. Option: set `DigiPhantLocomotion → Stage Radius` to 30 or more (0 = unlimited) in the team scene. Belongs to PRD Phase 2 locomotion tuning.

## Camera permission (macOS)

Symptom: Play launched the bridge, but it logged `OpenCV: not authorized to capture video (status 0)` and Unity never appeared under System Settings → Privacy & Security → Camera. Cause: macOS shows the camera prompt only when an app with UI opens a camera; the bridge is a windowless child process, so the request is silently dropped.

Fix: `Assets/StudentWork/Editor/CameraPermission.cs` opens a camera from Unity itself (WebCamTexture), which triggers the prompt for Unity. The bridge Unity launches then inherits that access. It asks once per editor session, and again whenever the bridge logs "not authorized" (in Play mode too). It keeps the camera open for up to 30 s so the prompt can be answered. Also available as menu **DigiPhant → Request Camera Permission (macOS)**.

Still "status 0" and no prompt ever appears (seen 2026-12-03 on Bhargavi's MacBook Air): the editor was opened from **Unity Hub**, so macOS treats the Hub as the app asking for the camera. The Hub has no camera usage text, so macOS can't prompt and never records an answer. Fix: quit Unity and open it directly, not from the Hub:

```sh
open -n -a /Applications/Unity/Hub/Editor/6000.6.10f1/Unity.app --args -projectPath "$PWD"
```

Run that from the project folder. After relaunching this way, Unity reported camera frames at once.

If access is ever revoked: `tccutil reset Camera com.unity3d.UnityEditor5.x`, reopen Unity, Allow.

## Circus performance scene (ABA_Circus)

- Performance scene: `Assets/StudentWork/Scenes/ABA_Circus.unity`, build scene 0 (since 2026-12-12; `ABA_P2` is kept but disabled). Course code, shaders and generated assets: `Assets/StudentWork/Courses/Circus/`.
- Roles (`CircusRoles`): P1 head tilt steers, P2 raised hand walks, P3 raised hand adds speed (trunk and web-tearing in the tunnels). Details in `Assets/StudentWork/Courses/Circus/README.md`.
- Tracking: `ABATracking/bridge_head_tilt.py` replaces the starter's `bridge.py` launch when present. It imports the instructor's bridge unchanged and changes only: head-tilt Lean channel, pose thresholds .4, per-section performer selection (P1 left to P3 right), mirrored preview.
- Python dependencies: none added. Uses the starter venv built by `setup_mac.sh` from `DigiPhantStarter/Tracking/requirements.txt` (starter commit `4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f`).
- Note: the Circus scene has `stageRadius: 0` (unlimited); `ABA_P2` has 30. The earlier radius-15 limitation applies to the Savannah stand-in only.
- Not done: MediaPipe tasks beyond pose, Teachable Machines.

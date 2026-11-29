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
Balexina_Digiphant/          project root and git repo (bhargs-gits/digiphant)
  Assets/DigiPhant/          copied from starter with original .meta files (tracked)
  Assets/Elephant/           copied from starter by setup_mac.sh (ignored)
  Assets/StudentWork/        team scenes and scripts (tracked)
  DigiPhantStarter/          starter clone, pinned commit (ignored)
    Tracking/.venv/          Python env Unity launches (ignored)
  Recordings/                local recordings (ignored, upload to Drive)
```

Unity's launcher and recorder resolve `../DigiPhantStarter/Tracking/.venv/bin/python` from `Assets`, so the starter must stay at that path.

## Changes from the template and starter

- Project created from the Unity 6000.6.10f1 Universal 3D template; `productName` set to `Balexina_Digiphant`, new `productGUID`.
- `Assets/DigiPhant` and `DigiPhant.meta` copied unmodified. No metadata regenerated.
- Team scene `Assets/StudentWork/Scenes/Balexina_Digiphant.unity` is a byte copy of the reference scene with a new scene GUID. It is build scene 0; the reference scene is listed but disabled.
- `.gitignore`: Unity template plus the `STUDENT_GIT.md` entries.
- No changes to tracking code, mappings or calibration yet. Default 3-person roles apply.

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

Not yet verified (needs the Mac, Unity and a camera):
- [ ] `setup_mac.sh` on the Mac itself
- [ ] Unity import with no compile errors or pink materials
- [ ] Play launches the bridge; camera preview appears (grant camera permission to Unity/Python)
- [ ] Test sliders move every body part
- [ ] Solo neutral calibration drives the elephant
- [ ] Three-person calibration and roles
- [ ] Short recording exports a playable MP4
- [ ] Savannah course injected (DigiPhant > Savannah > Inject Course into Open Scene) if the instructor course isn't supplied

# ABA_P2

TDF DesComp Project 2 (Digital Twins). Three people drive one rigged elephant through an obstacle course with webcam body tracking (MediaPipe) in Unity.

Team **ABA**: Bhargavi Gundla, Alex Vozar, Aslina Cheng.

## Get it running on your Mac

```sh
git clone https://github.com/bhargs-gits/digiphant.git ~/Projects/ABA_P2
cd ~/Projects/ABA_P2
bash setup_mac.sh
```

The script clones the instructor starter (pinned commit), restores the elephant assets, builds the Python tracking environment and runs the supplied checks. You need Python 3.12 to 3.14 installed.

Then: Unity Hub > Add > Add project from disk > this folder. Open with Unity **6000.6.10f1** (install it in Unity Hub > Installs if needed), open `Assets/StudentWork/Scenes/ABA_Circus` (the performance scene), press Play.

## Where things are

- `PRD.md`: what we are building and the phase plan. Give this to Claude Code.
- `DIGIPHANT_SETUP.md`: actual setup, versions, changes and test results.
- `Assets/StudentWork/`: our scenes and scripts.
- `Assets/DigiPhant/`: instructor reference integration. Don't edit the reference scene.
- `Assets/Elephant/`, `DigiPhantStarter/`: restored by `setup_mac.sh`, not tracked in git.
- Recordings go to the team Drive, not git.

Controls: `DigiPhantStarter/controls.md` after setup, or https://github.com/kommanderpi/studentstarter/blob/main/controls.md

## Submission links

- Performance video: **TODO: paste team Drive link** (recordings are not in git).
- Setup and verification record: [`DIGIPHANT_SETUP.md`](DIGIPHANT_SETUP.md)
- Plan: [`PRD.md`](PRD.md)
- Performance scene: `Assets/StudentWork/Scenes/ABA_Circus.unity` (build scene 0). Course docs: `Assets/StudentWork/Courses/Circus/README.md`.
- Modified Python: `ABATracking/bridge_head_tilt.py`. It imports the instructor's `bridge.py` unchanged and adds no dependencies; it runs in the starter's venv built by `setup_mac.sh` from the pinned `DigiPhantStarter/Tracking/requirements.txt` (starter commit `4e6dab5`). Unity launches it automatically when present.
- Heavy assets (elephant, pose model) are not in git; `setup_mac.sh` restores them from the pinned starter commit.

## Group reflection

**Tested improvement:** We split the camera picture into fixed left, middle and right sections, one per performer (P1, P2, P3), instead of following people around. Whoever sits in a section is that performer, so nobody gets swapped when they move or cross a line. We tested it with three performers at the camera.

**Remaining limitation:** OpenCV on macOS only gives a 640 x 480 camera picture, so with three people the performers must sit about 2 m back with gaps between them, faces lit from the front, and keep raised hands in frame. Tracking is less reliable otherwise. We also did not add a MediaPipe task beyond pose or a Teachable Machines model.

# ABA_P2

TDF DesComp Project 2 (Digital Twins). Three people drive one rigged elephant through an obstacle course with webcam body tracking (MediaPipe) in Unity.

Team: Bhargavi Gundla, Alex Vozar, Aslina Cheng.

## Get it running on your Mac

```sh
git clone https://github.com/bhargs-gits/digiphant.git ~/Projects/ABA_P2
cd ~/Projects/ABA_P2
bash setup_mac.sh
```

The script clones the instructor starter (pinned commit), restores the elephant assets, builds the Python tracking environment and runs the supplied checks. You need Python 3.12 to 3.14 installed.

Then: Unity Hub > Add > Add project from disk > this folder. Open with Unity **6000.6.10f1** (install it in Unity Hub > Installs if needed), open `Assets/StudentWork/Scenes/ABA_P2`, press Play.

## Where things are

- `PRD.md`: what we are building and the phase plan. Give this to Claude Code.
- `DIGIPHANT_SETUP.md`: actual setup, versions, changes and test results.
- `Assets/StudentWork/`: our scenes and scripts.
- `Assets/DigiPhant/`: instructor reference integration. Don't edit the reference scene.
- `Assets/Elephant/`, `DigiPhantStarter/`: restored by `setup_mac.sh`, not tracked in git.
- Recordings go to the team Drive, not git.

Controls: `DigiPhantStarter/controls.md` after setup, or https://github.com/kommanderpi/studentstarter/blob/main/controls.md

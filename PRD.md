# Digiphant PRD

Team: Balexina (Bhargavi Gundla, Alex Vozar, Aslina Cheng)
Course: TDF DesComp Project 2, Digital Twins (instructor: Joris Komen)
Critique: Tue Dec 8, 2026. Studio work sessions: Tue Dec 1, Thu Dec 3.
Repo: https://github.com/bhargs-gits/digiphant

## 1. What we are building

A live, three-person performance in which our bodies drive a rigged elephant (its digital twin) through an obstacle course in Unity. Webcam tracking (Google MediaPipe) turns each performer's movement into control signals. Each of the three of us controls a distinct part of the elephant for the entire run. The piece is judged live at critique and by a recorded performance video.

## 2. Instructor requirements (non-negotiable)

1. All three performers are actively controlling some part of the elephant the whole time it runs. Nobody is idle or "on standby".
2. Use MediaPipe vision tasks beyond the bundled pose model, chosen deliberately. Different CV models fit different signals; justify each choice.
3. Navigate the procedurally generated obstacle course supplied by the instructor team.
4. Integrate a Teachable Machines model.
5. Do not hand-author animations. The agent builds animation and procedural motion.
6. Record a performance video and keep it on the team Drive, not in git.

## 3. Starting point

- Unity project `Balexina_Digiphant`: Unity 6000.6.10f1, Universal 3D (URP), Apple Silicon Mac. Reference environment was 6000.6.0f1 with Python 3.14.
- Already done (see `DIGIPHANT_SETUP.md`): starter pinned at commit 4e6dab5, `Assets/DigiPhant` imported, team scene `Assets/StudentWork/Scenes/Balexina_Digiphant.unity` set as the first build scene, `.gitignore` per `STUDENT_GIT.md`, and `setup_mac.sh` which restores the elephant and builds the tracking venv.
- Instructor starter kit: https://github.com/kommanderpi/studentstarter. Not yet cloned.
  - Provides the rigged elephant (`Elephant/`), reference scene, receiver, calibration, mapping, rig control and locomotion (`DigiPhant/`), the Python MediaPipe bridge (`Tracking/bridge.py`, local UDP to Unity), recording tools, and an optional static `SavannahCourse/`.
  - Read in this order: `README.md`, `AGENT_SETUP.md`, `INTEGRATION.md`, `controls.md`, `RECORDING.md`, `STUDENT_GIT.md`.
- Default 3-person roles in the starter:
  - P1: front legs, travel, steering
  - P2: rear legs, tail
  - P3: head, ears, trunk

## 4. Phases

Do one phase at a time. At the end of each phase, stop, report what works and what was verified, and wait for a go-ahead.

### Phase 0: Finish setup and verify
- If `DigiPhantStarter/` or `Assets/Elephant/` is missing, run `bash setup_mac.sh` from the project root.
- Open the project in Unity, let it import, open `Assets/StudentWork/Scenes/Balexina_Digiphant.unity`. Never edit `Assets/DigiPhant/Scenes/DigiPhant.unity`; it is the recoverable reference.
- New scripts go in `Assets/StudentWork/Scripts`. Do not create duplicate class names with `Assets/DigiPhant`.
- Verify and record in `DIGIPHANT_SETUP.md`: no compile errors, no pink materials, Play launches the bridge and shows the preview, test sliders move every part, solo neutral calibration drives the elephant, a short recording exports a playable MP4.
- Done when all of the above are recorded as observed, not assumed.

### Phase 1: Three-person baseline
- Set performer count to 3 and confirm the default roles work in Seated / upper body mode (we will likely perform seated or close to the camera).
- Done when: three people calibrate together and each can move their parts independently without crosstalk.

### Phase 2: Obstacle course
- Bring in the instructor's procedurally generated course. If it has not arrived, use `SavannahCourse/` via its injection tool as a stand-in, and keep the course swappable.
- Tune locomotion (speed, turn rate, dead zones, smoothing) so the course is completable by P1 without frustration.
- Done when: the team completes one full run of the course.

### Phase 3: Make every role active the whole time
The starter's split leaves P2 and P3 with little to do while the elephant walks. Redesign so each role has a continuous job tied to the course. Proposed direction (team to confirm, see section 6):
- P1, the driver: travel and steering via pose. Owns getting through the course.
- P2, the body: legs and gait. Leg lifts are required to step over low obstacles; tail balances on narrow sections.
- P3, the head: head, ears, trunk via additional MediaPipe tasks. Trunk clears, grabs, or pushes obstacles; ears and head react and steer gaze.
- Course or game logic should require each role (for example: obstacles that only clear with a trunk action, gaps that need leg lifts). Agent may add these obstacles and triggers if the supplied course lacks them.
- Done when: in a recorded run, every performer's input changes the elephant's state at least every few seconds.

### Phase 4: Additional MediaPipe tasks
- Add at least one MediaPipe vision task beyond pose. Candidates:
  - Face Landmarker, for P3 head turn and ear flaps from facial movement
  - Hand Landmarker or Gesture Recognizer, for discrete trunk actions
- Extend `bridge.py` in our own copy or a patch (never push to the instructor repo). Add new signals to the UDP message following `INTEGRATION.md` conventions, and map them in Unity.
- Document in `DIGIPHANT_SETUP.md` which task feeds which control, and why that model fits.
- Done when: the new task runs live alongside pose without dropping preview frame rate noticeably.

### Phase 5: Teachable Machines
- Train or import a Teachable Machines model for discrete "tricks" that continuous tracking handles poorly (for example: trumpet, kneel, spray water). Bhargavi has prior Teachable Machines pose-classifier experience.
- Run it locally, send its class plus confidence to Unity, and trigger a procedural or agent-built animation with a confidence threshold and cooldown.
- Done when: each trained class reliably triggers its action during a live run.

### Phase 6: Polish, record, submit
- Agent-generated animations for tricks and reactions; no hand keyframing.
- On-screen HUD: role labels per performer, course progress, current action.
- Record a performance per `RECORDING.md`; save MP4 to team Drive.
- Prepare the repo per `STUDENT_GIT.md`: include scenes, adapted scripts, metadata, package config, setup guide; exclude supplied heavy assets, models, venvs, recordings, `Library/`, `Logs/`, `UserSettings/`.

## 5. Rules for the agent

- Preserve existing work. Never delete or overwrite the instructor reference scene or starter files; copy and adapt.
- All mapping changes go through the DigiPhant Controls inspector settings or a config asset so roles can be swapped without code changes.
- Test one change at a time. After each change, say how you verified it and what still needs a human (camera permission, performing movements, opening the editor).
- Keep `DIGIPHANT_SETUP.md` current after every phase.
- Commit at the end of each phase with a clear message. Do not push until asked.
- Flag, do not silently fix, anything that contradicts this PRD or the starter docs.

## 6. Open decisions (team, before Phase 3)

1. Final role split: confirm or change the proposal in Phase 3. Note who is P1, P2, P3 by seat position (left to right in the unmirrored image).
2. Seated or full body for the performance.
3. Which extra MediaPipe task(s) and which controls they own.
4. Teachable Machines classes and what each triggers.
5. Team name is a placeholder: "Balexina" (Bhargavi + Alex + Aslina). Rename only if the team wants; it touches the folder, `productName` and the scene name.

## 7. Success at critique

- Three people visibly performing the elephant together for the full run.
- The elephant completes the supplied course.
- Each CV model choice can be explained in one sentence.
- A clean recorded MP4 on Drive and a repo a classmate could set up from `DIGIPHANT_SETUP.md`.

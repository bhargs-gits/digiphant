#!/usr/bin/env bash
# Digiphant: one-time setup on a Mac (Apple Silicon).
# Run from anywhere:  bash setup_mac.sh
# Safe to re-run. It never overwrites existing work.
set -euo pipefail

STARTER_URL="https://github.com/kommanderpi/studentstarter.git"
STARTER_COMMIT="4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f"

cd "$(dirname "$0")"
ROOT="$(pwd)"
echo "Project root: $ROOT"
for d in Assets Packages ProjectSettings; do
  [ -d "$d" ] || { echo "Missing $d. Run this from the Unity project root."; exit 1; }
done

# 1. Instructor starter, pinned to the commit this project was built on.
if [ ! -d DigiPhantStarter/.git ]; then
  git clone "$STARTER_URL" DigiPhantStarter
fi
git -C DigiPhantStarter fetch --quiet origin || true
git -C DigiPhantStarter checkout --quiet "$STARTER_COMMIT"
echo "Starter at $(git -C DigiPhantStarter rev-parse --short HEAD)"

# 2. Elephant assets (ignored by git because they are large shared files).
if [ ! -e Assets/Elephant ] && [ ! -e Assets/Elephant.meta ]; then
  cp -R DigiPhantStarter/Elephant Assets/Elephant
  cp DigiPhantStarter/Elephant.meta Assets/Elephant.meta
  echo "Copied Elephant into Assets"
else
  echo "Assets/Elephant already present, left as is"
fi

# 3. Pick a Python. The starter was built with 3.14.
PY=""
for v in python3.14 python3.13 python3.12; do
  if command -v "$v" >/dev/null 2>&1; then PY="$(command -v "$v")"; break; fi
done
if [ -z "$PY" ]; then
  echo
  echo "No Python 3.12-3.14 found. Install Python 3.14 from https://www.python.org/downloads/macos/"
  echo "(or: brew install python@3.14), then run this script again."
  exit 1
fi
echo "Using $PY ($("$PY" --version))"

# 4. Tracking environment, exactly where Unity's launcher looks for it.
VENV=DigiPhantStarter/Tracking/.venv
if [ ! -x "$VENV/bin/python" ]; then
  "$PY" -m venv "$VENV"
fi
"$VENV/bin/python" -m pip install --upgrade pip --quiet
"$VENV/bin/python" -m pip install -r DigiPhantStarter/Tracking/requirements.txt
"$VENV/bin/python" -m pip check
"$VENV/bin/python" -c "import sys, cv2, mediapipe; print(sys.executable); print('MediaPipe', mediapipe.__version__, 'OpenCV', cv2.__version__)"

# 5. Checksums for the pose model and elephant files.
"$VENV/bin/python" - <<'EOF'
import hashlib, json, pathlib
sums = json.load(open("DigiPhantStarter/asset-checksums.json"))
bad = 0; checked = 0
for rel, want in sums.items():
    if rel.startswith("Elephant"):
        p = pathlib.Path("Assets") / rel
    elif rel.startswith("Tracking/") or rel.endswith(".task"):
        p = pathlib.Path("DigiPhantStarter") / rel
    else:
        continue
    if not p.exists():
        print("missing", p); bad += 1; continue
    checked += 1
    if hashlib.sha256(p.read_bytes()).hexdigest() != want:
        print("mismatch", p); bad += 1
print(f"checksums: {checked} checked, {bad} problems")
EOF

# 6. Supplied Python tests (do not test the camera or Unity).
"$VENV/bin/python" -m unittest discover -s DigiPhantStarter/Tracking -p 'test_*.py'

echo
echo "Done. Next:"
echo "  1. Unity Hub > Add > Add project from disk > choose: $ROOT"
echo "  2. Open with Unity 6000.6.x, wait for import."
echo "  3. Open Assets/StudentWork/Scenes/Balexina_Digiphant and press Play."
echo "Optional camera test outside Unity:"
echo "  $VENV/bin/python DigiPhantStarter/Tracking/bridge.py --people 1 --upper-body-only"

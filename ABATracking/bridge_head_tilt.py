"""ABA camera bridge: the instructor's DigiPhant bridge, with steering from a head tilt.

Everything is the instructor's DigiPhantStarter/Tracking/bridge.py (camera, MediaPipe pose model,
performer slots, preview, Unity messages) except:
  - The "Lean" channel is the tilt of the head (the line between the ears) instead of leaning the
    body or tilting the shoulders. It works the same in Full body and Seated / upper body modes.
  - MediaPipe's pose thresholds are a little lower (.4 instead of .5), so people further from the
    camera are found more often.
  - Performers are chosen by section, not followed around: the picture is split into side-by-side
    sections (P1 left, as seen in the mirrored preview), and whoever is in a section is that performer.
  - The preview it sends to Unity is mirrored, with the section lines and labels drawn on it.

The sign matches the original Lean: tilting your head to your own right gives a negative value,
like leaning to your right did. Unity subtracts the neutral pose as before.

Unity launches this script automatically when it exists (DigiPhantCameraPreview), using the
starter's Python environment and pose model, so nothing else needs installing.
Run by hand from this folder:  ../DigiPhantStarter/Tracking/.venv/bin/python bridge_head_tilt.py
"""
import math
from pathlib import Path
import sys

STARTER = Path(__file__).resolve().parent.parent / 'DigiPhantStarter' / 'Tracking'
sys.path.insert(0, str(STARTER))
import bridge  # noqa: E402  (the instructor's bridge)

LEAN = bridge.FEATURES.index('Lean')
# Ears (MediaPipe pose 7 = left ear, 8 = right ear), and the outer eye corners (3 left, 6 right)
# when the ears can't be seen well (hair, hats).
EARS = (7, 8)
EYES = (3, 6)
# A head tilt of about 20 degrees steers fully (the steering mapping clamps at 1).
TILT_GAIN = 1.8
# How sure the model must be of the ears (or eyes) to use the tilt.
HEAD_VISIBLE = .5
# MediaPipe's pose thresholds: the instructor's bridge uses .5. A little lower finds people sitting
# further from the camera (smaller in the picture) more often. The bridge still drops anyone whose
# shoulders (and hips in Full body) it isn't sure of.
POSE_CONFIDENCE = .4

_original_extract_features = bridge.extract_features


def head_tilt(landmarks):
    """Tilt of the head, and how sure the model is. Tilting to your own right is negative."""
    def quality(indices):
        return min(min(landmarks[i].visibility, landmarks[i].presence) for i in indices)
    best_value, best_quality = 0.0, 0.0
    for left, right in (EARS, EYES):
        q = quality((left, right))
        if q <= best_quality:
            continue
        l, r = landmarks[left], landmarks[right]
        width = max(math.dist((l.x, l.y), (r.x, r.y)), .01)
        best_value, best_quality = (l.y - r.y) / width * TILT_GAIN, q
    return max(-3.0, min(3.0, best_value)), best_quality


def extract_features(landmarks, upper_body_only=False):
    center, values, confidence = _original_extract_features(landmarks, upper_body_only)
    tilt, quality = head_tilt(landmarks)
    values = list(values)
    # The bridge also uses this channel's confidence to decide whether a person is in view at all,
    # so it keeps the body's confidence: losing sight of someone's head must never drop the person.
    # While the head can't be seen, the tilt reads level (no steering) instead.
    values[LEAN] = tilt if quality >= HEAD_VISIBLE else 0.0
    return center, values, confidence


bridge.extract_features = extract_features


# ---------------------------------------------------------------------------- sections
# The camera picture is split into side-by-side sections, one per performer. Seen in the mirrored
# preview (as the performers see themselves), P1 is the left section, P2 the next, and so on.
# Whoever is in a section is that performer: nobody has to be followed around the room, and
# nobody gets swapped. A person a little past a section's edge (SECTION_MARGIN of the picture
# width) keeps that section, so sitting on a line doesn't flicker between two performers.
# With two people in one section, the one nearer its middle (or where its performer last was) counts.
SECTION_MARGIN = .04
SLOT_COLORS = [(100, 230, 100), (255, 180, 80), (100, 160, 255), (220, 100, 230)]   # the bridge's, BGR
_section_count = 3


class SectionTracker:
    """Drop-in for the bridge's PerformerTracker: same assign/reset/positions, by section."""

    def __init__(self, count):
        if count not in (1, 2, 3, 4):
            raise ValueError("Choose 1, 2, 3, or 4 people")
        global _section_count
        _section_count = count
        self.count = count
        self.positions = []          # never None: the bridge then shows "n/N assigned", not "waiting"
        self.last = [None] * count   # where each performer was last seen (mirrored x)

    def reset(self):
        self.last = [None] * self.count

    def assign(self, centers):
        """{slot: index into centers}. Centres are the bridge's (unmirrored) picture coordinates."""
        width = 1 / self.count
        options = []
        for index, center in enumerate(centers):
            x = 1 - center[0]                 # as seen in the mirrored preview
            for slot in range(self.count):
                low, high = slot * width - SECTION_MARGIN, (slot + 1) * width + SECTION_MARGIN
                if low <= x <= high:
                    anchor = self.last[slot] if self.last[slot] is not None else (slot + .5) * width
                    options.append((abs(x - anchor), slot, index, x))
        result, used = {}, set()
        for _, slot, index, x in sorted(options):
            if slot + 1 in result or index in used:
                continue
            result[slot + 1] = index
            used.add(index)
            self.last[slot] = x
        return result


# The bridge draws its labels ("P1", the status line) on the camera picture before sending it.
# The preview is mirrored here, so text drawn before the flip would read backwards: labels are
# held back and drawn after the flip instead, at their mirrored place.
_held_texts, _frame_texts = [], []


def _install_mirrored_preview():
    import cv2
    put_text = cv2.putText
    status_origin = (12, 26)

    def hold_text(image, text, org, font, scale, color, thickness=1, line_type=cv2.LINE_8, *rest):
        global _held_texts, _frame_texts
        _frame_texts.append((text, tuple(org), font, scale, color, thickness, line_type))
        if tuple(org) == status_origin and color == (255, 255, 255):
            # The status line is the last text the bridge draws for a frame.
            _held_texts, _frame_texts = _frame_texts, []
        return image

    def encode_mirrored(frame, cv2_module):
        picture = cv2.flip(frame, 1)
        h, w = picture.shape[:2]
        line = max(1, round(w / 320))
        for k in range(1, _section_count):
            x = round(k * w / _section_count)
            cv2.line(picture, (x, 0), (x, h - 1), (20, 20, 20), line + 2, cv2.LINE_AA)
            cv2.line(picture, (x, 0), (x, h - 1), (235, 235, 235), line, cv2.LINE_AA)
        for slot in range(_section_count if _section_count > 1 else 0):
            label = f'P{slot + 1}'
            scale = max(.6, w / 900)
            (tw, th), _ = cv2.getTextSize(label, cv2.FONT_HERSHEY_SIMPLEX, scale, line + 1)
            x = round((slot + .5) * w / _section_count - tw / 2)
            put_text(picture, label, (x, h - 12), cv2.FONT_HERSHEY_SIMPLEX, scale, (20, 20, 20), line + 3, cv2.LINE_AA)
            put_text(picture, label, (x, h - 12), cv2.FONT_HERSHEY_SIMPLEX, scale, SLOT_COLORS[slot], line + 1, cv2.LINE_AA)
        for text, org, font, scale, color, thickness, line_type in _held_texts:
            if org == status_origin:
                put_text(picture, text, org, font, scale, color, thickness, line_type)
                continue
            (tw, _), _ = cv2.getTextSize(text, font, scale, thickness)
            put_text(picture, text, (w - 1 - org[0] - tw, org[1]), font, scale, color, thickness, line_type)
        return _encode_preview(picture, cv2_module)

    cv2.putText = hold_text
    bridge.encode_preview = encode_mirrored


_encode_preview = bridge.encode_preview
bridge.PerformerTracker = SectionTracker


def _install_pose_thresholds():
    from mediapipe.tasks.python import vision
    make_options = vision.PoseLandmarkerOptions

    def options(*args, **kwargs):
        for key in ('min_pose_detection_confidence', 'min_pose_presence_confidence', 'min_tracking_confidence'):
            if key in kwargs:
                kwargs[key] = min(kwargs[key], POSE_CONFIDENCE)
        return make_options(*args, **kwargs)

    vision.PoseLandmarkerOptions = options

# ---------------------------------------------------------------------------- one search per section
# MediaPipe shrinks the whole picture to a small square before looking for people, so three people
# side by side are tiny to it and it usually finds only one or two (and merges people who touch).
# Instead each section is searched on its own: the picture is cut into the same side-by-side strips
# the performers stand in (a little wider, so someone near a line isn't cut in half), each strip has
# its own pose model, and the bodies found are put back into whole-picture coordinates. A body only
# counts for the strip its shoulders are in, and if two strips find the same person near a line,
# the clearer one is kept. With 1 performer the picture is searched whole, as before.
SECTION_PADDING = .08        # extra width (of the whole picture) on each side of a strip
SECTION_POSES = 2            # bodies each strip's model may find (the tracker picks one per section)
DUPLICATE_DISTANCE = .05     # shoulder centres closer than this (picture width) are the same person


def _shoulder_x(landmarks):
    return (landmarks[11].x + landmarks[12].x) / 2


def _shoulder_quality(landmarks):
    return min(min(landmarks[i].visibility, landmarks[i].presence) for i in (11, 12))


class _Result:
    def __init__(self, pose_landmarks):
        self.pose_landmarks = pose_landmarks


class SectionDetector:
    """Stands in for the bridge's PoseLandmarker: the same detect_for_video, one model per strip."""

    def __init__(self, create, options, count):
        import dataclasses
        self.count = count
        strip_options = dataclasses.replace(options, num_poses=SECTION_POSES)
        self.models = [create(strip_options) for _ in range(count)]

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()

    def close(self):
        for model in self.models:
            model.close()

    def detect_for_video(self, image, timestamp):
        import mediapipe as mp
        import numpy as np
        picture = image.numpy_view()
        width = picture.shape[1]
        found = []
        for strip, model in enumerate(self.models):
            # Strips are in the camera's own (unmirrored) picture; the order doesn't matter here,
            # the SectionTracker decides who is P1, P2, ... from the positions.
            low, high = strip / self.count, (strip + 1) / self.count
            left = max(0, int((low - SECTION_PADDING) * width))
            right = min(width, int(round((high + SECTION_PADDING) * width)))
            crop = np.ascontiguousarray(picture[:, left:right])
            result = model.detect_for_video(mp.Image(image_format=mp.ImageFormat.SRGB, data=crop), timestamp)
            scale, offset = (right - left) / width, left / width
            for landmarks in result.pose_landmarks:
                for landmark in landmarks:
                    landmark.x = offset + landmark.x * scale
                x = _shoulder_x(landmarks)
                last = strip == self.count - 1
                if low <= x < high or (last and x <= high):
                    found.append(landmarks)
        # The same person found by two strips (standing on a line): keep the clearer one.
        found.sort(key=_shoulder_quality, reverse=True)
        kept = []
        for landmarks in found:
            if all(abs(_shoulder_x(landmarks) - _shoulder_x(k)) > DUPLICATE_DISTANCE for k in kept):
                kept.append(landmarks)
        return _Result(kept)


def _install_section_detection():
    from mediapipe.tasks.python import vision
    create = vision.PoseLandmarker.create_from_options

    def create_from_options(options):
        if _section_count <= 1:
            return create(options)
        return SectionDetector(create, options, _section_count)

    vision.PoseLandmarker.create_from_options = staticmethod(create_from_options)


if __name__ == '__main__':
    _install_pose_thresholds()
    _install_section_detection()
    _install_mirrored_preview()
    bridge.main()

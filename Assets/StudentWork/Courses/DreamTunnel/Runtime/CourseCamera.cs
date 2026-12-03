using System;
using UnityEngine;

namespace ABA.Tunnel
{
    /// <summary>
    /// Course camera: one shot per section, chosen by how far along the course (local Z) the
    /// elephant is, with a cut between shots. A "follow" shot moves with the elephant at a fixed
    /// offset (the tunnel view sits behind it, looking ahead); a fixed shot stays put in a room and
    /// turns to watch it.
    /// Runs after DigiPhant and CourseBounds. In this scene DigiPhantLocomotion.followElephant is
    /// off, so this is the only thing moving the camera.
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public class CourseCamera : MonoBehaviour
    {
        [Serializable]
        public class Shot
        {
            public string name;
            [Tooltip("Used while the elephant's local Z is within this range.")]
            public float zMin, zMax;
            [Tooltip("On: position is an offset from the elephant. Off: position is a fixed point in the course.")]
            public bool follow;
            public Vector3 position;
            [Tooltip("Fixed shots only: how much the camera slides sideways with the elephant (0-1).")]
            [Range(0, 1)] public float sideFollow = .2f;
            [Range(10, 90)] public float fieldOfView = 45;
            [Tooltip("Aim height as a fraction of the elephant's height.")]
            [Range(0, 1.5f)] public float lookHeight = .5f;
            [Tooltip("Follow shots only: how far behind the elephant the camera aims. Negative aims ahead of it.")]
            public float lookBehind = 8;
        }

        public Transform travelRoot;
        public Camera targetCamera;
        [Min(.1f)] public float elephantHeight = 4.5f;
        [Tooltip("How quickly fixed shots turn and slide to keep up with the elephant.")]
        [Min(0)] public float smoothing = 4;
        public Shot[] shots = Array.Empty<Shot>();

        public string CurrentShot => current >= 0 && current < shots.Length ? shots[current].name : "";
        int current = -1;

        void LateUpdate()
        {
            if (Application.isPlaying) Apply(false);
        }

        /// <summary>Jump straight to the correct shot for the elephant's current position.</summary>
        public void Snap() => Apply(true);

        void Apply(bool snap)
        {
            if (!travelRoot || !targetCamera || shots.Length == 0) return;
            Vector3 local = transform.InverseTransformPoint(travelRoot.position);
            int index = Pick(local.z);
            bool cut = snap || index != current;
            current = index;
            var shot = shots[index];

            Vector3 positionLocal, lookLocal;
            if (shot.follow)
            {
                positionLocal = local + shot.position;
                lookLocal = new Vector3(local.x, local.y + elephantHeight * shot.lookHeight, local.z - shot.lookBehind);
            }
            else
            {
                positionLocal = shot.position + new Vector3(local.x * shot.sideFollow, 0, 0);
                lookLocal = new Vector3(local.x, local.y + elephantHeight * shot.lookHeight, local.z);
            }
            Vector3 position = transform.TransformPoint(positionLocal);
            Quaternion rotation = Quaternion.LookRotation(transform.TransformPoint(lookLocal) - position, Vector3.up);
            var t = targetCamera.transform;
            if (cut || shot.follow)
            {
                t.SetPositionAndRotation(position, rotation);
                targetCamera.fieldOfView = shot.fieldOfView;
            }
            else
            {
                float blend = 1 - Mathf.Exp(-smoothing * Time.deltaTime);
                t.SetPositionAndRotation(Vector3.Lerp(t.position, position, blend), Quaternion.Slerp(t.rotation, rotation, blend));
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, shot.fieldOfView, blend);
            }
        }

        int Pick(float z)
        {
            for (int i = 0; i < shots.Length; i++)
                if (z >= shots[i].zMin && z < shots[i].zMax) return i;
            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < shots.Length; i++)
            {
                float d = Mathf.Min(Mathf.Abs(z - shots[i].zMin), Mathf.Abs(z - shots[i].zMax));
                if (d < best) { best = d; nearest = i; }
            }
            return nearest;
        }
    }
}

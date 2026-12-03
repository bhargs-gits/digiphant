using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The end of the course. When the elephant reaches the trigger (between the garden's eyes),
    /// the camera slowly rises straight overhead, looking down with the course's forward at the top
    /// of the screen, and the garden turns out to be an elephant's face. It stays up there while
    /// the elephant is in the garden and comes back down if it leaves.
    /// Runs after CircusCamera (and the tightrope's camera tilt) and overrides the camera while
    /// it's rising or up. Lives on the course object; positions are in course space.
    /// </summary>
    [DefaultExecutionOrder(1160)]
    public class GardenReveal : MonoBehaviour
    {
        public Transform travelRoot;
        public Camera targetCamera;
        [Tooltip("Course XZ centre of the trigger, and its radius.")]
        public Vector2 trigger;
        public float triggerRadius = 3;
        [Tooltip("Course XZ (x, z, width, depth): leaving it brings the camera back down.")]
        public Rect garden;
        [Tooltip("Course-space camera position at the top, looking straight down.")]
        public Vector3 overhead;
        [Min(.1f)] public float riseSeconds = 7;
        [Min(.1f)] public float returnSeconds = 2.5f;

        /// <summary>0 = normal camera, 1 = fully overhead.</summary>
        public float Progress { get; private set; }
        public bool Revealed { get; private set; }

        void LateUpdate()
        {
            if (!Application.isPlaying || !travelRoot || !targetCamera) return;
            Vector3 local = transform.InverseTransformPoint(travelRoot.position);
            Vector2 p = new Vector2(local.x, local.z);
            if (!Revealed && Vector2.Distance(p, trigger) < triggerRadius) Revealed = true;
            if (Revealed && !garden.Contains(p)) Revealed = false;
            Progress = Mathf.MoveTowards(Progress, Revealed ? 1 : 0, Time.deltaTime / (Revealed ? riseSeconds : returnSeconds));
            Pose(Progress);
        }

        /// <summary>Drop straight back to the normal camera (for jumping the elephant elsewhere).</summary>
        public void Cancel()
        {
            Revealed = false;
            Progress = 0;
        }

        /// <summary>Put the camera part-way (0..1) from where CircusCamera left it to overhead.</summary>
        public void Pose(float progress)
        {
            if (progress <= 0 || !targetCamera) return;
            float e = progress * progress * progress * (progress * (progress * 6 - 15) + 10);   // smootherstep
            var cam = targetCamera.transform;
            Vector3 top = transform.TransformPoint(overhead);
            Quaternion down = transform.rotation * Quaternion.LookRotation(Vector3.down, Vector3.forward);
            // Rise and tip down faster than it travels, so it lifts off looking at the garden
            // before sliding over it.
            float lift = Mathf.Sin(e * Mathf.PI * .5f);
            Vector3 position = Vector3.Lerp(cam.position, top, e);
            position.y = Mathf.Lerp(cam.position.y, top.y, lift);
            cam.SetPositionAndRotation(position, Quaternion.Slerp(cam.rotation, down, lift));
        }
    }
}

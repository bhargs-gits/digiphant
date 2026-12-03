using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// A circus follow spot: stays at a fixed offset from the elephant (in the course's frame) and
    /// keeps pointing at it. Also runs in the editor so the scene view matches Play.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1080)]
    [RequireComponent(typeof(Light))]
    public class FollowSpot : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Course space: the parent's axes.")]
        public Vector3 offset = new Vector3(0, 13, -9);
        public float aimHeight = 2;
        [Tooltip("0 snaps; higher values trail behind a little, like a real operator.")]
        [Min(0)] public float lag = 6;
        [Tooltip("Course Z where the spot starts fading out (the target is leaving the tent), and where it's off.")]
        public float fadeFromZ = 1000, fadeToZ = 1001;

        [Min(0)] public float intensity = 300;

        Light spot;

        void LateUpdate() => Follow(!Application.isPlaying || lag <= 0 ? 1 : 1 - Mathf.Exp(-lag * Time.deltaTime));

        /// <summary>Jump straight to the target.</summary>
        public void Snap() => Follow(1);

        void Follow(float blend)
        {
            if (!target) return;
            Transform course = transform.parent;
            Vector3 aim = target.position + Vector3.up * aimHeight;
            Vector3 desired = aim + (course ? course.TransformVector(offset) : offset);
            if (!spot) spot = GetComponent<Light>();
            float z = course ? course.InverseTransformPoint(target.position).z : target.position.z;
            spot.intensity = intensity * (1 - Mathf.InverseLerp(fadeFromZ, fadeToZ, z));
            transform.position = Vector3.Lerp(transform.position, desired, blend);
            transform.rotation = Quaternion.LookRotation(aim - transform.position, Vector3.up);
        }
    }
}

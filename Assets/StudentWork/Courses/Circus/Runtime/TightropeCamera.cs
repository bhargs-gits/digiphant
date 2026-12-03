using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Runs after CircusCamera. While the elephant wobbles on the tightrope it tilts the horizon a
    /// little; when it falls, the camera stays where it was and watches it drop.
    /// </summary>
    [DefaultExecutionOrder(1150)]
    public class TightropeCamera : MonoBehaviour
    {
        public Tightrope tightrope;
        public CircusCamera director;
        [Tooltip("Aim height on the elephant while watching it fall.")]
        public float lookHeight = 2;
        float tilt;

        void LateUpdate()
        {
            if (!tightrope || !director || !director.targetCamera || !tightrope.travelRoot) return;
            var t = director.targetCamera.transform;
            float dt = Time.deltaTime;
            if (tightrope.Falling)
            {
                Vector3 target = tightrope.travelRoot.position + Vector3.up * lookHeight;
                t.position = tightrope.FallCameraPosition;
                t.rotation = Quaternion.LookRotation(target - t.position, Vector3.up);
                tilt = 0;
                return;
            }
            tilt = Mathf.Lerp(tilt, tightrope.CameraRoll, 1 - Mathf.Exp(-6 * dt));
            if (Mathf.Abs(tilt) > .01f) t.rotation *= Quaternion.Euler(0, 0, tilt);
        }
    }
}

using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The circus camera: always behind the elephant, with the style chosen by the region it's in
    /// (see <see cref="CircusPath"/>):
    ///   Axis:  behind along the region's forward direction (the rope and platforms), so drifting
    ///          off the centre line shows.
    ///   Route: behind along the tunnel's centre line, following its curve.
    ///   Chase: behind the elephant's own heading (open spaces).
    /// Moves smoothly between styles. Runs after CircusPath and the Tightrope.
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public class CircusCamera : MonoBehaviour
    {
        public CircusPath path;
        public Transform travelRoot;
        public Camera targetCamera;
        [Tooltip("How quickly the camera settles on its target (higher is tighter).")]
        [Min(.1f)] public float responsiveness = 10;
        [Tooltip("Chase camera: how quickly it swings round behind a turning elephant.")]
        [Min(.1f)] public float chaseTurn = 2.5f;

        float chaseHeading;
        CircusPath.Region routeRegion;
        float routeDirection;
        bool hasRouteDirection;
        bool hasHeading, hasPose;
        // Kept here rather than read back from the camera, because TightropeCamera tilts the
        // camera after this runs and the tilt must not feed back into the smoothing.
        Vector3 position;
        Quaternion rotation;

        void LateUpdate()
        {
            if (Application.isPlaying) Apply(false);
        }

        /// <summary>Jump straight to the right view for the elephant's current position.</summary>
        public void Snap() => Apply(true);

        void Apply(bool snap)
        {
            if (!path || !travelRoot || !targetCamera || path.regions.Length == 0) return;
            Transform course = path.transform;
            Vector3 local = course.InverseTransformPoint(travelRoot.position);
            Vector2 p = new Vector2(local.x, local.z);
            int index = path.Locate(p);
            if (index < 0) index = Mathf.Max(0, path.CurrentIndex);
            var r = path.regions[index];
            float yaw = Mathf.DeltaAngle(course.eulerAngles.y, travelRoot.eulerAngles.y);
            float dt = snap ? 1 : Time.deltaTime;

            // A fixed-heading chase region doesn't turn with the elephant (it eases onto the area's yaw).
            float heading = r.camera == CircusPath.CameraMode.Chase && r.fixedHeading ? r.yaw : yaw;
            if (!hasHeading || snap) { chaseHeading = heading; hasHeading = true; }
            chaseHeading = Mathf.LerpAngle(chaseHeading, heading, 1 - Mathf.Exp(-chaseTurn * dt));

            Vector2 cam, look;
            float raise = 0;
            switch (r.camera)
            {
                case CircusPath.CameraMode.Axis:
                {
                    Vector2 q = CircusPath.ToArea(r, p);
                    cam = CircusPath.FromArea(r, new Vector2(q.x * r.sideFollow, q.y - r.cameraBack));
                    look = CircusPath.FromArea(r, new Vector2(q.x, q.y + r.lookAhead));
                    chaseHeading = r.yaw;
                    break;
                }
                case CircusPath.CameraMode.Route:
                {
                    path.Project(r, p, out float s, out float d, out Vector2 tangent);
                    if (routeRegion != r || !hasRouteDirection || snap)
                    {
                        routeRegion = r;
                        routeDirection = Mathf.Abs(Mathf.DeltaAngle(yaw, CircusPath.Heading(tangent))) > 90 ? -1 : 1;
                        hasRouteDirection = true;
                    }
                    // Stay behind the way the elephant faces: backing up (or a nudge, or tracking
                    // jitter) mustn't swing the camera round in front of it. Only once it has clearly
                    // turned round (well past sideways, so a wobble near 90 degrees doesn't flip it) does
                    // the camera go to the other end.
                    else if (Mathf.Abs(Mathf.DeltaAngle(yaw, CircusPath.Heading(tangent * routeDirection))) > 120)
                        routeDirection = -routeDirection;
                    path.Sample(r, s - routeDirection * r.cameraBack, out Vector2 behind, out Vector2 tb);
                    path.Sample(r, s + routeDirection * r.lookAhead, out Vector2 ahead, out Vector2 ta);
                    cam = behind + CircusPath.Right(tb) * d * r.sideFollow;
                    look = ahead + CircusPath.Right(ta) * d * .5f;
                    chaseHeading = CircusPath.Heading(tangent * routeDirection);
                    break;
                }
                default:
                {
                    Vector2 dir = CircusPath.Dir(chaseHeading);
                    cam = p - dir * r.cameraBack;
                    look = p + dir * r.lookAhead;
                    if (r.cameraBounds.width > 0 && r.cameraBounds.height > 0)
                    {
                        // Kept in front of walls: what it loses in distance, it makes up in height.
                        Vector2 inside = new Vector2(Mathf.Clamp(cam.x, r.cameraBounds.xMin, r.cameraBounds.xMax),
                                                     Mathf.Clamp(cam.y, r.cameraBounds.yMin, r.cameraBounds.yMax));
                        raise = Vector2.Distance(cam, inside) * .45f;
                        cam = inside;
                    }
                    if (r.cameraKeepOut != null)
                        foreach (var box in r.cameraKeepOut)
                            if (Enters(p, cam, box, out float enter))
                            {
                                Vector2 pulled = Vector2.Lerp(p, cam, enter);
                                raise += Vector2.Distance(cam, pulled) * .45f;
                                cam = pulled;
                            }
                    break;
                }
            }

            Vector3 camWorld = course.TransformPoint(new Vector3(cam.x, local.y + r.cameraHeight + raise, cam.y));
            Vector3 lookWorld = course.TransformPoint(new Vector3(look.x, local.y + r.lookHeight, look.y));
            Quaternion desired = Quaternion.LookRotation(lookWorld - camWorld, Vector3.up);
            var t = targetCamera.transform;
            if (snap || !hasPose)
            {
                position = camWorld;
                rotation = desired;
                hasPose = true;
                targetCamera.fieldOfView = r.fieldOfView;
            }
            else
            {
                float blend = 1 - Mathf.Exp(-responsiveness * dt);
                position = Vector3.Lerp(position, camWorld, blend);
                rotation = Quaternion.Slerp(rotation, desired, blend);
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, r.fieldOfView, blend);
            }
            t.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// Where (0..1 along from -> to) the segment first enters the box, for a segment that starts
        /// outside it. False if it never does.
        /// </summary>
        static bool Enters(Vector2 from, Vector2 to, Rect box, out float enter)
        {
            enter = 0;
            if (box.Contains(from)) return false;
            float t0 = 0, t1 = 1;
            Vector2 d = to - from;
            for (int axis = 0; axis < 2; axis++)
            {
                float o = from[axis], v = d[axis];
                float lo = axis == 0 ? box.xMin : box.yMin, hi = axis == 0 ? box.xMax : box.yMax;
                if (Mathf.Abs(v) < 1e-6f) { if (o < lo || o > hi) return false; continue; }
                float a = (lo - o) / v, b = (hi - o) / v;
                if (a > b) (a, b) = (b, a);
                t0 = Mathf.Max(t0, a);
                t1 = Mathf.Min(t1, b);
                if (t0 > t1) return false;
            }
            enter = t0;
            return true;
        }
    }
}

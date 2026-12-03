using System;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Where the elephant can go in the circus course, and which camera to use there. All in this
    /// object's local space (the course), on the XZ plane.
    ///   Area:  a rectangle, optionally rotated (platforms, the rope, open spaces).
    ///   Route: a curved strip along a centre line (tunnels). Narrow at the doorways, wider inside.
    ///          The elephant is gently turned to follow the curve, so performers only need to walk.
    /// Funnels line the elephant up with a doorway or the rope when it walks toward one.
    /// DigiPhant moves the elephant in the controller's LateUpdate; this runs afterwards.
    /// It does not change any DigiPhant setting or mapping.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class CircusPath : MonoBehaviour
    {
        public enum Kind { Area, Route }
        public enum CameraMode { Axis, Route, Chase }

        [Serializable]
        public class Region
        {
            public string name;
            public Kind kind;

            [Header("Area")]
            public Vector2 center;
            [Tooltip("Degrees; the area's forward direction (0 = course +Z).")]
            public float yaw;
            public Vector2 halfSize = Vector2.one;

            [Header("Route")]
            public Vector2[] points = Array.Empty<Vector2>();
            [Tooltip("Half-width inside the tunnel (how far off the centre line the elephant can be).")]
            public float halfWidth = 1.5f;
            [Tooltip("Half-width at the doorways and outside the tunnel.")]
            public float doorHalfWidth = .7f;
            [Tooltip("Distance along the route where the tunnel starts and ends.")]
            public Vector2 tunnelSpan;
            [Tooltip("Length over which the route widens from the doorway to the tunnel.")]
            public float doorBlend = 5;
            [Tooltip("Degrees per second the elephant is turned to follow the route.")]
            public float autoAlign = 25;

            [Range(0, 180)] public float maxYaw = 180;

            [Header("Camera")]
            public CameraMode camera;
            public float cameraBack = 10, cameraHeight = 5.5f, lookAhead = 10, lookHeight = 1.3f;
            [Tooltip("Axis and Route cameras: how much the camera slides sideways with the elephant.")]
            [Range(0, 1)] public float sideFollow;
            [Range(10, 90)] public float fieldOfView = 55;
            [Tooltip("Chase camera: keep the camera inside this rectangle (course XZ: x, z, width, depth), e.g. in front of walls. Zero size = no limit.")]
            public Rect cameraBounds;
            [Tooltip("Chase mode: course XZ boxes the camera must stay out of (e.g. a greenhouse). It's pulled in toward the elephant, and up.")]
            public Rect[] cameraKeepOut;
            [Tooltip("Chase mode: the camera keeps looking along the area's yaw instead of swinging round behind the elephant when it turns. It still follows where the elephant goes.")]
            public bool fixedHeading;

            [NonSerialized] public float[] distance;

            public float Length => distance != null && distance.Length > 0 ? distance[distance.Length - 1] : 0;
        }

        [Serializable]
        public class Funnel
        {
            public string name;
            public Vector2 origin;
            [Tooltip("Degrees: the direction the elephant should end up facing.")]
            public float heading;
            public float length = 6, halfWidth = 4;
            public float pullSpeed = 1.2f, turnSpeed = 30;
            [Tooltip("Only guide the elephant while it's walking (so it doesn't slide while standing still).")]
            public bool whileWalking;
        }

        public Transform travelRoot;
        public Region[] regions = Array.Empty<Region>();
        public Funnel[] funnels = Array.Empty<Funnel>();
        [Tooltip("Round things the elephant can't walk through (trees): x, z, and radius including the elephant's own half-width.")]
        public Vector3[] obstacles = Array.Empty<Vector3>();

        [Serializable]
        public struct Wall
        {
            public Vector2 a, b;
            [Tooltip("How close the elephant's centre can get: half the wall's thickness plus the elephant's half-width.")]
            public float radius;
        }
        [Tooltip("Straight walls the elephant can't walk through (hedges, railings), as segments.")]
        public Wall[] walls = Array.Empty<Wall>();
        [Tooltip("Degrees per second used to ease the elephant back within a region's turn limit.")]
        public float yawCorrectionSpeed = 120;

        public int CurrentIndex { get; private set; } = -1;
        public Region Current => CurrentIndex >= 0 && CurrentIndex < regions.Length ? regions[CurrentIndex] : null;
        public string CurrentName => Current?.name ?? "";

        void OnEnable() => Prepare();
        void OnValidate() => Prepare();

        public void Prepare()
        {
            foreach (var r in regions)
            {
                if (r.kind != Kind.Route || r.points == null) continue;
                r.distance = new float[r.points.Length];
                for (int i = 1; i < r.points.Length; i++)
                    r.distance[i] = r.distance[i - 1] + Vector2.Distance(r.points[i], r.points[i - 1]);
            }
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !travelRoot || regions.Length == 0) return;
            float dt = Time.deltaTime;
            Vector3 local3 = transform.InverseTransformPoint(travelRoot.position);
            Vector2 p = new Vector2(local3.x, local3.z);
            float yaw = Mathf.DeltaAngle(transform.eulerAngles.y, travelRoot.eulerAngles.y);
            // How fast the elephant is walking (for funnels that only guide while walking).
            float walking = dt > 0 && hasLast ? Mathf.Clamp01((p - lastPoint).magnitude / dt / .6f) : 0;

            foreach (var f in funnels)
            {
                Vector2 dir = Dir(f.heading), right = Right(dir), rel = p - f.origin;
                float along = Vector2.Dot(rel, dir), across = Vector2.Dot(rel, right);
                if (along < 0 || along > f.length || Mathf.Abs(across) > f.halfWidth) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, f.heading)) >= 90) continue; // only when walking toward it
                float k = f.whileWalking ? walking : 1;
                across = Mathf.MoveTowards(across, 0, f.pullSpeed * k * dt);
                yaw = Mathf.MoveTowardsAngle(yaw, f.heading, f.turnSpeed * k * dt);
                p = f.origin + dir * along + right * across;
            }

            int inside = Locate(p);
            if (inside < 0)
            {
                float best = float.MaxValue;
                Vector2 bestPoint = p;
                for (int i = 0; i < regions.Length; i++)
                {
                    Vector2 c = Clamp(regions[i], p);
                    float d = (c - p).sqrMagnitude;
                    if (d < best) { best = d; bestPoint = c; inside = i; }
                }
                p = bestPoint;
            }
            // Twice, so being pushed off one obstacle into a neighbouring one gets resolved too.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var o in obstacles)
                {
                    Vector2 away = p - new Vector2(o.x, o.y);
                    if (away.sqrMagnitude < o.z * o.z)
                        p = new Vector2(o.x, o.y) + (away.sqrMagnitude > 1e-6f ? away.normalized : Vector2.right) * o.z;
                }
                foreach (var w in walls)
                {
                    Vector2 ab = w.b - w.a;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - w.a, ab) / ab.sqrMagnitude) : 0;
                    Vector2 closest = w.a + ab * t, away = p - closest;
                    if (away.sqrMagnitude < w.radius * w.radius)
                        p = closest + (away.sqrMagnitude > 1e-6f ? away.normalized : Right(ab.normalized)) * w.radius;
                }
            }
            CurrentIndex = inside;
            var region = regions[inside];

            float axis = Axis(region, p);
            // Routes can be walked either way: work relative to whichever direction the elephant faces.
            if (region.kind == Kind.Route && Mathf.Abs(Mathf.DeltaAngle(yaw, axis)) > 90) axis += 180;
            if (region.kind == Kind.Route && region.autoAlign > 0)
                yaw = Mathf.MoveTowardsAngle(yaw, axis, region.autoAlign * dt);
            float off = Mathf.DeltaAngle(axis, yaw);
            if (Mathf.Abs(off) > region.maxYaw)
                yaw = axis + Mathf.MoveTowards(off, Mathf.Sign(off) * region.maxYaw, yawCorrectionSpeed * dt);

            Vector3 world = transform.TransformPoint(new Vector3(p.x, local3.y, p.y));
            world.y = travelRoot.position.y;
            Vector3 euler = travelRoot.eulerAngles;
            travelRoot.SetPositionAndRotation(world, Quaternion.Euler(euler.x, transform.eulerAngles.y + yaw, euler.z));
            lastPoint = p;
            hasLast = true;
        }

        Vector2 lastPoint;
        bool hasLast;

        // ------------------------------------------------------------------ geometry

        /// <summary>First region (in list order) that contains the point, or -1.</summary>
        public int Locate(Vector2 p)
        {
            for (int i = 0; i < regions.Length; i++)
                if (Contains(regions[i], p)) return i;
            return -1;
        }

        public bool Contains(Region r, Vector2 p)
        {
            if (r.kind == Kind.Area)
            {
                Vector2 q = ToArea(r, p);
                return Mathf.Abs(q.x) <= r.halfSize.x && Mathf.Abs(q.y) <= r.halfSize.y;
            }
            Project(r, p, out float s, out float d, out _);
            return s >= 0 && s <= r.Length && Mathf.Abs(d) <= HalfWidth(r, s);
        }

        public Vector2 Clamp(Region r, Vector2 p)
        {
            if (r.kind == Kind.Area)
            {
                Vector2 q = ToArea(r, p);
                q = new Vector2(Mathf.Clamp(q.x, -r.halfSize.x, r.halfSize.x), Mathf.Clamp(q.y, -r.halfSize.y, r.halfSize.y));
                return FromArea(r, q);
            }
            Project(r, p, out float s, out float d, out _);
            s = Mathf.Clamp(s, 0, r.Length);
            float w = HalfWidth(r, s);
            Sample(r, s, out Vector2 point, out Vector2 tangent);
            return point + Right(tangent) * Mathf.Clamp(d, -w, w);
        }

        /// <summary>Forward direction (degrees) of a region at a point.</summary>
        public float Axis(Region r, Vector2 p)
        {
            if (r.kind == Kind.Area) return r.yaw;
            Project(r, p, out _, out _, out Vector2 tangent);
            return Heading(tangent);
        }

        public float HalfWidth(Region r, float s)
        {
            float into = Mathf.Min(s - r.tunnelSpan.x, r.tunnelSpan.y - s);
            if (into <= 0) return r.doorHalfWidth;
            float k = Mathf.Clamp01(into / Mathf.Max(.01f, r.doorBlend));
            return Mathf.Lerp(r.doorHalfWidth, r.halfWidth, k * k * (3 - 2 * k));
        }

        /// <summary>Nearest point on the route: distance along it, signed distance to its right, and its direction.</summary>
        public void Project(Region r, Vector2 p, out float s, out float d, out Vector2 tangent)
        {
            if (r.distance == null || r.distance.Length != r.points.Length) Prepare();
            s = 0; d = 0; tangent = Vector2.up;
            float best = float.MaxValue;
            var pts = r.points;
            for (int i = 1; i < pts.Length; i++)
            {
                Vector2 a = pts[i - 1], b = pts[i], ab = b - a;
                float len = ab.magnitude;
                if (len < 1e-5f) continue;
                Vector2 t = ab / len;
                float along = Mathf.Clamp(Vector2.Dot(p - a, t), 0, len);
                // Let the first and last segments run on past the ends, so "beyond the end" reads as s < 0 or s > length.
                if (i == 1) along = Mathf.Min(along, Vector2.Dot(p - a, t));
                if (i == pts.Length - 1) along = Mathf.Max(along, Vector2.Dot(p - a, t));
                Vector2 c = a + t * along;
                float dist = (p - c).sqrMagnitude;
                if (dist < best)
                {
                    best = dist;
                    s = r.distance[i - 1] + along;
                    d = Vector2.Dot(p - c, Right(t));
                    tangent = t;
                }
            }
        }

        /// <summary>Point and direction at a distance along a route (extends straight past either end).</summary>
        public void Sample(Region r, float s, out Vector2 point, out Vector2 tangent)
        {
            if (r.distance == null || r.distance.Length != r.points.Length) Prepare();
            var pts = r.points;
            int n = pts.Length;
            int i = 1;
            while (i < n - 1 && r.distance[i] < s) i++;
            Vector2 a = pts[i - 1], b = pts[i];
            float len = Mathf.Max(1e-5f, r.distance[i] - r.distance[i - 1]);
            tangent = (b - a) / len;
            point = a + tangent * (s - r.distance[i - 1]);
        }

        public static Vector2 ToArea(Region r, Vector2 p)
        {
            Vector2 rel = p - r.center, dir = Dir(r.yaw);
            return new Vector2(Vector2.Dot(rel, Right(dir)), Vector2.Dot(rel, dir));
        }

        public static Vector2 FromArea(Region r, Vector2 q)
        {
            Vector2 dir = Dir(r.yaw);
            return r.center + Right(dir) * q.x + dir * q.y;
        }

        public static Vector2 Dir(float yaw) => new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
        public static Vector2 Right(Vector2 dir) => new Vector2(dir.y, -dir.x);
        public static float Heading(Vector2 dir) => Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            foreach (var r in regions)
            {
                if (r.kind == Kind.Area)
                {
                    Gizmos.color = new Color(1, .5f, .9f, .9f);
                    Vector2 a = FromArea(r, new Vector2(-r.halfSize.x, -r.halfSize.y)), b = FromArea(r, new Vector2(r.halfSize.x, -r.halfSize.y));
                    Vector2 c = FromArea(r, new Vector2(r.halfSize.x, r.halfSize.y)), d = FromArea(r, new Vector2(-r.halfSize.x, r.halfSize.y));
                    Gizmos.DrawLine(V(a), V(b)); Gizmos.DrawLine(V(b), V(c)); Gizmos.DrawLine(V(c), V(d)); Gizmos.DrawLine(V(d), V(a));
                }
                else if (r.points != null)
                {
                    Gizmos.color = new Color(.4f, 1, .6f, .9f);
                    for (int i = 1; i < r.points.Length; i++) Gizmos.DrawLine(V(r.points[i - 1]), V(r.points[i]));
                }
            }
            Gizmos.color = new Color(.4f, .9f, 1, .6f);
            foreach (var f in funnels)
            {
                Vector2 dir = Dir(f.heading);
                Gizmos.DrawLine(V(f.origin), V(f.origin + dir * f.length));
            }
        }

        static Vector3 V(Vector2 p) => new Vector3(p.x, .1f, p.y);
    }
}

using System;
using UnityEngine;

namespace ABA.Tunnel
{
    /// <summary>
    /// Keeps the elephant inside the course: a union of rectangles in this object's local space
    /// (rooms, doorways, tunnel). DigiPhantLocomotion moves the travel root in the DigiPhant
    /// controller's LateUpdate; this runs afterwards. Funnels gently line the elephant up with a
    /// doorway when it is close, so performers don't need pixel-perfect steering.
    /// It does not change any DigiPhant setting or mapping.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class CourseBounds : MonoBehaviour
    {
        [Serializable]
        public class Zone
        {
            public string name;
            public float xMin = -1, xMax = 1, zMin = 0, zMax = 1;
            [Tooltip("Largest turn away from the course direction while in this zone. 180 = no limit.")]
            [Range(0, 180)] public float maxYaw = 180;
            public bool Contains(Vector3 p) => p.x >= xMin && p.x <= xMax && p.z >= zMin && p.z <= zMax;
            public Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, xMin, xMax), p.y, Mathf.Clamp(p.z, zMin, zMax));
        }

        [Serializable]
        public class Funnel
        {
            public string name;
            public float zMin, zMax;
            [Tooltip("Only pulls when the elephant is within this distance of the centre line.")]
            public float halfWidth = 4;
            public float pullSpeed = 1.2f;
            public float turnSpeed = 30;
        }

        public Transform travelRoot;
        public Zone[] zones = Array.Empty<Zone>();
        public Funnel[] funnels = Array.Empty<Funnel>();
        [Tooltip("Degrees per second used to ease the elephant back within a zone's turn limit.")]
        public float yawCorrectionSpeed = 120;

        public string CurrentZone { get; private set; } = "";

        void LateUpdate()
        {
            if (!Application.isPlaying || !travelRoot || zones.Length == 0) return;
            float dt = Time.deltaTime;
            Vector3 local = transform.InverseTransformPoint(travelRoot.position);
            float axisYaw = transform.eulerAngles.y;
            float yaw = Mathf.DeltaAngle(axisYaw, travelRoot.eulerAngles.y);

            foreach (var f in funnels)
                if (local.z >= f.zMin && local.z <= f.zMax && Mathf.Abs(local.x) <= f.halfWidth)
                {
                    local.x = Mathf.MoveTowards(local.x, 0, f.pullSpeed * dt);
                    yaw = Mathf.MoveTowards(yaw, 0, f.turnSpeed * dt);
                }

            Zone inside = null;
            foreach (var z in zones) if (z.Contains(local)) { inside = z; break; }
            if (inside == null)
            {
                float best = float.MaxValue;
                Vector3 bestPoint = local;
                foreach (var z in zones)
                {
                    Vector3 p = z.Clamp(local);
                    float d = (p - local).sqrMagnitude;
                    if (d < best) { best = d; bestPoint = p; inside = z; }
                }
                local = bestPoint;
            }
            CurrentZone = inside.name;

            if (Mathf.Abs(yaw) > inside.maxYaw)
                yaw = Mathf.MoveTowards(yaw, Mathf.Sign(yaw) * inside.maxYaw, yawCorrectionSpeed * dt);

            Vector3 world = transform.TransformPoint(local);
            world.y = travelRoot.position.y;
            Vector3 euler = travelRoot.eulerAngles;
            travelRoot.SetPositionAndRotation(world, Quaternion.Euler(euler.x, axisYaw + yaw, euler.z));
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1, .5f, .9f, .9f);
            foreach (var z in zones)
                Gizmos.DrawWireCube(new Vector3((z.xMin + z.xMax) * .5f, .05f, (z.zMin + z.zMax) * .5f),
                    new Vector3(z.xMax - z.xMin, 0, z.zMax - z.zMin));
            Gizmos.color = new Color(.4f, .9f, 1, .6f);
            foreach (var f in funnels)
                Gizmos.DrawWireCube(new Vector3(0, .1f, (f.zMin + f.zMax) * .5f), new Vector3(f.halfWidth * 2, 0, f.zMax - f.zMin));
        }
    }
}

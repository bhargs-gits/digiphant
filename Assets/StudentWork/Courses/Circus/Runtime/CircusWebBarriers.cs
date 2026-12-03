using System;
using System.Collections.Generic;
using DigiPhant;
using UnityEngine;
using UnityEngine.Rendering;

namespace ABA.Circus
{
    [DefaultExecutionOrder(1100)]
    public sealed class CircusWebBarriers : MonoBehaviour
    {
        const float SwingThreshold = .55f;
        const float SwingWindow = 2f;
        const int WebsPerChannel = 3;
        // Space left between the web and the elephant's nearest point when it's held there.
        const float Gap = .2f;   // the bounds are a little loose, so the real gap is about half a unit
        // How far back from the stopping point the trunk still tears the web.
        const float ListenSlack = 1.5f;
        // A tearing web keeps blocking until it's this far torn, so the elephant never walks through silk.
        const float TornEnough = .85f;

        /// <summary>
        /// Furthest the elephant's centre can be from a web while it still listens for the trunk
        /// (it's held at the web). <see cref="PerformerCues"/> uses it to tell the trunk person (P2) to lift the trunk.
        /// </summary>
        public static float ListenDistance { get; private set; } = 5.5f;

        sealed class Barrier
        {
            public CircusPath.Region route;
            public float distance;
            public float halfDepth;     // how far the web reaches either side of `distance`
            public int side;            // which side the elephant is on: -1 before the web, +1 past it
            public int previousSwingSide;
            public float previousSwingTime;
            public bool cleared;
            public GameObject web;
            public WebTear tear;

            /// <summary>Still in the way: standing, or torn but the silk hasn't pulled back to the walls yet.</summary>
            public bool Blocking => !cleared || tear && tear.Progress < TornEnough;
        }

        // Unity recompiling scripts during Play ("Recompile and Continue Playing") empties these
        // without calling Awake again, so Setup runs again whenever `ready` is false (see OnEnable).
        readonly List<Barrier> barriers = new List<Barrier>();
        bool ready;
        CircusPath path;
        BoneControl trunkControl;
        Material webMaterial;
        // From the elephant's centre (travel root) to the tip of its head and to its tail end.
        // Kept through a recompile, so they aren't measured again with the elephant mid-turn.
        [SerializeField, HideInInspector] float frontReach = 2.9f, backReach = 2.9f;
        [SerializeField, HideInInspector] bool measured;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void InstallInCircusScene()
        {
            if (!Application.isPlaying) return;
            foreach (var circusPath in FindObjectsByType<CircusPath>())
                if (circusPath && !circusPath.GetComponent<CircusWebBarriers>())
                    circusPath.gameObject.AddComponent<CircusWebBarriers>();
        }

        /// <summary>Where along a nasty route its webs hang (TunnelWebs keeps its veils clear of them).</summary>
        public static float[] GateDistances(CircusPath.Region route)
        {
            float firstGate = route.tunnelSpan.x + 1.5f;
            float lastGate = route.tunnelSpan.y - 1.5f;
            var gates = new float[WebsPerChannel];
            for (int webIndex = 0; webIndex < WebsPerChannel; webIndex++)
                gates[webIndex] = Mathf.Lerp(firstGate, lastGate, (webIndex + 1f) / (WebsPerChannel + 1f));
            return gates;
        }

        void OnEnable() => Setup();

        void Setup()
        {
            barriers.Clear();
            trunkControl = null;
            path = GetComponent<CircusPath>();
            if (!path || !path.travelRoot)
            {
                enabled = false;
                return;
            }
            ready = true;

            var controller = FindAnyObjectByType<DigiPhantController>();
            if (controller && controller.controls != null)
                foreach (var control in controller.controls)
                    if (control != null && control.label == "Trunk curl")
                    {
                        trunkControl = control;
                        break;
                    }

            if (trunkControl == null)
                Debug.LogError("Circus spider webs need a DigiPhant control labelled 'Trunk curl'.", this);

            if (!webMaterial) webMaterial = CreateWebMaterial();
            Bounds elephantBounds = GetElephantBounds();
            if (!measured) MeasureElephant(elephantBounds);
            measured = true;
            ListenDistance = Mathf.Max(frontReach, backReach) + TunnelWebs.BarrierHalfDepth + Gap + ListenSlack;
            foreach (var route in path.regions)
            {
                if (route.kind != CircusPath.Kind.Route ||
                    (route.name != "Nasty tunnel" && route.name != "Nasty connector"))
                    continue;

                // The tunnel's own silk (TunnelWebs) makes these thick tangles rather than flat webs.
                TunnelWebs silk = Array.Find(path.GetComponentsInChildren<TunnelWebs>(), w => w.regionName == route.name);
                path.Project(route, ToCoursePoint(), out float currentDistance, out _, out _);
                var gates = GateDistances(route);
                for (int webIndex = 0; webIndex < gates.Length; webIndex++)
                {
                    float gateDistance = gates[webIndex];
                    var barrier = new Barrier
                    {
                        route = route,
                        distance = gateDistance,
                        side = currentDistance >= gateDistance ? 1 : -1,
                    };
                    string webName = WebName(route, webIndex + 1);
                    // After a recompile in Play the webs are still there: take them back (torn or not)
                    // rather than hanging a second set.
                    Transform existing = transform.Find(webName);
                    if (existing)
                    {
                        barrier.web = existing.gameObject;
                        barrier.tear = barrier.web.GetComponent<WebTear>();
                        barrier.halfDepth = barrier.tear ? TunnelWebs.BarrierHalfDepth : 0;
                        barrier.cleared = barrier.tear ? barrier.tear.Torn : !barrier.web.activeSelf;
                    }
                    else
                    {
                        barrier.web = silk ? silk.BuildBarrier(transform, gateDistance, webIndex + 1) : null;
                        if (barrier.web) barrier.halfDepth = TunnelWebs.BarrierHalfDepth;
                        else barrier.web = BuildWeb(route, gateDistance, elephantBounds, webIndex + 1);
                        if (barrier.web) barrier.web.name = webName;
                        barrier.tear = barrier.web ? barrier.web.GetComponent<WebTear>() : null;
                    }
                    barriers.Add(barrier);
                }
            }

            if (barriers.Count == 0)
                Debug.LogWarning("No Nasty tunnel routes found for circus spider webs.", this);
        }

        /// <summary>Starts with "Spider Web" (PerformerCues looks for that), and is unique per route.</summary>
        static string WebName(CircusPath.Region route, int webIndex) => "Spider Web - " + route.name + " " + webIndex;

        void LateUpdate()
        {
            if (!ready) Setup();   // in case a recompile didn't call OnEnable
            if (!path || !path.travelRoot) return;
            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            Vector2 point = new Vector2(local.x, local.z);
            Vector3 forward3 = path.transform.InverseTransformDirection(path.travelRoot.forward);
            Vector2 facing = new Vector2(forward3.x, forward3.z);
            float value = trunkControl != null ? trunkControl.current : 0;
            int swingSide = Mathf.Abs(value) >= SwingThreshold ? Math.Sign(value) : 0;
            float now = Time.time;
            float longest = Mathf.Max(frontReach, backReach);

            foreach (var barrier in barriers)
            {
                if (!barrier.Blocking) continue;
                path.Project(barrier.route, point, out float distance, out float lateral, out _);
                float offset = distance - barrier.distance;

                // Which side of the web the elephant is on. Only decided well away from it, so being
                // held at the web (or a fast frame) can never flip it and let the elephant through.
                // A jump (restart, shortcut keys) lands far from any web, so it's picked up there.
                if (Mathf.Abs(offset) > barrier.halfDepth + Gap + longest + .75f)
                    barrier.side = offset >= 0 ? 1 : -1;

                bool anotherWebIsCloser = false;
                foreach (var other in barriers)
                    if (other != barrier && other.Blocking && other.route == barrier.route &&
                        Mathf.Abs(other.distance - distance) < Mathf.Abs(offset))
                    {
                        anotherWebIsCloser = true;
                        break;
                    }

                float corridorReach = Mathf.Max(barrier.route.halfWidth, barrier.route.doorHalfWidth) + longest + .5f;
                if (anotherWebIsCloser || Mathf.Abs(lateral) > corridorReach)
                {
                    barrier.previousSwingSide = 0;
                    continue;
                }

                // Keep the elephant's nearest point (its head, or its rump if it backs up) a little
                // short of the web's near side.
                path.Sample(barrier.route, barrier.distance, out _, out Vector2 tangent);
                bool headFirst = Vector2.Dot(facing, tangent) * -barrier.side > 0;
                float stop = barrier.halfDepth + Gap + (headFirst ? frontReach : backReach);
                if (offset * barrier.side < stop)
                {
                    path.Sample(barrier.route, barrier.distance + barrier.side * stop, out Vector2 center, out Vector2 along);
                    point = center + CircusPath.Right(along) * lateral;
                    distance = barrier.distance + barrier.side * stop;
                }

                if (!barrier.cleared)
                    ClearWithTrunkSwing(barrier, Mathf.Abs(distance - barrier.distance) <= stop + ListenSlack, swingSide, now);
            }

            Vector3 world = path.transform.TransformPoint(new Vector3(point.x, local.y, point.y));
            if ((world - path.travelRoot.position).sqrMagnitude > .000001f)
                path.travelRoot.position = world;
        }

        /// <summary>
        /// How far the elephant reaches in front of and behind its centre, along the way it faces.
        /// Measured once, standing still at the start, from its renderers' bounds.
        /// </summary>
        void MeasureElephant(Bounds bounds)
        {
            Transform root = path.travelRoot;
            float front = float.MinValue, back = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                float z = Vector3.Dot(corner - root.position, root.forward);
                front = Mathf.Max(front, z);
                back = Mathf.Min(back, z);
            }
            // Bounds of a turned elephant are boxier than the elephant; keep it sensible.
            frontReach = Mathf.Clamp(front, .8f, 6);
            backReach = Mathf.Clamp(-back, .8f, 6);
        }

        void ClearWithTrunkSwing(Barrier barrier, bool inReach, int swingSide, float now)
        {
            if (!inReach)
            {
                barrier.previousSwingSide = 0;
                return;
            }
            if (swingSide == 0)
            {
                if (barrier.previousSwingSide == 0) return;
                bool returnedWithinWindow = now - barrier.previousSwingTime <= SwingWindow;
                barrier.previousSwingSide = 0;
                if (returnedWithinWindow) ClearBarrier(barrier);
                return;
            }

            if (barrier.previousSwingSide == 0)
            {
                barrier.previousSwingSide = swingSide;
                barrier.previousSwingTime = now;
                return;
            }

            if (swingSide == barrier.previousSwingSide) return;
            bool completedSwing = now - barrier.previousSwingTime <= SwingWindow;
            barrier.previousSwingSide = swingSide;
            barrier.previousSwingTime = now;
            if (completedSwing) ClearBarrier(barrier);
        }

        void ClearBarrier(Barrier barrier)
        {
            barrier.cleared = true;
            // Tunnel silk tears back to the walls; the plain fallback web just goes.
            if (barrier.tear) barrier.tear.Tear();
            else if (barrier.web) barrier.web.SetActive(false);
            Debug.Log("Spider web cleared by trunk lift and return: " + barrier.route.name, this);
        }

        Vector2 ToCoursePoint()
        {
            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            return new Vector2(local.x, local.z);
        }

        Bounds GetElephantBounds()
        {
            var renderers = path.travelRoot.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return new Bounds(path.travelRoot.position + Vector3.up * 2, new Vector3(3, 4, 3));

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        GameObject BuildWeb(CircusPath.Region route, float distance, Bounds elephantBounds, int webIndex)
        {
            path.Sample(route, distance, out Vector2 routePoint, out Vector2 tangent2);
            Vector3 tangent = path.transform.TransformDirection(new Vector3(tangent2.x, 0, tangent2.y)).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, tangent).normalized;

            float halfWidth = Mathf.Max(route.halfWidth, route.doorHalfWidth) + .25f;
            float bottom = path.transform.InverseTransformPoint(new Vector3(0, elephantBounds.min.y, 0)).y + .1f;
            float height = Mathf.Max(elephantBounds.size.y * 1.45f, 4.5f);
            foreach (var tunnel in path.GetComponentsInChildren<ABA.Tunnel.DreamTunnel>())
            {
                if ((route.name == "Nasty tunnel" && tunnel.name == "Nasty Tunnel") ||
                    (route.name == "Nasty connector" && tunnel.name == "Nasty Connector"))
                {
                    bottom = tunnel.floorHeight + .1f;
                    height = Mathf.Max(elephantBounds.size.y * 1.25f,
                        tunnel.centerHeight + tunnel.radius * .82f - tunnel.floorHeight);
                    halfWidth = Mathf.Max(halfWidth, tunnel.endOpeningHalfWidth + .2f);
                    break;
                }
            }

            Vector3 center = path.transform.TransformPoint(new Vector3(routePoint.x, bottom + height * .5f, routePoint.y));
            var web = new GameObject("Spider Web - " + route.name + " " + webIndex);
            web.transform.SetParent(transform, false);

            const int spokeCount = 12;
            for (int i = 0; i < spokeCount; i++)
            {
                float angle = 2 * Mathf.PI * i / spokeCount;
                Vector3 edge = center + across * (Mathf.Cos(angle) * halfWidth) + Vector3.up * (Mathf.Sin(angle) * height * .5f);
                AddThread(web.transform, new[] { center, edge });
            }

            const int ringCount = 7;
            const int curveSteps = 7;
            for (int ring = 1; ring <= ringCount; ring++)
            {
                float radius = ring / (float)ringCount;
                for (int spoke = 0; spoke < spokeCount; spoke++)
                {
                    var points = new Vector3[curveSteps];
                    float startAngle = 2 * Mathf.PI * spoke / spokeCount;
                    float endAngle = 2 * Mathf.PI * (spoke + 1) / spokeCount;
                    for (int step = 0; step < curveSteps; step++)
                    {
                        float t = step / (float)(curveSteps - 1);
                        float angle = Mathf.Lerp(startAngle, endAngle, t);
                        float curvedRadius = radius * (1 - .08f * Mathf.Sin(t * Mathf.PI));
                        points[step] = center + across * (Mathf.Cos(angle) * halfWidth * curvedRadius) +
                                       Vector3.up * (Mathf.Sin(angle) * height * .5f * curvedRadius);
                    }
                    AddThread(web.transform, points);
                }
            }

            return web;
        }

        void AddThread(Transform parent, Vector3[] points)
        {
            var thread = new GameObject("Web thread");
            thread.transform.SetParent(parent, false);
            var line = thread.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.sharedMaterial = webMaterial;
            line.widthMultiplier = .055f;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
        }

        static Material CreateWebMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = "Circus Spider Web" };
            var color = new Color(.94f, .96f, .88f, 1f);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        void OnDestroy()
        {
            if (webMaterial) Destroy(webMaterial);
            foreach (var barrier in barriers)
            {
                var filter = barrier.web ? barrier.web.GetComponent<MeshFilter>() : null;
                if (filter && filter.sharedMesh) Destroy(filter.sharedMesh);
            }
        }
    }
}
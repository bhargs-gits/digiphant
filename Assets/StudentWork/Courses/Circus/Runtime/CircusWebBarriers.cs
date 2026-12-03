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
        const float SwingDistance = 4.5f;
        const int WebsPerChannel = 3;

        sealed class Barrier
        {
            public CircusPath.Region route;
            public float distance;
            public float stopOffset;
            public float previousDistance;
            public int previousSwingSide;
            public float previousSwingTime;
            public bool cleared;
            public GameObject web;
        }

        readonly List<Barrier> barriers = new List<Barrier>();
        CircusPath path;
        BoneControl trunkControl;
        Material webMaterial;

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

        void Awake()
        {
            path = GetComponent<CircusPath>();
            if (!path || !path.travelRoot)
            {
                enabled = false;
                return;
            }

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

            webMaterial = CreateWebMaterial();
            foreach (var route in path.regions)
            {
                if (route.kind != CircusPath.Kind.Route ||
                    (route.name != "Nasty tunnel" && route.name != "Nasty connector"))
                    continue;

                Bounds elephantBounds = GetElephantBounds();
                float stopOffset = Mathf.Max(.9f, elephantBounds.extents.magnitude * .55f);
                // The tunnel's own silk (TunnelWebs) makes these thick tangles rather than flat webs:
                // stop with the elephant's head just pressing into the near side of the tangle.
                TunnelWebs silk = Array.Find(path.GetComponentsInChildren<TunnelWebs>(), w => w.regionName == route.name);
                if (silk) stopOffset = Mathf.Max(stopOffset, Mathf.Max(elephantBounds.extents.x, elephantBounds.extents.z) + .35f);
                var gates = GateDistances(route);
                for (int webIndex = 0; webIndex < gates.Length; webIndex++)
                {
                    float gateDistance = gates[webIndex];
                    path.Project(route, ToCoursePoint(), out float currentDistance, out _, out _);

                    var barrier = new Barrier
                    {
                        route = route,
                        distance = gateDistance,
                        stopOffset = stopOffset,
                        previousDistance = currentDistance,
                    };
                    barrier.web = silk ? silk.BuildBarrier(transform, gateDistance, webIndex + 1) : null;
                    if (!barrier.web) barrier.web = BuildWeb(route, gateDistance, elephantBounds, webIndex + 1);
                    barriers.Add(barrier);
                }
            }

            if (barriers.Count == 0)
                Debug.LogWarning("No Nasty tunnel routes found for circus spider webs.", this);
        }

        void LateUpdate()
        {
            if (!path || !path.travelRoot) return;
            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            Vector2 point = new Vector2(local.x, local.z);
            float value = trunkControl != null ? trunkControl.current : 0;
            int swingSide = Mathf.Abs(value) >= SwingThreshold ? Math.Sign(value) : 0;
            float now = Time.time;

            foreach (var barrier in barriers)
            {
                path.Project(barrier.route, point, out float distance, out float lateral, out _);
                if (!barrier.cleared)
                {
                    bool anotherWebIsCloser = false;
                    foreach (var other in barriers)
                        if (other != barrier && !other.cleared && other.route == barrier.route &&
                            Mathf.Abs(other.distance - distance) < Mathf.Abs(barrier.distance - distance))
                        {
                            anotherWebIsCloser = true;
                            break;
                        }

                    float corridorReach = Mathf.Max(barrier.route.halfWidth, barrier.route.doorHalfWidth) + barrier.stopOffset + .5f;
                    if (anotherWebIsCloser)
                    {
                        barrier.previousSwingSide = 0;
                    }
                    else if (Mathf.Abs(lateral) <= corridorReach)
                    {
                        BlockAtWeb(barrier, ref point, lateral, distance);
                        distance = ProjectDistance(barrier.route, point);
                        ClearWithTrunkSwing(barrier, distance, swingSide, now);
                    }
                    else
                    {
                        barrier.previousSwingSide = 0;
                    }
                }
                barrier.previousDistance = distance;
            }

            Vector3 world = path.transform.TransformPoint(new Vector3(point.x, local.y, point.y));
            if ((world - path.travelRoot.position).sqrMagnitude > .000001f)
                path.travelRoot.position = world;
        }

        void BlockAtWeb(Barrier barrier, ref Vector2 point, float lateral, float distance)
        {
            float movement = distance - barrier.previousDistance;
            bool crossed = barrier.previousDistance < barrier.distance && distance >= barrier.distance ||
                           barrier.previousDistance > barrier.distance && distance <= barrier.distance;
            bool approaching = distance < barrier.distance && movement > 0 ||
                               distance > barrier.distance && movement < 0;
            bool atStoppingLine = Mathf.Abs(distance - barrier.distance) <= barrier.stopOffset + .2f;
            if (!crossed && !(approaching && atStoppingLine)) return;

            float direction = movement == 0 ? (distance <= barrier.distance ? 1 : -1) : Mathf.Sign(movement);
            float stopDistance = barrier.distance - direction * barrier.stopOffset;
            path.Sample(barrier.route, stopDistance, out Vector2 center, out Vector2 tangent);
            point = center + CircusPath.Right(tangent) * lateral;
        }

        void ClearWithTrunkSwing(Barrier barrier, float distance, int swingSide, float now)
        {
            if (Mathf.Abs(distance - barrier.distance) > SwingDistance)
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
            var tear = barrier.web ? barrier.web.GetComponent<WebTear>() : null;
            if (tear) tear.Tear();
            else if (barrier.web) barrier.web.SetActive(false);
            Debug.Log("Spider web cleared by trunk lift and return: " + barrier.route.name, this);
        }

        Vector2 ToCoursePoint()
        {
            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            return new Vector2(local.x, local.z);
        }

        float ProjectDistance(CircusPath.Region route, Vector2 point)
        {
            path.Project(route, point, out float distance, out _, out _);
            return distance;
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
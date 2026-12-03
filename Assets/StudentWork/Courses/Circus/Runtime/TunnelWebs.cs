using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ABA.Circus
{
    /// <summary>
    /// Chokes a nasty tunnel with spider silk: thousands of threads swirling round the walls, a sagging
    /// canopy of webs and gauze overhead, threads and husks dangling from it, black root tendrils, and
    /// silk-wrapped cocoons, all kept out of the corridor the elephant and its camera move through.
    /// Loose veils of web hang right across that corridor and rip open just before the elephant reaches them.
    /// Also builds the heavy barrier webs for CircusWebBarriers (BuildBarrier), which tear when the trunk clears them.
    /// Generated when enabled (nothing is saved in the scene) from the route (CircusPath region) and a
    /// wall profile the builder bakes from the tunnel's felt (BakeProfile).
    /// </summary>
    [ExecuteAlways]
    public sealed class TunnelWebs : MonoBehaviour
    {
        const string Generated = " (generated)";

        [Header("Where")]
        public CircusPath path;
        public string regionName;
        public Transform travelRoot;
        public float floor, center;

        [Header("Corridor kept clear (from the route's centre line)")]
        public float clearHalfWidth = 3, clearHeight = 4.8f;
        public float cameraHalfWidth = 1.2f, cameraHeight = 5.6f;
        [Tooltip("Half the elephant's length. A veil starts ripping a little further off than this, more when the elephant is fast, so it's open before the elephant gets to it.")]
        public float reach = 2.9f;

        [Header("Wall profile (baked by the builder): distance from the centre line to the felt, per metre and angle")]
        public float profileStart;
        public float profileStep = 1;
        public int profileAngles = 36;
        public float[] profile = Array.Empty<float>();

        [Header("Look")]
        public Material webMaterial;
        public Material rootMaterial;
        public Material cocoonMaterial;
        public int seed = 1;
        [Range(0, 2)] public float density = 1;
        [Tooltip("Radius of the cold glow round the tunnel's far end.")]
        public float glowRadius = 20;

        readonly List<(float s, WebTear tear)> veils = new List<(float, WebTear)>();
        CircusPath.Region region;

        CircusPath.Region Region => region != null && region.name == regionName ? region : region = path ? Array.Find(path.regions, r => r.name == regionName) : null;
        bool Ready => path && Region != null && profile != null && profile.Length >= profileAngles * 2 && webMaterial;

        void OnEnable() => Rebuild();
        void OnDisable() => Clear();

        public void Rebuild()
        {
            Clear();
            region = null;
            if (!Ready) return;
            var r = Region;
            float a = r.tunnelSpan.x, b = r.tunnelSpan.y;
            Vector4 glow = Glow();

            var silk = new WebWeaver(seed);
            Swirl(silk, a, b);
            Canopy(silk, a, b);
            Dangles(silk, a, b);
            Sheets(silk, a, b);
            var roots = new SolidWeaver();
            var cocoons = new SolidWeaver();
            Roots(roots, silk, a, b);
            Cocoons(cocoons, silk, a, b);
            Add("Webs", silk.ToMesh("Tunnel Webs"), webMaterial, glow);
            if (rootMaterial) Add("Roots", roots.ToMesh("Tunnel Roots"), rootMaterial, glow);
            if (cocoonMaterial) Add("Cocoons", cocoons.ToMesh("Tunnel Cocoons"), cocoonMaterial, glow);

            // Veils right across the corridor, clear of the barrier webs.
            var gates = CircusWebBarriers.GateDistances(r);
            var random = new System.Random(seed * 7 + 1);
            int index = 0;
            for (float s = a + 5; s < b - 4; s += 5.5f + (float)random.NextDouble() * 3)
            {
                bool nearGate = false;
                foreach (float g in gates) nearGate |= Mathf.Abs(s - g) < 3.8f;
                if (nearGate) continue;
                var weaver = new WebWeaver(seed * 131 + index * 17);
                Veil(weaver, s);
                var veil = Add("Veil " + ++index, weaver.ToMesh("Tunnel Veil"), webMaterial, glow);
                veil.duration = .6f;
                veils.Add((s, veil));
            }
        }

        void Clear()
        {
            veils.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (!child.name.EndsWith(Generated)) continue;
                var filter = child.GetComponent<MeshFilter>();
                if (filter && filter.sharedMesh) DestroySafe(filter.sharedMesh);
                DestroySafe(child);
            }
        }

        static void DestroySafe(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        WebTear Add(string name, Mesh mesh, Material material, Vector4 glow)
        {
            var go = new GameObject(name + Generated) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            // Built in course space.
            Matrix4x4 toCourse = transform.worldToLocalMatrix * path.transform.localToWorldMatrix;
            go.transform.localPosition = toCourse.GetColumn(3);
            go.transform.localRotation = toCourse.rotation;
            go.transform.localScale = toCourse.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var tear = go.AddComponent<WebTear>();
            tear.glow = glow;
            tear.Apply();
            return tear;
        }

        Vector4 Glow()
        {
            var r = Region;
            path.Sample(r, r.tunnelSpan.y, out Vector2 end, out _);
            Vector3 world = path.transform.TransformPoint(new Vector3(end.x, center, end.y));
            return new Vector4(world.x, world.y, world.z, glowRadius);
        }

        // ------------------------------------------------------------------ veils ripping

        void Update()
        {
            if (!Application.isPlaying || !travelRoot || veils.Count == 0 || Region == null) return;
            Vector3 local = path.transform.InverseTransformPoint(travelRoot.position);
            path.Project(Region, new Vector2(local.x, local.z), out float s, out float d, out _);
            // How fast it's going along the tunnel, so a veil starts tearing early enough to be
            // pulled back to the walls before the elephant gets there: it never walks through silk.
            float dt = Time.deltaTime;
            if (dt > 0 && !float.IsNaN(lastS))
            {
                // Rises at once, falls slowly: speeding up after a stop still tears far enough ahead.
                float now = Mathf.Min(Mathf.Abs(s - lastS) / dt, 20);
                speedAlong = Mathf.Max(now, Mathf.MoveTowards(speedAlong, now, 6 * dt));
            }
            lastS = s;
            if (Mathf.Abs(d) > clearHalfWidth + 1) return;
            foreach (var (vs, tear) in veils)
                if (tear && !tear.Torn && Mathf.Abs(vs - s) < reach + VeilLead + speedAlong * tear.duration * 1.5f) tear.Tear();
        }

        const float VeilLead = 1.2f;   // a veil is fully torn at least this far ahead of the elephant
        float lastS = float.NaN, speedAlong;

        /// <summary>Previews: veils the elephant has already walked through (forward) are torn, the rest whole.</summary>
        public void PreviewUpdate()
        {
            if (!travelRoot || Region == null) return;
            Vector3 local = path.transform.InverseTransformPoint(travelRoot.position);
            path.Project(Region, new Vector2(local.x, local.z), out float s, out _, out _);
            foreach (var (vs, tear) in veils)
                if (tear) tear.SetTear(vs < s + reach ? 1 : 0);
        }

        // ------------------------------------------------------------------ geometry

        /// <summary>Distance from the centre line (at the tunnel's centre height) to the felt, at s and angle (0 = right, 90 = up).</summary>
        public float Wall(float s, float degrees)
        {
            int rows = profile.Length / profileAngles;
            float fs = Mathf.Clamp((s - profileStart) / profileStep, 0, rows - 1.001f);
            float fa = Mathf.Repeat(degrees, 360) / 360 * profileAngles;
            int s0 = (int)fs, a0 = (int)fa % profileAngles, a1 = (a0 + 1) % profileAngles;
            float ts = fs - s0, ta = fa - (int)fa;
            float Row(int row) => Mathf.Lerp(profile[row * profileAngles + a0], profile[row * profileAngles + a1], ta);
            return Mathf.Lerp(Row(s0), Row(Mathf.Min(s0 + 1, rows - 1)), ts);
        }

        /// <summary>Course-space point on the wall (inset toward the centre line).</summary>
        public Vector3 WallPoint(float s, float degrees, float inset)
        {
            path.Sample(Region, s, out Vector2 p, out Vector2 t);
            Vector2 right = CircusPath.Right(t);
            float d = Mathf.Max(.4f, Wall(s, degrees) - inset), rad = degrees * Mathf.Deg2Rad;
            Vector2 q = p + right * (Mathf.Cos(rad) * d);
            return new Vector3(q.x, Mathf.Max(floor + .03f, center + Mathf.Sin(rad) * d), q.y);
        }

        /// <summary>Course-space point: distance along, sideways (right +), height.</summary>
        public Vector3 Across(float s, float side, float y)
        {
            path.Sample(Region, s, out Vector2 p, out Vector2 t);
            Vector2 q = p + CircusPath.Right(t) * side;
            return new Vector3(q.x, y, q.y);
        }

        /// <summary>Inside the space the elephant and its camera move through?</summary>
        public bool InCorridor(Vector3 q, float margin = 0)
        {
            path.Project(Region, new Vector2(q.x, q.z), out _, out float d, out _);
            d = Mathf.Abs(d);
            float h = q.y - floor;
            return d < clearHalfWidth + margin && h < clearHeight + margin || d < cameraHalfWidth + margin && h < cameraHeight + margin;
        }

        bool AnyInCorridor(IList<Vector3> points, float margin)
        {
            foreach (var p in points) if (InCorridor(p, margin)) return true;
            return false;
        }

        // Threads swirling round the walls, mostly in rings that creep along the tunnel (the felt's twist).
        void Swirl(WebWeaver w, float a, float b)
        {
            int count = Mathf.RoundToInt((b - a) * 48 * density);
            var points = new List<Vector3>(48);
            for (int i = 0; i < count; i++)
            {
                bool ring = w.Chance(.85f);
                float s0 = w.R(a + .3f, b - .3f), a0 = w.R(-35, 215);
                float sweep = ring ? w.R(50, 190) * (w.Chance(.85f) ? 1 : -1) : w.R(-35, 35);
                float advance = (ring ? w.R(.1f, 1.6f) : w.R(3, 9)) * (w.Chance(.5f) ? 1 : -1);
                float inset = w.R(.03f, .28f), wobble = w.R(.02f, .12f), wobbleRate = w.R(2, 7);
                float arc = Mathf.Abs(sweep) * Mathf.Deg2Rad * 4.2f + Mathf.Abs(advance);
                int n = Mathf.Clamp(Mathf.CeilToInt(arc / .3f), 3, 46);
                float width = w.Chance(.03f) ? w.R(.015f, .03f) : w.R(.004f, .011f);
                Color tint = w.Silk(w.R(.2f, .65f));
                points.Clear();
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n, s = s0 + advance * t, angle = a0 + sweep * t;
                    bool stop = s < a + .2f || s > b - .2f || angle < -40 || angle > 220;
                    Vector3 p = stop ? default : WallPoint(s, angle, inset + wobble * Mathf.Sin(t * wobbleRate));
                    if (stop || InCorridor(p, .1f))
                    {
                        if (points.Count > 2) w.Strand(points, width, tint, points[0], points[^1]);
                        points.Clear();
                        continue;
                    }
                    points.Add(p);
                }
                if (points.Count > 2) w.Strand(points, width, tint, points[0], points[^1]);
            }
        }

        // Threads slung across the roof and the upper corners, sagging.
        void Canopy(WebWeaver w, float a, float b)
        {
            int count = Mathf.RoundToInt((b - a) * 8 * density);
            for (int i = 0; i < count; i++)
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float s1 = w.R(a + .5f, b - .5f), a1 = w.Chance(.65f) ? w.R(15, 165) : w.Chance(.5f) ? w.R(-25, 40) : w.R(140, 205);
                    float a2 = Mathf.Clamp(a1 + w.R(-110, 110), -30, 210), s2 = Mathf.Clamp(s1 + w.R(-2.5f, 2.5f), a + .3f, b - .3f);
                    Vector3 p1 = WallPoint(s1, a1, w.R(.02f, .15f)), p2 = WallPoint(s2, a2, w.R(.02f, .15f));
                    var points = WebWeaver.Sag(p1, p2, w.R(.02f, .16f) * Vector3.Distance(p1, p2));
                    if (AnyInCorridor(points, .15f)) continue;
                    float width = w.Chance(.05f) ? w.R(.015f, .03f) : w.R(.004f, .011f);
                    w.Strand(points, width, w.Silk(w.R(.25f, .7f)), p1, p2);
                    break;
                }
        }

        // Threads hanging down from the roof, some with a wrapped husk at the end.
        void Dangles(WebWeaver w, float a, float b)
        {
            int count = Mathf.RoundToInt((b - a) * 3.5f * density);
            var points = new List<Vector3>(16);
            for (int i = 0; i < count; i++)
            {
                float s = w.R(a + .5f, b - .5f);
                Vector3 top = WallPoint(s, w.R(30, 150), .05f);
                float length = w.R(.4f, 2.6f), curl = w.R(-.25f, .25f), phase = w.R(0, 6);
                points.Clear();
                for (int k = 0; k <= 12; k++)
                {
                    float t = k / 12f;
                    Vector3 p = top + Vector3.down * length * t + new Vector3(Mathf.Sin(t * 5 + phase), 0, Mathf.Cos(t * 4 + phase)) * curl * t;
                    if (InCorridor(p, .25f)) break;
                    points.Add(p);
                }
                if (points.Count < 3) continue;
                w.Strand(points, w.R(.005f, .012f), w.Silk(w.R(.35f, .8f)), top, top);
                if (w.Chance(.3f)) w.Tangle(points[^1], w.R(.05f, .13f), 10, w.Silk(.75f) * new Color(.7f, .65f, .6f, 1), top);
            }
        }

        // Gauze stretched across corners and the roof.
        void Sheets(WebWeaver w, float a, float b)
        {
            int count = Mathf.RoundToInt((b - a) * 1.6f * density);
            for (int i = 0; i < count; i++)
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float s = w.R(a + 1.5f, b - 1.5f);
                    float c = w.Chance(.6f) ? w.R(45, 135) : w.Chance(.5f) ? w.R(-15, 30) : w.R(150, 195);
                    float ds = w.R(.5f, 1.8f), da = w.R(15, 45), sag = w.R(.15f, .5f);
                    Vector3 p0 = WallPoint(s - ds, c - da, .05f), p1 = WallPoint(s - ds * w.R(.6f, 1.2f), c + da, .05f),
                            p2 = WallPoint(s + ds, c + da * w.R(.7f, 1.2f), .05f), p3 = WallPoint(s + ds * w.R(.6f, 1.2f), c - da, .05f);
                    Vector3 middle = (p0 + p1 + p2 + p3) * .25f + Vector3.down * sag;
                    if (InCorridor(middle, .15f) || InCorridor((p0 + p1) * .5f + Vector3.down * sag * .5f, .15f) || InCorridor((p2 + p3) * .5f + Vector3.down * sag * .5f, .15f)) continue;
                    w.Sheet(p0, p1, p2, p3, sag, w.Silk(w.R(.3f, .6f)));
                    // Threads along its edges.
                    w.Thread(p0, p1, sag * .3f, .008f, w.Silk(.6f));
                    w.Thread(p2, p3, sag * .3f, .008f, w.Silk(.6f));
                    break;
                }
        }

        // Black root tendrils clawing along the roof and hanging down into the tunnel.
        void Roots(SolidWeaver roots, WebWeaver w, float a, float b)
        {
            var line = new List<Vector3>(24);
            int clusters = Mathf.RoundToInt((b - a) * .75f * density);
            for (int i = 0; i < clusters; i++)
            {
                float s = w.R(a + 1, b - 1), angle = w.R(35, 145);
                int tendrils = Mathf.RoundToInt(w.R(3, 8));
                for (int j = 0; j < tendrils; j++)
                {
                    float creep = w.R(.4f, 1.6f) * (w.Chance(.5f) ? 1 : -1), turn = w.R(-30, 30);
                    float drop = w.R(.8f, 3.4f), curl = w.R(.1f, .5f), phase = w.R(0, 6);
                    line.Clear();
                    // Along the roof first...
                    for (int k = 0; k <= 4; k++)
                    {
                        float t = k / 4f;
                        line.Add(WallPoint(s + creep * t, angle + turn * t, -.05f + .12f * t));
                    }
                    // ...then hanging down, curling.
                    Vector3 from = line[^1];
                    for (int k = 1; k <= 14; k++)
                    {
                        float t = k / 14f;
                        Vector3 p = from + Vector3.down * drop * t + new Vector3(Mathf.Sin(t * 6 + phase), 0, Mathf.Cos(t * 5 + phase)) * curl * t;
                        if (InCorridor(p, .2f)) break;
                        line.Add(p);
                    }
                    roots.Tube(line, w.R(.015f, .045f), .003f, 6);
                }
            }
            // Thick roots crawling along the upper walls.
            int crawlers = Mathf.RoundToInt((b - a) * .3f * density);
            for (int i = 0; i < crawlers; i++)
            {
                float s = w.R(a + 1, b - 6), angle = w.Chance(.5f) ? w.R(20, 70) : w.R(110, 160), length = w.R(3, 7), bend = w.R(-40, 40);
                line.Clear();
                for (int k = 0; k <= 16; k++)
                {
                    float t = k / 16f;
                    line.Add(WallPoint(s + length * t, angle + bend * Mathf.Sin(t * 3), .02f + .06f * Mathf.Sin(t * 9)));
                }
                roots.Tube(line, w.R(.08f, .16f), .03f, 8);
            }
        }

        // Silk-wrapped cocoons, hanging from the roof or stuck to the walls.
        void Cocoons(SolidWeaver solid, WebWeaver w, float a, float b)
        {
            int count = Mathf.RoundToInt((b - a) * .25f * density);
            for (int i = 0; i < count; i++)
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float s = w.R(a + 2, b - 2), length = w.R(.5f, 1.05f), radius = w.R(.13f, .26f);
                    Vector3 center, axis, top;
                    if (w.Chance(.6f))
                    {
                        top = WallPoint(s, w.R(45, 135), .05f);
                        axis = (Vector3.up + new Vector3(w.R(-.2f, .2f), 0, w.R(-.2f, .2f))).normalized;
                        center = top + Vector3.down * (w.R(.2f, 1f) + length * .5f);
                    }
                    else
                    {
                        float angle = w.Chance(.5f) ? w.R(-20, 25) : w.R(155, 200);
                        center = WallPoint(s, angle, radius * .9f);
                        top = WallPoint(s, angle, -.05f);
                        path.Sample(Region, s, out _, out Vector2 t);
                        axis = (new Vector3(t.x, w.R(-.6f, .6f), t.y)).normalized;
                    }
                    if (InCorridor(center, radius + .1f) || InCorridor(center - axis * length * .5f, radius + .1f)) continue;
                    solid.Blob(center, axis, length, radius, seed * 97 + i);
                    w.Strand(WebWeaver.Sag(top, center + axis * length * .45f, .02f), .012f, w.Silk(.8f), top, top);
                    // Wrapping threads.
                    Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
                    var points = new List<Vector3>(25);
                    for (int k = 0; k < 9; k++)
                    {
                        float start = w.R(0, Mathf.PI * 2), turns = w.R(1, 3) * (w.Chance(.5f) ? 1 : -1);
                        points.Clear();
                        for (int q = 0; q <= 24; q++)
                        {
                            float t = q / 24f, theta = Mathf.PI * t, ang = start + turns * Mathf.PI * 2 * t;
                            float r = Mathf.Sin(theta) * radius * 1.12f + .01f;
                            points.Add(center - axis * Mathf.Cos(theta) * length * .52f + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * r);
                        }
                        w.Strand(points, w.R(.006f, .012f), w.Silk(.75f), top, top);
                    }
                    break;
                }
        }

        // A thin veil right across the tunnel: threads from wall to wall (floor too) and torn gauze.
        void Veil(WebWeaver w, float s)
        {
            int threads = Mathf.RoundToInt(60 * density);
            for (int i = 0; i < threads; i++)
            {
                float a1 = w.R(-90, 270), a2 = a1 + 180 + w.R(-70, 70);
                Vector3 p1 = WallPoint(s + w.R(-.4f, .4f), a1, .02f), p2 = WallPoint(s + w.R(-.4f, .4f), a2, .02f);
                w.Thread(p1, p2, w.R(0, .08f) * Vector3.Distance(p1, p2), w.R(.005f, .013f), w.Silk(w.R(.3f, .7f)));
            }
            Vector3 middle = Across(s, 0, center);
            var wallCorners = new[] { true, true, true, false };
            for (float c = w.R(0, 60); c < 360; c += w.R(70, 120))
            {
                float span = w.R(50, 80);
                Vector3 p0 = WallPoint(s + w.R(-.2f, .2f), c, .03f), p1 = WallPoint(s + w.R(-.2f, .2f), c + span * .5f, .03f), p2 = WallPoint(s + w.R(-.2f, .2f), c + span, .03f);
                w.Sheet(p0, p1, p2, Vector3.Lerp(middle, p1, w.R(0, .4f)), .05f, w.Silk(w.R(.15f, .28f)), 6, wallCorners);
            }
        }

        /// <summary>
        /// A barrier web for CircusWebBarriers: a dense tangle filling the whole tunnel at s, about
        /// 1.4 deep: threads wall to wall, knots with threads radiating to the walls, gauze, thick
        /// silk ropes and wrapped husks. Tear it with its WebTear.
        /// </summary>
        /// <summary>How far a barrier tangle reaches either side of its spot along the tunnel (threads, knots and sag).</summary>
        public const float BarrierHalfDepth = .8f;

        public GameObject BuildBarrier(Transform parent, float s, int index)
        {
            if (!Ready) return null;
            var w = new WebWeaver(seed * 31 + index * 977 + 3);
            const float depth = BarrierHalfDepth - .1f;
            float D() => s + w.R(-depth, depth);

            for (int i = 0; i < 320; i++)
            {
                float a1 = w.R(-90, 270), a2 = a1 + 180 + w.R(-80, 80);
                Vector3 p1 = WallPoint(D(), a1, .02f), p2 = WallPoint(D(), a2, .02f);
                w.Thread(p1, p2, w.R(0, .06f) * Vector3.Distance(p1, p2), w.R(.006f, .018f), w.Silk(w.R(.35f, .85f)));
            }
            for (int i = 0; i < 22; i++)
            {
                float a1 = w.R(-90, 270), a2 = a1 + 180 + w.R(-60, 60);
                Vector3 p1 = WallPoint(D(), a1, .02f), p2 = WallPoint(D(), a2, .02f);
                w.Thread(p1, p2, w.R(.02f, .1f) * Vector3.Distance(p1, p2), w.R(.025f, .055f), w.Silk(.9f));
            }

            var knots = new List<Vector3>();
            for (int k = 0; k < 5; k++)
            {
                float side = w.R(-2f, 2f), height = floor + w.R(1.2f, 6.2f);
                Vector3 knot = Across(s + w.R(-.3f, .3f), side, height);
                knots.Add(knot);
                for (int i = 0; i < 34; i++)
                {
                    Vector3 wall = WallPoint(D(), w.R(-90, 270), .02f);
                    w.Strand(WebWeaver.Sag(knot, wall, w.R(0, .05f) * Vector3.Distance(knot, wall)), w.R(.006f, .02f), w.Silk(w.R(.4f, .9f)), wall, wall);
                }
                Vector3 nearest = WallPoint(s, Mathf.Atan2(height - center, side) * Mathf.Rad2Deg, 0);
                w.Tangle(knot, w.R(.2f, .4f), 26, w.Silk(.85f), nearest);
            }

            // Gauze: from each knot out to pairs of wall points, and big sheets across the middle.
            var knotCorners = new[] { true, true, false, false };
            for (int i = 0; i < 22; i++)
            {
                Vector3 knot = knots[i % knots.Count];
                float c = w.R(-90, 270);
                Vector3 p0 = WallPoint(D(), c, .03f), p1 = WallPoint(D(), c + w.R(30, 70), .03f);
                w.Sheet(p0, p1, knot, knot, .08f, w.Silk(w.R(.35f, .6f)), 6, knotCorners);
            }
            Vector3 middle = Across(s, 0, center);
            var wallCorners = new[] { true, true, true, false };
            for (float c = w.R(0, 40); c < 360; c += w.R(45, 75))
            {
                float span = w.R(60, 95);
                Vector3 p0 = WallPoint(D(), c, .03f), p1 = WallPoint(D(), c + span * .5f, .03f), p2 = WallPoint(D(), c + span, .03f);
                w.Sheet(p0, p1, p2, Vector3.Lerp(middle, knots[w.Chance(.5f) ? 0 : 1], w.R(0, .6f)), .1f, w.Silk(w.R(.28f, .5f)), 7, wallCorners);
            }

            // Wrapped husks caught in it.
            for (int i = 0; i < 6; i++)
            {
                Vector3 husk = Across(s + w.R(-.4f, .4f), w.R(-2.6f, 2.6f), floor + w.R(.8f, 6.5f));
                w.Tangle(husk, w.R(.14f, .3f), 40, new Color(.32f, .27f, .22f, .95f), WallPoint(s, w.R(-90, 270), 0));
            }

            var go = new GameObject("Spider Web " + index) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(path.transform, false);
            go.transform.SetParent(parent, true);
            go.AddComponent<MeshFilter>().sharedMesh = w.ToMesh("Barrier Web");
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = webMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var tear = go.AddComponent<WebTear>();
            tear.duration = 1.1f;
            tear.glow = Glow();
            tear.Apply();
            return go;
        }

        // ------------------------------------------------------------------ baking

        /// <summary>
        /// Measures the tunnel: from the centre line, at the tunnel's centre height, how far to the felt
        /// at each angle, every profileStep along the tunnel. Run by the builder once the tunnel exists.
        /// </summary>
        public void BakeProfile(MeshFilter tunnel)
        {
            var r = Region;
            if (r == null || !tunnel || !tunnel.sharedMesh) return;
            var collider = tunnel.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = tunnel.sharedMesh;
            Physics.SyncTransforms();
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            float a = r.tunnelSpan.x, b = r.tunnelSpan.y;
            int rows = Mathf.CeilToInt((b - a) / profileStep) + 1;
            var raw = new float[rows * profileAngles];
            for (int row = 0; row < rows; row++)
            {
                float s = Mathf.Min(b, a + row * profileStep);
                path.Sample(r, s, out Vector2 p, out Vector2 t);
                Vector2 right = CircusPath.Right(t);
                Vector3 origin = path.transform.TransformPoint(new Vector3(p.x, center, p.y));
                for (int k = 0; k < profileAngles; k++)
                {
                    float rad = Mathf.PI * 2 * k / profileAngles;
                    Vector3 dir = path.transform.TransformDirection(new Vector3(right.x * Mathf.Cos(rad), Mathf.Sin(rad), right.y * Mathf.Cos(rad)));
                    raw[row * profileAngles + k] = collider.Raycast(new Ray(origin, dir), out RaycastHit hit, 14) ? hit.distance : -1;
                }
            }
            Physics.queriesHitBackfaces = backfaces;
            DestroyImmediate(collider);

            // Fill misses from their ring, then keep inside the nearest lips (smallest of neighbouring rows).
            for (int row = 0; row < rows; row++)
                for (int k = 0; k < profileAngles; k++)
                {
                    int i = row * profileAngles + k;
                    if (raw[i] > 0) continue;
                    float sum = 0;
                    int n = 0;
                    for (int j = 1; j < profileAngles / 2 && n < 2; j++)
                        foreach (int kk in new[] { (k + j) % profileAngles, (k - j + profileAngles) % profileAngles })
                            if (raw[row * profileAngles + kk] > 0) { sum += raw[row * profileAngles + kk]; n++; }
                    raw[i] = n > 0 ? sum / n : 4.2f;
                }
            profile = new float[raw.Length];
            for (int row = 0; row < rows; row++)
                for (int k = 0; k < profileAngles; k++)
                {
                    float m = raw[row * profileAngles + k];
                    if (row > 0) m = Mathf.Min(m, raw[(row - 1) * profileAngles + k]);
                    if (row < rows - 1) m = Mathf.Min(m, raw[(row + 1) * profileAngles + k]);
                    profile[row * profileAngles + k] = m;
                }
            profileStart = a;
        }
    }
}

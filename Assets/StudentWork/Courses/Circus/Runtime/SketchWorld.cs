using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ABA.Circus
{
    /// <summary>
    /// The End of the World: a white, half-made world (see the ABA/Circus/Sketch shader). Thin wire
    /// trees grow straight up and branch in right-angled steps like circuit traces, with scraps of
    /// paper caught on them; the ground is a patchwork of tiles; a pencilled path runs through.
    /// The world is painted along the pencilled path: complete where the path starts, and coming
    /// apart further along it. There trees lose their branches and fade from the top down, breaking
    /// up into paper scraps; the tiles thin out; the drawn ground narrows to a strip round the
    /// path; and at its edges a cloud of blue-grey scraps hangs in the white. Near the path's end
    /// nothing is left but the faint path. It also fades out toward the edges of the scatter area
    /// (the paper walls), so there's no edge to see: only white.
    ///
    /// One mesh, five submeshes and materials: tree surfaces (hatched), tree outlines (a hull with
    /// reversed triangles, pushed out in the shader), pencil marks, paper scraps (vertex coloured,
    /// fluttering) and floor tiles (vertex coloured). Rebuilt from the settings below whenever the
    /// object is enabled, so the scene only stores the settings.
    /// All positions are in this object's parent space (the course), on the XZ plane.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SketchWorld : MonoBehaviour
    {
        [Serializable]
        public struct Tree
        {
            public Vector2 position;
            public float height;
            [Range(0, 1)] public float drawn;
            public int seed;
        }

        public float floor;
        public Tree[] trees = Array.Empty<Tree>();

        [Header("Fading along the path")]
        [Tooltip("Up to this fraction of the path (0 = its start, 1 = its end) the world is complete.")]
        [Range(0, 1)] public float completeUntil = .12f;
        [Tooltip("Past this fraction of the path nothing is left.")]
        [Range(0, 1)] public float goneAt = .92f;
        [Tooltip("How far either side of the path the world reaches, where the path starts and where it ends.")]
        public float reachStart = 40, reachEnd = 9;
        [Tooltip("Everything fades out over this distance toward the edges of the scatter area, so the paper walls don't show.")]
        public float edgeFade = 11;
        [Tooltip("The pencilled path itself never fades below this (and never below 0.7, so it can always be followed).")]
        [Range(0, 1)] public float pathMinimum = .3f;

        [Header("Ground marks")]
        [Tooltip("Centre line of the pencilled path.")]
        public Vector2[] path = Array.Empty<Vector2>();
        public float pathHalfWidth = 2.4f;
        [Tooltip("Area to scatter grass tufts and pebbles in (x, z, width, depth).")]
        public Rect scatterArea;
        public int tufts = 500, pebbles = 60;
        public int seed = 3;

        [Serializable]
        public struct Doorway
        {
            [Tooltip("Bottom centre of the opening, on the wall's face (course XZ).")]
            public Vector2 center;
            [Tooltip("Direction from the wall into the area.")]
            public Vector2 inward;
            public float width, height;
            [Tooltip("Above zero: a round hole of this radius, its centre centreHeight above the floor (width and height are then unused).")]
            public float radius, centerHeight;
        }
        [Tooltip("Openings in the paper walls, outlined in pencil so they read as doors.")]
        public Doorway[] doorways = Array.Empty<Doorway>();

        [Header("Paper scraps")]
        [Tooltip("Roughly how many scraps hang on a fully drawn tree.")]
        public float scrapsPerTree = 30;
        [Tooltip("How many scraps to try scattering in the cloud at the edge of the world.")]
        public int edgeScraps = 10000;
        [Tooltip("How many clumps the edge scraps gather in.")]
        public int edgeClumps = 45;
        [Tooltip("Scrap colours where the world is complete.")]
        public Color[] scrapColors =
        {
            new Color(.83f, .6f, .38f), new Color(.62f, .46f, .32f), new Color(.64f, .64f, .66f),
            new Color(.47f, .62f, .62f), new Color(.78f, .76f, .73f),
        };
        [Tooltip("Scrap colours at the edge, where the world comes apart.")]
        public Color[] edgeColors = { new Color(.3f, .38f, .56f), new Color(.44f, .5f, .64f), new Color(.4f, .41f, .45f), new Color(.55f, .58f, .64f) };

        [Header("Floor tiles")]
        [Tooltip("Typical tile size; 0 for no tiles.")]
        public float tileSize = 1.8f;
        public Color[] tileColors =
        {
            new Color(.74f, .64f, .6f), new Color(.58f, .53f, .5f), new Color(.38f, .35f, .34f),
            new Color(.85f, .8f, .77f), new Color(.66f, .6f, .56f),
        };

        const int Sides = 7;
        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> fill = new List<int>(), ink = new List<int>(), marks = new List<int>();
        readonly List<int> scraps = new List<int>(), tiles = new List<int>();

        // Where things come apart, for SketchDissolve's flakes (course space). Rebuilt with the mesh.
        public readonly List<Vector3> dissolvePoints = new List<Vector3>();
        public readonly List<Color> dissolveColors = new List<Color>();

        // How drawn the world is, sampled on a grid over the scatter area.
        const float Cell = 1.5f;
        float[] field;
        int fieldW, fieldH;
        Vector3[] samples;   // path samples: x, z, fraction along the path

        void OnEnable() => Rebuild();

        void OnDisable()
        {
            if (mesh) DestroyImmediate(mesh);
            mesh = null;
        }

        /// <summary>
        /// How much of the world is drawn at a point: 1 near the start of the path, falling to 0
        /// along it, away from it and toward the scatter area's edges.
        /// </summary>
        public float Drawn(Vector2 p)
        {
            if (field == null) PrepareField();
            float fx = (p.x - scatterArea.xMin) / Cell, fz = (p.y - scatterArea.yMin) / Cell;
            if (fx < 0 || fz < 0 || fx > fieldW - 1 || fz > fieldH - 1) return 0;
            int x = Mathf.Min((int)fx, fieldW - 2), z = Mathf.Min((int)fz, fieldH - 2);
            float tx = fx - x, tz = fz - z;
            int i = z * fieldW + x;
            return Mathf.Lerp(Mathf.Lerp(field[i], field[i + 1], tx), Mathf.Lerp(field[i + fieldW], field[i + fieldW + 1], tx), tz);
        }

        /// <summary>How far along the path (0 to 1) its nearest point to <paramref name="p"/> is.</summary>
        public float Progress(Vector2 p)
        {
            if (samples == null) PrepareField();
            float best = float.MaxValue, u = 0;
            foreach (var s in samples)
            {
                float d = (new Vector2(s.x, s.y) - p).sqrMagnitude;
                if (d < best) { best = d; u = s.z; }
            }
            return u;
        }

        /// <summary>The pencilled path never fades below this, so it can always be followed to the end.</summary>
        float PathMinimum => Mathf.Max(pathMinimum, LegiblePath);
        const float LegiblePath = .7f;

        /// <summary>The point on the path at <paramref name="progress"/> (0 start, 1 end), and the way along it.</summary>
        public Vector2 PathPoint(float progress, out Vector2 forward)
        {
            if (samples == null) PrepareField();
            forward = Vector2.up;
            if (samples.Length == 0) return Vector2.zero;
            int i = 0;
            while (i < samples.Length - 1 && samples[i + 1].z <= progress) i++;
            int j = Mathf.Min(i + 1, samples.Length - 1), k = j == i ? Mathf.Max(0, i - 1) : i;
            Vector2 a = new Vector2(samples[k].x, samples[k].y), b = new Vector2(samples[j].x, samples[j].y);
            if ((b - a).sqrMagnitude > 1e-6f) forward = (b - a).normalized;
            float t = samples[j].z > samples[i].z ? Mathf.InverseLerp(samples[i].z, samples[j].z, progress) : 0;
            return Vector2.Lerp(new Vector2(samples[i].x, samples[i].y), new Vector2(samples[j].x, samples[j].y), t);
        }

        /// <summary>How far a course point is from the path's centre line.</summary>
        public float DistanceToPath(Vector2 p)
        {
            if (samples == null) PrepareField();
            float best = float.MaxValue;
            foreach (var s in samples) best = Mathf.Min(best, (new Vector2(s.x, s.y) - p).sqrMagnitude);
            return Mathf.Sqrt(best);
        }

        /// <summary>Recomputes the drawn field from the settings (call after changing them).</summary>
        public void PrepareField()
        {
            var list = new List<Vector3>();
            if (path.Length >= 2)
            {
                float total = 0;
                for (int i = 1; i < path.Length; i++) total += Vector2.Distance(path[i], path[i - 1]);
                float along = 0, next = 0;
                for (int i = 1; i < path.Length; i++)
                {
                    float len = Vector2.Distance(path[i], path[i - 1]);
                    while (next <= along + len)
                    {
                        Vector2 q = Vector2.Lerp(path[i - 1], path[i], len > 0 ? (next - along) / len : 0);
                        list.Add(new Vector3(q.x, q.y, next / Mathf.Max(.01f, total)));
                        next += 1.5f;
                    }
                    along += len;
                }
                list.Add(new Vector3(path[^1].x, path[^1].y, 1));
            }
            samples = list.ToArray();

            fieldW = Mathf.Max(2, Mathf.CeilToInt(scatterArea.width / Cell) + 1);
            fieldH = Mathf.Max(2, Mathf.CeilToInt(scatterArea.height / Cell) + 1);
            field = new float[fieldW * fieldH];
            // Each path sample paints a soft disc: wide and solid at the start, small and faint near the end.
            var strength = new float[samples.Length];
            var reach = new float[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                strength[i] = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(completeUntil, goneAt, samples[i].z));
                reach[i] = Mathf.Lerp(reachStart, reachEnd, samples[i].z);
            }
            for (int z = 0; z < fieldH; z++)
                for (int x = 0; x < fieldW; x++)
                {
                    Vector2 p = new Vector2(scatterArea.xMin + x * Cell, scatterArea.yMin + z * Cell);
                    // Ragged edges rather than round ones.
                    float wobble = .7f + .6f * Mathf.PerlinNoise(p.x * .05f + seed * 1.37f, p.y * .05f + seed * .71f);
                    float best = 0;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        if (strength[i] <= best) continue;
                        float r = reach[i] * wobble, dx = p.x - samples[i].x, dz = p.y - samples[i].y;
                        float d2 = dx * dx + dz * dz;
                        if (d2 >= r * r) continue;
                        float f = strength[i] * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(r * .35f, r, Mathf.Sqrt(d2))));
                        if (f > best) best = f;
                    }
                    float edge = Mathf.Min(Mathf.Min(p.x - scatterArea.xMin, scatterArea.xMax - p.x), Mathf.Min(p.y - scatterArea.yMin, scatterArea.yMax - p.y));
                    field[z * fieldW + x] = best * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, edgeFade, edge));
                }
        }

        public void Rebuild()
        {
            vertices.Clear(); normals.Clear(); colors.Clear(); uvs.Clear();
            fill.Clear(); ink.Clear(); marks.Clear(); scraps.Clear(); tiles.Clear();
            dissolvePoints.Clear(); dissolveColors.Clear();
            PrepareField();

            foreach (var tree in trees) BuildTree(tree);
            var random = new Random(seed);
            BuildPath(random);
            BuildTufts(random);
            BuildPebbles(random);
            foreach (var door in doorways) BuildDoorway(door, random);
            BuildEdgeScraps(new Random(seed + 7));
            BuildTiles(new Random(seed + 13));

            if (!mesh)
            {
                mesh = new Mesh { name = "Sketch World", hideFlags = HideFlags.DontSave };
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 5;
            mesh.SetTriangles(fill, 0, false);
            mesh.SetTriangles(ink, 1, false);
            mesh.SetTriangles(marks, 2, false);
            mesh.SetTriangles(scraps, 3, false);
            mesh.SetTriangles(tiles, 4, false);
            mesh.RecalculateBounds();
            // The outline hull is pushed out in the shader; leave room for it.
            var b = mesh.bounds;
            b.Expand(.5f);
            mesh.bounds = b;
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ trees

        struct Ring
        {
            public Vector3 center, normal, binormal;
            public float radius, drawn;
        }

        void BuildTree(Tree tree)
        {
            if (tree.drawn <= .03f) return;
            var random = new Random(tree.seed);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            float h = tree.height, D = tree.drawn, s = h / 20f;
            // Fully drawn trees keep their small branches and twigs; fading ones lose them first.
            int detail = D > .62f ? 2 : D > .3f ? 1 : 0;
            float Alpha(Vector3 p) => Mathf.Clamp01(D * 1.25f - (1 - D) * Mathf.Clamp01((p.y - floor) / h) * 1.7f);
            float r0 = Mathf.Max(.08f, h * .008f), ceiling = floor + h;
            Vector3 Flat(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float AnyAngle() => R(0, Mathf.PI * 2);

            // Out sideways, then up; repeated, sometimes doubling back or turning a corner.
            List<Vector3> Stepped(Vector3 start, float angle, int steps, float scale)
            {
                var line = new List<Vector3> { start };
                Vector3 dir = Flat(angle), p = start;
                for (int i = 0; i < steps; i++)
                {
                    if (i > 0)
                    {
                        double turn = random.NextDouble();
                        if (turn < .3) dir = -dir;
                        else if (turn < .5) dir = new Vector3(-dir.z, 0, dir.x) * (random.NextDouble() < .5 ? 1 : -1);
                    }
                    p += dir * R(.7f, 3f) * scale * (i == 0 ? 1 : .75f);
                    line.Add(p);
                    p = new Vector3(p.x, Mathf.Min(ceiling, p.y + R(1.4f, 4.5f) * scale), p.z);
                    line.Add(p);
                    if (p.y >= ceiling - .1f) break;
                }
                return line;
            }

            // Scraps of paper caught on the branches.
            void ScrapsAlong(List<Vector3> line, int count)
            {
                for (int k = 0; k < count; k++)
                {
                    int i = random.Next(1, line.Count);
                    Vector3 p = Vector3.Lerp(line[i - 1], line[i], R(0, 1)) + Flat(AnyAngle()) * R(.15f, .9f) * s + Vector3.up * R(-.6f, .6f) * s;
                    float drawn = Alpha(p);
                    if (drawn < .05f) continue;
                    Color c = scrapColors.Length > 0 ? scrapColors[random.Next(scrapColors.Length)] : Color.white;
                    Scrap(random, p, new Vector2(R(.28f, .75f), R(.22f, .6f)), c, drawn * R(.75f, 1));
                }
            }
            int PerBranch() => Mathf.RoundToInt(scrapsPerTree * .22f * D * R(.5f, 1.5f));

            // Trunk: straight up, sometimes with a sideways jog, sometimes forked near the top.
            var trunk = new List<Vector3> { new Vector3(tree.position.x, floor - .3f, tree.position.y) };
            bool fork = detail >= 1 && random.NextDouble() < .45;
            float top = floor + h * R(.88f, 1f), trunkTop = fork ? floor + h * R(.6f, .78f) : top;
            if (random.NextDouble() < .5)
            {
                float jogAt = floor + h * R(.25f, .5f);
                trunk.Add(new Vector3(trunk[0].x, jogAt, trunk[0].z));
                trunk.Add(trunk[^1] + Flat(AnyAngle()) * R(.5f, 1.4f) * s);
            }
            trunk.Add(new Vector3(trunk[^1].x, trunkTop, trunk[^1].z));
            Wire(trunk, r0, r0 * .7f, true, !fork, Alpha);
            if (fork)
            {
                float a = AnyAngle();
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 corner = trunk[^1] + Flat(a) * side * R(.8f, 2.2f) * s;
                    var arm = new List<Vector3> { trunk[^1], corner, new Vector3(corner.x, Mathf.Min(ceiling, top * R(.95f, 1.03f)), corner.z) };
                    Wire(arm, r0 * .7f, r0 * .45f, false, true, Alpha);
                    ScrapsAlong(arm, PerBranch());
                }
            }

            // Side branches step out and up like circuit traces.
            int branches = detail == 0 ? random.Next(0, 2) : random.Next(2, 6);
            for (int b = 0; b < branches; b++)
            {
                Vector3 at = PointAtHeight(trunk, floor + h * R(.3f, .85f));
                var line = Stepped(at, AnyAngle(), random.Next(1, 4), s);
                Wire(line, r0 * .55f, r0 * .32f, false, true, Alpha);
                ScrapsAlong(line, PerBranch());
                if (detail < 2 || line.Count < 3 || random.NextDouble() > .6) continue;
                // A smaller branch off one of its upright pieces.
                int k = random.Next(0, (line.Count - 1) / 2);
                Vector3 from = Vector3.Lerp(line[2 * k + 1], line[2 * k + 2], R(.3f, .8f));
                var sub = Stepped(from, AnyAngle(), random.Next(1, 3), s * .55f);
                Wire(sub, r0 * .32f, r0 * .2f, false, true, Alpha);
                ScrapsAlong(sub, PerBranch() / 2);
            }
            ScrapsAlong(trunk, PerBranch());

            // Little twig stubs.
            if (detail == 2)
                for (int n = random.Next(3, 8); n > 0; n--)
                {
                    Vector3 p = PointAtHeight(trunk, floor + h * R(.3f, .75f));
                    Vector3 dir = (Flat(AnyAngle()) + Vector3.up * R(.4f, 1.2f)).normalized;
                    Wire(new List<Vector3> { p, p + dir * R(.45f, 1.3f) * s }, r0 * .28f, r0 * .16f, false, true, Alpha);
                }

            // Where a fading tree stops being drawn, it comes apart into scraps.
            if (D < .9f)
            {
                float cut = Mathf.Clamp(h * (D * 1.25f - .3f) / Mathf.Max(.01f, (1 - D) * 1.7f), h * .05f, h);
                int count = Mathf.RoundToInt(R(10, 18) + (1 - D) * 30);
                for (int n = 0; n < 3; n++)
                    Source(new Vector3(tree.position.x, floor + cut + R(-1, 3) * s, tree.position.y),
                           Color.Lerp(scrapColors.Length > 0 ? scrapColors[random.Next(scrapColors.Length)] : Color.white,
                                      edgeColors.Length > 0 ? edgeColors[random.Next(edgeColors.Length)] : Color.white, 1 - D));
                for (int n = 0; n < count; n++)
                {
                    Vector3 p = new Vector3(tree.position.x + R(-1.8f, 1.8f) * s, floor + cut + R(-1.5f, 5f) * s, tree.position.y + R(-1.8f, 1.8f) * s);
                    Color near = scrapColors.Length > 0 ? scrapColors[random.Next(scrapColors.Length)] : Color.white;
                    Color far = edgeColors.Length > 0 ? edgeColors[random.Next(edgeColors.Length)] : near;
                    Scrap(random, p, new Vector2(R(.2f, .5f), R(.16f, .42f)), Color.Lerp(near, far, (1 - D) * R(.4f, 1)), R(.45f, .95f) * Mathf.Clamp01(D * 3));
                }
            }
        }

        void Source(Vector3 p, Color c)
        {
            c.a = 1;
            dissolvePoints.Add(p);
            dissolveColors.Add(c);
        }

        static Vector3 PointAtHeight(List<Vector3> line, float y)
        {
            for (int i = 1; i < line.Count; i++)
            {
                Vector3 a = line[i - 1], b = line[i];
                if (Mathf.Abs(b.y - a.y) > .01f && y >= Mathf.Min(a.y, b.y) && y <= Mathf.Max(a.y, b.y))
                    return Vector3.Lerp(a, b, Mathf.InverseLerp(a.y, b.y, y));
            }
            return line[^1];
        }

        /// <summary>
        /// A wire along a polyline: corners rounded a little, long runs slightly uneven, tapering
        /// from <paramref name="r0"/> to <paramref name="r1"/>. Stops where it's no longer drawn.
        /// </summary>
        void Wire(List<Vector3> line, float r0, float r1, bool flare, bool pointed, Func<Vector3, float> alpha)
        {
            var points = new List<Vector3> { line[0] };
            int wobble = 0;
            void To(Vector3 target)
            {
                Vector3 from = points[^1];
                float d = Vector3.Distance(from, target);
                if (d < .01f) return;
                int n = Mathf.Max(1, Mathf.CeilToInt(d / 2.5f));
                Vector3 across = Vector3.Cross((target - from) / d, Vector3.up);
                if (across.sqrMagnitude < .01f) across = Vector3.right;
                across.Normalize();
                for (int k = 1; k <= n; k++)
                {
                    float jitter = k < n ? Mathf.Sin(++wobble * 2.3f + line[0].x) * .04f : 0;
                    points.Add(Vector3.Lerp(from, target, k / (float)n) + across * jitter);
                }
            }
            for (int i = 1; i < line.Count - 1; i++)
            {
                Vector3 a = points[^1], b = line[i], c = line[i + 1];
                float cut = Mathf.Min(.45f, Vector3.Distance(a, b) * .4f, Vector3.Distance(b, c) * .4f);
                if (cut < .02f) { To(b); continue; }
                Vector3 p1 = b + (a - b).normalized * cut, p2 = b + (c - b).normalized * cut;
                To(p1);
                foreach (float t in new[] { .33f, .67f })
                    points.Add((1 - t) * (1 - t) * p1 + 2 * (1 - t) * t * b + t * t * p2);
                points.Add(p2);
            }
            To(line[^1]);
            if (points.Count < 2) return;

            float total = 0;
            for (int i = 1; i < points.Count; i++) total += Vector3.Distance(points[i], points[i - 1]);
            var rings = new List<Ring>();
            float along = 0;
            bool cutOff = false;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) along += Vector3.Distance(points[i], points[i - 1]);
                float drawn = alpha(points[i]);
                if (drawn <= .03f) { cutOff = true; break; }
                float r = Mathf.Lerp(r0, r1, along / Mathf.Max(.01f, total));
                if (flare && i == 0) r *= 1.7f;   // root flare
                rings.Add(new Ring { center = points[i], radius = r, drawn = drawn });
            }
            if (rings.Count < 2) return;
            var array = rings.ToArray();
            Frames(array);
            Tube(array, pointed && !cutOff);
        }

        /// <summary>A small square of paper, hanging at any angle; it flutters in the shader.</summary>
        void Scrap(Random random, Vector3 center, Vector2 size, Color color, float drawn)
        {
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var q = Quaternion.Euler(R(-30, 30), R(0, 360), R(-25, 25));
            Vector3 right = q * Vector3.right * size.x * .5f, up = q * Vector3.up * size.y * .5f, n = q * Vector3.forward;
            float phase = R(.01f, 1);
            color.a = drawn;
            int s = vertices.Count;
            AddVertex(center - right - up, n, color, phase);
            AddVertex(center + right - up, n, color, phase);
            AddVertex(center - right + up, n, color, phase);
            AddVertex(center + right + up, n, color, phase);
            scraps.Add(s); scraps.Add(s + 2); scraps.Add(s + 1);
            scraps.Add(s + 1); scraps.Add(s + 2); scraps.Add(s + 3);
        }

        /// <summary>
        /// The cloud of scraps at the edge of the world: thickest just inside where nothing is
        /// drawn any more, warm colours turning blue-grey further out. Partly in clumps.
        /// </summary>
        void BuildEdgeScraps(Random random)
        {
            if (edgeScraps <= 0) return;
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            float Band(Vector2 p) => 1 - Drawn(p);
            // Thickest where the drawing is coming apart: neither complete nor gone.
            // None near the scatter area's edges (the paper walls), so they never show.
            float Weight(Vector2 p)
            {
                float d = Drawn(p);
                float edge = Mathf.Min(Mathf.Min(p.x - scatterArea.xMin, scatterArea.xMax - p.x), Mathf.Min(p.y - scatterArea.yMin, scatterArea.yMax - p.y));
                return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.06f, .22f, d)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.4f, .7f, d)))
                       * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(edgeFade, edgeFade * 2.2f, edge))
                       * Mathf.Lerp(.2f, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(pathHalfWidth + 2, pathHalfWidth + 12, DistanceToPath(p))));
            }
            Vector2 InArea() => new Vector2(R(scatterArea.xMin, scatterArea.xMax), R(scatterArea.yMin, scatterArea.yMax));

            var clumps = new List<Vector3>();
            for (int attempt = 0; attempt < edgeClumps * 50 && clumps.Count < edgeClumps; attempt++)
            {
                Vector2 p = InArea();
                if (random.NextDouble() < Weight(p)) clumps.Add(new Vector3(p.x, p.y, R(3, 7)));
            }
            for (int n = 0; n < edgeScraps; n++)
            {
                Vector2 p;
                float y;
                if (clumps.Count > 0 && random.NextDouble() < .55)
                {
                    var c = clumps[random.Next(clumps.Count)];
                    float a = R(0, Mathf.PI * 2), r = c.z * Mathf.Sqrt(R(0, 1));
                    p = new Vector2(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r);
                    y = floor + R(1, 16) * (1 - .5f * r / c.z);
                }
                else
                {
                    p = InArea();
                    if (random.NextDouble() > Weight(p)) continue;
                    y = floor + Mathf.Pow(R(0, 1), 1.6f) * 22;
                }
                if (!scatterArea.Contains(p)) continue;
                float band = Mathf.Clamp01(Band(p) * R(.8f, 1.2f));
                Color near = scrapColors.Length > 0 ? scrapColors[random.Next(scrapColors.Length)] : Color.white;
                Color far = edgeColors.Length > 0 ? edgeColors[random.Next(edgeColors.Length)] : near;
                Color color = Color.Lerp(near, far, Mathf.SmoothStep(0, 1, band));
                Scrap(random, new Vector3(p.x, y, p.y), new Vector2(R(.25f, .75f), R(.2f, .6f)), color, R(.5f, 1));
                if (n % 6 == 0) Source(new Vector3(p.x, y, p.y), color);
            }
        }

        /// <summary>
        /// A patchwork of floor tiles in staggered rows. Complete where the world is drawn; elsewhere tiles
        /// go missing and fade, until there's only paper.
        /// </summary>
        void BuildTiles(Random random)
        {
            if (tileSize <= 0 || tileColors.Length == 0) return;
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            const float gap = .05f;
            float rowDepth = tileSize * .75f, y = floor + .008f;
            void Tile(float x0, float x1, float z0, float z1)
            {
                Vector2 c = new Vector2((x0 + x1) * .5f, (z0 + z1) * .5f);
                float drawn = Drawn(c);
                if (drawn < .02f) return;
                Color color = tileColors[random.Next(tileColors.Length)] * R(.92f, 1.05f);
                // Where tiles are going missing, some flake away (SketchDissolve).
                if (drawn < .7f && random.NextDouble() < .2) Source(new Vector3(c.x, y, c.y), color);
                if (random.NextDouble() > Mathf.Pow(drawn, 1.4f) * .97f) return;
                color.a = Mathf.Pow(drawn, .7f) * R(.8f, 1);
                float wobble = R(-.04f, .04f);
                int s = vertices.Count;
                AddVertex(new Vector3(x0 + gap, y, z0 + gap + wobble), Vector3.up, color, 0);
                AddVertex(new Vector3(x1 - gap, y, z0 + gap), Vector3.up, color, 0);
                AddVertex(new Vector3(x0 + gap, y, z1 - gap), Vector3.up, color, 0);
                AddVertex(new Vector3(x1 - gap, y, z1 - gap - wobble), Vector3.up, color, 0);
                tiles.Add(s); tiles.Add(s + 2); tiles.Add(s + 1);
                tiles.Add(s + 1); tiles.Add(s + 2); tiles.Add(s + 3);
            }
            for (float z = scatterArea.yMin; z < scatterArea.yMax; z += rowDepth)
            {
                float z1 = Mathf.Min(scatterArea.yMax, z + rowDepth);
                for (float x = scatterArea.xMin + R(-tileSize, 0); x < scatterArea.xMax;)
                {
                    float w = tileSize * R(.6f, 1.6f), x1 = Mathf.Min(scatterArea.xMax, x + w);
                    float x0 = Mathf.Max(scatterArea.xMin, x);
                    if (x1 - x0 > .3f)
                    {
                        if (random.NextDouble() < .2) { float zm = Mathf.Lerp(z, z1, R(.35f, .65f)); Tile(x0, x1, z, zm); Tile(x0, x1, zm, z1); }
                        else Tile(x0, x1, z, z1);
                    }
                    x += w;
                }
            }
        }

        // Parallel-transported frames along the rings, so the tube doesn't twist.
        static void Frames(Ring[] rings)
        {
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < rings.Length; i++)
            {
                Vector3 a = rings[Mathf.Max(0, i - 1)].center, b = rings[Mathf.Min(rings.Length - 1, i + 1)].center;
                Vector3 tangent = (b - a).normalized;
                Vector3 n = i == 0 ? Vector3.Cross(tangent, Mathf.Abs(tangent.y) < .9f ? Vector3.up : Vector3.right) : previous - tangent * Vector3.Dot(previous, tangent);
                n.Normalize();
                rings[i].normal = n;
                rings[i].binormal = Vector3.Cross(tangent, n);
                previous = n;
            }
        }

        /// <summary>A tapered tube (and its outline hull), closed with a point if it's a twig end.</summary>
        void Tube(Ring[] rings, bool pointed)
        {
            int fillStart = vertices.Count;
            AddRings(rings, false);
            int hullStart = vertices.Count;
            AddRings(rings, true);
            for (int i = 0; i < rings.Length - 1; i++)
                for (int j = 0; j < Sides; j++)
                {
                    int j1 = (j + 1) % Sides;
                    int a = i * Sides + j, b = i * Sides + j1, c = (i + 1) * Sides + j, d = (i + 1) * Sides + j1;
                    Vector3 outward = rings[i].normal * Mathf.Cos(Angle(j + .5f)) + rings[i].binormal * Mathf.Sin(Angle(j + .5f));
                    Quad(fill, fillStart, a, b, c, d, outward, false);
                    Quad(ink, hullStart, a, b, c, d, outward, true);
                }
            if (!pointed) return;
            Ring last = rings[rings.Length - 1];
            Vector3 tip = last.center + (last.center - rings[rings.Length - 2].center).normalized * last.radius * 3;
            Vector3 tipNormal = (tip - last.center).normalized;
            foreach (var (list, start, hull) in new[] { (fill, fillStart, false), (ink, hullStart, true) })
            {
                int t = vertices.Count;
                AddVertex(tip, tipNormal, last.drawn, hull ? OutlineWidth(last.radius) * .6f : 0);
                int ring = start + (rings.Length - 1) * Sides;
                for (int j = 0; j < Sides; j++)
                {
                    Vector3 outward = (tipNormal + last.normal * Mathf.Cos(Angle(j + .5f)) + last.binormal * Mathf.Sin(Angle(j + .5f))).normalized;
                    Triangle(list, ring + j, ring + (j + 1) % Sides, t, outward, hull);
                }
            }
        }

        static float Angle(float j) => j / Sides * Mathf.PI * 2;
        static float OutlineWidth(float radius) => Mathf.Clamp(radius * .22f, .018f, .07f);

        void AddRings(Ring[] rings, bool hull)
        {
            foreach (var r in rings)
                for (int j = 0; j < Sides; j++)
                {
                    Vector3 n = r.normal * Mathf.Cos(Angle(j)) + r.binormal * Mathf.Sin(Angle(j));
                    AddVertex(r.center + n * r.radius, n, r.drawn, hull ? OutlineWidth(r.radius) : 0);
                }
        }

        void AddVertex(Vector3 p, Vector3 n, float drawn, float outline)
        {
            vertices.Add(p);
            normals.Add(n);
            colors.Add(new Color(1, 1, 1, drawn));
            uvs.Add(new Vector2(outline, 0));
        }

        /// <summary>A coloured vertex (alpha = how drawn); <paramref name="phase"/> above 0 makes it flutter.</summary>
        void AddVertex(Vector3 p, Vector3 n, Color color, float phase)
        {
            vertices.Add(p);
            normals.Add(n);
            colors.Add(color);
            uvs.Add(new Vector2(0, phase));
        }

        void Quad(List<int> list, int start, int a, int b, int c, int d, Vector3 outward, bool inward)
        {
            Triangle(list, start + a, start + b, start + c, outward, inward);
            Triangle(list, start + b, start + d, start + c, outward, inward);
        }

        /// <summary>Adds a triangle facing along <paramref name="outward"/> (or away from it).</summary>
        void Triangle(List<int> list, int a, int b, int c, Vector3 outward, bool inward)
        {
            Vector3 n = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            bool faces = Vector3.Dot(n, outward) > 0;
            if (faces == !inward) { list.Add(a); list.Add(b); list.Add(c); }
            else { list.Add(a); list.Add(c); list.Add(b); }
        }

        // ------------------------------------------------------------------ ground marks

        /// <summary>A flat pencil stroke on the ground through the given points.</summary>
        void Stroke(IList<Vector2> points, float width, float darkness, float minimum = 0)
        {
            var points3 = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++) points3[i] = new Vector3(points[i].x, floor + .02f, points[i].y);
            Stroke(points3, Vector3.up, width, darkness, minimum);
        }

        /// <summary>A pencil stroke through the given points, lying in the plane facing <paramref name="normal"/>.</summary>
        /// <param name="minimum">How drawn the stroke stays however faded the world is there (1 = never fades).</param>
        void Stroke(IList<Vector3> points, Vector3 normal, float width, float darkness, float minimum = 0)
        {
            if (points.Count < 2) return;
            int start = vertices.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 a = points[Mathf.Max(0, i - 1)], b = points[Mathf.Min(points.Count - 1, i + 1)];
                Vector3 side = Vector3.Cross(normal, (b - a).normalized).normalized;
                float taper = Mathf.Sin(Mathf.PI * Mathf.Lerp(.08f, .92f, i / (float)(points.Count - 1)));
                float w = width * (.5f + .5f * taper);
                float drawn = minimum >= 1 ? 1 : Mathf.Max(minimum, Drawn(new Vector2(points[i].x, points[i].z)));
                float alpha = drawn * darkness * (.4f + .6f * taper);
                foreach (float s in new[] { -1f, 1f })
                    AddVertex(points[i] + side * w * .5f * s, normal, alpha, 0);
            }
            for (int i = 0; i < points.Count - 1; i++)
            {
                int a = start + i * 2;
                marks.Add(a); marks.Add(a + 2); marks.Add(a + 1);
                marks.Add(a + 1); marks.Add(a + 2); marks.Add(a + 3);
            }
        }

        void BuildPath(Random random)
        {
            if (path.Length < 2) return;
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var total = new float[path.Length];
            for (int i = 1; i < path.Length; i++) total[i] = total[i - 1] + Vector2.Distance(path[i], path[i - 1]);
            float length = total[^1];
            (Vector2 p, Vector2 side) At(float s)
            {
                int i = 1;
                while (i < path.Length - 1 && total[i] < s) i++;
                float t = Mathf.InverseLerp(total[i - 1], total[i], s);
                Vector2 tangent = (path[i] - path[i - 1]).normalized;
                return (Vector2.Lerp(path[i - 1], path[i], t), new Vector2(tangent.y, -tangent.x));
            }
            foreach (float edge in new[] { -1f, 1f })
            {
                float phase = R(0, 10);
                for (float s = R(0, 1); s < length;)
                {
                    float strokeLength = R(1.5f, 4.5f);
                    var points = new List<Vector2>();
                    for (float u = s; u <= Mathf.Min(length, s + strokeLength); u += .35f)
                    {
                        var (p, side) = At(u);
                        float wobble = Mathf.Sin(u * .9f + phase) * .25f + Mathf.Sin(u * 2.7f + phase * 2) * .08f;
                        points.Add(p + side * (edge * pathHalfWidth + wobble));
                    }
                    // The edges thin out where the world fades, but never so much that you lose the way.
                    float faded = 1 - Drawn(points[0]);
                    Stroke(points, R(.04f, .06f), R(.8f, 1f), PathMinimum);
                    s += strokeLength + R(.3f, 1.2f) * (1 + faded * .6f);
                }
            }
            // Toward its end the path itself comes apart into flakes.
            for (float s = length * .35f; s < length; s += 1.2f)
            {
                var (p, side) = At(s);
                p += side * R(-pathHalfWidth, pathHalfWidth);
                Color c = edgeColors.Length > 0 ? edgeColors[random.Next(edgeColors.Length)] : Color.grey;
                Source(new Vector3(p.x, floor + .05f, p.y), Color.Lerp(scrapColors.Length > 0 ? scrapColors[random.Next(scrapColors.Length)] : c, c, s / length));
            }
            // A few loose scuffs along the middle.
            for (int i = 0; i < 24; i++)
            {
                var (p, side) = At(R(0, length));
                p += side * R(-pathHalfWidth * .6f, pathHalfWidth * .6f);
                Vector2 dir = (At(Mathf.Min(length, Vector2.Distance(p, path[0]) + 1)).p - p).normalized;
                if (dir.sqrMagnitude < .5f) dir = Vector2.up;
                float l = R(.3f, .8f);
                Stroke(new[] { p, p + dir * l * .5f + side * .05f, p + dir * l }, .03f, R(.4f, .7f), PathMinimum);
            }
        }

        void BuildTufts(Random random)
        {
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            for (int n = 0; n < tufts; n++)
            {
                Vector2 p = new Vector2(R(scatterArea.xMin, scatterArea.xMax), R(scatterArea.yMin, scatterArea.yMax));
                float drawn = Drawn(p);
                if (random.NextDouble() > drawn * drawn) continue;
                int blades = random.Next(3, 6);
                for (int b = 0; b < blades; b++)
                {
                    float a = R(-.9f, .9f);
                    float height = R(.18f, .5f);
                    Vector3 root = new Vector3(p.x + R(-.12f, .12f), floor, p.y + R(-.12f, .12f));
                    Vector3 tip = root + new Vector3(Mathf.Sin(a) * height * .6f, height, R(-.1f, .1f));
                    Vector3 across = new Vector3(Mathf.Cos(a), -Mathf.Sin(a) * .3f, 0).normalized * .025f;
                    int s = vertices.Count;
                    float alpha = drawn * R(.6f, 1);
                    AddVertex(root - across, Vector3.back, alpha, 0);
                    AddVertex(root + across, Vector3.back, alpha, 0);
                    AddVertex(tip, Vector3.back, alpha * .7f, 0);
                    marks.Add(s); marks.Add(s + 2); marks.Add(s + 1);
                }
            }
        }

        void BuildPebbles(Random random)
        {
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            for (int n = 0; n < pebbles; n++)
            {
                Vector2 c = new Vector2(R(scatterArea.xMin, scatterArea.xMax), R(scatterArea.yMin, scatterArea.yMax));
                if (random.NextDouble() > Drawn(c)) continue;
                Vector2 size = new Vector2(R(.12f, .3f), R(.08f, .2f));
                float turn = R(0, Mathf.PI), gap = R(.3f, 1.2f);
                var points = new List<Vector2>();
                for (float a = gap; a <= Mathf.PI * 2 + .15f; a += .35f)
                {
                    Vector2 q = new Vector2(Mathf.Cos(a) * size.x, Mathf.Sin(a) * size.y);
                    points.Add(c + new Vector2(q.x * Mathf.Cos(turn) - q.y * Mathf.Sin(turn), q.x * Mathf.Sin(turn) + q.y * Mathf.Cos(turn)));
                }
                Stroke(points, .03f, R(.6f, .9f));
            }
        }

        /// <summary>
        /// A door drawn round an opening in a paper wall: a doubled, overshooting frame and a casing
        /// (a round hole gets doubled, overshooting circles and a hatched ring).
        /// Doors are always fully drawn, whatever the world round them.
        /// </summary>
        void BuildDoorway(Doorway door, Random random)
        {
            if (door.radius > 0) { BuildRoundDoorway(door, random); return; }
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            Vector3 inward = new Vector3(door.inward.x, 0, door.inward.y).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, inward);
            Vector3 origin = new Vector3(door.center.x, floor, door.center.y) + inward * .04f;
            Vector3 At(float x, float y) => origin + right * x + Vector3.up * y;
            void Line(float x0, float y0, float x1, float y1, float width, float darkness)
            {
                var points = new List<Vector3>();
                Vector2 wobble = new Vector2(R(-.04f, .04f), R(-.04f, .04f));
                for (int i = 0; i <= 8; i++)
                {
                    float t = i / 8f;
                    float bow = Mathf.Sin(Mathf.PI * t) * R(-.03f, .03f);
                    points.Add(At(Mathf.Lerp(x0, x1, t) + wobble.x + bow, Mathf.Lerp(y0, y1, t) + wobble.y + bow));
                }
                Stroke(points, inward, width, darkness, 1);
            }
            float hw = door.width * .5f, h = door.height;
            foreach (float margin in new[] { .12f, .55f })
            {
                float over = R(.2f, .45f), x = hw + margin, top = h + margin;
                for (int pass = 0; pass < 2; pass++)
                {
                    float dark = pass == 0 ? R(.8f, 1f) : R(.35f, .6f);
                    Line(-x, -.05f, -x, top + over, .05f, dark);
                    Line(x, -.05f, x, top + over, .05f, dark);
                    Line(-x - over, top, x + over, top, .05f, dark);
                }
            }
            // Hatching on the casing, darker toward the opening.
            for (float y = .3f; y < h + .4f; y += .22f)
                foreach (float s in new[] { -1f, 1f })
                    Line(s * (hw + .17f), y, s * (hw + .5f), y + .3f, .025f, R(.35f, .6f));
            for (float x = -hw; x < hw; x += .22f)
                Line(x, h + .17f, x + .3f, h + .5f, .025f, R(.35f, .6f));
        }

        void BuildRoundDoorway(Doorway door, Random random)
        {
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            Vector3 inward = new Vector3(door.inward.x, 0, door.inward.y).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, inward);
            Vector3 centre = new Vector3(door.center.x, floor + door.centerHeight, door.center.y) + inward * .04f;
            float lowest = floor + .03f;
            // An arc of the circle, broken where it would dip under the floor.
            void Arc(float radius, float from, float to, float width, float darkness, float wobble)
            {
                var points = new List<Vector3>();
                float phase = R(0, 10);
                int steps = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(to - from) * radius / .25f));
                for (int i = 0; i <= steps; i++)
                {
                    float a = Mathf.Lerp(from, to, i / (float)steps);
                    float r = radius + Mathf.Sin(a * 3 + phase) * wobble + Mathf.Sin(a * 7 + phase * 2) * wobble * .4f;
                    Vector3 p = centre + right * Mathf.Cos(a) * r + Vector3.up * Mathf.Sin(a) * r;
                    if (p.y < lowest)
                    {
                        if (points.Count > 1) Stroke(points, inward, width, darkness, 1);
                        points.Clear();
                        continue;
                    }
                    points.Add(p);
                }
                if (points.Count > 1) Stroke(points, inward, width, darkness, 1);
            }
            foreach (float margin in new[] { .1f, .5f })
                for (int pass = 0; pass < 2; pass++)
                {
                    float start = R(0, Mathf.PI * 2);
                    Arc(door.radius + margin + R(-.04f, .04f), start, start + Mathf.PI * 2 + R(.3f, .7f), .055f,
                        pass == 0 ? R(.85f, 1f) : R(.35f, .6f), .05f);
                }
            // Hatching round the rim, darker toward the hole.
            for (float a = 0; a < Mathf.PI * 2; a += .2f / door.radius * 1.4f)
            {
                Vector3 d = right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a), along = right * -Mathf.Sin(a) + Vector3.up * Mathf.Cos(a);
                Vector3 p0 = centre + d * (door.radius + .16f), p1 = centre + d * (door.radius + R(.45f, .7f)) + along * .22f;
                if (p0.y < lowest || p1.y < lowest) continue;
                Stroke(new[] { p0, Vector3.Lerp(p0, p1, .5f), p1 }, inward, .025f, R(.35f, .65f), 1);
            }
        }
    }
}

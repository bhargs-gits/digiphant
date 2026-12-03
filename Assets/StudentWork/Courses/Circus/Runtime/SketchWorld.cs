using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ABA.Circus
{
    /// <summary>
    /// The End of the World: bare trees and ground marks drawn in pencil on white paper (see the
    /// ABA/Circus/Sketch shader). Near the heart of the area everything is fully drawn; further out
    /// trees lose their branches, fade from the top down and their lines break up, until there is
    /// nothing but paper.
    ///
    /// One mesh, three submeshes and materials: tree surfaces (hatched), tree outlines (a hull with
    /// reversed triangles, pushed out in the shader) and ground marks. Rebuilt from the settings
    /// below whenever the object is enabled, so the scene only stores the settings.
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

        [Header("Fading")]
        [Tooltip("Where the world is most complete.")]
        public Vector2 heart;
        [Tooltip("Distance from the heart where things start to fade, and where nothing is left.")]
        public float fadeStart = 14, fadeEnd = 50;

        [Header("Ground marks")]
        [Tooltip("Centre line of the pencilled path.")]
        public Vector2[] path = Array.Empty<Vector2>();
        public float pathHalfWidth = 2.4f;
        [Tooltip("Area to scatter grass tufts and pebbles in (x, z, width, depth).")]
        public Rect scatterArea;
        public int tufts = 500, pebbles = 60;
        public int seed = 3;
        [Tooltip("Ground hatching under each tree is drawn on the side away from this (course XZ).")]
        public Vector2 lightFrom = new Vector2(-.5f, -.45f);

        [Serializable]
        public struct Doorway
        {
            [Tooltip("Bottom centre of the opening, on the wall's face (course XZ).")]
            public Vector2 center;
            [Tooltip("Direction from the wall into the area.")]
            public Vector2 inward;
            public float width, height;
        }
        [Tooltip("Openings in the paper walls, outlined in pencil so they read as doors.")]
        public Doorway[] doorways = Array.Empty<Doorway>();

        const int Sides = 7;
        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> fill = new List<int>(), ink = new List<int>(), marks = new List<int>();

        void OnEnable() => Rebuild();

        void OnDisable()
        {
            if (mesh) DestroyImmediate(mesh);
            mesh = null;
        }

        /// <summary>How much of the world is drawn at a point: 1 near the heart, 0 past the fade.</summary>
        public float Drawn(Vector2 p) => 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(fadeStart, fadeEnd, Vector2.Distance(p, heart)));

        public void Rebuild()
        {
            vertices.Clear(); normals.Clear(); colors.Clear(); uvs.Clear();
            fill.Clear(); ink.Clear(); marks.Clear();

            foreach (var tree in trees) BuildTree(tree);
            var random = new Random(seed);
            BuildPath(random);
            BuildTufts(random);
            BuildPebbles(random);
            foreach (var tree in trees) BuildTreeShadow(tree, new Random(tree.seed + 1000));
            foreach (var door in doorways) BuildDoorway(door, random);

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
            mesh.subMeshCount = 3;
            mesh.SetTriangles(fill, 0, false);
            mesh.SetTriangles(ink, 1, false);
            mesh.SetTriangles(marks, 2, false);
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
            float h = tree.height;
            float D = tree.drawn;
            // Fully drawn trees keep their twigs; fading ones lose the small branches first.
            int maxDepth = D > .62f ? 3 : D > .3f ? 2 : 1;
            float Alpha(Vector3 p) => Mathf.Clamp01(D * 1.25f - (1 - D) * Mathf.Clamp01((p.y - floor) / h) * 1.7f);

            Vector3 basePoint = new Vector3(tree.position.x, floor - .3f, tree.position.y);
            Vector3 lean = new Vector3(R(-.12f, .12f), 1, R(-.12f, .12f)).normalized;
            Branch(basePoint, lean, h * .42f, h * .045f, 0);

            void Branch(Vector3 start, Vector3 direction, float length, float radius, int depth)
            {
                if (Alpha(start) <= .03f) return;
                bool leaf = depth >= maxDepth;
                const int segments = 5;
                Vector3 side = Vector3.Cross(direction, new Vector3(R(-1, 1), R(-1, 1), R(-1, 1))).normalized;
                float bend = R(.04f, .12f) * length;
                float droop = depth == 0 ? 0 : R(.02f, .1f) * length * depth;
                var rings = new Ring[segments + 1];
                for (int i = 0; i <= segments; i++)
                {
                    float t = i / (float)segments;
                    Vector3 p = start + direction * length * t + side * bend * Mathf.Sin(Mathf.PI * t) + Vector3.down * droop * t * t;
                    float r = Mathf.Lerp(radius, radius * (leaf ? .12f : .62f), t);
                    if (depth == 0 && i == 0) r *= 1.5f;   // root flare
                    rings[i] = new Ring { center = p, radius = r, drawn = Alpha(p) };
                }
                Frames(rings);
                Tube(rings, leaf);

                if (leaf) return;
                int count = depth == 0 ? random.Next(3, 5) : random.Next(2, 4);
                for (int c = 0; c < count; c++)
                {
                    bool leader = c == 0;
                    float t = leader ? 1 : (depth == 0 ? R(.55f, .95f) : R(.4f, .95f));
                    int index = Mathf.Clamp(Mathf.RoundToInt(t * segments), 1, segments);
                    Ring at = rings[index];
                    Vector3 tangent = (rings[index].center - rings[index - 1].center).normalized;
                    Vector3 axis = Vector3.Cross(tangent, new Vector3(R(-1, 1), R(-1, 1), R(-1, 1))).normalized;
                    float angle = leader ? R(5, 20) : R(25, 55);
                    Vector3 dir = Quaternion.AngleAxis(angle, axis) * tangent;
                    dir = (dir + Vector3.up * (depth == 0 ? .35f : .15f)).normalized;
                    float childLength = length * (leader ? R(.7f, .85f) : R(.5f, .75f)) * (depth == 0 ? 1.2f : 1);
                    Branch(at.center - tangent * at.radius * .5f, dir, childLength, at.radius * (leader ? .9f : R(.55f, .7f)), depth + 1);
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
        void Stroke(IList<Vector2> points, float width, float darkness)
        {
            var points3 = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++) points3[i] = new Vector3(points[i].x, floor + .02f, points[i].y);
            Stroke(points3, Vector3.up, width, darkness);
        }

        /// <summary>A pencil stroke through the given points, lying in the plane facing <paramref name="normal"/>.</summary>
        void Stroke(IList<Vector3> points, Vector3 normal, float width, float darkness)
        {
            if (points.Count < 2) return;
            int start = vertices.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 a = points[Mathf.Max(0, i - 1)], b = points[Mathf.Min(points.Count - 1, i + 1)];
                Vector3 side = Vector3.Cross(normal, (b - a).normalized).normalized;
                float taper = Mathf.Sin(Mathf.PI * Mathf.Lerp(.08f, .92f, i / (float)(points.Count - 1)));
                float w = width * (.5f + .5f * taper);
                float alpha = Drawn(new Vector2(points[i].x, points[i].z)) * darkness * (.4f + .6f * taper);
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
                    Stroke(points, R(.035f, .06f), R(.7f, 1f));
                    s += strokeLength + R(.3f, 1.4f);
                }
            }
            // A few loose scuffs along the middle.
            for (int i = 0; i < 24; i++)
            {
                var (p, side) = At(R(0, length));
                p += side * R(-pathHalfWidth * .6f, pathHalfWidth * .6f);
                Vector2 dir = (At(Mathf.Min(length, Vector2.Distance(p, path[0]) + 1)).p - p).normalized;
                if (dir.sqrMagnitude < .5f) dir = Vector2.up;
                float l = R(.3f, .8f);
                Stroke(new[] { p, p + dir * l * .5f + side * .05f, p + dir * l }, .03f, R(.4f, .7f));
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

        /// <summary>A door drawn round an opening in a paper wall: a doubled, overshooting frame and a casing.</summary>
        void BuildDoorway(Doorway door, Random random)
        {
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
                Stroke(points, inward, width, darkness);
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

        /// <summary>Parallel pencil strokes on the ground on the tree's shadow side.</summary>
        void BuildTreeShadow(Tree tree, Random random)
        {
            if (tree.drawn < .25f) return;
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            Vector2 away = -lightFrom.normalized;
            Vector2 across = new Vector2(away.y, -away.x);
            Vector2 hatch = (away + across * .9f).normalized;
            float reach = tree.height * .35f, r = tree.height * .045f;
            int count = Mathf.RoundToInt(R(7, 12) * tree.drawn);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Mathf.Max(1, count - 1);
                Vector2 center = tree.position + away * (r + t * reach) + across * R(-.3f, .3f);
                float l = Mathf.Lerp(1.4f, .5f, t) * R(.8f, 1.2f);
                Stroke(new[] { center - hatch * l * .5f, center, center + hatch * l * .5f }, .03f, tree.drawn * R(.5f, .8f));
            }
        }
    }
}

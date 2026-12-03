using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ABA.Circus
{
    /// <summary>
    /// The garden's plants, generated from settings: grass, ferns with curled fiddleheads, bell
    /// flowers, tulips, daisies, glowing orbs, lotus on the ponds and broad-leaved ground cover,
    /// planted in patches (ellipses, bands along a line, or polygons). Also strands hung along
    /// sagging lines: strings of fairy lights, and garlands of hanging (wisteria-like) flowers.
    /// One mesh for the ABA/Circus/Plant shader: vertex colour = colour, vertex alpha = glow,
    /// UV1 = (how far it sways, phase). Rebuilt whenever the object is enabled, so the scene only
    /// stores the settings. Positions are in the parent's space (the course).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GardenFlora : MonoBehaviour
    {
        public enum Kind { Grass, Fern, Bell, Tulip, Daisy, Orb, Lotus, Leaves, Sparkle }

        [Serializable]
        public struct Species
        {
            public Kind kind;
            public Color color;
            [Range(0, 1)] public float glow;
            [Tooltip("How often it's picked, relative to the others in the patch.")]
            public float weight;
            [Tooltip("Size multiplier (1 = normal).")]
            public float size;
        }

        [Serializable]
        public struct Patch
        {
            public string name;
            [Tooltip("Ellipse: centre and radii (used when Line and Polygon are empty).")]
            public Vector2 center, radii;
            public float angle;
            [Tooltip("Ellipse only: an ellipse left unplanted (offset from the centre, same angle), e.g. for another patch.")]
            public Vector2 holeOffset, holeRadii;
            [Tooltip("Band along a line, Width wide (tapering to End Width).")]
            public Vector2[] line;
            public float width, endWidth;
            [Tooltip("Any outline.")]
            public Vector2[] polygon;
            [Tooltip("Polygon only: an outline inside it left unplanted, e.g. for another patch.")]
            public Vector2[] hole;
            [Tooltip("Plants per square unit.")]
            public float density;
            [Tooltip("0 = even all over; up to 1 = thinning out toward the edge.")]
            [Range(0, 1)] public float edgeThin;
            [Tooltip("Plant on the water surface (lotus).")]
            public bool onWater;
            [Tooltip("Ignore the clear zones (for beds that are meant to sit in them).")]
            public bool ignoreClear;
            public Species[] species;
        }

        [Serializable]
        public struct Strand
        {
            [Tooltip("Hanging points; it sags between each pair.")]
            public Vector3[] points;
            [Tooltip("Sag at the middle of each span, as a share of its length.")]
            public float sag;
            [Tooltip("Distance between bulbs or flower clusters.")]
            public float spacing;
            [Tooltip("False: a string of lights. True: hanging flower clusters.")]
            public bool flowers;
            [Tooltip("How long each flower cluster hangs.")]
            public float length;
            public Color color, color2;
            [Range(0, 1)] public float glow;
        }

        [Serializable]
        public struct Clear
        {
            [Tooltip("A line (or a single point) and how far either side of it stays clear.")]
            public Vector2[] line;
            public float halfWidth;
        }

        public float floor;
        public int seed = 5;
        [Tooltip("Nothing is planted outside this (course XZ).")]
        public Rect bounds;
        public Patch[] patches = Array.Empty<Patch>();
        public Strand[] strands = Array.Empty<Strand>();
        [Tooltip("Paths, ponds and the like where nothing grows.")]
        public Clear[] clear = Array.Empty<Clear>();

        public int VertexCount => vertices.Count;

        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<Vector2> sway = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        Random random;
        float phase;     // this plant's sway phase
        Vector3 root;    // this plant's root, for the sway weight

        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

        void OnEnable() => Rebuild();

        void OnDisable()
        {
            if (mesh) DestroyImmediate(mesh);
            mesh = null;
        }

        public void Rebuild()
        {
            vertices.Clear(); normals.Clear(); colors.Clear(); sway.Clear(); triangles.Clear();
            random = new Random(seed);
            foreach (var p in patches) Plant(p);
            foreach (var s in strands) Hang(s);

            if (!mesh) mesh = new Mesh { name = "Garden Flora", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(1, sway);
            mesh.SetTriangles(triangles, 0, false);
            mesh.RecalculateBounds();
            // Room for the sway.
            var b = mesh.bounds;
            b.Expand(1);
            mesh.bounds = b;
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ placing

        void Plant(Patch p)
        {
            if (p.species == null || p.species.Length == 0 || p.density <= 0) return;
            Rect box = Bounds(p);
            float cell = 1 / Mathf.Sqrt(p.density);
            float totalWeight = 0;
            foreach (var s in p.species) totalWeight += Mathf.Max(0, s.weight);
            if (totalWeight <= 0) return;
            for (float z = box.yMin; z < box.yMax; z += cell)
                for (float x = box.xMin; x < box.xMax; x += cell)
                {
                    Vector2 at = new Vector2(x + R(0, cell), z + R(0, cell));
                    float inside = Inside(p, at);   // 1 at the centre, 0 at the edge, < 0 outside
                    if (inside < 0) continue;
                    if (p.edgeThin > 0 && R(0, 1) > Mathf.Lerp(1, Mathf.Clamp01(inside * 2.5f), p.edgeThin)) continue;
                    if (bounds.width > 0 && !bounds.Contains(at)) continue;
                    if (!p.ignoreClear && IsClear(at)) continue;
                    float pick = R(0, totalWeight);
                    Species species = p.species[0];
                    foreach (var s in p.species)
                    {
                        pick -= Mathf.Max(0, s.weight);
                        if (pick <= 0) { species = s; break; }
                    }
                    Grow(species, Flat(at, floor + (p.onWater ? .03f : 0)));
                }
        }

        static Rect Bounds(Patch p)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            void Add(Vector2 v, float pad) { min = Vector2.Min(min, v - Vector2.one * pad); max = Vector2.Max(max, v + Vector2.one * pad); }
            if (p.polygon != null && p.polygon.Length >= 3) foreach (var v in p.polygon) Add(v, 0);
            else if (p.line != null && p.line.Length >= 2) foreach (var v in p.line) Add(v, Mathf.Max(p.width, p.endWidth) * .5f);
            else Add(p.center, Mathf.Max(p.radii.x, p.radii.y));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>How far inside the patch: 1 deep inside, 0 at the edge, negative outside.</summary>
        static float Inside(Patch p, Vector2 at)
        {
            if (p.polygon != null && p.polygon.Length >= 3)
            {
                if (!InPolygon(p.polygon, at)) return -1;
                if (p.hole != null && p.hole.Length >= 3 && InPolygon(p.hole, at)) return -1;
                float d = float.MaxValue;
                for (int i = 0; i < p.polygon.Length; i++)
                    d = Mathf.Min(d, SegmentDistance(at, p.polygon[i], p.polygon[(i + 1) % p.polygon.Length]));
                return Mathf.Clamp01(d / 4);
            }
            if (p.line != null && p.line.Length >= 2)
            {
                float total = 0, best = float.MaxValue, bestAlong = 0;
                for (int i = 1; i < p.line.Length; i++)
                {
                    Vector2 a = p.line[i - 1], b = p.line[i];
                    float seg = Vector2.Distance(a, b);
                    float t = Mathf.Clamp01(Vector2.Dot(at - a, b - a) / Mathf.Max(1e-6f, seg * seg));
                    float d = Vector2.Distance(at, a + (b - a) * t);
                    if (d < best) { best = d; bestAlong = total + t * seg; }
                    total += seg;
                }
                float half = Mathf.Lerp(p.width, p.endWidth > 0 ? p.endWidth : p.width, bestAlong / Mathf.Max(.01f, total)) * .5f;
                return half <= 0 ? -1 : 1 - best / half;
            }
            float r = p.angle * Mathf.Deg2Rad;
            Vector2 local = at - p.center;
            local = new Vector2(local.x * Mathf.Cos(r) + local.y * Mathf.Sin(r), -local.x * Mathf.Sin(r) + local.y * Mathf.Cos(r));
            float e = new Vector2(local.x / Mathf.Max(.01f, p.radii.x), local.y / Mathf.Max(.01f, p.radii.y)).magnitude;
            if (p.holeRadii.x > 0 && p.holeRadii.y > 0)
            {
                Vector2 h = at - p.center - p.holeOffset;
                h = new Vector2(h.x * Mathf.Cos(r) + h.y * Mathf.Sin(r), -h.x * Mathf.Sin(r) + h.y * Mathf.Cos(r));
                if (new Vector2(h.x / p.holeRadii.x, h.y / p.holeRadii.y).magnitude < 1) return -1;
            }
            return 1 - e;
        }

        bool IsClear(Vector2 at)
        {
            foreach (var c in clear)
            {
                if (c.line == null || c.line.Length == 0) continue;
                if (c.line.Length == 1) { if (Vector2.Distance(at, c.line[0]) < c.halfWidth) return true; continue; }
                for (int i = 1; i < c.line.Length; i++)
                    if (SegmentDistance(at, c.line[i - 1], c.line[i]) < c.halfWidth) return true;
            }
            return false;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        static bool InPolygon(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        static Vector3 Flat(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // ------------------------------------------------------------------ geometry basics

        int Vertex(Vector3 p, Vector3 n, Color c, float glow)
        {
            vertices.Add(p);
            normals.Add(n);
            c.a = glow;
            colors.Add(c);
            sway.Add(new Vector2(Mathf.Max(0, p.y - root.y), phase));
            return vertices.Count - 1;
        }

        void Tri(int a, int b, int c) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
        void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        /// <summary>
        /// A tapering ribbon through the points (a stem, blade or petal), Width wide at the start
        /// and End Width at the end, facing <paramref name="face"/> (it's two-sided).
        /// </summary>
        void Ribbon(IList<Vector3> points, Vector3 face, float width, float endWidth, Color c0, Color c1, float glow0, float glow1)
        {
            int n = points.Count;
            int start = vertices.Count;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 along = (points[Mathf.Min(n - 1, i + 1)] - points[Mathf.Max(0, i - 1)]).normalized;
                Vector3 side = Vector3.Cross(along, face).normalized;
                if (side.sqrMagnitude < .01f) side = Vector3.Cross(along, Vector3.right).normalized;
                Vector3 normal = Vector3.Cross(side, along).normalized;
                float w = Mathf.Lerp(width, endWidth, t) * .5f;
                Color c = Color.Lerp(c0, c1, t);
                float g = Mathf.Lerp(glow0, glow1, t);
                Vertex(points[i] - side * w, normal, c, g);
                Vertex(points[i] + side * w, normal, c, g);
            }
            for (int i = 0; i < n - 1; i++)
            {
                int a = start + i * 2;
                Quad(a, a + 1, a + 3, a + 2);
            }
        }

        /// <summary>A small low-poly ball (an octahedron, subdivided once when big).</summary>
        void Ball(Vector3 c, float r, Color color, float glow, bool round = false)
        {
            Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            int[,] faces = { { 0, 2, 4 }, { 0, 4, 3 }, { 0, 3, 5 }, { 0, 5, 2 }, { 1, 4, 2 }, { 1, 3, 4 }, { 1, 5, 3 }, { 1, 2, 5 } };
            if (!round)
            {
                int s = vertices.Count;
                foreach (var d in dirs) Vertex(c + d * r, d, color, glow);
                for (int f = 0; f < 8; f++) Tri(s + faces[f, 0], s + faces[f, 1], s + faces[f, 2]);
                return;
            }
            // Subdivided: each octant face into 4, pushed out to the sphere.
            for (int f = 0; f < 8; f++)
            {
                Vector3 a = dirs[faces[f, 0]], b = dirs[faces[f, 1]], d = dirs[faces[f, 2]];
                Vector3 ab = (a + b).normalized, bd = (b + d).normalized, da = (d + a).normalized;
                int s = vertices.Count;
                foreach (var v in new[] { a, b, d, ab, bd, da }) Vertex(c + v * r, v, color, glow);
                Tri(s, s + 3, s + 5); Tri(s + 3, s + 1, s + 4); Tri(s + 5, s + 4, s + 2); Tri(s + 3, s + 4, s + 5);
            }
        }

        // A gently curving stem from the root, leaning a little, `height` tall. Returns its points.
        Vector3[] Stem(Vector3 at, float height, float lean, int segments = 3)
        {
            float a = R(0, Mathf.PI * 2);
            Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var points = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                points[i] = at + Vector3.up * height * t + dir * lean * height * t * t;
            }
            return points;
        }

        Color Leaf(float shade = 1) => new Color(R(.08f, .14f), R(.24f, .36f), R(.1f, .16f)) * shade;

        // ------------------------------------------------------------------ plants

        void Grow(Species s, Vector3 at)
        {
            phase = R(0, 6.283f);
            root = at;
            float size = s.size > 0 ? s.size : 1;
            switch (s.kind)
            {
                case Kind.Grass: Grass(at, size, s.color); break;
                case Kind.Fern: Fern(at, size, s); break;
                case Kind.Bell: Bell(at, size, s); break;
                case Kind.Tulip: Tulip(at, size, s); break;
                case Kind.Daisy: Daisy(at, size, s); break;
                case Kind.Orb: Orb(at, size, s); break;
                case Kind.Lotus: Lotus(at, size, s); break;
                case Kind.Leaves: Leaves(at, size, s.color.a > 0 ? s.color : Leaf(), 0); break;
                case Kind.Sparkle: Sparkle(at, size, s); break;
            }
        }

        // A tuft of 4 to 7 curved, pointed blades.
        void Grass(Vector3 at, float size, Color tint)
        {
            int blades = random.Next(4, 8);
            Color baseColor = tint.a > 0 ? tint : new Color(.07f, .17f, .08f);
            for (int b = 0; b < blades; b++)
            {
                float a = R(0, Mathf.PI * 2);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 foot = at + dir * R(0, .08f) * size;
                float h = R(.25f, .6f) * size, bend = R(.1f, .35f);
                var pts = new[] { foot, foot + Vector3.up * h * .45f + dir * h * bend * .2f, foot + Vector3.up * h * .8f + dir * h * bend * .6f, foot + Vector3.up * h * .95f + dir * h * bend };
                Color tip = baseColor * R(1.4f, 2f);
                Ribbon(pts, Vector3.Cross(dir, Vector3.up), R(.04f, .07f) * size, 0, baseColor * .7f, tip, 0, 0);
            }
        }

        // Broad leaves fanning out from the ground.
        void Leaves(Vector3 at, float size, Color color, float glow)
        {
            int count = random.Next(3, 6);
            float start = R(0, Mathf.PI * 2);
            for (int i = 0; i < count; i++)
            {
                float a = start + i / (float)count * Mathf.PI * 2 + R(-.3f, .3f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float len = R(.25f, .45f) * size, rise = R(.08f, .2f) * size;
                var pts = new[] { at, at + dir * len * .35f + Vector3.up * rise, at + dir * len * .75f + Vector3.up * rise * 1.1f, at + dir * len + Vector3.up * rise * .6f };
                Ribbon(pts, Vector3.up, len * .18f, 0, color * .8f, color * 1.25f, glow, glow);
            }
        }

        // Arching fronds and a couple of curled fiddleheads; tips glow faintly.
        void Fern(Vector3 at, float size, Species s)
        {
            Color green = s.color.a > 0 ? s.color : new Color(.12f, .34f, .16f);
            int fronds = random.Next(4, 7);
            for (int f = 0; f < fronds; f++)
            {
                float a = R(0, Mathf.PI * 2);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float len = R(.6f, 1.1f) * size;
                var pts = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    float t = i / 5f;
                    pts[i] = at + dir * len * t * .8f + Vector3.up * len * Mathf.Sin(t * Mathf.PI * .8f) * .7f;
                }
                Ribbon(pts, Vector3.Cross(dir, Vector3.up), .05f * size, .02f * size, green * .6f, green * 1.3f, 0, s.glow * .4f);
                // Leaflets along the frond.
                for (int i = 1; i < 5; i++)
                {
                    Vector3 side = Vector3.Cross(dir, Vector3.up) * (i % 2 == 0 ? 1 : -1);
                    float l = len * .22f * (1 - i / 6f);
                    for (int k = -1; k <= 1; k += 2)
                        Ribbon(new[] { pts[i], pts[i] + side * k * l + Vector3.down * l * .25f }, Vector3.up, l * .45f, 0, green, green * 1.2f, 0, s.glow * .3f);
                }
            }
            int curls = random.Next(1, 3);
            for (int c = 0; c < curls; c++)
            {
                float a = R(0, Mathf.PI * 2);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float h = R(.6f, 1f) * size, r0 = .14f * size;
                var pts = new List<Vector3>();
                for (int i = 0; i <= 6; i++) pts.Add(at + Vector3.up * h * i / 6f + dir * .05f * i * size);
                Vector3 top = pts[pts.Count - 1];
                for (int i = 1; i <= 14; i++)
                {
                    float t = i / 14f, ang = t * Mathf.PI * 2.2f, r = r0 * (1 - t * .75f);
                    pts.Add(top + Vector3.up * r0 + (dir * Mathf.Sin(ang) - Vector3.up * Mathf.Cos(ang)) * r);
                }
                Ribbon(pts, Vector3.Cross(dir, Vector3.up), .045f * size, .02f * size, green * .7f, Color.Lerp(green, s.color.a > 0 ? s.color : green, .5f) * 1.6f, 0, s.glow);
            }
        }

        // A curved stem with drooping glowing bells along its top.
        void Bell(Vector3 at, float size, Species s)
        {
            float h = R(.7f, 1.3f) * size;
            var stem = Stem(at, h, R(.1f, .3f), 4);
            Ribbon(stem, Vector3.Cross(stem[stem.Length - 1] - stem[0], Vector3.up) + Vector3.forward * .01f, .03f * size, .015f * size, Leaf(.7f), Leaf(), 0, 0);
            Leaves(at, size * .8f, Leaf(), 0);
            int bells = random.Next(3, 6);
            Vector3 top = stem[stem.Length - 1];
            Vector3 axis = (top - stem[stem.Length - 2]).normalized;
            for (int b = 0; b < bells; b++)
            {
                float t = b / (float)bells;
                Vector3 hang = Vector3.Lerp(top, stem[stem.Length - 3], t * .9f);
                float a = b * 2.4f + R(-.3f, .3f);
                Vector3 off = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .07f * size;
                float r = (.09f - t * .03f) * size * R(.85f, 1.15f);
                BellHead(hang + off + Vector3.down * r * .3f, r, s.color * R(.85f, 1.15f), s.glow);
            }
            // A bud at the tip.
            Ball(top + axis * .04f * size, .04f * size, s.color * .8f, s.glow * .7f);
        }

        // An upside-down cup with a flared lip.
        void BellHead(Vector3 top, float r, Color color, float glow)
        {
            const int sides = 6;
            float[] ringY = { 0, -.7f, -1.3f, -1.5f };
            float[] ringR = { .25f, .85f, 1f, 1.35f };
            int s = vertices.Count;
            for (int i = 0; i < ringY.Length; i++)
                for (int j = 0; j < sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Vertex(top + d * ringR[i] * r + Vector3.up * ringY[i] * r, (d + Vector3.up * .3f).normalized, color * (i == 0 ? .6f : 1), glow * (i == 0 ? .5f : 1));
                }
            for (int i = 0; i < ringY.Length - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = s + i * sides + j, b = s + i * sides + (j + 1) % sides;
                    Quad(a, b, b + sides, a + sides);
                }
        }

        // A tall stem with a cup of five petals.
        void Tulip(Vector3 at, float size, Species s)
        {
            float h = R(.5f, .9f) * size;
            var stem = Stem(at, h, R(.05f, .15f));
            Ribbon(stem, Vector3.right, .035f * size, .03f * size, Leaf(.7f), Leaf(), 0, 0);
            for (int l = 0; l < 2; l++)
            {
                float a = R(0, Mathf.PI * 2);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Ribbon(new[] { at, at + Vector3.up * h * .3f + dir * .06f, at + Vector3.up * h * .55f + dir * .16f }, Vector3.Cross(dir, Vector3.up), .1f * size, 0, Leaf(.7f), Leaf(1.1f), 0, 0);
            }
            Vector3 top = stem[stem.Length - 1];
            float r = .1f * size * R(.85f, 1.2f), open = R(.15f, .5f);
            float start = R(0, Mathf.PI * 2);
            for (int p = 0; p < 5; p++)
            {
                float a = start + p / 5f * Mathf.PI * 2;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var pts = new[] { top + d * r * .2f, top + d * r * .9f + Vector3.up * r * .9f, top + d * r * (1 + open) + Vector3.up * r * 2f };
                Ribbon(pts, d, r * .9f, r * .7f, s.color * .65f, s.color * 1.15f, s.glow * .6f, s.glow);
            }
        }

        // A ring of flat petals round a bright centre, on a thin stem.
        void Daisy(Vector3 at, float size, Species s)
        {
            float h = R(.25f, .55f) * size;
            var stem = Stem(at, h, R(.05f, .25f));
            Ribbon(stem, Vector3.right, .025f * size, .02f * size, Leaf(.7f), Leaf(), 0, 0);
            if (R(0, 1) < .5f) Leaves(at, size * .6f, Leaf(), 0);
            Vector3 c = stem[stem.Length - 1];
            Vector3 n = (Vector3.up + new Vector3(R(-.4f, .4f), 0, R(-.4f, .4f))).normalized;
            Vector3 u = Vector3.Cross(n, Vector3.forward).normalized, v = Vector3.Cross(n, u);
            int petals = random.Next(8, 12);
            float r = .09f * size * R(.85f, 1.2f);
            for (int p = 0; p < petals; p++)
            {
                float a = p / (float)petals * Mathf.PI * 2;
                Vector3 d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                Ribbon(new[] { c + d * r * .2f, c + d * r * .7f + n * r * .1f, c + d * r * 1.1f }, n, r * .38f, r * .2f, s.color, s.color * 1.1f, s.glow, s.glow);
            }
            Ball(c + n * r * .12f, r * .28f, new Color(1f, .75f, .25f), Mathf.Max(.3f, s.glow));
        }

        // One to three glowing bulbs on branching stems.
        void Orb(Vector3 at, float size, Species s)
        {
            int count = random.Next(1, 4);
            for (int i = 0; i < count; i++)
            {
                float h = R(.4f, 1.1f) * size;
                var stem = Stem(at, h, R(.1f, .4f));
                Ribbon(stem, Vector3.forward, .03f * size, .015f * size, Leaf(.7f), Leaf(), 0, 0);
                Ball(stem[stem.Length - 1] + Vector3.up * .06f * size, R(.06f, .11f) * size, s.color * R(.9f, 1.1f), s.glow, true);
            }
            Leaves(at, size * .7f, Leaf(), 0);
        }

        // A round floating pad with a notch, and sometimes a glowing flower.
        void Lotus(Vector3 at, float size, Species s)
        {
            const int ring = 12;
            float r = R(.3f, .55f) * size, notch = R(0, Mathf.PI * 2);
            Color pad = new Color(.08f, .26f, .12f);
            int c0 = Vertex(at + Vector3.up * .01f, Vector3.up, pad * 1.2f, 0);
            for (int i = 0; i <= ring; i++)
            {
                float a = notch + .35f + i / (float)ring * (Mathf.PI * 2 - .7f);
                Vertex(at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r, Vector3.up, pad, 0);
            }
            for (int i = 0; i < ring; i++) Tri(c0, c0 + 1 + i, c0 + 2 + i);
            if (R(0, 1) > .45f) return;
            Vector3 c = at + new Vector3(R(-.1f, .1f), .03f, R(-.1f, .1f)) * r;
            float pr = R(.12f, .2f) * size;
            for (int layer = 0; layer < 2; layer++)
            {
                int petals = 6 + layer * 2;
                float lift = layer == 0 ? 1.1f : .55f, len = layer == 0 ? .8f : 1.1f;
                for (int p = 0; p < petals; p++)
                {
                    float a = (p + layer * .5f) / petals * Mathf.PI * 2;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Ribbon(new[] { c, c + d * pr * len * .5f + Vector3.up * pr * lift * .3f, c + d * pr * len + Vector3.up * pr * lift }, d, pr * .5f, 0, s.color * .8f, s.color * 1.2f, s.glow, s.glow);
                }
            }
            Ball(c + Vector3.up * pr * .3f, pr * .2f, new Color(1f, .85f, .4f), 1);
        }

        // A tiny glowing star flower close to the ground (twinkles in the lawn).
        void Sparkle(Vector3 at, float size, Species s)
        {
            float h = R(.05f, .2f) * size;
            Ribbon(new[] { at, at + Vector3.up * h }, Vector3.right, .015f, .01f, Leaf(.6f), Leaf(), 0, 0);
            Ball(at + Vector3.up * h, R(.035f, .06f) * size, s.color, s.glow);
        }

        // ------------------------------------------------------------------ strands

        void Hang(Strand s)
        {
            if (s.points == null || s.points.Length < 2 || s.spacing <= 0) return;
            for (int i = 1; i < s.points.Length; i++)
            {
                Vector3 a = s.points[i - 1], b = s.points[i];
                float span = Vector3.Distance(a, b);
                int count = Mathf.Max(1, Mathf.RoundToInt(span / s.spacing));
                // The wire (only for lights).
                if (!s.flowers)
                {
                    var wire = new Vector3[11];
                    for (int k = 0; k <= 10; k++) wire[k] = Sag(a, b, k / 10f, span * s.sag);
                    phase = i; root = wire[0] + Vector3.up * 8;   // barely sways
                    Ribbon(wire, Vector3.up, .02f, .02f, new Color(.05f, .05f, .05f), new Color(.05f, .05f, .05f), 0, 0);
                }
                for (int k = 0; k < count; k++)
                {
                    float t = (k + .5f) / count;
                    Vector3 p = Sag(a, b, t, span * s.sag);
                    phase = R(0, 6.283f);
                    Color color = Color.Lerp(s.color, s.color2.a > 0 ? s.color2 : s.color, R(0, 1));
                    if (!s.flowers)
                    {
                        root = p + Vector3.up * 3;    // sways a little
                        Ball(p + Vector3.down * .06f, .055f, color, s.glow);
                        continue;
                    }
                    // A hanging cluster: florets on a drooping thread, biggest at the top.
                    root = p;
                    float len = s.length * R(.6f, 1.2f);
                    // Many small florets in a tapering spiral: deep at the top, paler toward the tip.
                    int florets = Mathf.Max(6, Mathf.RoundToInt(len / .035f));
                    Vector3 drift = new Vector3(R(-.1f, .1f), 0, R(-.1f, .1f));
                    float turn = R(0, 6.283f);
                    Color tip = Color.Lerp(color, Color.white, .45f);
                    for (int f = 0; f < florets; f++)
                    {
                        float ft = f / (float)(florets - 1);
                        float spread = Mathf.Lerp(.075f, .012f, ft);
                        float angle = turn + f * 2.4f;
                        Vector3 q = p + Vector3.down * len * ft + drift * ft * ft + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * spread;
                        Ball(q, Mathf.Lerp(.042f, .018f, ft), Color.Lerp(color, tip, ft * ft), s.glow * Mathf.Lerp(.55f, 1f, ft));
                    }
                }
            }
        }

        static Vector3 Sag(Vector3 a, Vector3 b, float t, float sag) => Vector3.Lerp(a, b, t) + Vector3.down * sag * 4 * t * (1 - t);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ABA.Circus
{
    /// <summary>
    /// The night garden's generated geometry: clipped hedges, topiaries, gravel paths, the stream,
    /// ponds, simple flower beds, pumpkin lanterns, red-blossom trees, a treeline of firs dressed for
    /// Christmas (tinsel, baubles, twinkling lights, star toppers; see CircusOrnament.shader), Victorian
    /// lamp posts, tiered stone fountains, iron arches, a giant Santa hat, pools of lantern
    /// light, the stars and the moon. (The richer plants are in <see cref="GardenFlora"/>.) One mesh with a submesh per material
    /// (see <see cref="Part"/>). Rebuilt from the settings whenever the object is enabled, so the
    /// scene only stores the settings. Positions are in the parent's space (the course).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class GardenMeshes : MonoBehaviour
    {
        /// <summary>Submesh order; the renderer's materials must follow it.</summary>
        public enum Part { Hedge, Gravel, Water, Foliage, BlueFlowers, WhiteFlowers, Pumpkin, Bark, Blossom, Glow, Moon, Iron, Lamp, Stone, Ornament, HatBush }

        [Serializable]
        public struct Hedge
        {
            public Vector2[] points;
            public bool closed;
            public float height, thickness;
            [Tooltip("Height of the hedge's underside (above a doorway); 0 = on the ground.")]
            public float baseHeight;
        }

        [Serializable]
        public struct Strip
        {
            public Vector2[] points;
            public float width, endWidth;
        }

        [Serializable]
        public struct Bed
        {
            [Tooltip("Ellipse bed (used when Line is empty).")]
            public Vector2 center, radii;
            public float angle;
            [Tooltip("Band bed along a line instead of an ellipse.")]
            public Vector2[] line;
            public float lineWidth, lineEndWidth;
            public bool white;
            [Tooltip("Flowers per square unit.")]
            public float density;
        }

        [Serializable]
        public struct Pumpkin
        {
            public Vector3 position;
            public float size;
            [Tooltip("Course XZ direction the carved face looks.")]
            public Vector2 facing;
        }

        [Serializable]
        public struct BlossomTree
        {
            public Vector2 position;
            public float height;
            public int seed;
        }

        public enum TopiaryShape { Spiral, Ball, Tiered, Cone }

        [Serializable]
        public struct Topiary
        {
            public Vector2 position;
            public TopiaryShape shape;
            public float height;
            [Tooltip("Planted in a stone urn.")]
            public bool urn;
        }

        [Serializable]
        public struct LampPost
        {
            public Vector2 position;
            public float height;
        }

        [Serializable]
        public struct Fountain
        {
            public Vector2 position;
            [Tooltip("Radius of the bottom basin.")]
            public float radius;
        }

        [Serializable]
        public struct Arch
        {
            [Tooltip("Where its two feet stand.")]
            public Vector2 a, b;
            public float height;
        }

        [Serializable]
        public struct SantaHat
        {
            [Tooltip("Course XZ points along the middle of the white fur brim, end to end.")]
            public Vector2[] brim;
            [Tooltip("The brim's width (seen from above) and height.")]
            public float brimWidth, brimHeight;
            [Tooltip("Course XZ centre line of the red body, from the middle of the brim to the tip, where the pompom hangs.")]
            public Vector2[] body;
            [Tooltip("The body's width (seen from above) where it leaves the brim.")]
            public float bodyWidth;
            [Tooltip("How tall the body rises just behind the brim, and how tall it is at the tip.")]
            public float bodyHeight, tipHeight;
            public float pompomRadius;
        }

        [Serializable]
        public struct LightPool
        {
            public Vector2 position;
            public float radius;
            public Color color;
        }

        public float floor;
        public int seed = 11;
        public Hedge[] hedges = Array.Empty<Hedge>();
        public Strip[] paths = Array.Empty<Strip>();
        public Strip[] streams = Array.Empty<Strip>();
        public Bed[] beds = Array.Empty<Bed>();
        public Pumpkin[] pumpkins = Array.Empty<Pumpkin>();
        public BlossomTree[] trees = Array.Empty<BlossomTree>();
        public LightPool[] lightPools = Array.Empty<LightPool>();
        [Tooltip("Round ponds with a pale stone rim: x, z, radius.")]
        public Vector3[] ponds = Array.Empty<Vector3>();
        public Topiary[] topiaries = Array.Empty<Topiary>();
        public LampPost[] lampPosts = Array.Empty<LampPost>();
        public Fountain[] fountains = Array.Empty<Fountain>();
        public Arch[] arches = Array.Empty<Arch>();
        public SantaHat[] santaHats = Array.Empty<SantaHat>();
        [Tooltip("Dark fir trees (x, z, height), e.g. a treeline beyond the hedges.")]
        public Vector3[] conifers = Array.Empty<Vector3>();
        [Tooltip("Fir trees standing on something raised (x, z, height, how far the foot is above the floor), e.g. on top of a thicket.")]
        public Vector4[] raisedConifers = Array.Empty<Vector4>();
        [Tooltip("Dress the conifers as Christmas trees: tinsel swags with bows, shiny baubles, twinkling fairy lights and a gold star on top (the Ornament material).")]
        public bool christmasTrees = true;

        [Header("Sky")]
        public Vector3 skyCenter;
        public float starRadius = 160;
        public int stars = 450;
        public Vector3 moonPosition;
        public float moonSize = 22;

        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> twinkles = new List<Vector2>();
        List<int>[] parts;
        Random random;

        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

        void OnEnable() => Rebuild();

        void OnDisable()
        {
            if (mesh) DestroyImmediate(mesh);
            mesh = null;
        }

        public void Rebuild()
        {
            vertices.Clear(); normals.Clear(); uvs.Clear(); colors.Clear(); twinkles.Clear();
            int partCount = Enum.GetValues(typeof(Part)).Length;
            parts = new List<int>[partCount];
            for (int i = 0; i < partCount; i++) parts[i] = new List<int>();
            random = new Random(seed);

            foreach (var h in hedges) BuildHedge(h);
            foreach (var p in paths) BuildStrip(p, Part.Gravel, .025f);
            foreach (var s in streams) BuildStrip(s, Part.Water, .015f);
            foreach (var p in ponds) BuildPond(p);
            foreach (var b in beds) BuildBed(b);
            foreach (var p in pumpkins) BuildPumpkin(p);
            foreach (var t in trees) BuildTree(t);
            foreach (var t in topiaries) BuildTopiary(t);
            foreach (var l in lampPosts) BuildLampPost(l);
            foreach (var f in fountains) BuildFountain(f);
            foreach (var a in arches) BuildArch(a);
            foreach (var h in santaHats) BuildSantaHat(h);
            foreach (var c in conifers) BuildConifer(c);
            foreach (var c in raisedConifers) BuildConifer(new Vector3(c.x, c.y, c.z), c.w);
            foreach (var g in lightPools)
                GlowQuad(Part.Glow, new Vector3(g.position.x, floor + .035f, g.position.y), Vector3.up, Vector3.forward, g.radius, g.color);
            BuildSky();

            if (!mesh)
            {
                mesh = new Mesh { name = "Garden", hideFlags = HideFlags.DontSave };
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, twinkles);
            mesh.SetColors(colors);
            mesh.subMeshCount = partCount;
            for (int i = 0; i < partCount; i++) mesh.SetTriangles(parts[i], i, false);
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ basics

        int Vertex(Vector3 p, Vector3 n, Vector2 uv, Color? color = null)
        {
            vertices.Add(p);
            normals.Add(n);
            uvs.Add(uv);
            colors.Add(color ?? Color.white);
            twinkles.Add(Vector2.zero);
            return vertices.Count - 1;
        }

        /// <summary>A triangle facing along <paramref name="outward"/>.</summary>
        void Triangle(Part part, int a, int b, int c, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            var list = parts[(int)part];
            if (Vector3.Dot(n, outward) >= 0) { list.Add(a); list.Add(b); list.Add(c); }
            else { list.Add(a); list.Add(c); list.Add(b); }
        }

        static float Noise(Vector3 p) => Mathf.PerlinNoise(p.x * .9f + p.y * .37f, p.z * .9f - p.y * .53f);

        static Vector3 Flat(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // ------------------------------------------------------------------ hedges

        void BuildHedge(Hedge h)
        {
            if (h.points == null || h.points.Length < 2) return;
            var pts = Resample(h.points, h.closed, .45f);
            float w = h.thickness, H = h.height, b = h.baseHeight;
            // Cross-section, from the bottom left over the rounded top to the bottom right.
            Vector2[] profile =
            {
                new Vector2(-w * .5f, b), new Vector2(-w * .52f, b + H * .55f), new Vector2(-w * .5f, b + H * .85f),
                new Vector2(-w * .36f, b + H * .98f), new Vector2(0, b + H), new Vector2(w * .36f, b + H * .98f),
                new Vector2(w * .5f, b + H * .85f), new Vector2(w * .52f, b + H * .55f), new Vector2(w * .5f, b),
            };
            if (b > 0) profile = Append(profile, profile[0]);  // closed underneath, above a doorway
            int k = profile.Length;
            var profileNormal = new Vector2[k];
            var profileV = new float[k];
            for (int j = 0; j < k; j++)
            {
                Vector2 d = profile[Mathf.Min(k - 1, j + 1)] - profile[Mathf.Max(0, j - 1)];
                profileNormal[j] = new Vector2(-d.y, d.x).normalized;
                if (j > 0) profileV[j] = profileV[j - 1] + Vector2.Distance(profile[j], profile[j - 1]);
            }

            int n = pts.Length;
            var rights = new Vector3[n];
            var along = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = h.closed ? pts[(i - 1 + n) % n] : pts[Mathf.Max(0, i - 1)];
                Vector2 next = h.closed ? pts[(i + 1) % n] : pts[Mathf.Min(n - 1, i + 1)];
                Vector2 t = (next - prev).normalized;
                rights[i] = new Vector3(t.y, 0, -t.x);
                if (i > 0) along[i] = along[i - 1] + Vector2.Distance(pts[i], pts[i - 1]);
            }

            int rows = h.closed ? n + 1 : n;
            int start = vertices.Count;
            for (int r = 0; r < rows; r++)
            {
                int i = r % n;
                float u = (r == n ? along[n - 1] + Vector2.Distance(pts[n - 1], pts[0]) : along[i]) / 2.5f;
                for (int j = 0; j < k; j++)
                {
                    Vector3 normal = (rights[i] * profileNormal[j].x + Vector3.up * profileNormal[j].y).normalized;
                    Vector3 p = Flat(pts[i], floor) + rights[i] * profile[j].x + Vector3.up * profile[j].y;
                    bool onGround = Mathf.Abs(profile[j].y) < .001f;
                    // Leafy, uneven clipping: big soft lumps plus small leafy bumps.
                    if (!onGround) p += normal * ((Noise(p * .7f) - .5f) * .3f + (Noise(p * 2.6f + Vector3.one * 5) - .5f) * .16f) * Mathf.Min(1, w);
                    Vertex(p, normal, new Vector2(u, profileV[j] / 2.5f));
                }
            }
            for (int r = 0; r < rows - 1; r++)
                for (int j = 0; j < k - 1; j++)
                {
                    int a = start + r * k + j, c = a + k;
                    Vector3 outward = normals[a] + normals[a + 1];
                    Triangle(Part.Hedge, a, c, a + 1, outward);
                    Triangle(Part.Hedge, a + 1, c, c + 1, outward);
                }
            if (h.closed) return;
            // End caps.
            foreach (var (row, sign) in new[] { (0, -1f), (n - 1, 1f) })
            {
                Vector2 t = row == 0 ? (pts[1] - pts[0]).normalized : (pts[n - 1] - pts[n - 2]).normalized;
                Vector3 outward = new Vector3(t.x, 0, t.y) * sign;
                Vector3 centre = Vector3.zero;
                for (int j = 0; j < k; j++) centre += vertices[start + row * k + j];
                centre /= k;
                int c0 = Vertex(centre, outward, new Vector2(0, .5f));
                int first = vertices.Count;
                for (int j = 0; j < k; j++)
                {
                    Vector3 p = vertices[start + row * k + j];
                    Vertex(p, outward, new Vector2(Vector3.Dot(p - centre, rights[row]) / 2.5f, p.y / 2.5f));
                }
                for (int j = 0; j < k - 1; j++) Triangle(Part.Hedge, c0, first + j, first + j + 1, outward);
                if (b <= 0) Triangle(Part.Hedge, c0, first + k - 1, first, outward);
            }
        }

        /// <summary>The polyline with extra points so no segment is longer than <paramref name="step"/>.</summary>
        static Vector2[] Resample(Vector2[] points, bool closed, float step)
        {
            var result = new List<Vector2>();
            int n = points.Length, segments = closed ? n : n - 1;
            for (int i = 0; i < segments; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % n];
                int k = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
                for (int j = 0; j < k; j++) result.Add(Vector2.Lerp(a, b, j / (float)k));
            }
            if (!closed) result.Add(points[n - 1]);
            return result.ToArray();
        }

        static T[] Append<T>(T[] array, T item)
        {
            var result = new T[array.Length + 1];
            array.CopyTo(result, 0);
            result[array.Length] = item;
            return result;
        }

        // ------------------------------------------------------------------ paths and water

        void BuildStrip(Strip s, Part part, float lift)
        {
            var pts = s.points;
            if (pts == null || pts.Length < 2) return;
            float total = 0;
            for (int i = 1; i < pts.Length; i++) total += Vector2.Distance(pts[i], pts[i - 1]);
            float along = 0;
            int start = vertices.Count;
            for (int i = 0; i < pts.Length; i++)
            {
                if (i > 0) along += Vector2.Distance(pts[i], pts[i - 1]);
                Vector2 t = (pts[Mathf.Min(pts.Length - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                Vector2 right = new Vector2(t.y, -t.x);
                float w = Mathf.Lerp(s.width, s.endWidth > 0 ? s.endWidth : s.width, along / Mathf.Max(.01f, total)) * .5f;
                // Ragged edges, like gravel spilling onto the lawn.
                float wl = w * (1 + (Noise(Flat(pts[i], 0) * 2.1f) - .5f) * .15f), wr = w * (1 + (Noise(Flat(pts[i], 7) * 2.1f) - .5f) * .15f);
                Vector2 l = pts[i] - right * wl, r = pts[i] + right * wr;
                Vertex(Flat(l, floor + lift), Vector3.up, new Vector2(l.x, l.y) / 2.5f);
                Vertex(Flat(r, floor + lift), Vector3.up, new Vector2(r.x, r.y) / 2.5f);
            }
            for (int i = 0; i < pts.Length - 1; i++)
            {
                int a = start + i * 2;
                Triangle(part, a, a + 2, a + 1, Vector3.up);
                Triangle(part, a + 1, a + 2, a + 3, Vector3.up);
            }
        }

        void BuildPond(Vector3 pond)
        {
            const int ring = 40;
            Vector2 c = new Vector2(pond.x, pond.y);
            int centre = Vertex(Flat(c, floor + .02f), Vector3.up, c / 2.5f);
            int rimStart = vertices.Count;
            for (int i = 0; i < ring; i++)
            {
                float a = i / (float)ring * Mathf.PI * 2;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 inner = c + d * pond.z, outer = c + d * (pond.z + .3f + Noise(Flat(d * 3, 1)) * .12f);
                Vertex(Flat(inner, floor + .02f), Vector3.up, inner / 2.5f);
                Vertex(Flat(inner, floor + .06f), Vector3.up, inner / 2.5f);
                Vertex(Flat(outer, floor + .06f), Vector3.up, outer / 2.5f);
            }
            for (int i = 0; i < ring; i++)
            {
                int a = rimStart + i * 3, b = rimStart + (i + 1) % ring * 3;
                Triangle(Part.Water, centre, a, b, Vector3.up);
                Triangle(Part.Gravel, a + 1, b + 1, a + 2, Vector3.up);
                Triangle(Part.Gravel, b + 1, b + 2, a + 2, Vector3.up);
                Vector3 inward = Flat(c, 0) - Flat(new Vector2(vertices[a].x, vertices[a].z), 0);
                Triangle(Part.Gravel, a, b, a + 1, inward);
                Triangle(Part.Gravel, b, b + 1, a + 1, inward);
            }
        }

        // ------------------------------------------------------------------ flower beds

        void BuildBed(Bed b)
        {
            bool band = b.line != null && b.line.Length >= 2;
            float carpetY = floor + .06f;
            var points = new List<Vector2>();
            if (band)
            {
                var strip = new Strip { points = b.line, width = b.lineWidth, endWidth = b.lineEndWidth };
                BuildStrip(strip, Part.Foliage, .05f);
                float total = 0;
                for (int i = 1; i < b.line.Length; i++) total += Vector2.Distance(b.line[i], b.line[i - 1]);
                float avgWidth = (b.lineWidth + (b.lineEndWidth > 0 ? b.lineEndWidth : b.lineWidth)) * .5f;
                int count = Mathf.RoundToInt(total * avgWidth * b.density);
                for (int c = 0; c < count; c++)
                {
                    float s = R(0, total), acc = 0;
                    for (int i = 1; i < b.line.Length; i++)
                    {
                        float seg = Vector2.Distance(b.line[i], b.line[i - 1]);
                        if (acc + seg >= s || i == b.line.Length - 1)
                        {
                            Vector2 p = Vector2.Lerp(b.line[i - 1], b.line[i], Mathf.Clamp01((s - acc) / Mathf.Max(.001f, seg)));
                            Vector2 t = (b.line[i] - b.line[i - 1]).normalized;
                            float w = Mathf.Lerp(b.lineWidth, b.lineEndWidth > 0 ? b.lineEndWidth : b.lineWidth, s / total) * .5f;
                            points.Add(p + new Vector2(t.y, -t.x) * R(-w, w) * .9f);
                            break;
                        }
                        acc += seg;
                    }
                }
            }
            else
            {
                // Carpet: a fan over the ellipse.
                const int ring = 48;
                int c0 = Vertex(Flat(b.center, carpetY), Vector3.up, b.center / 2.5f);
                for (int i = 0; i < ring; i++)
                {
                    Vector2 p = Ellipse(b, i / (float)ring * Mathf.PI * 2, 1);
                    Vertex(Flat(p, carpetY), Vector3.up, p / 2.5f);
                }
                for (int i = 0; i < ring; i++) Triangle(Part.Foliage, c0, c0 + 1 + i, c0 + 1 + (i + 1) % ring, Vector3.up);
                int count = Mathf.RoundToInt(Mathf.PI * b.radii.x * b.radii.y * b.density);
                for (int c = 0; c < count; c++)
                {
                    float a = R(0, Mathf.PI * 2), d = Mathf.Sqrt(R(0, 1)) * .96f;
                    points.Add(Ellipse(b, a, d));
                }
            }
            foreach (var p in points) Flower(p, b.white);
        }

        static Vector2 Ellipse(Bed b, float angle, float scale)
        {
            Vector2 local = new Vector2(Mathf.Cos(angle) * b.radii.x, Mathf.Sin(angle) * b.radii.y) * scale;
            float r = b.angle * Mathf.Deg2Rad;
            return b.center + new Vector2(local.x * Mathf.Cos(r) - local.y * Mathf.Sin(r), local.x * Mathf.Sin(r) + local.y * Mathf.Cos(r));
        }

        /// <summary>A glowing flower head on a short leafy stem.</summary>
        void Flower(Vector2 at, bool white)
        {
            float height = white ? R(.2f, .45f) : R(.3f, .7f);
            float size = white ? R(.08f, .13f) : R(.1f, .17f);
            Vector3 top = Flat(at, floor + height);
            Vector3 lean = new Vector3(R(-.08f, .08f), 0, R(-.08f, .08f));
            // Stem: two crossed thin quads.
            for (int q = 0; q < 2; q++)
            {
                float a = R(0, Mathf.PI) + q * Mathf.PI * .5f;
                Vector3 side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .018f;
                Vector3 n = Vector3.Cross(side, Vector3.up).normalized;
                int s0 = Vertex(Flat(at, floor) - side, n, Vector2.zero);
                Vertex(Flat(at, floor) + side, n, Vector2.right);
                Vertex(top + lean + side * .5f, n, Vector2.one);
                Vertex(top + lean - side * .5f, n, Vector2.up);
                Triangle(Part.Foliage, s0, s0 + 1, s0 + 2, n);
                Triangle(Part.Foliage, s0, s0 + 2, s0 + 3, n);
                Triangle(Part.Foliage, s0, s0 + 2, s0 + 1, -n);
                Triangle(Part.Foliage, s0, s0 + 3, s0 + 2, -n);
            }
            // Head: a flattened octahedron, so it reads as a dot of colour from any side.
            Part part = white ? Part.WhiteFlowers : Part.BlueFlowers;
            Vector3 c = top + lean;
            float yaw = R(0, Mathf.PI);
            int up = Vertex(c + Vector3.up * size * .55f, Vector3.up, new Vector2(.5f, 1));
            int down = Vertex(c - Vector3.up * size * .35f, Vector3.down, new Vector2(.5f, 0));
            int ring0 = vertices.Count;
            for (int i = 0; i < 5; i++)
            {
                float a = yaw + i / 5f * Mathf.PI * 2;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vertex(c + d * size * R(.85f, 1.15f), (d + Vector3.up * .4f).normalized, new Vector2(i / 5f, .5f));
            }
            for (int i = 0; i < 5; i++)
            {
                int a = ring0 + i, b = ring0 + (i + 1) % 5;
                Vector3 mid = (vertices[a] + vertices[b]) * .5f - c;
                Triangle(part, up, a, b, mid + Vector3.up * size * .3f);
                Triangle(part, down, b, a, mid - Vector3.up * size * .3f);
            }
        }

        // ------------------------------------------------------------------ pumpkins

        void BuildPumpkin(Pumpkin p)
        {
            const int lon = 18, lat = 10;
            float facing = Mathf.Atan2(p.facing.y, p.facing.x);
            // u = 0.5 is the carved face: put it toward `facing`.
            float offset = facing - Mathf.PI;
            int start = vertices.Count;
            Vector3 centre = p.position + Vector3.up * p.size * .7f;
            for (int i = 0; i <= lat; i++)
            {
                float v = i / (float)lat, polar = v * Mathf.PI;
                for (int j = 0; j <= lon; j++)
                {
                    float u = j / (float)lon, a = u * Mathf.PI * 2;
                    float rib = .9f + .1f * Mathf.Abs(Mathf.Cos(a * 4));
                    Vector3 dir = new Vector3(Mathf.Sin(polar) * Mathf.Cos(a + offset), -Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(a + offset));
                    Vector3 pos = centre + new Vector3(dir.x * rib, dir.y * .72f, dir.z * rib) * p.size;
                    Vertex(pos, dir, new Vector2(u, v));
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = start + i * (lon + 1) + j, b = a + lon + 1;
                    Vector3 outward = vertices[a] - centre;
                    Triangle(Part.Pumpkin, a, b, a + 1, outward);
                    Triangle(Part.Pumpkin, a + 1, b, b + 1, outward);
                }
            // Stem.
            Vector3 top = centre + Vector3.up * p.size * .66f;
            Tube(Part.Bark, new[] { top, top + new Vector3(.03f, .18f, .02f) * (p.size / .45f) }, new[] { p.size * .12f, p.size * .07f });
        }

        // ------------------------------------------------------------------ trees

        void BuildTree(BlossomTree t)
        {
            var saved = random;
            random = new Random(t.seed);
            Vector3 root = Flat(t.position, floor - .2f);
            Vector3 crown = root + new Vector3(R(-.4f, .4f), t.height * .62f, R(-.4f, .4f));
            float trunk = t.height * .06f;
            Tube(Part.Bark, new[] { root, Vector3.Lerp(root, crown, .5f) + new Vector3(R(-.2f, .2f), 0, R(-.2f, .2f)), crown },
                 new[] { trunk * 1.4f, trunk, trunk * .7f });
            int blobs = random.Next(5, 8);
            for (int i = 0; i < blobs; i++)
            {
                float a = i / (float)blobs * Mathf.PI * 2 + R(-.3f, .3f);
                float spread = t.height * R(.18f, .28f);
                Vector3 c = crown + new Vector3(Mathf.Cos(a) * spread, t.height * R(.05f, .25f), Mathf.Sin(a) * spread);
                Tube(Part.Bark, new[] { crown, Vector3.Lerp(crown, c, .8f) }, new[] { trunk * .55f, trunk * .3f });
                Blob(c, t.height * R(.17f, .24f));
            }
            Blob(crown + Vector3.up * t.height * .32f, t.height * .24f);
            random = saved;
        }

        void Blob(Vector3 centre, float radius)
        {
            const int lon = 14, lat = 8;
            int start = vertices.Count;
            float squash = R(.75f, .9f);
            for (int i = 0; i <= lat; i++)
            {
                float polar = i / (float)lat * Mathf.PI;
                for (int j = 0; j <= lon; j++)
                {
                    float a = j / (float)lon * Mathf.PI * 2;
                    Vector3 dir = new Vector3(Mathf.Sin(polar) * Mathf.Cos(a), -Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(a));
                    Vector3 p = centre + new Vector3(dir.x, dir.y * squash, dir.z) * radius;
                    p += dir * (Noise(p * 1.7f) - .5f) * radius * .35f;
                    Vertex(p, dir, new Vector2(j / (float)lon * 2, i / (float)lat));
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = start + i * (lon + 1) + j, b = a + lon + 1;
                    Vector3 outward = vertices[a] - centre;
                    Triangle(Part.Blossom, a, b, a + 1, outward);
                    Triangle(Part.Blossom, a + 1, b, b + 1, outward);
                }
        }

        void Tube(Part part, Vector3[] points, float[] radii, int sides = 7)
        {
            int start = vertices.Count;
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 t = (points[Mathf.Min(points.Length - 1, i + 1)] - points[Mathf.Max(0, i - 1)]).normalized;
                Vector3 n = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) < .9f ? Vector3.up : Vector3.right).normalized
                                   : (previous - t * Vector3.Dot(previous, t)).normalized;
                previous = n;
                Vector3 b = Vector3.Cross(t, n);
                for (int j = 0; j < sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2;
                    Vector3 d = n * Mathf.Cos(a) + b * Mathf.Sin(a);
                    Vertex(points[i] + d * radii[i], d, new Vector2(j / (float)sides, i));
                }
            }
            for (int i = 0; i < points.Length - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * sides + j, a1 = start + i * sides + (j + 1) % sides;
                    int c = a + sides, c1 = a1 + sides;
                    Vector3 outward = normals[a] + normals[a1];
                    Triangle(part, a, c, a1, outward);
                    Triangle(part, a1, c, c1, outward);
                }
        }

        // ------------------------------------------------------------------ lathes (round things)

        /// <summary>
        /// A surface of revolution round a vertical axis: <paramref name="profile"/> is (radius,
        /// height above <paramref name="foot"/>) from bottom to top. Leafy adds bumpy clipping.
        /// </summary>
        void Lathe(Part part, Vector3 foot, Vector2[] profile, int sides, float leafy = 0, float uvScale = 2.5f)
        {
            int start = vertices.Count, k = profile.Length;
            float[] v = new float[k];
            for (int i = 1; i < k; i++) v[i] = v[i - 1] + Vector2.Distance(profile[i], profile[i - 1]);
            for (int j = 0; j <= sides; j++)
            {
                float a = j / (float)sides * Mathf.PI * 2;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                for (int i = 0; i < k; i++)
                {
                    Vector2 tangent = profile[Mathf.Min(k - 1, i + 1)] - profile[Mathf.Max(0, i - 1)];
                    Vector3 n = (d * tangent.y - Vector3.up * tangent.x).normalized;
                    if (n.sqrMagnitude < .01f) n = Vector3.up;
                    Vector3 p = foot + d * profile[i].x + Vector3.up * profile[i].y;
                    if (leafy > 0 && profile[i].x > .05f) p += n * ((Noise(p * 1.1f) - .5f) * .6f + (Noise(p * 3.1f + Vector3.one * 3) - .5f) * .3f) * leafy;
                    Vertex(p, n, new Vector2(j / (float)sides * Mathf.Max(1, profile[Mathf.Min(k - 1, i)].x * 6.28f / uvScale), v[i] / uvScale));
                }
            }
            for (int j = 0; j < sides; j++)
                for (int i = 0; i < k - 1; i++)
                {
                    int a = start + j * k + i, b = a + k;
                    Vector3 outward = normals[a] + normals[a + 1];
                    if (outward.sqrMagnitude < .001f) outward = vertices[a] - foot;
                    Triangle(part, a, b, a + 1, outward);
                    Triangle(part, a + 1, b, b + 1, outward);
                }
        }

        static Vector2[] Dome(float radius, float y0, float height, int steps, float bottomRadius = -1)
        {
            var p = new List<Vector2>();
            if (bottomRadius >= 0) p.Add(new Vector2(bottomRadius, y0));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps * Mathf.PI * .5f;
                p.Add(new Vector2(Mathf.Cos(t) * radius, y0 + Mathf.Sin(t) * height));
            }
            return p.ToArray();
        }

        static Vector2[] Sphere(float radius, float y0, int steps, float squash = 1)
        {
            var p = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps * Mathf.PI;
                p[i] = new Vector2(Mathf.Sin(t) * radius, y0 + (1 - Mathf.Cos(t)) * radius * squash);
            }
            return p;
        }

        // ------------------------------------------------------------------ topiaries and trees

        void Urn(Vector3 foot, float r)
        {
            Lathe(Part.Stone, foot, new[] {
                new Vector2(r * .7f, 0), new Vector2(r * .75f, r * .15f), new Vector2(r * .45f, r * .3f), new Vector2(r * .5f, r * .5f),
                new Vector2(r * 1f, r * .9f), new Vector2(r * 1.08f, r * 1.05f), new Vector2(r * .9f, r * 1.05f), new Vector2(0, r * .95f) }, 16);
        }

        void BuildTopiary(Topiary t)
        {
            float H = t.height;
            Vector3 foot = Flat(t.position, floor);
            if (t.urn)
            {
                float ur = Mathf.Clamp(H * .16f, .3f, .7f);
                Urn(foot, ur);
                foot += Vector3.up * ur * .95f;
                H -= ur * .95f;
            }
            switch (t.shape)
            {
                case TopiaryShape.Cone:
                    Lathe(Part.Hedge, foot, new[] { new Vector2(.05f, 0), new Vector2(H * .2f, H * .05f), new Vector2(H * .16f, H * .45f), new Vector2(H * .08f, H * .8f), new Vector2(0, H) }, 16, .5f);
                    break;
                case TopiaryShape.Ball:
                    Tube(Part.Bark, new[] { foot, foot + Vector3.up * H * .45f }, new[] { .07f, .06f });
                    Lathe(Part.Hedge, foot + Vector3.up * H * .4f, Sphere(H * .3f, 0, 10, .95f), 16, .45f);
                    break;
                case TopiaryShape.Tiered:
                    Tube(Part.Bark, new[] { foot, foot + Vector3.up * H * .9f }, new[] { .07f, .05f });
                    Lathe(Part.Hedge, foot, Sphere(H * .2f, 0, 8, .85f), 14, .4f);
                    Lathe(Part.Hedge, foot + Vector3.up * H * .42f, Sphere(H * .15f, 0, 8, .85f), 14, .35f);
                    Lathe(Part.Hedge, foot + Vector3.up * H * .74f, Sphere(H * .11f, 0, 8, .85f), 12, .3f);
                    break;
                default:
                {
                    // A cone wound with a spiral, like a corkscrew.
                    var points = new List<Vector3>();
                    var radii = new List<float>();
                    const int steps = 70;
                    for (int i = 0; i <= steps; i++)
                    {
                        float f = i / (float)steps, a = f * Mathf.PI * 2 * 3.5f, r = (1 - f) * H * .2f + .05f;
                        points.Add(foot + new Vector3(Mathf.Cos(a) * r, f * H * .95f + H * .04f, Mathf.Sin(a) * r));
                        radii.Add((1 - f) * H * .1f + .06f);
                    }
                    Tube(Part.Hedge, points.ToArray(), radii.ToArray(), 9);
                    Lathe(Part.Hedge, foot, new[] { new Vector2(H * .12f, 0), new Vector2(H * .08f, H * .5f), new Vector2(0, H) }, 10, .2f);
                    break;
                }
            }
        }

        const int ConiferTiers = 5;

        void BuildConifer(Vector3 c, float lift = 0)
        {
            Vector3 foot = Flat(new Vector2(c.x, c.y), floor - .2f + lift);
            float H = c.z, r = H * .24f;
            Tube(Part.Bark, new[] { foot, foot + Vector3.up * H * .3f }, new[] { H * .03f, H * .025f });
            // Five drooping skirts of branches, each flaring out and down at its hem.
            for (int tier = 0; tier < ConiferTiers; tier++)
            {
                ConiferTier(H, r, tier, out float y, out float tr, out float th);
                Lathe(Part.Hedge, foot + Vector3.up * y, ConiferSkirt(tr, th), 14, .7f, 4);
            }
            if (christmasTrees) DecorateConifer(c, foot, H, r);
        }

        static void ConiferTier(float H, float r, int tier, out float y, out float tr, out float th)
        {
            float k = tier / (float)(ConiferTiers - 1);
            y = H * (.1f + k * .58f);
            tr = r * Mathf.Lerp(1.05f, .38f, k);
            th = H * Mathf.Lerp(.3f, .32f, k);
        }

        /// <summary>One skirt's profile: in under the hem, out to the hem, then up its outside to the tip.</summary>
        static Vector2[] ConiferSkirt(float tr, float th) => new[] { new Vector2(.1f, th * .12f), new Vector2(tr, 0), new Vector2(tr * .86f, th * .1f),
                                                                     new Vector2(tr * .5f, th * .45f), new Vector2(tr * .18f, th * .8f), new Vector2(0, th) };

        /// <summary>How far the fir's branches reach out at height y above its foot (without the leafy wobble).</summary>
        static float ConiferRadius(float H, float r, float y)
        {
            float best = 0;
            for (int tier = 0; tier < ConiferTiers; tier++)
            {
                ConiferTier(H, r, tier, out float y0, out float tr, out float th);
                var p = ConiferSkirt(tr, th);
                for (int i = 1; i < p.Length - 1; i++)
                {
                    float a = y0 + p[i].y, b = y0 + p[i + 1].y;
                    if (y < a || y > b) continue;
                    best = Mathf.Max(best, Mathf.Lerp(p[i].x, p[i + 1].x, (y - a) / (b - a)));
                    break;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ Christmas

        struct ChristmasTheme
        {
            public Color[] baubles, lights;
            public Color tinsel, bow;
        }

        static readonly ChristmasTheme[] ChristmasThemes =
        {
            // Classic: red and gold, warm white lights.
            new ChristmasTheme { baubles = new[] { new Color(.78f, .04f, .07f), new Color(1f, .72f, .26f), new Color(.5f, .02f, .05f), new Color(.95f, .9f, .8f) },
                                 lights = new[] { new Color(1f, .78f, .45f), new Color(1f, .85f, .6f) }, tinsel = new Color(1f, .76f, .32f), bow = new Color(.62f, .02f, .05f) },
            // Frost: silver and blues, cool lights.
            new ChristmasTheme { baubles = new[] { new Color(.86f, .9f, .97f), new Color(.3f, .58f, 1f), new Color(.1f, .2f, .78f), new Color(.7f, .85f, 1f) },
                                 lights = new[] { new Color(.8f, .9f, 1f), new Color(.5f, .7f, 1f) }, tinsel = new Color(.88f, .92f, 1f), bow = new Color(.12f, .22f, .7f) },
            // Jewels: every colour, with coloured lights.
            new ChristmasTheme { baubles = new[] { new Color(.8f, .05f, .08f), new Color(1f, .72f, .26f), new Color(.1f, .26f, .9f), new Color(.85f, .1f, .55f), new Color(.86f, .9f, .97f), new Color(.45f, .12f, .75f) },
                                 lights = new[] { new Color(1f, .25f, .2f), new Color(.35f, 1f, .4f), new Color(.3f, .5f, 1f), new Color(1f, .8f, .3f), new Color(1f, .4f, .85f) },
                                 tinsel = new Color(1f, .76f, .32f), bow = new Color(.62f, .02f, .05f) },
            // Rose: pinks, pearl and rose gold, like the garden's glasshouse.
            new ChristmasTheme { baubles = new[] { new Color(1f, .42f, .68f), new Color(.95f, .6f, .5f), new Color(.96f, .93f, .9f), new Color(1f, .72f, .26f) },
                                 lights = new[] { new Color(1f, .78f, .5f), new Color(1f, .55f, .8f) }, tinsel = new Color(1f, .7f, .58f), bow = new Color(.85f, .2f, .5f) },
        };
        static readonly int[] ChristmasThemeOdds = { 0, 0, 0, 2, 2, 1, 1, 3 };

        /// <summary>
        /// Dresses one fir: a tinsel garland swagged round each skirt with a bow at every hook and a
        /// bauble under every swag, more baubles nestled all over, a spiral of twinkling lights and a
        /// gold star (with a halo) on top, turned toward the garden.
        /// </summary>
        void DecorateConifer(Vector3 c, Vector3 foot, float H, float r)
        {
            var rng = new Random(seed * 7919 + Mathf.RoundToInt(c.x * 73.1f) * 31 + Mathf.RoundToInt(c.y * 51.7f));
            float Rn(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            T Pick<T>(T[] a) => a[rng.Next(a.Length)];
            var theme = ChristmasThemes[Pick(ChristmasThemeOdds)];
            const float clear = .3f;   // past the leafy wobble of the branches
            // A tree standing in a hedge shows only stubs of branches below the hedge top: nothing there.
            float buried = HedgeTopAround(new Vector2(c.x, c.y), r * 1.05f + clear);
            bool Hidden(Vector3 p, float radius) => p.y - radius < buried || InHedge(p, radius);
            float Reach(float y, float halfHeight) => Mathf.Max(ConiferRadius(H, r, y - halfHeight), Mathf.Max(ConiferRadius(H, r, y), ConiferRadius(H, r, y + halfHeight)));
            Vector3 At(float angle, float y, float radius) => foot + new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
            var baubles = new List<Vector4>();
            bool Free(Vector3 p, float radius)
            {
                foreach (var b in baubles)
                    if (Vector3.Distance(p, b) < (radius + b.w) * 1.15f) return false;
                return true;
            }
            void Bauble(Vector3 p, float radius, Color color)
            {
                if (Hidden(p, radius)) return;
                baubles.Add(new Vector4(p.x, p.y, p.z, radius));
                bool glittery = rng.NextDouble() < .25;
                Ball(p, radius, color, .06f, glittery ? .6f : 1, glittery ? 1 : 0, default, 10, 7);
                // Its little gold cap.
                OTube(new[] { p + Vector3.up * radius * .85f, p + Vector3.up * radius * 1.12f }, radius * .26f, new Color(1f, .76f, .32f), 0, 1, 0, 5);
            }

            // Tinsel swags round the four lower skirts.
            for (int tier = 0; tier < ConiferTiers - 1; tier++)
            {
                ConiferTier(H, r, tier, out float y0, out float tr, out float th);
                int swags = Mathf.Max(4, Mathf.RoundToInt(Mathf.PI * 2 * tr * .8f / 2.3f));
                float hook = y0 + th * .3f, sag = th * .13f, start = Rn(0, Mathf.PI * 2);
                const int perSwag = 10;
                var garland = new List<Vector3>();
                for (int s = 0; s < swags; s++)
                    for (int j = 0; j < perSwag; j++)
                    {
                        float f = j / (float)perSwag, angle = start + (s + f) / swags * Mathf.PI * 2, y = hook - sag * Mathf.Sin(Mathf.PI * f);
                        garland.Add(At(angle, y, ConiferRadius(H, r, y) + clear - .08f));
                    }
                garland.Add(garland[0]);
                // Where the tree stands in a hedge, only the parts outside it.
                var run = new List<Vector3>();
                foreach (var g in garland)
                {
                    if (!Hidden(g, .1f)) { run.Add(g); continue; }
                    if (run.Count > 1) OTube(run.ToArray(), .085f, theme.tinsel, .05f, .9f, 1, 6);
                    run.Clear();
                }
                if (run.Count > 1) OTube(run.ToArray(), .085f, theme.tinsel, .05f, .9f, 1, 6);

                for (int s = 0; s < swags; s++)
                {
                    // A bow at each hook.
                    float angle = start + s / (float)swags * Mathf.PI * 2;
                    Vector3 knot = At(angle, hook + .05f, ConiferRadius(H, r, hook) + clear + .02f);
                    Vector3 side = new Vector3(-Mathf.Sin(angle), 0, Mathf.Cos(angle));
                    if (!Hidden(knot, .35f)) Bow(knot, side, theme.bow);
                    // A bauble hanging under the middle of each swag.
                    float rb = Rn(.26f, .34f) * Mathf.Lerp(1.1f, .8f, tier / 3f);
                    float middle = start + (s + .5f) / swags * Mathf.PI * 2, y = hook - sag - .1f - rb;
                    Bauble(At(middle, y, Reach(y, rb) + rb * .6f), rb, Pick(theme.baubles));
                }
            }

            // More baubles nestled all over.
            int extra = Mathf.RoundToInt(H * 1.5f);
            for (int i = 0, tries = 0; i < extra && tries < extra * 6; tries++)
            {
                float y = Rn(H * .14f, H * .86f), rb = Rn(.2f, .32f) * Mathf.Lerp(1.1f, .7f, y / H), angle = Rn(0, Mathf.PI * 2);
                Vector3 p = At(angle, y, Reach(y, rb) + rb * .55f);
                if (!Free(p, rb)) continue;
                Bauble(p, rb, Pick(theme.baubles));
                i++;
            }

            // A spiral of fairy lights, bottom to top, a bulb every half unit.
            float turns = Rn(4.5f, 5.5f), a0 = Rn(0, Mathf.PI * 2), carried = 0;
            Vector3 previous = Vector3.zero;
            const int steps = 1200;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, y = Mathf.Lerp(H * .12f, H * .93f, t);
                Vector3 p = At(a0 + t * turns * Mathf.PI * 2, y, ConiferRadius(H, r, y) + clear - .05f);
                if (i > 0) carried += Vector3.Distance(previous, p);
                previous = p;
                if (i > 0 && carried < .5f) continue;
                carried = 0;
                if (Hidden(p, .1f)) continue;
                Ball(p, .09f, Pick(theme.lights), 1.5f, .2f, 0, new Vector2(Rn(0, Mathf.PI * 2), Rn(1.2f, 3.2f)), 6, 4);
            }

            // The star: gold, on a little spike, turned toward the garden, with a soft halo behind.
            Vector2 toGarden = new Vector2(skyCenter.x - c.x, skyCenter.z - c.y);
            Vector3 facing = toGarden.sqrMagnitude > .01f ? new Vector3(toGarden.x, 0, toGarden.y).normalized : Vector3.forward;
            float size = Mathf.Clamp(H * .062f, .7f, 1.15f);
            Vector3 centre = foot + Vector3.up * (H + size * .8f);
            OTube(new[] { foot + Vector3.up * (H - .3f), centre }, .07f, new Color(1f, .76f, .32f), .3f, 1, 0, 5);
            Star(centre, facing, size, size * .24f, new Color(1f, .66f, .14f), .75f);
            GlowQuad(Part.Glow, centre - facing * .15f, facing, Vector3.up, size * 2.1f, new Color(1f, .62f, .2f) * .3f);
        }

        /// <summary>A ribbon bow: two loops, a knot and two tails, spread along <paramref name="side"/>.</summary>
        void Bow(Vector3 knot, Vector3 side, Color color)
        {
            var loop = new Vector3(1, .7f, .5f);
            Ball(knot + side * .15f + Vector3.up * .05f, .13f, color, .05f, .35f, 0, default, 7, 5, loop, side);
            Ball(knot - side * .15f + Vector3.up * .05f, .13f, color, .05f, .35f, 0, default, 7, 5, loop, side);
            OTube(new[] { knot, knot + side * .08f - Vector3.up * .32f }, .04f, color, .05f, .35f, 0, 4);
            OTube(new[] { knot, knot - side * .08f - Vector3.up * .32f }, .04f, color, .05f, .35f, 0, 4);
            Ball(knot, .07f, color, .05f, .35f, 0, default, 6, 4);
        }

        /// <summary>The top of the tallest ground-standing hedge within <paramref name="reach"/> of q (minus infinity if none).</summary>
        float HedgeTopAround(Vector2 q, float reach)
        {
            float top = float.NegativeInfinity;
            foreach (var h in hedges)
            {
                if (h.points == null || h.points.Length < 2 || h.baseHeight > 0) continue;
                int n = h.points.Length, segments = h.closed ? n : n - 1;
                for (int i = 0; i < segments; i++)
                {
                    Vector2 a = h.points[i], b = h.points[(i + 1) % n], ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                    if (Vector2.Distance(q, a + ab * t) < h.thickness * .5f + reach) { top = Mathf.Max(top, floor + h.height); break; }
                }
            }
            return top;
        }

        /// <summary>Whether a ball of this radius at p would poke out of a hedge (a tree half sunk in one shows nothing there).</summary>
        bool InHedge(Vector3 p, float radius)
        {
            var q = new Vector2(p.x, p.z);
            foreach (var h in hedges)
            {
                if (h.points == null || h.points.Length < 2) continue;
                if (p.y - radius > floor + h.baseHeight + h.height || p.y + radius < floor + h.baseHeight) continue;
                int n = h.points.Length, segments = h.closed ? n : n - 1;
                for (int i = 0; i < segments; i++)
                {
                    Vector2 a = h.points[i], b = h.points[(i + 1) % n], ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                    if (Vector2.Distance(q, a + ab * t) < h.thickness * .5f + radius) return true;
                }
            }
            return false;
        }

        /// <summary>An ornament vertex: colour (alpha = glow), shine and glitter, twinkle (phase, speed).</summary>
        int OVertex(Vector3 p, Vector3 n, Color color, float glow, float shine, float glitter, Vector2 twinkle)
        {
            int i = Vertex(p, n, new Vector2(shine, glitter), new Color(color.r, color.g, color.b, glow));
            twinkles[i] = twinkle;
            return i;
        }

        /// <summary>A ball (or, with <paramref name="scale"/>, an ellipsoid stretched along <paramref name="axis"/>, y and the third axis).</summary>
        void Ball(Vector3 centre, float radius, Color color, float glow, float shine, float glitter, Vector2 twinkle, int sides, int rings,
                  Vector3 scale = default, Vector3 axis = default)
        {
            if (scale == default) scale = Vector3.one;
            if (axis == default) axis = Vector3.right;
            Vector3 third = Vector3.Cross(axis, Vector3.up);
            int start = vertices.Count;
            for (int i = 0; i <= rings; i++)
            {
                float v = i / (float)rings * Mathf.PI;
                for (int j = 0; j <= sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2;
                    Vector3 d = new Vector3(Mathf.Sin(v) * Mathf.Cos(a), -Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(a));
                    Vector3 p = axis * d.x * scale.x + Vector3.up * d.y * scale.y + third * d.z * scale.z;
                    Vector3 n = axis * d.x / scale.x + Vector3.up * d.y / scale.y + third * d.z / scale.z;
                    OVertex(centre + p * radius, n.normalized, color, glow, shine, glitter, twinkle);
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * (sides + 1) + j, b = a + sides + 1;
                    Vector3 outward = vertices[a] + vertices[b + 1] - centre * 2;
                    Triangle(Part.Ornament, a, b, a + 1, outward);
                    Triangle(Part.Ornament, a + 1, b, b + 1, outward);
                }
        }

        /// <summary>A tube of ornament (tinsel, ribbon, a star's spike) through the points.</summary>
        void OTube(Vector3[] points, float radius, Color color, float glow, float shine, float glitter, int sides)
        {
            int start = vertices.Count;
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 t = (points[Mathf.Min(points.Length - 1, i + 1)] - points[Mathf.Max(0, i - 1)]).normalized;
                Vector3 n = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) < .9f ? Vector3.up : Vector3.right).normalized
                                   : (previous - t * Vector3.Dot(previous, t)).normalized;
                previous = n;
                Vector3 b = Vector3.Cross(t, n);
                for (int j = 0; j < sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2;
                    Vector3 d = n * Mathf.Cos(a) + b * Mathf.Sin(a);
                    OVertex(points[i] + d * radius, d, color, glow, shine, glitter, Vector2.zero);
                }
            }
            for (int i = 0; i < points.Length - 1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * sides + j, a1 = start + i * sides + (j + 1) % sides;
                    Vector3 outward = normals[a] + normals[a1];
                    Triangle(Part.Ornament, a, a + sides, a1, outward);
                    Triangle(Part.Ornament, a1, a + sides, a1 + sides, outward);
                }
        }

        /// <summary>A plump five-pointed star facing <paramref name="facing"/> (flat-shaded facets, so it sparkles).</summary>
        void Star(Vector3 centre, Vector3 facing, float size, float depth, Color color, float glow)
        {
            Vector3 right = Vector3.Cross(Vector3.up, facing).normalized;
            var rim = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2, rad = i % 2 == 0 ? size : size * .42f;
                rim[i] = centre + (Vector3.up * Mathf.Cos(a) + right * Mathf.Sin(a)) * rad;
            }
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 apex = centre + facing * depth * side;
                for (int i = 0; i < 10; i++)
                {
                    Vector3 p0 = rim[i], p1 = rim[(i + 1) % 10];
                    Vector3 n = Vector3.Cross(p1 - p0, apex - p0).normalized;
                    if (Vector3.Dot(n, facing * side) < 0) n = -n;
                    int s = OVertex(apex, n, color, glow, 1, .6f, default);
                    OVertex(p0, n, color, glow, 1, .6f, default);
                    OVertex(p1, n, color, glow, 1, .6f, default);
                    Triangle(Part.Ornament, s, s + 1, s + 2, n);
                }
            }
        }

        // ------------------------------------------------------------------ lamps, fountains, arches, Santa hat

        void BuildLampPost(LampPost l)
        {
            float H = l.height > 0 ? l.height : 3.2f;
            Vector3 foot = Flat(l.position, floor);
            Lathe(Part.Iron, foot, new[] { new Vector2(.2f, 0), new Vector2(.2f, .12f), new Vector2(.14f, .18f), new Vector2(.11f, .5f), new Vector2(.07f, .7f), new Vector2(.07f, H - .55f), new Vector2(.11f, H - .5f), new Vector2(.11f, H - .45f) }, 10);
            // The lantern: glass panes under an iron cap, with a finial.
            Vector3 lamp = foot + Vector3.up * (H - .45f);
            Lathe(Part.Lamp, lamp, new[] { new Vector2(.12f, 0), new Vector2(.2f, .1f), new Vector2(.22f, .38f), new Vector2(.17f, .45f) }, 6);
            Lathe(Part.Iron, lamp + Vector3.up * .44f, new[] { new Vector2(.15f, 0), new Vector2(.3f, .05f), new Vector2(.06f, .22f), new Vector2(.03f, .3f), new Vector2(.06f, .36f), new Vector2(0, .45f) }, 6);
            // Scrolls under the lantern.
            for (int k = 0; k < 2; k++)
            {
                float side = k == 0 ? -1 : 1;
                var pts = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    float t = i / 7f, a = t * Mathf.PI * 1.4f;
                    pts[i] = lamp + new Vector3(side * (.08f + Mathf.Sin(a) * .18f), -.35f + (1 - Mathf.Cos(a)) * .16f, 0);
                }
                Tube(Part.Iron, pts, Fill(8, .02f), 5);
            }
        }

        static float[] Fill(int n, float v) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

        void BuildFountain(Fountain f)
        {
            float r = f.radius;
            Vector3 foot = Flat(f.position, floor);
            // Bottom basin: a low wall with a rolled lip, water inside.
            Lathe(Part.Stone, foot, new[] {
                new Vector2(r + .15f, 0), new Vector2(r + .15f, .45f), new Vector2(r + .25f, .55f), new Vector2(r + .05f, .65f),
                new Vector2(r - .2f, .6f), new Vector2(r - .25f, .2f), new Vector2(0, .2f) }, 40);
            WaterDisc(foot + Vector3.up * .48f, r - .24f);
            // Pedestal, middle bowl, upper pedestal, top bowl, finial.
            float mr = r * .45f;
            Lathe(Part.Stone, foot + Vector3.up * .2f, new[] {
                new Vector2(r * .22f, 0), new Vector2(r * .16f, .3f), new Vector2(r * .1f, .9f), new Vector2(r * .14f, 1.1f),
                new Vector2(mr, 1.35f), new Vector2(mr + .08f, 1.5f), new Vector2(mr - .08f, 1.52f), new Vector2(r * .08f, 1.35f) }, 28);
            WaterDisc(foot + Vector3.up * 1.62f, mr - .1f);
            float tr = r * .22f;
            Lathe(Part.Stone, foot + Vector3.up * 1.6f, new[] {
                new Vector2(r * .07f, 0), new Vector2(r * .05f, .5f), new Vector2(tr, .75f), new Vector2(tr + .05f, .85f), new Vector2(tr - .05f, .86f), new Vector2(r * .04f, .76f) }, 20);
            WaterDisc(foot + Vector3.up * 2.42f, tr - .05f);
            Lathe(Part.Stone, foot + Vector3.up * 2.4f, Sphere(.12f, 0, 6), 10);
        }

        void WaterDisc(Vector3 centre, float r)
        {
            const int ring = 32;
            int c = Vertex(centre, Vector3.up, Vector2.zero);
            for (int i = 0; i < ring; i++)
            {
                float a = i / (float)ring * Mathf.PI * 2;
                Vertex(centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r, Vector3.up, Vector2.zero);
            }
            for (int i = 0; i < ring; i++) Triangle(Part.Water, c, c + 1 + i, c + 1 + (i + 1) % ring, Vector3.up);
        }

        /// <summary>The points along an arch's curve (for hanging things from it).</summary>
        public static Vector3[] ArchCurve(Arch a, float floor, int steps = 16)
        {
            Vector3 p0 = Flat(a.a, floor), p1 = Flat(a.b, floor);
            float span = Vector3.Distance(p0, p1), spring = Mathf.Max(.5f, a.height - span * .5f);
            var pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, ang = t * Mathf.PI;
                pts[i] = Vector3.Lerp(p0, p1, (1 - Mathf.Cos(ang)) * .5f) + Vector3.up * (spring + Mathf.Sin(ang) * span * .5f);
            }
            return pts;
        }

        void BuildArch(Arch a)
        {
            var curve = ArchCurve(a, floor);
            Vector3 p0 = Flat(a.a, floor), p1 = Flat(a.b, floor);
            Tube(Part.Iron, new[] { p0, curve[0] }, new[] { .08f, .07f });
            Tube(Part.Iron, new[] { p1, curve[curve.Length - 1] }, new[] { .08f, .07f });
            Tube(Part.Iron, curve, Fill(curve.Length, .06f), 6);
            // An inner curve and little rungs between, like a trellis.
            var inner = new Vector3[curve.Length];
            Vector3 mid = (p0 + p1) * .5f + Vector3.up * curve[0].y;
            for (int i = 0; i < curve.Length; i++) inner[i] = mid + (curve[i] - mid) * .88f;
            Tube(Part.Iron, inner, Fill(inner.Length, .035f), 5);
            for (int i = 1; i < curve.Length - 1; i += 2) Tube(Part.Iron, new[] { curve[i], inner[i] }, new[] { .025f, .025f }, 4);
            foreach (var p in new[] { p0, p1 })
                Lathe(Part.Iron, p, new[] { new Vector2(.18f, 0), new Vector2(.18f, .1f), new Vector2(.1f, .2f), new Vector2(.08f, .3f) }, 8);
        }

        static readonly Color HatFur = new Color(.97f, .96f, .95f);

        /// <summary>Half the hat body's width (seen from above) at <paramref name="t"/>: 0 at the brim, 1 at the tip.</summary>
        public static float SantaHatHalfWidth(SantaHat h, float t) => .8f + (h.bodyWidth * .5f - .8f) * Mathf.Pow(1 - Mathf.Clamp01(t), 1.5f);

        /// <summary>The hat body's height at t: rising from the brim's top to its full height just behind it, then sinking to the tip.</summary>
        static float SantaHatTop(SantaHat h, float t) =>
            t < .2f ? Mathf.Lerp(h.brimHeight * .9f, h.bodyHeight, Mathf.SmoothStep(0, 1, t / .2f))
                    : Mathf.Lerp(h.bodyHeight, h.tipHeight, Mathf.SmoothStep(0, 1, (t - .2f) / .8f));

        /// <summary>
        /// A giant Santa hat lying on the ground, so it reads from overhead: a thick, shaggy white fur
        /// brim, a body slumped back from it that flops over to one side, and a fur pompom at its tip.
        /// The body is a clipped red-leaved bush, lumpy like the topiaries (the HatBush material); the
        /// fur is built from ornament vertices (matte, with a faint glow and a frosty glitter).
        /// </summary>
        void BuildSantaHat(SantaHat h)
        {
            if (h.brim == null || h.brim.Length < 2 || h.body == null || h.body.Length < 2) return;
            var fur = new Random(seed + 404);   // its own stream, so the rest of the garden doesn't shift
            float Shag() => Mathf.Pow((float)fur.NextDouble(), 3);
            const float bottom = -.4f, uvScale = 2.5f;   // a little under the lawn, so nothing shows beneath

            // One elliptical ring per point along a centre line; side is horizontal and to the right.
            void Loft(Vector2[] line, Func<float, (float w, float top)> size, int around, bool furry, out int first)
            {
                int rings = line.Length, k = around + 1;
                float total = 0;
                var along = new float[rings];
                for (int i = 1; i < rings; i++) along[i] = total += Vector2.Distance(line[i], line[i - 1]);
                var p = new Vector3[rings, k];
                var n = new Vector3[rings, k];
                var tile = new float[rings];
                var shade = new float[rings, k];
                for (int i = 0; i < rings; i++)
                {
                    Vector2 tangent = (line[Mathf.Min(rings - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                    Vector3 side = new Vector3(tangent.y, 0, -tangent.x);
                    var (w, top) = size(along[i] / total);
                    w = Mathf.Max(.04f, w);
                    float v = Mathf.Max(.04f, (top - bottom) * .5f);
                    float perimeter = Mathf.PI * (3 * (w + v) - Mathf.Sqrt((3 * w + v) * (w + 3 * v)));
                    tile[i] = Mathf.Max(1, Mathf.Round(perimeter / uvScale));
                    Vector3 centre = Flat(line[i], floor + top - v);
                    float scale = Mathf.Min(1, Mathf.Min(w, v));
                    for (int j = 0; j < k; j++)
                    {
                        float a = j / (float)around * Mathf.PI * 2, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                        if (j == around) { p[i, j] = p[i, 0]; n[i, j] = n[i, 0]; shade[i, j] = shade[i, 0]; continue; }   // the seam
                        Vector3 normal = (side * cos / w + Vector3.up * sin / v).normalized;
                        Vector3 q = centre + side * cos * w + Vector3.up * sin * v;
                        if (furry)
                        {
                            // Shaggy: lumps, finer tufts and the odd long spike.
                            float tuft = Noise(q * 4.4f + Vector3.one * 7);
                            q += normal * ((Noise(q * 1.6f) - .5f) * .55f + (tuft - .5f) * .35f + Shag() * .5f) * scale;
                            shade[i, j] = tuft;
                        }
                        else
                        {
                            // Clipped bush: big soft clumps with smaller ones on them.
                            q += normal * ((Noise(q * .55f) - .5f) * 1.2f + (Noise(q * 1.3f + Vector3.one * 5) - .5f) * .9f
                                           + (Noise(q * 3.1f + Vector3.one * 3) - .5f) * .4f) * scale;
                        }
                        p[i, j] = q;
                        n[i, j] = normal;
                    }
                }
                // The bush is shaded by its clumps: normals from the lumpy surface itself.
                if (!furry)
                {
                    var lumpy = new Vector3[rings, k];
                    for (int i = 0; i < rings; i++)
                        for (int j = 0; j < around; j++)
                        {
                            Vector3 across = p[i, (j + 1) % around] - p[i, (j + around - 1) % around];
                            Vector3 lengthwise = p[Mathf.Min(rings - 1, i + 1), j] - p[Mathf.Max(0, i - 1), j];
                            Vector3 m = Vector3.Cross(across, lengthwise).normalized;
                            if (Vector3.Dot(m, n[i, j]) < 0) m = -m;
                            lumpy[i, j] = m.sqrMagnitude > .5f ? m : n[i, j];
                        }
                    for (int i = 0; i < rings; i++) { for (int j = 0; j < around; j++) n[i, j] = lumpy[i, j]; n[i, around] = n[i, 0]; }
                }
                first = vertices.Count;
                for (int i = 0; i < rings; i++)
                    for (int j = 0; j < k; j++)
                    {
                        if (furry)
                        {
                            Color color = HatFur * Mathf.Lerp(.62f, 1.02f, n[i, j].y * .5f + .5f) * Mathf.Lerp(.82f, 1.03f, shade[i, j]);
                            OVertex(p[i, j], n[i, j], color, .3f, 0, .25f, Vector2.zero);
                        }
                        else Vertex(p[i, j], n[i, j], new Vector2(j / (float)around * tile[i], along[i] / uvScale));
                    }
                Part part = furry ? Part.Ornament : Part.HatBush;
                for (int i = 0; i < rings - 1; i++)
                    for (int j = 0; j < around; j++)
                    {
                        int a = first + i * k + j, b = a + k;
                        Vector3 outward = normals[a] + normals[a + 1] + normals[b];
                        Triangle(part, a, b, a + 1, outward);
                        Triangle(part, a + 1, b, b + 1, outward);
                    }
            }

            // The body. Its open end at the brim is closed with a fan (hidden in the fur anyway).
            var body = Resample(h.body, false, .25f);
            const int bodyAround = 48;
            Loft(body, t => (SantaHatHalfWidth(h, t), SantaHatTop(h, t)), bodyAround, false, out int bodyStart);
            {
                Vector2 back = (body[0] - body[1]).normalized;
                Vector3 n = new Vector3(back.x, 0, back.y);
                int c = Vertex(Flat(body[0], floor + SantaHatTop(h, 0) * .5f), n, new Vector2(.5f, 0));
                for (int j = 0; j < bodyAround; j++) Triangle(Part.HatBush, c, bodyStart + j, bodyStart + j + 1, n);
            }

            // The fur brim, rounded off at both ends.
            var brim = Resample(h.brim, false, .2f);
            float brimLength = 0;
            for (int i = 1; i < brim.Length; i++) brimLength += Vector2.Distance(brim[i], brim[i - 1]);
            float half = h.brimWidth * .5f;
            Loft(brim, t =>
            {
                float end = Mathf.Min(t, 1 - t) * brimLength, u = Mathf.Clamp01(end / half);
                float round = Mathf.Sqrt(1 - (1 - u) * (1 - u));
                float mid = (h.brimHeight + bottom) * .5f;
                return (half * round, mid + (h.brimHeight - mid) * round);
            }, 30, true, out _);

            // The pompom, just past the tip.
            {
                Vector2 tip = body[^1], dir = (body[^1] - body[^2]).normalized;
                float r = h.pompomRadius;
                Vector3 centre = Flat(tip + dir * r * .45f, floor + r * .85f);
                const int sides = 30, rings = 18;
                int start = vertices.Count;
                for (int i = 0; i <= rings; i++)
                {
                    float polar = i / (float)rings * Mathf.PI;
                    for (int j = 0; j <= sides; j++)
                    {
                        float a = j / (float)sides * Mathf.PI * 2;
                        Vector3 d = new Vector3(Mathf.Sin(polar) * Mathf.Cos(a), -Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(a));
                        Vector3 p = centre + d * r;
                        float tuft = Noise(p * 4.4f + Vector3.one * 3);
                        bool pole = i == 0 || i == rings;
                        if (!pole) p += d * ((Noise(p * 1.8f) - .5f) * .5f + (tuft - .5f) * .35f + Shag() * .45f);
                        Color color = HatFur * Mathf.Lerp(.6f, 1.02f, d.y * .5f + .5f) * Mathf.Lerp(.82f, 1.03f, tuft);
                        OVertex(p, d, color, .3f, 0, .25f, Vector2.zero);
                    }
                }
                for (int i = 0; i < rings; i++)
                    for (int j = 0; j < sides; j++)
                    {
                        int a = start + i * (sides + 1) + j, b = a + sides + 1;
                        Vector3 outward = vertices[a] + vertices[b + 1] - centre * 2;
                        Triangle(Part.Ornament, a, b, a + 1, outward);
                        Triangle(Part.Ornament, a + 1, b, b + 1, outward);
                    }
            }
        }

        // ------------------------------------------------------------------ glow, stars, moon

        void GlowQuad(Part part, Vector3 centre, Vector3 normal, Vector3 upHint, float radius, Color color)
        {
            Vector3 right = Vector3.Cross(upHint, normal).normalized;
            if (right.sqrMagnitude < .01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(normal, right).normalized;
            int a = Vertex(centre + (-right - up) * radius, normal, new Vector2(0, 0), color);
            Vertex(centre + (right - up) * radius, normal, new Vector2(1, 0), color);
            Vertex(centre + (right + up) * radius, normal, new Vector2(1, 1), color);
            Vertex(centre + (-right + up) * radius, normal, new Vector2(0, 1), color);
            Triangle(part, a, a + 1, a + 2, normal);
            Triangle(part, a, a + 2, a + 3, normal);
        }

        void BuildSky()
        {
            var sky = new Random(seed + 77);
            float S(float a, float b) => a + (float)sky.NextDouble() * (b - a);
            for (int i = 0; i < stars; i++)
            {
                float az = S(0, Mathf.PI * 2), el = Mathf.Asin(S(Mathf.Sin(6 * Mathf.Deg2Rad), .97f));
                Vector3 dir = new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az));
                float bright = Mathf.Pow(S(0, 1), 3);
                Color c = Color.Lerp(new Color(.55f, .65f, 1f), new Color(1f, .95f, .85f), S(0, 1)) * (.35f + bright * 1.2f);
                GlowQuad(Part.Glow, skyCenter + dir * starRadius, -dir, Vector3.up, S(.35f, .8f) + bright * .9f, c);
            }
            if (moonSize > 0)
            {
                Vector3 toCentre = (skyCenter - moonPosition).normalized;
                GlowQuad(Part.Moon, moonPosition, toCentre, Vector3.up, moonSize, Color.white);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The big top, generated as one mesh: a stadium-shaped striped wall, a canvas roof that sweeps
    /// up to a ridge between the two king poles, tiered stands around the inside, the sawdust floor,
    /// the ring and its curb, and swags of light bulbs along the top of the wall.
    /// Local space: y = 0 is the ring floor; the rounded ends are centred on (0, zStart) and (0, zEnd).
    /// Sub-meshes: 0 canvas, 1 stands, 2 floor, 3 ring curb, 4 ring floor, 5 bulbs.
    /// Anything past <see cref="cutZ"/> is left out, so the far end can open onto other spaces.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class CircusTent : MonoBehaviour
    {
        [Header("Shape")]
        public float zStart = -12;
        public float zEnd = 66;
        [Min(4)] public float radius = 24;
        [Min(1)] public float wallHeight = 25;
        [Min(1)] public float peakHeight = 42;
        [Tooltip("Higher values keep the roof low near the wall and steep near the poles.")]
        [Range(1, 3)] public float roofCurve = 1.8f;
        [Min(.5f)] public float stripeWidth = 2.4f;
        [Tooltip("Everything past this Z is left out (the far end is closed by the backdrop instead).")]
        public float cutZ = 1000;

        [Header("Stands")]
        [Range(0, 16)] public int standRows = 8;
        [Min(.3f)] public float rowDepth = 1.3f;
        [Min(.1f)] public float rowRise = .8f;

        [Header("Ring")]
        public float ringZ = 25;
        [Min(1)] public float ringRadius = 9;
        public float curbHeight = .7f, curbWidth = .6f;

        [Header("Bulbs")]
        [Min(1)] public float swagLength = 6;
        [Range(2, 12)] public int bulbsPerSwag = 6;
        public float swagDrop = 1.1f, bulbSize = .22f;

        const int Submeshes = 6;
        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = new List<int>[Submeshes];

        void OnEnable() => Rebuild();
        void OnValidate() => Rebuild();

        public void Rebuild()
        {
            if (!mesh)
            {
                mesh = new Mesh { name = "Circus Tent", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.hideFlags = HideFlags.DontSave;
            }
            vertices.Clear();
            uvs.Clear();
            for (int i = 0; i < Submeshes; i++) (triangles[i] ??= new List<int>()).Clear();

            BuildCanvas();
            BuildStands();
            BuildFloor();
            BuildRing();
            BuildBulbs();

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = Submeshes;
            for (int i = 0; i < Submeshes; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ outline

        /// <summary>Points around the stadium outline at radius r, with the matching point on the ridge.</summary>
        List<(Vector2 p, Vector2 ridge)> Outline(float r, float step = 2)
        {
            var list = new List<(Vector2, Vector2)>();
            float length = Mathf.Max(0, zEnd - zStart);
            int straight = Mathf.Max(1, Mathf.CeilToInt(length / step));
            // Point count depends on the tent radius only, so outlines at different radii line up.
            int arc = Mathf.Max(8, Mathf.CeilToInt(Mathf.PI * radius / step));
            // Right side (+x), going toward zEnd.
            for (int i = 0; i < straight; i++)
            {
                float z = zStart + length * i / straight;
                list.Add((new Vector2(r, z), new Vector2(0, z)));
            }
            // Far end.
            for (int i = 0; i < arc; i++)
            {
                float a = Mathf.PI * i / arc;
                list.Add((new Vector2(r * Mathf.Cos(a), zEnd + r * Mathf.Sin(a)), new Vector2(0, zEnd)));
            }
            // Left side (-x), going back toward zStart.
            for (int i = 0; i < straight; i++)
            {
                float z = zEnd - length * i / straight;
                list.Add((new Vector2(-r, z), new Vector2(0, z)));
            }
            // Near end.
            for (int i = 0; i < arc; i++)
            {
                float a = Mathf.PI + Mathf.PI * i / arc;
                list.Add((new Vector2(r * Mathf.Cos(a), zStart + r * Mathf.Sin(a)), new Vector2(0, zStart)));
            }
            list.Add(list[0]); // close the loop (duplicate so the stripes can wrap)
            return list;
        }

        static Vector3 XZ(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // ------------------------------------------------------------------ parts

        void BuildCanvas()
        {
            var outline = Outline(radius);
            float total = 0;
            var distance = new float[outline.Count];
            for (int i = 1; i < outline.Count; i++)
            {
                total += Vector2.Distance(outline[i].p, outline[i - 1].p);
                distance[i] = total;
            }
            // A whole number of red/cream pairs, so the stripes meet cleanly where the loop closes.
            float pairs = Mathf.Max(1, Mathf.Round(total / (stripeWidth * 2)));
            const int roofRows = 14;
            int columns = outline.Count;
            int start = vertices.Count;
            for (int i = 0; i < columns; i++)
            {
                float u = distance[i] / total * pairs;
                var (p, ridge) = outline[i];
                vertices.Add(XZ(p, 0));
                uvs.Add(new Vector2(u, 0));
                for (int k = 0; k <= roofRows; k++)
                {
                    float t = (float)k / roofRows;
                    Vector2 q = Vector2.Lerp(p, ridge, t);
                    float y = wallHeight + (peakHeight - wallHeight) * Mathf.Pow(t, roofCurve);
                    vertices.Add(XZ(q, y));
                    uvs.Add(new Vector2(u, y / 8f));
                }
            }
            int rows = roofRows + 2;
            var tris = triangles[0];
            for (int i = 0; i < columns - 1; i++)
                for (int k = 0; k < rows - 1; k++)
                {
                    int a = start + i * rows + k, b = a + rows;
                    // Seen from inside the tent.
                    Vector3 inward = XZ(outline[i].ridge - outline[i].p, 0) + Vector3.down * .3f * k;
                    Quad(tris, a, b, b + 1, a + 1, inward);
                }
        }

        void BuildStands()
        {
            if (standRows <= 0) return;
            var tris = triangles[1];
            for (int row = 0; row < standRows; row++)
            {
                float outer = radius - .05f - row * rowDepth, inner = outer - rowDepth;
                if (inner <= .5f) break;
                float top = (standRows - row) * rowRise, below = (standRows - row - 1) * rowRise;
                var o = Outline(outer, 3);
                var n = Outline(inner, 3);
                for (int i = 0; i < o.Count - 1; i++)
                {
                    // Tread.
                    int a = Add(XZ(o[i].p, top), new Vector2(o[i].p.x + o[i].p.y, 0) * .25f);
                    Add(XZ(o[i + 1].p, top), new Vector2(o[i + 1].p.x + o[i + 1].p.y, 0) * .25f);
                    Add(XZ(n[i + 1].p, top), new Vector2(n[i + 1].p.x + n[i + 1].p.y, rowDepth) * .25f);
                    Add(XZ(n[i].p, top), new Vector2(n[i].p.x + n[i].p.y, rowDepth) * .25f);
                    Quad(tris, a, a + 1, a + 2, a + 3, Vector3.up);
                    // Riser down to the next row.
                    int b = Add(XZ(n[i].p, top), new Vector2(n[i].p.x + n[i].p.y, 0) * .25f);
                    Add(XZ(n[i + 1].p, top), new Vector2(n[i + 1].p.x + n[i + 1].p.y, 0) * .25f);
                    Add(XZ(n[i + 1].p, below), new Vector2(n[i + 1].p.x + n[i + 1].p.y, rowRise) * .25f);
                    Add(XZ(n[i].p, below), new Vector2(n[i].p.x + n[i].p.y, rowRise) * .25f);
                    Quad(tris, b, b + 1, b + 2, b + 3, XZ(n[i].ridge - n[i].p, 0));
                }
            }
        }

        void BuildFloor()
        {
            float x = radius + 2, z0 = zStart - radius - 2, z1 = Mathf.Min(zEnd + radius + 2, cutZ);
            int a = Add(new Vector3(-x, 0, z0), new Vector2(-x, z0) / 6);
            Add(new Vector3(x, 0, z0), new Vector2(x, z0) / 6);
            Add(new Vector3(x, 0, z1), new Vector2(x, z1) / 6);
            Add(new Vector3(-x, 0, z1), new Vector2(-x, z1) / 6);
            Quad(triangles[2], a, a + 1, a + 2, a + 3, Vector3.up);
        }

        void BuildRing()
        {
            const int segments = 72;
            Vector3 centre = new Vector3(0, 0, ringZ);
            float rIn = ringRadius, rOut = ringRadius + curbWidth;
            int hub = Add(centre + Vector3.up * .02f, new Vector2(.5f, .5f));
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI * 2 * i / segments, a1 = Mathf.PI * 2 * (i + 1) / segments;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                // Ring floor (a fan).
                int f = Add(centre + d0 * rIn + Vector3.up * .02f, RingUv(d0));
                Add(centre + d1 * rIn + Vector3.up * .02f, RingUv(d1));
                Tri(triangles[4], hub, f, f + 1, Vector3.up);
                // Curb: inner face, top, outer face. U runs around the ring for painted blocks.
                float u0 = (float)i / segments * 24, u1 = (float)(i + 1) / segments * 24;
                int c = Add(centre + d0 * rIn, new Vector2(u0, 0));
                Add(centre + d1 * rIn, new Vector2(u1, 0));
                Add(centre + d1 * rIn + Vector3.up * curbHeight, new Vector2(u1, .5f));
                Add(centre + d0 * rIn + Vector3.up * curbHeight, new Vector2(u0, .5f));
                Quad(triangles[3], c, c + 1, c + 2, c + 3, -d0);
                int t = Add(centre + d0 * rIn + Vector3.up * curbHeight, new Vector2(u0, .5f));
                Add(centre + d1 * rIn + Vector3.up * curbHeight, new Vector2(u1, .5f));
                Add(centre + d1 * rOut + Vector3.up * curbHeight, new Vector2(u1, .6f));
                Add(centre + d0 * rOut + Vector3.up * curbHeight, new Vector2(u0, .6f));
                Quad(triangles[3], t, t + 1, t + 2, t + 3, Vector3.up);
                int o = Add(centre + d0 * rOut + Vector3.up * curbHeight, new Vector2(u0, .6f));
                Add(centre + d1 * rOut + Vector3.up * curbHeight, new Vector2(u1, .6f));
                Add(centre + d1 * rOut, new Vector2(u1, 1));
                Add(centre + d0 * rOut, new Vector2(u0, 1));
                Quad(triangles[3], o, o + 1, o + 2, o + 3, d0);
            }
        }

        static Vector2 RingUv(Vector3 direction) => new Vector2(.5f + direction.x * .5f, .5f + direction.z * .5f);

        void BuildBulbs()
        {
            var outline = Outline(radius - .25f, .5f);
            float y = wallHeight - .4f, walked = 0, nextAnchor = 0;
            Vector3 previousAnchor = XZ(outline[0].p, y);
            for (int i = 1; i < outline.Count; i++)
            {
                walked += Vector2.Distance(outline[i].p, outline[i - 1].p);
                if (walked < nextAnchor + swagLength && i < outline.Count - 1) continue;
                nextAnchor = walked;
                Vector3 anchor = XZ(outline[i].p, y);
                for (int b = 1; b <= bulbsPerSwag; b++)
                {
                    float t = (float)b / (bulbsPerSwag + 1);
                    Vector3 p = Vector3.Lerp(previousAnchor, anchor, t) + Vector3.down * swagDrop * 4 * t * (1 - t);
                    Bulb(p);
                }
                Bulb(anchor);
                previousAnchor = anchor;
            }
        }

        void Bulb(Vector3 centre)
        {
            if (centre.z > cutZ - .3f) return;
            // A small octahedron: cheap and reads as a glowing dot from any angle.
            float s = bulbSize;
            Vector3[] p = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int a = vertices.Count;
            foreach (var d in p) Add(centre + d * s, Vector2.one * .5f);
            int[,] faces = { { 0, 4, 3 }, { 0, 3, 5 }, { 0, 5, 2 }, { 0, 2, 4 }, { 1, 3, 4 }, { 1, 5, 3 }, { 1, 2, 5 }, { 1, 4, 2 } };
            for (int f = 0; f < 8; f++)
            {
                Vector3 outward = p[faces[f, 0]] + p[faces[f, 1]] + p[faces[f, 2]];
                Tri(triangles[5], a + faces[f, 0], a + faces[f, 1], a + faces[f, 2], outward);
            }
        }

        // ------------------------------------------------------------------ helpers

        int Add(Vector3 v, Vector2 uv)
        {
            vertices.Add(v);
            uvs.Add(uv);
            return vertices.Count - 1;
        }

        void Quad(List<int> tris, int a, int b, int c, int d, Vector3 facing)
        {
            Tri(tris, a, b, c, facing);
            Tri(tris, a, c, d, facing);
        }

        /// <summary>Adds a triangle wound so its front face points along <paramref name="facing"/>.</summary>
        void Tri(List<int> tris, int a, int b, int c, Vector3 facing)
        {
            if ((vertices[a].z + vertices[b].z + vertices[c].z) / 3 > cutZ) return;
            Vector3 n = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (n.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(n, facing) < 0) (b, c) = (c, b);
            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }
    }
}

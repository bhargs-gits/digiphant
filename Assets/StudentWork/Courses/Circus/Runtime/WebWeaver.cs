using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ABA.Circus
{
    /// <summary>
    /// Builds spider-silk meshes for the ABA/Circus/Web shader: thin strands (ribbons the shader turns
    /// to face the camera) and gauze sheets, all in one mesh. Every vertex also carries an anchor, the
    /// wall point it shrinks back to when the web is torn (_Tear). Also builds plain lit meshes for root
    /// tendrils and cocoons (Tubes, Blobs). Positions are in whatever space the caller works in.
    /// </summary>
    public sealed class WebWeaver
    {
        readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>(), anchors = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Vector4> data = new List<Vector4>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();
        readonly System.Random random;

        public WebWeaver(int seed) => random = new System.Random(seed);

        public int VertexCount => positions.Count;
        public float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
        public bool Chance(float p) => random.NextDouble() < p;

        /// <summary>A dusty silk tint: pale grey to brown, with the given opacity.</summary>
        public Color Silk(float alpha)
        {
            float v = R(.55f, 1.15f);
            Color c = Chance(.15f) ? new Color(.6f, .54f, .48f) : new Color(.74f, .73f, .72f);
            return new Color(c.r * v, c.g * v, c.b * v, alpha);
        }

        /// <summary>Points on a thread hung between a and b, sagging by sag (units) at the middle.</summary>
        public static List<Vector3> Sag(Vector3 a, Vector3 b, float sag, float step = .35f)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, b) / step), 2, 40);
            var points = new List<Vector3>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                points.Add(Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4 * t * (1 - t)));
            }
            return points;
        }

        /// <summary>
        /// A strand through the points. Each point shrinks to anchorStart or anchorEnd (whichever end it's
        /// nearer), or to its own anchor. Where the anchor changes the strand is split in two (the point
        /// there is doubled), so a torn strand comes apart instead of stretching across the gap.
        /// </summary>
        public void Strand(IList<Vector3> points, float width, Color tint, Vector3 anchorStart, Vector3 anchorEnd, IList<Vector3> pointAnchors = null)
        {
            int n = points.Count;
            if (n < 2) return;
            float rnd = (float)random.NextDouble();
            Vector3 AnchorAt(int i) => pointAnchors != null ? pointAnchors[i] : i / (float)(n - 1) < .5f ? anchorStart : anchorEnd;
            bool connect = false;
            for (int i = 0; i < n; i++)
            {
                Vector3 anchor = AnchorAt(i);
                if (connect && anchor != AnchorAt(i - 1))
                {
                    // Close the previous piece at this point, then start a new piece here.
                    AddPair(points, i, n, width, rnd, AnchorAt(i - 1), tint, true);
                    connect = false;
                }
                AddPair(points, i, n, width, rnd, anchor, tint, connect);
                connect = true;
            }
        }

        void AddPair(IList<Vector3> points, int i, int n, float width, float rnd, Vector3 anchor, Color tint, bool connect)
        {
            Vector3 tangent = (points[Mathf.Min(i + 1, n - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
            float t = i / (float)(n - 1);
            int v = positions.Count;
            for (int side = -1; side <= 1; side += 2)
            {
                positions.Add(points[i]);
                normals.Add(tangent);
                uvs.Add(new Vector2(t, side));
                data.Add(new Vector4(width, 0, rnd, 0));
                anchors.Add(anchor);
                colors.Add(tint);
            }
            if (!connect) return;
            triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
            triangles.Add(v - 1); triangles.Add(v + 1); triangles.Add(v);
        }

        /// <summary>A thread hung between two wall points, shrinking back to them when torn.</summary>
        public void Thread(Vector3 a, Vector3 b, float sag, float width, Color tint) => Strand(Sag(a, b, sag), width, tint, a, b);

        /// <summary>
        /// Gauze stretched between four corners (a, b, c, d round the edge), sagging by sag in the middle.
        /// Each vertex shrinks to its nearest corner that is a wall point (cornerIsWall), or to the nearest corner.
        /// </summary>
        public void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float sag, Color tint, int divisions = 6, bool[] cornerIsWall = null)
        {
            float rnd = (float)random.NextDouble();
            int first = positions.Count, n = Mathf.Max(2, divisions);
            Vector3[] corners = { a, b, c, d };
            float uScale = R(.8f, 1.6f), vScale = R(.8f, 1.6f);
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n, v = j / (float)n;
                    Vector3 p = Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v);
                    // Belly down, and fray the free edges inward a little.
                    p += Vector3.down * (sag * 16 * u * (1 - u) * v * (1 - v));
                    Vector3 anchor = a;
                    float best = float.MaxValue;
                    for (int k = 0; k < 4; k++)
                    {
                        if (cornerIsWall != null && !cornerIsWall[k]) continue;
                        float dist = (corners[k] - p).sqrMagnitude;
                        if (dist < best) { best = dist; anchor = corners[k]; }
                    }
                    positions.Add(p);
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(u * uScale, v * vScale));
                    data.Add(new Vector4(0, 1, rnd, 0));
                    anchors.Add(anchor);
                    // Thinner toward the edges, so sheets fade into their threads.
                    float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 5);
                    colors.Add(new Color(tint.r, tint.g, tint.b, tint.a * edge));
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int v0 = first + j * (n + 1) + i;
                    triangles.Add(v0); triangles.Add(v0 + n + 1); triangles.Add(v0 + 1);
                    triangles.Add(v0 + 1); triangles.Add(v0 + n + 1); triangles.Add(v0 + n + 2);
                }
        }

        /// <summary>A fuzzy ball of tangled silk (a wrapped husk, or a knot where threads meet).</summary>
        public void Tangle(Vector3 center, float radius, int strands, Color tint, Vector3 anchor)
        {
            for (int i = 0; i < strands; i++)
            {
                Vector3 axis = Random3().normalized, start = Random3().normalized;
                float sweep = R(1.2f, 3.4f), r = radius * R(.6f, 1.05f);
                var points = new List<Vector3>(9);
                for (int k = 0; k <= 8; k++)
                    points.Add(center + Quaternion.AngleAxis(sweep * Mathf.Rad2Deg * k / 8f, axis) * start * r);
                Strand(points, R(.006f, .014f), tint, anchor, anchor);
            }
        }

        Vector3 Random3() => new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)) + new Vector3(1e-3f, 0, 0);

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, data);
            mesh.SetUVs(2, anchors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            // Strands are widened in the vertex shader and sway, so pad the bounds.
            var b = mesh.bounds;
            b.Expand(.6f);
            mesh.bounds = b;
            return mesh;
        }
    }

    /// <summary>Plain lit meshes: tapered tubes (roots, tendrils) and lumpy ellipsoids (cocoons).</summary>
    public sealed class SolidWeaver
    {
        readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> triangles = new List<int>();

        public int VertexCount => positions.Count;

        /// <summary>A tube along the path, radius r0 at the start tapering to r1 at the end.</summary>
        public void Tube(IList<Vector3> path, float r0, float r1, int sides = 6)
        {
            int n = path.Count;
            if (n < 2) return;
            int first = positions.Count;
            Vector3 previousNormal = Vector3.zero;
            float along = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 normal = previousNormal == Vector3.zero ? Vector3.Cross(tangent, Mathf.Abs(tangent.y) > .9f ? Vector3.right : Vector3.up).normalized
                                                                : Vector3.ProjectOnPlane(previousNormal, tangent).normalized;
                if (normal.sqrMagnitude < .5f) normal = Vector3.Cross(tangent, Vector3.right).normalized;
                previousNormal = normal;
                Vector3 binormal = Vector3.Cross(tangent, normal);
                if (i > 0) along += Vector3.Distance(path[i], path[i - 1]);
                float t = i / (float)(n - 1);
                float r = Mathf.Lerp(r0, r1, t * t * .6f + t * .4f);
                for (int k = 0; k <= sides; k++)
                {
                    float a = Mathf.PI * 2 * k / sides;
                    Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    positions.Add(path[i] + dir * r);
                    normals.Add(dir);
                    uvs.Add(new Vector2(k / (float)sides, along * 1.5f));
                }
                if (i > 0)
                {
                    int row = first + i * (sides + 1), prev = row - sides - 1;
                    for (int k = 0; k < sides; k++)
                    {
                        triangles.Add(prev + k); triangles.Add(prev + k + 1); triangles.Add(row + k);
                        triangles.Add(prev + k + 1); triangles.Add(row + k + 1); triangles.Add(row + k);
                    }
                }
            }
        }

        /// <summary>A lumpy ellipsoid: radius r across, length along axis.</summary>
        public void Blob(Vector3 center, Vector3 axis, float length, float r, int seed)
        {
            const int rings = 10, sides = 12;
            var random = new System.Random(seed);
            float phase = (float)random.NextDouble() * 10;
            axis = axis.normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
            int first = positions.Count;
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings, theta = Mathf.PI * t;
                float along = -Mathf.Cos(theta) * length * .5f;
                // Pinched like something wrapped tight, with bumps.
                float radius = Mathf.Sin(theta) * r * (1 + .12f * Mathf.Sin(t * 19 + phase));
                for (int k = 0; k <= sides; k++)
                {
                    float a = Mathf.PI * 2 * k / sides;
                    float bump = 1 + .1f * Mathf.Sin(a * 3 + t * 7 + phase);
                    Vector3 radial = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    positions.Add(center + axis * along + radial * radius * bump);
                    normals.Add((radial * Mathf.Sin(theta) - axis * Mathf.Cos(theta) * .8f).normalized);
                    uvs.Add(new Vector2(k / (float)sides, t * 2));
                }
                if (i > 0)
                {
                    int row = first + i * (sides + 1), prev = row - sides - 1;
                    for (int k = 0; k < sides; k++)
                    {
                        triangles.Add(prev + k); triangles.Add(prev + k + 1); triangles.Add(row + k);
                        triangles.Add(prev + k + 1); triangles.Add(row + k + 1); triangles.Add(row + k);
                    }
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

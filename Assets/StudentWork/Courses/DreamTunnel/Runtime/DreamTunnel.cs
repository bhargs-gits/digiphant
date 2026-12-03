using UnityEngine;
using UnityEngine.Rendering;

namespace ABA.Tunnel
{
    /// <summary>
    /// Procedural tunnel of overlapping, torn-edged felt layers (local +Z = direction of travel).
    /// The mesh is rebuilt from these settings whenever they change, also in edit mode, and is
    /// never saved into the scene, so the scene file stays small and every setting stays live.
    /// Colours live on the material (ABA/DreamTunnelFelt); vertex colours only carry data.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class DreamTunnel : MonoBehaviour
    {
        [Header("Size (Unity units, local space)")]
        [Tooltip("Walkable length ahead of the start point.")]
        [Min(1)] public float frontLength = 40;
        [Tooltip("Extra tunnel past the walkable end, so the camera ahead of the elephant stays inside.")]
        [Min(0)] public float frontPadding = 14;
        [Tooltip("Tunnel behind the start point, receding into the glow.")]
        [Min(1)] public float backLength = 30;
        [Min(.5f)] public float radius = 3.8f;
        [Tooltip("Height of the tunnel axis above the floor.")]
        public float centerHeight = 2.4f;
        [Tooltip("Where the walking surface is (the bottom of the tube is squashed flat here).")]
        public float floorHeight = 0;

        [Header("Layers")]
        public int seed = 11;
        [Range(.2f, 2)] public float layerSpacing = .9f;
        [Tooltip("How far each layer reaches forward, as a multiple of the spacing.")]
        [Range(1, 4)] public float layerOverlap = 2.4f;
        [Tooltip("How far each torn lip curls in from the wall, as a fraction of the radius.")]
        [Range(0, .5f)] public float lipInset = .24f;
        [Tooltip("Raggedness of the torn edges (large tears; fine fibres come from the material).")]
        [Range(0, 1)] public float tear = .35f;
        [Tooltip("Sideways wandering of the layer centres (the swirl).")]
        [Range(0, 1.5f)] public float drift = .45f;
        [Tooltip("How quickly the tear pattern spirals along the tunnel.")]
        [Range(0, 2)] public float twist = .6f;
        [Tooltip("Length over which the deep end narrows and closes into the glow.")]
        [Min(0)] public float closeLength = 12;
        [Header("Doorway ends")]
        [Tooltip("Above zero: both ends of the tunnel narrow into a rounded doorway this wide (half-width) and tall, standing on the floor.")]
        [Min(0)] public float endOpeningHalfWidth = 0;
        [Min(0)] public float endOpeningHeight = 0;
        [Tooltip("Length over which each end blends from the round tube into the doorway shape.")]
        [Min(.1f)] public float endBlendLength = 5;
        [Tooltip("Keep the round tube at the start (back) end instead of blending into the doorway shape.")]
        public bool roundStart;
        [Tooltip("Keep the round tube at the far end instead of blending into the doorway shape.")]
        public bool roundEnd;
        [Range(24, 192)] public int segments = 128;

        [Header("Bend (optional)")]
        [Tooltip("Local XZ points the tunnel's centre line follows. Empty: straight along +Z.")]
        public Vector2[] bendPath = new Vector2[0];
        [Tooltip("Distance along the bend path where local z = 0 sits.")]
        public float bendStart;
        [Range(2, 10)] public int rowsPerLayer = 6;

        [Header("Contact shadow")]
        [Tooltip("Usually the elephant's travel root. Darkens the floor under it.")]
        public Transform contactShadowTarget;
        [Min(0)] public float contactShadowRadius = 3f;

        public float WalkStart => -1f;
        public float WalkEnd => frontLength;
        public int LayerCount { get; private set; }
        public int VertexCount { get; private set; }

        static readonly int ContactShadowId = Shader.PropertyToID("_ContactShadow");
        MaterialPropertyBlock block;
        Mesh mesh;
        bool dirty = true;

        void OnEnable() { dirty = true; Rebuild(); }

        void OnValidate()
        {
            dirty = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this) Rebuild(); };
#endif
        }

        void Update()
        {
            if (dirty) Rebuild();
            UpdateContactShadow();
        }

        public void UpdateContactShadow()
        {
            Vector4 value = Vector4.zero;
            if (contactShadowTarget && isActiveAndEnabled)
            {
                Vector3 p = contactShadowTarget.position;
                value = new Vector4(p.x, transform.TransformPoint(0, floorHeight, 0).y, p.z, contactShadowRadius);
            }
            var target = GetComponent<MeshRenderer>();
            if (!target) return;
            block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(block);
            block.SetVector(ContactShadowId, value);
            target.SetPropertyBlock(block);
        }

        void OnDisable() => ReleaseMesh();
        void OnDestroy() => ReleaseMesh();

        void ReleaseMesh()
        {
            if (!mesh) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }

        /// <summary>Floor half-width of the tube (before the lips curl in).</summary>
        public float FloorHalfWidth
        {
            get
            {
                float h = Mathf.Clamp((floorHeight - centerHeight) / radius, -1, 1);
                return radius * Mathf.Sqrt(1 - h * h);
            }
        }

        /// <summary>Largest inward curl of a torn lip, in units.</summary>
        public float MaxLipCurl => lipInset * radius * 1.3f;

        public void Rebuild()
        {
            dirty = false;
            var filter = GetComponent<MeshFilter>();
            if (!mesh)
                mesh = new Mesh { name = "Dream Tunnel (generated)", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            Build(mesh);
            filter.sharedMesh = mesh;
            UpdateContactShadow();
        }

        // Sum of sines with whole-number frequencies: smooth and seamless around the ring.
        struct RingNoise
        {
            readonly float[] phase, amplitude;
            readonly int[] frequency;
            readonly float total;

            public RingNoise(System.Random random, int[] frequencies, float falloff)
            {
                frequency = frequencies;
                phase = new float[frequencies.Length];
                amplitude = new float[frequencies.Length];
                total = 0;
                for (int i = 0; i < frequencies.Length; i++)
                {
                    phase[i] = (float)random.NextDouble() * Mathf.PI * 2;
                    amplitude[i] = Mathf.Pow(falloff, i) * (.6f + .4f * (float)random.NextDouble());
                    total += amplitude[i];
                }
            }

            public float Sample(float angle)
            {
                float sum = 0;
                for (int i = 0; i < frequency.Length; i++) sum += amplitude[i] * Mathf.Sin(frequency[i] * angle + phase[i]);
                return sum / total; // roughly -1..1
            }
        }

        Vector2 Center(float z) => new Vector2(
            drift * (Mathf.Sin(z * .21f + seed) + .5f * Mathf.Sin(z * .53f + seed * 1.7f)) / 1.5f,
            drift * .6f * (Mathf.Sin(z * .17f + seed * .3f) + .5f * Mathf.Sin(z * .41f)) / 1.5f);

        float Taper(float z)
        {
            if (closeLength <= 0) return 1;
            float k = Mathf.Clamp01((z + backLength) / closeLength);
            return Mathf.Lerp(.08f, 1, k * k * (3 - 2 * k));
        }

        float EndBlend(float z, float zStart, float zEnd)
        {
            if (endOpeningHeight <= 0 || endOpeningHalfWidth <= 0) return 0;
            float into = Mathf.Min(roundStart ? float.MaxValue : z - zStart, roundEnd ? float.MaxValue : zEnd - z);
            float k = Mathf.Clamp01(into / endBlendLength);
            return 1 - k * k * (3 - 2 * k);
        }

        // Rounded-rectangle doorway (superellipse) standing on the floor, scaled about its centre.
        Vector2 DoorPoint(float cos, float sin, float scale)
        {
            const float e = 2f / 5f;
            float cy = floorHeight + endOpeningHeight * .5f;
            return new Vector2(endOpeningHalfWidth * scale * Mathf.Sign(cos) * Mathf.Pow(Mathf.Abs(cos), e),
                               cy + endOpeningHeight * .5f * scale * Mathf.Sign(sin) * Mathf.Pow(Mathf.Abs(sin), e));
        }

        float SquashFloor(float y) => y < floorHeight ? floorHeight - (floorHeight - y) * .1f : y;

        /// <summary>Moves each vertex from the straight +Z tunnel onto the bend path (by distance along it).</summary>
        void Bend(Vector3[] vertices)
        {
            if (bendPath == null || bendPath.Length < 2) return;
            int n = bendPath.Length;
            var distance = new float[n];
            for (int i = 1; i < n; i++) distance[i] = distance[i - 1] + Vector2.Distance(bendPath[i], bendPath[i - 1]);
            if (distance[n - 1] <= 0) return;
            for (int v = 0; v < vertices.Length; v++)
            {
                float s = vertices[v].z + bendStart;
                int i = 1;
                while (i < n - 1 && distance[i] < s) i++;
                Vector2 a = bendPath[i - 1], b = bendPath[i];
                float length = Mathf.Max(1e-5f, distance[i] - distance[i - 1]);
                Vector2 tangent = (b - a) / length;
                // Smooth the tangent across the joint so layers don't crease at each path point.
                float t = (s - distance[i - 1]) / length;
                if (t > .5f && i < n - 1) tangent = Vector2.Lerp(tangent, (bendPath[i + 1] - b).normalized, (t - .5f)).normalized;
                else if (t < .5f && i > 1) tangent = Vector2.Lerp(tangent, (a - bendPath[i - 2]).normalized, .5f - t).normalized;
                Vector2 point = a + (b - a) * t;            // extrapolates past either end
                Vector2 right = new Vector2(tangent.y, -tangent.x);
                Vector2 p = point + right * vertices[v].x;
                vertices[v] = new Vector3(p.x, vertices[v].y, p.y);
            }
        }

        void Build(Mesh target)
        {
            float zMin = -backLength, zMax = frontLength + frontPadding;
            int layers = Mathf.Max(2, Mathf.CeilToInt((zMax - zMin) / layerSpacing));
            int rows = Mathf.Max(2, rowsPerLayer);
            int columns = segments + 1;
            int perLayer = columns * rows;
            int wallRows = Mathf.CeilToInt((zMax - zMin + layerSpacing * layerOverlap) / layerSpacing) + 1;
            LayerCount = layers;
            VertexCount = layers * perLayer + wallRows * columns;

            var vertices = new Vector3[VertexCount];
            var colors = new Color[VertexCount];
            var uvs = new Vector2[VertexCount];
            var triangles = new int[(layers * (rows - 1) + (wallRows - 1)) * segments * 6];

            var tearFrequencies = new[] { 2, 3, 5, 8, 13, 21 };
            int v = 0, t = 0;

            for (int layer = 0; layer < layers; layer++)
            {
                var random = new System.Random(seed * 7919 + layer * 104729);
                var inset = new RingNoise(random, tearFrequencies, .62f);
                var ragged = new RingNoise(random, tearFrequencies, .55f);
                var wall = new RingNoise(random, new[] { 2, 3, 4 }, .6f);
                var dye = new RingNoise(random, new[] { 1, 2, 3, 5 }, .7f);
                var streaks = new RingNoise(random, new[] { 9, 14, 19, 27 }, .85f);
                float z0 = zMin + layer * layerSpacing;
                float taper = Taper(z0);
                float layerScale = (.97f + .06f * (float)random.NextDouble()) * taper;
                float layerCurl = lipInset * radius * (.7f + .6f * (float)random.NextDouble()) * taper;
                float layerShade = (float)random.NextDouble();
                Vector2 center = Center(z0) * taper + new Vector2((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * .12f;
                float spin = twist * z0 * .05f + (float)random.NextDouble() * .5f;
                float reach = layerSpacing * layerOverlap;
                float blend = EndBlend(z0 + reach * .5f, zMin, zMax + reach);

                for (int s = 0; s <= segments; s++)
                {
                    float around = s / (float)segments * Mathf.PI * 2;
                    float angle = around + spin;
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    float bottom = Mathf.Max(0, -sin);
                    float wallRadius = radius * layerScale * (1 + .04f * wall.Sample(around));
                    float curl = layerCurl * (.6f + .4f * inset.Sample(around)) * Mathf.Lerp(1, .12f, bottom * bottom);
                    float tornReach = reach * (1 + tear * .45f * ragged.Sample(around));
                    float dyeMix = Mathf.Clamp01(.5f + .5f * dye.Sample(around) * .8f + bottom * .35f);
                    float streak = 1 - .3f * Mathf.Max(0, streaks.Sample(around));

                    for (int r = 0; r < rows; r++)
                    {
                        float k = r / (float)(rows - 1);
                        float ringRadius = Mathf.Max(.2f, wallRadius - curl * Mathf.Pow(k, 1.3f));
                        Vector2 round = new Vector2(center.x + ringRadius * cos, centerHeight + center.y + ringRadius * sin);
                        Vector2 p = blend > 0 ? Vector2.Lerp(round, DoorPoint(cos, sin, ringRadius / wallRadius), blend) : round;
                        vertices[v] = new Vector3(p.x, SquashFloor(p.y), z0 + tornReach * k);
                        uvs[v] = new Vector2(s / (float)segments, k);
                        colors[v] = new Color(dyeMix, Mathf.SmoothStep(0, 1, k) * streak, layerShade, 1);
                        v++;
                    }
                }

                int start = layer * perLayer;
                for (int s = 0; s < segments; s++)
                    for (int r = 0; r < rows - 1; r++)
                    {
                        int a = start + s * rows + r, b = a + rows, c = a + 1, d = b + 1;
                        triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                        triangles[t++] = c; triangles[t++] = b; triangles[t++] = d;
                    }
            }

            // Dark backing wall behind the layers, so no gaps show through.
            int wallStart = v;
            var wallRandom = new System.Random(seed * 31 + 5);
            var wallDye = new RingNoise(wallRandom, new[] { 1, 2, 3 }, .7f);
            for (int row = 0; row < wallRows; row++)
            {
                float z = Mathf.Min(zMax + layerSpacing * layerOverlap, zMin + row * layerSpacing);
                float taper = Taper(z);
                float blend = EndBlend(z, zMin, zMax + layerSpacing * layerOverlap);
                Vector2 center = Center(z) * taper;
                for (int s = 0; s <= segments; s++)
                {
                    float around = s / (float)segments * Mathf.PI * 2;
                    float r = radius * 1.04f * taper;
                    float cos = Mathf.Cos(around), sin = Mathf.Sin(around);
                    Vector2 round = new Vector2(center.x + r * cos, centerHeight + center.y + r * sin);
                    Vector2 p = blend > 0 ? Vector2.Lerp(round, DoorPoint(cos, sin, 1.06f), blend) : round;
                    vertices[v] = new Vector3(p.x, SquashFloor(p.y) - .03f, z);
                    uvs[v] = new Vector2(s / (float)segments, 0);
                    colors[v] = new Color(Mathf.Clamp01(.5f + .5f * wallDye.Sample(around)), .08f, .5f, 0);
                    v++;
                }
            }
            for (int row = 0; row < wallRows - 1; row++)
                for (int s = 0; s < segments; s++)
                {
                    int a = wallStart + row * columns + s, b = a + 1, c = a + columns, d = c + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                    triangles[t++] = c; triangles[t++] = b; triangles[t++] = d;
                }

            Bend(vertices);
            target.Clear();
            target.vertices = vertices;
            target.colors = colors;
            target.uv = uvs;
            target.triangles = triangles;
            target.RecalculateNormals();
            target.RecalculateBounds();
        }
    }
}

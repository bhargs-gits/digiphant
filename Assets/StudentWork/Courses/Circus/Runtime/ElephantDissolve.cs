using System.Collections.Generic;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The elephant starts coming apart in the End of the World, like the world around it: small
    /// squares of its skin turn to white paper with pencilled outlines, then vanish so the white
    /// shows through, and flakes peel off and drift away. Feet, trunk tip, tail and ear tips go first.
    /// The longer it stays, the more it dissolves (up to <see cref="amount"/>); it mends again on the
    /// way out.
    ///
    /// Only inside the End of the World (the <see cref="CircusAtmosphere"/> zone named
    /// <see cref="zoneName"/>) does the elephant wear a dissolving copy of its own material
    /// (ABA/Circus/Elephant Dissolve: URP Lit plus the squares); everywhere else it keeps its own.
    /// Squares pop in stop-motion steps, in time with <see cref="StopMotionPuppet"/> if there is one.
    ///
    /// Set up by the ABA/Circus/Make Elephant Dissolve menu, which also stores where on the body
    /// flakes can come from. Play mode only (and <see cref="Preview"/> for editor previews).
    /// </summary>
    [DefaultExecutionOrder(5100)]   // after StopMotionPuppet
    public class ElephantDissolve : MonoBehaviour
    {
        public SkinnedMeshRenderer skin;
        public Shader dissolveShader;
        public Shader flakeShader;
        [Tooltip("Found in the scene if empty.")]
        public CircusAtmosphere atmosphere;
        public string zoneName = "End of the World";

        [Header("How much")]
        [Tooltip("Share of the skin gone at most (0..1). The paper squares come on top of this.")]
        [Range(0, .6f)] public float amount = .3f;
        [Tooltip("Squares that are white paper, about to go.")]
        [Range(0, .3f)] public float paperBand = .08f;
        [Tooltip("Seconds in the End of the World to dissolve fully. On arrival it is about half that.")]
        public float soakTime = 25;
        [Tooltip("Squares across the elephant's texture. More = smaller squares.")]
        public float cells = 56;
        [Tooltip("Each stop-motion frame, squares at the edge pop in and out by this much.")]
        [Range(0, .05f)] public float boil = .012f;
        [Tooltip("UV discs that never dissolve (the eyes): x, y, radius.")]
        public Vector3[] keep = { new Vector3(.076f, .076f, .064f), new Vector3(.924f, .076f, .064f) };

        [Header("Colours")]
        public Color paperColour = new Color(.95f, .94f, .91f);
        public Color pencilColour = new Color(.22f, .22f, .24f);

        [Header("Flakes")]
        public float flakesPerSecond = 26;
        [Tooltip("Flake size, as a share of the elephant's height.")]
        public Vector2 flakeSize = new Vector2(.035f, .07f);
        public Vector2 flakeLifetime = new Vector2(2.5f, 5);

        [Header("Where flakes come from (set by the menu)")]
        public int[] emitBones = new int[0];
        public Vector3[] emitPoints = new Vector3[0], emitNormals = new Vector3[0];
        public Vector2[] emitUVs = new Vector2[0];
        public Color[] emitColours = new Color[0];

        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        static readonly int PaperBandId = Shader.PropertyToID("_PaperBand");
        static readonly int CellsId = Shader.PropertyToID("_Cells");
        static readonly int KeepAId = Shader.PropertyToID("_KeepA");
        static readonly int KeepBId = Shader.PropertyToID("_KeepB");
        static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        static readonly int PaperId = Shader.PropertyToID("_PaperColor");
        static readonly int PencilId = Shader.PropertyToID("_PencilColor");

        Material[] originals, dissolving, twinsOf;
        bool swapped;
        float soak, current, shown;
        int frame = int.MinValue;
        CircusAtmosphere.Zone zone;
        StopMotionPuppet puppet;
        ParticleSystem flakes;
        float[] order;
        readonly List<int> frontier = new List<int>();
        float frontierAt = -1, owed;

        /// <summary>
        /// At least this much of the elephant goes (0..1), whatever the zone says: <see cref="StrayDissolve"/>
        /// crumbles it away completely when it wanders off the path. Set every frame; 0 = normal.
        /// </summary>
        [System.NonSerialized] public float forced;

        /// <summary>How dissolved the elephant looks right now (0..1 of the skin gone).</summary>
        public float Shown => shown;

        void OnEnable()
        {
            if (!skin) skin = GetComponent<SkinnedMeshRenderer>();
            puppet = skin ? skin.GetComponent<StopMotionPuppet>() : null;
            soak = current = shown = 0;
            frame = int.MinValue;
        }

        void OnDisable() => Restore();

        void OnDestroy()
        {
            Restore();
            if (dissolving != null)
                foreach (var m in dissolving)
                    if (m) Discard(m);
            if (flakes) Discard(flakes.gameObject);
        }

        static void Discard(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !skin || !dissolveShader) return;
            if (!atmosphere) atmosphere = FindAnyObjectByType<CircusAtmosphere>();
            if (atmosphere && (zone == null || zone.name != zoneName))
                zone = System.Array.Find(atmosphere.zones, z => z.name == zoneName);
            float weight = Weight();

            soak = Mathf.MoveTowards(soak, weight > .5f ? 1 : 0, Time.deltaTime / Mathf.Max(1, soakTime) * (weight > .5f ? 1 : 2));
            float target = Mathf.Max(amount * weight * Mathf.Lerp(.5f, 1, soak), forced);
            // Crumbling away (or coming back together after) is quicker than the slow soak.
            bool quick = forced > 0 || current > amount + .01f;
            current = Mathf.MoveTowards(current, target, Time.deltaTime * (quick ? .5f : .12f));

            // New squares only on stop-motion frames, with a little boil at the edge.
            float fps = puppet && puppet.isActiveAndEnabled && puppet.stepPose ? puppet.framesPerSecond : 12;
            int now = Mathf.FloorToInt(Time.time * Mathf.Max(1, fps));
            if (now != frame)
            {
                frame = now;
                var random = new System.Random(now * 3301 + 7);
                shown = current <= .001f ? 0 : Mathf.Max(.001f, current + ((float)random.NextDouble() * 2 - 1) * boil * Mathf.Clamp01(current * 10));
                Show(shown);
            }
            if (shown > 0) Flake(fps);
        }

        /// <summary>0 outside the zone, 1 inside, fading in over the zone's blend distance.</summary>
        float Weight()
        {
            if (zone == null) return 0;
            Transform travel = atmosphere.travelRoot ? atmosphere.travelRoot : skin.transform;
            Vector3 local = atmosphere.transform.InverseTransformPoint(travel.position);
            var r = zone.area;
            float dx = Mathf.Max(r.xMin - local.x, 0, local.x - r.xMax);
            float dz = Mathf.Max(r.yMin - local.z, 0, local.z - r.yMax);
            float outside = Mathf.Sqrt(dx * dx + dz * dz);
            return 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(outside / Mathf.Max(.01f, zone.blend)));
        }

        /// <summary>Shows the elephant this dissolved (0 = its own material back). Also for editor previews.</summary>
        public void Preview(float dissolved)
        {
            if (!skin) skin = GetComponent<SkinnedMeshRenderer>();
            shown = dissolved;
            Show(dissolved);
        }

        void Show(float dissolved)
        {
            if (dissolved <= 0) { Restore(); return; }
            if (!swapped)
            {
                originals = skin.sharedMaterials;
                if (twinsOf == null || !System.Linq.Enumerable.SequenceEqual(twinsOf, originals))
                {
                    if (dissolving != null)
                        foreach (var m in dissolving)
                            if (m) Discard(m);
                    dissolving = Twins(originals);
                    twinsOf = originals;
                }
                skin.sharedMaterials = dissolving;
                swapped = true;
            }
            foreach (var m in dissolving)
            {
                if (!m) continue;
                m.SetFloat(DissolveId, dissolved);
                m.SetFloat(PaperBandId, paperBand);
                m.SetFloat(CellsId, cells);
                m.SetColor(PaperId, paperColour);
                m.SetColor(PencilId, pencilColour);
                m.SetVector(KeepAId, keep.Length > 0 ? (Vector4)keep[0] : Vector4.zero);
                m.SetVector(KeepBId, keep.Length > 1 ? (Vector4)keep[1] : Vector4.zero);
            }
        }

        /// <summary>Dissolving copies of the elephant's materials (same look, plus the squares).</summary>
        Material[] Twins(Material[] source)
        {
            var twins = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                if (!source[i]) continue;
                var m = new Material(dissolveShader) { name = source[i].name + " (dissolving)", hideFlags = HideFlags.DontSave };
                m.CopyPropertiesFromMaterial(source[i]);
                foreach (var keyword in source[i].shaderKeywords) m.EnableKeyword(keyword);
                m.SetFloat(CutoffId, 0);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                twins[i] = m;
            }
            return twins;
        }

        void Restore()
        {
            if (!swapped || !skin) { swapped = false; return; }
            skin.sharedMaterials = originals;
            swapped = false;
        }

        // ------------------------------------------------------------------ flakes

        void Flake(float fps)
        {
            if (emitPoints.Length == 0 || flakeShader == null) return;
            if (!flakes) flakes = MakeFlakes();
            if (order == null || order.Length != emitUVs.Length)
            {
                order = new float[emitUVs.Length];
                for (int i = 0; i < order.Length; i++) order[i] = Order(emitUVs[i]);
            }
            // Flakes come from the squares about to go, and from the edges of the holes.
            if (Mathf.Abs(shown - frontierAt) > .004f)
            {
                frontierAt = shown;
                frontier.Clear();
                for (int i = 0; i < order.Length; i++)
                    if (order[i] > shown - .05f && order[i] < shown + paperBand) frontier.Add(i);
            }
            if (frontier.Count == 0) return;

            float height = Mathf.Max(.1f, skin.bounds.size.y);
            owed += flakesPerSecond * Mathf.Clamp01(shown / Mathf.Max(.01f, amount)) * Time.deltaTime;
            var emit = new ParticleSystem.EmitParams();
            var bones = skin.bones;
            while (owed >= 1)
            {
                owed -= 1;
                int i = frontier[Random.Range(0, frontier.Count)];
                int b = emitBones[i];
                if (b < 0 || b >= bones.Length || !bones[b]) continue;
                Vector3 normal = bones[b].TransformDirection(emitNormals[i]).normalized;
                emit.position = bones[b].TransformPoint(emitPoints[i]) + normal * height * .01f;
                emit.velocity = (normal * Random.Range(.08f, .25f) + Vector3.up * Random.Range(.1f, .3f)) * height
                                + Random.insideUnitSphere * height * .05f;
                float s = Random.Range(flakeSize.x, flakeSize.y) * height;
                emit.startSize3D = new Vector3(s, s * Random.Range(.8f, 1.05f), 1);
                emit.startLifetime = Random.Range(flakeLifetime.x, flakeLifetime.y);
                bool paper = order[i] >= shown;   // paper squares flake off white, the hole edges in skin
                Color c = paper ? paperColour : emitColours[i];
                c.a = 1;
                emit.startColor = c;
                emit.rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f));
                emit.angularVelocity3D = Random.insideUnitSphere * 160;
                flakes.Emit(emit, 1);
            }
        }

        ParticleSystem MakeFlakes()
        {
            var go = new GameObject("Elephant Flakes") { hideFlags = HideFlags.DontSave };
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;   // flakes are left behind as the elephant walks
            main.maxParticles = 1500;
            main.startSpeed = 0;
            main.gravityModifier = -.01f;
            main.startSize3D = true;
            main.startRotation3D = true;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            var shape = ps.shape;
            shape.enabled = false;

            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .5f), new GradientAlphaKey(0, 1) });
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = fade;
            var shrink = ps.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.6f, .85f), new Keyframe(1, 0)));
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = .6f;
            drag.limit = 100;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = .3f;
            noise.frequency = .5f;
            noise.scrollSpeed = .3f;
            noise.damping = true;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Square();
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.sharedMaterial = new Material(flakeShader) { name = "Elephant Flake", hideFlags = HideFlags.DontSave };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static Mesh square;
        static Mesh Square()
        {
            if (square) return square;
            square = new Mesh { name = "Elephant Flake", hideFlags = HideFlags.DontSave };
            square.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) };
            square.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            square.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            square.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            return square;
        }

        // ------------------------------------------------------------------ the squares' order (as in the shader)

        /// <summary>When the square at this UV goes: 0 first, 1 last, over 1 never. Matches DissolveOrder in the shader.</summary>
        public float Order(Vector2 uv)
        {
            int cx = Mathf.FloorToInt(uv.x * cells), cy = Mathf.FloorToInt(uv.y * cells);
            var centre = new Vector2((cx + .5f) / cells, (cy + .5f) / cells);
            float edge = Mathf.Clamp01((centre - new Vector2(.5f, .5f)).magnitude / .7f);
            float clump = Hash(Mathf.FloorToInt(cx / 4f), Mathf.FloorToInt(cy / 4f), 911u);
            float own = Hash(cx, cy, 0u);
            float o = .42f * (1 - edge) + .33f * clump + .25f * own;
            foreach (var k in keep)
                if (k.z > 0 && Vector2.Distance(centre, new Vector2(k.x, k.y)) < k.z) return o + 2;
            return o;
        }

        static float Hash(int x, int y, uint salt)
        {
            unchecked
            {
                uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ salt * 83492791u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xffffffu) / 16777216f;
            }
        }
    }
}

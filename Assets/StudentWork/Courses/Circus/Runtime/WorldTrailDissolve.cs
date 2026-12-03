using System.Collections.Generic;
using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The End of the World disappearing behind the elephant: wherever it has walked past, the
    /// drawing (trees, scraps, tiles, pencil marks) breaks into squares that turn to blank,
    /// pencil-edged paper and then vanish into the white, crumbling for a few seconds after it has
    /// gone by. Nothing in front of it goes, and the pencilled path never goes beyond the furthest
    /// point the elephant has reached on it, so the way on is always there. Squares pop in stop-motion steps, in time with
    /// <see cref="StopMotionPuppet"/> if there is one, and flakes of paper drift off where it's
    /// crumbling. Trees that have gone stop being obstacles.
    ///
    /// Keeps a map over the world of when (and how strongly) each spot was passed; the
    /// ABA/Circus/Sketch shader reads it, on the <see cref="SketchWorld"/>'s renderer only. The
    /// world comes back once the elephant has been out of it for a while. Play mode only.
    /// Finds the world and the elephant itself if they aren't set (e.g. after rebuilding the circus).
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    [DefaultExecutionOrder(5200)]   // after the elephant has moved
    public class WorldTrailDissolve : MonoBehaviour
    {
        public SketchWorld world;
        public Transform travelRoot;
        public Material flakeMaterial;

        [Header("Where")]
        [Tooltip("Things start going this far behind the elephant's middle.")]
        public float behind = 1.5f;
        [Tooltip("Everything this close to where the elephant walked goes; further out, less and less, to nothing at the outer radius.")]
        public float radius = 9, outerRadius = 17;

        [Header("When")]
        [Tooltip("Seconds after the elephant has passed before a spot starts to go (at walking pace; faster when it runs, so it stays as close behind).")]
        public float delay = .3f;
        [Tooltip("Seconds it takes a spot to go completely (at walking pace).")]
        public float duration = 3;
        [Tooltip("The elephant's walking speed (read from the elephant when it starts): moving faster than this speeds the crumbling up to match.")]
        public float walkingPace = 1.8f;
        [Tooltip("Seconds out of the End of the World before it comes back whole.")]
        public float mendAfter = 8;

        [Header("Look")]
        [Tooltip("Size of the squares it breaks into.")]
        public float squareSize = .5f;
        [Tooltip("How long each square stays blank paper before it vanishes (as a share of the whole).")]
        [Range(0, .4f)] public float paperBand = .14f;
        [Tooltip("How much sooner high squares go than low ones (tree tops first).")]
        [Range(0, 1)] public float topsFirst = .25f;
        [Tooltip("Width of the pencil line round a paper square.")]
        public float pencilWidth = .035f;
        [Tooltip("Size of a spot in the map (smaller = finer edges, more work).")]
        public float mapResolution = .5f;

        [Header("Flakes")]
        public float flakesPerSecond = 45;
        public Vector2 flakeSize = new Vector2(.12f, .4f);
        public Vector2 flakeLifetime = new Vector2(3, 7);
        public Color paperColour = new Color(.97f, .97f, .96f);
        public Color wireColour = new Color(.6f, .48f, .38f);

        static readonly int TrailId = Shader.PropertyToID("_Trail");
        static readonly int MapId = Shader.PropertyToID("_TrailMap");
        static readonly int ToCourseId = Shader.PropertyToID("_TrailWorldToCourse");
        static readonly int RectId = Shader.PropertyToID("_TrailMapRect");
        static readonly int ParamsId = Shader.PropertyToID("_TrailParams");
        static readonly int LookId = Shader.PropertyToID("_TrailLook");
        const float Never = 1e9f;

        struct Pass { public Vector2 at, forward; public float time; }

        Texture2D map;
        float[] touch;           // per spot: time passed, strength
        float[] onPath;          // per spot: how far along the path it is if it's on the path, else -1
        float furthest;          // furthest along the path the elephant has been while on it
        int width, height;
        Rect area;
        bool dirty, touched, lookedAround;
        float outsideSince = -1;
        int lastStep = int.MinValue;
        float now, clock;
        Vector2 lastAt;
        bool hasLast;
        Vector2 lastPass = new Vector2(float.MaxValue, 0);
        readonly List<Pass> passes = new List<Pass>();
        StopMotionPuppet puppet;
        CircusPath path;
        Vector3[] allObstacles;
        readonly List<Vector3> standing = new List<Vector3>();
        ParticleSystem particles;
        MaterialPropertyBlock block;
        float owed;

        /// <summary>True once part of the world has started going (until it comes back).</summary>
        public bool Active => touched;

        Transform Course => world.transform.parent ? world.transform.parent : world.transform;

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            particles = GetComponent<ParticleSystem>();
            ConfigureFlakes();
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            if (world) world.GetComponent<Renderer>().SetPropertyBlock(null);
            if (path && allObstacles != null) path.obstacles = allObstacles;
            allObstacles = null;
            if (map) Destroy(map);
            map = null;
        }

        bool Ready()
        {
            if (!world) { world = FindFirstObjectByType<SketchWorld>(); lookedAround = false; }
            if (!world) return false;
            if (!travelRoot)
            {
                var found = FindFirstObjectByType<DigiPhantLocomotion>();
                if (found) travelRoot = found.travelRoot;
                lookedAround = false;
            }
            if (!travelRoot) return false;
            if (!map) MakeMap();
            if (!lookedAround)
            {
                lookedAround = true;
                if (!path) path = FindFirstObjectByType<CircusPath>();
                if (path && allObstacles == null) allObstacles = path.obstacles;
                puppet = travelRoot.GetComponentInChildren<StopMotionPuppet>();
                foreach (var locomotion in FindObjectsByType<DigiPhantLocomotion>(FindObjectsSortMode.None))
                    if (locomotion.travelRoot == travelRoot) walkingPace = locomotion.walkSpeed;
            }
            return true;
        }

        void MakeMap()
        {
            area = world.scatterArea;
            width = Mathf.Clamp(Mathf.CeilToInt(area.width / mapResolution), 2, 1024);
            height = Mathf.Clamp(Mathf.CeilToInt(area.height / mapResolution), 2, 1024);
            bool full = SystemInfo.SupportsTextureFormat(TextureFormat.RGFloat);
            map = new Texture2D(width, height, full ? TextureFormat.RGFloat : TextureFormat.RGHalf, false, true)
            {
                name = "End of the World trail", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            touch = new float[width * height * 2];
            onPath = new float[width * height];
            float cell = area.width / width, cellZ = area.height / height, near = world.pathHalfWidth + 1;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    Vector2 p = new Vector2(area.xMin + (x + .5f) * cell, area.yMin + (z + .5f) * cellZ);
                    onPath[z * width + x] = world.DistanceToPath(p) <= near ? world.Progress(p) : -1;
                }
            Clear();

            block = new MaterialPropertyBlock();
            var renderer = world.GetComponent<Renderer>();
            renderer.GetPropertyBlock(block);
            block.SetFloat(TrailId, 1);
            renderer.SetPropertyBlock(block);
        }

        void Clear()
        {
            for (int i = 0; i < touch.Length; i += 2) { touch[i] = Never; touch[i + 1] = 0; }
            passes.Clear();
            touched = false;
            dirty = true;
            lastPass = new Vector2(float.MaxValue, 0);
            furthest = 0;
            if (path && allObstacles != null) path.obstacles = allObstacles;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !Ready()) return;

            Vector3 local = Course.InverseTransformPoint(travelRoot.position);
            Vector2 at = new Vector2(local.x, local.z);
            // The crumbling clock: real time while walking (or standing), faster when running, so
            // it keeps the same distance behind. (Capped, so a jump back to the start doesn't count.)
            float dt = Time.deltaTime;
            float speed = hasLast && dt > 0 ? (at - lastAt).magnitude / dt : 0;
            lastAt = at;
            hasLast = true;
            clock += dt * Mathf.Clamp(speed / Mathf.Max(.1f, walkingPace), 1, 3);
            float fps = puppet && puppet.isActiveAndEnabled && puppet.stepPose ? puppet.framesPerSecond : 12;
            int step = Mathf.FloorToInt(Time.time * Mathf.Max(1, fps));   // stop-motion steps, in real time
            bool inside = area.Contains(at);

            if (!inside)
            {
                if (outsideSince < 0) outsideSince = Time.time;
                if (touched && Time.time - outsideSince > mendAfter) Clear();
            }
            else outsideSince = -1;

            if (step != lastStep)
            {
                lastStep = step;
                now = clock;
                if (inside)
                {
                    Vector3 f = Course.InverseTransformDirection(travelRoot.forward);
                    Vector2 forward = new Vector2(f.x, f.z);
                    if (forward.sqrMagnitude < 1e-4f) forward = Vector2.up;
                    forward.Normalize();
                    if (world.DistanceToPath(at) <= world.pathHalfWidth + 2.5f) furthest = Mathf.Max(furthest, world.Progress(at));
                    Stamp(at, forward);
                    if ((at - lastPass).sqrMagnitude > .75f * .75f)
                    {
                        lastPass = at;
                        passes.Add(new Pass { at = at, forward = forward, time = now });
                        if (passes.Count > 4000) passes.RemoveRange(0, 1000);
                    }
                }
                if (dirty) Upload();
                if (touched) DropFallenTrees();
            }

            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalMatrix(ToCourseId, Course.worldToLocalMatrix);
            Shader.SetGlobalVector(RectId, new Vector4(area.xMin, area.yMin, 1 / area.width, 1 / area.height));
            Shader.SetGlobalVector(ParamsId, touched ? new Vector4(now, delay, 1 / Mathf.Max(.05f, duration), squareSize) : Vector4.zero);
            Shader.SetGlobalVector(LookId, new Vector4(paperBand, world.floor, topsFirst, pencilWidth));

            if (inside && touched) EmitFlakes();
            else owed = 0;
        }

        ushort[] halves;
        void Upload()
        {
            if (map.format == TextureFormat.RGFloat) map.SetPixelData(touch, 0);
            else
            {
                // Half floats (if full ones can't be sampled): times lose precision after a few minutes.
                halves ??= new ushort[touch.Length];
                for (int i = 0; i < touch.Length; i++) halves[i] = Mathf.FloatToHalf(Mathf.Min(touch[i], 60000));
                map.SetPixelData(halves, 0);
            }
            map.Apply(false);
            dirty = false;
        }

        /// <summary>Marks the spots behind the elephant as passed (now), the nearer, the stronger.</summary>
        void Stamp(Vector2 at, Vector2 forward)
        {
            float cell = area.width / width, cellZ = area.height / height;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((at.x - outerRadius - area.xMin) / cell));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt((at.x + outerRadius - area.xMin) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((at.y - outerRadius - area.yMin) / cellZ));
            int z1 = Mathf.Min(height - 1, Mathf.CeilToInt((at.y + outerRadius - area.yMin) / cellZ));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(area.xMin + (x + .5f) * cell, area.yMin + (z + .5f) * cellZ);
                    Vector2 d = p - at;
                    if (Vector2.Dot(d, forward) > -behind) continue;   // only behind it
                    if (onPath[z * width + x] >= furthest - .01f) continue;   // the way on stays drawn
                    // Ragged edges, not a clean corridor.
                    float wobble = .75f + .5f * Mathf.PerlinNoise(p.x * .11f + 3.7f, p.y * .11f + 9.2f);
                    float s = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(radius * wobble, outerRadius * wobble, d.magnitude));
                    if (s <= .01f) continue;
                    int i = (z * width + x) * 2;
                    if (s <= touch[i + 1]) continue;
                    if (touch[i + 1] <= 0) touch[i] = now;
                    touch[i + 1] = s;
                    dirty = touched = true;
                }
        }

        /// <summary>How far gone (0 to 1) the ground at a course point is.</summary>
        public float Gone(Vector2 p)
        {
            if (touch == null) return 0;
            int x = Mathf.FloorToInt((p.x - area.xMin) / area.width * width), z = Mathf.FloorToInt((p.y - area.yMin) / area.height * height);
            if (x < 0 || z < 0 || x >= width || z >= height) return 0;
            int i = (z * width + x) * 2;
            return touch[i + 1] * Mathf.Clamp01((now - touch[i] - delay) / Mathf.Max(.05f, duration));
        }

        /// <summary>A tree whose trunk has vanished doesn't block the way any more.</summary>
        void DropFallenTrees()
        {
            if (!path || allObstacles == null) return;
            standing.Clear();
            foreach (var o in allObstacles)
                if (!area.Contains(new Vector2(o.x, o.y)) || Gone(new Vector2(o.x, o.y)) < .97f) standing.Add(o);
            if (standing.Count != path.obstacles.Length) path.obstacles = standing.ToArray();
        }

        void ConfigureFlakes()
        {
            var main = particles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.startSpeed = 0;
            main.gravityModifier = 0;
            main.startSize3D = true;
            main.startRotation3D = true;
            var emission = particles.emission;
            emission.rateOverTime = 0;
            var shape = particles.shape;
            shape.enabled = false;

            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
            var color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var shrink = particles.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .7f), new Keyframe(.15f, 1), new Keyframe(.7f, .8f), new Keyframe(1, 0)));
            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = .4f;
            noise.frequency = .35f;
            noise.scrollSpeed = .2f;
            noise.damping = true;

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Square();
            renderer.alignment = ParticleSystemRenderSpace.World;
            if (flakeMaterial) renderer.sharedMaterial = flakeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play();
        }

        static Mesh square;
        static Mesh Square()
        {
            if (square) return square;
            square = new Mesh { name = "Trail Flake" };
            square.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) };
            square.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            square.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            square.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            return square;
        }

        /// <summary>Flakes come off where it's crumbling: the ground behind recent steps, and the trees there.</summary>
        void EmitFlakes()
        {
            if (passes.Count == 0 || !particles) return;
            // Steps whose ground is crumbling right now.
            int first = passes.Count;
            while (first > 0 && now - passes[first - 1].time < delay + duration) first--;
            int last = passes.Count;
            while (last > first && now - passes[last - 1].time < delay) last--;
            if (last <= first) { owed = 0; return; }

            owed += flakesPerSecond * Time.deltaTime;
            var course = Course;
            var emit = new ParticleSystem.EmitParams();
            var trees = world.trees;
            while (owed >= 1)
            {
                owed -= 1;
                var pass = passes[Random.Range(first, last)];
                Vector2 right = new Vector2(pass.forward.y, -pass.forward.x);
                Vector2 p = pass.at - pass.forward * Random.Range(behind, behind + 4) + right * Random.Range(-radius, radius);
                float y = world.floor + .05f;
                Color c;
                // Sometimes from a tree standing there instead.
                int tree = Random.value < .35f ? NearestTree(trees, p, radius * .7f) : -1;
                if (tree >= 0)
                {
                    p = trees[tree].position + Random.insideUnitCircle * .3f;
                    y = world.floor + Random.Range(.5f, trees[tree].height * trees[tree].drawn);
                    c = wireColour;
                }
                else
                {
                    float drawn = world.Drawn(p);
                    c = Random.value < drawn * .8f && world.tileColors.Length > 0
                        ? world.tileColors[Random.Range(0, world.tileColors.Length)]
                        : paperColour;
                }
                if (Gone(p) <= .02f) continue;
                emit.position = course.TransformPoint(new Vector3(p.x, y, p.y));
                emit.velocity = course.TransformDirection(new Vector3(Random.Range(-.3f, .3f), Random.Range(.25f, 1.1f), Random.Range(-.3f, .3f)));
                float s = Random.Range(flakeSize.x, flakeSize.y);
                emit.startSize3D = new Vector3(s, s * Random.Range(.75f, 1.05f), 1);
                emit.startLifetime = Random.Range(flakeLifetime.x, flakeLifetime.y);
                emit.startColor = c * Random.Range(.92f, 1.04f);
                emit.rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f));
                emit.angularVelocity3D = Random.insideUnitSphere * 110;
                particles.Emit(emit, 1);
            }
        }

        static int NearestTree(SketchWorld.Tree[] trees, Vector2 p, float within)
        {
            int best = -1;
            float bestD = within * within;
            for (int i = 0; i < trees.Length; i++)
            {
                float d = (trees[i].position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }
}

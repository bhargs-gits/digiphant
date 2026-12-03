using System.Collections.Generic;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The End of the World coming apart while you watch: flakes of paper peel off the places where
    /// the drawing is breaking up (fading trees, missing tiles, the far end of the path, the scrap
    /// cloud) near the elephant, tumble, drift off into the void and shrink away. The further along
    /// the path the elephant is, the more flakes there are, and the closer the white fog comes in.
    /// Sources come from <see cref="SketchWorld"/>; flakes are emitted from code into this
    /// object's ParticleSystem, which is set up here, so only the settings live in the scene.
    /// Play mode only.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    [DefaultExecutionOrder(1300)]   // after CircusAtmosphere, whose fog it tightens
    public class SketchDissolve : MonoBehaviour
    {
        public SketchWorld world;
        public Transform travelRoot;
        public Material flakeMaterial;
        [Tooltip("Where the elephant has to be for flakes and fog to follow its progress (course x, z, width, depth).")]
        public Rect area;

        [Header("Flakes")]
        [Tooltip("Flakes come only from places within this distance of the elephant.")]
        public float radius = 42;
        [Tooltip("Flakes per second where the path starts, and where it ends.")]
        public float rateAtStart = 12, rateAtEnd = 140;
        public Vector2 size = new Vector2(.14f, .5f);
        public Vector2 lifetime = new Vector2(5, 10);
        [Tooltip("Slow rise, in units per second.")]
        public Vector2 rise = new Vector2(.15f, .9f);
        [Tooltip("Steady drift toward the void (course space).")]
        public Vector3 drift = new Vector3(-.45f, 0, .55f);
        [Tooltip("Tumbling, degrees per second.")]
        public float spin = 120;

        [Header("Fog")]
        [Tooltip("How much nearer the white fog ends at the far end of the path (0 = not at all).")]
        [Range(0, .8f)] public float fogCloseIn = .45f;

        ParticleSystem particles;
        readonly List<int> nearby = new List<int>();
        float refreshAt, owed, progress;

        void OnEnable()
        {
            particles = GetComponent<ParticleSystem>();
            if (Application.isPlaying) Configure();
        }

        void Configure()
        {
            var main = particles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4000;
            main.startSpeed = 0;
            main.gravityModifier = 0;
            main.startSize3D = true;        // flakes aren't all square
            main.startRotation3D = true;    // and tumble in 3D
            var emission = particles.emission;
            emission.rateOverTime = 0;
            var shape = particles.shape;
            shape.enabled = false;

            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(1, .55f), new GradientAlphaKey(0, 1) });
            var color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var shrink = particles.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .6f), new Keyframe(.2f, 1), new Keyframe(.7f, .8f), new Keyframe(1, 0)));
            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = .5f;
            noise.frequency = .35f;
            noise.scrollSpeed = .2f;
            noise.damping = true;

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Square();
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.sharedMaterial = flakeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play();
        }

        static Mesh square;
        static Mesh Square()
        {
            if (square) return square;
            square = new Mesh { name = "Flake" };
            square.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) };
            square.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            square.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            square.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            return square;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !world || !travelRoot) return;
            Transform course = world.transform.parent ? world.transform.parent : world.transform;
            Vector3 local = course.InverseTransformPoint(travelRoot.position);
            Vector2 p = new Vector2(local.x, local.z);
            bool inside = area.Contains(p);
            float target = inside ? world.Progress(p) : 0;
            progress = Mathf.MoveTowards(progress, target, Time.deltaTime * .2f);

            if (fogCloseIn > 0 && inside)
                RenderSettings.fogEndDistance = Mathf.Max(RenderSettings.fogStartDistance + 5,
                    RenderSettings.fogEndDistance * (1 - fogCloseIn * Mathf.SmoothStep(0, 1, progress)));

            if (!inside) { owed = 0; return; }
            if (Time.time >= refreshAt)
            {
                refreshAt = Time.time + .5f;
                nearby.Clear();
                float r2 = radius * radius;
                var points = world.dissolvePoints;
                for (int i = 0; i < points.Count; i++)
                {
                    float dx = points[i].x - local.x, dz = points[i].z - local.z;
                    if (dx * dx + dz * dz < r2) nearby.Add(i);
                }
            }
            if (nearby.Count == 0) return;

            owed += Mathf.Lerp(rateAtStart, rateAtEnd, progress) * Time.deltaTime;
            var emit = new ParticleSystem.EmitParams();
            Vector3 driftWorld = course.TransformDirection(drift);
            while (owed >= 1)
            {
                owed -= 1;
                // Of two random sources, the nearer: flakes gather round the elephant.
                int a = nearby[Random.Range(0, nearby.Count)], b = nearby[Random.Range(0, nearby.Count)];
                Vector3 pa = world.dissolvePoints[a], pb = world.dissolvePoints[b];
                int i = (pa - local).sqrMagnitude < (pb - local).sqrMagnitude ? a : b;
                Vector3 at = world.dissolvePoints[i] + new Vector3(Random.Range(-1f, 1f), Random.Range(0, .6f), Random.Range(-1f, 1f));
                emit.position = course.TransformPoint(at);
                emit.velocity = Vector3.up * Random.Range(rise.x, rise.y) + driftWorld * Random.Range(.4f, 1.6f);
                float s = Random.Range(size.x, size.y);
                emit.startSize3D = new Vector3(s, s * Random.Range(.7f, 1.1f), 1);
                emit.startLifetime = Random.Range(lifetime.x, lifetime.y);
                emit.startColor = world.dissolveColors[i] * Random.Range(.9f, 1.05f);
                emit.rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f));
                emit.angularVelocity3D = Random.insideUnitSphere * spin;
                particles.Emit(emit, 1);
            }
        }
    }
}

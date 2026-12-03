using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// In the End of the World the pencilled path is the only way through. Wander off it and the
    /// elephant starts to crumble away (<see cref="ElephantDissolve.forced"/>); stay off too long and
    /// it's gone: the screen goes white and it's put back on the path at the furthest point it had
    /// reached, where it comes back together. Stepping back onto the path in time undoes the damage.
    ///
    /// <see cref="PerformerCues"/> reads <see cref="Danger"/> and <see cref="Lost"/> to warn the team.
    /// It attaches itself when Play starts in a scene with a <see cref="CircusPath"/>, so the scene
    /// needs no rebuild. Play mode only.
    /// </summary>
    [DefaultExecutionOrder(5050)]   // after the elephant has moved, before ElephantDissolve
    public sealed class StrayDissolve : MonoBehaviour
    {
        public string regionName = "End of the World";
        [Tooltip("How far beyond the path's pencilled edges the elephant can go before it starts to crumble.")]
        public float leeway = 2.5f;
        [Tooltip("Seconds off the path before anything happens.")]
        public float grace = 1.5f;
        [Tooltip("Seconds after that until the elephant has crumbled away completely.")]
        public float crumbleTime = 7;
        [Tooltip("Seconds to fade to white, and back again once it's on the path.")]
        public float whiteOut = 1.2f;

        CircusPath path;
        SketchWorld world;
        ElephantDissolve elephant;
        DigiPhantLocomotion locomotion;
        CircusCamera director;
        Texture2D white;

        float off;          // seconds off the path (counts back down on it)
        float furthest;     // furthest along the path (0..1) it has been while on it
        enum State { Fine, Fading, Returning }
        State state;
        float stateTime;

        /// <summary>0 while on the path; rises to 1 as the elephant crumbles away off it.</summary>
        public float Danger => Mathf.Clamp01((off - grace) / Mathf.Max(.1f, crumbleTime));
        /// <summary>The elephant has crumbled away and is being put back on the path.</summary>
        public bool Lost => state != State.Fine;
        /// <summary>Whether the elephant is off the path right now.</summary>
        public bool OffPath { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void InstallInCircusScene()
        {
            if (!Application.isPlaying) return;
            foreach (var circusPath in FindObjectsByType<CircusPath>())
                if (circusPath && !circusPath.GetComponent<StrayDissolve>())
                    circusPath.gameObject.AddComponent<StrayDissolve>();
        }

        void Awake() => path = GetComponent<CircusPath>();

        void OnDisable()
        {
            if (elephant) elephant.forced = 0;
        }

        void LateUpdate()
        {
            if (!path || !path.travelRoot) return;
            if (!world) world = FindAnyObjectByType<SketchWorld>();
            if (!elephant && !lookedForElephant) elephant = FindOrAddElephantDissolve();
            if (!locomotion) locomotion = FindAnyObjectByType<DigiPhantLocomotion>();
            if (!director) director = GetComponent<CircusCamera>();
            if (!director) director = FindAnyObjectByType<CircusCamera>();
            if (!world) return;

            float dt = Time.deltaTime;
            Transform course = world.transform.parent ? world.transform.parent : world.transform;
            Vector3 local = course.InverseTransformPoint(path.travelRoot.position);
            Vector2 at = new Vector2(local.x, local.z);

            switch (state)
            {
                case State.Fading:
                    stateTime += dt;
                    SetForced(1);
                    if (stateTime >= whiteOut) PutBack(course);
                    return;
                case State.Returning:
                    stateTime += dt;
                    SetForced(0);
                    if (stateTime >= whiteOut) state = State.Fine;
                    return;
            }

            if (!InRegion(at))
            {
                off = 0;
                OffPath = false;
                if (!world.scatterArea.Contains(at)) furthest = 0;
                SetForced(0);
                return;
            }

            OffPath = world.DistanceToPath(at) > world.pathHalfWidth + leeway;
            if (OffPath) off += dt;
            else
            {
                // Back on the path: the crumbling reverses quickly.
                off = Mathf.Min(off, grace + Danger * crumbleTime);
                off = Mathf.MoveTowards(off, 0, dt * 3);
                furthest = Mathf.Max(furthest, world.Progress(at));
            }
            SetForced(Mathf.SmoothStep(0, 1, Danger));

            if (Danger >= 1)
            {
                state = State.Fading;
                stateTime = 0;
            }
        }

        bool lookedForElephant;

        /// <summary>
        /// The elephant's <see cref="ElephantDissolve"/>, if the ABA/Circus menu put one on it. If not,
        /// a bare one (nothing set but the shader, amount 0), so the elephant looks as usual until it
        /// strays and only then crumbles.
        /// </summary>
        ElephantDissolve FindOrAddElephantDissolve()
        {
            lookedForElephant = true;
            var found = FindAnyObjectByType<ElephantDissolve>();
            if (found) return found;
            var shader = Shader.Find("ABA/Circus/Elephant Dissolve");
            if (!shader || !path.travelRoot) return null;
            SkinnedMeshRenderer skin = null;
            foreach (var s in path.travelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!skin || (s.sharedMesh && skin.sharedMesh && s.sharedMesh.vertexCount > skin.sharedMesh.vertexCount))
                    skin = s;
            if (!skin) return null;
            var added = skin.gameObject.AddComponent<ElephantDissolve>();
            added.skin = skin;
            added.dissolveShader = shader;
            added.amount = 0;
            return added;
        }

        bool InRegion(Vector2 at)
        {
            string region = path.CurrentName;
            if (string.IsNullOrEmpty(region))
            {
                int index = path.Locate(at);
                region = index >= 0 ? path.regions[index].name : "";
            }
            return region == regionName;
        }

        void SetForced(float value)
        {
            if (elephant) elephant.forced = value;
        }

        /// <summary>Back on the path at the furthest point reached, facing on along it.</summary>
        void PutBack(Transform course)
        {
            Vector2 p = world.PathPoint(furthest, out Vector2 forward);
            var travel = path.travelRoot;
            Vector3 position = course.TransformPoint(new Vector3(p.x, course.InverseTransformPoint(travel.position).y, p.y));
            if (locomotion) locomotion.StopMotion();
            travel.SetPositionAndRotation(position, course.rotation * Quaternion.Euler(0, CircusPath.Heading(forward), 0));
            if (director) director.Snap();
            off = 0;
            OffPath = false;
            state = State.Returning;
            stateTime = 0;
        }

        /// <summary>0 = clear, 1 = all white.</summary>
        public float WhiteFade => state == State.Fading ? Mathf.Clamp01(stateTime / whiteOut)
                                : state == State.Returning ? 1 - Mathf.Clamp01(stateTime / whiteOut) : 0;

        void OnGUI()
        {
            float fade = WhiteFade;
            if (fade <= 0) return;
            if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
            GUI.depth = 6;   // under the performer cards, so the message stays readable
            GUI.color = new Color(.98f, .98f, .97f, Mathf.SmoothStep(0, 1, fade));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
            GUI.color = Color.white;
        }
    }
}

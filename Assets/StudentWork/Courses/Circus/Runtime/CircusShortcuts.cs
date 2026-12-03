#if UNITY_EDITOR || DEVELOPMENT_BUILD
using DigiPhant;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ABA.Circus
{
    /// <summary>
    /// Test helper (Editor and development builds): number keys jump the elephant along the circus course.
    ///   1   End of the World: at the pretty tunnel's far door, facing in
    ///   2   Garden: at the nasty tunnel's far door, facing in
    /// The elephant arrives as if it had just walked out of that tunnel. Any tightrope wobble or
    /// fall and the garden's overhead camera are cancelled. Top-row and keypad numbers both work.
    /// It attaches itself to the course when Play starts in a scene with a <see cref="CircusPath"/>,
    /// so the scene needs no rebuild. R (KeyboardDrive) still returns to the start.
    /// </summary>
    public class CircusShortcuts : MonoBehaviour
    {
        struct Stop
        {
            public string label, route;   // route = the CircusPath region whose far end is the spot
            public Key key, keypad;
        }

        static readonly Stop[] Stops =
        {
            new Stop { label = "End of the World", route = "Pretty tunnel", key = Key.Digit1, keypad = Key.Numpad1 },
            new Stop { label = "Garden", route = "Nasty tunnel", key = Key.Digit2, keypad = Key.Numpad2 },
        };

        CircusPath path;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        static void Attach()
        {
            var found = FindAnyObjectByType<CircusPath>();
            if (found && !found.GetComponent<CircusShortcuts>()) found.gameObject.AddComponent<CircusShortcuts>();
        }

        void Awake()
        {
            path = GetComponent<CircusPath>();
            Debug.Log("Circus shortcuts: 1 = End of the World, 2 = Garden.");
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !path) return;
            foreach (var stop in Stops)
                if (keyboard[stop.key].wasPressedThisFrame || keyboard[stop.keypad].wasPressedThisFrame)
                    JumpTo(stop);
        }

        /// <summary>Jump to a stop by name ("End of the World" or "Garden"), as if its number key was pressed.</summary>
        public void JumpTo(string label)
        {
            int i = System.Array.FindIndex(Stops, s => s.label == label);
            if (i >= 0) JumpTo(Stops[i]);
        }

        void JumpTo(Stop stop)
        {
            var travel = path.travelRoot;
            var route = System.Array.Find(path.regions, r => r.name == stop.route);
            if (!travel || route == null || route.kind != CircusPath.Kind.Route || route.points.Length < 2)
            {
                Debug.LogWarning($"Circus shortcuts: can't find the \"{stop.route}\" route for {stop.label}. Rebuild the circus scene?");
                return;
            }

            // The route ends a few steps into the area; the point before that is the tunnel's door.
            Vector2 door = route.points[^2], inside = route.points[^1];
            Transform course = path.transform;
            // The course origin sits at the elephant's start, so course height 0 is its floor.
            Vector3 position = course.TransformPoint(new Vector3(door.x, 0, door.y));
            float heading = CircusPath.Heading(inside - door);

            var tightrope = FindAnyObjectByType<Tightrope>();
            if (tightrope) tightrope.Cancel();
            var reveal = GetComponent<GardenReveal>();
            if (reveal) reveal.Cancel();
            var locomotion = FindAnyObjectByType<DigiPhantLocomotion>();
            if (locomotion) locomotion.StopMotion();

            travel.SetPositionAndRotation(position, course.rotation * Quaternion.Euler(0, heading, 0));
            var director = GetComponent<CircusCamera>();
            if (director) director.Snap();
            Debug.Log("Circus shortcuts: jumped to " + stop.label + ".");
        }
    }
}
#endif

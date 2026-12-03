using System.Collections.Generic;
using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Who does what on the circus course:
    ///   P1 steering: leaning steers (and balances on the tightrope).
    ///   P2 walking:  P2 moves all four legs with their arms.
    ///   P3 speed:    the left hand drives walking forward. P3 also has the trunk (right hand), which
    ///                tears down the spider webs, because that hand is otherwise free.
    ///
    /// In the tunnels (pretty, nasty and the connector) P3 is the trunk person only: the walker's
    /// arms drive the elephant forward too (both hand heights, averaged: hands up in turn walks, both
    /// up runs), so a walking person, a steering person and a trunk person get through together.
    /// Out of the tunnels, P3 drives forward again.
    ///
    /// Legs are moved with the arms, never by stomping: each leg follows a hand height (left hand:
    /// left legs, right hand: right legs) in both movement modes, instead of foot lifts. That is why
    /// the trunk can't stay with the walker: every right-hand step would curl it and tear webs.
    /// Head, ears and tail keep the scene's saved people. <see cref="PerformerCues"/> shows matching
    /// instructions.
    ///
    /// Done at runtime on the DigiPhant controls and locomotion sources (the scene keeps its saved
    /// mapping, which comes back when this component goes away), and kept up if the group-size
    /// buttons reset the roles. With fewer than three people the roles fold onto the people there
    /// are. It attaches itself when Play starts in a scene with a <see cref="CircusPath"/>, so the
    /// scene needs no rebuild. Play mode only.
    /// </summary>
    [DefaultExecutionOrder(-200)]   // before DigiPhant reads the controls this frame
    public sealed class CircusRoles : MonoBehaviour
    {
        static readonly string[] Legs = { "Front left leg", "Front right leg", "Rear left leg", "Rear right leg" };
        const string Trunk = "Trunk curl";

        [Tooltip("Who leans to steer (and balance on the tightrope).")]
        [Range(1, 4)] public int steering = 1;
        [Tooltip("Who drives walking forward with the left hand (outside the tunnels; in them the walker does).")]
        [Range(1, 4)] public int speed = 3;
        [Tooltip("Who moves all four legs with their arms.")]
        [Range(1, 4)] public int walking = 2;
        [Tooltip("Who curls the trunk (right hand) to tear down the spider webs. Not the walker: their right hand moves the right legs.")]
        [Range(1, 4)] public int trunk = 3;
        [Tooltip("Move the legs with hand heights instead of foot lifts.")]
        public bool armsMoveLegs = true;
        [Tooltip("In the tunnels, the walker's arms drive forward and the speed person only has the trunk.")]
        public bool walkerDrivesInTunnels = true;

        static readonly string[] Tunnels = { "Pretty tunnel", "Nasty tunnel", "Nasty connector" };
        /// <summary>Whether a course region is one of the tunnels, where the roles are walking, steering and trunk.</summary>
        public static bool IsTunnel(string region) => System.Array.IndexOf(Tunnels, region) >= 0;

        /// <summary>The elephant's region on the course ("" between regions).</summary>
        public static string RegionOf(CircusPath path)
        {
            if (!path || !path.travelRoot) return "";
            string region = path.CurrentName;
            if (!string.IsNullOrEmpty(region)) return region;
            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            int index = path.Locate(new Vector2(local.x, local.z));
            return index >= 0 ? path.regions[index].name : "";
        }

        /// <summary>True while the elephant is in a tunnel and the walker drives forward.</summary>
        public bool WalkerDriving { get; private set; }

        DigiPhantController controller;
        DigiPhantLocomotion locomotion;
        CircusPath path;
        // The scene's own forward sources, swapped out in the tunnels and put back after.
        MovementSource[] sceneForward;
        SignalCombination sceneCombination;
        MovementSource[] tunnelForward;
        // What the scene had, so it can be put back when this component goes away.
        readonly Dictionary<object, int> savedDrivers = new Dictionary<object, int>();
        readonly Dictionary<BoneControl, (int performer, Movement movement)> savedControls = new Dictionary<BoneControl, (int, Movement)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void InstallInCircusScene()
        {
            if (!Application.isPlaying) return;
            foreach (var circusPath in FindObjectsByType<CircusPath>())
                if (circusPath && !circusPath.GetComponent<CircusRoles>())
                    circusPath.gameObject.AddComponent<CircusRoles>();
        }

        void Awake()
        {
            controller = FindAnyObjectByType<DigiPhantController>();
            locomotion = controller ? controller.GetComponent<DigiPhantLocomotion>() : FindAnyObjectByType<DigiPhantLocomotion>();
            path = GetComponent<CircusPath>();
        }

        void OnDisable()
        {
            RestoreForward();
            RestoreDrivers();
            RestoreControls();
        }

        // Every frame, so the roles survive the group-size buttons resetting them.
        void Update()
        {
            if (!controller) return;
            ApplyControls();
            ApplyDrivers();
        }

        int Person(int wanted) => Mathf.Clamp(wanted, 1, Mathf.Max(1, controller.performerCount));

        void ApplyControls()
        {
            if (controller.controls == null) return;
            foreach (var control in controller.controls)
            {
                if (control == null) continue;
                bool leg = System.Array.IndexOf(Legs, control.label) >= 0;
                if (!leg && control.label != Trunk) continue;
                if (!savedControls.ContainsKey(control)) savedControls[control] = (control.performer, control.movement);
                if (leg)
                {
                    control.performer = Person(walking);
                    if (armsMoveLegs)
                        control.movement = control.label.Contains("left") ? Movement.LeftHandHeight : Movement.RightHandHeight;
                }
                else control.performer = Person(trunk);
            }
        }

        void ApplyDrivers()
        {
            if (!locomotion) return;
            bool tunnel = walkerDrivesInTunnels && locomotion.forward != null && IsTunnel(RegionOf(path));
            if (tunnel) UseTunnelForward();
            else RestoreForward();
            if (!WalkerDriving && locomotion.forward?.sources != null)
                foreach (var source in locomotion.forward.sources)
                    if (source != null) Set(source, ref source.performer, Person(speed));
            if (locomotion.steering?.sources != null)
                foreach (var source in locomotion.steering.sources)
                    if (source != null) Set(source, ref source.performer, Person(steering));
        }

        // In a tunnel: forward follows the walker's two hand heights, averaged, so raising the hands in
        // turn (which also moves the legs) walks the elephant on, and both hands up runs.
        void UseTunnelForward()
        {
            var forward = locomotion.forward;
            if (tunnelForward == null)
                tunnelForward = new[]
                {
                    new MovementSource { movement = Movement.LeftHandHeight },
                    new MovementSource { movement = Movement.RightHandHeight },
                };
            if (forward.sources != tunnelForward)
            {
                sceneForward = forward.sources;
                sceneCombination = forward.combination;
                forward.sources = tunnelForward;
            }
            forward.combination = SignalCombination.Average;
            foreach (var source in tunnelForward) source.performer = Person(walking);
            WalkerDriving = true;
        }

        void RestoreForward()
        {
            if (!WalkerDriving) return;
            WalkerDriving = false;
            var forward = locomotion ? locomotion.forward : null;
            if (forward == null || forward.sources != tunnelForward) return;   // replaced since; leave it
            forward.sources = sceneForward ?? System.Array.Empty<MovementSource>();
            forward.combination = sceneCombination;
        }

        // Remember each assignment the first time it's changed, so it can be put back.
        void Set(object owner, ref int performer, int value)
        {
            if (!savedDrivers.ContainsKey(owner)) savedDrivers[owner] = performer;
            performer = value;
        }

        void RestoreDrivers()
        {
            int count = controller ? Mathf.Max(1, controller.performerCount) : 4;
            if (locomotion)
                foreach (var group in new[] { locomotion.forward, locomotion.steering })
                    if (group?.sources != null)
                        foreach (var source in group.sources)
                            if (source != null && savedDrivers.TryGetValue(source, out int p)) source.performer = Mathf.Clamp(p, 1, count);
            savedDrivers.Clear();
        }

        void RestoreControls()
        {
            int count = controller ? Mathf.Max(1, controller.performerCount) : 4;
            foreach (var pair in savedControls)
                if (pair.Key != null)
                {
                    pair.Key.performer = Mathf.Clamp(pair.Value.performer, 1, count);
                    pair.Key.movement = pair.Value.movement;
                }
            savedControls.Clear();
        }
    }
}

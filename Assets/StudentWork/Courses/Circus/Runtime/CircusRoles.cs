using System.Collections.Generic;
using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Who does what on the circus course. The same three roles hold all the way through:
    ///   P1 steering: leaning steers (and balances on the tightrope).
    ///   P2 walking:  P2 moves all four legs with their arms.
    ///   P3 speed:    the left hand drives walking forward. P3 also has the trunk (right hand), which
    ///                tears down the spider webs, because that hand is otherwise free.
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
        [Tooltip("Who drives walking forward with the left hand.")]
        [Range(1, 4)] public int speed = 3;
        [Tooltip("Who moves all four legs with their arms.")]
        [Range(1, 4)] public int walking = 2;
        [Tooltip("Who curls the trunk (right hand) to tear down the spider webs. Not the walker: their right hand moves the right legs.")]
        [Range(1, 4)] public int trunk = 3;
        [Tooltip("Move the legs with hand heights instead of foot lifts.")]
        public bool armsMoveLegs = true;

        DigiPhantController controller;
        DigiPhantLocomotion locomotion;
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
        }

        void OnDisable()
        {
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
            if (locomotion.forward?.sources != null)
                foreach (var source in locomotion.forward.sources)
                    if (source != null) Set(source, ref source.performer, Person(speed));
            if (locomotion.steering?.sources != null)
                foreach (var source in locomotion.steering.sources)
                    if (source != null) Set(source, ref source.performer, Person(steering));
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

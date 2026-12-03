using System.Collections.Generic;
using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Who does what on the circus course. The same three roles hold all the way through:
    ///   P1 steering: tilting the head steers (and balances on the tightrope). The head tilt comes
    ///                from ABATracking/bridge_head_tilt.py, in the bridge's Lean channel.
    ///   P2 walking:  a hand up (either hand; the higher one counts) walks the elephant forward. The
    ///                higher the hand, the faster it walks, up to walking pace.
    ///   P3 speed:    a hand up (either hand) adds speed on top, up to a run, but only while P2 is
    ///                walking. P3 also has the trunk (right hand), which tears down the spider webs.
    /// With one person, that person's highest hand sets the whole range, from a slow walk to a run.
    ///
    /// With hand-up walking (<see cref="handUpWalking"/>) the legs follow the walk animation, not the
    /// hands, so a raised hand doesn't hold that side's legs up. Turned off, the scene's own mapping
    /// comes back: P3's left hand drives forward, and the legs follow P2's hand heights
    /// (<see cref="armsMoveLegs"/>), which is why the trunk can't be the walker's.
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
        [Tooltip("Steer like a mirror: tilt your head to your right and the elephant goes right. " +
                 "The tracker measures the tilt in the unmirrored camera picture, which is the other way round.")]
        public bool mirrorSteering = true;
        [Tooltip("P2 walks the elephant with a hand up and P3 adds speed with a hand up (either hand, by height). " +
                 "The legs then follow the walk animation. Off: the scene's own mapping (P3's left hand drives forward).")]
        public bool handUpWalking = true;
        [Tooltip("Keep using a person's last movement for this long after the camera loses them, so a " +
                 "brief dropout (three people in one webcam picture) doesn't stop the elephant. The scene's own value is 0.5.")]
        [Min(.1f)] public float holdLostSeconds = 1;
        float savedTimeout = -1;
        MovementSource[] savedForward;
        SignalCombination savedCombination;
        int savedWalkSources;
        float savedWalkShare;
        readonly Dictionary<BoneControl, float> savedLegWeights = new Dictionary<BoneControl, float>();

        DigiPhantController controller;
        DigiPhantLocomotion locomotion;
        // What the scene had, so it can be put back when this component goes away.
        readonly Dictionary<object, int> savedDrivers = new Dictionary<object, int>();
        readonly Dictionary<object, float> savedWeights = new Dictionary<object, float>();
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
            if (controller && savedTimeout >= 0) controller.trackingTimeout = savedTimeout;
            savedTimeout = -1;
            RestoreDrivers();
            RestoreControls();
        }

        // Every frame, so the roles survive the group-size buttons resetting them.
        void Update()
        {
            if (!controller) return;
            if (savedTimeout < 0) savedTimeout = controller.trackingTimeout;
            controller.trackingTimeout = Mathf.Max(savedTimeout, holdLostSeconds);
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
                    // Hand-up walking: while the elephant is animated, the walk cycle alone moves the legs.
                    if (!savedLegWeights.ContainsKey(control)) savedLegWeights[control] = control.locomotionWeight;
                    control.locomotionWeight = handUpWalking ? 0 : savedLegWeights[control];
                }
                else control.performer = Person(trunk);
            }
        }

        void ApplyDrivers()
        {
            if (!locomotion) return;
            var forward = locomotion.forward;
            if (forward != null)
            {
                if (savedForward == null)
                {
                    savedForward = forward.sources;
                    savedCombination = forward.combination;
                    savedWalkSources = forward.walkSources;
                    savedWalkShare = forward.walkShare;
                }
                if (handUpWalking)
                {
                    // Walker's two hands first, then the speed person's two hands.
                    if (forward.sources == savedForward || forward.sources == null || forward.sources.Length != 4)
                        forward.sources = new[]
                        {
                            new MovementSource { movement = Movement.LeftHandHeight, weight = 1 },
                            new MovementSource { movement = Movement.RightHandHeight, weight = 1 },
                            new MovementSource { movement = Movement.LeftHandHeight, weight = 1 },
                            new MovementSource { movement = Movement.RightHandHeight, weight = 1 },
                        };
                    forward.sources[0].performer = forward.sources[1].performer = Person(walking);
                    forward.sources[2].performer = forward.sources[3].performer = Person(speed);
                    forward.combination = SignalCombination.WalkThenSpeed;
                    forward.walkSources = 2;
                    // The walker alone stops just short of a run; the speed person takes it the rest of the way.
                    forward.walkShare = locomotion.runThreshold;
                }
                else
                {
                    forward.sources = savedForward;
                    forward.combination = savedCombination;
                    forward.walkSources = savedWalkSources;
                    forward.walkShare = savedWalkShare;
                    if (forward.sources != null)
                        foreach (var source in forward.sources)
                            if (source != null) Set(source, ref source.performer, Person(speed));
                }
            }
            if (locomotion.steering?.sources != null)
                foreach (var source in locomotion.steering.sources)
                    if (source != null)
                    {
                        Set(source, ref source.performer, Person(steering));
                        if (!savedWeights.ContainsKey(source)) savedWeights[source] = source.weight;
                        source.weight = savedWeights[source] * (mirrorSteering ? -1 : 1);
                    }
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
                        {
                            if (source != null && savedDrivers.TryGetValue(source, out int p)) source.performer = Mathf.Clamp(p, 1, count);
                            if (source != null && savedWeights.TryGetValue(source, out float w)) source.weight = w;
                        }
            savedDrivers.Clear();
            savedWeights.Clear();
            if (locomotion && locomotion.forward != null && savedForward != null)
            {
                locomotion.forward.sources = savedForward;
                locomotion.forward.combination = savedCombination;
                locomotion.forward.walkSources = savedWalkSources;
                locomotion.forward.walkShare = savedWalkShare;
            }
            savedForward = null;
        }

        void RestoreControls()
        {
            foreach (var pair in savedLegWeights)
                if (pair.Key != null) pair.Key.locomotionWeight = pair.Value;
            savedLegWeights.Clear();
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

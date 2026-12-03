using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The elephant puts on a yellow rain slicker in the garden. The coat is a skinned shell made
    /// from the elephant's own mesh (see ABA/Circus/Give Elephant a Raincoat), on the same
    /// skeleton, so it moves, bends and holds poses exactly like the elephant.
    ///
    /// Outside the garden the coat is hidden. Stepping into the garden it appears loose and
    /// puffed up, then settles onto the elephant in a few choppy stop-motion frames. Leaving the
    /// garden takes it off again.
    ///
    /// Lives on the coat object. Play mode only; use the context menu to look at it in the editor.
    /// </summary>
    [DefaultExecutionOrder(5200)]   // after StopMotionPuppet
    public class ElephantRaincoat : MonoBehaviour
    {
        public SkinnedMeshRenderer coat;
        [Tooltip("Coat toggles and anything else that comes and goes with the coat.")]
        public Renderer[] extras = new Renderer[0];
        public Transform travelRoot;
        [Tooltip("Found in the scene if empty. Its Garden rectangle decides where the coat is worn.")]
        public GardenReveal garden;
        [Tooltip("How far inside the garden's edge the elephant has to be before the coat goes on.")]
        public float inset = 1;
        [Tooltip("Always wear the coat (for testing).")]
        public bool alwaysOn;

        [Header("Putting it on")]
        [Tooltip("Stop-motion frames per second while the coat settles.")]
        [Range(4, 30)] public float framesPerSecond = 12;
        [Tooltip("Frames from loose and puffed up to fitted.")]
        [Range(1, 20)] public int settleFrames = 7;

        bool wearing;
        float settleStart;
        int looseShape = -1;

        void OnEnable()
        {
            if (!coat) coat = GetComponent<SkinnedMeshRenderer>();
            if (coat && coat.sharedMesh) looseShape = coat.sharedMesh.GetBlendShapeIndex("Loose");
            if (Application.isPlaying) Show(false);
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !coat || !travelRoot) return;
            if (!garden) garden = FindAnyObjectByType<GardenReveal>();
            bool inside = alwaysOn || InGarden();
            if (inside != wearing)
            {
                wearing = inside;
                settleStart = Time.time;
                Debug.Log(inside ? "Raincoat on (in the garden)." : "Raincoat off (left the garden).");
                Show(inside);
            }
            if (wearing) Settle(Time.time - settleStart);
        }

        bool InGarden()
        {
            if (!garden) return false;
            Vector3 local = garden.transform.InverseTransformPoint(travelRoot.position);
            Rect r = garden.garden;
            return local.x > r.xMin + inset && local.x < r.xMax - inset && local.z > r.yMin + inset && local.z < r.yMax - inset;
        }

        /// <summary>Loose to fitted in stepped frames: it drops, puffs once more, and settles.</summary>
        void Settle(float seconds)
        {
            if (looseShape < 0) return;
            int frame = Mathf.FloorToInt(seconds * framesPerSecond);
            float t = Mathf.Clamp01(frame / (float)Mathf.Max(1, settleFrames));
            float loose = (1 - t) * Mathf.Abs(Mathf.Cos(t * Mathf.PI * 1.5f));
            coat.SetBlendShapeWeight(looseShape, loose * 100);
        }

        void Show(bool on)
        {
            if (coat) coat.enabled = on;
            foreach (var r in extras)
                if (r) r.enabled = on;
            if (on && looseShape >= 0) coat.SetBlendShapeWeight(looseShape, 100);
        }

        [ContextMenu("Show coat (editor preview)")]
        void PreviewOn() { Show(true); if (looseShape >= 0) coat.SetBlendShapeWeight(looseShape, 0); }

        [ContextMenu("Hide coat")]
        void PreviewOff() => Show(false);
    }
}

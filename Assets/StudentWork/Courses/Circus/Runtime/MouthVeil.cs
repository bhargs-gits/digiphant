using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// A white disc over a tunnel mouth (ABA/Circus/Mouth Veil), so from inside the tunnel its end is
    /// plain white light and the world beyond stays hidden. It opens from the middle as the elephant
    /// gets close, and is gone before the elephant (and the chase camera behind it) reach it.
    /// The quad's front faces into the tunnel; transform.forward points out of the tunnel.
    /// </summary>
    [ExecuteAlways]
    public class MouthVeil : MonoBehaviour
    {
        static readonly int RevealId = Shader.PropertyToID("_Reveal");

        public Transform travelRoot;
        [Tooltip("Distance (elephant's centre to the mouth) where it starts to open.")]
        public float openFrom = 10;
        [Tooltip("Distance where it's fully open.")]
        public float openAt = 3.5f;

        MeshRenderer meshRenderer;
        MaterialPropertyBlock block;

        /// <summary>0 = solid white, 1 = gone.</summary>
        public float Reveal { get; private set; }

        void OnEnable() => Apply();
        void LateUpdate() => Apply();

        public void Apply()
        {
            if (!meshRenderer) meshRenderer = GetComponent<MeshRenderer>();
            if (!meshRenderer) return;
            // Past the mouth (in the world beyond) it stays open; nothing tracked: closed.
            float distance = travelRoot ? Vector3.Dot(transform.position - travelRoot.position, transform.forward) : float.MaxValue;
            Reveal = distance <= 0 ? 1 : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(openAt, openFrom, distance));
            block ??= new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(block);
            block.SetFloat(RevealId, Reveal);
            meshRenderer.SetPropertyBlock(block);
            meshRenderer.enabled = Reveal < .999f;
        }
    }
}

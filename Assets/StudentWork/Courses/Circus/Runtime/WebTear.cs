using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Tears a web drawn with ABA/Circus/Web: animates its _Tear from 0 to 1, so the threads snap back
    /// to the walls and hang there. Also passes the tunnel's cold end glow to the shader.
    /// </summary>
    [ExecuteAlways]
    public sealed class WebTear : MonoBehaviour
    {
        static readonly int TearId = Shader.PropertyToID("_Tear"), GlowId = Shader.PropertyToID("_GlowPos");

        public float duration = .8f;
        public Vector4 glow;   // world xyz, radius w

        // Serialized so a web torn before a recompile in Play stays torn (CircusWebBarriers reads it back).
        [SerializeField, HideInInspector] float tear, speed;
        MaterialPropertyBlock block;

        public bool Torn => speed > 0 || tear >= 1;
        /// <summary>0 whole, 1 fully torn back to the walls.</summary>
        public float Progress => tear;

        public void Tear() { if (speed <= 0 && tear < 1) speed = 1 / Mathf.Max(.05f, duration); }

        public void SetTear(float value)
        {
            tear = Mathf.Clamp01(value);
            speed = 0;
            Apply();
        }

        void OnEnable() => Apply();

        // Previews (edit mode, nothing updates): jump to the end of a tear that has started.
        void PreviewFinishTear() { if (speed > 0) SetTear(1); }

        void Update()
        {
            if (speed <= 0) return;
            tear = Mathf.Min(1, tear + speed * Time.deltaTime);
            if (tear >= 1) speed = 0;
            Apply();
        }

        public void Apply()
        {
            var r = GetComponent<Renderer>();
            if (!r) return;
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetFloat(TearId, tear);
            block.SetVector(GlowId, glow);
            r.SetPropertyBlock(block);
        }
    }
}

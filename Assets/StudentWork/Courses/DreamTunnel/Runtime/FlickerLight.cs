using UnityEngine;

namespace ABA.Tunnel
{
    /// <summary>Soft, slow flicker for firelight and old lamps (Play mode only).</summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [Range(0, 1)] public float amount = .25f;
        [Min(0)] public float speed = 2.5f;
        Light target;
        float baseIntensity, seed;

        void OnEnable()
        {
            target = GetComponent<Light>();
            baseIntensity = target.intensity;
            seed = Random.value * 100;
        }

        void Update()
        {
            float n = Mathf.PerlinNoise(seed, Time.time * speed) * .7f + Mathf.PerlinNoise(seed + 7, Time.time * speed * 3.1f) * .3f;
            target.intensity = baseIntensity * (1 - amount + amount * 2 * n);
        }

        void OnDisable() { if (target) target.intensity = baseIntensity; }
    }
}

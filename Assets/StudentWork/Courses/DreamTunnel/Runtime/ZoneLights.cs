using System;
using UnityEngine;

namespace ABA.Tunnel
{
    /// <summary>
    /// Fades lights in and out by how far along the course (local Z) the elephant is, e.g. the pink
    /// tunnel rim light only inside the tunnel. Runs in Play mode; Apply() can be called in the editor.
    /// </summary>
    [DefaultExecutionOrder(1050)]
    public class ZoneLights : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            public Light light;
            public float zMin, zMax;
            [Min(0)] public float fade = 2;
            [Min(0)] public float intensity = 1;
        }

        public Transform travelRoot;
        public Entry[] entries = Array.Empty<Entry>();

        void LateUpdate() { if (Application.isPlaying) Apply(); }

        public void Apply()
        {
            if (!travelRoot) return;
            float z = transform.InverseTransformPoint(travelRoot.position).z;
            foreach (var e in entries)
            {
                if (!e.light) continue;
                float f = Mathf.Max(.0001f, e.fade);
                float weight = Mathf.Clamp01((z - e.zMin) / f + 1) * Mathf.Clamp01((e.zMax - z) / f + 1);
                e.light.intensity = e.intensity * weight;
                e.light.enabled = weight > 0;
            }
        }
    }
}

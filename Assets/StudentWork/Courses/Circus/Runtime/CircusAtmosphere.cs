using System;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Changes the fog, ambient light and camera background as the elephant moves between parts of
    /// the course: the dark tent by default, the white End of the World, and so on. Each zone is a
    /// rectangle in course space; its look fades in over <see cref="Zone.blend"/> units as the
    /// elephant approaches it.
    /// In Play mode it runs every frame and puts the default look back when it's disabled. In edit
    /// mode it does nothing unless <see cref="Apply"/> is called (the builder's previews do).
    /// </summary>
    [DefaultExecutionOrder(1200)]
    public class CircusAtmosphere : MonoBehaviour
    {
        [Serializable]
        public class Look
        {
            public Color fog = Color.black;
            public float fogStart = 45, fogEnd = 140;
            public Color ambientSky = Color.grey, ambientEquator = Color.grey, ambientGround = Color.black;
            public Color background = Color.black;

            public static Look Lerp(Look a, Look b, float t) => new Look
            {
                fog = Color.Lerp(a.fog, b.fog, t),
                fogStart = Mathf.Lerp(a.fogStart, b.fogStart, t),
                fogEnd = Mathf.Lerp(a.fogEnd, b.fogEnd, t),
                ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
                ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
                background = Color.Lerp(a.background, b.background, t),
            };
        }

        [Serializable]
        public class Zone
        {
            public string name;
            [Tooltip("Course XZ: x, z, width, depth.")]
            public Rect area;
            [Tooltip("Distance outside the area over which its look fades in.")]
            public float blend = 6;
            public Look look = new Look();
        }

        public Transform travelRoot;
        public Camera targetCamera;
        public Look defaultLook = new Look();
        public Zone[] zones = Array.Empty<Zone>();

        void LateUpdate()
        {
            if (Application.isPlaying) Apply();
        }

        void OnDisable()
        {
            if (Application.isPlaying) Set(defaultLook);
        }

        /// <summary>Set the look for the elephant's current position.</summary>
        public void Apply()
        {
            if (!travelRoot) return;
            Vector3 local = transform.InverseTransformPoint(travelRoot.position);
            Vector2 p = new Vector2(local.x, local.z);
            Look look = defaultLook;
            float best = 0;
            foreach (var zone in zones)
            {
                float outside = Outside(zone.area, p);
                float w = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(outside / Mathf.Max(.01f, zone.blend)));
                if (w > best) { best = w; look = Look.Lerp(defaultLook, zone.look, w); }
            }
            Set(look);
        }

        /// <summary>Put the default look back.</summary>
        public void Restore() => Set(defaultLook);

        void Set(Look look)
        {
            RenderSettings.fogColor = look.fog;
            RenderSettings.fogStartDistance = look.fogStart;
            RenderSettings.fogEndDistance = look.fogEnd;
            RenderSettings.ambientSkyColor = look.ambientSky;
            RenderSettings.ambientEquatorColor = look.ambientEquator;
            RenderSettings.ambientGroundColor = look.ambientGround;
            if (targetCamera) targetCamera.backgroundColor = look.background;
        }

        /// <summary>How far the point is outside the rectangle (0 inside).</summary>
        static float Outside(Rect r, Vector2 p)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0, p.x - r.xMax);
            float dy = Mathf.Max(r.yMin - p.y, 0, p.y - r.yMax);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}

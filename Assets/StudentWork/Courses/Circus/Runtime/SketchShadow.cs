using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// A pencil-hatched shadow that follows the elephant on the white ground of the End of the
    /// World, so it doesn't look like it's floating. Shown only while the elephant is inside
    /// <see cref="area"/> (course XZ). Use with the ABA/Circus/Sketch shader with hatching on.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1200)]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SketchShadow : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Course XZ (x, z, width, depth) where the shadow is shown.")]
        public Rect area;
        public float floor;
        [Tooltip("Half-size across and along the elephant.")]
        public Vector2 halfSize = new Vector2(1.6f, 2.6f);

        Mesh mesh;
        MeshRenderer view;

        void OnEnable()
        {
            BuildMesh();
            Follow();
        }

        void OnDisable()
        {
            if (mesh) DestroyImmediate(mesh);
            mesh = null;
        }

        void LateUpdate() => Follow();

        public void Follow()
        {
            if (!view) view = GetComponent<MeshRenderer>();
            Transform course = transform.parent;
            if (!target || !course) { view.enabled = false; return; }
            Vector3 local = course.InverseTransformPoint(target.position);
            bool inside = area.Contains(new Vector2(local.x, local.z));
            view.enabled = inside;
            if (!inside) return;
            transform.localPosition = new Vector3(local.x, floor + .03f, local.z);
            float yaw = Mathf.DeltaAngle(course.eulerAngles.y, target.eulerAngles.y);
            transform.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        void BuildMesh()
        {
            if (!mesh) mesh = new Mesh { name = "Sketch Shadow", hideFlags = HideFlags.DontSave };
            const int segments = 28;
            float[] rings = { 0, .55f, 1 };
            float[] alpha = { .9f, .6f, 0 };
            var vertices = new Vector3[segments * rings.Length];
            var colors = new Color[vertices.Length];
            var normals = new Vector3[vertices.Length];
            for (int r = 0; r < rings.Length; r++)
                for (int s = 0; s < segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2;
                    int i = r * segments + s;
                    vertices[i] = new Vector3(Mathf.Cos(a) * halfSize.x, 0, Mathf.Sin(a) * halfSize.y) * rings[r];
                    colors[i] = new Color(1, 1, 1, alpha[r]);
                    normals[i] = Vector3.up;
                }
            var triangles = new int[(rings.Length - 1) * segments * 6];
            int t = 0;
            for (int r = 0; r < rings.Length - 1; r++)
                for (int s = 0; s < segments; s++)
                {
                    int a = r * segments + s, b = r * segments + (s + 1) % segments;
                    int c = a + segments, d = b + segments;
                    // Facing up: clockwise seen from above.
                    triangles[t++] = a; triangles[t++] = d; triangles[t++] = c;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = d;
                }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.uv = new Vector2[vertices.Length];
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
    }
}

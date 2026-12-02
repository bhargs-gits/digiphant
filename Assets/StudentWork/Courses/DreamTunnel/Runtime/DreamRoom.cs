using System.Collections.Generic;
using UnityEngine;

namespace ABA.Tunnel
{
    /// <summary>
    /// Procedural room shell: floor, ceiling, four walls with a doorway in one end wall, baseboards,
    /// crown moulding and a door frame. Local origin = centre of the floor; the doorway is centred
    /// on X. UVs are in Unity units, so a material's tiling sets the pattern size in units.
    /// Materials on the renderer: 0 walls, 1 floor, 2 ceiling, 3 trim.
    /// Like the tunnel, the mesh is rebuilt from these settings and not saved in the scene.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class DreamRoom : MonoBehaviour
    {
        public enum DoorWall { Front, Back }

        [Min(2)] public float width = 22;
        [Min(2)] public float depth = 22;
        [Min(2)] public float height = 13;
        [Min(.05f)] public float wallThickness = .6f;
        [Tooltip("Front = the +Z end wall, Back = the -Z end wall.")]
        public DoorWall doorWall = DoorWall.Front;
        [Min(.5f)] public float doorWidth = 4.4f;
        [Min(.5f)] public float doorHeight = 5.8f;
        [Min(0)] public float baseboardHeight = .55f;
        [Min(0)] public float crownHeight = .45f;
        [Min(0)] public float frameWidth = .35f;

        public float DoorZ => doorWall == DoorWall.Front ? depth * .5f : -depth * .5f;

        Mesh mesh;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

        void OnEnable() => Rebuild();

        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this) Rebuild(); };
#endif
        }

        void OnDisable() => Release();
        void OnDestroy() => Release();

        void Release()
        {
            if (!mesh) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }

        public void Rebuild()
        {
            if (!mesh) mesh = new Mesh { name = "Dream Room (generated)", hideFlags = HideFlags.DontSave };
            vertices.Clear(); normals.Clear(); uvs.Clear();
            foreach (var list in triangles) list.Clear();

            float w = width * .5f, d = depth * .5f, h = height, t = wallThickness;
            float dw = doorWidth * .5f, dh = Mathf.Min(doorHeight, height - .1f);
            bool front = doorWall == DoorWall.Front;
            float doorInner = front ? d : -d, doorOuter = front ? d + t : -d - t;
            float plainInner = front ? -d : d, plainOuter = front ? -d - t : d + t;

            Box(new Vector3(-w - t, -t, -d - t), new Vector3(w + t, 0, d + t), 1);               // floor
            Box(new Vector3(-w - t, h, -d - t), new Vector3(w + t, h + t, d + t), 2);           // ceiling
            Box(new Vector3(-w - t, 0, -d), new Vector3(-w, h, d), 0);                          // left wall
            Box(new Vector3(w, 0, -d), new Vector3(w + t, h, d), 0);                            // right wall
            Box(Min(-w, 0, plainInner, plainOuter), Max(w, h, plainInner, plainOuter), 0);      // plain end wall
            Box(Min(-w, 0, doorInner, doorOuter), Max(-dw, h, doorInner, doorOuter), 0);        // door wall, left
            Box(Min(dw, 0, doorInner, doorOuter), Max(w, h, doorInner, doorOuter), 0);          // door wall, right
            Box(Min(-dw, dh, doorInner, doorOuter), Max(dw, h, doorInner, doorOuter), 0);       // door wall, above

            // Trim: baseboards and crown moulding along the walls, frame around the doorway.
            float s = front ? -1 : 1; // direction from the door wall into the room
            float bt = .12f;
            if (baseboardHeight > 0)
            {
                Box(new Vector3(-w, 0, -d), new Vector3(-w + bt, baseboardHeight, d), 3);
                Box(new Vector3(w - bt, 0, -d), new Vector3(w, baseboardHeight, d), 3);
                Box(Min(-w, 0, plainInner, plainInner - s * bt), Max(w, baseboardHeight, plainInner, plainInner - s * bt), 3);
                Box(Min(-w, 0, doorInner, doorInner + s * bt), Max(-dw - frameWidth, baseboardHeight, doorInner, doorInner + s * bt), 3);
                Box(Min(dw + frameWidth, 0, doorInner, doorInner + s * bt), Max(w, baseboardHeight, doorInner, doorInner + s * bt), 3);
            }
            if (crownHeight > 0)
            {
                float y0 = h - crownHeight, ct = .2f;
                Box(new Vector3(-w, y0, -d), new Vector3(-w + ct, h, d), 3);
                Box(new Vector3(w - ct, y0, -d), new Vector3(w, h, d), 3);
                Box(new Vector3(-w, y0, -d), new Vector3(w, h, -d + ct), 3);
                Box(new Vector3(-w, y0, d - ct), new Vector3(w, h, d), 3);
            }
            if (frameWidth > 0)
            {
                float fz0 = doorInner + s * .14f, fz1 = doorOuter;
                Box(Min(-dw - frameWidth, 0, fz0, fz1), Max(-dw, dh + frameWidth, fz0, fz1), 3);
                Box(Min(dw, 0, fz0, fz1), Max(dw + frameWidth, dh + frameWidth, fz0, fz1), 3);
                Box(Min(-dw, dh, fz0, fz1), Max(dw, dh + frameWidth, fz0, fz1), 3);
            }

            mesh.Clear();
            mesh.subMeshCount = 4;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            for (int i = 0; i < 4; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        static Vector3 Min(float x, float y, float z0, float z1) => new Vector3(x, y, Mathf.Min(z0, z1));
        static Vector3 Max(float x, float y, float z0, float z1) => new Vector3(x, y, Mathf.Max(z0, z1));

        void Box(Vector3 a, Vector3 b, int submesh)
        {
            Vector3 p000 = new Vector3(a.x, a.y, a.z), p100 = new Vector3(b.x, a.y, a.z),
                    p010 = new Vector3(a.x, b.y, a.z), p110 = new Vector3(b.x, b.y, a.z),
                    p001 = new Vector3(a.x, a.y, b.z), p101 = new Vector3(b.x, a.y, b.z),
                    p011 = new Vector3(a.x, b.y, b.z), p111 = new Vector3(b.x, b.y, b.z);
            Face(p100, p110, p111, p101, Vector3.right, submesh);
            Face(p000, p001, p011, p010, Vector3.left, submesh);
            Face(p010, p011, p111, p110, Vector3.up, submesh);
            Face(p000, p100, p101, p001, Vector3.down, submesh);
            Face(p001, p101, p111, p011, Vector3.forward, submesh);
            Face(p000, p010, p110, p100, Vector3.back, submesh);
        }

        void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal, int submesh)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) < 0) (p1, p3) = (p3, p1);
            int start = vertices.Count;
            foreach (var p in new[] { p0, p1, p2, p3 })
            {
                vertices.Add(p);
                normals.Add(normal);
                uvs.Add(normal.x != 0 ? new Vector2(p.z, p.y) : normal.y != 0 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
            }
            var list = triangles[submesh];
            list.Add(start); list.Add(start + 1); list.Add(start + 2);
            list.Add(start); list.Add(start + 2); list.Add(start + 3);
        }
    }
}

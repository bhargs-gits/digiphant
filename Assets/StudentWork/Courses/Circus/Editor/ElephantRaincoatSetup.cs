using System;
using System.Collections.Generic;
using System.IO;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// Gives the elephant a yellow rain slicker that it wears in the garden (see ElephantRaincoat).
    ///
    /// The coat is cut from the elephant's own skin: the back, sides and chest down to about the
    /// knees, and a hood over the top and back of the head. The trunk, face, ears, tail and lower
    /// legs stay bare. The pieces are pushed out a little along the skin's normals, flared at the
    /// hem, and skinned to the same bones, so the coat moves exactly with the elephant. The cut
    /// edges get darker piping, and three dark toggles close the front.
    ///
    /// The elephant's own mesh, material and prefab are not changed. The coat mesh is saved as an
    /// asset; the coat object is added next to the elephant's mesh in the open scene. Rebuilding
    /// the circus keeps it (the elephant isn't under "Circus Course").
    /// </summary>
    public static class ElephantRaincoatSetup
    {
        const string Folder = "Assets/StudentWork/Courses/Circus";
        const string MeshPath = Folder + "/Meshes/ElephantRaincoat.asset";
        const string CoatName = "Raincoat";
        const string ToggleName = "Raincoat Toggle";

        // Bones the coat covers, and how much each counts.
        static readonly string[] BodyBones = { "Pelvis", "Spine1", "Spine2", "Spine3", "Neck", "Scapula", "Femur", "Humerus" };
        static readonly string[] HoodBones = { "_Head_bone" };
        // Never covered.
        static readonly string[] BareBones = { "Trunk", "Ear", "Jaw", "Mandible", "Snout", "Eye", "Radius", "Tibia", "Paw", "Toe" };

        // Shape, as shares of the elephant's height.
        const float Thickness = .028f;     // how far the coat sits off the skin
        const float HoodThickness = .034f;
        const float HemHeight = .40f;      // the hem, above the ground
        const float Flare = .05f;          // extra width at the hem
        const float FlareRise = .22f;      // over how much height the flare fades out
        const float TailCover = .16f;      // the coat covers the tail this far from its root

        [MenuItem("ABA/Circus/Give Elephant a Raincoat in the Garden (open scene)")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            Apply(SceneManager.GetActiveScene());
        }

        [MenuItem("ABA/Circus/Remove Elephant Raincoat (open scene)")]
        public static void RemoveFromOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            var skin = FindElephant(SceneManager.GetActiveScene(), out _);
            if (!skin) return;
            Remove(skin);
            EditorSceneManager.MarkSceneDirty(skin.gameObject.scene);
            Debug.Log("ABA_RAINCOAT_REMOVED " + skin.gameObject.scene.path);
        }

        /// <summary>Command line: -executeMethod ABA.Circus.EditorTools.ElephantRaincoatSetup.BatchApply [-raincoatScene PATH] [-raincoatPreviewDir DIR]</summary>
        public static void BatchApply()
        {
            string path = Argument("-raincoatScene") ?? "Assets/StudentWork/Scenes/ABA_Circus.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (!Apply(scene)) return;
            EditorSceneManager.SaveScene(scene);
            string dir = Argument("-raincoatPreviewDir");
            if (!string.IsNullOrEmpty(dir)) RenderPreviews(dir);
        }

        public static bool Apply(Scene scene)
        {
            var skin = FindElephant(scene, out var travel);
            if (!skin) return false;
            var mesh = skin.sharedMesh;
            if (!mesh || mesh.vertexCount == 0 || mesh.bindposes.Length == 0)
            {
                Debug.LogError("ABA_RAINCOAT_FAILED the elephant's mesh has no readable skin data.");
                return false;
            }
            Remove(skin);

            var coatMesh = BuildCoat(skin, travel, out var toggles);
            if (!coatMesh) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(MeshPath));
            // A fresh asset each time (the coat object that uses it is rebuilt too).
            if (AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
            AssetDatabase.CreateAsset(coatMesh, MeshPath);

            var coatMaterial = Material("Circus_Raincoat", new Color(1f, .80f, .07f), .80f);
            var trimMaterial = Material("Circus_RaincoatPiping", new Color(.86f, .56f, .04f), .65f);
            var toggleMaterial = Material("Circus_RaincoatToggle", new Color(.10f, .065f, .045f), .72f);
            AssetDatabase.SaveAssets();

            // The coat: a second skinned mesh on the elephant's skeleton.
            var go = new GameObject(CoatName);
            Undo.RegisterCreatedObjectUndo(go, "Elephant raincoat");
            go.transform.SetParent(skin.transform.parent, false);
            go.transform.SetLocalPositionAndRotation(skin.transform.localPosition, skin.transform.localRotation);
            go.transform.localScale = skin.transform.localScale;
            var coat = go.AddComponent<SkinnedMeshRenderer>();
            coat.sharedMesh = coatMesh;
            coat.bones = skin.bones;
            coat.rootBone = skin.rootBone;
            coat.localBounds = Expand(skin.localBounds, 1.15f);
            coat.sharedMaterials = new[] { coatMaterial, trimMaterial };
            coat.quality = skin.quality;
            coat.shadowCastingMode = skin.shadowCastingMode;
            coat.receiveShadows = skin.receiveShadows;
            coat.enabled = false;

            // The toggles: little dark bars on the chest, each held by the bone under it.
            var extras = new List<Renderer>();
            float height = ElephantHeight(skin, travel);
            for (int i = 0; i < toggles.Count; i++)
            {
                var (bone, position, normal, across) = toggles[i];
                var toggle = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                UnityEngine.Object.DestroyImmediate(toggle.GetComponent<Collider>());
                toggle.name = $"{ToggleName} {i + 1}";
                Undo.RegisterCreatedObjectUndo(toggle, "Elephant raincoat");
                toggle.transform.SetParent(bone, true);
                // A capsule's long axis is Y: lay it across the chest, flat against the coat.
                toggle.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, across));
                SetWorldScale(toggle.transform, new Vector3(.024f, .034f, .016f) * height);
                var r = toggle.GetComponent<MeshRenderer>();
                r.sharedMaterial = toggleMaterial;
                r.enabled = false;
                extras.Add(r);
            }

            var wearer = go.AddComponent<ElephantRaincoat>();
            wearer.coat = coat;
            wearer.extras = extras.ToArray();
            wearer.travelRoot = travel;
            foreach (var root in scene.GetRootGameObjects())
                if (!wearer.garden) wearer.garden = root.GetComponentInChildren<GardenReveal>(true);
            EditorUtility.SetDirty(wearer);

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"ABA_RAINCOAT_OK {scene.path} | {coatMesh.vertexCount} vertices, {coatMesh.GetIndexCount(0) / 3}+{coatMesh.GetIndexCount(1) / 3} triangles, " +
                      $"{toggles.Count} toggles, garden {(wearer.garden ? "found" : "MISSING")}. Save the scene to keep it.");
            return true;
        }

        static void Remove(SkinnedMeshRenderer skin)
        {
            foreach (Transform t in skin.transform.root.GetComponentsInChildren<Transform>(true))
                if (t && (t.name == CoatName || t.name.StartsWith(ToggleName)) && t.gameObject.scene.IsValid())
                    Undo.DestroyObjectImmediate(t.gameObject);
        }

        // ------------------------------------------------------------------ the coat mesh

        /// <summary>One corner of the coat while it's being cut out: everything needed to place it.</summary>
        struct Corner
        {
            public Vector3 mesh, normal, world, smooth, local;
            public Vector2 uv;
            public BoneWeight weights;
            public Matrix4x4 blend;
            public float inside, hood, h;

            public static Corner Lerp(Corner a, Corner b, float t)
            {
                var m = new Matrix4x4();
                for (int k = 0; k < 16; k++) m[k] = Mathf.Lerp(a.blend[k], b.blend[k], t);
                return new Corner
                {
                    mesh = Vector3.Lerp(a.mesh, b.mesh, t), normal = Vector3.Lerp(a.normal, b.normal, t).normalized,
                    world = Vector3.Lerp(a.world, b.world, t), smooth = Vector3.Lerp(a.smooth, b.smooth, t).normalized,
                    local = Vector3.Lerp(a.local, b.local, t), uv = Vector2.Lerp(a.uv, b.uv, t),
                    weights = MixWeights(a.weights, b.weights, t), blend = m,
                    inside = Mathf.Lerp(a.inside, b.inside, t), hood = Mathf.Lerp(a.hood, b.hood, t), h = Mathf.Lerp(a.h, b.h, t),
                };
            }
        }

        static Mesh BuildCoat(SkinnedMeshRenderer skin, Transform travel, out List<(Transform, Vector3, Vector3, Vector3)> toggles)
        {
            toggles = new List<(Transform, Vector3, Vector3, Vector3)>();
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            var bindposes = mesh.bindposes;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            var weights = mesh.boneWeights;
            int n = vertices.Length;
            if (normals.Length != n || weights.Length != n)
            {
                Debug.LogError("ABA_RAINCOAT_FAILED the elephant's mesh has no normals or bone weights.");
                return null;
            }

            var role = new int[bones.Length];   // 0 other, 1 body, 2 head, 3 bare
            for (int b = 0; b < bones.Length; b++)
            {
                string name = bones[b] ? bones[b].name : "";
                if (Has(name, BareBones)) role[b] = 3;
                else if (name.Contains("Tail")) role[b] = 4;
                else if (Has(name, HoodBones)) role[b] = 2;
                else if (Has(name, BodyBones)) role[b] = 1;
            }

            // Where each vertex is now (the elephant's current pose), in the elephant's own space.
            var skinning = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
                skinning[b] = bones[b] ? bones[b].localToWorldMatrix * bindposes[b] : Matrix4x4.identity;
            var corners = new Corner[n];
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                var blend = Blend(skinning, weights[i]);
                var world = blend.MultiplyPoint3x4(vertices[i]);
                var local = travel.InverseTransformPoint(world);
                corners[i] = new Corner { mesh = vertices[i], normal = normals[i], world = world, local = local,
                                          uv = uvs.Length == n ? uvs[i] : Vector2.zero, weights = weights[i], blend = blend };
                minY = Mathf.Min(minY, local.y);
                maxY = Mathf.Max(maxY, local.y);
            }
            float span = Mathf.Max(.0001f, maxY - minY);
            float height = span * travel.lossyScale.y;

            Vector3 eyes = Vector3.zero;
            int eyeCount = 0;
            foreach (var bone in bones)
                if (bone && bone.name.Contains("_Eye_bone")) { eyes += travel.InverseTransformPoint(bone.position); eyeCount++; }
            Vector3 head = Find(bones, "_Head_bone", travel), pelvis = Find(bones, "_Pelvis_bone", travel);
            if (eyeCount > 0) eyes /= eyeCount; else eyes = head;
            Vector3 forward = head - pelvis;
            forward.y = 0;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float bodyLength = Mathf.Max(.01f, Vector3.Dot(head - pelvis, forward));
            float Along(Vector3 p) => Vector3.Dot(p, forward);
            float Side(Vector3 p) => Vector3.Dot(p - pelvis, right);
            float eyeAlong = Along(eyes), eyeH = (eyes.y - minY) / span;
            float headTop = 0;
            Vector3 tailRoot = Find(bones, "_Tail1_bone", travel);

            // How far inside the coat each vertex is (> 0 inside), as a smooth value, so the cut
            // can run between vertices instead of along the mesh's stair-stepped edges.
            var bodyF = new float[n];
            var hoodF = new float[n];
            Weld(vertices, out var groups);
            for (int i = 0; i < n; i++)
            {
                var w = weights[i];
                float body = 0, headW = 0, bare = 0;
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                void Add(int b, float weight)
                {
                    if (b < 0 || b >= role.Length || weight <= 0) return;
                    if (role[b] == 1) body += weight;
                    else if (role[b] == 2) headW += weight;
                    else if (role[b] == 3) bare += weight;
                    // The tail: the coat closes over its root (no hole), and the rest hangs out below.
                    else if (role[b] == 4)
                    {
                        if (Vector3.Distance(corners[i].local, tailRoot) * travel.lossyScale.y < TailCover * height) body += weight;
                        else bare += weight;
                    }
                }
                float h = (corners[i].local.y - minY) / span, along = Along(corners[i].local);
                corners[i].h = h;
                if (headW > .3f) headTop = Mathf.Max(headTop, h);
                float notBare = (.3f - bare) / .2f;
                bodyF[i] = Mathf.Min(Mathf.Min((h - HemHeight) / .04f, (body - .5f) / .25f),
                                     Mathf.Min((eyeAlong - .08f * bodyLength - along) / (.04f * bodyLength), notBare));
                // The hood: the head behind the eyes (down to just under them), plus a brim over the forehead.
                float behind = Mathf.Min((eyeAlong - .01f * bodyLength - along) / (.04f * bodyLength), (h - (eyeH - .08f)) / .04f);
                float brim = Mathf.Min((eyeAlong + .06f * bodyLength - along) / (.04f * bodyLength), (h - (eyeH + .07f)) / .04f);
                hoodF[i] = Mathf.Min(Mathf.Min((body + headW - .5f) / .25f, notBare), Mathf.Max(behind, brim));
            }
            // Seam copies of a vertex must agree, or the coat tears along the UV seams.
            foreach (var group in groups)
            {
                Vector3 sum = Vector3.zero;
                float bf = float.MinValue, hf = float.MinValue;
                foreach (int i in group) { sum += corners[i].blend.MultiplyVector(normals[i]); bf = Mathf.Max(bf, bodyF[i]); hf = Mathf.Max(hf, hoodF[i]); }
                sum = sum.sqrMagnitude > 1e-12f ? sum.normalized : Vector3.up;
                foreach (int i in group)
                {
                    corners[i].smooth = sum;
                    corners[i].inside = Mathf.Max(bf, hf);
                    corners[i].hood = hf > bf ? 1 : 0;
                }
            }

            // Cut: keep the inside part of every triangle (Sutherland-Hodgman against inside = 0).
            var outCorners = new List<Corner>();
            var cache = new Dictionary<long, int>();
            int Original(int i)
            {
                long key = -1 - (long)i;
                if (!cache.TryGetValue(key, out int j)) { j = outCorners.Count; outCorners.Add(corners[i]); cache[key] = j; }
                return j;
            }
            int Cut(int a, int b)
            {
                int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                long key = ((long)lo << 32) | (uint)hi;
                if (!cache.TryGetValue(key, out int j))
                {
                    float fa = corners[lo].inside, fb = corners[hi].inside;
                    j = outCorners.Count;
                    outCorners.Add(Corner.Lerp(corners[lo], corners[hi], fa / (fa - fb)));
                    cache[key] = j;
                }
                return j;
            }
            var source = mesh.triangles;
            var coatTris = new List<int>();
            var polygon = new List<int>();
            for (int t = 0; t < source.Length; t += 3)
            {
                polygon.Clear();
                for (int e = 0; e < 3; e++)
                {
                    int a = source[t + e], b = source[t + (e + 1) % 3];
                    bool ina = corners[a].inside > 0, inb = corners[b].inside > 0;
                    if (ina) polygon.Add(Original(a));
                    if (ina != inb) polygon.Add(Cut(a, b));
                }
                for (int k = 1; k + 1 < polygon.Count; k++) { coatTris.Add(polygon[0]); coatTris.Add(polygon[k]); coatTris.Add(polygon[k + 1]); }
            }
            if (coatTris.Count == 0)
            {
                Debug.LogError("ABA_RAINCOAT_FAILED no part of the elephant matched the coat's bones.");
                return null;
            }

            // Push every corner off the skin (and flare the hem).
            int count = outCorners.Count;
            var outVertices = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outUVs = new List<Vector2>();
            var outWeights = new List<BoneWeight>();
            var looseDeltas = new List<Vector3>();
            var inverse = new Matrix4x4[count];
            var thick = new float[count];
            for (int j = 0; j < count; j++)
            {
                var c = outCorners[j];
                inverse[j] = c.blend.inverse;
                thick[j] = Mathf.Lerp(Thickness, HoodThickness, c.hood) * height;
                Vector3 push = c.smooth * thick[j];
                float k = Mathf.Clamp01(1 - (c.h - HemHeight) / FlareRise) * (1 - c.hood);
                k = k * k * (3 - 2 * k);
                if (k > 0)
                {
                    float side = Side(c.local);
                    Vector3 outward = travel.TransformDirection(right * (side >= 0 ? 1 : -1));
                    Vector3 horizontal = c.smooth; horizontal.y = 0;
                    Vector3 dir = (horizontal.sqrMagnitude > 1e-4f ? horizontal.normalized : outward) * .6f + outward * .4f;
                    push += dir.normalized * Flare * height * k;
                }
                outVertices.Add(c.mesh + inverse[j].MultiplyVector(push));
                outNormals.Add(c.normal);
                outUVs.Add(c.uv);
                outWeights.Add(c.weights);
                // Loose: puffed out and lifted, as if it has just been dropped on.
                looseDeltas.Add(inverse[j].MultiplyVector(c.smooth * thick[j] * 2.2f + Vector3.up * .05f * height * (1.2f - c.h)));
            }

            // Piping: a rolled bead along every cut edge.
            var edgeUse = new Dictionary<(Vector3Int, Vector3Int), int>();
            Vector3Int Q(int j) => Vector3Int.RoundToInt(outCorners[j].mesh * 10000);
            (Vector3Int, Vector3Int) EdgeKey(int a, int b) { var x = Q(a); var y = Q(b); return (x.x, x.y, x.z).CompareTo((y.x, y.y, y.z)) < 0 ? (x, y) : (y, x); }
            for (int t = 0; t < coatTris.Count; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    var key = EdgeKey(coatTris[t + e], coatTris[t + (e + 1) % 3]);
                    edgeUse[key] = edgeUse.TryGetValue(key, out int u) ? u + 1 : 1;
                }
            var piping = new List<int>();
            for (int t = 0; t < coatTris.Count; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = coatTris[t + e], b = coatTris[t + (e + 1) % 3], c = coatTris[t + (e + 2) % 3];
                    if (edgeUse[EdgeKey(a, b)] != 1) continue;
                    // Away from the coat, along its surface, in world space.
                    Vector3 pa = outCorners[a].world, pb = outCorners[b].world, pc = outCorners[c].world;
                    Vector3 edge = (pb - pa).normalized;
                    Vector3 away = Vector3.ProjectOnPlane((pa + pb) * .5f - pc, edge).normalized;
                    int start = outVertices.Count;
                    foreach (int j in new[] { a, b })
                    {
                        float r = thick[j] * .55f;
                        Vector3 nrm = outCorners[j].smooth;
                        Vector3 baseP = outVertices[j];
                        Vector3[] ring =
                        {
                            -nrm * r * .4f,                       // tucked under the edge
                            nrm * r * .9f,                        // on top
                            away * r * 1.1f + nrm * r * .25f,     // rolled out past the edge
                        };
                        Vector3 centre = (ring[0] + ring[1] + ring[2]) / 3;
                        foreach (var offset in ring)
                        {
                            outVertices.Add(baseP + inverse[j].MultiplyVector(offset));
                            outNormals.Add(inverse[j].MultiplyVector((offset - centre).normalized).normalized);
                            outUVs.Add(outCorners[j].uv);
                            outWeights.Add(outCorners[j].weights);
                            looseDeltas.Add(looseDeltas[j]);
                        }
                    }
                    for (int s = 0; s < 3; s++)
                    {
                        int a0 = start + s, a1 = start + (s + 1) % 3, b0 = start + 3 + s, b1 = start + 3 + (s + 1) % 3;
                        piping.Add(a0); piping.Add(b0); piping.Add(b1);
                        piping.Add(a0); piping.Add(b1); piping.Add(a1);
                    }
                }

            var coat = new Mesh { name = "Elephant Raincoat" };
            if (outVertices.Count > 65000) coat.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            coat.SetVertices(outVertices);
            coat.SetNormals(outNormals);
            coat.SetUVs(0, outUVs);
            coat.boneWeights = outWeights.ToArray();
            coat.bindposes = bindposes;
            coat.subMeshCount = 2;
            coat.SetTriangles(coatTris, 0);
            coat.SetTriangles(piping, 1);
            coat.RecalculateTangents();
            coat.RecalculateBounds();
            coat.AddBlendShapeFrame("Loose", 100, looseDeltas.ToArray(), null, null);

            // Three toggles down the front of the chest, on the centre line.
            float chestAlong = float.MinValue;
            for (int i = 0; i < n; i++)
                if (bodyF[i] > .5f) chestAlong = Mathf.Max(chestAlong, Along(corners[i].local));
            foreach (float target in new[] { .74f, .64f, .54f })
            {
                int best = -1;
                float bestScore = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (bodyF[i] <= .5f) continue;
                    float score = Mathf.Abs(Side(corners[i].local)) / span * 4 + Mathf.Abs(corners[i].h - target) * 3 + (chestAlong - Along(corners[i].local)) / span;
                    if (score < bestScore) { bestScore = score; best = i; }
                }
                if (best < 0) continue;
                var w = weights[best];
                var bone = bones[Mathf.Clamp(w.boneIndex0, 0, bones.Length - 1)];
                Vector3 normal = corners[best].smooth;
                Vector3 position = corners[best].world + normal * (Thickness * 1.25f) * height;
                Vector3 across = Vector3.ProjectOnPlane(travel.TransformDirection(right), normal);
                if (across.sqrMagnitude < 1e-6f) across = Vector3.Cross(normal, Vector3.up);
                across.Normalize();
                toggles.Add((bone, position, normal, across));
            }
            return coat;
        }

        /// <summary>Bone weights between two corners: the four strongest of both, blended.</summary>
        static BoneWeight MixWeights(BoneWeight a, BoneWeight b, float t)
        {
            var sum = new Dictionary<int, float>();
            void Add(int bone, float weight) { if (weight > 0) sum[bone] = (sum.TryGetValue(bone, out float s) ? s : 0) + weight; }
            Add(a.boneIndex0, a.weight0 * (1 - t)); Add(a.boneIndex1, a.weight1 * (1 - t)); Add(a.boneIndex2, a.weight2 * (1 - t)); Add(a.boneIndex3, a.weight3 * (1 - t));
            Add(b.boneIndex0, b.weight0 * t); Add(b.boneIndex1, b.weight1 * t); Add(b.boneIndex2, b.weight2 * t); Add(b.boneIndex3, b.weight3 * t);
            var list = new List<KeyValuePair<int, float>>(sum);
            list.Sort((x, y) => y.Value.CompareTo(x.Value));
            float total = 0;
            for (int i = 0; i < Mathf.Min(4, list.Count); i++) total += list[i].Value;
            var r = new BoneWeight();
            if (total <= 0) return a;
            if (list.Count > 0) { r.boneIndex0 = list[0].Key; r.weight0 = list[0].Value / total; }
            if (list.Count > 1) { r.boneIndex1 = list[1].Key; r.weight1 = list[1].Value / total; }
            if (list.Count > 2) { r.boneIndex2 = list[2].Key; r.weight2 = list[2].Value / total; }
            if (list.Count > 3) { r.boneIndex3 = list[3].Key; r.weight3 = list[3].Value / total; }
            return r;
        }

        static Matrix4x4 Blend(Matrix4x4[] m, BoneWeight w)
        {
            var r = new Matrix4x4();
            void Add(int b, float weight)
            {
                if (b < 0 || b >= m.Length || weight <= 0) return;
                for (int k = 0; k < 16; k++) r[k] += m[b][k] * weight;
            }
            Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            return r;
        }

        /// <summary>For each vertex, the first vertex at the same position; and the groups.</summary>
        static int[] Weld(Vector3[] vertices, out List<List<int>> groups)
        {
            var first = new Dictionary<Vector3Int, int>();
            var index = new int[vertices.Length];
            var byFirst = new Dictionary<int, List<int>>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.RoundToInt(vertices[i] * 10000);
                if (!first.TryGetValue(key, out int f)) { f = i; first[key] = i; byFirst[i] = new List<int>(); }
                index[i] = f;
                byFirst[f].Add(i);
            }
            groups = new List<List<int>>(byFirst.Values);
            return index;
        }

        static bool Has(string name, string[] parts)
        {
            foreach (var p in parts)
                if (name.Contains(p)) return true;
            return false;
        }

        static Vector3 Find(Transform[] bones, string part, Transform space)
        {
            foreach (var b in bones)
                if (b && b.name.Contains(part)) return space.InverseTransformPoint(b.position);
            return Vector3.zero;
        }

        static float ElephantHeight(SkinnedMeshRenderer skin, Transform travel)
        {
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            float min = float.MaxValue, max = float.MinValue;
            foreach (var v in mesh.vertices)
            {
                float y = travel.InverseTransformPoint(skin.transform.TransformPoint(v)).y;
                min = Mathf.Min(min, y); max = Mathf.Max(max, y);
            }
            UnityEngine.Object.DestroyImmediate(mesh);
            return Mathf.Max(.01f, (max - min) * travel.lossyScale.y);
        }

        static Bounds Expand(Bounds b, float factor) => new Bounds(b.center, b.size * factor);

        static void SetWorldScale(Transform t, Vector3 scale)
        {
            var parent = t.parent ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(scale.x / parent.x, scale.y / parent.y, scale.z / parent.z);
        }

        // ------------------------------------------------------------------ materials

        /// <summary>Glossy oilcloth: URP Lit, both sides (the inside shows at the hem and hood).</summary>
        static Material Material(string name, Color colour, float smoothness)
        {
            string path = $"{Folder}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0);
            m.SetFloat("_Cull", 0);
            m.doubleSidedGI = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ finding things

        static SkinnedMeshRenderer FindElephant(Scene scene, out Transform travel)
        {
            travel = null;
            DigiPhantLocomotion locomotion = null;
            foreach (var root in scene.GetRootGameObjects())
                if (!locomotion) locomotion = root.GetComponentInChildren<DigiPhantLocomotion>(true);
            if (!locomotion || !locomotion.travelRoot)
            {
                Debug.LogError("ABA_RAINCOAT_FAILED no DigiPhantLocomotion with a travel root in " + scene.path);
                return null;
            }
            travel = locomotion.travelRoot;
            SkinnedMeshRenderer best = null;
            foreach (var skin in travel.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.name != CoatName && (!best || (skin.sharedMesh && best.sharedMesh && skin.sharedMesh.vertexCount > best.sharedMesh.vertexCount)))
                    best = skin;
            if (!best) Debug.LogError("ABA_RAINCOAT_FAILED no skinned mesh under " + travel.name);
            return best;
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        // ------------------------------------------------------------------ previews

        /// <summary>The elephant in the garden wearing the coat, from the game camera and close up.</summary>
        static void RenderPreviews(string directory)
        {
            Directory.CreateDirectory(directory);
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindAnyObjectByType<CircusCamera>();
            var atmosphere = UnityEngine.Object.FindAnyObjectByType<CircusAtmosphere>();
            var wearer = UnityEngine.Object.FindAnyObjectByType<ElephantRaincoat>(FindObjectsInactive.Include);
            var travel = locomotion.travelRoot;
            var course = director.path.transform;
            var cam = director.targetCamera;
            float y = course.InverseTransformPoint(travel.position).y;

            wearer.coat.enabled = true;
            foreach (var r in wearer.extras) r.enabled = true;

            void Place(Vector2 p, float heading)
            {
                travel.SetPositionAndRotation(course.TransformPoint(new Vector3(p.x, y, p.y)), course.rotation * Quaternion.Euler(0, heading, 0));
                director.Snap();
                if (atmosphere) atmosphere.Apply();
            }

            Render(cam, Path.Combine(directory, "00_warmup.png"));
            Place(new Vector2(30.2f, 102), 0);
            Render(cam, Path.Combine(directory, "01_garden_game_camera.png"));
            Place(new Vector2(30.6f, 103.2f), 70);
            Render(cam, Path.Combine(directory, "02_garden_turning.png"));

            // Close-ups, fog off, from around the elephant.
            var close = new GameObject("Preview Camera").AddComponent<Camera>();
            close.CopyFrom(cam);
            close.targetTexture = null;
            close.fieldOfView = 40;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            var light = new GameObject("Preview Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(40, -30, 0);
            float height = ElephantHeight(FindElephant(SceneManager.GetActiveScene(), out _), travel);
            Vector3 centre = travel.position + Vector3.up * height * .55f;
            foreach (var (angle, label) in new[] { (150f, "03_close_back_left"), (90f, "04_close_side"), (35f, "05_close_front"), (-140f, "06_close_back_right") })
            {
                Vector3 dir = Quaternion.Euler(0, angle, 0) * travel.forward;
                close.transform.position = centre + dir * height * 2.6f + Vector3.up * height * .5f;
                close.transform.rotation = Quaternion.LookRotation(centre - close.transform.position);
                Render(close, Path.Combine(directory, label + ".png"));
            }
            // Loose, as it lands.
            int loose = wearer.coat.sharedMesh.GetBlendShapeIndex("Loose");
            wearer.coat.SetBlendShapeWeight(loose, 100);
            close.transform.position = centre + Quaternion.Euler(0, 90, 0) * travel.forward * height * 2.6f + Vector3.up * height * .5f;
            close.transform.rotation = Quaternion.LookRotation(centre - close.transform.position);
            Render(close, Path.Combine(directory, "07_close_side_loose.png"));
            wearer.coat.SetBlendShapeWeight(loose, 0);

            RenderSettings.fog = fog;
            UnityEngine.Object.DestroyImmediate(close.gameObject);
            UnityEngine.Object.DestroyImmediate(light.gameObject);
            Debug.Log("ABA_RAINCOAT_PREVIEWS " + directory);
        }

        static void Render(Camera camera, string path)
        {
            const int w = 1600, h = 900;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = camera.targetTexture;
            var previousRect = camera.rect;
            camera.targetTexture = rt;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.Render();
            camera.rect = previousRect;
            var previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(w, h, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            RenderTexture.active = previousActive;
            camera.targetTexture = previousTarget;
            UnityEngine.Object.DestroyImmediate(texture);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}

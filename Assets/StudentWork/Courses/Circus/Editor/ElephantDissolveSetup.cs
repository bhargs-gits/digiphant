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
    /// Makes the elephant dissolve a little in the End of the World (see ElephantDissolve).
    /// Adds the component next to the elephant's skinned mesh in the open scene and stores where on
    /// the body flakes can come from (points on the skin, each tied to a bone, with the skin's colour
    /// there). The elephant's own material, mesh and prefab are not changed.
    /// Rebuilding the circus keeps it: the elephant isn't under "Circus Course". Run it again after
    /// changing the elephant's material (e.g. Make Elephant Stop-Motion) so the flakes match.
    /// </summary>
    public static class ElephantDissolveSetup
    {
        const string DissolveShaderPath = "Assets/StudentWork/Courses/Circus/Shaders/CircusElephantDissolve.shader";
        const string FlakeShaderPath = "Assets/StudentWork/Courses/Circus/Shaders/CircusElephantFlake.shader";
        const int MaxPoints = 900;

        [MenuItem("ABA/Circus/Make Elephant Dissolve in the End of the World (open scene)")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            Apply(SceneManager.GetActiveScene());
        }

        [MenuItem("ABA/Circus/Remove Elephant Dissolve (open scene)")]
        public static void RemoveFromOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            var skin = FindElephant(SceneManager.GetActiveScene());
            if (!skin) return;
            foreach (var d in skin.GetComponents<ElephantDissolve>()) Undo.DestroyObjectImmediate(d);
            EditorSceneManager.MarkSceneDirty(skin.gameObject.scene);
            Debug.Log("ABA_DISSOLVE_REMOVED " + skin.gameObject.scene.path);
        }

        /// <summary>Command line: -executeMethod ABA.Circus.EditorTools.ElephantDissolveSetup.BatchApply [-dissolveScene PATH]</summary>
        public static void BatchApply()
        {
            string path = "Assets/StudentWork/Scenes/ABA_Circus.unity";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-dissolveScene") path = args[i + 1];
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (Apply(scene)) EditorSceneManager.SaveScene(scene);
        }

        public static bool Apply(Scene scene)
        {
            var skin = FindElephant(scene);
            if (!skin) return false;

            var dissolve = skin.GetComponent<ElephantDissolve>();
            if (!dissolve) dissolve = Undo.AddComponent<ElephantDissolve>(skin.gameObject);
            Undo.RecordObject(dissolve, "Elephant dissolve");
            dissolve.skin = skin;
            dissolve.dissolveShader = AssetDatabase.LoadAssetAtPath<Shader>(DissolveShaderPath);
            dissolve.flakeShader = AssetDatabase.LoadAssetAtPath<Shader>(FlakeShaderPath);
            if (!dissolve.dissolveShader || !dissolve.flakeShader)
            {
                Debug.LogError("ABA_DISSOLVE_FAILED shaders missing: " + DissolveShaderPath + ", " + FlakeShaderPath);
                return false;
            }
            foreach (var root in scene.GetRootGameObjects())
                if (!dissolve.atmosphere) dissolve.atmosphere = root.GetComponentInChildren<CircusAtmosphere>(true);

            int points = BakeEmitters(skin, dissolve);
            EditorUtility.SetDirty(dissolve);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"ABA_DISSOLVE_OK {scene.path} | {skin.name}: up to {dissolve.amount:P0} gone in '{dissolve.zoneName}', " +
                      $"{points} flake points, atmosphere {(dissolve.atmosphere ? "found" : "MISSING (found at runtime)")}. Save the scene to keep it.");
            return true;
        }

        static SkinnedMeshRenderer FindElephant(Scene scene)
        {
            DigiPhantLocomotion locomotion = null;
            foreach (var root in scene.GetRootGameObjects())
                if (!locomotion) locomotion = root.GetComponentInChildren<DigiPhantLocomotion>(true);
            if (!locomotion || !locomotion.travelRoot)
            {
                Debug.LogError("ABA_DISSOLVE_FAILED no DigiPhantLocomotion with a travel root in " + scene.path);
                return null;
            }
            SkinnedMeshRenderer best = null;
            foreach (var skin in locomotion.travelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!best || (skin.sharedMesh && best.sharedMesh && skin.sharedMesh.vertexCount > best.sharedMesh.vertexCount))
                    best = skin;
            if (!best) Debug.LogError("ABA_DISSOLVE_FAILED no skinned mesh under " + locomotion.travelRoot.name);
            return best;
        }

        /// <summary>Points on the skin (in their bone's space) where flakes can come off, with the skin's colour.</summary>
        static int BakeEmitters(SkinnedMeshRenderer skin, ElephantDissolve dissolve)
        {
            var mesh = skin.sharedMesh;
            var vertices = mesh ? mesh.vertices : Array.Empty<Vector3>();
            var normals = mesh ? mesh.normals : Array.Empty<Vector3>();
            var uvs = mesh ? mesh.uv : Array.Empty<Vector2>();
            var weights = mesh ? mesh.boneWeights : Array.Empty<BoneWeight>();
            var bindposes = mesh ? mesh.bindposes : Array.Empty<Matrix4x4>();
            if (vertices.Length == 0 || uvs.Length != vertices.Length || weights.Length != vertices.Length || bindposes.Length == 0)
            {
                Debug.LogWarning("ABA_DISSOLVE no readable skin data: the elephant will dissolve without flakes.");
                dissolve.emitBones = new int[0];
                dissolve.emitPoints = dissolve.emitNormals = new Vector3[0];
                dissolve.emitUVs = new Vector2[0];
                dissolve.emitColours = new Color[0];
                return 0;
            }

            var colours = SkinColours(skin);
            var bones = new List<int>();
            var points = new List<Vector3>();
            var pointNormals = new List<Vector3>();
            var pointUVs = new List<Vector2>();
            var pointColours = new List<Color>();
            int stride = Mathf.Max(1, vertices.Length / MaxPoints);
            for (int i = 0; i < vertices.Length; i += stride)
            {
                if (dissolve.Order(uvs[i]) > 1) continue;   // the eyes never flake
                var w = weights[i];
                int bone = w.boneIndex0;
                if (bone < 0 || bone >= bindposes.Length) continue;
                bones.Add(bone);
                points.Add(bindposes[bone].MultiplyPoint3x4(vertices[i]));
                pointNormals.Add(bindposes[bone].MultiplyVector(normals.Length == vertices.Length ? normals[i] : Vector3.up).normalized);
                pointUVs.Add(uvs[i]);
                pointColours.Add(colours != null ? colours.GetPixelBilinear(uvs[i].x, uvs[i].y) : new Color(.48f, .47f, .5f));
            }
            if (colours) UnityEngine.Object.DestroyImmediate(colours);

            dissolve.emitBones = bones.ToArray();
            dissolve.emitPoints = points.ToArray();
            dissolve.emitNormals = pointNormals.ToArray();
            dissolve.emitUVs = pointUVs.ToArray();
            dissolve.emitColours = pointColours.ToArray();
            return points.Count;
        }

        /// <summary>The elephant's current albedo, read from the file (the imported texture isn't readable).</summary>
        static Texture2D SkinColours(SkinnedMeshRenderer skin)
        {
            var material = skin.sharedMaterial;
            var texture = material && material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : null;
            string path = texture ? AssetDatabase.GetAssetPath(texture) : null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!copy.LoadImage(File.ReadAllBytes(path))) { UnityEngine.Object.DestroyImmediate(copy); return null; }
            // Tint by the material colour, as the shader does.
            var tint = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
            if (tint != Color.white)
            {
                var pixels = copy.GetPixels();
                for (int i = 0; i < pixels.Length; i++) pixels[i] *= tint;
                copy.SetPixels(pixels);
                copy.Apply();
            }
            return copy;
        }
    }
}

using System;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// Makes the End of the World vanish behind the elephant as it walks (see WorldTrailDissolve).
    /// Adds a "World Trail Dissolve" object at the top of the open scene, outside "Circus Course", so
    /// rebuilding the circus keeps it (it finds the rebuilt world by itself).
    /// </summary>
    public static class WorldTrailDissolveSetup
    {
        const string ObjectName = "World Trail Dissolve";
        const string FlakeMaterialPath = "Assets/StudentWork/Courses/Circus/Materials/Circus_Flake.mat";

        [MenuItem("ABA/Circus/Make the World Dissolve Behind the Elephant (open scene)")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            Apply(SceneManager.GetActiveScene());
        }

        [MenuItem("ABA/Circus/Remove World Dissolve Behind the Elephant (open scene)")]
        public static void RemoveFromOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            var scene = SceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var trail in root.GetComponentsInChildren<WorldTrailDissolve>(true))
                    Undo.DestroyObjectImmediate(trail.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("ABA_TRAIL_REMOVED " + scene.path);
        }

        /// <summary>Command line: -executeMethod ABA.Circus.EditorTools.WorldTrailDissolveSetup.BatchApply [-trailScene PATH]</summary>
        public static void BatchApply()
        {
            string path = "Assets/StudentWork/Scenes/ABA_Circus.unity";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-trailScene") path = args[i + 1];
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (Apply(scene)) EditorSceneManager.SaveScene(scene);
        }

        public static bool Apply(Scene scene)
        {
            SketchWorld world = null;
            DigiPhantLocomotion locomotion = null;
            WorldTrailDissolve trail = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!world) world = root.GetComponentInChildren<SketchWorld>(true);
                if (!locomotion) locomotion = root.GetComponentInChildren<DigiPhantLocomotion>(true);
                if (!trail) trail = root.GetComponentInChildren<WorldTrailDissolve>(true);
            }
            if (!world)
            {
                Debug.LogError("ABA_TRAIL_FAILED no End of the World (SketchWorld) in " + scene.path + ": build the circus first.");
                return false;
            }
            if (!trail)
            {
                var go = new GameObject(ObjectName);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, "World dissolve behind the elephant");
                trail = go.AddComponent<WorldTrailDissolve>();
                var particles = go.GetComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.playOnAwake = false;
                var emission = particles.emission;
                emission.enabled = false;
                var shape = particles.shape;
                shape.enabled = false;
            }
            Undo.RecordObject(trail, "World dissolve behind the elephant");
            trail.world = world;
            trail.travelRoot = locomotion ? locomotion.travelRoot : null;
            trail.flakeMaterial = AssetDatabase.LoadAssetAtPath<Material>(FlakeMaterialPath);
            var renderer = trail.GetComponent<ParticleSystemRenderer>();
            if (trail.flakeMaterial) renderer.sharedMaterial = trail.flakeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            EditorUtility.SetDirty(trail);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"ABA_TRAIL_OK {scene.path} | world '{world.name}', elephant {(trail.travelRoot ? trail.travelRoot.name : "MISSING (found at runtime)")}, " +
                      $"flakes {(trail.flakeMaterial ? "ok" : "MISSING material")}. Save the scene to keep it.");
            return true;
        }
    }
}

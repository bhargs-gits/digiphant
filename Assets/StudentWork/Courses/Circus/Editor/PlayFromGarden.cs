using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// ABA/Circus/Play from the Garden: opens the circus scene, presses Play and puts the elephant
    /// at the garden's door (the same as pressing 2), so you can see the garden and the raincoat
    /// straight away.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromGarden
    {
        const string ScenePath = "Assets/StudentWork/Scenes/ABA_Circus.unity";
        const string PendingKey = "ABA.PlayFromGarden";
        // Created from outside Unity to run this once the next time scripts load.
        const string RequestFile = "Temp/aba_play_from_garden";
        // Same, but rebuild the elephant's raincoat (and save the scene) first.
        const string RebuildFile = "Temp/aba_raincoat_rebuild";
        // Just open the circus scene fresh from disk (unless it has unsaved changes) and press Play at the start.
        const string PlayFile = "Temp/aba_play";

        static PlayFromGarden()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            bool rebuild = File.Exists(RebuildFile), playOnly = File.Exists(PlayFile) && !rebuild && !File.Exists(RequestFile);
            if (!Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode && (rebuild || playOnly || File.Exists(RequestFile)))
            {
                File.Delete(RequestFile);
                File.Delete(RebuildFile);
                File.Delete(PlayFile);
                // Wait until the editor has finished loading and compiling.
                double at = EditorApplication.timeSinceStartup + 2;
                void Wait()
                {
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup < at) return;
                    EditorApplication.update -= Wait;
                    if (playOnly)
                    {
                        var active = SceneManager.GetActiveScene();
                        if (active.path != ScenePath || !active.isDirty) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                        Debug.Log("Play: starting " + ScenePath);
                        EditorApplication.EnterPlaymode();
                        return;
                    }
                    if (rebuild)
                    {
                        // Always from disk, so a stale copy open in the editor can't overwrite a pulled scene.
                        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                        if (ElephantRaincoatSetup.Apply(scene)) EditorSceneManager.SaveScene(scene);
                    }
                    Debug.Log("Play from the Garden: starting.");
                    Run();
                }
                EditorApplication.update += Wait;
            }
        }

        [MenuItem("ABA/Circus/Play from the Garden")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) { Jump(); return; }
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
            }
            SessionState.SetBool(PendingKey, true);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, false);
            EditorApplication.delayCall += Jump;
        }

        static void Jump()
        {
            var path = Object.FindAnyObjectByType<CircusPath>();
            if (!path) { Debug.LogWarning("Play from the Garden: no circus course in this scene."); return; }
            var shortcuts = path.GetComponent<CircusShortcuts>();
            if (!shortcuts) shortcuts = path.gameObject.AddComponent<CircusShortcuts>();
            shortcuts.JumpTo("Garden");
            // The jump leaves the elephant in the tunnel's dark mouth: walk it a few steps out into
            // the garden so the garden (and the raincoat) show straight away.
            var travel = path.travelRoot;
            if (travel)
            {
                travel.position += travel.forward * 7;
                var director = path.GetComponent<CircusCamera>();
                if (director) director.Snap();
            }
        }
    }
}

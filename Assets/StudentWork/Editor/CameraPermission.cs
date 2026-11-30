using UnityEditor;
using UnityEngine;

namespace StudentWork
{
    // macOS only shows the camera prompt when the Unity app itself opens a camera.
    // The tracking bridge is a background child process, so it cannot trigger the
    // prompt; once Unity is authorized, the bridge it launches inherits that access.
    [InitializeOnLoad]
    public static class CameraPermission
    {
        static WebCamTexture probe;

        // Ask automatically once per editor session (outside Play mode), so no menu step is needed.
        static CameraPermission()
        {
            if (Application.platform != RuntimePlatform.OSXEditor || Application.isBatchMode) return;
            EditorApplication.delayCall += TryAutoRequest;
            // Domain reload on Play is disabled in this project, so also retry when Play stops.
            EditorApplication.playModeStateChanged += state =>
            { if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += TryAutoRequest; };
        }

        static void TryAutoRequest()
        {
            if (SessionState.GetBool("DigiPhant.CameraPermissionAsked", false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool("DigiPhant.CameraPermissionAsked", true);
            Request();
        }

        [MenuItem("DigiPhant/Request Camera Permission (macOS)")]
        static void Request()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }
            var devices = WebCamTexture.devices;
            for (int i = 0; i < devices.Length; i++)
                Debug.Log($"Unity camera device {i}: {devices[i].name}");
            if (devices.Length == 0)
            {
                Debug.LogWarning("Unity sees no cameras yet. Allow the prompt if shown, then run this again.");
                return;
            }
            // Opening a camera triggers the macOS permission request for Unity.
            probe = new WebCamTexture(devices[0].name);
            probe.Play();
            EditorApplication.delayCall += () => EditorApplication.delayCall += Stop;
            Debug.Log("Camera requested. Click Allow if macOS asks, then quit (Cmd-Q) and reopen Unity.");
        }

        static void Stop()
        {
            if (probe == null) return;
            probe.Stop();
            Object.DestroyImmediate(probe);
            probe = null;
        }
    }
}

using UnityEditor;
using UnityEngine;

namespace StudentWork
{
    // macOS only shows the camera prompt when the Unity app itself opens a camera.
    // The tracking bridge is a background child process, so it cannot trigger the
    // prompt; once Unity is authorized, the bridge it launches inherits that access.
    //
    // Unity asks once per editor session, and again whenever the bridge logs
    // "not authorized to capture video" (also during Play: the bridge has exited by
    // then, so the camera is free). The probe stays open until frames arrive or
    // 30 s pass, so the macOS prompt has time to appear and be answered.
    [InitializeOnLoad]
    public static class CameraPermission
    {
        const string AskedKey = "DigiPhant.CameraPermissionAsked.v2";
        const double ProbeSeconds = 30;

        static WebCamTexture probe;
        static double probeUntil;
        static volatile bool bridgeDenied;

        static CameraPermission()
        {
            if (Application.platform != RuntimePlatform.OSXEditor || Application.isBatchMode) return;
            EditorApplication.delayCall += TryAutoRequest;
            // Bridge output can arrive on a worker thread: only set a flag there.
            Application.logMessageReceivedThreaded += (message, stack, type) =>
            {
                if (message != null && message.Contains("not authorized to capture video")) bridgeDenied = true;
            };
            EditorApplication.update += Tick;
        }

        static void TryAutoRequest()
        {
            if (SessionState.GetBool(AskedKey, false)) return;
            SessionState.SetBool(AskedKey, true);
            Request();
        }

        static void Tick()
        {
            if (bridgeDenied)
            {
                bridgeDenied = false;
                if (probe == null)
                {
                    Debug.LogWarning("The camera bridge is not authorized. Asking macOS for camera access for Unity: click Allow, then press Play again (or switch to Test sliders and back to Camera).");
                    Request();
                }
            }
            if (probe == null) return;
            bool frames = probe.isPlaying && probe.width > 16;
            if (frames || EditorApplication.timeSinceStartup > probeUntil)
            {
                Debug.Log(frames
                    ? "Unity can use the camera. The tracking bridge will have access the next time it starts."
                    : "No camera frames yet. If macOS showed a prompt, click Allow. If it never did, see 'Camera permission (macOS)' in DIGIPHANT_SETUP.md.");
                Stop();
            }
        }

        [MenuItem("DigiPhant/Request Camera Permission (macOS)")]
        static void Request()
        {
            if (probe != null) return;
            var devices = WebCamTexture.devices;
            for (int i = 0; i < devices.Length; i++)
                Debug.Log($"Unity camera device {i}: {devices[i].name}");
            Application.RequestUserAuthorization(UserAuthorization.WebCam);
            if (devices.Length == 0)
            {
                Debug.LogWarning("Unity sees no cameras yet. Allow the prompt if shown, then run this again.");
                return;
            }
            // Opening a camera triggers the macOS permission request for Unity.
            probe = new WebCamTexture(devices[0].name);
            probe.Play();
            probeUntil = EditorApplication.timeSinceStartup + ProbeSeconds;
            Debug.Log("Camera requested. Click Allow if macOS asks.");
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

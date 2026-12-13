using System;
using System.IO;
using ABA.Circus;
using DigiPhant;
using UnityEditor;
using UnityEngine;

namespace ABA.EditorTools
{
    /// <summary>
    /// ABA/Portfolio/Capture Route Shots: in Play mode in the circus scene, puts the elephant at each
    /// stage of the course in turn and saves a Game view screenshot (2x) to Recordings/Portfolio
    /// (not tracked in git). For portfolio images only; it changes nothing in the scene.
    /// </summary>
    public static class PortfolioShots
    {
        struct Shot { public string file; public Action place; public float wait; }

        static Shot[] shots;
        static int index, phase;
        static double due;
        static float gameDue;
        static string dir;
        static CircusPath path;

        [MenuItem("ABA/Portfolio/Capture Route Shots")]
        static void Run()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("Portfolio shots: press Play in the circus scene first."); return; }
            path = UnityEngine.Object.FindAnyObjectByType<CircusPath>();
            if (!path || !path.travelRoot) { Debug.LogWarning("Portfolio shots: no circus course in this scene."); return; }
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Recordings", "Portfolio");
            Directory.CreateDirectory(dir);
            var reveal = path.GetComponent<GardenReveal>();
            shots = new[]
            {
                new Shot { file = "00_big_top", wait = 2, place = () => Place(new Vector2(0, -2), 0) },
                new Shot { file = "01_tightrope", wait = 2, place = () => Place(new Vector2(0, 22), 0) },
                new Shot { file = "02_two_doors", wait = 2, place = () => Place(new Vector2(0, 49), 0) },
                new Shot { file = "03_webs", wait = 3, place = Webs },
                new Shot { file = "04_end_of_the_world", wait = 3, place = EndOfTheWorld },
                new Shot { file = "05_garden_ground", wait = 1.5f, place = () => Place(reveal ? reveal.trigger : new Vector2(51.4f, 140.5f), 0) },
                new Shot { file = "06_garden_reveal", wait = (reveal ? reveal.riseSeconds : 7) + 1.5f, place = () => { } },
            };
            index = 0; phase = 0;
            // Fixed game time per frame, and frames forced from the editor loop, so this also runs
            // while Unity is in the background.
            Time.captureFramerate = 30;
            Application.runInBackground = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Debug.Log("Portfolio shots: started, saving to " + dir);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || shots == null || index >= shots.Length)
            {
                EditorApplication.update -= Tick;
                Time.captureFramerate = 0;
                if (shots != null && index >= shots.Length) Debug.Log("PORTFOLIO_SHOTS_DONE " + dir);
                shots = null;
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            double now = EditorApplication.timeSinceStartup;
            if (phase == 0)
            {
                try { shots[index].place(); }
                catch (Exception e) { Debug.LogWarning("Portfolio shots: " + shots[index].file + " failed: " + e.Message); }
                // Wait in game time (the editor may be throttled in the background), with a long real-time limit.
                gameDue = Time.time + shots[index].wait; due = now + shots[index].wait * 10 + 30; phase = 1;
            }
            else if (phase == 1 && (Time.time >= gameDue || now >= due))
            {
                Save(Path.Combine(dir, shots[index].file + ".png"));
                Debug.Log("PORTFOLIO_SHOT " + shots[index].file + " game time waited: " + (Time.time >= gameDue));
                index++; phase = 0;
            }
        }

        // Renders the main camera straight into a 2560 x 1440 texture, so it works with the Game view hidden.
        static void Save(string file)
        {
            var cam = Camera.main;
            if (!cam) { Debug.LogWarning("Portfolio shots: no main camera."); return; }
            var rt = RenderTexture.GetTemporary(2560, 1440, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = cam.targetTexture;
            var previousActive = RenderTexture.active;
            var previousRect = cam.rect;
            cam.targetTexture = rt;
            cam.rect = new Rect(0, 0, 1, 1);
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            cam.targetTexture = previousTarget;
            cam.rect = previousRect;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void Reset()
        {
            var tightrope = UnityEngine.Object.FindAnyObjectByType<Tightrope>();
            if (tightrope) tightrope.Cancel();
            var reveal = path.GetComponent<GardenReveal>();
            if (reveal) reveal.Cancel();
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>();
            if (locomotion) locomotion.StopMotion();
        }

        static void Snap()
        {
            var director = path.GetComponent<CircusCamera>();
            if (director) director.Snap();
        }

        static void Place(Vector2 xz, float heading)
        {
            Reset();
            Transform course = path.transform;
            path.travelRoot.SetPositionAndRotation(course.TransformPoint(new Vector3(xz.x, 0, xz.y)), course.rotation * Quaternion.Euler(0, heading, 0));
            Snap();
        }

        static void Webs()
        {
            var route = Array.Find(path.regions, r => r.name == "Nasty tunnel");
            if (route == null) throw new Exception("no Nasty tunnel route");
            float[] gates = CircusWebBarriers.GateDistances(route);
            float at = gates != null && gates.Length > 0 ? Mathf.Max(2, gates[0] - 7) : 15;
            path.Sample(route, at, out Vector2 point, out Vector2 tangent);
            Place(point, CircusPath.Heading(tangent));
        }

        static void EndOfTheWorld()
        {
            Reset();
            var shortcuts = path.GetComponent<CircusShortcuts>();
            if (!shortcuts) shortcuts = path.gameObject.AddComponent<CircusShortcuts>();
            shortcuts.JumpTo("End of the World");
            path.travelRoot.position += path.travelRoot.forward * 10;
            Snap();
        }
    }
}

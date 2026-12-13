#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ABA.Circus;
using DigiPhant;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ABA
{
    /// <summary>
    /// TEMPORARY capture helper (Editor only): records a walkthrough of the circus course as one
    /// mp4 per stage in Recordings/Walkthrough (not tracked in git), deaths included (the tightrope
    /// fall and crumbling away off the End of the World's path).
    /// It starts when a file named GO appears in Recordings/Walkthrough: it opens the circus scene,
    /// presses Play, drives the elephant itself through the Test sliders (like KeyboardDrive) and
    /// stops Play when it's done. It changes nothing in the scene. Delete this file to remove it.
    /// </summary>
    public class WalkthroughRecorder : MonoBehaviour
    {
        const int W = 1920, H = 1080, Fps = 30;
        const string ScenePath = "Assets/StudentWork/Scenes/ABA_Circus.unity";

        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Recordings", "Walkthrough");
        static string Go => Path.Combine(Dir, "GO");
        static WalkthroughRecorder instance;
        static double nextPoll;

        static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(Dir, "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); } catch { }
            Debug.Log("WALKTHROUGH " + s);
        }

        [InitializeOnLoadMethod]
        static void Watch()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (EditorApplication.isPlaying)
            {
                // Keep frames coming while Unity is in the background.
                if (instance) EditorApplication.QueuePlayerLoopUpdate();
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 1;
            if (!File.Exists(Go)) return;

            var active = EditorSceneManager.GetActiveScene();
            if (active.path != ScenePath)
            {
                if (active.isDirty)
                {
                    Log("ABORT: the open scene has unsaved changes; not switching scenes.");
                    File.Delete(Go);
                    return;
                }
                EditorSceneManager.OpenScene(ScenePath);
            }
            try { PlayModeWindow.SetCustomRenderingResolution(W, H, "Walkthrough"); }
            catch (Exception e) { Log("Could not set the Game view size: " + e.Message); }
            Log("Entering Play mode.");
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isPlaying || !File.Exists(Go) || instance) return;
            instance = new GameObject("Walkthrough Recorder").AddComponent<WalkthroughRecorder>();
        }

        CircusPath path;
        DigiPhantLocomotion loco;
        DigiPhantController controller;
        Tightrope rope;
        GardenReveal reveal;
        StrayDissolve stray;
        SketchWorld world;
        CircusCamera director;
        CircusShortcuts shortcuts;
        BoneControl trunk;
        float lowerTrunkAt = -1;
        RenderTexture rt;
        Texture2D frame;
        readonly WaitForEndOfFrame eof = new WaitForEndOfFrame();
        HashSet<string> only;
        bool quick;

        IEnumerator Start()
        {
            string args = "";
            try { args = File.ReadAllText(Go).Trim(); } catch { }
            if (args.Length > 0)
            {
                only = new HashSet<string>();
                foreach (var a in args.Split(new[] { ',', ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (a == "quick") quick = true; else only.Add(a);
                if (only.Count == 0) only = null;
            }
            Application.runInBackground = true;
            Time.captureFramerate = Fps;
            for (int i = 0; i < 20; i++) yield return null;

            path = FindAnyObjectByType<CircusPath>();
            loco = FindAnyObjectByType<DigiPhantLocomotion>();
            controller = FindAnyObjectByType<DigiPhantController>();
            rope = FindAnyObjectByType<Tightrope>();
            world = FindAnyObjectByType<SketchWorld>();
            if (!path || !loco || !controller || !rope) { Log("ABORT: no circus course in this scene."); Finish(); yield break; }
            reveal = path.GetComponent<GardenReveal>();
            stray = path.GetComponent<StrayDissolve>();
            director = path.GetComponent<CircusCamera>();
            if (!director) director = FindAnyObjectByType<CircusCamera>();
            shortcuts = path.GetComponent<CircusShortcuts>();
            if (!shortcuts) shortcuts = path.gameObject.AddComponent<CircusShortcuts>();
            if (controller.controls != null)
                foreach (var c in controller.controls)
                    if (c != null && c.label == "Trunk curl") { trunk = c; break; }

            controller.showControls = false;
            foreach (var preview in FindObjectsByType<DigiPhantCameraPreview>()) preview.showPreview = false;
            rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            frame = new Texture2D(W, H, TextureFormat.RGBA32, false);
            Log("Started. Screen " + Screen.width + "x" + Screen.height + (only != null ? " only: " + args : ""));

            var nasty = Array.Find(path.regions, r => r.name == "Nasty tunnel");
            float[] gates = nasty != null ? CircusWebBarriers.GateDistances(nasty) : null;

            // 1. Big top: a look at the start, then onto the rope.
            yield return Record("01_bigtop", () => { rope.Cancel(); loco.ResetPosition(); if (director) director.Snap(); }, t =>
            {
                if (t < 2.5f) Drive(0, 0); else Drive(.6f, SteerTo(new Vector2(0, 12)));
                return Pos().y < 6.5f;
            }, 11);

            // 2. Tightrope: all the way across, leaning against the wind.
            yield return Record("02_tightrope", null, t =>
            {
                if (rope.Falling) Drive(0, 0);
                else Drive(.8f, rope.OnRope ? -rope.Drift * 2 : SteerTo(new Vector2(0, 60)));
                return Pos().y < 48.5f;
            }, 32);

            // 3. Death one: the wind wins.
            bool fell = false; float back = -1;
            yield return Record("03_fall", () => Place(new Vector2(0, 13), 0), t =>
            {
                if (rope.Falling) fell = true;
                if (!fell) Drive(.6f, t < 3 ? -rope.Drift * 2 : .15f);
                else
                {
                    Drive(0, 0);
                    if (!rope.Falling && rope.Fade <= 0 && back < 0) back = t;
                }
                return back < 0 || t < back + 2;
            }, 16);

            // 4. Two doors: pretty or nasty. Into the nasty one.
            yield return Record("04_doors", () => Place(new Vector2(0, 48.5f), 0), t =>
            {
                if (t < 3 || nasty == null) { Drive(0, 0); return t < 3; }
                float s = Along(nasty);
                Drive(.6f, SteerTo(At(nasty, s + 5)));
                return s < nasty.tunnelSpan.x + 2;
            }, 16);

            // 5. Spider web: held until the trunk goes up.
            float held = 0, lastS = -999, lastLift = -99; int lifts = 0;
            yield return Record("05_webs", () =>
            {
                if (nasty == null || gates == null || gates.Length == 0) return;
                float s0 = Mathf.Max(2, gates[0] - 9);
                path.Sample(nasty, s0, out Vector2 p, out Vector2 tan);
                Place(p, CircusPath.Heading(tan));
            }, t =>
            {
                if (nasty == null || gates == null || gates.Length == 0) return false;
                float s = Along(nasty);
                Drive(.6f, SteerTo(At(nasty, s + 5)));
                held = s - lastS < .01f ? held + 1f / Fps : 0;
                lastS = s;
                if (lifts < 2 && held > 2.2f && t > lastLift + 3) { LiftTrunk(); lifts++; lastLift = t; held = 0; Log("Trunk lifted at s=" + s); }
                return lifts < 2 || t < lastLift + 4.5f;
            }, 40);

            // 6. End of the World: follow the pencilled path while everything comes apart.
            List<Vector2> pencil = null;
            yield return Record("06_endworld", () => { shortcuts.JumpTo("End of the World"); pencil = Pencil(); }, t =>
            {
                if (t < 2 || pencil == null) Drive(0, 0); else Drive(.6f, SteerTo(Ahead(pencil, 6)));
                return t < 15;
            }, 16);

            // 7. Death two: wander off the path and crumble away.
            Vector2 astray = Vector2.zero; bool lost = false; float found = -1;
            yield return Record("07_stray", () =>
            {
                Vector2 here = Pos(), ahead = pencil != null ? Ahead(pencil, 6) : here + Vector2.up;
                astray = here + CircusPath.Right((ahead - here).normalized) * 60;
            }, t =>
            {
                if (stray && stray.Lost) lost = true;
                if (!lost) Drive(1, SteerTo(astray));
                else if (stray.Lost) Drive(0, 0);
                else
                {
                    if (found < 0) found = t;
                    if (pencil != null) Drive(.6f, SteerTo(Ahead(pencil, 6)));
                }
                return found < 0 || t < found + 4;
            }, 22);

            // 8. Garden, from the ground.
            yield return Record("08_garden", () => shortcuts.JumpTo("Garden"), t =>
            {
                if (t < 1.5f || !reveal) Drive(0, 0); else Drive(.6f, SteerTo(reveal.trigger));
                return t < 8 && !(reveal && reveal.Revealed);
            }, 9);

            // 9. The reveal: the garden is an elephant's face.
            yield return Record("09_reveal", () => { if (reveal && !reveal.Revealed) Place(reveal.trigger, 0); }, t =>
            {
                Drive(0, 0);
                return t < (reveal ? reveal.riseSeconds : 7) + 3.5f;
            }, 14);

            Log("DONE");
            File.WriteAllText(Path.Combine(Dir, "DONE"), DateTime.Now.ToString());
            Finish();
        }

        void Finish()
        {
            try { File.Delete(Go); } catch { }
            Time.captureFramerate = 0;
            if (loco) loco.StopMotion();
            EditorApplication.isPlaying = false;
        }

        void Update()
        {
            if (lowerTrunkAt > 0 && Time.time >= lowerTrunkAt && trunk != null)
            {
                trunk.testValue = 0;
                lowerTrunkAt = -1;
            }
        }

        // ---------------------------------------------------------------- recording

        IEnumerator Record(string name, Action setup, Func<float, bool> drive, float max)
        {
            if (only != null && !only.Contains(name)) yield break;
            if (quick) max = 2;
            try { setup?.Invoke(); }
            catch (Exception e) { Log(name + " setup failed: " + e.Message); }
            for (int i = 0; i < 3; i++) yield return null;

            string final = Path.Combine(Dir, name + ".mp4"), part = Path.Combine(Dir, name + ".part.mp4");
            var attrs = new VideoTrackAttributes
            {
                frameRate = new MediaRational(Fps), width = W, height = H,
                includeAlpha = false, bitRateMode = VideoBitrateMode.High,
            };
            var encoder = new MediaEncoder(part, attrs);
            float t0 = Time.time;
            int frames = 0;
            bool more = true;
            try
            {
                while (more)
                {
                    float t = Time.time - t0;
                    try { more = drive(t) && t < max; }
                    catch (Exception e) { Log(name + " drive failed: " + e); more = false; }
                    yield return eof;
                    Grab(encoder, frames == 60 ? Path.Combine(Dir, name + ".jpg") : null);
                    frames++;
                }
            }
            finally { encoder.Dispose(); }
            Drive(0, 0);
            if (File.Exists(final)) File.Delete(final);
            File.Move(part, final);
            Log(name + ": " + frames + " frames, ended at " + Pos() + " region " + path.CurrentName);
        }

        void Grab(MediaEncoder encoder, string still)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            float sa = (float)shot.width / shot.height, ta = (float)W / H;
            Vector2 scale = Vector2.one, offset = Vector2.zero;
            if (sa > ta) { scale.x = ta / sa; offset.x = (1 - scale.x) / 2; }
            else { scale.y = sa / ta; offset.y = (1 - scale.y) / 2; }
            var previous = RenderTexture.active;
            Graphics.Blit(shot, rt, scale, offset);
            RenderTexture.active = rt;
            frame.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            frame.Apply();
            RenderTexture.active = previous;
            Destroy(shot);
            encoder.AddFrame(frame);
            if (still != null) File.WriteAllBytes(still, frame.EncodeToJPG(90));
        }

        // ---------------------------------------------------------------- driving

        Vector2 Pos()
        {
            Vector3 l = path.transform.InverseTransformPoint(path.travelRoot.position);
            return new Vector2(l.x, l.z);
        }

        float Yaw() => Mathf.DeltaAngle(path.transform.eulerAngles.y, path.travelRoot.eulerAngles.y);

        void Drive(float forward, float steer)
        {
            controller.inputMode = InputMode.TestSliders;
            loco.enableLocomotion = true;
            loco.testForward = forward;
            loco.testSteering = Mathf.Clamp(steer, -1, 1);
        }

        float SteerTo(Vector2 target)
        {
            Vector2 d = target - Pos();
            if (d.sqrMagnitude < .01f) return 0;
            return Mathf.Clamp(Mathf.DeltaAngle(Yaw(), CircusPath.Heading(d)) / 20f, -1, 1);
        }

        void Place(Vector2 xz, float heading)
        {
            rope.Cancel();
            if (reveal) reveal.Cancel();
            loco.StopMotion();
            Transform course = path.transform;
            path.travelRoot.SetPositionAndRotation(course.TransformPoint(new Vector3(xz.x, 0, xz.y)), course.rotation * Quaternion.Euler(0, heading, 0));
            if (director) director.Snap();
        }

        float Along(CircusPath.Region route)
        {
            path.Project(route, Pos(), out float s, out _, out _);
            return s;
        }

        Vector2 At(CircusPath.Region route, float s)
        {
            path.Sample(route, Mathf.Min(s, route.Length), out Vector2 p, out _);
            return p;
        }

        /// <summary>The End of the World's pencilled path in course space, starting at the end nearest the elephant.</summary>
        List<Vector2> Pencil()
        {
            if (!world || world.path == null || world.path.Length < 2) return null;
            Transform course = world.transform.parent ? world.transform.parent : world.transform;
            var list = new List<Vector2>();
            foreach (var p in world.path)
            {
                Vector3 l = path.transform.InverseTransformPoint(course.TransformPoint(new Vector3(p.x, 0, p.y)));
                list.Add(new Vector2(l.x, l.z));
            }
            Vector2 here = Pos();
            if ((list[list.Count - 1] - here).sqrMagnitude < (list[0] - here).sqrMagnitude) list.Reverse();
            return list;
        }

        /// <summary>A point a little further along a polyline than where the elephant is now.</summary>
        Vector2 Ahead(List<Vector2> line, float lookAhead)
        {
            Vector2 here = Pos();
            int seg = 0; float bestU = 0, best = float.MaxValue;
            for (int i = 0; i < line.Count - 1; i++)
            {
                Vector2 a = line[i], ab = line[i + 1] - a;
                float u = Mathf.Clamp01(Vector2.Dot(here - a, ab) / Mathf.Max(.0001f, ab.sqrMagnitude));
                float d = (a + ab * u - here).sqrMagnitude;
                if (d < best) { best = d; seg = i; bestU = u; }
            }
            float left = lookAhead;
            Vector2 at = Vector2.Lerp(line[seg], line[seg + 1], bestU);
            for (int i = seg; i < line.Count - 1; i++)
            {
                float len = (line[i + 1] - at).magnitude;
                if (len >= left) return at + (line[i + 1] - at).normalized * left;
                left -= len;
                at = line[i + 1];
            }
            return at;
        }

        /// <summary>The same trunk lift as KeyboardDrive's Space: up high, then back down.</summary>
        void LiftTrunk()
        {
            if (trunk == null) return;
            var keys = loco.GetComponent<KeyboardDrive>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var angles = typeof(KeyboardDrive).GetField("TrunkLiftAngles", flags);
            var lifting = typeof(KeyboardDrive).GetField("trunkLifting", flags);
            var lowerAt = typeof(KeyboardDrive).GetField("lowerTrunkAt", flags);
            if (keys && angles != null && lifting != null && lowerAt != null)
            {
                trunk.keyboardJointAngles = (float[])angles.GetValue(null);
                lifting.SetValue(keys, true);
                lowerAt.SetValue(keys, Time.time + .65f);
            }
            trunk.testValue = 1;
            lowerTrunkAt = Time.time + .65f;
        }
    }
}
#endif

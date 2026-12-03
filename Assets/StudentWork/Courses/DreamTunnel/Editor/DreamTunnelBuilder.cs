using System;
using System.Collections.Generic;
using System.IO;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ABA.Tunnel.EditorTools
{
    /// <summary>
    /// Builds the Dream course as its own scene: a muted "real world" room, a small door into the
    /// layered tunnel, and a small door out into a saturated "other world" room.
    /// The team scene ABA_P2 is never modified: the course scene starts as a copy of the clean
    /// elephant scene (ABA_P2_BeforeSavannah). Menu: ABA > Tunnel > Create or Rebuild Course Scene.
    ///
    /// Layout along the course (local +Z, origin = elephant start):
    ///   real room  z -14 .. 8   (door in its +Z wall)
    ///   tunnel     z 8.6 .. 42.6
    ///   other room z 43.2 .. 65.2 (door in its -Z wall)
    /// </summary>
    public static class DreamTunnelBuilder
    {
        public const string SourceScenePath = "Assets/StudentWork/Scenes/ABA_P2_BeforeSavannah.unity";
        public const string ScenePath = "Assets/StudentWork/Scenes/ABA_Tunnel.unity";
        const string MaterialFolder = "Assets/StudentWork/Courses/DreamTunnel/Materials";
        const string TunnelMaterialPath = MaterialFolder + "/DreamTunnelFelt.mat";
        const string TunnelShader = "ABA/DreamTunnelFelt";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";
        const string RootName = "Dream Course";
        const string FillLightName = "Tunnel Face Fill";
        const string RimLightName = "Tunnel Rim Glow";
        static readonly string[] OldRoots = { RootName, "Dream Tunnel" };
        static readonly string[] HiddenStageObjects = { "Stage", "Stage distance grid (4 units)" };

        // Course dimensions (units).
        const float RoomWidth = 22, RoomDepth = 22, RoomHeight = 13, Wall = .6f;
        const float RealDoorZ = 8;                       // inner face of the real room's door wall
        const float TunnelLength = 34;                   // between the two door walls
        static float TunnelStart => RealDoorZ + Wall;    // 8.6
        static float TunnelEnd => TunnelStart + TunnelLength;      // 42.6
        static float OtherDoorZ => TunnelEnd + Wall;     // 43.2, inner face of the other room's door wall

        [MenuItem("ABA/Tunnel/Create or Rebuild Course Scene")]
        public static void CreateOrRebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            bool exists = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null;
            if (exists && !Application.isBatchMode && !EditorUtility.DisplayDialog("Rebuild course?",
                    ScenePath + " already exists.\n\nRebuilding replaces the rooms, tunnel, their lights, materials and the " +
                    "camera setup. Everything else in that scene is kept.", "Rebuild", "Cancel"))
                return;
            if (!exists && !AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
            {
                Debug.LogError("ABA_TUNNEL_FAILED could not copy " + SourceScenePath + " to " + ScenePath);
                return;
            }
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BuildInScene(scene);
        }

        /// <summary>Command line: -executeMethod ABA.Tunnel.EditorTools.DreamTunnelBuilder.BatchBuild [-tunnelPreviewDir DIR]</summary>
        public static void BatchBuild()
        {
            CreateOrRebuild();
            string dir = GetArgument("-tunnelPreviewDir");
            if (!string.IsNullOrEmpty(dir)) RenderPreviews(dir);
        }

        // ------------------------------------------------------------------ scene

        static void BuildInScene(Scene scene)
        {
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>(FindObjectsInactive.Include);
            if (!locomotion || !locomotion.travelRoot)
            {
                Debug.LogError("ABA_TUNNEL_FAILED no DigiPhantLocomotion with a travel root in " + scene.path);
                return;
            }
            Transform travel = locomotion.travelRoot;
            Camera camera = locomotion.followCamera ? locomotion.followCamera : Camera.main;
            Bounds elephant = ElephantBounds(travel);
            float height = elephant.size.y, width = elephant.size.x, length = elephant.size.z;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (Array.IndexOf(OldRoots, root.name) >= 0) UnityEngine.Object.DestroyImmediate(root);
                else if (Array.IndexOf(HiddenStageObjects, root.name) >= 0) root.SetActive(false);
            }
            RemoveChildren(travel, RimLightName);
            if (camera) RemoveChildren(camera.transform, FillLightName);

            Vector3 start = travel.position;
            var course = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(course, scene);
            course.transform.SetPositionAndRotation(start, Quaternion.Euler(0, travel.eulerAngles.y, 0));
            float floor = elephant.min.y - start.y - .05f;   // course-local floor height
            float doorWidth = Mathf.Max(4.4f, width + 1.4f), doorHeight = Mathf.Max(5.8f, height * 1.3f);
            DoorWidth = doorWidth;
            DoorHeight = doorHeight;

            var tunnel = BuildTunnel(course.transform, travel, floor, width, length, height);
            BuildRealRoom(course.transform, floor, doorWidth, doorHeight);
            BuildOtherRoom(course.transform, floor, doorWidth, doorHeight);

            // Movement limits: rooms, doorways and tunnel.
            float half = Mathf.Max(width, length) * .5f, m = .3f, roomHalf = RoomWidth * .5f;
            float doorHalf = Mathf.Max(.2f, doorWidth * .5f - width * .5f - .15f);
            float tunnelHalf = Mathf.Max(.3f, tunnel.FloorHalfWidth - tunnel.MaxLipCurl * .25f - width * .5f - .25f);
            float realBack = RealDoorZ - RoomDepth, otherFar = OtherDoorZ + RoomDepth;
            float realMax = RealDoorZ - length * .5f - m, otherMin = OtherDoorZ + length * .5f + m;
            var bounds = course.AddComponent<CourseBounds>();
            bounds.travelRoot = travel;
            bounds.zones = new[]
            {
                Zone("Real room", roomHalf - half - m, realBack + half + m, realMax, 180),
                Zone("Real doorway", doorHalf, realMax - 1.5f, TunnelStart + EndBlend + length * .5f + .5f, 40),
                Zone("Tunnel", tunnelHalf, TunnelStart + EndBlend + length * .5f - .5f, TunnelEnd - EndBlend - length * .5f + .5f, 40),
                Zone("Other doorway", doorHalf, TunnelEnd - EndBlend - length * .5f - .5f, otherMin + 1.5f, 40),
                Zone("Other room", roomHalf - half - m, otherMin, otherFar - half - m - 7, 180),
            };
            bounds.funnels = new[]
            {
                new CourseBounds.Funnel { name = "Into the tunnel", zMin = realMax - 6, zMax = realMax, halfWidth = 4.5f },
                new CourseBounds.Funnel { name = "Back into the tunnel", zMin = otherMin, zMax = otherMin + 5, halfWidth = 4.5f },
            };

            // Lights that travel with the elephant / camera, faded by section.
            Color rim = new Color(1f, .45f, .85f);
            var zoneLights = course.AddComponent<ZoneLights>();
            zoneLights.travelRoot = travel;
            var entries = new List<ZoneLights.Entry>();
            foreach (var p in new[] { new Vector3(-width * .8f, height * .95f, -length * .15f), new Vector3(width * .8f, height * .95f, -length * .15f) })
                entries.Add(new ZoneLights.Entry { light = PointLight(RimLightName, travel, p, rim, 16, 7), zMin = TunnelStart + 1.5f, zMax = TunnelEnd - 1.5f, fade = 2, intensity = 16 });
            entries.Add(new ZoneLights.Entry { light = PointLight(RimLightName, travel, new Vector3(0, height * 1.25f, -length * .45f), rim, 12, 7), zMin = TunnelStart + 1.5f, zMax = TunnelEnd - 1.5f, fade = 2, intensity = 12 });
            if (camera)
                entries.Add(new ZoneLights.Entry { light = PointLight(FillLightName, camera.transform, Vector3.zero, new Color(.6f, .72f, 1f), 45, 22), zMin = TunnelStart, zMax = TunnelEnd, fade = 2, intensity = 45 });
            zoneLights.entries = entries.ToArray();

            // Camera: one shot per section.
            // Tunnel: behind the elephant and just above its back, so performers see where they're
            // steering. Kept below the door top because the camera passes through both doorways.
            float camHeight = floor + Mathf.Min(height * 1.05f, doorHeight - 1f), behind = length * .5f + 7f;
            var director = course.AddComponent<CourseCamera>();
            director.travelRoot = travel;
            director.targetCamera = camera;
            director.elephantHeight = height;
            director.shots = new[]
            {
                new CourseCamera.Shot { name = "Real room", zMin = -1000, zMax = TunnelStart + length * .5f,
                    position = new Vector3(5.5f, floor + 8.5f, realBack + 1.6f), sideFollow = .15f, fieldOfView = 50, lookHeight = .45f },
                new CourseCamera.Shot { name = "Tunnel", zMin = TunnelStart + length * .5f, zMax = OtherDoorZ + length * .5f, follow = true,
                    position = new Vector3(0, camHeight, -behind), fieldOfView = 50, lookHeight = .55f, lookBehind = -6 },
                new CourseCamera.Shot { name = "Other room", zMin = OtherDoorZ + length * .5f, zMax = 1000,
                    position = new Vector3(2.2f, floor + 4.6f, otherFar - 2.6f), sideFollow = .3f, fieldOfView = 46, lookHeight = .45f },
            };

            // This scene's camera is driven by CourseCamera, and CourseBounds replaces the stage radius.
            float previousRadius = locomotion.stageRadius;
            bool previousFollow = locomotion.followElephant;
            locomotion.stageRadius = 0;
            locomotion.followElephant = false;
            EditorUtility.SetDirty(locomotion);
            if (camera)
            {
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 250;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.02f, .025f, .08f);
                director.Snap();
                EditorUtility.SetDirty(camera);
            }
            zoneLights.Apply();

            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (light.type == LightType.Directional)
                {
                    light.enabled = false; // rooms are lit by their own lamps and windows
                    EditorUtility.SetDirty(light);
                }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.2f, .22f, .32f);
            RenderSettings.ambientEquatorColor = new Color(.13f, .12f, .2f);
            RenderSettings.ambientGroundColor = new Color(.06f, .05f, .08f);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"ABA_TUNNEL_OK {scene.path} | elephant {height:F2} h x {width:F2} w x {length:F2} l | doors {doorWidth:F1} x {doorHeight:F1} | " +
                      $"tunnel {TunnelLength} long, {tunnel.LayerCount} layers | rooms {RoomWidth}x{RoomDepth}x{RoomHeight} | " +
                      $"stageRadius {previousRadius} -> 0, followElephant {previousFollow} -> false (this scene only)");
        }

        static CourseBounds.Zone Zone(string name, float halfWidth, float zMin, float zMax, float maxYaw) =>
            new CourseBounds.Zone { name = name, xMin = -halfWidth, xMax = halfWidth, zMin = zMin, zMax = zMax, maxYaw = maxYaw };

        static float DoorWidth, DoorHeight;
        const float EndBlend = 5;

        static DreamTunnel BuildTunnel(Transform course, Transform travel, float floor, float width, float length, float height)
        {
            var go = new GameObject("Dream Tunnel");
            go.transform.SetParent(course, false);
            var tunnel = go.AddComponent<DreamTunnel>();
            tunnel.floorHeight = floor;
            tunnel.radius = Mathf.Max(3.6f, height * 1.15f);
            tunnel.centerHeight = floor + Mathf.Max(1.6f, height * .72f);
            tunnel.backLength = 1;
            tunnel.closeLength = 0;
            tunnel.frontPadding = 0;
            tunnel.endOpeningHalfWidth = DoorWidth * .5f + .35f;
            tunnel.endOpeningHeight = DoorHeight + .35f;
            tunnel.endBlendLength = EndBlend;
            float reach = tunnel.layerSpacing * tunnel.layerOverlap;
            // Layers run from the real room's wall to the other room's wall; lips never poke into a room.
            go.transform.localPosition = new Vector3(0, 0, TunnelStart + tunnel.backLength);
            tunnel.frontLength = TunnelEnd - go.transform.localPosition.z - reach;
            tunnel.contactShadowTarget = travel;
            tunnel.contactShadowRadius = Mathf.Max(width, length) * .55f;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = TunnelMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            tunnel.Rebuild();
            return tunnel;
        }

        // ------------------------------------------------------------------ real world

        static void BuildRealRoom(Transform course, float floor, float doorWidth, float doorHeight)
        {
            var wallpaper = Lit("Real_Wallpaper", Color.white, DreamTextures.RealWallpaper(), 1 / 3f, .08f);
            var floorboards = Lit("Real_Floor", Color.white, DreamTextures.RealFloor(), 1 / 4f, .18f);
            var ceiling = Lit("Real_Ceiling", new Color(.56f, .58f, .58f), null, 1, .05f);
            var trim = Lit("Real_Trim", new Color(.40f, .41f, .40f), null, 1, .2f);
            var cardboard = Lit("Real_Cardboard", new Color(.50f, .43f, .33f), null, 1, .05f);
            var tape = Lit("Real_Tape", new Color(.62f, .56f, .44f), null, 1, .3f);
            var fabric = Lit("Real_FadedFabric", new Color(.38f, .42f, .38f), null, 1, .05f);
            var shade = Lit("Real_LampShade", new Color(.6f, .56f, .48f), null, 1, .05f);
            var brick = Lit("Real_Brick", new Color(.44f, .30f, .26f), null, 1, .05f);
            var brass = Lit("Real_DullBrass", new Color(.46f, .40f, .28f), null, 1, .35f, .6f);
            var canvas = Lit("Real_Canvas", new Color(.44f, .47f, .45f), null, 1, .05f);
            var cord = Lit("Real_Cord", new Color(.05f, .05f, .05f), null, 1, .2f);
            var rain = Emissive("Real_RainWindow", DreamTextures.RainWindow(), new Color(.8f, .85f, .9f), 1.6f);
            var bulb = Emissive("Real_Bulb", null, new Color(1f, .85f, .6f), 2.5f);

            var room = Room("Real World Room", course, new Vector3(0, floor, RealDoorZ - RoomDepth * .5f), DreamRoom.DoorWall.Front,
                doorWidth, doorHeight, wallpaper, floorboards, ceiling, trim);
            var t = room.transform;
            float w = RoomWidth * .5f, d = RoomDepth * .5f;

            // Rainy windows on the left wall, with cool daylight.
            foreach (float z in new[] { -6f, 2f })
            {
                Window(t, new Vector3(-w + .04f, 6.6f, z), -90, 3.2f, 5.2f, rain, trim);
                AddLight(t, "Rain Light", new Vector3(-w + 2.2f, 6.6f, z), new Color(.64f, .71f, .82f), 70, 20, z < 0);
            }
            // Bare bulb on a cord.
            Prop("Cord", PrimitiveType.Cylinder, t, new Vector3(0, 12.2f, -1), new Vector3(.05f, .8f, .05f), cord);
            Prop("Bulb", PrimitiveType.Sphere, t, new Vector3(0, 11.2f, -1), Vector3.one * .45f, bulb);
            Flicker(AddLight(t, "Bulb Light", new Vector3(0, 10.6f, -1), new Color(1f, .84f, .62f), 50, 24, true), .05f, 1.2f);
            AddLight(t, "Grey Daylight Fill", new Vector3(0, 9, -2), new Color(.58f, .63f, .7f), 45, 28, false);

            // Moving boxes stacked in the back-right corner.
            Box(t, "Box", new Vector3(7.6f, 1.1f, -8.6f), new Vector3(2.6f, 2.2f, 2.3f), 4, cardboard, tape);
            Box(t, "Box", new Vector3(4.8f, .9f, -9.2f), new Vector3(2.1f, 1.8f, 2f), -6, cardboard, tape);
            Box(t, "Box", new Vector3(7.8f, 3.0f, -8.8f), new Vector3(2.1f, 1.6f, 1.9f), 11, cardboard, tape);
            Box(t, "Box", new Vector3(9.4f, .75f, -5.4f), new Vector3(1.6f, 1.5f, 1.7f), -14, cardboard, tape);
            Box(t, "Box", new Vector3(5.0f, 2.45f, -9.0f), new Vector3(1.5f, 1.1f, 1.4f), 20, cardboard, tape);

            // A worn armchair and a dim floor lamp, back left.
            var chair = new GameObject("Armchair").transform;
            chair.SetParent(t, false);
            chair.localPosition = new Vector3(-7.2f, 0, -7.6f);
            chair.localRotation = Quaternion.Euler(0, 28, 0);
            Prop("Seat", PrimitiveType.Cube, chair, new Vector3(0, .9f, 0), new Vector3(2.6f, 1f, 2.4f), fabric);
            Prop("Back", PrimitiveType.Cube, chair, new Vector3(0, 2.3f, -1.0f), new Vector3(2.6f, 2.8f, .6f), fabric);
            Prop("Arm", PrimitiveType.Cube, chair, new Vector3(-1.45f, 1.5f, 0), new Vector3(.5f, 1.2f, 2.4f), fabric);
            Prop("Arm", PrimitiveType.Cube, chair, new Vector3(1.45f, 1.5f, 0), new Vector3(.5f, 1.2f, 2.4f), fabric);
            Prop("Lamp Base", PrimitiveType.Cylinder, t, new Vector3(-9.6f, .05f, -4.2f), new Vector3(1f, .05f, 1f), brass);
            Prop("Lamp Pole", PrimitiveType.Cylinder, t, new Vector3(-9.6f, 2.6f, -4.2f), new Vector3(.12f, 2.6f, .12f), brass);
            Prop("Lamp Shade", PrimitiveType.Cylinder, t, new Vector3(-9.6f, 5.4f, -4.2f), new Vector3(1.3f, .55f, 1.3f), shade);

            // Two dull pictures on the right wall.
            Picture(t, new Vector3(w - .06f, 7.2f, -4), 90, 2.4f, 3f, 0, canvas, trim);
            Picture(t, new Vector3(w - .06f, 6.6f, 3), 90, 1.6f, 2f, 0, canvas, trim);

            // The little door: papered over, swung open, a few loose bricks on the floor.
            SmallDoor(t, new Vector3(-doorWidth * .5f, 0, d - .1f), +1, 105, doorWidth, doorHeight, wallpaper, trim, brass);
            var random = new System.Random(4);
            for (int i = 0; i < 7; i++)
            {
                float x = (float)(random.NextDouble() * 2 - 1) * 3.6f, z = d - .7f - (float)random.NextDouble() * 1.6f;
                if (Mathf.Abs(x) < 1.1f) x += Mathf.Sign(x + .01f) * 1.2f;
                Prop("Loose Brick", PrimitiveType.Cube, t, new Vector3(x, .23f, z), new Vector3(.95f, .45f, .45f), brick,
                    new Vector3(0, (float)random.NextDouble() * 180, (float)random.NextDouble() * 10));
            }
        }

        // ------------------------------------------------------------------ other world

        static void BuildOtherRoom(Transform course, float floor, float doorWidth, float doorHeight)
        {
            var wallpaper = Lit("Other_Wallpaper", Color.white, DreamTextures.OtherWallpaper(), 1 / 4.5f, .25f);
            var floorboards = Lit("Other_Floor", Color.white, DreamTextures.OtherFloor(), 1 / 4f, .22f);
            var gold = Lit("Other_Gold", new Color(.95f, .67f, .27f), null, 1, .6f, .7f);
            var teal = Lit("Other_Teal", new Color(.06f, .44f, .54f), null, 1, .45f);
            var velvet = Lit("Other_Velvet", new Color(.10f, .48f, .58f), null, 1, .25f);
            var curtain = Lit("Other_Curtain", new Color(.55f, .08f, .36f), null, 1, .3f);
            var soot = Lit("Other_Soot", new Color(.03f, .025f, .03f), null, 1, .05f);
            var door = Lit("Other_PaintedDoor", new Color(.98f, .84f, .58f), null, 1, .45f);
            var cream = Lit("Other_Cream", new Color(1f, .9f, .72f), null, 1, .3f);
            var ceiling = Lit("Other_Ceiling", new Color(.96f, .8f, .58f), null, 1, .1f);
            var ringArt = DreamTextures.RingRug();
            var rug = Lit("Other_RingRug", Color.white, ringArt, 1, .05f);
            var fire = Emissive("Other_Fire", null, new Color(1f, .42f, .1f), 4f);
            var fireCore = Emissive("Other_FireCore", null, new Color(1f, .8f, .35f), 6f);
            var lampGlow = Emissive("Other_LampGlow", null, new Color(1f, .78f, .5f), 2.6f);
            var night = Emissive("Other_NightWindow", DreamTextures.NightWindow(), Color.white, 1.6f);
            var paintings = new[]
            {
                Emissive("Other_Painting_A", ringArt, new Color(1f, .8f, .95f), 1.3f),
                Emissive("Other_Painting_B", ringArt, new Color(.7f, .9f, 1f), 1.2f),
                Emissive("Other_Painting_C", ringArt, new Color(1f, .9f, .7f), 1.2f),
            };

            var room = Room("Other World Room", course, new Vector3(0, floor, OtherDoorZ + RoomDepth * .5f), DreamRoom.DoorWall.Back,
                doorWidth, doorHeight, wallpaper, floorboards, ceiling, gold);
            var t = room.transform;
            float w = RoomWidth * .5f, d = RoomDepth * .5f;

            // The little door, painted and swung open into the room.
            SmallDoor(t, new Vector3(doorWidth * .5f, 0, -d + .1f), -1, 105, doorWidth, doorHeight, door, gold, gold);
            // Rug of concentric rings in front of the door.
            Prop("Ring Rug", PrimitiveType.Cylinder, t, new Vector3(0, .02f, -3.2f), new Vector3(9f, .01f, 9f), rug);

            // Fireplace on the right wall.
            var hearth = new GameObject("Fireplace").transform;
            hearth.SetParent(t, false);
            hearth.localPosition = new Vector3(w, 0, 2.5f);
            Prop("Surround", PrimitiveType.Cube, hearth, new Vector3(-.4f, 2.2f, 0), new Vector3(.8f, 4.4f, 5f), teal);
            Prop("Firebox", PrimitiveType.Cube, hearth, new Vector3(-.75f, 1.25f, 0), new Vector3(.2f, 2.5f, 2.8f), soot);
            Prop("Mantel", PrimitiveType.Cube, hearth, new Vector3(-.55f, 4.5f, 0), new Vector3(1.3f, .28f, 5.6f), gold);
            Prop("Hearth", PrimitiveType.Cube, hearth, new Vector3(-1.1f, .06f, 0), new Vector3(1.6f, .12f, 5.4f), gold);
            Prop("Flame", PrimitiveType.Sphere, hearth, new Vector3(-1.0f, .75f, -.5f), new Vector3(.7f, 1.3f, .7f), fire);
            Prop("Flame", PrimitiveType.Sphere, hearth, new Vector3(-1.0f, .7f, .45f), new Vector3(.6f, 1.1f, .6f), fire);
            Prop("Flame Core", PrimitiveType.Sphere, hearth, new Vector3(-1.05f, .55f, 0), new Vector3(.6f, .8f, .6f), fireCore);
            Prop("Vase", PrimitiveType.Sphere, hearth, new Vector3(-.6f, 5.1f, -1.8f), new Vector3(.6f, .9f, .6f), curtain);
            Prop("Clock", PrimitiveType.Cylinder, hearth, new Vector3(-.6f, 5.15f, .9f), new Vector3(.9f, .1f, .9f), gold, new Vector3(0, 0, 90));
            Flicker(AddLight(hearth, "Fire Light", new Vector3(-2.2f, 1.6f, 0), new Color(1f, .55f, .22f), 60, 22, true), .28f, 2.8f);

            // A plump velvet armchair by the fire, turned at an odd angle.
            var chair = new GameObject("Armchair").transform;
            chair.SetParent(t, false);
            chair.localPosition = new Vector3(5.6f, 0, 7.2f);
            chair.localRotation = Quaternion.Euler(0, -135, 4);
            Prop("Seat", PrimitiveType.Sphere, chair, new Vector3(0, 1.1f, 0), new Vector3(3f, 1.3f, 2.8f), velvet);
            Prop("Back", PrimitiveType.Sphere, chair, new Vector3(0, 2.7f, -1.1f), new Vector3(3f, 3.4f, 1.1f), velvet);
            Prop("Arm", PrimitiveType.Sphere, chair, new Vector3(-1.5f, 1.7f, 0), new Vector3(.9f, 1.5f, 2.8f), velvet);
            Prop("Arm", PrimitiveType.Sphere, chair, new Vector3(1.5f, 1.7f, 0), new Vector3(.9f, 1.5f, 2.8f), velvet);

            // Round table with a glowing lamp, left side.
            Prop("Table Leg", PrimitiveType.Cylinder, t, new Vector3(-7.2f, 1.3f, 5.6f), new Vector3(.35f, 1.3f, .35f), gold);
            Prop("Table Top", PrimitiveType.Cylinder, t, new Vector3(-7.2f, 2.65f, 5.6f), new Vector3(2.4f, .08f, 2.4f), teal);
            Prop("Lamp Body", PrimitiveType.Sphere, t, new Vector3(-7.2f, 3.3f, 5.6f), new Vector3(.8f, 1.1f, .8f), curtain);
            Prop("Lamp Shade", PrimitiveType.Sphere, t, new Vector3(-7.2f, 4.5f, 5.6f), new Vector3(1.8f, 1.2f, 1.8f), lampGlow);
            AddLight(t, "Lamp Light", new Vector3(-7.2f, 4.6f, 5.6f), new Color(1f, .72f, .42f), 30, 16, false);

            // Night-garden window with curtains, left wall.
            Window(t, new Vector3(-w + .04f, 6.8f, -1.5f), -90, 3.2f, 5.2f, night, gold);
            Prop("Curtain", PrimitiveType.Cube, t, new Vector3(-w + .35f, 6.6f, -3.9f), new Vector3(.3f, 7.4f, 1.4f), curtain, new Vector3(-3, 0, 0));
            Prop("Curtain", PrimitiveType.Cube, t, new Vector3(-w + .35f, 6.6f, .9f), new Vector3(.3f, 7.4f, 1.4f), curtain, new Vector3(3, 0, 0));
            AddLight(t, "Window Glow", new Vector3(-w + 2f, 6.8f, -1.5f), new Color(.62f, .42f, 1f), 14, 12, false);

            // Gold-framed pictures hung at odd angles on the door wall.
            Picture(t, new Vector3(-6.6f, 7.4f, -d + .06f), 180, 2.6f, 3.2f, -7, paintings[0], gold);
            Picture(t, new Vector3(6.4f, 7.9f, -d + .06f), 180, 2.0f, 2.6f, 9, paintings[1], gold);
            Picture(t, new Vector3(-8.6f, 4.2f, -d + .06f), 180, 1.4f, 1.4f, 14, paintings[2], gold);

            // Warm chandelier glow and a floor cushion.
            Prop("Chandelier", PrimitiveType.Sphere, t, new Vector3(0, 11.6f, 1), new Vector3(1.6f, 1.1f, 1.6f), lampGlow);
            AddLight(t, "Chandelier Light", new Vector3(0, 10.8f, 1), new Color(1f, .78f, .55f), 60, 28, false);
            Prop("Cushion", PrimitiveType.Sphere, t, new Vector3(-3.6f, .5f, 4.8f), new Vector3(1.6f, .8f, 1.6f), cream);
        }

        // ------------------------------------------------------------------ pieces

        static GameObject Room(string name, Transform course, Vector3 position, DreamRoom.DoorWall doorWall, float doorWidth, float doorHeight,
            Material walls, Material floor, Material ceiling, Material trim)
        {
            var go = new GameObject(name);
            go.transform.SetParent(course, false);
            go.transform.localPosition = position;
            var room = go.AddComponent<DreamRoom>();
            room.width = RoomWidth;
            room.depth = RoomDepth;
            room.height = RoomHeight;
            room.wallThickness = Wall;
            room.doorWall = doorWall;
            room.doorWidth = doorWidth;
            room.doorHeight = doorHeight;
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { walls, floor, ceiling, trim };
            room.Rebuild();
            return go;
        }

        static void SmallDoor(Transform room, Vector3 hinge, int side, float openAngle, float width, float height, Material face, Material frame, Material knob)
        {
            var pivot = new GameObject("Little Door (open)").transform;
            pivot.SetParent(room, false);
            pivot.localPosition = hinge;
            pivot.localRotation = Quaternion.Euler(0, openAngle, 0);
            Prop("Panel", PrimitiveType.Cube, pivot, new Vector3(side * width * .5f, height * .5f, 0), new Vector3(width, height, .16f), face);
            Prop("Panel Edge", PrimitiveType.Cube, pivot, new Vector3(side * width * .5f, height * .5f, 0), new Vector3(width + .06f, height + .06f, .1f), frame);
            Prop("Knob", PrimitiveType.Sphere, pivot, new Vector3(side * (width - .45f), height * .45f, .16f), Vector3.one * .3f, knob);
            Prop("Knob", PrimitiveType.Sphere, pivot, new Vector3(side * (width - .45f), height * .45f, -.16f), Vector3.one * .3f, knob);
        }

        static void Window(Transform room, Vector3 center, float yaw, float width, float height, Material glass, Material frame)
        {
            var w = new GameObject("Window").transform;
            w.SetParent(room, false);
            w.localPosition = center;
            w.localRotation = Quaternion.Euler(0, yaw, 0);
            var pane = Prop("Pane", PrimitiveType.Quad, w, Vector3.zero, new Vector3(width, height, 1), glass);
            pane.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            float f = .22f;
            Prop("Frame", PrimitiveType.Cube, w, new Vector3(0, height * .5f, -.08f), new Vector3(width + f * 2, f, .2f), frame);
            Prop("Frame", PrimitiveType.Cube, w, new Vector3(0, -height * .5f, -.08f), new Vector3(width + f * 2, f, .2f), frame);
            Prop("Frame", PrimitiveType.Cube, w, new Vector3(width * .5f, 0, -.08f), new Vector3(f, height, .2f), frame);
            Prop("Frame", PrimitiveType.Cube, w, new Vector3(-width * .5f, 0, -.08f), new Vector3(f, height, .2f), frame);
            Prop("Mullion", PrimitiveType.Cube, w, new Vector3(0, 0, -.06f), new Vector3(.1f, height, .12f), frame);
            Prop("Mullion", PrimitiveType.Cube, w, new Vector3(0, height * .1f, -.06f), new Vector3(width, .1f, .12f), frame);
            Prop("Sill", PrimitiveType.Cube, w, new Vector3(0, -height * .5f - .15f, -.3f), new Vector3(width + .8f, .18f, .6f), frame);
        }

        static void Picture(Transform room, Vector3 center, float yaw, float width, float height, float tilt, Material canvas, Material frame)
        {
            var p = new GameObject("Picture").transform;
            p.SetParent(room, false);
            p.localPosition = center;
            p.localRotation = Quaternion.Euler(0, yaw, tilt);
            Prop("Frame", PrimitiveType.Cube, p, new Vector3(0, 0, .02f), new Vector3(width + .4f, height + .4f, .12f), frame);
            Prop("Canvas", PrimitiveType.Cube, p, new Vector3(0, 0, -.03f), new Vector3(width, height, .06f), canvas);
        }

        static void Box(Transform room, string name, Vector3 center, Vector3 size, float yaw, Material cardboard, Material tape)
        {
            var b = Prop(name, PrimitiveType.Cube, room, center, size, cardboard, new Vector3(0, yaw, 0)).transform;
            var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(strip.GetComponent<Collider>());
            strip.name = "Tape";
            strip.transform.SetParent(b, false);
            strip.transform.localPosition = new Vector3(0, .5f, 0);
            strip.transform.localScale = new Vector3(1.002f, .02f, .18f);
            strip.GetComponent<MeshRenderer>().sharedMaterial = tape;
        }

        static GameObject Prop(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static Light AddLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range, bool shadows)
        {
            var light = PointLight(name, parent, position, color, intensity, range);
            if (shadows) { light.shadows = LightShadows.Soft; light.shadowStrength = .7f; }
            return light;
        }

        static Light PointLight(string name, Transform parent, Vector3 localPosition, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        static void Flicker(Light light, float amount, float speed)
        {
            var f = light.gameObject.AddComponent<FlickerLight>();
            f.amount = amount;
            f.speed = speed;
        }

        static void RemoveChildren(Transform parent, string name)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                if (parent.GetChild(i).name == name) UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }

        static Bounds ElephantBounds(Transform travel)
        {
            var bounds = new Bounds(travel.position + Vector3.up * 1.5f, new Vector3(1.8f, 3.2f, 5f));
            bool first = true;
            foreach (var r in travel.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        // ------------------------------------------------------------------ materials

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialFolder).Replace('\\', '/'), Path.GetFileName(MaterialFolder));
        }

        static Material TunnelMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(TunnelMaterialPath);
            if (material) return material;
            var shader = Shader.Find(TunnelShader);
            if (!shader) throw new InvalidOperationException("Shader " + TunnelShader + " not found (does it compile?)");
            EnsureFolder();
            material = new Material(shader) { name = "DreamTunnelFelt" };
            AssetDatabase.CreateAsset(material, TunnelMaterialPath);
            return material;
        }

        static Material Asset(string name)
        {
            EnsureFolder();
            string path = MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find(LitShader)) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        static Material Lit(string name, Color color, Texture2D texture, float tiling, float smoothness, float metallic = 0)
        {
            var m = Asset(name);
            m.shader = Shader.Find(LitShader);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", texture);
            m.SetTextureScale("_BaseMap", Vector2.one * tiling);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(m);
            return m;
        }

        // Self-lit surfaces (windows, flames, lamp glass, paintings): URP Unlit with an over-bright colour.
        static Material Emissive(string name, Texture2D texture, Color color, float strength)
        {
            var m = Asset(name);
            m.shader = Shader.Find(UnlitShader);
            m.SetColor("_BaseColor", color * strength);
            m.SetTexture("_BaseMap", texture);
            m.SetTextureScale("_BaseMap", Vector2.one);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ previews

        static void RenderPreviews(string directory)
        {
            Directory.CreateDirectory(directory);
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindAnyObjectByType<CourseCamera>();
            var lights = UnityEngine.Object.FindAnyObjectByType<ZoneLights>();
            var tunnel = UnityEngine.Object.FindAnyObjectByType<DreamTunnel>();
            Transform travel = locomotion.travelRoot, course = director.transform;
            Vector3 start = travel.position;
            var shots = new (string file, float z)[] { ("1_real_room", 0), ("2_real_doorway", 6), ("3_tunnel", 22), ("4_tunnel_to_other", 34), ("5_other_room", 50) };
            Render(director.targetCamera, Path.Combine(directory, "0_warmup.png")); // first frame after import can miss textures
            foreach (var (file, z) in shots)
            {
                travel.position = course.TransformPoint(new Vector3(0, course.InverseTransformPoint(start).y, z));
                director.Snap();
                lights.Apply();
                tunnel.UpdateContactShadow();
                Render(director.targetCamera, Path.Combine(directory, file + ".png"));
            }
            travel.position = start;
            director.Snap();
            lights.Apply();
            tunnel.UpdateContactShadow();
            Debug.Log("ABA_TUNNEL_PREVIEWS " + directory);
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
            var previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(w, h, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            RenderTexture.active = previousActive;
            camera.targetTexture = previousTarget;
            camera.rect = previousRect;
            UnityEngine.Object.DestroyImmediate(texture);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        static string GetArgument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}

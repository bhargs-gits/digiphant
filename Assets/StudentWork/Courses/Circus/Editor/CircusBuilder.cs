using System;
using System.Collections.Generic;
using System.IO;
using ABA.Tunnel;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// Builds the circus course in ABA_Circus.unity, a copy of ABA_P2_BeforeSavannah. Course space is
    /// anchored at the elephant's start, facing +Z, at the elephant's floor height:
    ///   start platform  z -6 .. 5
    ///   tightrope       z  5 .. 45, 16 units above the ring floor
    ///   far platform    z 45 .. 60.4, closed by a velvet backdrop with two doorways at x = -6 and +6
    ///   pretty tunnel   left doorway, curving out to the End of the World (centred x -30)
    ///   nasty tunnel    right doorway, curving out to the garden (centred x +30)
    ///   nasty connector straight across from the End of the World to the garden (z 112)
    ///   End of the World  x -46 .. -14.8, z 92.8 .. 128 (walkable): white paper and pencil trees that
    ///                   fade out into white fog; paper walls south and east hold the tunnel mouths
    /// Stage 3: the garden is still a placeholder ground pad.
    /// Rebuilding replaces the "Circus Course" object, its lights and materials, and the camera
    /// setup. Everything else in the scene is kept. It never touches ABA_P2 or ABA_Tunnel.
    /// </summary>
    public static class CircusBuilder
    {
        public const string SourceScenePath = "Assets/StudentWork/Scenes/ABA_P2_BeforeSavannah.unity";
        public const string ScenePath = "Assets/StudentWork/Scenes/ABA_Circus.unity";
        const string MaterialFolder = "Assets/StudentWork/Courses/Circus/Materials";
        const string FeltMaterialPath = "Assets/StudentWork/Courses/DreamTunnel/Materials/DreamTunnelFelt.mat";
        const string FeltShader = "ABA/DreamTunnelFelt";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";
        const string SketchShader = "ABA/Circus/Sketch";
        const string RootName = "Circus Course";
        const string CameraFillName = "Circus Camera Fill";
        static readonly string[] HiddenStageObjects = { "Stage", "Stage distance grid (4 units)" };

        // Course layout (units).
        const float RopeStart = 5, RopeEnd = 45, Drop = 16;
        const float StartBack = -6, StartHalfWidth = 6;
        const float FarHalfWidth = 11;
        const float BackdropFront = 60.4f, BackdropBack = 61.2f, BackdropHalfWidth = 26;
        const float DoorX = 6;
        const float AreaEdgeZ = 92.8f, AreaFarZ = 128, AreaInnerX = 14.8f, AreaOuterX = 46;
        const float FacadeDepth = .8f, ConnectorZ = 112, BranchX = 30;
        // The End of the World's paper and fog reach this far west and north (beyond the walkable area).
        const float VoidWestX = -95, VoidNorthZ = 175, PaperHeight = 45;
        static readonly Vector2 WorldHeart = new Vector2(-24, 104);
        static Rect WorldRect => Rect.MinMaxRect(VoidWestX, AreaEdgeZ, -AreaInnerX, VoidNorthZ);

        // Set per build from the elephant's size.
        static float doorWidth, doorHeight;

        [MenuItem("ABA/Circus/Create or Rebuild Circus Scene")]
        public static void CreateOrRebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            bool exists = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null;
            if (exists && !Application.isBatchMode && !EditorUtility.DisplayDialog("Rebuild circus?",
                    ScenePath + " already exists.\n\nRebuilding replaces the circus course, its lights, materials and the " +
                    "camera setup. Everything else in that scene is kept.", "Rebuild", "Cancel"))
                return;
            if (!exists && !AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
            {
                Debug.LogError("ABA_CIRCUS_FAILED could not copy " + SourceScenePath + " to " + ScenePath);
                return;
            }
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BuildInScene(scene);
        }

        /// <summary>Command line: -executeMethod ABA.Circus.EditorTools.CircusBuilder.BatchBuild [-circusPreviewDir DIR]</summary>
        public static void BatchBuild()
        {
            CreateOrRebuild();
            string dir = GetArgument("-circusPreviewDir");
            if (!string.IsNullOrEmpty(dir)) RenderPreviews(dir);
        }

        // ------------------------------------------------------------------ scene

        static void BuildInScene(Scene scene)
        {
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>(FindObjectsInactive.Include);
            if (!locomotion || !locomotion.travelRoot)
            {
                Debug.LogError("ABA_CIRCUS_FAILED no DigiPhantLocomotion with a travel root in " + scene.path);
                return;
            }
            Transform travel = locomotion.travelRoot;
            Camera camera = locomotion.followCamera ? locomotion.followCamera : Camera.main;
            Bounds elephant = ElephantBounds(travel);
            float height = elephant.size.y, width = elephant.size.x, length = elephant.size.z;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == RootName) UnityEngine.Object.DestroyImmediate(root);
                else if (Array.IndexOf(HiddenStageObjects, root.name) >= 0) root.SetActive(false);
            }
            if (camera) RemoveChildren(camera.transform, CameraFillName);

            Vector3 start = travel.position;
            var course = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(course, scene);
            course.transform.SetPositionAndRotation(start, Quaternion.Euler(0, travel.eulerAngles.y, 0));
            Transform c = course.transform;
            float floor = elephant.min.y - start.y - .05f;   // course-local deck height (the elephant's feet)
            float ring = floor - Drop;
            doorWidth = Mathf.Max(4.6f, width + 1.6f);
            doorHeight = Mathf.Max(5.8f, height * 1.3f);

            var m = new Materials();
            BuildTent(c, ring, m);
            BuildPlatforms(c, floor, ring, m);
            BuildRing(c, ring, m);
            BuildCannons(c, floor, ring, travel, height, m);
            BuildRigging(c, floor, ring, m);
            BuildBackdrop(c, floor, ring, m);
            var tightrope = BuildTightrope(c, travel, locomotion, floor, m);

            // Routes (tunnel centre lines) and the tunnels along them.
            var pretty = BranchRoute(-1);
            var nasty = BranchRoute(+1);
            var connector = ConnectorRoute();
            var prettyTunnel = BuildTunnel(c, "Pretty Tunnel", pretty, floor, width, length, height, travel, m.felt, false);
            var nastyTunnel = BuildTunnel(c, "Nasty Tunnel", nasty, floor, width, length, height, travel, m.nastyFelt, true);
            var connectorTunnel = BuildTunnel(c, "Nasty Connector", connector, floor, width, length, height, travel, m.nastyFelt, true);
            DressPretty(c, pretty, floor, prettyTunnel.centerHeight);
            DressNasty(c, "Nasty Tunnel Dressing", nasty, floor, nastyTunnel.centerHeight, 5, m);
            DressNasty(c, "Nasty Connector Dressing", connector, floor, connectorTunnel.centerHeight, 9, m);
            var obstacles = BuildEndOfWorld(c, travel, floor, width, length, m);
            BuildGarden(c, floor, m);

            // Movement limits and camera, per region.
            float half = Mathf.Max(width, length) * .5f, margin = .3f;
            float ropeHalf = tightrope.fallDistance + .6f;
            float tunnelHalf = Mathf.Max(.8f, prettyTunnel.FloorHalfWidth - prettyTunnel.MaxLipCurl * .25f - width * .5f - .25f);
            float doorHalf = Mathf.Max(.2f, doorWidth * .5f - width * .5f - .15f);
            float ropeCamHeight = floor + height * 1.35f, ropeCamBack = length * .5f + 8;
            float tunnelCamHeight = floor + Mathf.Min(height * 1.05f, doorHeight - 1f);

            CircusPath.Region Rope(string name, float halfX, float zMin, float zMax, float maxYaw, float side = 0) => new CircusPath.Region
            {
                name = name, kind = CircusPath.Kind.Area, center = new Vector2(0, (zMin + zMax) * .5f), halfSize = new Vector2(halfX, (zMax - zMin) * .5f),
                maxYaw = maxYaw, camera = CircusPath.CameraMode.Axis, cameraBack = ropeCamBack, cameraHeight = ropeCamHeight,
                lookAhead = 10, lookHeight = height * .3f, sideFollow = side, fieldOfView = 55,
            };
            CircusPath.Region Open(string name, float x0, float x1, float z0, float z1) => new CircusPath.Region
            {
                name = name, kind = CircusPath.Kind.Area, center = new Vector2((x0 + x1) * .5f, (z0 + z1) * .5f),
                halfSize = new Vector2((x1 - x0) * .5f - half - margin, (z1 - z0) * .5f - half - margin),
                maxYaw = 180, camera = CircusPath.CameraMode.Chase, cameraBack = length * .5f + 8.5f, cameraHeight = floor + height * 1.25f,
                lookAhead = 8, lookHeight = height * .4f, fieldOfView = 55,
            };
            CircusPath.Region Tube(string name, Route route, float inside) => new CircusPath.Region
            {
                name = name, kind = CircusPath.Kind.Route, points = route.points.ToArray(), halfWidth = inside, doorHalfWidth = doorHalf,
                tunnelSpan = new Vector2(route.tunnelStart, route.tunnelEnd), doorBlend = 5, autoAlign = 25, maxYaw = 40,
                camera = CircusPath.CameraMode.Route, cameraBack = length * .5f + 6.5f, cameraHeight = tunnelCamHeight,
                lookAhead = 6, lookHeight = height * .5f, sideFollow = .3f, fieldOfView = 55,
            };

            var path = course.AddComponent<CircusPath>();
            path.travelRoot = travel;
            path.regions = new[]
            {
                Rope("Start platform", StartHalfWidth - half - margin, StartBack + half + margin, RopeStart - 3, 180),
                Rope("Rope approach", .4f, RopeStart - 3.5f, RopeStart + .5f, 30),
                Rope("Tightrope", ropeHalf, RopeStart - .5f, RopeEnd + .5f, 180),
                Rope("Far landing", ropeHalf, RopeEnd - .5f, RopeEnd + 3, 180),
                Rope("Far platform", FarHalfWidth - half - margin, RopeEnd + 1, BackdropFront - half - margin, 180, .4f),
                // Tunnels before the open areas: just outside a doorway, the tunnel's camera carries the
                // elephant out before the open-area camera takes over.
                Tube("Pretty tunnel", pretty, Mathf.Min(1.6f, tunnelHalf)),
                Tube("Nasty tunnel", nasty, Mathf.Min(1.3f, tunnelHalf - .4f)),
                Tube("Nasty connector", connector, Mathf.Min(1.3f, tunnelHalf - .4f)),
                Open("End of the World", -AreaOuterX, -AreaInnerX, AreaEdgeZ, AreaFarZ),
                Open("Garden (placeholder)", AreaInnerX, AreaOuterX, AreaEdgeZ, AreaFarZ),
            };
            var funnels = new List<CircusPath.Funnel>
            {
                new CircusPath.Funnel { name = "Onto the rope", origin = new Vector2(0, RopeStart - 7), heading = 0, length = 7, halfWidth = 5 },
                new CircusPath.Funnel { name = "Back onto the rope", origin = new Vector2(0, RopeEnd + 6), heading = 180, length = 6, halfWidth = 4 },
            };
            foreach (var (name, route) in new[] { ("pretty tunnel", pretty), ("nasty tunnel", nasty), ("nasty connector", connector) })
            {
                Vector2 a = route.points[0], a2 = route.points[1], b = route.points[^1], b2 = route.points[^2];
                Vector2 ta = (a2 - a).normalized, tb = (b - b2).normalized;
                funnels.Add(new CircusPath.Funnel { name = "Into the " + name, origin = a - ta * 6, heading = CircusPath.Heading(ta), length = 6, halfWidth = 4 });
                funnels.Add(new CircusPath.Funnel { name = "Back into the " + name, origin = b + tb * 6, heading = CircusPath.Heading(-tb), length = 6, halfWidth = 4 });
            }
            path.funnels = funnels.ToArray();
            path.obstacles = obstacles.ToArray();
            // Keep the chase camera in front of the paper walls that hold the tunnel mouths.
            Array.Find(path.regions, r => r.name == "End of the World").cameraBounds =
                Rect.MinMaxRect(VoidWestX, AreaEdgeZ + .6f, -AreaInnerX - .6f, VoidNorthZ);
            path.Prepare();

            var director = course.AddComponent<CircusCamera>();
            director.path = path;
            director.travelRoot = travel;
            director.targetCamera = camera;
            tightrope.director = director;
            var tilt = course.AddComponent<TightropeCamera>();
            tilt.tightrope = tightrope;
            tilt.director = director;
            tilt.lookHeight = height * .5f;

            BuildLights(c, travel, camera, floor, ring, height);

            float previousRadius = locomotion.stageRadius;
            bool previousFollow = locomotion.followElephant;
            locomotion.stageRadius = 0;
            locomotion.followElephant = false;
            EditorUtility.SetDirty(locomotion);
            if (camera)
            {
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 300;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.025f, .01f, .008f);
                director.Snap();
                EditorUtility.SetDirty(camera);
            }

            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (light.type == LightType.Directional)
                {
                    light.enabled = false; // inside the tent: lit by spots and bulbs
                    EditorUtility.SetDirty(light);
                }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.2f, .1f, .065f);
            RenderSettings.ambientEquatorColor = new Color(.14f, .07f, .045f);
            RenderSettings.ambientGroundColor = new Color(.06f, .03f, .02f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.045f, .018f, .012f);
            RenderSettings.fogStartDistance = 45;
            RenderSettings.fogEndDistance = 140;
            RenderSettings.skybox = null;

            // The look changes with where the elephant is: the dark tent by default, white paper and
            // white fog in the End of the World.
            var atmosphere = course.AddComponent<CircusAtmosphere>();
            atmosphere.travelRoot = travel;
            atmosphere.targetCamera = camera;
            atmosphere.defaultLook = new CircusAtmosphere.Look
            {
                fog = RenderSettings.fogColor, fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance,
                ambientSky = RenderSettings.ambientSkyColor, ambientEquator = RenderSettings.ambientEquatorColor,
                ambientGround = RenderSettings.ambientGroundColor, background = new Color(.025f, .01f, .008f),
            };
            atmosphere.zones = new[]
            {
                new CircusAtmosphere.Zone
                {
                    name = "End of the World", area = WorldRect, blend = 14,
                    look = new CircusAtmosphere.Look
                    {
                        fog = Color.white, fogStart = 5, fogEnd = 70,
                        ambientSky = new Color(.92f, .92f, .94f), ambientEquator = new Color(.8f, .8f, .82f),
                        ambientGround = new Color(.66f, .66f, .66f), background = Color.white,
                    },
                },
            };

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"ABA_CIRCUS_OK {scene.path} | elephant {height:F2} h x {width:F2} w x {length:F2} l | rope {RopeEnd - RopeStart} long, " +
                      $"{Drop} above the ring | doors {doorWidth:F1} x {doorHeight:F1} | tunnels pretty {pretty.Length:F1}, nasty {nasty.Length:F1}, " +
                      $"connector {connector.Length:F1} | tunnel half-width {tunnelHalf:F2} | stageRadius {previousRadius} -> 0, followElephant {previousFollow} -> false (this scene only)");
        }

        // ------------------------------------------------------------------ routes

        /// <summary>A walkable centre line, with the part that runs inside a tunnel.</summary>
        class Route
        {
            public readonly List<Vector2> points = new List<Vector2>();
            public float tunnelStart, tunnelEnd;
            public float Length => Distance(points.Count - 1);

            public float Distance(int index)
            {
                float d = 0;
                for (int i = 1; i <= index; i++) d += Vector2.Distance(points[i], points[i - 1]);
                return d;
            }

            public void Add(Vector2 p)
            {
                if (points.Count == 0 || Vector2.Distance(points[^1], p) > .01f) points.Add(p);
            }

            /// <summary>Point and direction at a distance along the line.</summary>
            public (Vector2 point, Vector2 tangent) Sample(float s)
            {
                float d = 0;
                for (int i = 1; i < points.Count; i++)
                {
                    float len = Vector2.Distance(points[i], points[i - 1]);
                    if (d + len >= s || i == points.Count - 1)
                    {
                        Vector2 t = (points[i] - points[i - 1]) / Mathf.Max(1e-5f, len);
                        return (points[i - 1] + t * (s - d), t);
                    }
                    d += len;
                }
                return (points[0], Vector2.up);
            }
        }

        /// <summary>Platform doorway → S-curve out to one side → into that area. side -1 = left (pretty), +1 = right (nasty).</summary>
        static Route BranchRoute(int side)
        {
            var r = new Route();
            float x0 = side * DoorX, x1 = side * BranchX;
            r.Add(new Vector2(x0, RopeEnd + 5));
            r.Add(new Vector2(x0, BackdropFront));
            r.Add(new Vector2(x0, BackdropBack));
            r.tunnelStart = r.Length;
            Vector2 p0 = new Vector2(x0, BackdropBack), p1 = new Vector2(x0, BackdropBack + 11),
                    p2 = new Vector2(x1, AreaEdgeZ - FacadeDepth - 12), p3 = new Vector2(x1, AreaEdgeZ - FacadeDepth);
            const int steps = 48;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps, u = 1 - t;
                r.Add(u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3);
            }
            r.tunnelEnd = r.Length;
            r.Add(new Vector2(x1, AreaEdgeZ));
            r.Add(new Vector2(x1, AreaEdgeZ + 7));
            return r;
        }

        /// <summary>Straight across from the End of the World to the garden.</summary>
        static Route ConnectorRoute()
        {
            var r = new Route();
            r.Add(new Vector2(-AreaInnerX - 7, ConnectorZ));
            r.Add(new Vector2(-AreaInnerX, ConnectorZ));
            r.Add(new Vector2(-AreaInnerX + FacadeDepth, ConnectorZ));
            r.tunnelStart = r.Length;
            float x0 = -AreaInnerX + FacadeDepth, x1 = AreaInnerX - FacadeDepth;
            for (int i = 1; i <= 12; i++) r.Add(new Vector2(Mathf.Lerp(x0, x1, i / 12f), ConnectorZ));
            r.tunnelEnd = r.Length;
            r.Add(new Vector2(AreaInnerX, ConnectorZ));
            r.Add(new Vector2(AreaInnerX + 7, ConnectorZ));
            return r;
        }

        // ------------------------------------------------------------------ tent, platforms, rigging

        static void BuildTent(Transform course, float ring, Materials m)
        {
            var go = new GameObject("Big Top");
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3(0, ring, 0);
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { m.canvas, m.stands, m.sawdust, m.curb, m.ringFloor, m.bulb };
            var tent = go.AddComponent<CircusTent>();
            tent.ringZ = (RopeStart + RopeEnd) * .5f;
            tent.cutZ = BackdropBack - .2f;
            tent.Rebuild();

            // King pole at the near end of the ridge (the far end is closed by the backdrop).
            float z = tent.zStart;
            Prop("King Pole", PrimitiveType.Cylinder, course, new Vector3(0, ring + tent.peakHeight * .5f, z), new Vector3(.9f, tent.peakHeight * .5f, .9f), m.redPaint);
            for (float y = 6; y < tent.peakHeight - 2; y += 8)
                Prop("Pole Band", PrimitiveType.Cylinder, course, new Vector3(0, ring + y, z), new Vector3(1.05f, .25f, 1.05f), m.gold);
            Prop("Pole Cap", PrimitiveType.Sphere, course, new Vector3(0, ring + tent.peakHeight + .4f, z), Vector3.one * 1.6f, m.gold);
        }

        static void BuildPlatforms(Transform course, float floor, float ring, Materials m)
        {
            // Start platform: rails on the sides and back; the front is open to the rope.
            Platform(course, "Start Platform", -StartHalfWidth, StartHalfWidth, StartBack, RopeStart, floor, ring, m);
            Rail(course, new Vector3(-StartHalfWidth + .2f, floor, StartBack + .2f), new Vector3(-StartHalfWidth + .2f, floor, RopeStart - .4f), m);
            Rail(course, new Vector3(StartHalfWidth - .2f, floor, StartBack + .2f), new Vector3(StartHalfWidth - .2f, floor, RopeStart - .4f), m);
            Rail(course, new Vector3(-StartHalfWidth + .2f, floor, StartBack + .2f), new Vector3(StartHalfWidth - .2f, floor, StartBack + .2f), m);
            Prop("Start Star", PrimitiveType.Cylinder, course, new Vector3(0, floor - .9f, RopeStart + .02f), new Vector3(1.2f, .02f, 1.2f), m.gold, new Vector3(90, 0, 0));

            // Far platform: runs up to the backdrop. Rails on the sides; the rope edge is open in the middle.
            Platform(course, "Far Platform", -FarHalfWidth, FarHalfWidth, RopeEnd, BackdropFront, floor, ring, m);
            Rail(course, new Vector3(-FarHalfWidth + .2f, floor, RopeEnd + .4f), new Vector3(-FarHalfWidth + .2f, floor, BackdropFront - .3f), m);
            Rail(course, new Vector3(FarHalfWidth - .2f, floor, RopeEnd + .4f), new Vector3(FarHalfWidth - .2f, floor, BackdropFront - .3f), m);
            Rail(course, new Vector3(-FarHalfWidth + .2f, floor, RopeEnd + .4f), new Vector3(-2.2f, floor, RopeEnd + .4f), m);
            Rail(course, new Vector3(2.2f, floor, RopeEnd + .4f), new Vector3(FarHalfWidth - .2f, floor, RopeEnd + .4f), m);
        }

        static void Platform(Transform course, string name, float x0, float x1, float z0, float z1, float floor, float ring, Materials m)
        {
            var t = new GameObject(name).transform;
            t.SetParent(course, false);
            float cx = (x0 + x1) * .5f, cz = (z0 + z1) * .5f, w = x1 - x0, d = z1 - z0;
            Prop("Deck", PrimitiveType.Cube, t, new Vector3(cx, floor - .3f, cz), new Vector3(w, .6f, d), m.planks);
            Prop("Deck Trim", PrimitiveType.Cube, t, new Vector3(cx, floor - .75f, cz), new Vector3(w + .3f, .3f, d + .3f), m.gold);
            // Scaffold tower down to the ring floor.
            float legTop = floor - .9f, legHeight = legTop - ring;
            float lx = w * .5f - .6f, lz = d * .5f - .6f;
            var corners = new[] { new Vector2(-lx, -lz), new Vector2(lx, -lz), new Vector2(lx, lz), new Vector2(-lx, lz) };
            foreach (var p in corners)
                Prop("Leg", PrimitiveType.Cylinder, t, new Vector3(cx + p.x, ring + legHeight * .5f, cz + p.y), new Vector3(.45f, legHeight * .5f, .45f), m.iron);
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                for (float y = 0; y < legHeight - 1; y += 4)
                {
                    float top = Mathf.Min(legHeight, y + 4);
                    Strut(t, new Vector3(cx + a.x, ring + y, cz + a.y), new Vector3(cx + b.x, ring + top, cz + b.y), .1f, m.iron);
                    Strut(t, new Vector3(cx + b.x, ring + y, cz + b.y), new Vector3(cx + a.x, ring + top, cz + a.y), .1f, m.iron);
                    Strut(t, new Vector3(cx + a.x, ring + top, cz + a.y), new Vector3(cx + b.x, ring + top, cz + b.y), .12f, m.iron);
                }
            }
            // A ladder up the near leg.
            Vector3 l = new Vector3(cx - lx + .8f, ring, cz - lz - .2f);
            Strut(t, l, l + Vector3.up * legHeight, .08f, m.iron);
            Strut(t, l + Vector3.right * .9f, l + Vector3.right * .9f + Vector3.up * legHeight, .08f, m.iron);
            for (float y = .5f; y < legHeight; y += .7f)
                Strut(t, l + Vector3.up * y, l + Vector3.up * y + Vector3.right * .9f, .05f, m.iron);
        }

        static void Rail(Transform course, Vector3 a, Vector3 b, Materials m)
        {
            float length = Vector3.Distance(a, b);
            int posts = Mathf.Max(1, Mathf.RoundToInt(length / 2));
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / posts);
                Prop("Rail Post", PrimitiveType.Cylinder, course, p + Vector3.up * .7f, new Vector3(.12f, .7f, .12f), m.gold);
            }
            Strut(course, a + Vector3.up * 1.4f, b + Vector3.up * 1.4f, .1f, m.gold);
            Strut(course, a + Vector3.up * .7f, b + Vector3.up * .7f, .06f, m.redPaint);
        }

        static void BuildRing(Transform course, float ring, Materials m)
        {
            float z = (RopeStart + RopeEnd) * .5f;
            var drums = new[] { new Vector3(-4.5f, 0, z - 3), new Vector3(3.8f, 0, z + 2.5f), new Vector3(.5f, 0, z + 6.5f) };
            foreach (var d in drums)
            {
                Prop("Drum", PrimitiveType.Cylinder, course, new Vector3(d.x, ring + 1.1f, d.z), new Vector3(2.4f, 1.1f, 2.4f), m.drum);
                Prop("Drum Top", PrimitiveType.Cylinder, course, new Vector3(d.x, ring + 2.22f, d.z), new Vector3(2.5f, .03f, 2.5f), m.gold);
            }
            Prop("Ball", PrimitiveType.Sphere, course, new Vector3(-1.5f, ring + 1.2f, z + 1.5f), Vector3.one * 2.4f, m.blueBall);
            Prop("Pedestal", PrimitiveType.Cylinder, course, new Vector3(4.2f, ring + .6f, z - 5.5f), new Vector3(1.6f, .6f, 1.6f), m.drum);

            BuildRingOrnaments(course, ring, m);
        }

        static void BuildRingOrnaments(Transform course, float ring, Materials m)
        {
            float z = (RopeStart + RopeEnd) * .5f;
            for (int ornament = 0; ornament < 16; ornament++)
            {
                float angle = ornament * Mathf.PI * 2 / 16;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 position = new Vector3(0, ring + .78f, z) + radial * 9.25f;
                Prop("Ring Gold Rosette", PrimitiveType.Cylinder, course, position,
                    new Vector3(.38f, .045f, .38f), m.gold);
                Prop("Ring Jewel", PrimitiveType.Sphere, course, position + Vector3.up * .1f,
                    Vector3.one * .16f, ornament % 2 == 0 ? m.redPaint : m.blueBall);
            }
        }

        static void BuildCannons(Transform course, float floor, float ring, Transform travel, float elephantHeight, Materials m)
        {
            const int rows = 3;
            var pivots = new Transform[rows * 2];
            var muzzles = new Transform[pivots.Length];
            var salutes = new GameObject("Side Salutes");
            salutes.transform.SetParent(course, false);

            for (int row = 0; row < rows; row++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var carriage = new GameObject(side < 0 ? "Left Salute Cannon" : "Right Salute Cannon").transform;
                    carriage.SetParent(salutes.transform, false);
                    float platformY = floor - 2.8f;
                    carriage.localPosition = new Vector3(side * 8.2f, platformY, 12f + row * 12f);
                    carriage.localRotation = Quaternion.Euler(0, -side * 60f, 0);

                    Prop("Red Velvet Podium", PrimitiveType.Cylinder, carriage,
                        new Vector3(0, -.6f, 0), new Vector3(3.1f, .55f, 3.1f), m.drum);
                    Prop("Brass Podium Trim", PrimitiveType.Cylinder, carriage,
                        new Vector3(0, -.085f, 0), new Vector3(3.22f, .08f, 3.22f), m.gold);
                    float legLength = platformY - ring - 1f;
                    Strut(carriage, Vector3.down, Vector3.down * (legLength + 1f), .48f, m.oldWood);
                    for (int brace = -1; brace <= 1; brace += 2)
                    {
                        Strut(carriage, new Vector3(brace * 1.28f, -.95f, 0),
                            new Vector3(brace * .16f, -4.5f, 0), .18f, m.oldWood);
                        Strut(carriage, new Vector3(0, -.95f, brace * 1.28f),
                            new Vector3(0, -4.5f, brace * .16f), .18f, m.oldWood);
                    }

                    Prop("Carriage", PrimitiveType.Cube, carriage, new Vector3(0, .45f, 0),
                        new Vector3(1.1f, .45f, 1.55f), m.oldWood);
                    for (int wheelSide = -1; wheelSide <= 1; wheelSide += 2)
                    {
                        var wheel = new GameObject("Spoked Wheel").transform;
                        wheel.SetParent(carriage, false);
                        wheel.localPosition = new Vector3(wheelSide * .67f, .49f, -.24f);
                        wheel.localRotation = Quaternion.Euler(0, 0, 90);
                        Prop("Wheel Rim", PrimitiveType.Cylinder, wheel, Vector3.zero,
                            new Vector3(.98f, .095f, .98f), m.redPaint);
                        Prop("Wheel Inset", PrimitiveType.Cylinder, wheel, new Vector3(0, -wheelSide * .1f, 0),
                            new Vector3(.81f, .012f, .81f), m.iron);
                        for (int spoke = 0; spoke < 6; spoke++)
                        {
                            float angle = spoke * Mathf.PI / 3f;
                            Vector3 edge = new Vector3(Mathf.Sin(angle) * .43f, -wheelSide * .119f, Mathf.Cos(angle) * .43f);
                            Strut(wheel, new Vector3(0, edge.y, 0), edge, .075f, m.redPaint);
                        }
                        Prop("Wheel Hub", PrimitiveType.Sphere, wheel, new Vector3(0, -wheelSide * .15f, 0),
                            Vector3.one * .23f, m.gold);
                    }

                    var pivot = new GameObject("Elevating Barrel").transform;
                    pivot.SetParent(carriage, false);
                    pivot.localPosition = new Vector3(0, .88f, -.16f);
                    pivot.localRotation = Quaternion.Euler(-34, 0, 0);
                    Prop("Rounded Breech", PrimitiveType.Sphere, pivot, Vector3.zero,
                        new Vector3(.65f, .65f, .72f), m.redPaint);
                    Prop("Barrel", PrimitiveType.Cylinder, pivot, new Vector3(0, 0, .82f),
                        new Vector3(.59f, 1f, .59f), m.redPaint, new Vector3(90, 0, 0));
                    foreach (float band in new[] { .32f, 1.32f })
                        Prop("Brass Barrel Band", PrimitiveType.Cylinder, pivot, new Vector3(0, 0, band),
                            new Vector3(.65f, .06f, .65f), m.gold, new Vector3(90, 0, 0));
                    Prop("Flared Brass Muzzle", PrimitiveType.Cylinder, pivot, new Vector3(0, 0, 1.76f),
                        new Vector3(.89f, .12f, .89f), m.gold, new Vector3(90, 0, 0));
                    Prop("Dark Muzzle Opening", PrimitiveType.Cylinder, pivot, new Vector3(0, 0, 1.88f),
                        new Vector3(.67f, .009f, .67f), m.iron, new Vector3(90, 0, 0));

                    var muzzle = new GameObject("Muzzle").transform;
                    muzzle.SetParent(pivot, false);
                    muzzle.localPosition = new Vector3(0, 0, 1.94f);
                    int index = row * 2 + (side + 1) / 2;
                    pivots[index] = pivot;
                    muzzles[index] = muzzle;
                }
            }

            var paper = new GameObject("Salute Confetti");
            paper.transform.SetParent(salutes.transform, false);
            var confetti = paper.AddComponent<ParticleSystem>();
            var main = confetti.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = CircusCannonBarrage.GravityScale;
            main.maxParticles = 160;
            var emission = confetti.emission;
            emission.enabled = false;
            var shape = confetti.shape;
            shape.enabled = false;
            var renderer = paper.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = m.confetti;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var barrage = salutes.AddComponent<CircusCannonBarrage>();
            barrage.target = travel;
            barrage.aimPivots = pivots;
            barrage.muzzles = muzzles;
            barrage.confetti = confetti;
            barrage.targetHeight = elephantHeight * .7f;
        }

        static void BuildRigging(Transform course, float floor, float ring, Materials m)
        {
            Prop("Rope Bracket", PrimitiveType.Cube, course, new Vector3(0, floor - .3f, RopeStart + .05f), new Vector3(.8f, .7f, .25f), m.iron);
            Prop("Rope Bracket", PrimitiveType.Cube, course, new Vector3(0, floor - .3f, RopeEnd - .05f), new Vector3(.8f, .7f, .25f), m.iron);
            foreach (int side in new[] { -1, 1 })
                Strut(course, new Vector3(side * StartHalfWidth, floor - .6f, StartBack), new Vector3(side * (StartHalfWidth + 7), ring, StartBack - 6), .05f, m.rope);

            // Streamer lines either side of the rope, on poles at the platform corners.
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 5.5f, top = floor + 7.6f;
                Prop("Streamer Pole", PrimitiveType.Cylinder, course, new Vector3(x, floor + 3.8f, RopeStart - .5f), new Vector3(.18f, 3.8f, .18f), m.gold);
                Prop("Streamer Pole", PrimitiveType.Cylinder, course, new Vector3(x, floor + 3.8f, RopeEnd + .5f), new Vector3(.18f, 3.8f, .18f), m.gold);
                Prop("Pole Ball", PrimitiveType.Sphere, course, new Vector3(x, top + .1f, RopeStart - .5f), Vector3.one * .45f, m.gold);
                Prop("Pole Ball", PrimitiveType.Sphere, course, new Vector3(x, top + .1f, RopeEnd + .5f), Vector3.one * .45f, m.gold);
                Strut(course, new Vector3(x, floor + 7.05f, RopeStart - .5f), new Vector3(x, floor + 7.05f, RopeEnd + .5f), .04f, m.rope);
            }

            // Trapezes hanging either side, high up.
            foreach (var p in new[] { new Vector3(-13, 0, 18), new Vector3(12, 0, 31) })
            {
                float barY = floor + 4.5f, top = ring + 38;
                Strut(course, new Vector3(p.x - 1.2f, barY, p.z), new Vector3(p.x - 1.2f, top, p.z), .04f, m.rope);
                Strut(course, new Vector3(p.x + 1.2f, barY, p.z), new Vector3(p.x + 1.2f, top, p.z), .04f, m.rope);
                Strut(course, new Vector3(p.x - 1.3f, barY, p.z), new Vector3(p.x + 1.3f, barY, p.z), .09f, m.gold);
            }

            BuildPennants(course, floor, m);
            BuildAisleLights(course, floor, m);
        }

        static void BuildPennants(Transform course, float floor, Materials m)
        {
            const int rows = 3, flagsPerRow = 20, stringSegments = 16;
            Material[] materials = { m.redPaint, m.gold, m.ringTeal };
            var bunting = new GameObject("Overhead Pennants");
            bunting.transform.SetParent(course, false);
            var vertices = new List<Vector3>(rows * flagsPerRow * 6);
            var submeshes = new List<int>[materials.Length];
            for (int i = 0; i < submeshes.Length; i++) submeshes[i] = new List<int>();

            void AddFlag(Vector3 left, Vector3 right, Vector3 tip, int materialIndex)
            {
                var triangles = submeshes[materialIndex];
                int front = vertices.Count;
                vertices.Add(left);
                vertices.Add(right);
                vertices.Add(tip);
                triangles.Add(front);
                triangles.Add(front + 1);
                triangles.Add(front + 2);

                int back = vertices.Count;
                vertices.Add(left);
                vertices.Add(right);
                vertices.Add(tip);
                triangles.Add(back + 2);
                triangles.Add(back + 1);
                triangles.Add(back);
            }

            for (int row = 0; row < rows; row++)
            {
                float z = 9 + row * 14;
                Vector3 LinePoint(float t) => new Vector3(-16 + 32 * t,
                    floor + 8.7f - Mathf.Sin(t * Mathf.PI) * 1.7f, z);

                for (int segment = 0; segment < stringSegments; segment++)
                    Strut(bunting.transform, LinePoint(segment / (float)stringSegments),
                        LinePoint((segment + 1f) / stringSegments), .035f, m.rope);

                for (int flag = 0; flag < flagsPerRow; flag++)
                {
                    float start = (flag + .12f) / flagsPerRow;
                    float end = (flag + .88f) / flagsPerRow;
                    Vector3 left = LinePoint(start), right = LinePoint(end);
                    Vector3 tip = LinePoint((start + end) * .5f) + Vector3.down * 1.05f;
                    AddFlag(left, right, tip, (flag + row) % materials.Length);
                }
            }

            var mesh = new Mesh { name = "Big Top Pennants", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = submeshes.Length;
            for (int i = 0; i < submeshes.Length; i++) mesh.SetTriangles(submeshes[i], i);
            mesh.RecalculateNormals();

            bunting.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = bunting.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildAisleLights(Transform course, float floor, Materials m)
        {
            var lights = new GameObject("Amber Aisle Garlands").transform;
            lights.SetParent(course, false);
            foreach (int side in new[] { -1, 1 })
            {
                for (int swag = 0; swag < 5; swag++)
                {
                    Vector3 CablePoint(float t) => new Vector3(side * 12.4f,
                        floor + 5.4f - Mathf.Sin(t * Mathf.PI) * 1.15f, 2f + 10f * (swag + t));
                    const int segments = 8;
                    Vector3 previous = CablePoint(0);
                    for (int segment = 1; segment <= segments; segment++)
                    {
                        Vector3 next = CablePoint(segment / (float)segments);
                        Strut(lights, previous, next, .038f, m.rope);
                        Vector3 socket = (previous + next) * .5f;
                        Prop("Brass Socket", PrimitiveType.Cylinder, lights, socket + Vector3.down * .05f,
                            new Vector3(.17f, .075f, .17f), m.gold);
                        Prop("Amber Bulb", PrimitiveType.Sphere, lights, socket + Vector3.down * .22f,
                            new Vector3(.22f, .3f, .22f), m.bulb);
                        previous = next;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ backdrop and doors

        static void BuildBackdrop(Transform course, float floor, float ring, Materials m)
        {
            var t = new GameObject("Backdrop").transform;
            t.SetParent(course, false);
            float z = (BackdropFront + BackdropBack) * .5f, depth = BackdropBack - BackdropFront;
            float bottom = ring - 1, top = ring + 44, hw = doorWidth * .5f;
            // Velvet wall in pieces around the two doorways.
            void Piece(float x0, float x1, float y0, float y1) =>
                Prop("Curtain", PrimitiveType.Cube, t, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z), new Vector3(x1 - x0, y1 - y0, depth), m.velvet);
            Piece(-BackdropHalfWidth, -DoorX - hw, bottom, top);
            Piece(-DoorX + hw, DoorX - hw, bottom, top);
            Piece(DoorX + hw, BackdropHalfWidth, bottom, top);
            foreach (float x in new[] { -DoorX, DoorX })
            {
                Piece(x - hw, x + hw, bottom, floor);
                Piece(x - hw, x + hw, floor + doorHeight, top);
            }
            // Gold trims along the curtain.
            float front = BackdropFront - .08f;
            Prop("Trim", PrimitiveType.Cube, t, new Vector3(0, floor - .25f, front), new Vector3(BackdropHalfWidth * 2, .3f, .2f), m.gold);
            Prop("Trim", PrimitiveType.Cube, t, new Vector3(0, floor + doorHeight + 3.9f, front), new Vector3(BackdropHalfWidth * 2, .22f, .2f), m.gold);
            Prop("Trim", PrimitiveType.Cube, t, new Vector3(0, floor + doorHeight + 4.4f, front), new Vector3(BackdropHalfWidth * 2, .1f, .2f), m.gold);

            PrettyDoor(t, new Vector3(-DoorX, floor, BackdropFront), m);
            NastyDoor(t, new Vector3(DoorX, floor, BackdropFront), m);
        }

        static void PrettyDoor(Transform parent, Vector3 sill, Materials m)
        {
            var t = new GameObject("Pretty Door").transform;
            t.SetParent(parent, false);
            t.localPosition = sill;
            float hw = doorWidth * .5f, h = doorHeight;
            Prop("Jamb", PrimitiveType.Cube, t, new Vector3(-hw - .22f, h * .5f, -.15f), new Vector3(.44f, h + .2f, .5f), m.gold);
            Prop("Jamb", PrimitiveType.Cube, t, new Vector3(hw + .22f, h * .5f, -.15f), new Vector3(.44f, h + .2f, .5f), m.gold);
            Prop("Lintel", PrimitiveType.Cube, t, new Vector3(0, h + .22f, -.15f), new Vector3(doorWidth + .9f, .44f, .5f), m.gold);
            // A round glowing window above the door, ringed in gold, with little gold studs around it.
            Prop("Moon Window Rim", PrimitiveType.Cylinder, t, new Vector3(0, h + 1.9f, -.06f), new Vector3(2.7f, .06f, 2.7f), m.gold, new Vector3(90, 0, 0));
            Prop("Moon Window", PrimitiveType.Cylinder, t, new Vector3(0, h + 1.9f, -.13f), new Vector3(2.3f, .04f, 2.3f), m.pinkGlow, new Vector3(90, 0, 0));
            for (int i = 0; i < 9; i++)
            {
                float a = Mathf.PI * (i / 8f);
                Prop("Stud", PrimitiveType.Sphere, t, new Vector3(Mathf.Cos(a) * 1.9f, h + 1.9f + Mathf.Sin(a) * 1.9f, -.2f), Vector3.one * .22f, m.gold);
            }
            PointLight("Pretty Door Glow", t, new Vector3(0, h * .6f, -1.6f), new Color(1f, .55f, .85f), 14, 9);
        }

        static void NastyDoor(Transform parent, Vector3 sill, Materials m)
        {
            var t = new GameObject("Nasty Door").transform;
            t.SetParent(parent, false);
            t.localPosition = sill;
            float hw = doorWidth * .5f, h = doorHeight;
            var random = new Random(3);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            // Splintered boards for a frame, at odd angles and heights.
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                    Prop("Board", PrimitiveType.Cube, t, new Vector3(side * (hw + .2f + i * .28f), R(h * .45f, h * .55f), -.12f - i * .03f),
                        new Vector3(.3f, R(h * .8f, h * 1.15f), .12f), m.oldWood, new Vector3(0, 0, R(-6, 6)));
            for (int i = 0; i < 3; i++)
                Prop("Board", PrimitiveType.Cube, t, new Vector3(R(-.4f, .4f), h + .2f + i * .3f, -.14f),
                    new Vector3(doorWidth + R(.4f, 1.6f), .26f, .12f), m.oldWood, new Vector3(0, 0, R(-7, 7)));
            // Boards nailed across the top corners (above the elephant).
            Prop("Corner Board", PrimitiveType.Cube, t, new Vector3(-hw + .55f, h - .55f, -.2f), new Vector3(1.8f, .24f, .1f), m.oldWood, new Vector3(0, 0, -42));
            Prop("Corner Board", PrimitiveType.Cube, t, new Vector3(hw - .55f, h - .55f, -.2f), new Vector3(1.8f, .24f, .1f), m.oldWood, new Vector3(0, 0, 40));
            // A torn rag hanging beside the opening, and a cobweb in the top corner.
            Prop("Rag", PrimitiveType.Cube, t, new Vector3(hw + 1.3f, h * .62f, -.3f), new Vector3(.8f, 2.6f, .03f), m.rag, new Vector3(0, 0, 4));
            Cobweb(t, new Vector3(-hw - .1f, h + .1f, -.25f), new Vector3(1, -1, 0), 1.4f, m.web);
            PointLight("Nasty Door Glow", t, new Vector3(0, h * .4f, 1.5f), new Color(.65f, .75f, .3f), 6, 7);
        }

        // ------------------------------------------------------------------ tunnels

        static DreamTunnel BuildTunnel(Transform course, string name, Route route, float floor, float width, float length, float height,
            Transform travel, Material material, bool nasty)
        {
            var (start, tangent) = route.Sample(route.tunnelStart);
            float yaw = CircusPath.Heading(tangent);
            var go = new GameObject(name);
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3(start.x, 0, start.y);
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var tunnel = go.AddComponent<DreamTunnel>();
            tunnel.floorHeight = floor;
            tunnel.radius = Mathf.Max(3.6f, height * 1.15f);
            tunnel.centerHeight = floor + Mathf.Max(1.6f, height * .72f);
            tunnel.backLength = 1;
            tunnel.closeLength = 0;
            tunnel.frontPadding = 0;
            tunnel.endOpeningHalfWidth = doorWidth * .5f + .35f;
            tunnel.endOpeningHeight = doorHeight + .35f;
            tunnel.endBlendLength = 5;
            if (nasty)
            {
                tunnel.seed = name.Length * 13 + 5;
                tunnel.tear = .9f;
                tunnel.drift = .8f;
                tunnel.twist = 1.3f;
                tunnel.lipInset = .3f;
                tunnel.layerSpacing = .75f;
            }
            float reach = tunnel.layerSpacing * tunnel.layerOverlap;
            float tunnelLength = route.tunnelEnd - route.tunnelStart;
            tunnel.frontLength = tunnelLength - tunnel.backLength - reach;
            // Bend the tunnel along the route (in the tunnel's own space; local z = 0 sits backLength in).
            var bend = new List<Vector2>();
            Quaternion inverse = Quaternion.Inverse(go.transform.localRotation);
            for (float s = route.tunnelStart; s <= route.tunnelEnd + .01f; s += .5f)
            {
                var (p, _) = route.Sample(s);
                Vector3 q = inverse * new Vector3(p.x - start.x, 0, p.y - start.y);
                bend.Add(new Vector2(q.x, q.z));
            }
            tunnel.bendPath = bend.ToArray();
            tunnel.bendStart = tunnel.backLength;
            tunnel.contactShadowTarget = travel;
            tunnel.contactShadowRadius = Mathf.Max(width, length) * .55f;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            tunnel.Rebuild();
            return tunnel;
        }

        /// <summary>Course-space point in a route's frame: distance along, sideways (right +), height.</summary>
        static Vector3 Along(Route route, float s, float side, float y)
        {
            var (p, t) = route.Sample(s);
            Vector2 right = CircusPath.Right(t);
            Vector2 q = p + right * side;
            return new Vector3(q.x, y, q.y);
        }

        static void DressPretty(Transform course, Route route, float floor, float center)
        {
            var t = new GameObject("Pretty Tunnel Lights").transform;
            t.SetParent(course, false);
            int i = 0;
            for (float s = route.tunnelStart + 5; s < route.tunnelEnd - 3; s += 8, i++)
                PointLight("Pink Glow", t, Along(route, s, i % 2 == 0 ? -2 : 2, center + 2), new Color(1f, .5f, .85f), 9, 9);
        }

        static void DressNasty(Transform course, string name, Route route, float floor, float center, int seed, Materials m)
        {
            var t = new GameObject(name).transform;
            t.SetParent(course, false);
            var random = new Random(seed);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            float s0 = route.tunnelStart, s1 = route.tunnelEnd;
            Vector3 Wall(float s, float degrees, float radius)
            {
                float a = degrees * Mathf.Deg2Rad;
                return Along(route, s, Mathf.Cos(a) * radius, Mathf.Max(floor + .2f, center + Mathf.Sin(a) * radius));
            }

            // Roots clawing across the upper walls, sagging toward the middle.
            for (float s = s0 + 2; s < s1 - 2; s += R(1.6f, 2.8f))
            {
                bool upper = random.NextDouble() < .65;
                float a0 = upper ? R(25, 155) : (random.NextDouble() < .5 ? R(-15, 20) : R(160, 195));
                float a1 = a0 + R(-50, 50);
                Vector3 a = Wall(s, a0, 4.1f), b = Wall(s + R(.5f, 2.5f), a1, 4.1f), mid = Wall(s + R(.2f, 1.2f), (a0 + a1) * .5f, 3.4f);
                float r = R(.05f, .16f);
                Strut(t, a, mid, r, m.root);
                Strut(t, mid, b, r * .7f, m.root);
                if (random.NextDouble() < .4) Strut(t, mid, Wall(s + R(-.5f, .5f), (a0 + a1) * .5f + R(-30, 30), 3.0f), r * .45f, m.root);
            }

            // Rags hanging from the upper sides, kept clear of the elephant and the camera.
            for (float s = s0 + 3; s < s1 - 3; s += R(2.2f, 3.6f))
            {
                int side = random.NextDouble() < .5 ? -1 : 1;
                float len = R(1f, 2f);
                Vector3 top = Along(route, s, side * R(2.4f, 3.2f), center + R(3f, 3.6f));
                var (_, tan) = route.Sample(s);
                float yaw = CircusPath.Heading(tan);
                Prop("Rag", PrimitiveType.Cube, t, top + Vector3.down * len * .5f, new Vector3(R(.5f, .9f), len, .03f), m.rag, new Vector3(R(-6, 6), yaw + R(-30, 30), R(-8, 8)));
                // Hung from a root that runs up into the wall.
                Strut(t, top + Vector3.up * .05f, Wall(s + R(-.6f, .6f), side > 0 ? R(35, 55) : R(125, 145), 4.3f), R(.05f, .09f), m.root);
            }

            // Cobwebs in the upper corners.
            for (float s = s0 + 5; s < s1 - 4; s += R(5, 8))
            {
                int side = random.NextDouble() < .5 ? -1 : 1;
                Vector3 hub = Along(route, s, side * 3.1f, center + 2.4f);
                Vector3 inward = (Along(route, s, 0, center) - hub).normalized + Vector3.down * .3f;
                Cobweb(t, hub, inward, R(1f, 1.6f), m.web);
            }

            // Junk along the floor edges.
            for (float s = s0 + 5; s < s1 - 5; s += R(1.8f, 3.2f))
            {
                int side = random.NextDouble() < .5 ? -1 : 1;
                Vector3 p = Along(route, s, side * R(2.9f, 3.5f), floor);
                var (_, tan) = route.Sample(s);
                float yaw = CircusPath.Heading(tan) + R(-40, 40);
                switch (random.Next(5))
                {
                    case 0:
                        float size = R(.7f, 1.2f);
                        Prop("Crate", PrimitiveType.Cube, t, p + Vector3.up * size * .45f, Vector3.one * size, m.oldWood, new Vector3(R(-8, 8), yaw, R(-10, 10)));
                        break;
                    case 1:
                        for (int i = 0; i < 3; i++)
                        {
                            Vector3 q = p + new Vector3(R(-.4f, .4f), 0, R(-.4f, .4f));
                            bool fallen = random.NextDouble() < .5;
                            Prop("Bottle", PrimitiveType.Cylinder, t, q + Vector3.up * (fallen ? .1f : .22f), new Vector3(.18f, .22f, .18f), m.bottle,
                                fallen ? new Vector3(90, R(0, 180), 0) : Vector3.zero);
                        }
                        break;
                    case 2:
                        Prop("Rag Heap", PrimitiveType.Sphere, t, p + Vector3.up * .15f, new Vector3(R(.9f, 1.4f), .4f, R(.7f, 1.1f)), m.rag, new Vector3(0, yaw, 0));
                        break;
                    case 3:
                        // A broken chair on its side.
                        var chair = new GameObject("Broken Chair").transform;
                        chair.SetParent(t, false);
                        chair.localPosition = p + Vector3.up * .45f;
                        chair.localRotation = Quaternion.Euler(R(60, 85), yaw, 0);
                        Prop("Seat", PrimitiveType.Cube, chair, Vector3.zero, new Vector3(.9f, .08f, .9f), m.oldWood);
                        Prop("Back", PrimitiveType.Cube, chair, new Vector3(0, .45f, -.42f), new Vector3(.9f, .9f, .08f), m.oldWood);
                        Prop("Leg", PrimitiveType.Cube, chair, new Vector3(.38f, -.35f, .38f), new Vector3(.07f, .7f, .07f), m.oldWood);
                        Prop("Leg", PrimitiveType.Cube, chair, new Vector3(-.38f, -.2f, .38f), new Vector3(.07f, .4f, .07f), m.oldWood, new Vector3(0, 0, 25));
                        break;
                    default:
                        Prop("Board", PrimitiveType.Cube, t, p + Vector3.up * .9f, new Vector3(.25f, 2f, .06f), m.oldWood, new Vector3(R(-25, 25), yaw, side * R(15, 30)));
                        break;
                }
            }

            // Dim, sickly lights that flicker.
            for (float s = s0 + 4; s < s1 - 2; s += 9)
            {
                var light = PointLight("Sickly Light", t, Along(route, s, R(-1.5f, 1.5f), center + 2.6f), new Color(.72f, .82f, .32f), 8, 9);
                var flicker = light.gameObject.AddComponent<FlickerLight>();
                flicker.amount = .35f;
                flicker.speed = R(2f, 4f);
            }
        }

        static void Cobweb(Transform parent, Vector3 hub, Vector3 direction, float size, Material web)
        {
            direction = direction.sqrMagnitude > 0 ? direction.normalized : Vector3.down;
            Vector3 side = Vector3.Cross(direction, Vector3.up);
            if (side.sqrMagnitude < .01f) side = Vector3.right;
            side.Normalize();
            Vector3 up = Vector3.Cross(side, direction).normalized;
            var spokes = new Vector3[6];
            for (int i = 0; i < spokes.Length; i++)
            {
                float a = (i / (float)(spokes.Length - 1) - .5f) * Mathf.PI * .9f;
                spokes[i] = hub + (direction * Mathf.Cos(a) + side * Mathf.Sin(a) + up * .15f * Mathf.Sin(a * 3)) * size;
                Strut(parent, hub, spokes[i], .012f, web);
            }
            foreach (float k in new[] { .35f, .65f, .9f })
                for (int i = 1; i < spokes.Length; i++)
                    Strut(parent, Vector3.Lerp(hub, spokes[i - 1], k), Vector3.Lerp(hub, spokes[i], k), .008f, web);
        }

        // ------------------------------------------------------------------ End of the World (stage 3)

        /// <summary>
        /// White paper and pencil: bare trees, a pencilled path from the pretty tunnel to the
        /// connector, grass tufts and pebbles. Fully drawn near the middle, fading and breaking up
        /// further out until there's only white. Returns the trees the elephant has to walk around.
        /// </summary>
        static List<Vector3> BuildEndOfWorld(Transform course, Transform travel, float floor, float width, float length, Materials m)
        {
            var t = new GameObject("End of the World").transform;
            t.SetParent(course, false);

            // Paper ground, and the two paper walls that hold the tunnel mouths. Everything else is white fog.
            Rect world = WorldRect;
            Prop("Paper Ground", PrimitiveType.Cube, t, new Vector3(world.center.x, floor - .5f, world.center.y), new Vector3(world.width, 1, world.height), m.paperGround);
            PaperWall(t, "Paper Wall (pretty tunnel mouth)", true, AreaEdgeZ, -1, VoidWestX, -AreaInnerX + FacadeDepth, -BranchX, floor, m.paperWall);
            PaperWall(t, "Paper Wall (connector mouth)", false, -AreaInnerX, 1, AreaEdgeZ - FacadeDepth, VoidNorthZ + FacadeDepth, ConnectorZ, floor, m.paperWall);
            // Far walls and a ceiling close the box, so it's white whatever the camera background is
            // (looking out of the pretty tunnel, for instance). The fog hides them.
            PaperWall(t, "Paper Wall (west)", false, VoidWestX, -1, AreaEdgeZ - FacadeDepth, VoidNorthZ + FacadeDepth, float.NaN, floor, m.paperWall);
            PaperWall(t, "Paper Wall (north)", true, VoidNorthZ, 1, VoidWestX - FacadeDepth, -AreaInnerX + FacadeDepth, float.NaN, floor, m.paperWall);
            Prop("Paper Sky", PrimitiveType.Cube, t, new Vector3(world.center.x, floor + PaperHeight + .5f, world.center.y), new Vector3(world.width + 4, 1, world.height + 4), m.paperWall);

            var drawing = new GameObject("Pencil Drawing");
            drawing.transform.SetParent(t, false);
            drawing.AddComponent<MeshFilter>();
            var renderer = drawing.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { m.sketchFill, m.sketchInk, m.sketchMarks };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var sketch = drawing.AddComponent<SketchWorld>();
            sketch.floor = floor;
            sketch.heart = WorldHeart;
            sketch.fadeStart = 14;
            sketch.fadeEnd = 52;
            sketch.path = WorldPath().ToArray();
            sketch.pathHalfWidth = Mathf.Max(2.2f, width * .5f + .9f);
            sketch.scatterArea = Rect.MinMaxRect(VoidWestX, AreaEdgeZ + .5f, -AreaInnerX - .5f, VoidNorthZ);
            sketch.tufts = 1100;
            sketch.pebbles = 110;
            sketch.lightFrom = new Vector2(-.5f, -.45f);
            sketch.doorways = new[]
            {
                new SketchWorld.Doorway { center = new Vector2(-BranchX, AreaEdgeZ), inward = Vector2.up, width = doorWidth, height = doorHeight },
                new SketchWorld.Doorway { center = new Vector2(-AreaInnerX, ConnectorZ), inward = Vector2.left, width = doorWidth, height = doorHeight },
            };

            // Trees: none on the path or in front of the doors; the few the elephant can reach become obstacles.
            var random = new Random(21);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var path = sketch.path;
            var trees = new List<SketchWorld.Tree>();
            var obstacles = new List<Vector3>();
            float body = Mathf.Max(width, length) * .5f * .8f + .3f;
            int reachable = 0;
            for (int attempt = 0; attempt < 6000 && trees.Count < 70; attempt++)
            {
                Vector2 p = new Vector2(R(VoidWestX + 4, -AreaInnerX - 3), R(AreaEdgeZ + 4, VoidNorthZ - 4));
                float drawn = Mathf.Clamp01(sketch.Drawn(p) + R(-.08f, .08f));
                if (drawn < .05f) continue;
                bool inReach = p.x > -AreaOuterX - 1 && p.y < AreaFarZ + 1;
                if (DistanceToLine(path, p) < (inReach ? 7.5f : 5.5f)) continue;
                if (Vector2.Distance(p, new Vector2(-BranchX, AreaEdgeZ)) < 9 || Vector2.Distance(p, new Vector2(-AreaInnerX, ConnectorZ)) < 9) continue;
                float spacing = Mathf.Lerp(8, 5, drawn);
                if (trees.Exists(o => Vector2.Distance(o.position, p) < spacing)) continue;
                if (inReach && reachable >= 7) continue;
                float h = R(7.5f, 11.5f);
                trees.Add(new SketchWorld.Tree { position = p, height = h, drawn = drawn, seed = random.Next() });
                if (inReach)
                {
                    reachable++;
                    obstacles.Add(new Vector3(p.x, p.y, h * .045f * 1.5f + body));
                }
            }
            sketch.trees = trees.ToArray();
            sketch.Rebuild();

            // A pencil-hatched shadow under the elephant, so it stands on the paper.
            var shadowObject = new GameObject("Elephant Pencil Shadow");
            shadowObject.transform.SetParent(t, false);
            shadowObject.AddComponent<MeshFilter>();
            var shadowRenderer = shadowObject.AddComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = m.sketchShadow;
            shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var shadow = shadowObject.AddComponent<SketchShadow>();
            shadow.target = travel;
            shadow.area = world;
            shadow.floor = floor;
            shadow.halfSize = new Vector2(width * .55f, length * .5f);
            shadowObject.SetActive(false);   // rebuild the mesh with the settings above
            shadowObject.SetActive(true);

            // Soft white light from high above; the white ambient light (CircusAtmosphere) does the rest.
            PointLight("White Light", t, new Vector3(WorldHeart.x - 4, floor + 20, WorldHeart.y + 2), Color.white, 450, 60);
            Debug.Log($"ABA_CIRCUS_WORLD {trees.Count} trees, {reachable} within reach");
            return obstacles;
        }

        /// <summary>The pencilled path from the pretty tunnel's mouth to the connector door.</summary>
        static List<Vector2> WorldPath()
        {
            Vector2 p0 = new Vector2(-BranchX, AreaEdgeZ - .5f), p1 = new Vector2(-BranchX, AreaEdgeZ + 11),
                    p2 = new Vector2(-AreaInnerX - 10, ConnectorZ), p3 = new Vector2(-AreaInnerX + .5f, ConnectorZ);
            var points = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f, u = 1 - t;
                points.Add(u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3);
            }
            return points;
        }

        static float DistanceToLine(IList<Vector2> line, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 a = line[i - 1], ab = line[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        /// <summary>
        /// A tall wall with a doorway. Its area-side face is on <paramref name="line"/> (z if alongX,
        /// else x); it's thick toward <paramref name="outward"/> (+1 or -1). Runs from..to along the
        /// other axis, with the doorway centred on <paramref name="door"/>.
        /// </summary>
        static void PaperWall(Transform parent, string name, bool alongX, float line, float outward, float from, float to, float door, float floor, Material material)
        {
            const float height = PaperHeight;
            float hw = doorWidth * .5f, c = line + outward * FacadeDepth * .5f;
            void Piece(float a, float b, float y0, float y1)
            {
                if (b - a < .01f) return;
                float mid = (a + b) * .5f, len = b - a, y = (y0 + y1) * .5f;
                Prop(name, PrimitiveType.Cube, parent,
                    alongX ? new Vector3(mid, y, c) : new Vector3(c, y, mid),
                    alongX ? new Vector3(len, y1 - y0, FacadeDepth) : new Vector3(FacadeDepth, y1 - y0, len), material);
            }
            if (float.IsNaN(door)) { Piece(from, to, floor - 1, floor + height); return; }
            Piece(from, door - hw, floor - 1, floor + height);
            Piece(door + hw, to, floor - 1, floor + height);
            Piece(door - hw, door + hw, floor + doorHeight, floor + height);
        }

        // ------------------------------------------------------------------ garden (placeholder until stage 4)

        static void BuildGarden(Transform course, float floor, Materials m)
        {
            // A dark green pad. Nasty tunnel arrives from the south, connector arrives from the west.
            Area(course, "Garden (placeholder)", AreaInnerX, AreaOuterX, floor, m.placeholderGreen, new Color(.55f, .65f, 1f));
            Facade(course, "Garden Door (from the nasty tunnel)", new Vector2(BranchX, AreaEdgeZ), 0, floor, m.placeholderGreen);
            Facade(course, "Garden Door (from the connector)", new Vector2(AreaInnerX, ConnectorZ), 90, floor, m.placeholderGreen);
        }

        static void Area(Transform course, string name, float x0, float x1, float floor, Material ground, Color light)
        {
            var t = new GameObject(name).transform;
            t.SetParent(course, false);
            Prop("Ground", PrimitiveType.Cube, t, new Vector3((x0 + x1) * .5f, floor - .5f, (AreaEdgeZ + AreaFarZ) * .5f), new Vector3(x1 - x0, 1, AreaFarZ - AreaEdgeZ), ground);
            float cx = (x0 + x1) * .5f;
            PointLight("Placeholder Light", t, new Vector3(cx, floor + 12, AreaEdgeZ + 9), light, 160, 30);
            PointLight("Placeholder Light", t, new Vector3(cx, floor + 12, AreaFarZ - 9), light, 160, 30);
        }

        /// <summary>A wall with a doorway, its area-side face on <paramref name="face"/>; yaw is the direction into the area.</summary>
        static void Facade(Transform course, string name, Vector2 face, float yaw, float floor, Material material)
        {
            var t = new GameObject(name).transform;
            t.SetParent(course, false);
            t.localPosition = new Vector3(face.x, floor, face.y);
            t.localRotation = Quaternion.Euler(0, yaw, 0);
            float hw = doorWidth * .5f, wallHalf = 7, h = 10, z = -FacadeDepth * .5f;
            Prop("Wall", PrimitiveType.Cube, t, new Vector3(-(wallHalf + hw) * .5f, h * .5f - .5f, z), new Vector3(wallHalf - hw, h + 1, FacadeDepth), material);
            Prop("Wall", PrimitiveType.Cube, t, new Vector3((wallHalf + hw) * .5f, h * .5f - .5f, z), new Vector3(wallHalf - hw, h + 1, FacadeDepth), material);
            Prop("Wall", PrimitiveType.Cube, t, new Vector3(0, (doorHeight + h) * .5f, z), new Vector3(doorWidth, h - doorHeight, FacadeDepth), material);
        }

        // ------------------------------------------------------------------ tightrope and lights

        static Tightrope BuildTightrope(Transform course, Transform travel, DigiPhantLocomotion locomotion, float floor, Materials m)
        {
            var rope = MeshObject("Tightrope Rope", course, m.rope, true);
            var streamers = MeshObject("Streamers", course, m.streamer, false);
            var streaks = MeshObject("Wind Streaks", course, m.streak, false);
            var t = course.gameObject.AddComponent<Tightrope>();
            t.travelRoot = travel;
            t.locomotion = locomotion;
            t.ropeStart = RopeStart;
            t.ropeEnd = RopeEnd;
            t.ropeTop = floor + .03f;
            t.ropeMesh = rope;
            t.streamerMesh = streamers;
            t.streakMesh = streaks;
            t.streamerSide = 5.5f;
            t.streamerHeight = floor + 7;
            t.RebuildMeshes();
            return t;
        }

        static MeshFilter MeshObject(string name, Transform parent, Material material, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return filter;
        }

        static void BuildLights(Transform course, Transform travel, Camera camera, float floor, float ring, float height)
        {
            // Follow spot from above and behind: lights the elephant's back and throws its shadow ahead.
            // It fades out as the elephant leaves the tent through a doorway.
            var spot = SpotLight("Follow Spot", course, Vector3.zero, Vector3.zero, new Color(1f, .86f, .66f), 320, 45, 30, true);
            var follow = spot.gameObject.AddComponent<FollowSpot>();
            follow.target = travel;
            follow.offset = new Vector3(0, 13, -9);
            follow.aimHeight = height * .45f;
            follow.intensity = 320;
            follow.fadeFromZ = BackdropFront - 4;
            follow.fadeToZ = BackdropFront + 1;
            follow.Snap();

            SpotLight("Start Platform Spot", course, new Vector3(0, floor + 14, -1), new Vector3(0, floor, -.5f), new Color(1f, .8f, .6f), 170, 26, 75, false);
            SpotLight("Far Platform Spot", course, new Vector3(0, floor + 16, 52), new Vector3(0, floor, 53), new Color(.78f, .78f, 1f), 230, 28, 80, false);
            SpotLight("Ring Spot", course, new Vector3(0, floor + 20, (RopeStart + RopeEnd) * .5f), new Vector3(0, ring, (RopeStart + RopeEnd) * .5f),
                new Color(1f, .72f, .42f), 1800, 45, 38, true);

            foreach (int side in new[] { -1, 1 })
            {
                PointLight("Stands Fill", course, new Vector3(side * 16, ring + 9, 4), new Color(1f, .34f, .16f), 100, 30);
                PointLight("Stands Fill", course, new Vector3(side * 16, ring + 9, 46), new Color(1f, .34f, .16f), 100, 30);
                PointLight("Bulb Glow", course, new Vector3(side * 20, ring + 23, 12), new Color(1f, .72f, .4f), 70, 24);
                PointLight("Bulb Glow", course, new Vector3(side * 20, ring + 23, 40), new Color(1f, .72f, .4f), 70, 24);
                // Footlights washing the backdrop.
                PointLight("Backdrop Footlight", course, new Vector3(side * 13, floor + 1.5f, BackdropFront - 3), new Color(1f, .62f, .4f), 45, 14);
            }

            PointLight("Ring Teal Fill", course, new Vector3(-8, ring + 5, (RopeStart + RopeEnd) * .5f), new Color(.18f, .62f, .5f), 125, 22);
            PointLight("Ring Teal Fill", course, new Vector3(8, ring + 5, (RopeStart + RopeEnd) * .5f), new Color(.18f, .62f, .5f), 125, 22);

            if (camera)
            {
                var fill = PointLight(CameraFillName, camera.transform, Vector3.zero, new Color(.8f, .78f, 1f), 25, 18);
                fill.transform.localPosition = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ pieces

        static void Strut(Transform parent, Vector3 a, Vector3 b, float radius, Material material)
        {
            Vector3 mid = (a + b) * .5f, dir = b - a;
            if (dir.sqrMagnitude < 1e-6f) return;
            var go = Prop("Strut", PrimitiveType.Cylinder, parent, mid, new Vector3(radius * 2, dir.magnitude * .5f, radius * 2), material);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            go.GetComponent<MeshRenderer>().shadowCastingMode = radius < .07f ? ShadowCastingMode.Off : ShadowCastingMode.On;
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

        static Light SpotLight(string name, Transform parent, Vector3 position, Vector3 aim, Color color, float intensity, float range, float angle, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            if ((aim - position).sqrMagnitude > .001f) go.transform.localRotation = Quaternion.LookRotation(aim - position, Vector3.forward);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * .6f;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = .8f;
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

        class Materials
        {
            public readonly Material canvas, stands, sawdust, curb, ringFloor, bulb, planks, gold, iron, redPaint, rope, streamer, streak, drum, blueBall;
            public readonly Material confetti, ringTeal;
            public readonly Material velvet, pinkGlow, oldWood, rag, root, web, bottle, felt, nastyFelt, placeholderGreen;
            public readonly Material sketchFill, sketchInk, sketchMarks, sketchShadow, paperGround, paperWall;

            public Materials()
            {
                canvas = Lit("Circus_TentCanvas", Color.white, CircusTextures.TentStripes(), 1, .08f);
                canvas.SetFloat("_Cull", (float)CullMode.Off); // seen from outside too, beyond the backdrop
                canvas.doubleSidedGI = true;
                var plankArt = CircusTextures.Planks();
                stands = Lit("Circus_Stands", new Color(.7f, .62f, .6f), plankArt, 1, .12f);
                var sawdustArt = CircusTextures.Sawdust();
                sawdust = Lit("Circus_Sawdust", Color.white, sawdustArt, 1, .02f);
                ringFloor = Lit("Circus_RingFloor", Color.white, CircusTextures.RingFloor(), 1, .22f, .08f);
                curb = Lit("Circus_RingCurb", Color.white, CircusTextures.RingCurb(), 1, .3f);
                ringTeal = Lit("Circus_RingTeal", new Color(.07f, .38f, .31f), null, 1, .22f);
                confetti = Asset("Circus_Confetti");
                confetti.shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                EditorUtility.SetDirty(confetti);
                bulb = Emissive("Circus_Bulb", new Color(1f, .78f, .45f), 3.2f);
                planks = Lit("Circus_Planks", Color.white, plankArt, 1, .15f);
                gold = Lit("Circus_Gold", new Color(.86f, .62f, .26f), null, 1, .55f, .7f);
                iron = Lit("Circus_Iron", new Color(.12f, .1f, .1f), null, 1, .35f, .5f);
                redPaint = Lit("Circus_RedPaint", new Color(.55f, .08f, .09f), null, 1, .3f);
                rope = Lit("Circus_Rope", Color.white, CircusTextures.Rope(), 1, .1f);
                streamer = Lit("Circus_Streamer", Color.white, CircusTextures.Streamer(), 1, .2f);
                streamer.SetFloat("_Cull", (float)CullMode.Off);
                streamer.doubleSidedGI = true;
                streak = Emissive("Circus_WindStreak", new Color(.9f, .85f, 1f), 1.1f);
                drum = Lit("Circus_Drum", Color.white, CircusTextures.Drum(), 1, .35f);
                blueBall = Lit("Circus_Ball", new Color(.14f, .28f, .6f), null, 1, .6f);
                velvet = Lit("Circus_Velvet", Color.white, CircusTextures.Velvet(), 1, .18f);
                velvet.SetTextureScale("_BaseMap", new Vector2(4, 4));
                pinkGlow = Emissive("Circus_PinkGlow", new Color(1f, .62f, .9f), 1.8f);
                oldWood = Lit("Circus_OldWood", new Color(.42f, .38f, .32f), plankArt, 1, .05f);
                rag = Lit("Circus_Rag", Color.white, CircusTextures.Rag(), 1, .05f);
                rag.SetFloat("_Cull", (float)CullMode.Off);
                root = Lit("Circus_Root", Color.white, CircusTextures.Root(), 1, .1f);
                web = Emissive("Circus_Cobweb", new Color(.62f, .64f, .58f), .7f);
                bottle = Lit("Circus_Bottle", new Color(.16f, .26f, .14f), null, 1, .85f);
                felt = AssetDatabase.LoadAssetAtPath<Material>(FeltMaterialPath);
                nastyFelt = NastyFelt();
                var pencil = new Color(.3f, .3f, .32f);
                sketchFill = Sketch("Circus_SketchTree", new Color(.9f, .9f, .89f), pencil, 1.1f, 0, .03f, false, CullMode.Back);
                sketchInk = Sketch("Circus_SketchLines", new Color(.9f, .9f, .89f), pencil, 0, 0, 0, true, CullMode.Back);
                sketchMarks = Sketch("Circus_SketchMarks", pencil, pencil, 0, 0, 0, false, CullMode.Off);
                sketchShadow = Sketch("Circus_SketchShadow", Color.white, pencil, 0, .62f, 0, false, CullMode.Back);
                paperGround = Sketch("Circus_Paper", Color.white, pencil, 0, 0, .025f, false, CullMode.Back);
                paperWall = Sketch("Circus_PaperWall", Color.white, pencil, 0, 0, 0, false, CullMode.Back);
                // Paper stays pure white, even while the tent's dark fog is still on (looking out of the tunnel).
                paperWall.SetFloat("_Fog", 0);
                paperGround.SetFloat("_Fog", 0);
                placeholderGreen = Lit("Circus_PlaceholderGreen", new Color(.1f, .2f, .13f), null, 1, .05f);
                AssetDatabase.SaveAssets();
            }

            /// <summary>The felt tunnel shader, repainted grimy: dark earth near, moss in the middle, a sickly yellow-green glow far off.</summary>
            static Material NastyFelt()
            {
                EnsureFolder();
                string path = MaterialFolder + "/Circus_NastyTunnel.mat";
                var shader = Shader.Find(FeltShader);
                if (!shader) throw new InvalidOperationException("Shader " + FeltShader + " not found (does it compile?)");
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    m = new Material(shader) { name = "Circus_NastyTunnel" };
                    AssetDatabase.CreateAsset(m, path);
                }
                m.shader = shader;
                m.SetColor("_Crease", new Color(.02f, .016f, .008f));
                m.SetColor("_Cobalt", new Color(.13f, .09f, .05f));
                m.SetColor("_Teal", new Color(.12f, .13f, .07f));
                m.SetColor("_Violet", new Color(.2f, .22f, .09f));
                m.SetColor("_Lavender", new Color(.3f, .27f, .13f));
                m.SetColor("_Far", new Color(.52f, .58f, .22f));
                m.SetColor("_GlowColor", new Color(.55f, .62f, .18f));
                m.SetFloat("_GlowStrength", .55f);
                m.SetFloat("_Exposure", .9f);
                m.SetFloat("_NearDistance", 5);
                m.SetFloat("_MidDistance", 14);
                m.SetFloat("_FarDistance", 26);
                m.SetFloat("_BlotchStrength", .7f);
                m.SetFloat("_SpeckleStrength", .6f);
                m.SetFloat("_EdgeLight", .12f);
                m.SetFloat("_Fray", .2f);
                m.SetFloat("_Breath", .05f);
                EditorUtility.SetDirty(m);
                return m;
            }

            static void EnsureFolder()
            {
                if (!AssetDatabase.IsValidFolder(MaterialFolder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialFolder).Replace('\\', '/'), Path.GetFileName(MaterialFolder));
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
                m.SetFloat("_Cull", (float)CullMode.Back);
                m.doubleSidedGI = false;
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(m);
                return m;
            }

            /// <summary>The pencil-on-paper shader (see CircusSketch.shader).</summary>
            static Material Sketch(string name, Color fill, Color ink, float hatch, float hatchBias, float grain, bool outline, CullMode cull)
            {
                var shader = Shader.Find(SketchShader);
                if (!shader) throw new InvalidOperationException("Shader " + SketchShader + " not found (does it compile?)");
                var m = Asset(name);
                m.shader = shader;
                m.SetColor("_Paper", Color.white);
                m.SetColor("_Fill", fill);
                m.SetColor("_Ink", ink);
                m.SetFloat("_Hatch", hatch);
                m.SetFloat("_HatchBias", hatchBias);
                m.SetFloat("_HatchInk", .7f);
                m.SetFloat("_Grain", grain);
                m.SetFloat("_Extrude", outline ? 1 : 0);
                m.SetFloat("_InkOnly", outline ? 1 : 0);
                m.SetFloat("_Cull", (float)cull);
                m.SetFloat("_Fog", 1);
                EditorUtility.SetDirty(m);
                return m;
            }

            static Material Emissive(string name, Color color, float strength)
            {
                var m = Asset(name);
                m.shader = Shader.Find(UnlitShader);
                m.SetColor("_BaseColor", color * strength);
                m.SetTexture("_BaseMap", null);
                EditorUtility.SetDirty(m);
                return m;
            }
        }

        // ------------------------------------------------------------------ previews

        static void RenderPreviews(string directory)
        {
            Directory.CreateDirectory(directory);
            var locomotion = UnityEngine.Object.FindAnyObjectByType<DigiPhantLocomotion>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindAnyObjectByType<CircusCamera>();
            var path = director.path;
            var tightrope = UnityEngine.Object.FindAnyObjectByType<Tightrope>();
            var spot = UnityEngine.Object.FindAnyObjectByType<FollowSpot>();
            var tunnels = UnityEngine.Object.FindObjectsByType<DreamTunnel>(FindObjectsSortMode.None);
            Transform travel = locomotion.travelRoot, course = path.transform;
            Vector3 start = travel.position;
            Quaternion startRotation = travel.rotation;
            var cam = director.targetCamera;
            float y = course.InverseTransformPoint(start).y;

            var atmosphere = UnityEngine.Object.FindAnyObjectByType<CircusAtmosphere>();
            var pencilShadow = UnityEngine.Object.FindAnyObjectByType<SketchShadow>();
            void Refresh()
            {
                director.Snap();
                if (atmosphere) atmosphere.Apply();
                if (pencilShadow) pencilShadow.Follow();
                if (spot) spot.Snap();
                foreach (var t in tunnels) t.UpdateContactShadow();
            }
            void Place(Vector2 p, float heading)
            {
                tightrope.PreviewPose(0, 0, Tightrope.Wind.Calm, 1, 0);
                travel.SetPositionAndRotation(course.TransformPoint(new Vector3(p.x, y, p.y)), course.rotation * Quaternion.Euler(0, heading, 0));
                Refresh();
            }
            void OnRoute(string name, float fromTunnelStart)
            {
                var r = Array.Find(path.regions, x => x.name == name);
                path.Sample(r, r.tunnelSpan.x + fromTunnelStart, out Vector2 p, out Vector2 t);
                Place(p, CircusPath.Heading(t));
            }

            Render(cam, Path.Combine(directory, "00_warmup.png"));
            tightrope.PreviewPose(0, 0, Tightrope.Wind.Calm, 1, 0);
            Refresh();
            Render(cam, Path.Combine(directory, "01_start_platform.png"));
            tightrope.PreviewPose(20, .15f, Tightrope.Wind.Warning, 1, .8f);
            Refresh();
            Render(cam, Path.Combine(directory, "02_rope_warning.png"));
            tightrope.PreviewPose(27, .75f, Tightrope.Wind.Gust, 1, .5f);
            Refresh();
            cam.transform.rotation *= Quaternion.Euler(0, 0, tightrope.CameraRoll);
            Render(cam, Path.Combine(directory, "03_rope_gust.png"));

            Place(new Vector2(0, 50), 0);
            Render(cam, Path.Combine(directory, "04_far_platform_doors.png"));
            Place(new Vector2(-DoorX, 56), 0);
            Render(cam, Path.Combine(directory, "05_at_pretty_door.png"));
            OnRoute("Pretty tunnel", 4);
            Render(cam, Path.Combine(directory, "06_pretty_tunnel_entry.png"));
            OnRoute("Pretty tunnel", 18);
            Render(cam, Path.Combine(directory, "07_pretty_tunnel_bend.png"));
            Place(new Vector2(DoorX, 56), 0);
            Render(cam, Path.Combine(directory, "08_at_nasty_door.png"));
            OnRoute("Nasty tunnel", 14);
            Render(cam, Path.Combine(directory, "09_nasty_tunnel.png"));
            OnRoute("Nasty tunnel", 30);
            Render(cam, Path.Combine(directory, "10_nasty_tunnel_late.png"));
            OnRoute("Nasty connector", 12);
            Render(cam, Path.Combine(directory, "11_nasty_connector.png"));
            var prettyRegion = Array.Find(path.regions, x => x.name == "Pretty tunnel");
            OnRoute("Pretty tunnel", prettyRegion.tunnelSpan.y - prettyRegion.tunnelSpan.x - 7);
            Render(cam, Path.Combine(directory, "12_pretty_tunnel_exit.png"));
            Place(new Vector2(-BranchX, 98), 0);
            Render(cam, Path.Combine(directory, "13_world_arrive.png"));
            Place(new Vector2(-28, 107), -35);
            Render(cam, Path.Combine(directory, "14_world_trees.png"));
            Place(new Vector2(-39, 119), -55);
            Render(cam, Path.Combine(directory, "15_world_edge.png"));
            Place(new Vector2(-23, 111.5f), 90);
            Render(cam, Path.Combine(directory, "16_world_to_connector.png"));
            Place(new Vector2(-27, 110), 165);
            Render(cam, Path.Combine(directory, "17_world_look_back.png"));
            Place(new Vector2(BranchX, 104), 0);
            Render(cam, Path.Combine(directory, "18_garden_placeholder.png"));

            // Overviews: inside the tent, and the whole layout from above.
            Place(new Vector2(0, 20), 0);
            var overview = new GameObject("Preview Camera").AddComponent<Camera>();
            overview.CopyFrom(cam);
            overview.targetTexture = null;
            overview.fieldOfView = 60;
            overview.transform.position = course.TransformPoint(new Vector3(-21, 4, -10));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(0, -6, 30)) - overview.transform.position);
            Render(overview, Path.Combine(directory, "19_overview_tent.png"));
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            overview.farClipPlane = 600;
            overview.transform.position = course.TransformPoint(new Vector3(0, 150, 10));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(0, 0, 72)) - overview.transform.position);
            Render(overview, Path.Combine(directory, "20_overview_layout.png"));
            // The End of the World from above and behind (inside the paper box), fog off to show the layout.
            Place(new Vector2(-26, 104), -30);
            overview.transform.position = course.TransformPoint(new Vector3(-18, y + 28, 95));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(-36, y, 120)) - overview.transform.position);
            overview.backgroundColor = Color.white;
            Render(overview, Path.Combine(directory, "21_overview_world.png"));
            RenderSettings.fog = fog;
            UnityEngine.Object.DestroyImmediate(overview.gameObject);

            tightrope.PreviewPose(0, 0, Tightrope.Wind.Calm, 1, 0);
            travel.SetPositionAndRotation(start, startRotation);
            Refresh();
            if (atmosphere) atmosphere.Restore();
            Debug.Log("ABA_CIRCUS_PREVIEWS " + directory);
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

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
    ///   nasty connector from the End of the World (door at z 180, the end of its path) down through
    ///                   the strip between the two areas to the garden (door at z 112)
    ///   End of the World  x -135 .. -14.8, z 92.8 .. 215 (walkable): a white, half-made world of wire
    ///                   trees, paper scraps and floor tiles, complete where the path starts and coming
    ///                   apart along it into white; the tunnel mouths are round holes in white paper
    ///   Garden          x 14.8 .. 46, z 92.8 .. 128: the end. A night garden laid out as an elephant's
    ///                   face; reaching the spot between its eyes lifts the camera overhead to show it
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
        const string GlowShader = "ABA/Circus/Glow";
        const string FlakeShader = "ABA/Circus/Flake";
        const string OrnamentShader = "ABA/Circus/Ornament";
        const string VeilShader = "ABA/Circus/Mouth Veil";
        const string WebShader = "ABA/Circus/Web";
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
        /// <summary>Z where the nasty connector leaves the End of the World (its garden door is at ConnectorZ).</summary>
        /// It's far up the End of the World's east side, at the end of its path, so it's never seen
        /// together with the pretty tunnel's mouth (they're 87 apart; the white fog ends at 70).
        const float ConnectorWorldZ = 180;
        // The End of the World's tunnel mouths are round holes in the paper. The felt stops this far
        // behind the paper; a paper sleeve bridges the gap.
        const float RoundMouthGap = .4f, SleeveDepth = 1.3f;
        // The End of the World: walkable out to WorldWestX / WorldNorthZ; its paper and fog reach on to
        // VoidWestX / VoidNorthZ. It only grows west and north, away from the garden.
        const float WorldWestX = -135, WorldNorthZ = 215;
        const float VoidWestX = -230, VoidNorthZ = 310, PaperHeight = 70;
        static Rect WorldRect => Rect.MinMaxRect(VoidWestX, AreaEdgeZ, -AreaInnerX, VoidNorthZ);

        // Set per build from the elephant's size.
        static float doorWidth, doorHeight;
        // The connector's round End of the World end: how far its felt tube reaches either side of
        // its centre line, and its top (course y). Anything it passes through needs a gap this big.
        static float connectorMouthHalfWidth, connectorMouthTop;
        // The round mouths where the nasty tunnel and the connector open into the garden: how far
        // their ragged felt reaches from the centre line, and the centre's height.
        static float nastyMouthHalfWidth, nastyMouthCentre, connectorMouthCentre, connectorDrift;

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
            var prettyTunnel = BuildTunnel(c, "Pretty Tunnel", pretty, floor, width, length, height, travel, m.felt, false, roundEnd: true);
            var nastyTunnel = BuildTunnel(c, "Nasty Tunnel", nasty, floor, width, length, height, travel, m.nastyFelt, true, roundEnd: true);
            var connectorTunnel = BuildTunnel(c, "Nasty Connector", connector, floor, width, length, height, travel, m.nastyFelt, true, roundStart: true, roundEnd: true);
            DressPretty(c, pretty, floor, prettyTunnel.centerHeight);
            DressNasty(c, "Nasty Tunnel Dressing", nasty, floor, nastyTunnel.centerHeight, 5, m);
            DressNasty(c, "Nasty Connector Dressing", connector, floor, connectorTunnel.centerHeight, 9, m);
            connectorMouthHalfWidth = connectorTunnel.radius * 1.06f + connectorTunnel.drift + .3f;
            connectorMouthTop = connectorTunnel.centerHeight + connectorMouthHalfWidth;
            connectorMouthCentre = connectorTunnel.centerHeight;
            connectorDrift = connectorTunnel.drift;
            nastyMouthHalfWidth = nastyTunnel.radius * 1.06f + nastyTunnel.drift * .5f + .3f;
            nastyMouthCentre = nastyTunnel.centerHeight;
            var obstacles = BuildEndOfWorld(c, travel, floor, width, length, prettyTunnel, m);
            var walls = new List<CircusPath.Wall>();
            // The connector's felt roof, above the deck: the garden's thicket sits on top of it.
            float connectorRoof = connectorTunnel.GetComponent<MeshFilter>().sharedMesh.bounds.max.y - floor;
            BuildGarden(c, floor, width, connectorRoof, m, obstacles, walls);
            // Both tunnels into the garden run into darkness: the garden only shows once the elephant is at the end.
            GardenVeil(c, "Mouth Veil (nasty tunnel)", nasty, nastyTunnel, travel, length, m.nightVeil);
            GardenVeil(c, "Mouth Veil (nasty connector)", connector, connectorTunnel, travel, length, m.nightVeil);

            // Movement limits and camera, per region.
            float half = Mathf.Max(width, length) * .5f, margin = .3f;
            float ropeHalf = tightrope.fallDistance + .6f;
            float tunnelHalf = Mathf.Max(.8f, prettyTunnel.FloorHalfWidth - prettyTunnel.MaxLipCurl * .25f - width * .5f - .25f);
            // Generous on purpose: the user kept snagging on the doorways and tunnel sides, and asked for it to
            // be easy to walk through even if the elephant brushes a little into the frame or the felt.
            float doorHalf = Mathf.Max(.6f, doorWidth * .5f - width * .5f + .55f);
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
                Tube("Pretty tunnel", pretty, tunnelHalf + .55f),
                Tube("Nasty tunnel", nasty, tunnelHalf + .25f),
                Tube("Nasty connector", connector, tunnelHalf + .25f),
                Open("End of the World", WorldWestX, -AreaInnerX, AreaEdgeZ, WorldNorthZ),
                Open("Garden", AreaInnerX, GardenEastX, AreaEdgeZ, GardenNorthZ),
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
                funnels.Add(new CircusPath.Funnel { name = "Into the " + name, origin = a - ta * 7, heading = CircusPath.Heading(ta), length = 7, halfWidth = 5, pullSpeed = 3, turnSpeed = 60 });
                funnels.Add(new CircusPath.Funnel { name = "Back into the " + name, origin = b + tb * 7, heading = CircusPath.Heading(-tb), length = 7, halfWidth = 5, pullSpeed = 3, turnSpeed = 60 });
            }
            // The fork on the far platform: walk with a little lean toward a door and the elephant is
            // guided to it from anywhere on the platform (the funnels above only reach a narrow band).
            foreach (float side in new[] { -1f, 1f })
                funnels.Add(new CircusPath.Funnel
                {
                    name = side < 0 ? "Fork: left door" : "Fork: right door", origin = new Vector2(side * DoorX, RopeEnd + 1), heading = 0,
                    length = BackdropFront - RopeEnd - 1, halfWidth = DoorX - .5f, pullSpeed = 2.2f, turnSpeed = 45, whileWalking = true,
                });
            path.funnels = funnels.ToArray();
            path.obstacles = obstacles.ToArray();
            path.walls = walls.ToArray();
            var gardenRegion = Array.Find(path.regions, r => r.name == "Garden");
            gardenRegion.cameraBounds = Rect.MinMaxRect(AreaInnerX + .6f, AreaEdgeZ + .6f, GardenEastX - .6f, GardenNorthZ - .6f);
            gardenRegion.cameraKeepOut = HatKeepOut();
            // Keep the chase camera in front of the paper walls that hold the tunnel mouths.
            var worldRegion = Array.Find(path.regions, r => r.name == "End of the World");
            worldRegion.cameraBounds = Rect.MinMaxRect(VoidWestX, AreaEdgeZ + .6f, -AreaInnerX - .6f, VoidNorthZ);
            // The user asked for the camera not to turn when the elephant turns here: it keeps looking
            // north (into the world) and only follows the elephant around.
            worldRegion.fixedHeading = true;
            worldRegion.yaw = 0;
            path.Prepare();
            // Silk choking the nasty tunnels, kept out of the corridor the elephant and camera use.
            var nastyRegion = Array.Find(path.regions, r => r.name == "Nasty tunnel");
            float clearHalf = nastyRegion.halfWidth + width * .5f + .25f, clearHeight = height + .3f;
            float cameraClearHalf = nastyRegion.halfWidth * nastyRegion.sideFollow + .8f, cameraClearHeight = tunnelCamHeight - floor + .9f;
            foreach (var (region, tunnel, dressing, webSeed) in new[] { ("Nasty tunnel", nastyTunnel, "Nasty Tunnel Dressing", 21), ("Nasty connector", connectorTunnel, "Nasty Connector Dressing", 37) })
            {
                var holder = c.Find(dressing);
                var silk = holder.gameObject.AddComponent<TunnelWebs>();
                silk.enabled = false;
                silk.path = path;
                silk.regionName = region;
                silk.travelRoot = travel;
                silk.floor = floor;
                silk.center = tunnel.centerHeight;
                silk.clearHalfWidth = clearHalf;
                silk.clearHeight = clearHeight;
                silk.cameraHalfWidth = cameraClearHalf;
                silk.cameraHeight = cameraClearHeight;
                silk.reach = length * .5f;
                silk.webMaterial = m.silk;
                silk.rootMaterial = m.tendril;
                silk.cocoonMaterial = m.cocoon;
                silk.seed = webSeed;
                silk.BakeProfile(tunnel.GetComponent<MeshFilter>());
                silk.enabled = true;
            }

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
                // Post-processing on, for the garden's bloom. The project's default volume profile is
                // neutral, so only places with their own Volume (the garden) look any different.
                var cameraData = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>()
                                 ?? camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                cameraData.renderPostProcessing = true;
                // SMAA smooths the thousands of thin stems and tiny glowing flowers (MSAA is off in
                // the project's pipeline asset), which would otherwise shimmer.
                cameraData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                cameraData.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
                EditorUtility.SetDirty(cameraData);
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
                new CircusAtmosphere.Zone
                {
                    name = "Garden", area = Rect.MinMaxRect(AreaInnerX - .8f, AreaEdgeZ - .8f, 130, 260), blend = 14,
                    look = new CircusAtmosphere.Look
                    {
                        fog = new Color(.02f, .03f, .07f), fogStart = 55, fogEnd = 230,
                        ambientSky = new Color(.14f, .18f, .34f), ambientEquator = new Color(.08f, .09f, .17f),
                        ambientGround = new Color(.04f, .05f, .07f), background = GardenSky,
                    },
                },
            };

            // The end: between the garden's eyes, the camera rises to show the elephant's face.
            var reveal = course.AddComponent<GardenReveal>();
            reveal.travelRoot = travel;
            reveal.targetCamera = camera;
            reveal.trigger = RevealTrigger;
            reveal.triggerRadius = 4;
            reveal.garden = GardenRect;
            // High enough to fit the whole garden in a 55 degree view.
            reveal.overhead = new Vector3(GardenRect.center.x, floor + (GardenRect.height * .5f + 3) / Mathf.Tan(27.5f * Mathf.Deg2Rad), GardenRect.center.y);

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
                    p2 = new Vector2(x1, AreaEdgeZ - FacadeDepth - 12), p3 = new Vector2(x1, AreaEdgeZ - (side < 0 ? RoundMouthGap : FacadeDepth));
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

        /// <summary>
        /// From the End of the World (door at ConnectorWorldZ on its east side, the end of its path) to
        /// the garden (door at ConnectorZ on its west side): east out of the paper, a right turn south,
        /// down the strip between the two areas with a gentle swing, and a left turn east into the garden.
        /// </summary>
        static Route ConnectorRoute()
        {
            var r = new Route();
            const float turn = 9, swing = 3;
            float x0 = -AreaInnerX + RoundMouthGap + 1;   // the felt's back end (backLength 1 behind) stops short of the paper
            r.Add(new Vector2(-AreaInnerX - 7, ConnectorWorldZ));
            r.Add(new Vector2(-AreaInnerX, ConnectorWorldZ));
            r.Add(new Vector2(x0, ConnectorWorldZ));
            r.tunnelStart = r.Length;
            const int steps = 16;
            Vector2 c1 = new Vector2(x0, ConnectorWorldZ - turn);              // right turn, east to south
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.PI * .5f * (1 - i / (float)steps);
                r.Add(c1 + new Vector2(Mathf.Sin(Mathf.PI * .5f - a), Mathf.Cos(Mathf.PI * .5f - a)) * turn);
            }
            float xRun = x0 + turn, zTop = ConnectorWorldZ - turn, zBottom = ConnectorZ + turn;
            int run = Mathf.CeilToInt((zTop - zBottom) / 1.5f);
            for (int i = 1; i <= run; i++)
            {
                float t = i / (float)run, bump = Mathf.Sin(Mathf.PI * t);
                r.Add(new Vector2(xRun + swing * bump * bump, Mathf.Lerp(zTop, zBottom, t)));
            }
            Vector2 c2 = new Vector2(xRun + turn, zBottom);                    // left turn, south to east
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.PI * .5f * i / steps;
                r.Add(c2 + new Vector2(-Mathf.Cos(a), -Mathf.Sin(a)) * turn);
            }
            r.Add(new Vector2(AreaInnerX - FacadeDepth, ConnectorZ));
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
            Transform travel, Material material, bool nasty, bool roundStart = false, bool roundEnd = false)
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
            // Ends opening into the End of the World stay round, to meet a round hole in the paper.
            tunnel.roundStart = roundStart;
            tunnel.roundEnd = roundEnd;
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

        /// <summary>
        /// A dark disc over the end of a tunnel into the garden, facing into the tunnel (MouthVeil): from
        /// inside, the tunnel just runs on into darkness and the garden stays hidden. It only opens, from
        /// the middle, over the elephant's last couple of steps, and is fully open as its trunk reaches the end.
        /// As wide as the felt's ragged opening, so no sliver of the garden shows round it.
        /// </summary>
        static void GardenVeil(Transform course, string name, Route route, DreamTunnel tunnel, Transform travel, float length, Material material)
        {
            var (end, tangent) = route.Sample(route.tunnelEnd);
            float size = (tunnel.radius * 1.06f + tunnel.drift + .3f) * 2;
            Vector2 at = end + tangent * .03f;
            var veil = Prop(name, PrimitiveType.Quad, course, new Vector3(at.x, tunnel.centerHeight, at.y), Vector3.one * size, material,
                new Vector3(0, CircusPath.Heading(tangent), 0));
            var renderer = veil.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var mouthVeil = veil.AddComponent<MouthVeil>();
            mouthVeil.travelRoot = travel;
            mouthVeil.openFrom = length * .5f + 2;   // trunk 2 from the end
            mouthVeil.openAt = length * .5f;         // trunk at the end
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

            // Dim, cold lights that flicker and stutter, and a cold glimmer from the far end.
            for (float s = s0 + 4; s < s1 - 2; s += 9)
            {
                var light = PointLight("Cold Light", t, Along(route, s, R(-1.5f, 1.5f), center + 2.6f), new Color(.55f, .58f, .68f), 5, 8);
                var flicker = light.gameObject.AddComponent<FlickerLight>();
                flicker.amount = .55f;
                flicker.speed = R(3f, 6f);
            }
            PointLight("Far End Glimmer", t, Along(route, s1 - 4, 0, center + 1), new Color(.45f, .58f, 1f), 6, 10);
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
        /// White paper and pencil: wire trees, paper scraps, floor tiles and a pencilled path from the
        /// pretty tunnel's mouth to the connector's, far apart. Complete where the path starts, coming
        /// apart along it (and flaking away round the elephant: SketchDissolve) until only white is
        /// left at its end. The paper walls are pure white and the drawing fades out before reaching
        /// them, so the world has no visible edge; the tunnel mouths are round holes in the white.
        /// Returns the trees the elephant has to walk around.
        /// </summary>
        static List<Vector3> BuildEndOfWorld(Transform course, Transform travel, float floor, float width, float length, DreamTunnel pretty, Materials m)
        {
            var t = new GameObject("End of the World").transform;
            t.SetParent(course, false);
            // Round mouths: smaller than the felt tube, so the felt (and its drift) always fills them.
            float hole = pretty.radius * .8f, holeY = pretty.centerHeight;

            // Paper ground, and the two paper walls that hold the tunnel mouths. Everything else is white fog.
            Rect world = WorldRect;
            Prop("Paper Ground", PrimitiveType.Cube, t, new Vector3(world.center.x, floor - .5f, world.center.y), new Vector3(world.width, 1, world.height), m.paperGround);
            RoundHoleWall(t, "Paper Wall (pretty tunnel mouth)", true, AreaEdgeZ, -1, VoidWestX, -AreaInnerX + FacadeDepth, -BranchX, holeY, hole, floor, m.paperWall);
            // From inside the pretty tunnel its end is plain white: a paper disc in the hole that only
            // opens (from the middle) as the elephant gets close. It's as wide as the felt's own opening,
            // not just the hole: the paper wall is culled from the tunnel side, so a smaller disc leaves
            // a sliver of the world showing between it and the felt.
            var veil = Prop("Mouth Veil (pretty tunnel)", PrimitiveType.Quad, t, new Vector3(-BranchX, holeY, AreaEdgeZ - .03f),
                Vector3.one * (pretty.radius * 1.06f + pretty.drift + .3f) * 2, m.veil);
            var veilRenderer = veil.GetComponent<MeshRenderer>();
            veilRenderer.shadowCastingMode = ShadowCastingMode.Off;
            veilRenderer.receiveShadows = false;
            var mouthVeil = veil.AddComponent<MouthVeil>();
            mouthVeil.travelRoot = travel;
            mouthVeil.openFrom = length * .5f + 8;
            mouthVeil.openAt = length * .5f + 1.5f;
            RoundHoleWall(t, "Paper Wall (connector mouth)", false, -AreaInnerX, 1, AreaEdgeZ - FacadeDepth, VoidNorthZ + FacadeDepth, ConnectorWorldZ, holeY, hole, floor, m.paperWall);
            // The connector's felt ignores the white fog, so its round door would show as a dark hole
            // from right across the world. A paper disc covers it from the world side, so from afar the
            // wall is blank, and opens from the middle as the elephant walks up to the door.
            var connectorVeil = Prop("Mouth Veil (connector, world side)", PrimitiveType.Quad, t, new Vector3(-AreaInnerX - .03f, holeY, ConnectorWorldZ),
                Vector3.one * (hole + .3f) * 2, m.veil, new Vector3(0, 90, 0));
            var connectorVeilRenderer = connectorVeil.GetComponent<MeshRenderer>();
            connectorVeilRenderer.shadowCastingMode = ShadowCastingMode.Off;
            connectorVeilRenderer.receiveShadows = false;
            var connectorMouthVeil = connectorVeil.AddComponent<MouthVeil>();
            connectorMouthVeil.travelRoot = travel;
            connectorMouthVeil.straightLine = true;
            connectorMouthVeil.openFrom = length * .5f + 12;
            connectorMouthVeil.openAt = length * .5f + 3;
            // Far walls and a ceiling close the box, so it's white whatever the camera background is
            // (looking out of the pretty tunnel, for instance). The fog hides them.
            PaperSheet(t, "Paper Wall (west)", false, VoidWestX, -1, AreaEdgeZ - FacadeDepth, VoidNorthZ + FacadeDepth, floor, m.paperWall);
            PaperSheet(t, "Paper Wall (north)", true, VoidNorthZ, 1, VoidWestX - FacadeDepth, -AreaInnerX + FacadeDepth, floor, m.paperWall);
            Prop("Paper Sky", PrimitiveType.Quad, t, new Vector3(world.center.x, floor + PaperHeight, world.center.y), new Vector3(world.width + 4, world.height + 4, 1), m.paperWall, new Vector3(-90, 0, 0));

            var drawing = new GameObject("Pencil Drawing");
            drawing.transform.SetParent(t, false);
            drawing.AddComponent<MeshFilter>();
            var renderer = drawing.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { m.sketchFill, m.sketchInk, m.sketchMarks, m.paperScraps, m.paperTiles };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var sketch = drawing.AddComponent<SketchWorld>();
            sketch.floor = floor;
            sketch.path = WorldPath().ToArray();
            sketch.completeUntil = .12f;
            sketch.goneAt = .9f;
            sketch.reachStart = 40;
            sketch.reachEnd = 10;
            sketch.edgeFade = 11;
            sketch.pathHalfWidth = Mathf.Max(2.2f, width * .5f + .9f);
            sketch.scatterArea = Rect.MinMaxRect(VoidWestX, AreaEdgeZ + .5f, -AreaInnerX - .5f, VoidNorthZ);
            sketch.tufts = 1100;
            sketch.pebbles = 180;
            sketch.edgeScraps = 18000;
            sketch.edgeClumps = 110;
            sketch.doorways = new[]
            {
                new SketchWorld.Doorway { center = new Vector2(-BranchX, AreaEdgeZ), inward = Vector2.up, radius = hole, centerHeight = holeY - floor },
                new SketchWorld.Doorway { center = new Vector2(-AreaInnerX, ConnectorWorldZ), inward = Vector2.left, radius = hole, centerHeight = holeY - floor },
            };
            sketch.PrepareField();

            // Trees: none on the path or in front of the doors; the few the elephant can reach become obstacles.
            var random = new Random(21);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var path = sketch.path;
            var trees = new List<SketchWorld.Tree>();
            var obstacles = new List<Vector3>();
            float body = Mathf.Max(width, length) * .5f * .8f + .3f;
            int reachable = 0;
            for (int attempt = 0; attempt < 80000 && trees.Count < 630; attempt++)
            {
                Vector2 p = new Vector2(R(VoidWestX + 4, -AreaInnerX - 3), R(AreaEdgeZ + 4, VoidNorthZ - 4));
                float drawn = Mathf.Clamp01(sketch.Drawn(p) + R(-.08f, .08f));
                if (drawn < .05f) continue;
                bool inReach = p.x > WorldWestX - 1 && p.y < WorldNorthZ + 1;
                if (DistanceToLine(path, p) < (inReach ? 7.5f : 5.5f)) continue;
                if (Vector2.Distance(p, new Vector2(-BranchX, AreaEdgeZ)) < 9 || Vector2.Distance(p, new Vector2(-AreaInnerX, ConnectorWorldZ)) < 9) continue;
                float spacing = Mathf.Lerp(12, 7.5f, drawn);
                if (trees.Exists(o => Vector2.Distance(o.position, p) < spacing)) continue;
                if (inReach && reachable >= 135) continue;
                float h = R(15, 28);
                trees.Add(new SketchWorld.Tree { position = p, height = h, drawn = drawn, seed = random.Next() });
                if (inReach)
                {
                    reachable++;
                    obstacles.Add(new Vector3(p.x, p.y, Mathf.Max(.08f, h * .008f) * 1.7f + body + .2f));   // trunk with its root flare
                }
            }
            sketch.trees = trees.ToArray();
            sketch.Rebuild();

            // Flakes peeling off where it comes apart, more and more along the path.
            var flakes = new GameObject("Dissolving Flakes");
            flakes.transform.SetParent(t, false);
            var particles = flakes.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var flakeRenderer = flakes.GetComponent<ParticleSystemRenderer>();
            flakeRenderer.sharedMaterial = m.flake;
            flakeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var dissolve = flakes.AddComponent<SketchDissolve>();
            dissolve.world = sketch;
            dissolve.travelRoot = travel;
            dissolve.flakeMaterial = m.flake;
            dissolve.area = Rect.MinMaxRect(WorldWestX - 2, AreaEdgeZ - 2, -AreaInnerX + 2, WorldNorthZ + 2);

            // Soft white light from high above; the white ambient light (CircusAtmosphere) does the rest.
            PointLight("White Light", t, new Vector3(-66, floor + 50, 152), Color.white, 2800, 210);
            Debug.Log($"ABA_CIRCUS_WORLD {trees.Count} trees, {reachable} within reach, {sketch.dissolvePoints.Count} flake sources, " +
                      $"round mouths r {hole:F2} at {holeY - floor:F2} above the floor");
            return obstacles;
        }

        /// <summary>
        /// The pencilled path: from the pretty tunnel's mouth north-west through the complete part of
        /// the world, round the far west where it's coming apart, and back east to the connector's
        /// mouth, where nothing is left.
        /// </summary>
        static List<Vector2> WorldPath()
        {
            var through = new[]
            {
                new Vector2(-BranchX, AreaEdgeZ - .5f), new Vector2(-BranchX, 101), new Vector2(-40, 116), new Vector2(-58, 128),
                new Vector2(-84, 134), new Vector2(-106, 148), new Vector2(-116, 170), new Vector2(-106, 192), new Vector2(-82, 202),
                new Vector2(-58, 197), new Vector2(-38, 186), new Vector2(-24, ConnectorWorldZ + .5f), new Vector2(-AreaInnerX + .5f, ConnectorWorldZ),
            };
            var points = new List<Vector2>();
            for (int i = 0; i < through.Length - 1; i++)
            {
                Vector2 a = through[Mathf.Max(0, i - 1)], b = through[i], c = through[i + 1], d = through[Mathf.Min(through.Length - 1, i + 2)];
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(b, c) / 1.2f));
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps;   // Catmull-Rom
                    points.Add(.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t));
                }
            }
            points.Add(through[^1]);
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
        /// A tall sheet of paper facing into the area. Its face is on <paramref name="line"/> (z if
        /// alongX, else x); <paramref name="outward"/> (+1 or -1) points away from the area; it runs
        /// from..to along the other axis. One-sided, so from outside (the garden, say) it can't be seen.
        /// </summary>
        static void PaperSheet(Transform parent, string name, bool alongX, float line, float outward, float from, float to, float floor, Material material)
        {
            Vector3 away = alongX ? new Vector3(0, 0, outward) : new Vector3(outward, 0, 0);
            float y0 = floor - 1, y1 = floor + PaperHeight;
            Vector3 centre = alongX ? new Vector3((from + to) * .5f, (y0 + y1) * .5f, line) : new Vector3(line, (y0 + y1) * .5f, (from + to) * .5f);
            Prop(name, PrimitiveType.Quad, parent, centre, new Vector3(to - from, y1 - y0, 1), material, Quaternion.LookRotation(away).eulerAngles);
        }

        /// <summary>
        /// A paper sheet (see <see cref="PaperSheet"/>) with a round hole for a tunnel mouth, centred
        /// on <paramref name="door"/> along the wall and <paramref name="centreY"/> up; the floor cuts
        /// off its bottom. A short paper sleeve lines the hole back into the felt, with a flat floor.
        /// </summary>
        static void RoundHoleWall(Transform parent, string name, bool alongX, float line, float outward, float from, float to, float door,
            float centreY, float radius, float floor, Material material)
        {
            float bottom = floor - 1, top = floor + PaperHeight, square = radius + 1;
            Vector3 away = alongX ? new Vector3(0, 0, outward) : new Vector3(outward, 0, 0);
            Vector3 At(float along, float y, float depth = 0) =>
                alongX ? new Vector3(along, y, line + outward * depth) : new Vector3(line + outward * depth, y, along);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            // Front faces toward `facing`.
            void Triangle(int a, int b, int c, Vector3 facing)
            {
                bool faces = Vector3.Dot(Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]), facing) >= 0;
                triangles.Add(a);
                triangles.Add(faces ? b : c);
                triangles.Add(faces ? c : b);
            }
            void Rectangle(float a0, float a1, float y0, float y1)
            {
                if (a1 - a0 < .01f || y1 - y0 < .01f) return;
                int s = vertices.Count;
                vertices.Add(At(a0, y0)); vertices.Add(At(a1, y0)); vertices.Add(At(a0, y1)); vertices.Add(At(a1, y1));
                Triangle(s, s + 1, s + 2, -away);
                Triangle(s + 1, s + 3, s + 2, -away);
            }
            Rectangle(from, door - square, bottom, top);
            Rectangle(door + square, to, bottom, top);
            Rectangle(door - square, door + square, centreY + square, top);
            Rectangle(door - square, door + square, bottom, centreY - square);
            // The square round the hole: from the circle out to the square's edge.
            const int segments = 64;
            int ring = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 edge = d * square / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
                vertices.Add(At(door + d.x * radius, centreY + d.y * radius));
                vertices.Add(At(door + edge.x, centreY + edge.y));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = ring + i * 2;
                Triangle(a, a + 1, a + 2, -away);
                Triangle(a + 1, a + 3, a + 2, -away);
            }
            // The sleeve, facing its axis. Below the floor it's flattened into a floor.
            int sleeve = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2;
                float y = Mathf.Max(floor + .01f, centreY + Mathf.Sin(a) * radius);
                vertices.Add(At(door + Mathf.Cos(a) * radius, y, -.02f));
                vertices.Add(At(door + Mathf.Cos(a) * radius, y, SleeveDepth));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = sleeve + i * 2;
                Vector3 mid = (vertices[a] + vertices[a + 3]) * .5f;
                Vector3 axis = At(door, Mathf.Max(floor + .5f, centreY), SleeveDepth * .5f);
                Triangle(a, a + 1, a + 2, axis - mid);
                Triangle(a + 1, a + 3, a + 2, axis - mid);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            var white = new Color[vertices.Count];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            mesh.colors = white;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var filter = MeshObject(name, parent, material, false);
            filter.sharedMesh = mesh;
            filter.GetComponent<MeshRenderer>().receiveShadows = false;
        }

        // ------------------------------------------------------------------ the night garden (stage 4)

        // Seen from straight above (course +Z at the top), the garden draws an elephant's face:
        // a hedged head with a glowing border, ears of glowing blue flowers (pink inside), lotus-pond
        // eyes ringed by pumpkin lanterns, white flower tusks, and a lamp-lit gravel trunk that curls
        // down to the nasty tunnel's door (the trunk's tip) through a wisteria pergola and over an
        // iron bridge. It wears a giant Santa hat. Round it: a fountain plaza, meadows of
        // glowing flowers, ferns, topiaries, red-blossom trees, a moon garden and a dark treeline.
        const float GardenEastX = 88, GardenNorthZ = 172;
        // The face follows a cartoon elephant-face drawing: a round head, small low eyes, rounded
        // ear flaps behind the head, thick tusks over the head's lower edge, and a trunk that hangs
        // down and curls to the left.
        static readonly Vector2 HeadCenter = new Vector2(51.4f, 140), HeadRadii = new Vector2(16.5f, 16.5f);
        static readonly Vector2 EyeLeft = new Vector2(45.2f, 138.8f), EyeRight = new Vector2(57.6f, 138.8f);
        const float EyeRadius = 1.9f;
        // The trunk's silhouette, from its right edge at the head, clockwise round the curl, to its
        // left edge at the head. The trunk path runs up its middle.
        static readonly Vector2[] TrunkOutline = { new(58.2f, 125.5f), new(58f, 124f), new(57.7f, 122.5f), new(56.8f, 121f), new(56f, 119.5f), new(55f, 118.2f), new(53.5f, 116.7f),
                                                   new(51.2f, 115.2f), new(47.6f, 113.9f), new(44f, 113.6f), new(40.5f, 113.9f), new(36.5f, 115.2f), new(34.1f, 116.7f), new(33.2f, 118.2f),
                                                   new(34.1f, 119.7f), new(37f, 119.6f), new(40.7f, 119.6f), new(43.3f, 120.4f), new(44.5f, 121f), new(45.1f, 122.5f), new(45.6f, 124f), new(45.8f, 125.3f) };
        // The left tusk's centre line and full width at each point, from its base inside the head to
        // its tip; mirrored for the right.
        static readonly Vector3[] TuskLeft = { new(45.1f, 129.9f, 5f), new(43f, 129.1f, 7.1f), new(41.5f, 128.1f, 6.6f), new(40f, 126.8f, 4.8f), new(38.7f, 126.1f, 4f),
                                               new(37.2f, 125.6f, 3.1f), new(35.7f, 125.4f, 2.5f), new(34.4f, 125.5f, 1.5f), new(33.6f, 125.6f, .3f) };
        // The Santa hat: its fur brim follows the crown of the head between the ears (degrees round
        // the head, and how far out from the head hedge), and its body flops over to the right, the
        // pompom above the right ear.
        const float HatBrimFrom = 54, HatBrimTo = 126, HatBrimOut = .6f, HatBrimWidth = 4;
        static readonly Vector2[] HatBodyKeys = { new(51.4f, 156.2f), new(52.4f, 160.8f), new(55.2f, 165f), new(59.6f, 167.8f), new(64.4f, 168.2f), new(68f, 166.4f) };
        static readonly Vector2 PlazaCenter = new Vector2(69, 107.5f);
        const float StreamZ = 100, TallHedge = 9, LowHedge = 4.5f, BoundaryThickness = 1.6f;
        static readonly Vector2 RevealTrigger = new Vector2(51.4f, 140.5f);
        static readonly Color GardenSky = new Color(.012f, .018f, .05f);
        static Rect GardenRect => Rect.MinMaxRect(AreaInnerX, AreaEdgeZ, GardenEastX, GardenNorthZ);

        static GardenFlora.Species Sp(GardenFlora.Kind kind, Color color, float glow, float weight = 1, float size = 1) =>
            new GardenFlora.Species { kind = kind, color = color, glow = glow, weight = weight, size = size };

        /// <summary>Builds the garden. Adds what the elephant can't walk through to the lists.</summary>
        static void BuildGarden(Transform course, float floor, float width, float connectorRoof, Materials m, List<Vector3> obstacles, List<CircusPath.Wall> walls)
        {
            var t = new GameObject("Garden").transform;
            t.SetParent(course, false);
            var random = new Random(31);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            float body = width * .5f;   // the elephant's half-width

            var g = new GameObject("Garden Hedges, Paths and Things");
            g.transform.SetParent(t, false);
            g.AddComponent<MeshFilter>();
            var renderer = g.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { m.hedge, m.gravel, m.water, m.foliage, m.blueFlower, m.whiteFlower, m.pumpkin, m.bark, m.blossom, m.glow, m.moon,
                                               m.iron, m.lamp, m.stone, m.ornament, m.hatBush };
            var garden = g.AddComponent<GardenMeshes>();
            garden.floor = floor;

            var f = new GameObject("Garden Flowers");
            f.transform.SetParent(t, false);
            f.AddComponent<MeshFilter>();
            var floraRenderer = f.AddComponent<MeshRenderer>();
            floraRenderer.sharedMaterial = m.plant;
            floraRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var flora = f.AddComponent<GardenFlora>();
            flora.floor = floor;
            flora.bounds = Rect.MinMaxRect(AreaInnerX + .9f, AreaEdgeZ + .9f, GardenEastX - .9f, GardenNorthZ - .9f);

            var hedges = new List<GardenMeshes.Hedge>();
            var pumpkins = new List<GardenMeshes.Pumpkin>();
            var pools = new List<GardenMeshes.LightPool>();
            var paths = new List<GardenMeshes.Strip>();
            var ponds = new List<Vector3>();
            var topiaries = new List<GardenMeshes.Topiary>();
            var lampPosts = new List<GardenMeshes.LampPost>();
            var arches = new List<GardenMeshes.Arch>();
            var trees = new List<GardenMeshes.BlossomTree>();
            var patches = new List<GardenFlora.Patch>();
            var strands = new List<GardenFlora.Strand>();
            var clear = new List<GardenFlora.Clear>();
            Color lantern = new Color(1f, .42f, .08f), warm = new Color(1f, .6f, .25f);
            int lightCount = 0;

            void AddHedge(Vector2[] points, float height, float thickness, float baseHeight = 0, bool blocks = true, bool closed = false)
            {
                hedges.Add(new GardenMeshes.Hedge { points = points, height = height, thickness = thickness, baseHeight = baseHeight, closed = closed });
                if (!blocks) return;
                AddWalls(walls, points, thickness * .5f + body + .25f);
                if (closed) walls.Add(new CircusPath.Wall { a = points[points.Length - 1], b = points[0], radius = thickness * .5f + body + .25f });
            }
            void Pumpkin(Vector2 at, float size, Vector2 facing, bool solid = true, float glow = .3f)
            {
                pumpkins.Add(new GardenMeshes.Pumpkin { position = Flat(at, floor), size = size, facing = facing });
                pools.Add(new GardenMeshes.LightPool { position = at, radius = size * 3.4f, color = lantern * glow });
                if (solid) obstacles.Add(new Vector3(at.x, at.y, size + body));
            }
            // A Victorian lamp post with a pool of light; every other one has a real light.
            Vector3 Lamp(Vector2 at, float height = 3.2f, bool light = true)
            {
                lampPosts.Add(new GardenMeshes.LampPost { position = at, height = height });
                pools.Add(new GardenMeshes.LightPool { position = at, radius = 3.2f, color = warm * .2f });
                obstacles.Add(new Vector3(at.x, at.y, .22f + body));
                if (light) { PointLight("Lamp Post Light", t, Flat(at, floor + height - .25f), new Color(1f, .72f, .42f), 6, 9); lightCount++; }
                return Flat(at, floor + height - .62f);   // where a string of lights hangs from
            }
            void Tree(Vector2 at, float height)
            {
                trees.Add(new GardenMeshes.BlossomTree { position = at, height = height, seed = random.Next() });
                obstacles.Add(new Vector3(at.x, at.y, height * .085f + body + .2f));
                pools.Add(new GardenMeshes.LightPool { position = at, radius = height * .45f, color = new Color(1f, .25f, .3f) * .06f });
            }
            void Topiary(Vector2 at, GardenMeshes.TopiaryShape shape, float height, bool urn)
            {
                topiaries.Add(new GardenMeshes.Topiary { position = at, shape = shape, height = height, urn = urn });
                obstacles.Add(new Vector3(at.x, at.y, (urn ? .55f : height * .2f) + body));
            }
            void Path(Vector2[] points, float w0, float w1)
            {
                paths.Add(new GardenMeshes.Strip { points = points, width = w0, endWidth = w1 });
                clear.Add(new GardenFlora.Clear { line = points, halfWidth = Mathf.Max(w0, w1) * .5f + .25f });
            }

            // ---- ground, boundary hedges, the thicket and the backdrop

            // Lawn, inside the garden and on past the north and east hedges, under the treeline.
            Prop("Lawn", PrimitiveType.Cube, t, new Vector3((AreaInnerX - .8f + 112) * .5f, floor - .5f, (AreaEdgeZ - .8f + 200) * .5f),
                 new Vector3(112 - AreaInnerX + .8f, 1, 200 - AreaEdgeZ + .8f), m.lawn);
            m.lawn.SetTextureScale("_BaseMap", new Vector2((112 - AreaInnerX) / 3.5f, (200 - AreaEdgeZ) / 3.5f));

            // Tall south and west hedges hide the tunnels and frame the doorways; lower north and east ones.
            float hw = doorWidth * .5f, half = BoundaryThickness * .5f;
            float south = AreaEdgeZ - half, west = AreaInnerX - half, north = GardenNorthZ + half, east = GardenEastX + half;
            // The two tunnels come in through round holes in the hedge, the size of their round felt
            // mouths, so from inside a tunnel there's no flat wall or square doorway, only the garden.
            // Over and beside each hole the hedge is built in thin upright slices that follow the circle.
            void RoundDoor(Vector2 centre, Vector2 along, float radius, float centreHeight)
            {
                float cy = centreHeight - floor;
                int slices = Mathf.CeilToInt(radius * 2 / .18f);
                float w = radius * 2 / slices;
                for (int i = 0; i < slices; i++)
                {
                    float x0 = -radius + i * w, x1 = x0 + w;
                    float near = x0 < 0 && x1 > 0 ? 0 : Mathf.Min(Mathf.Abs(x0), Mathf.Abs(x1));
                    float rise = Mathf.Sqrt(Mathf.Max(0, radius * radius - near * near));
                    Vector2[] slice = { centre + along * (x0 - .03f), centre + along * (x1 + .03f) };
                    float above = cy + rise;
                    if (above < TallHedge - .2f) AddHedge(slice, TallHedge - above, BoundaryThickness, above, false);
                    float below = cy - rise;
                    if (below > .15f) AddHedge(slice, below, BoundaryThickness, 0, false);
                }
                // An iron hoop just inside the hole, with little curls hanging from its top half.
                Vector3 n = Flat(Vector2.Perpendicular(along), 0), side = Flat(along, 0);
                Vector3 origin = Flat(centre, floor) + n * (half + .1f);
                float hoop = radius - .2f;
                Vector3 previous = default;
                for (int i = 0; i <= 32; i++)
                {
                    float a = i / 32f * Mathf.PI * 2;
                    Vector3 p = origin + side * Mathf.Cos(a) * hoop + Vector3.up * (cy + Mathf.Sin(a) * hoop);
                    if (i > 0 && p.y > floor && previous.y > floor) Strut(t, previous, p, .07f, m.iron);
                    if (i % 4 == 2 && Mathf.Sin(a) > .3f) Strut(t, p, p + Vector3.down * .4f - side * Mathf.Cos(a) * .15f, .03f, m.iron);
                    previous = p;
                }
            }
            // (The connector's hole is a little tighter than its backdrop gap at the End of the World,
            // so its felt, which drifts off-centre, never leaves a gap to see through.)
            float nastyHole = nastyMouthHalfWidth, connectorHole = connectorMouthHalfWidth - connectorDrift * .5f;
            AddHedge(Line(new Vector2(west - half, south), new Vector2(BranchX - nastyHole, south)), TallHedge, BoundaryThickness, 0, false);
            AddHedge(Line(new Vector2(BranchX + nastyHole, south), new Vector2(east + half, south)), TallHedge, BoundaryThickness, 0, false);
            RoundDoor(new Vector2(BranchX, south), Vector2.right, nastyHole, nastyMouthCentre);
            AddHedge(Line(new Vector2(west, south), new Vector2(west, ConnectorZ - connectorHole)), TallHedge, BoundaryThickness, 0, false);
            AddHedge(Line(new Vector2(west, ConnectorZ + connectorHole), new Vector2(west, north + half)), TallHedge, BoundaryThickness, 0, false);
            RoundDoor(new Vector2(west, ConnectorZ), Vector2.up, connectorHole, connectorMouthCentre);
            AddHedge(Line(new Vector2(west, north), new Vector2(east + half, north)), LowHedge, BoundaryThickness, 0, false);
            AddHedge(Line(new Vector2(east, south), new Vector2(east, north)), LowHedge, BoundaryThickness, 0, false);
            // Beyond the west hedge, a deep thicket over the connector tunnel, so that from the
            // overhead reveal the face is framed by hedge and not by the tunnel's outside. Its crown
            // is far enough back that, from inside the garden, the west hedge hides it. It starts just
            // above the tunnel's roof (any lower and its sides would cut across the inside of the
            // tunnel). It reaches from the End of the World's wall to over the west hedge's crown, so
            // there's no gap at either side to see the tunnel through.
            float thicketWest = -AreaInnerX + FacadeDepth + .3f;
            float thicketBase = connectorRoof + .15f, thicketTop = Mathf.Max(TallHedge + 1.5f, thicketBase + 1);
            float thicketNorth = Mathf.Max(north + half, ConnectorWorldZ + 6);
            AddHedge(Line(new Vector2((thicketWest + west) * .5f, south - half), new Vector2((thicketWest + west) * .5f, thicketNorth)),
                     thicketTop - thicketBase, west - thicketWest, thicketBase, false);
            // The End of the World's paper only faces into it, so from here you'd see straight into its
            // white. A night-coloured backdrop on the outside of its east wall (open for the connector
            // tunnel) keeps the garden's sky dark that way.
            {
                float x = -AreaInnerX + FacadeDepth + .15f, z0 = AreaEdgeZ - FacadeDepth, z1 = VoidNorthZ + FacadeDepth, top = floor + PaperHeight + 1;
                void Backdrop(float a, float b, float y0, float y1) =>
                    Prop("Night Backdrop", PrimitiveType.Cube, t, new Vector3(x, (y0 + y1) * .5f, (a + b) * .5f), new Vector3(.2f, y1 - y0, b - a), m.night);
                Backdrop(z0, ConnectorWorldZ - connectorMouthHalfWidth, floor - 1, top);
                Backdrop(ConnectorWorldZ + connectorMouthHalfWidth, z1, floor - 1, top);
                Backdrop(ConnectorWorldZ - connectorMouthHalfWidth, ConnectorWorldZ + connectorMouthHalfWidth, connectorMouthTop, top);
            }

            // Scallops of fairy lights along the inside of the boundary hedges, just under their tops
            // (skipping the doorways).
            void HedgeLights(Vector2 a, Vector2 b, float height, Vector2 inward)
            {
                float length = Vector2.Distance(a, b);
                int n = Mathf.Max(1, Mathf.RoundToInt(length / 3.4f));
                var points = new List<Vector3>();
                for (int i = 0; i <= n; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)n) + inward * (half + .08f);
                    bool door = Vector2.Distance(p, new Vector2(BranchX, AreaEdgeZ)) < nastyHole + .6f || Vector2.Distance(p, new Vector2(AreaInnerX, ConnectorZ)) < connectorHole + .6f;
                    if (door)
                    {
                        if (points.Count > 1) strands.Add(new GardenFlora.Strand { points = points.ToArray(), sag = .14f, spacing = .26f, color = new Color(1f, .8f, .5f), color2 = new Color(1f, .6f, .85f), glow = 1 });
                        points.Clear();
                        continue;
                    }
                    points.Add(Flat(p, floor + height - .35f));
                }
                if (points.Count > 1) strands.Add(new GardenFlora.Strand { points = points.ToArray(), sag = .14f, spacing = .26f, color = new Color(1f, .8f, .5f), color2 = new Color(1f, .6f, .85f), glow = 1 });
            }
            HedgeLights(new Vector2(west, south), new Vector2(east, south), TallHedge, Vector2.up);
            HedgeLights(new Vector2(west, south), new Vector2(west, north), TallHedge, Vector2.right);
            HedgeLights(new Vector2(west, north), new Vector2(east, north), LowHedge, Vector2.down);
            HedgeLights(new Vector2(east, south), new Vector2(east, north), LowHedge, Vector2.left);

            // A fir treeline beyond the north and east hedges, dressed for Christmas (GardenMeshes.christmasTrees).
            var conifers = new List<Vector3>();
            for (float x = AreaInnerX + 1.5f; x < east + 18; x += R(3.2f, 4.6f))
                for (int row = 0; row < 2; row++)
                    conifers.Add(new Vector3(x + R(-1, 1), north + 3.5f + row * 5.5f + R(-1, 1), R(11, 19)));
            for (float z = AreaEdgeZ - 6; z < north + 2; z += R(3.2f, 4.6f))
                for (int row = 0; row < 2; row++)
                    conifers.Add(new Vector3(east + 3.5f + row * 5.5f + R(-1, 1), z + R(-1, 1), R(11, 19)));
            // West of the tall west hedge the connector tunnel leaves no room for trees on the ground,
            // so a forest stands on top of the thicket that covers it: staggered rows from the hedge
            // back toward the End of the World, rising whole over the hedge (as thick as the east
            // treeline) instead of just their tips poking out of the thicket. The front row keeps its
            // skirts behind the hedge's garden face; the back rows still fill the overhead reveal.
            // (Its own random stream, so the rest of the garden's layout doesn't shift.)
            var raisedConifers = new List<Vector4>();
            var forestRandom = new Random(97);
            float F(float a, float b) => a + (float)forestRandom.NextDouble() * (b - a);
            float thicketCrown = thicketBase + (thicketTop - thicketBase) * .85f - .1f;
            int lane = 0;
            for (float x = west - 4; x > -6; x -= F(4.2f, 4.8f), lane++)
                for (float z = south + 1.5f + (lane % 2) * 1.9f + F(0, .8f); z < north + 6; z += F(3.4f, 4.3f))
                    raisedConifers.Add(new Vector4(x + F(-.7f, .7f), z + F(-.6f, .6f), F(9.5f, 14), thicketCrown));
            for (float z = 127; z < north + 2; z += R(3.6f, 5)) { R(0, 1); R(0, 1); }   // the old ground row's draws, so later R() values stay put
            // Taller firs rising over the south hedge, east of the tunnels, so the sky above it isn't bare.
            for (float x = 40; x < east + 4; x += R(3.6f, 5))
                conifers.Add(new Vector3(x, south - 6 + R(-.4f, .4f), R(13, 17)));

            // Lawn everywhere: grass tufts, with tiny glowing star flowers scattered through.
            patches.Add(new GardenFlora.Patch
            {
                name = "Lawn", density = 1.15f,
                polygon = new[] { new Vector2(AreaInnerX, AreaEdgeZ), new Vector2(GardenEastX, AreaEdgeZ), new Vector2(GardenEastX, GardenNorthZ), new Vector2(AreaInnerX, GardenNorthZ) },
                species = new[] { Sp(GardenFlora.Kind.Grass, default, 0, 30), Sp(GardenFlora.Kind.Sparkle, new Color(.75f, .9f, 1f), 1, .7f), Sp(GardenFlora.Kind.Sparkle, new Color(1f, .85f, .5f), 1, .4f) },
            });

            // ---- the trunk: from the nasty tunnel's door, through a wisteria pergola, over the bridge, up into the head

            // Past the fork it heads north, turns in through the curled tip of the trunk, runs along
            // the curl and then straight up the middle of the trunk into the head, so the path itself
            // draws the trunk.
            Vector2[] trunk = Smooth(new[] { new Vector2(BranchX, AreaEdgeZ - .6f), new Vector2(BranchX, 96.5f), new Vector2(30.2f, StreamZ), new Vector2(30.6f, 103.2f),
                                             new Vector2(31.6f, 107), new Vector2(31.2f, 111), new Vector2(31.6f, 114.6f), new Vector2(33.6f, 117.1f),
                                             new Vector2(37.2f, 117.4f), new Vector2(42, 117), new Vector2(46.4f, 116.9f), new Vector2(49.6f, 118),
                                             new Vector2(51.1f, 120.2f), new Vector2(HeadCenter.x, 124.5f) }, 8);
            const float tipWidth = 4, topWidth = 4.4f;
            Path(trunk, tipWidth, topWidth);
            float trunkLength = PolylineLength(trunk);
            float PathHalf(float s) => Mathf.Lerp(tipWidth, topWidth, s / trunkLength) * .5f;
            // The two paths that branch off the trunk: west to the connector's door, and east to the
            // fountain plaza (both laid further down).
            Vector2[] sidePath = Smooth(new[] { new Vector2(AreaInnerX - .6f, ConnectorZ), new Vector2(19, 111.8f), new Vector2(24, 110.8f), new Vector2(28.5f, 109), new Vector2(32.6f, 107) }, 6);
            Vector2[] plazaPath = Smooth(new[] { new Vector2(30.8f, 104.4f), new Vector2(36, 105), new Vector2(44, 105.4f), new Vector2(52, 106), new Vector2(59, 106.9f), new Vector2(PlazaCenter.x - 4.4f, PlazaCenter.y) }, 6);
            // Their mouths, where each one's centre line leaves the trunk's edge. The trunk's
            // pumpkins, lamps and fairy lights leave a gap there, so the way in is open.
            var mouths = new List<(Vector2 at, float half)>();
            foreach (var (branch, branchHalf) in new[] { (sidePath, 1.8f), (plazaPath, 1.2f) })
            {
                bool fromStart = DistanceToPolyline(trunk, branch[0]) < DistanceToPolyline(trunk, branch[^1]);
                for (int k = 0; k < branch.Length; k++)
                {
                    Vector2 q = branch[fromStart ? k : branch.Length - 1 - k];
                    if (DistanceToPolyline(trunk, q) < 2.3f) continue;
                    mouths.Add((q, branchHalf));
                    break;
                }
            }
            bool AtMouth(Vector2 q) { foreach (var (at, mouthHalf) in mouths) if (Vector2.Distance(q, at) < mouthHalf + 1.5f) return true; return false; }
            // Pumpkin lanterns all the way up both sides (not on the bridge, nor across a branch's mouth).
            for (float s = 1.2f; s < trunkLength - 1; s += 1.7f)
            {
                var (p, tangent) = Sample(trunk, s);
                if (Mathf.Abs(p.y - StreamZ) < 2.6f) continue;
                Vector2 right = new Vector2(tangent.y, -tangent.x);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector2 q = p + right * side * (PathHalf(s) + .55f);
                    if (!AtMouth(q) && DistanceToPolyline(TrunkOutline, q) > 1) Pumpkin(q, R(.38f, .5f), -right * side);
                }
            }
            // Lamp posts, alternating sides, joined by strings of fairy lights on each side; a gap
            // in a row (at a branch's mouth) ends one string and starts the next.
            var lightRuns = new[] { new List<Vector3>(), new List<Vector3>() };   // left, right
            void EndRun(List<Vector3> run)
            {
                if (run.Count > 1)
                    strands.Add(new GardenFlora.Strand { points = run.ToArray(), sag = .08f, spacing = .3f, color = new Color(1f, .78f, .45f), color2 = new Color(1f, .55f, .75f), glow = 1 });
                run.Clear();
            }
            int lampIndex = 0;
            for (float s = 10.5f; s < trunkLength - 2; s += 4.2f, lampIndex++)
            {
                var (p, tangent) = Sample(trunk, s);
                Vector2 right = new Vector2(tangent.y, -tangent.x);
                foreach (float side in new[] { -1f, 1f })
                {
                    var run = lightRuns[side > 0 ? 1 : 0];
                    Vector2 q = p + right * side * (PathHalf(s) + 1.35f);
                    if (AtMouth(q) || DistanceToPolyline(TrunkOutline, q) < 1.1f) { EndRun(run); continue; }
                    run.Add(Lamp(q, 3.2f, (lampIndex + (side > 0 ? 1 : 0)) % 2 == 0));
                }
            }
            foreach (var run in lightRuns) EndRun(run);
            // The wisteria pergola at the entrance: three tall iron arches hung with glowing purple
            // flowers, high and wide enough that the hanging flowers (lowest about 8.2 up) clear the
            // elephant's back and the chase camera (about 6.4 up as it follows the elephant in), so
            // the canopy is a fringe at the top of the view, not a curtain. Set between the
            // pumpkins, and short of the bridge.
            for (int i = 0; i < 3; i++)
            {
                float s = 2.05f + i * 1.55f;
                var (p, tangent) = Sample(trunk, s);
                Vector2 right = new Vector2(tangent.y, -tangent.x);
                float span = PathHalf(s) + 1.2f;
                var arch = new GardenMeshes.Arch { a = p - right * span, b = p + right * span, height = 9.5f };
                arches.Add(arch);
                foreach (var foot in new[] { arch.a, arch.b }) obstacles.Add(new Vector3(foot.x, foot.y, .12f + body));
                strands.Add(new GardenFlora.Strand { points = GardenMeshes.ArchCurve(arch, floor, 10), sag = 0, spacing = .2f, flowers = true, length = .8f,
                                                     color = new Color(.55f, .32f, 1f), color2 = new Color(.85f, .5f, 1f), glow = .75f });
            }
            // Garlands between the arches' crowns.
            {
                var crowns = new List<Vector3>();
                foreach (var a in arches) { var c = GardenMeshes.ArchCurve(a, floor, 10); crowns.Add(c[5]); }
                strands.Add(new GardenFlora.Strand { points = crowns.ToArray(), sag = .12f, spacing = .3f, flowers = true, length = .5f,
                                                     color = new Color(.6f, .35f, 1f), color2 = new Color(.9f, .55f, 1f), glow = .75f });
            }
            PointLight("Pergola Glow", t, Flat(Sample(trunk, 3.6f).point, floor + 8.3f), new Color(.75f, .5f, 1f), 7, 11); lightCount++;
            // Clusters of big pumpkins and two cone topiaries either side of the door.
            foreach (float side in new[] { -1f, 1f })
            {
                Topiary(new Vector2(BranchX + side * 5.2f, AreaEdgeZ + 1.6f), GardenMeshes.TopiaryShape.Cone, 3.4f, true);
                Pumpkin(new Vector2(BranchX + side * 6.7f, AreaEdgeZ + 1.2f), .7f, Vector2.up);
                Pumpkin(new Vector2(BranchX + side * 7.7f, AreaEdgeZ + 2.2f), .5f, new Vector2(-side, 1));
            }
            // The stream, crossing near the door, and the arched iron bridge that carries the trunk over it.
            var stream = new List<Vector2>();
            for (float x = west - half; x <= east + half; x += .8f)
            {
                float calm = Mathf.Clamp01(Mathf.Abs(x - BranchX) / 5 - .6f);
                float dip = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(46, 60, x)) * 3.2f;
                stream.Add(new Vector2(x, StreamZ + Mathf.Sin(x * .3f) * .6f * calm - dip));
            }
            garden.streams = new[] { new GardenMeshes.Strip { points = stream.ToArray(), width = 3 } };
            clear.Add(new GardenFlora.Clear { line = stream.ToArray(), halfWidth = 1.5f });
            patches.Add(new GardenFlora.Patch { name = "Stream Lotus", line = stream.ToArray(), width = 2.4f, density = .45f, onWater = true, ignoreClear = true,
                                                species = new[] { Sp(GardenFlora.Kind.Lotus, new Color(1f, .55f, .8f), .8f), Sp(GardenFlora.Kind.Lotus, new Color(.95f, .95f, 1f), .8f) } });
            patches.Add(new GardenFlora.Patch { name = "Stream Banks", line = stream.ToArray(), width = 6.5f, density = 1.6f, edgeThin = .6f,
                                                species = new[] { Sp(GardenFlora.Kind.Fern, new Color(.3f, 1f, .85f), .4f, 3), Sp(GardenFlora.Kind.Bell, new Color(.3f, .9f, 1f), .8f, 1), Sp(GardenFlora.Kind.Leaves, default, 0, 2) } });
            for (float x = west + 2; x < east - 2; x += 5)
                pools.Add(new GardenMeshes.LightPool { position = new Vector2(x, StreamZ - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(46, 60, x)) * 3.2f), radius = 2.6f, color = new Color(.25f, .5f, 1f) * .08f });
            IronBridge(t, new Vector2(30.2f, StreamZ), floor, m, walls, body, pools);
            clear.Add(new GardenFlora.Clear { line = new[] { new Vector2(30.2f, StreamZ) }, halfWidth = 3.2f });

            // ---- the face

            // Tusks (needed first, to keep the head's lanterns off them).
            var tusks = new[] { TuskLeft, Array.ConvertAll(TuskLeft, k => new Vector3(2 * HeadCenter.x - k.x, k.y, k.z)) };
            bool OnTusk(Vector2 q)
            {
                foreach (var tusk in tusks)
                    for (int i = 1; i < tusk.Length; i++)
                    {
                        Vector2 a = new Vector2(tusk[i - 1].x, tusk[i - 1].y), ab = new Vector2(tusk[i].x, tusk[i].y) - a;
                        float u = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                        if (Vector2.Distance(q, a + ab * u) < Mathf.Lerp(tusk[i - 1].z, tusk[i].z, u) * .5f + .6f) return true;
                    }
                return false;
            }

            // The head: a round hedge, whole but for where the trunk hangs from it and where each tusk
            // crosses it (so the tusks lie over the outline), with a band of little glowing flowers and
            // pumpkin lanterns along its inside, so the outline glows from above.
            foreach (var (from, to) in new[] { (-35f, 215f), (235f, 249f), (295f, 305f) })
            {
                Vector2[] arc = EllipseArc(HeadCenter, HeadRadii, 0, from, to);
                AddHedge(arc, 1.5f, 1.1f);
                var border = Array.ConvertAll(arc, p => p + (HeadCenter - p).normalized * 1.5f);
                patches.Add(new GardenFlora.Patch { name = "Head Border", line = border, width = 1.2f, density = 9,
                                                    species = new[] { Sp(GardenFlora.Kind.Daisy, new Color(1f, .9f, .7f), .8f, 2, .8f), Sp(GardenFlora.Kind.Sparkle, new Color(1f, .8f, .45f), 1, 2, 1.4f) } });
                float arcLength = PolylineLength(arc);
                int count = Mathf.Max(2, Mathf.RoundToInt(arcLength / 3.2f) + 1);
                for (int i = 0; i < count; i++)
                {
                    var (p, _) = Sample(arc, arcLength * i / (count - 1));
                    Vector2 inward = (HeadCenter - p).normalized;
                    Vector2 q = p + inward * 2.6f;
                    if (OnTusk(q)) continue;
                    Pumpkin(q, .3f, inward, true, .34f);
                }
            }

            // Inside the head: a soft carpet of little lavender flowers, so from overhead the face is a
            // pale violet glow between the blue ears, and two small rosy cheeks beside the eyes.
            var headCarpet = new[] { Sp(GardenFlora.Kind.Daisy, new Color(.8f, .7f, 1f), .85f, 2, .75f), Sp(GardenFlora.Kind.Sparkle, new Color(.88f, .8f, 1f), 1, 2.5f, 1.2f),
                                     Sp(GardenFlora.Kind.Bell, new Color(.7f, .55f, 1f), .8f, 1, .75f), Sp(GardenFlora.Kind.Orb, new Color(.92f, .85f, 1f), 1, .6f, .7f) };
            patches.Add(new GardenFlora.Patch { name = "Head", center = HeadCenter, radii = HeadRadii - new Vector2(2.4f, 2.4f), density = 3.4f, edgeThin = .15f, species = headCarpet });
            foreach (var eye in new[] { EyeLeft, EyeRight })
                patches.Add(new GardenFlora.Patch
                {
                    name = "Cheek", center = new Vector2(eye.x + Mathf.Sign(eye.x - HeadCenter.x) * 2.4f, eye.y - 4.6f), radii = new Vector2(2.2f, 1.5f), density = 6, edgeThin = .4f,
                    species = new[] { Sp(GardenFlora.Kind.Tulip, new Color(1f, .42f, .62f), .7f, 2, .8f), Sp(GardenFlora.Kind.Orb, new Color(1f, .55f, .75f), 1, 1, .8f),
                                      Sp(GardenFlora.Kind.Daisy, new Color(1f, .7f, .82f), .6f, 1, .8f) },
                });

            // The trunk: the same lavender carpet in its silhouette, hanging from between the tusks and
            // curling to the left, edged with a low clipped hedge and a band of warm little flowers like
            // the head's. The edging is only ankle-high and doesn't block (the trunk path runs in
            // through its bottom); it's left out where the path crosses it.
            {
                patches.Add(new GardenFlora.Patch { name = "Trunk", polygon = TrunkOutline, density = 4.2f, species = headCarpet });
                Vector2[] edging = Smooth(TrunkOutline, 4);
                var crossings = new List<Vector2>();
                for (int i = 1; i < edging.Length; i++)
                    for (int j = 1; j < trunk.Length; j++)
                        if (SegmentsCross(edging[i - 1], edging[i], trunk[j - 1], trunk[j], out Vector2 x)) crossings.Add(x);
                var pieces = new List<Vector2[]> { edging };
                foreach (var x in crossings)
                {
                    var cut = new List<Vector2[]>();
                    foreach (var piece in pieces) cut.AddRange(CutAround(piece, x, 2.8f));
                    pieces = cut;
                }
                foreach (var piece in pieces)
                {
                    if (piece.Length < 2) continue;
                    AddHedge(piece, .5f, .55f, 0, false);
                    patches.Add(new GardenFlora.Patch { name = "Trunk Border", line = piece, width = 1.1f, density = 8,
                                                        species = new[] { Sp(GardenFlora.Kind.Daisy, new Color(1f, .9f, .7f), .8f, 2, .8f), Sp(GardenFlora.Kind.Sparkle, new Color(1f, .8f, .45f), 1, 2, 1.4f) } });
                }
                // Three wrinkles across it, as in the drawing: arcs of dark violet flowers laid right
                // across the path and the carpet, so they show as dark lines from overhead.
                foreach (var wrinkle in new[] { new[] { new Vector2(47.3f, 128.6f), new Vector2(51.4f, 129.8f), new Vector2(55.7f, 128.7f) },
                                                new[] { new Vector2(47.6f, 124.6f), new Vector2(51.4f, 125.4f), new Vector2(55.9f, 124f) },
                                                new[] { new Vector2(47.6f, 121.2f), new Vector2(51.4f, 121.6f), new Vector2(55.4f, 120.6f) } })
                    patches.Add(new GardenFlora.Patch { name = "Trunk Wrinkle", line = Smooth(wrinkle, 6), width = .7f, density = 26, ignoreClear = true,
                                                        species = new[] { Sp(GardenFlora.Kind.Daisy, new Color(.26f, .14f, .42f), .05f, 2, .7f), Sp(GardenFlora.Kind.Bell, new Color(.3f, .16f, .5f), .05f, 1, .7f) } });
            }

            // Ears: big rounded flaps behind the head. Each one's dome-shaped top rises above the head,
            // its outer edge runs almost straight down and then bulges out into a lobe, and its
            // rounded bottom comes back in to the head just above the tusk. A hedge runs round the
            // outside, from the head hedge back to the head hedge; on the head side the head's own
            // hedge is the edge, and the flowers (glowing blue, pink in the middle) run right up to
            // it. Outline of the left ear in course XZ, from where its top meets the head, round the
            // outside, to where its bottom meets the head; mirrored for the right ear.
            Vector2[] earOutside = { new(43.1f, 155.3f), new(40.7f, 157.8f), new(37.9f, 160.1f), new(34.6f, 161.6f), new(31.1f, 162.1f), new(27.5f, 161.9f), new(24.2f, 161f),
                                     new(21.5f, 158.6f), new(20.2f, 155.2f), new(20f, 152f), new(20.2f, 149.2f), new(20.5f, 145.3f), new(20.9f, 142.5f), new(20.4f, 140.2f),
                                     new(19.4f, 138f), new(18.6f, 135.5f), new(18.4f, 133.1f), new(19.2f, 131.3f), new(20.5f, 130.1f), new(23.8f, 128.4f), new(27.5f, 127.8f),
                                     new(31.1f, 128f), new(34.4f, 129.4f), new(37.2f, 131.4f) };
            Vector2 OnHead(Vector2 q, float outward) => HeadCenter + (q - HeadCenter).normalized * (HeadRadii.x + outward);
            float HeadAngle(Vector2 q) { Vector2 d = q - HeadCenter; return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; }
            foreach (float mirror in new[] { 1f, -1f })
            {
                var keys = Array.ConvertAll(earOutside, k => mirror > 0 ? k : new Vector2(2 * HeadCenter.x - k.x, k.y));
                // Hedge: from the head hedge, round the outside, back to the head hedge.
                var hedgeKeys = new List<Vector2> { OnHead(keys[0], 0) };
                hedgeKeys.AddRange(keys);
                hedgeKeys.Add(OnHead(keys[^1], 0));
                foreach (var piece in CutAround(Smooth(hedgeKeys.ToArray(), 4), new Vector2(AreaInnerX, ConnectorZ), hw + 1.6f))
                    AddHedge(piece, 1.3f, .9f);
                // Flower field: the outside edge kept a little in from the ear's hedge, closed along
                // the outside of the head hedge (its half-thickness plus a little).
                Vector2[] outside = Smooth(keys, 4);
                Vector2 earMiddle = Vector2.zero;
                foreach (var q in keys) earMiddle += q;
                earMiddle /= keys.Length;
                var field = new List<Vector2>(Array.ConvertAll(outside, q => q + (earMiddle - q).normalized * 1f));
                float from = HeadAngle(keys[^1]), to = from + Mathf.DeltaAngle(from, HeadAngle(keys[0]));
                Vector2[] seam = EllipseArc(HeadCenter, HeadRadii + new Vector2(.85f, .85f), 0, from, to);
                for (int i = 1; i < seam.Length - 1; i++) field.Add(seam[i]);
                Vector2 pinkCentre = earMiddle + new Vector2(-mirror * 1.2f, .5f);
                Vector2[] inner = field.ConvertAll(q => pinkCentre + (q - earMiddle) * .45f).ToArray();
                patches.Add(new GardenFlora.Patch
                {
                    name = "Ear", polygon = field.ToArray(), hole = inner, density = 3.2f,
                    species = new[] { Sp(GardenFlora.Kind.Bell, new Color(.25f, .45f, 1f), .85f, 3), Sp(GardenFlora.Kind.Orb, new Color(.3f, .6f, 1f), 1, 2),
                                      Sp(GardenFlora.Kind.Daisy, new Color(.55f, .78f, 1f), .7f, 1.5f), Sp(GardenFlora.Kind.Tulip, new Color(.45f, .35f, 1f), .7f, 1) },
                });
                patches.Add(new GardenFlora.Patch
                {
                    name = "Inner Ear", polygon = inner, density = 3.6f,
                    species = new[] { Sp(GardenFlora.Kind.Bell, new Color(1f, .35f, .7f), .85f, 2), Sp(GardenFlora.Kind.Tulip, new Color(1f, .4f, .6f), .8f, 2),
                                      Sp(GardenFlora.Kind.Orb, new Color(1f, .5f, .8f), 1, 1) },
                });
                for (int i = -2; i <= 2; i++)
                    pools.Add(new GardenMeshes.LightPool { position = earMiddle + new Vector2(0, i * 7), radius = 8, color = new Color(.2f, .35f, 1f) * .1f });
                PointLight("Ear Glow", t, Flat(earMiddle, floor + 4), new Color(.45f, .55f, 1f), 6, 16); lightCount++;
            }

            // Eyes: small dark lotus ponds with little glowing fountain jets, ringed by pumpkin lanterns.
            foreach (var eye in new[] { EyeLeft, EyeRight })
            {
                ponds.Add(new Vector3(eye.x, eye.y, EyeRadius));
                clear.Add(new GardenFlora.Clear { line = new[] { eye }, halfWidth = EyeRadius + .6f });
                patches.Add(new GardenFlora.Patch { name = "Eye Lotus", center = eye, radii = Vector2.one * (EyeRadius - .4f), density = 1.6f, onWater = true, ignoreClear = true,
                                                    species = new[] { Sp(GardenFlora.Kind.Lotus, new Color(1f, .6f, .85f), .9f), Sp(GardenFlora.Kind.Lotus, new Color(1f, .95f, .8f), .9f) } });
                for (int i = 0; i < 10; i++)
                {
                    float a = (i + .5f) / 10 * Mathf.PI * 2;
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Pumpkin(eye + d * (EyeRadius + .8f), .22f, d, false);
                }
                pools.Add(new GardenMeshes.LightPool { position = eye, radius = 3.8f, color = lantern * .3f });
                PointLight("Eye Lanterns", t, Flat(eye, floor + 1.2f), new Color(1f, .55f, .2f), 6, 5); lightCount++;
                obstacles.Add(new Vector3(eye.x, eye.y, EyeRadius + 1.05f + body * .6f));
                Spray(t, "Eye Fountain", Flat(eye, floor + .05f), .8f, 1.5f, 22, m.spray);
            }

            // Tusks: thick white crescents. Each starts inside the head, lies over the head's outline
            // and the ear's bottom corner, and tapers to a point aimed outward, almost level.
            foreach (var tusk in tusks)
            {
                // Its outline: down one side of the centre line, to the point, and back up the other.
                var upper = new List<Vector2>();
                var lower = new List<Vector2>();
                for (int i = 0; i < tusk.Length - 1; i++)
                {
                    Vector2 at = new Vector2(tusk[i].x, tusk[i].y);
                    Vector2 along = (new Vector2(tusk[i + 1].x, tusk[i + 1].y) - (i > 0 ? new Vector2(tusk[i - 1].x, tusk[i - 1].y) : at)).normalized;
                    Vector2 across = new Vector2(-along.y, along.x);
                    upper.Add(at + across * tusk[i].z * .5f);
                    lower.Add(at - across * tusk[i].z * .5f);
                }
                upper.Add(new Vector2(tusk[^1].x, tusk[^1].y));
                lower.Reverse();
                upper.AddRange(lower);
                patches.Add(new GardenFlora.Patch { name = "Tusk", polygon = upper.ToArray(), density = 16,
                                                    species = new[] { Sp(GardenFlora.Kind.Daisy, new Color(.95f, .95f, 1f), .7f, 2, .7f), Sp(GardenFlora.Kind.Orb, new Color(.9f, .95f, 1f), 1, 1, .6f),
                                                                      Sp(GardenFlora.Kind.Bell, new Color(.85f, .9f, 1f), .8f, 1, .6f) } });
                for (int i = 0; i < tusk.Length - 1; i++)
                    pools.Add(new GardenMeshes.LightPool { position = new Vector2(tusk[i].x, tusk[i].y), radius = Mathf.Max(1, tusk[i].z * .5f), color = new Color(.75f, .82f, 1f) * .1f });
            }

            // The Santa hat, on top of the head: a white fur brim along the crown between the ears, and
            // a red body slumped back from it that flops over to the right, its pompom above the right
            // ear. The elephant can't walk into it (walls along the brim and the body's two edges).
            {
                var hat = SantaHat();
                garden.santaHats = new[] { hat };
                AddWalls(walls, hat.brim, hat.brimWidth * .5f + body + .1f);
                clear.Add(new GardenFlora.Clear { line = hat.brim, halfWidth = hat.brimWidth * .5f + .3f });
                var left = new List<Vector2>();
                var right = new List<Vector2>();
                foreach (var (p, side, halfWidth) in HatBodySamples(hat, 1))
                {
                    left.Add(p - side * halfWidth);
                    right.Add(p + side * halfWidth);
                    clear.Add(new GardenFlora.Clear { line = new[] { p - side * (halfWidth + .2f), p + side * (halfWidth + .2f) }, halfWidth = .7f });
                }
                AddWalls(walls, left.ToArray(), body + .3f);
                AddWalls(walls, right.ToArray(), body + .3f);
                Vector2 pompom = HatPompom(hat);
                obstacles.Add(new Vector3(pompom.x, pompom.y, hat.pompomRadius + .4f + body));
                clear.Add(new GardenFlora.Clear { line = new[] { pompom }, halfWidth = hat.pompomRadius + .4f });
                // Lit from inside the head, so the fur glows over the face, and from above for the overhead view.
                Vector2 front = HeadCenter + Vector2.up * (HeadRadii.y - 5);
                pools.Add(new GardenMeshes.LightPool { position = front, radius = 7, color = new Color(1f, .8f, .75f) * .1f });
                PointLight("Santa Hat Light", t, Flat(front, floor + 4.5f), new Color(1f, .88f, .8f), 6, 13); lightCount++;
                PointLight("Santa Hat Top Light", t, Flat(new Vector2(57, 164), floor + 9), new Color(1f, .92f, .88f), 3, 13); lightCount++;
            }

            // ---- round the face

            // The side path from the connector's door down to the trunk.
            Path(sidePath, 3.2f, 3.6f);
            Lamp(new Vector2(19.5f, 109.2f));
            Lamp(new Vector2(26.4f, 113.4f), 3.2f, false);

            // The fountain plaza, east of the trunk: a ring of gravel round a tiered fountain, four
            // hedged flower beds, spiral topiaries and lamps; a path back to the trunk.
            Path(plazaPath, 2.4f, 2.8f);
            {
                var ring = new Vector2[41];
                for (int i = 0; i <= 40; i++) { float a = i / 40f * Mathf.PI * 2; ring[i] = PlazaCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 4.4f; }
                Path(ring, 2.6f, 2.6f);
                garden.fountains = new[] { new GardenMeshes.Fountain { position = PlazaCenter, radius = 2.6f } };
                obstacles.Add(new Vector3(PlazaCenter.x, PlazaCenter.y, 2.9f + body));
                clear.Add(new GardenFlora.Clear { line = new[] { PlazaCenter }, halfWidth = 3.2f });
                Spray(t, "Plaza Fountain", Flat(PlazaCenter, floor + 2.45f), 3.2f, 1.4f, 110, m.spray);
                pools.Add(new GardenMeshes.LightPool { position = PlazaCenter, radius = 5.5f, color = new Color(.4f, .7f, 1f) * .14f });
                PointLight("Fountain Light", t, Flat(PlazaCenter, floor + 3.5f), new Color(.6f, .8f, 1f), 7, 10); lightCount++;
                for (int q = 0; q < 4; q++)
                {
                    float a = (q * 90 + 45) * Mathf.Deg2Rad;
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 bed = PlazaCenter + d * 7.4f;
                    var outline = EllipseArc(bed, new Vector2(2.6f, 1.7f), q * 90 + 45 + 90, 0, 360);
                    AddHedge(outline, .55f, .45f, 0, true, true);
                    bool warmBed = q % 2 == 0;
                    patches.Add(new GardenFlora.Patch { name = "Plaza Bed", center = bed, radii = new Vector2(2.2f, 1.35f), angle = q * 90 + 45 + 90, density = 7, ignoreClear = true,
                                                        species = warmBed
                                                            ? new[] { Sp(GardenFlora.Kind.Tulip, new Color(1f, .3f, .55f), .8f, 2), Sp(GardenFlora.Kind.Bell, new Color(1f, .75f, .25f), .8f, 1) }
                                                            : new[] { Sp(GardenFlora.Kind.Tulip, new Color(1f, .65f, .2f), .8f, 2), Sp(GardenFlora.Kind.Orb, new Color(1f, .4f, .75f), 1, 1) } });
                    Vector2 cardinal = new Vector2(Mathf.Cos(q * Mathf.PI * .5f), Mathf.Sin(q * Mathf.PI * .5f));
                    if (q != 2) Topiary(PlazaCenter + cardinal * 7.2f, GardenMeshes.TopiaryShape.Spiral, 2.8f, true);
                }
                clear.Add(new GardenFlora.Clear { line = new[] { PlazaCenter }, halfWidth = 10 });
                foreach (var d in new[] { new Vector2(0, 1), new Vector2(0, -1), new Vector2(1, 0) })
                    Lamp(PlazaCenter + d * 6.3f + new Vector2(d.y, -d.x) * 1.6f, 3.2f, false);
            }

            // Meadows of glowing flowers and ferns in the open ground.
            void Meadow(string name, Vector2[] outline, float density, params GardenFlora.Species[] species) =>
                patches.Add(new GardenFlora.Patch { name = name, polygon = outline, density = density, edgeThin = .3f, species = species });
            var fern = Sp(GardenFlora.Kind.Fern, new Color(.3f, 1f, .8f), .35f, 3);
            var leaves = Sp(GardenFlora.Kind.Leaves, default, 0, 2);
            Meadow("South-west Meadow", new[] { new Vector2(15.6f, 93.6f), new Vector2(26.6f, 93.6f), new Vector2(27.4f, 104), new Vector2(28.4f, 107.6f), new Vector2(15.6f, 109.4f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Tulip, new Color(1f, .3f, .6f), .75f, 1.5f), Sp(GardenFlora.Kind.Bell, new Color(1f, .78f, .3f), .8f, 1.5f));
            Meadow("South Meadow", new[] { new Vector2(33.4f, 93.6f), new Vector2(87.2f, 93.6f), new Vector2(87.2f, 95.2f), new Vector2(56, 95.4f), new Vector2(44, 97.6f), new Vector2(33.4f, 97.8f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Tulip, new Color(1f, .45f, .2f), .75f, 2), Sp(GardenFlora.Kind.Daisy, new Color(1f, .55f, .8f), .7f, 1.5f), Sp(GardenFlora.Kind.Orb, new Color(1f, .7f, .3f), 1, 1));
            Meadow("Plaza Meadow", new[] { new Vector2(36, 102.6f), new Vector2(87.2f, 99.6f), new Vector2(87.2f, 117), new Vector2(68, 117.4f), new Vector2(60, 116.4f),
                                          new Vector2(55, 113.4f), new Vector2(50.4f, 110.4f), new Vector2(41.6f, 108.4f), new Vector2(36, 105.6f) }, 1.5f,
                   fern, leaves, Sp(GardenFlora.Kind.Bell, new Color(1f, .7f, .25f), .8f, 1.5f), Sp(GardenFlora.Kind.Tulip, new Color(.95f, .3f, .7f), .75f, 1.5f));
            Meadow("Ear Corner", new[] { new Vector2(15.6f, 112.6f), new Vector2(27.6f, 111.6f), new Vector2(28.4f, 116.2f), new Vector2(30.6f, 120.6f), new Vector2(29.4f, 124.6f), new Vector2(22, 125.4f), new Vector2(15.6f, 125.6f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Bell, new Color(.6f, .4f, 1f), .8f, 1.5f));
            Meadow("East Ear Corner", new[] { new Vector2(68.6f, 118.2f), new Vector2(87.2f, 117.6f), new Vector2(87.2f, 125.6f), new Vector2(80.8f, 125.4f), new Vector2(73.3f, 124.8f), new Vector2(70.4f, 121.4f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Bell, new Color(.6f, .4f, 1f), .8f, 1.5f));
            Meadow("North-west Meadow", new[] { new Vector2(15.6f, 163.6f), new Vector2(37.2f, 162.8f), new Vector2(37.2f, 171.2f), new Vector2(15.6f, 171.2f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Bell, new Color(.75f, .45f, 1f), .8f, 1.5f), Sp(GardenFlora.Kind.Orb, new Color(.3f, 1f, .85f), 1, 1));
            Meadow("North-east Meadow", new[] { new Vector2(65.6f, 162.8f), new Vector2(87.2f, 163.6f), new Vector2(87.2f, 171.2f), new Vector2(65.6f, 171.2f) }, 1.8f,
                   fern, leaves, Sp(GardenFlora.Kind.Bell, new Color(.75f, .45f, 1f), .8f, 1.5f), Sp(GardenFlora.Kind.Orb, new Color(.3f, 1f, .85f), 1, 1));
            Meadow("Moon Garden", new[] { new Vector2(42, 158.6f), new Vector2(60.8f, 158.6f), new Vector2(65.4f, 162.8f), new Vector2(65.4f, 171), new Vector2(37.4f, 171), new Vector2(37.4f, 162.8f) }, 2.6f,
                   Sp(GardenFlora.Kind.Tulip, new Color(.95f, .95f, 1f), .7f, 2), Sp(GardenFlora.Kind.Orb, new Color(1f, .9f, .6f), 1, 1.5f),
                   Sp(GardenFlora.Kind.Daisy, new Color(.9f, .95f, 1f), .7f, 1.5f), Sp(GardenFlora.Kind.Fern, new Color(.7f, .9f, 1f), .3f, 1));
            // (The Santa hat lies over most of the moon garden; its white flowers show round it like snow.)

            // Red-blossom trees round the edges, outside the face.
            Tree(new Vector2(17.6f, 95.4f), 8.5f);   // tucked into the corner, clear of the camera when the elephant turns east at the fork
            Tree(new Vector2(83.6f, 103.4f), 9.5f);
            Tree(new Vector2(19.8f, 167.4f), 9);
            Tree(new Vector2(83f, 167.4f), 9);
            Tree(new Vector2(35.4f, 167f), 7.5f);
            Tree(new Vector2(76.2f, 168f), 7.5f);   // east of the Santa hat's pompom
            Tree(new Vector2(80.4f, 95.8f), 7);
            // Strings of lights strung between the corner trees and the lamps near them.
            strands.Add(new GardenFlora.Strand { points = new[] { new Vector3(19.8f, floor + 4.8f, 167.4f), new Vector3(35.4f, floor + 4.3f, 167f) }, sag = .12f, spacing = .3f,
                                                 color = new Color(1f, .8f, .5f), color2 = new Color(.6f, .8f, 1f), glow = 1 });
            strands.Add(new GardenFlora.Strand { points = new[] { new Vector3(76.2f, floor + 4.3f, 168f), new Vector3(83f, floor + 4.8f, 167.4f) }, sag = .12f, spacing = .3f,
                                                 color = new Color(1f, .8f, .5f), color2 = new Color(.6f, .8f, 1f), glow = 1 });

            // Fireflies drifting over the whole garden.
            Fireflies(t, floor, m.firefly);
            GardenPost(t, floor);

            garden.hedges = hedges.ToArray();
            garden.paths = paths.ToArray();
            garden.beds = Array.Empty<GardenMeshes.Bed>();
            garden.pumpkins = pumpkins.ToArray();
            garden.trees = trees.ToArray();
            garden.lightPools = pools.ToArray();
            garden.ponds = ponds.ToArray();
            garden.topiaries = topiaries.ToArray();
            garden.lampPosts = lampPosts.ToArray();
            garden.arches = arches.ToArray();
            garden.conifers = conifers.ToArray();
            garden.raisedConifers = raisedConifers.ToArray();

            // Night sky: stars, and a big moon low over the north hedge. The light comes from higher up
            // (a storybook cheat), so the hedges don't throw the whole garden into shadow.
            Vector2 middle = GardenRect.center;
            garden.skyCenter = Flat(middle, floor);
            garden.starRadius = 200;
            garden.stars = 700;
            garden.moonPosition = new Vector3(middle.x + 20, floor + 40, middle.y + 150);
            garden.moonSize = 22;
            garden.Rebuild();

            flora.patches = patches.ToArray();
            flora.strands = strands.ToArray();
            flora.clear = clear.ToArray();
            flora.Rebuild();

            SpotLight("Moonlight", t, new Vector3(middle.x + 14, floor + 95, middle.y + 55), Flat(middle, floor), new Color(.62f, .72f, 1f), 12000, 240, 62, true);
            Debug.Log($"ABA_GARDEN flora vertices {flora.VertexCount}, lights {lightCount}, obstacles {obstacles.Count}, walls {walls.Count}");
        }

        /// <summary>A little glowing fountain jet (particles), rising <paramref name="speed"/> and falling back.</summary>
        static void Spray(Transform parent, string name, Vector3 at, float speed, float lifetime, float rate, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .85f, speed * 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(.05f, .11f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.6f, .85f, 1f, .9f), new Color(1f, 1f, 1f, .9f));
            main.gravityModifier = 2 * speed / (9.81f * lifetime);   // back down where it started, at the end of its life
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 400;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9;
            shape.radius = .05f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                             new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(.7f, .8f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>
        /// The garden's look: bloom (so everything that glows glows), a touch more colour and a soft
        /// vignette. A local Volume round the garden only, fading in over a few units at the doors;
        /// it reaches high enough to cover the overhead reveal. Kept well away from the End of the
        /// World, whose white would bloom into glare.
        /// </summary>
        static void GardenPost(Transform parent, float floor)
        {
            const string path = MaterialFolder + "/Circus_GardenPost.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            foreach (var component in profile.components.ToArray()) { profile.Remove(component.GetType()); UnityEngine.Object.DestroyImmediate(component, true); }
            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            bloom.threshold.Override(.85f);
            bloom.intensity.Override(1.6f);
            bloom.scatter.Override(.72f);
            bloom.tint.Override(new Color(1f, .93f, .98f));
            bloom.highQualityFiltering.Override(true);
            // Neutral tonemapping rolls the glowing flowers' bright colours off smoothly instead of
            // clipping them to white, so purple stays purple and blue stays blue.
            var tonemap = profile.Add<UnityEngine.Rendering.Universal.Tonemapping>(true);
            tonemap.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.Neutral);
            var colour = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            colour.postExposure.Override(.4f);
            colour.contrast.Override(12);
            colour.saturation.Override(32);
            var vignette = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vignette.intensity.Override(.3f);
            vignette.smoothness.Override(.45f);
            vignette.color.Override(new Color(.02f, .0f, .06f));
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("Garden Glow (post-processing)");
            go.transform.SetParent(parent, false);
            Rect area = GardenRect;
            go.transform.localPosition = Flat(area.center, floor + 60);
            go.layer = 2;   // Ignore Raycast
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(area.width + 2, 130, area.height + 2);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = false;
            volume.blendDistance = 6;
            volume.priority = 10;
            volume.sharedProfile = profile;
        }

        /// <summary>Fireflies: soft yellow-green lights wandering slowly over the garden.</summary>
        static void Fireflies(Transform parent, float floor, Material material)
        {
            var go = new GameObject("Fireflies");
            go.transform.SetParent(parent, false);
            Rect area = GardenRect;
            go.transform.localPosition = Flat(area.center, floor + 2.2f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7, 12);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.12f, .24f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.75f, 1f, .35f), new Color(1f, .9f, .45f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 900;
            var emission = ps.emission;
            emission.rateOverTime = 85;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(area.width - 2, 3.4f, area.height - 2);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = .6f;
            noise.frequency = .25f;
            noise.scrollSpeed = .15f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            // Fade in, blink a couple of times, fade out.
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                             new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(.15f, .3f), new GradientAlphaKey(1, .45f),
                                     new GradientAlphaKey(.2f, .62f), new GradientAlphaKey(1, .78f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static Vector3 Flat(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        static Vector2[] Line(Vector2 a, Vector2 b, float step = .8f)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
            var points = new Vector2[n + 1];
            for (int i = 0; i <= n; i++) points[i] = Vector2.Lerp(a, b, i / (float)n);
            return points;
        }

        /// <summary>Points along an ellipse (rotated by tilt degrees) from one angle to another, about every 0.6 units.</summary>
        static GardenMeshes.SantaHat SantaHat() => new GardenMeshes.SantaHat
        {
            brim = EllipseArc(HeadCenter, HeadRadii + Vector2.one * HatBrimOut, 0, HatBrimFrom, HatBrimTo), brimWidth = HatBrimWidth, brimHeight = 3.3f,
            body = Smooth(HatBodyKeys, 6), bodyWidth = 16.4f, bodyHeight = 6, tipHeight = 1.8f, pompomRadius = 2.3f,
        };

        /// <summary>Points along the hat body's centre line, about <paramref name="step"/> apart: where, which way is its right, and its half-width there.</summary>
        static List<(Vector2 point, Vector2 side, float halfWidth)> HatBodySamples(GardenMeshes.SantaHat hat, float step)
        {
            float length = PolylineLength(hat.body);
            int n = Mathf.Max(1, Mathf.CeilToInt(length / step));
            var result = new List<(Vector2, Vector2, float)>();
            for (int i = 0; i <= n; i++)
            {
                var (p, tangent) = Sample(hat.body, length * i / n);
                result.Add((p, new Vector2(tangent.y, -tangent.x), GardenMeshes.SantaHatHalfWidth(hat, i / (float)n)));
            }
            return result;
        }

        /// <summary>Where the pompom sits (as GardenMeshes puts it: just past the tip).</summary>
        static Vector2 HatPompom(GardenMeshes.SantaHat hat) =>
            hat.body[^1] + (hat.body[^1] - hat.body[^2]).normalized * hat.pompomRadius * .45f;

        /// <summary>
        /// Boxes inside the hat body, north of its brim, for the chase camera to keep out of (so it
        /// doesn't end up inside the hat when the elephant faces south at the top of the head). They
        /// stay inside the hat's walls, so the elephant itself is never in one.
        /// </summary>
        static Rect[] HatKeepOut()
        {
            var hat = SantaHat();
            float north = HeadCenter.y + HeadRadii.y + HatBrimOut + HatBrimWidth * .5f;
            var boxes = new List<Rect>();
            foreach (var (p, _, halfWidth) in HatBodySamples(hat, 2))
            {
                float h = Mathf.Min(halfWidth * .6f, p.y - north);
                if (h > .8f) boxes.Add(new Rect(p - Vector2.one * h, Vector2.one * h * 2));
            }
            return boxes.ToArray();
        }

        static Vector2[] EllipseArc(Vector2 centre, Vector2 radii, float tilt, float fromDegrees, float toDegrees)
        {
            float span = (toDegrees - fromDegrees) * Mathf.Deg2Rad;
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(span) * (radii.x + radii.y) * .5f / .6f));
            float c = Mathf.Cos(tilt * Mathf.Deg2Rad), s = Mathf.Sin(tilt * Mathf.Deg2Rad);
            var points = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = fromDegrees * Mathf.Deg2Rad + span * i / n;
                Vector2 l = new Vector2(Mathf.Cos(a) * radii.x, Mathf.Sin(a) * radii.y);
                points[i] = centre + new Vector2(l.x * c - l.y * s, l.x * s + l.y * c);
            }
            return points;
        }

        /// <summary>Splits a polyline where it passes within radius of a point (to leave a way through).</summary>
        static List<Vector2[]> CutAround(Vector2[] points, Vector2 centre, float radius)
        {
            var pieces = new List<Vector2[]>();
            var current = new List<Vector2>();
            foreach (var p in points)
            {
                if (Vector2.Distance(p, centre) < radius)
                {
                    if (current.Count >= 2) pieces.Add(current.ToArray());
                    current.Clear();
                }
                else current.Add(p);
            }
            if (current.Count >= 2) pieces.Add(current.ToArray());
            return pieces;
        }

        /// <summary>Catmull-Rom through the keys.</summary>
        static Vector2[] Smooth(Vector2[] keys, int perSegment)
        {
            var points = new List<Vector2>();
            for (int i = 0; i < keys.Length - 1; i++)
            {
                Vector2 p0 = keys[Mathf.Max(0, i - 1)], p1 = keys[i], p2 = keys[i + 1], p3 = keys[Mathf.Min(keys.Length - 1, i + 2)];
                for (int j = 0; j < perSegment; j++)
                {
                    float t = j / (float)perSegment, t2 = t * t, t3 = t2 * t;
                    points.Add(.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
                }
            }
            points.Add(keys[^1]);
            return points.ToArray();
        }

        /// <summary>A closed Catmull-Rom loop through the keys (the last point doesn't repeat the first).</summary>
        static Vector2[] SmoothClosed(Vector2[] keys, int perSegment)
        {
            int n = keys.Length;
            var points = new Vector2[n * perSegment];
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = keys[(i + n - 1) % n], p1 = keys[i], p2 = keys[(i + 1) % n], p3 = keys[(i + 2) % n];
                for (int j = 0; j < perSegment; j++)
                {
                    float t = j / (float)perSegment, t2 = t * t, t3 = t2 * t;
                    points[i * perSegment + j] = .5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3);
                }
            }
            return points;
        }

        static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 at)
        {
            at = default;
            Vector2 r = b - a, q = d - c;
            float denominator = r.x * q.y - r.y * q.x;
            if (Mathf.Abs(denominator) < 1e-6f) return false;
            float t = ((c.x - a.x) * q.y - (c.y - a.y) * q.x) / denominator, u = ((c.x - a.x) * r.y - (c.y - a.y) * r.x) / denominator;
            if (t < 0 || t > 1 || u < 0 || u > 1) return false;
            at = a + r * t;
            return true;
        }

        static float DistanceToPolyline(Vector2[] points, Vector2 q)
        {
            float best = float.MaxValue;
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1], ab = points[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
            }
            return best;
        }

        static float PolylineLength(Vector2[] points)
        {
            float length = 0;
            for (int i = 1; i < points.Length; i++) length += Vector2.Distance(points[i], points[i - 1]);
            return length;
        }

        static (Vector2 point, Vector2 tangent) Sample(Vector2[] points, float s)
        {
            for (int i = 1; i < points.Length; i++)
            {
                float seg = Vector2.Distance(points[i], points[i - 1]);
                if (s <= seg || i == points.Length - 1)
                    return (Vector2.Lerp(points[i - 1], points[i], Mathf.Clamp01(s / Mathf.Max(1e-5f, seg))), (points[i] - points[i - 1]).normalized);
                s -= seg;
            }
            return (points[0], Vector2.up);
        }

        static void AddWalls(List<CircusPath.Wall> walls, Vector2[] points, float radius)
        {
            for (int i = 1; i < points.Length; i++) walls.Add(new CircusPath.Wall { a = points[i - 1], b = points[i], radius = radius });
        }

        /// <summary>An iron arch over a doorway in the hedge, on the garden side. inward points into the garden.</summary>
        static void IronGate(Transform parent, Vector2 door, Vector2 inward, float floor, Materials m)
        {
            Vector3 n = Flat(inward, 0), side = Vector3.Cross(Vector3.up, n);
            Vector3 origin = Flat(door, floor) + n * .3f;
            float hw = doorWidth * .5f + .15f, springing = doorHeight - .1f;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 foot = origin + side * hw * s;
                Strut(parent, foot, foot + Vector3.up * springing, .09f, m.iron);
                Prop("Gate Finial", PrimitiveType.Sphere, parent, foot + Vector3.up * (springing + .1f), Vector3.one * .22f, m.iron);
            }
            Vector3 previous = origin + side * hw + Vector3.up * springing;
            for (int i = 1; i <= 14; i++)
            {
                float a = i / 14f * Mathf.PI;
                Vector3 p = origin + side * Mathf.Cos(a) * hw + Vector3.up * (springing + Mathf.Sin(a) * hw * .55f);
                Strut(parent, previous, p, .07f, m.iron);
                // Curls hanging inside the arch.
                if (i % 3 == 0) Strut(parent, p, p + Vector3.down * .35f + side * Mathf.Cos(a) * -.15f, .03f, m.iron);
                previous = p;
            }
        }

        /// <summary>A plank deck at path level with arched iron railings and four lamp posts.</summary>
        static void IronBridge(Transform parent, Vector2 centre, float floor, Materials m, List<CircusPath.Wall> walls, float body, List<GardenMeshes.LightPool> pools)
        {
            const float halfLength = 1.9f, halfWidth = 2.3f;
            var t = new GameObject("Iron Bridge").transform;
            t.SetParent(parent, false);
            t.localPosition = Flat(centre, floor);
            Prop("Deck", PrimitiveType.Cube, t, new Vector3(0, .06f, 0), new Vector3(halfWidth * 2 + .2f, .14f, halfLength * 2 + .6f), m.oldWood);
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * halfWidth;
                Vector3 Rail(float u, float rise, float baseHeight) => new Vector3(x, baseHeight + rise * Mathf.Sin(Mathf.PI * u), (u * 2 - 1) * halfLength);
                const int steps = 12;
                for (int i = 0; i < steps; i++)
                {
                    float u0 = i / (float)steps, u1 = (i + 1) / (float)steps;
                    Strut(t, Rail(u0, .7f, 1.05f), Rail(u1, .7f, 1.05f), .055f, m.iron);
                    Strut(t, Rail(u0, .45f, .45f), Rail(u1, .45f, .45f), .035f, m.iron);
                    if (i > 0) Strut(t, new Vector3(x, .12f, (u0 * 2 - 1) * halfLength), Rail(u0, .7f, 1.05f), .025f, m.iron);
                }
                foreach (float e in new[] { -1f, 1f })
                {
                    Vector3 foot = new Vector3(x, 0, e * (halfLength + .15f));
                    Strut(t, foot, foot + Vector3.up * 2.5f, .07f, m.iron);
                    Prop("Lamp", PrimitiveType.Sphere, t, foot + Vector3.up * 2.7f, Vector3.one * .38f, m.lamp);
                    pools.Add(new GardenMeshes.LightPool { position = centre + new Vector2(foot.x, foot.z), radius = 2.2f, color = new Color(1f, .7f, .35f) * .22f });
                }
                walls.Add(new CircusPath.Wall { a = centre + new Vector2(x, -halfLength - .2f), b = centre + new Vector2(x, halfLength + .2f), radius = body + .1f });
            }
            PointLight("Bridge Lamps", t, new Vector3(0, 2.7f, halfLength), new Color(1f, .75f, .45f), 7, 7);
            PointLight("Bridge Lamps", t, new Vector3(0, 2.7f, -halfLength), new Color(1f, .75f, .45f), 7, 7);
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
            public readonly Material velvet, pinkGlow, oldWood, rag, root, web, bottle, felt, nastyFelt, silk, tendril, cocoon;
            public readonly Material hedge, lawn, gravel, water, foliage, blueFlower, whiteFlower, pumpkin, bark, blossom, glow, moon, stone, lamp, hatBush, night, plant, spray, firefly, ornament;
            public readonly Material sketchFill, sketchInk, sketchMarks, paperGround, paperWall, paperScraps, paperTiles, flake, veil, nightVeil;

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
                // Wire trees: warm brown, outlined darker.
                var wire = new Color(.6f, .48f, .38f);
                sketchFill = Sketch("Circus_SketchTree", wire, new Color(.3f, .22f, .17f), 1.1f, 0, .03f, false, CullMode.Back);
                sketchInk = Sketch("Circus_SketchLines", wire, new Color(.24f, .17f, .13f), 0, 0, 0, true, CullMode.Back);
                sketchMarks = Sketch("Circus_SketchMarks", pencil, pencil, 0, 0, 0, false, CullMode.Off);
                paperGround = Sketch("Circus_Paper", Color.white, pencil, 0, 0, .025f, false, CullMode.Back);
                paperWall = Sketch("Circus_PaperWall", Color.white, pencil, 0, 0, 0, false, CullMode.Back);
                // Paper stays pure white, even while the tent's dark fog is still on (looking out of the tunnel).
                paperWall.SetFloat("_Fog", 0);
                paperGround.SetFloat("_Fog", 0);
                // Coloured by their vertices: drifting paper scraps (both sides) and floor tiles.
                paperScraps = Sketch("Circus_PaperScraps", Color.white, pencil, 0, 0, .04f, false, CullMode.Off);
                paperScraps.SetFloat("_Flutter", .12f);
                paperTiles = Sketch("Circus_PaperTiles", Color.white, pencil, 0, 0, .06f, false, CullMode.Back);
                // Flakes peeling off as the world dissolves (SketchDissolve's particles).
                flake = Asset("Circus_Flake");
                flake.shader = Shader.Find(FlakeShader) ?? throw new InvalidOperationException("Shader " + FlakeShader + " not found (does it compile?)");
                flake.SetColor("_Ink", pencil);
                EditorUtility.SetDirty(flake);
                // The white light at the end of the pretty tunnel (MouthVeil).
                // Spider silk choking the nasty tunnels (TunnelWebs, and the barrier webs). Tuned per renderer
                // by WebTear (the tear, and the cold glow at the tunnel's far end).
                silk = Asset("Circus_Web");
                silk.shader = Shader.Find(WebShader) ?? throw new InvalidOperationException("Shader " + WebShader + " not found (does it compile?)");
                silk.SetColor("_Color", new Color(.72f, .7f, .68f));
                silk.SetColor("_DeepColor", new Color(.035f, .03f, .032f));
                silk.SetFloat("_Falloff", 13);
                silk.SetFloat("_Opacity", 1);
                silk.SetFloat("_Sheen", .8f);
                silk.SetFloat("_Sway", .05f);
                silk.SetColor("_GlowColor", new Color(.22f, .32f, .6f));
                silk.SetFloat("_NearFade", 3);
                EditorUtility.SetDirty(silk);
                // Black, wet-looking root tendrils, and grubby silk cocoons.
                tendril = Lit("Circus_Tendril", new Color(.03f, .022f, .016f), null, 1, .06f);
                cocoon = Lit("Circus_Cocoon", new Color(.5f, .47f, .42f), rag.GetTexture("_BaseMap") as Texture2D, 1, .12f);
                veil = Asset("Circus_MouthVeil");
                veil.shader = Shader.Find(VeilShader) ?? throw new InvalidOperationException("Shader " + VeilShader + " not found (does it compile?)");
                veil.SetColor("_Color", Color.white);
                EditorUtility.SetDirty(veil);
                // The darkness at the end of the tunnels into the garden (MouthVeil).
                nightVeil = Asset("Circus_MouthVeilDark");
                nightVeil.shader = veil.shader;
                nightVeil.SetColor("_Color", new Color(.018f, .022f, .012f));
                EditorUtility.SetDirty(nightVeil);
                var hedgeArt = CircusTextures.Hedge();
                hedge = Lit("Circus_Hedge", Color.white, hedgeArt, 1, .08f);
                lawn = Lit("Circus_Lawn", new Color(.62f, .66f, .64f), CircusTextures.Lawn(), 1, .05f);
                lawn.SetTextureScale("_BaseMap", new Vector2(45, 50));   // one cube about 90 x 100 units
                gravel = Lit("Circus_Gravel", Color.white, CircusTextures.Gravel(), 1, .1f);
                water = Lit("Circus_Water", new Color(.02f, .04f, .09f), null, 1, .96f);
                foliage = Lit("Circus_Foliage", new Color(.7f, .8f, .7f), hedgeArt, 1, .05f);
                var hatBushArt = CircusTextures.HatBush();
                hatBush = Lit("Circus_HatBush", Color.white, hatBushArt, 1, .08f);
                hatBush.EnableKeyword("_EMISSION");   // a soft glow of its own, so the hat stays red at night
                hatBush.SetTexture("_EmissionMap", hatBushArt);
                hatBush.SetColor("_EmissionColor", Color.white * 1.15f);
                hatBush.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                foliage.SetFloat("_Cull", (float)CullMode.Off);
                blueFlower = Glowing("Circus_BlueFlower", new Color(.25f, .4f, 1f), new Color(.18f, .35f, 1f) * 1.6f);
                whiteFlower = Glowing("Circus_WhiteFlower", new Color(.95f, .95f, .9f), new Color(.85f, .9f, 1f) * 1.1f);
                pumpkin = Lit("Circus_Pumpkin", Color.white, CircusTextures.Pumpkin(), 1, .35f);
                pumpkin.EnableKeyword("_EMISSION");
                pumpkin.SetTexture("_EmissionMap", CircusTextures.PumpkinGlow());
                pumpkin.SetColor("_EmissionColor", Color.white * 2.2f);
                pumpkin.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                bark = Lit("Circus_Bark", new Color(.6f, .55f, .5f), CircusTextures.Root(), 1, .05f);
                var blossomArt = CircusTextures.Blossom();
                blossom = Lit("Circus_Blossom", Color.white, blossomArt, 1, .1f);
                blossom.EnableKeyword("_EMISSION");   // the red flowers catch the lantern light
                blossom.SetTexture("_EmissionMap", blossomArt);
                blossom.SetColor("_EmissionColor", new Color(.95f, .4f, .55f));
                blossom.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                glow = GlowMaterial("Circus_LanternGlow", Color.white, 0, 1, 2.2f, 0);
                moon = GlowMaterial("Circus_Moon", new Color(1f, .96f, .84f) * 1.7f, .42f, .45f, 3, .35f);
                stone = Lit("Circus_Stone", new Color(.85f, .83f, .8f), CircusTextures.Stone(), 1, .15f);
                lamp = Emissive("Circus_Lamp", new Color(1f, .82f, .55f), 2.4f);
                plant = Asset("Circus_GardenPlants");
                plant.shader = Shader.Find("ABA/Circus/Plant") ?? throw new InvalidOperationException("Shader ABA/Circus/Plant not found (does it compile?)");
                plant.SetFloat("_GlowStrength", 1.5f);
                plant.SetFloat("_Sway", .12f);
                EditorUtility.SetDirty(plant);
                spray = GlowMaterial("Circus_FountainSpray", new Color(.55f, .8f, 1f) * 1.4f, .25f, .8f, 2, 0);
                // Christmas decorations on the firs: shiny baubles, tinsel, twinkling lights, star toppers.
                ornament = Asset("Circus_Ornament");
                ornament.shader = Shader.Find(OrnamentShader) ?? throw new InvalidOperationException("Shader " + OrnamentShader + " not found (does it compile?)");
                ornament.SetFloat("_GlowStrength", 1.4f);
                EditorUtility.SetDirty(ornament);
                firefly = GlowMaterial("Circus_Firefly", new Color(.85f, 1f, .4f) * 2.2f, .18f, .9f, 2.4f, 0);
                night = Asset("Circus_NightBackdrop");   // the garden's sky colour, with no fog over it
                night.shader = Shader.Find("ABA/Circus/Night") ?? throw new InvalidOperationException("Shader ABA/Circus/Night not found (does it compile?)");
                night.SetColor("_Color", GardenSky);
                EditorUtility.SetDirty(night);
                AssetDatabase.SaveAssets();
            }

            /// <summary>The felt tunnel shader, repainted grimy: dark brown near, ash grey in the middle, a cold blue glimmer far off.</summary>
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
                m.SetColor("_Crease", new Color(.012f, .01f, .009f));
                m.SetColor("_Cobalt", new Color(.12f, .095f, .075f));
                m.SetColor("_Teal", new Color(.1f, .09f, .085f));
                m.SetColor("_Violet", new Color(.12f, .11f, .115f));
                m.SetColor("_Lavender", new Color(.19f, .175f, .17f));
                m.SetColor("_Far", new Color(.3f, .36f, .5f));
                m.SetColor("_GlowColor", new Color(.42f, .55f, .85f));
                m.SetFloat("_GlowStrength", .5f);
                m.SetFloat("_Exposure", .95f);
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

            /// <summary>Lit, and glowing a little by itself (the garden's flowers).</summary>
            static Material Glowing(string name, Color color, Color emission)
            {
                var m = Lit(name, color, null, 1, .2f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(m);
                return m;
            }

            /// <summary>Additive glow on quads (see CircusGlow.shader).</summary>
            static Material GlowMaterial(string name, Color color, float core, float halo, float haloPower, float mottle)
            {
                var shader = Shader.Find(GlowShader);
                if (!shader) throw new InvalidOperationException("Shader " + GlowShader + " not found (does it compile?)");
                var m = Asset(name);
                m.shader = shader;
                m.SetColor("_Color", color);
                m.SetFloat("_Core", core);
                m.SetFloat("_Halo", halo);
                m.SetFloat("_HaloPower", haloPower);
                m.SetFloat("_Mottle", mottle);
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
            var veils = UnityEngine.Object.FindObjectsByType<MouthVeil>(FindObjectsSortMode.None);
            void Refresh()
            {
                director.Snap();
                if (atmosphere) atmosphere.Apply();
                if (spot) spot.Snap();
                foreach (var t in tunnels) t.UpdateContactShadow();
                foreach (var v in veils) v.Apply();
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
            // The white end: solid from far, opening only as the elephant gets close.
            foreach (var (back, label) in new[] { (22f, "a"), (14f, "b"), (9f, "c"), (5f, "d") })
            {
                OnRoute("Pretty tunnel", prettyRegion.tunnelSpan.y - prettyRegion.tunnelSpan.x - back);
                Render(cam, Path.Combine(directory, $"12{label}_pretty_tunnel_end_{back:F0}.png"));
            }
            // Along the End of the World's path: complete, coming apart, nearly gone, the far mouth.
            Place(new Vector2(-BranchX, 98), 0);
            Render(cam, Path.Combine(directory, "13_world_arrive.png"));
            Place(new Vector2(-50, 122), -60);
            Render(cam, Path.Combine(directory, "14_world_trees.png"));
            Place(new Vector2(-108, 158), -20);
            Render(cam, Path.Combine(directory, "15_world_edge.png"));
            Place(new Vector2(-52, 194), 110);
            Render(cam, Path.Combine(directory, "16_world_to_connector.png"));
            Place(new Vector2(-30, 109), 180);
            Render(cam, Path.Combine(directory, "17_world_look_back.png"));
            var reveal = UnityEngine.Object.FindAnyObjectByType<GardenReveal>();
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude)) ps.Simulate(8, true, true);
            Place(new Vector2(BranchX, 94.8f), 0);
            Render(cam, Path.Combine(directory, "18_garden_arrive.png"));
            // Walking in under the pergola: the canopy should stay a fringe at the top of the view.
            foreach (var (z, label) in new[] { (97f, "a"), (99.5f, "b"), (102f, "c"), (104f, "d") })
            {
                Place(new Vector2(30.2f, z), 0);
                Render(cam, Path.Combine(directory, $"18{label}_garden_under_pergola.png"));
            }
            Place(new Vector2(30.4f, 103.4f), 25);
            Render(cam, Path.Combine(directory, "19_garden_bridge.png"));
            // At the fork past the bridge, turned toward the fountain path: its mouth should be open.
            Place(new Vector2(30.6f, 103.2f), 70);
            Render(cam, Path.Combine(directory, "19b_garden_fork_to_plaza.png"));
            Place(new Vector2(31.4f, 108.6f), 240);
            Render(cam, Path.Combine(directory, "19c_garden_fork_to_side_path.png"));
            Place(new Vector2(38.4f, 117.2f), 88);
            Render(cam, Path.Combine(directory, "20_garden_trunk.png"));
            Place(new Vector2(HeadCenter.x, 128), 0);
            Render(cam, Path.Combine(directory, "21_garden_eyes.png"));
            Place(new Vector2(41.4f, 128.6f), -80);
            Render(cam, Path.Combine(directory, "22_garden_ear.png"));
            Place(new Vector2(PlazaCenter.x - 7.5f, PlazaCenter.y - 2), 70);
            Render(cam, Path.Combine(directory, "23_garden_plaza.png"));
            Place(new Vector2(HeadCenter.x, 138), 180);
            Render(cam, Path.Combine(directory, "24_garden_look_back.png"));
            Place(RevealTrigger, 0);
            reveal.Pose(.4f);
            Render(cam, Path.Combine(directory, "25_garden_reveal_rising.png"));
            Place(RevealTrigger, 0);
            reveal.Pose(1);
            Render(cam, Path.Combine(directory, "26_garden_reveal.png"));

            // Overviews: inside the tent, and the whole layout from above.
            Place(new Vector2(0, 20), 0);
            var overview = new GameObject("Preview Camera").AddComponent<Camera>();
            overview.CopyFrom(cam);
            overview.targetTexture = null;
            overview.fieldOfView = 60;
            overview.transform.position = course.TransformPoint(new Vector3(-21, 4, -10));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(0, -6, 30)) - overview.transform.position);
            Render(overview, Path.Combine(directory, "27_overview_tent.png"));
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            overview.farClipPlane = 600;
            overview.transform.position = course.TransformPoint(new Vector3(0, 150, 10));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(0, 0, 72)) - overview.transform.position);
            Render(overview, Path.Combine(directory, "28_overview_layout.png"));
            // The End of the World from above and behind (inside the paper box), fog off to show the layout.
            Place(new Vector2(-60, 140), -30);
            overview.transform.position = course.TransformPoint(new Vector3(-20, y + 75, 96));
            overview.transform.rotation = Quaternion.LookRotation(course.TransformPoint(new Vector3(-72, y, 158)) - overview.transform.position);
            overview.backgroundColor = Color.white;
            Render(overview, Path.Combine(directory, "29_overview_world.png"));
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

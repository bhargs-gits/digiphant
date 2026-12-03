using System;
using System.IO;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// Gives the elephant a stop-motion puppet look: hand-made plasticine with fingerprints, thumb
    /// smears and tool marks, glossy bead eyes, and choppy 12 fps posing (see StopMotionPuppet).
    ///
    /// Only the look changes. The mesh, skeleton, animations and movement are untouched: the
    /// elephant's renderer gets a new material (an override in the open scene only; the prefab and
    /// M_Elephant are not changed), and a StopMotionPuppet component is added next to it.
    ///
    /// The clay textures are painted from the elephant's own texture, so they fit its UV layout.
    /// </summary>
    public static class StopMotionElephant
    {
        const string TextureFolder = "Assets/StudentWork/Courses/Circus/Textures";
        const string MaterialPath = "Assets/StudentWork/Courses/Circus/Materials/Circus_ElephantClay.mat";
        const string LitShader = "Universal Render Pipeline/Lit";
        const int Size = 1024;

        // UV discs of the two eyeballs (bottom corners of the elephant's texture).
        static readonly Vector2[] EyeCentres = { new Vector2(.076f, .076f), new Vector2(.924f, .076f) };
        const float EyeRadius = .064f;

        [MenuItem("ABA/Circus/Make Elephant Stop-Motion (open scene)")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            Apply(SceneManager.GetActiveScene());
        }

        [MenuItem("ABA/Circus/Remove Elephant Stop-Motion (open scene)")]
        public static void RemoveFromOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Stop Play mode first."); return; }
            var skin = FindElephant(SceneManager.GetActiveScene(), out _, out _);
            if (!skin) return;
            foreach (var puppet in skin.GetComponents<StopMotionPuppet>()) Undo.DestroyObjectImmediate(puppet);
            if (PrefabUtility.IsPartOfPrefabInstance(skin))
            {
                var property = new SerializedObject(skin).FindProperty("m_Materials");
                PrefabUtility.RevertPropertyOverride(property, InteractionMode.UserAction);
            }
            EditorSceneManager.MarkSceneDirty(skin.gameObject.scene);
            Debug.Log("ABA_STOPMOTION_REMOVED " + skin.gameObject.scene.path);
        }

        /// <summary>Command line: -executeMethod ABA.Circus.EditorTools.StopMotionElephant.BatchApply [-stopMotionScene PATH]</summary>
        public static void BatchApply()
        {
            string path = "Assets/StudentWork/Scenes/ABA_Circus.unity";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-stopMotionScene") path = args[i + 1];
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (Apply(scene)) EditorSceneManager.SaveScene(scene);
        }

        public static bool Apply(Scene scene)
        {
            var skin = FindElephant(scene, out int slot, out var paintFrom);
            if (!skin) return false;
            if (!paintFrom)
            {
                Debug.LogError("ABA_STOPMOTION_FAILED the elephant's material has no base texture to paint from.");
                return false;
            }

            var clay = ClayMaterial(paintFrom);

            Undo.RecordObject(skin, "Stop-motion elephant");
            var materials = skin.sharedMaterials;
            materials[slot] = clay;
            skin.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(skin);

            var puppet = skin.GetComponent<StopMotionPuppet>();
            if (!puppet) puppet = Undo.AddComponent<StopMotionPuppet>(skin.gameObject);
            puppet.puppet = skin;
            EditorUtility.SetDirty(puppet);

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"ABA_STOPMOTION_OK {scene.path} | {skin.name}: {paintFrom.name} -> {clay.name}, " +
                      $"{puppet.framesPerSecond} fps posing, boil {puppet.boil}. Save the scene to keep it.");
            return true;
        }

        /// <summary>
        /// The elephant's skinned mesh, the material slot to make clay, and the material to paint the
        /// clay from (M_Elephant; the prefab's own one if the elephant is already clay).
        /// </summary>
        static SkinnedMeshRenderer FindElephant(Scene scene, out int slot, out Material paintFrom)
        {
            slot = 0;
            paintFrom = null;
            DigiPhantLocomotion locomotion = null;
            foreach (var root in scene.GetRootGameObjects())
                if (!locomotion) locomotion = root.GetComponentInChildren<DigiPhantLocomotion>(true);
            Transform search = locomotion && locomotion.travelRoot ? locomotion.travelRoot : null;
            if (!search)
            {
                Debug.LogError("ABA_STOPMOTION_FAILED no DigiPhantLocomotion with a travel root in " + scene.path);
                return null;
            }

            SkinnedMeshRenderer best = null;
            foreach (var skin in search.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!best || (skin.sharedMesh && best.sharedMesh && skin.sharedMesh.vertexCount > best.sharedMesh.vertexCount))
                    best = skin;
            if (!best)
            {
                Debug.LogError("ABA_STOPMOTION_FAILED no skinned mesh under " + search.name);
                return null;
            }

            var source = PrefabUtility.GetCorrespondingObjectFromSource(best);
            var current = best.sharedMaterials;
            for (int i = 0; i < current.Length; i++)
            {
                var material = current[i];
                if (!material) continue;
                if (AssetDatabase.GetAssetPath(material) == MaterialPath)
                {
                    slot = i;
                    if (source && i < source.sharedMaterials.Length) paintFrom = source.sharedMaterials[i];
                    return best;
                }
                if (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap"))
                {
                    slot = i;
                    paintFrom = material;
                    return best;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ material

        static Material ClayMaterial(Material original)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

            var baseArt = original.GetTexture("_BaseMap") as Texture2D;
            var normalArt = original.HasProperty("_BumpMap") ? original.GetTexture("_BumpMap") as Texture2D : null;

            ReadSource(baseArt, normalArt, out var colour, out var normals, out var inside);
            var albedo = PaintAlbedo(colour, inside, out var marks);
            var normal = PaintNormals(normals, inside);
            PaintPrints(out var printsHeight, out var printsDust);

            var albedoTexture = Save("ElephantClay_D", Size, Size, albedo, true, false);
            var normalTexture = Save("ElephantClay_N", Size, Size, normal, false, true);
            var printNormal = Save("ClayPrints_N", PrintSize, PrintSize, PrintNormals(printsHeight), false, true);
            var printAlbedo = Save("ClayPrints_D", PrintSize, PrintSize, PrintShading(printsHeight, printsDust), false, false);
            var mask = Save("ElephantClay_Mask", Size, Size, marks, false, false);

            var m = existing;
            if (!m)
            {
                m = new Material(Shader.Find(LitShader)) { name = "Circus_ElephantClay" };
                AssetDatabase.CreateAsset(m, MaterialPath);
            }
            m.shader = Shader.Find(LitShader);
            m.SetFloat("_WorkflowMode", 1);
            m.SetFloat("_Surface", 0);
            m.SetFloat("_Cull", 2);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", albedoTexture);
            m.SetTexture("_MainTex", albedoTexture);

            // Soft satin sheen of handled plasticine; glossier tusks and glass-bead eyes (albedo alpha).
            m.SetFloat("_Metallic", 0);
            m.SetFloat("_Smoothness", 1);
            m.SetFloat("_SmoothnessTextureChannel", 1);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_SpecularHighlights", 1);
            m.SetFloat("_EnvironmentReflections", 1);

            // The elephant's big folds stay as soft sculpted creases.
            m.SetTexture("_BumpMap", normalTexture);
            m.SetFloat("_BumpScale", 1);
            m.EnableKeyword("_NORMALMAP");

            // Fingerprints, thumb smears and tool marks, tiled over the body.
            m.SetTexture("_DetailMask", mask);
            m.SetTexture("_DetailAlbedoMap", printAlbedo);
            m.SetTexture("_DetailNormalMap", printNormal);
            m.SetTextureScale("_DetailAlbedoMap", Vector2.one * PrintTiling);
            m.SetTextureOffset("_DetailAlbedoMap", Vector2.zero);
            m.SetFloat("_DetailAlbedoMapScale", 1);
            m.SetFloat("_DetailNormalMapScale", 1);
            m.EnableKeyword("_DETAIL_MULX2");
            m.DisableKeyword("_DETAIL_SCALED");

            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        // ------------------------------------------------------------------ the elephant's own art

        /// <summary>The source albedo and normals at 1024, with the empty space between UV islands marked.</summary>
        static void ReadSource(Texture2D baseArt, Texture2D normalArt, out Color[] colour, out Vector3[] normals, out float[] inside)
        {
            var source = Load(baseArt);
            int step = source.width / Size;
            colour = Downsample(source, step);
            UnityEngine.Object.DestroyImmediate(source);

            inside = new float[Size * Size];
            for (int i = 0; i < inside.Length; i++)
            {
                var c = colour[i];
                inside[i] = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > .03f ? 1 : 0;
            }

            normals = new Vector3[Size * Size];
            if (normalArt)
            {
                var n = Load(normalArt);
                var encoded = Downsample(n, n.width / Size);
                UnityEngine.Object.DestroyImmediate(n);
                for (int i = 0; i < normals.Length; i++)
                    normals[i] = new Vector3(encoded[i].r * 2 - 1, encoded[i].g * 2 - 1, encoded[i].b * 2 - 1);
            }
            else
                for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.forward;
        }

        static Texture2D Load(Texture2D asset)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(asset)));
            return texture;
        }

        static Color[] Downsample(Texture2D texture, int step)
        {
            if (texture.width != texture.height || texture.width < Size || texture.width % Size != 0)
            {
                var resampled = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        resampled[y * Size + x] = texture.GetPixelBilinear((x + .5f) / Size, (y + .5f) / Size);
                return resampled;
            }
            var pixels = texture.GetPixels32();
            int w = texture.width;
            var result = new Color[Size * Size];
            float scale = 1f / (step * step * 255f);
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int j = 0; j < step; j++)
                    {
                        int row = (y * step + j) * w + x * step;
                        for (int i = 0; i < step; i++)
                        {
                            var p = pixels[row + i];
                            r += p.r; g += p.g; b += p.b;
                        }
                    }
                    result[y * Size + x] = new Color(r * scale, g * scale, b * scale, 1);
                }
            return result;
        }

        /// <summary>Blur that only averages pixels inside the UV islands (no dark seams from the empty space).</summary>
        static Color[] Blur(Color[] source, float[] inside, int radius, int passes)
        {
            var a = (Color[])source.Clone();
            var weight = (float[])inside.Clone();
            for (int i = 0; i < a.Length; i++) a[i] *= weight[i];
            var b = new Color[a.Length];
            var wb = new float[a.Length];
            for (int pass = 0; pass < passes; pass++)
                for (int axis = 0; axis < 2; axis++)
                {
                    for (int y = 0; y < Size; y++)
                        for (int x = 0; x < Size; x++)
                        {
                            Color sum = Color.clear; float ws = 0;
                            for (int k = -radius; k <= radius; k++)
                            {
                                int xx = axis == 0 ? Mathf.Clamp(x + k, 0, Size - 1) : x;
                                int yy = axis == 1 ? Mathf.Clamp(y + k, 0, Size - 1) : y;
                                int j = yy * Size + xx;
                                sum += a[j]; ws += weight[j];
                            }
                            b[y * Size + x] = sum; wb[y * Size + x] = ws;
                        }
                    (a, b) = (b, a);
                    (weight, wb) = (wb, weight);
                }
            var result = new Color[a.Length];
            for (int i = 0; i < a.Length; i++) result[i] = weight[i] > 1e-4f ? a[i] / weight[i] : Color.clear;
            return result;
        }

        // ------------------------------------------------------------------ the clay body

        /// <summary>
        /// Lilac-grey plasticine: the photo skin detail is blurred away, the elephant's shading kept as
        /// soft painted bands, with streaks of slightly different clay kneaded in. Cream tusks, black
        /// glass-bead eyes. Alpha is smoothness.
        /// </summary>
        static Color[] PaintAlbedo(Color[] source, float[] inside, out Color[] marks)
        {
            marks = new Color[Size * Size];
            var soft = Blur(source, inside, 2, 2);

            float lumSum = 0, count = 0;
            for (int i = 0; i < soft.Length; i++)
                if (inside[i] > 0) { lumSum += Lum(soft[i]); count++; }
            float mean = count > 0 ? lumSum / count : .5f;

            Color clay = new Color(.45f, .45f, .54f);
            Color clayWarm = new Color(.53f, .46f, .50f);
            Color clayCool = new Color(.40f, .45f, .55f);
            Color tusk = new Color(.88f, .83f, .70f);
            Color bead = new Color(.02f, .018f, .02f);
            Color iris = new Color(.16f, .07f, .03f);

            var result = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    float u = (x + .5f) / Size, v = (y + .5f) / Size;
                    Color s = soft[i];
                    if (s.a <= 0 && inside[i] <= 0) s = new Color(mean, mean, mean, 1);   // empty space: plain clay

                    // Shading: the elephant's own folds, softened into gentle painted bands.
                    float shade = Mathf.Clamp(Lum(s) / mean, .55f, 1.35f);
                    shade = 1 + (shade - 1) * .75f;
                    shade = SoftSteps(shade, .1f);

                    // Hand-kneaded clay: broad streaks of warmer and cooler clay.
                    float streak = .5f + (Marble(u, v) - .5f) * .6f;
                    Color body = streak < .5f ? Color.Lerp(clayCool, clay, streak * 2) : Color.Lerp(clay, clayWarm, streak * 2 - 1);
                    body *= shade * (.97f + .06f * Fine(u, v));
                    body.a = .42f;

                    // Tusks: the cream-coloured islands.
                    float yellow = (s.r + s.g) * .5f - s.b;
                    float tuskMask = Smooth(.05f, .1f, yellow) * Smooth(.45f, .6f, Lum(s));
                    Color tuskColour = tusk * (.92f + .08f * shade);
                    tuskColour.a = .55f;
                    Color c = Color.Lerp(body, tuskColour, tuskMask);
                    float markAmount = 1 - .6f * tuskMask;   // tusks: smoother, harder clay

                    // Eyes: glossy black beads with a faint brown ring.
                    float eye = EyeMask(u, v, out float r);
                    if (eye > 0)
                    {
                        Color e = Color.Lerp(bead, iris, Smooth(.12f, .22f, r) * (1 - Smooth(.34f, .46f, r)) * .8f);
                        e.a = .93f;
                        c = Color.Lerp(c, e, eye);
                        markAmount *= 1 - eye;
                    }
                    result[i] = c;
                    marks[i] = new Color(1, 1, 1, markAmount);
                }
            return result;
        }

        /// <summary>The elephant's own normal map, blurred so only the big folds remain (soft sculpted creases).</summary>
        static Color[] PaintNormals(Vector3[] normals, float[] inside)
        {
            var asColour = new Color[normals.Length];
            for (int i = 0; i < normals.Length; i++) asColour[i] = new Color(normals[i].x, normals[i].y, normals[i].z, 1);
            var soft = Blur(asColour, inside, 3, 2);
            var result = new Color[normals.Length];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    var n = new Vector3(soft[i].r, soft[i].g, soft[i].b);
                    if (inside[i] <= 0 || n.sqrMagnitude < 1e-4f) n = Vector3.forward;
                    float eye = EyeMask((x + .5f) / Size, (y + .5f) / Size, out _);
                    n = new Vector3(n.x * .85f * (1 - eye), n.y * .85f * (1 - eye), Mathf.Max(.2f, n.z)).normalized;
                    result[i] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            return result;
        }

        static float EyeMask(float u, float v, out float radius)
        {
            radius = 1;
            float mask = 0;
            foreach (var c in EyeCentres)
            {
                float d = Vector2.Distance(new Vector2(u, v), c) / EyeRadius;
                if (d < radius) radius = d;
                mask = Mathf.Max(mask, 1 - Smooth(.9f, 1, d));
            }
            return mask;
        }

        // ------------------------------------------------------------------ fingerprints

        const int PrintSize = 1024;
        const float PrintTiling = 3;

        /// <summary>
        /// A tiling height map of what hands and tools leave on plasticine: fingerprint whorls pressed
        /// in, thumb smears with ridges of pushed clay along their sides and skin lines dragged along
        /// them, sculpting-tool scratches, lumps, and a few specks of dust.
        /// </summary>
        static void PaintPrints(out float[] height, out float[] dust)
        {
            int n = PrintSize;
            height = new float[n * n];
            dust = new float[n * n];
            var rnd = new System.Random(20261203);
            float R() => (float)rnd.NextDouble();

            // Gentle unevenness of hand-shaped clay.
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (float)x / n, v = (float)y / n, t = Mathf.PI * 2;
                    height[y * n + x] = .18f * Mathf.Sin(t * (2 * u + v) + 1.1f) + .12f * Mathf.Sin(t * (3 * v - 2 * u) + 2.3f)
                                        + .07f * Mathf.Sin(t * (5 * u + 4 * v) + .4f);
                }

            // Thumb presses: shallow round dents all over, so the surface looks shaped by hand.
            for (int k = 0; k < 70; k++)
            {
                var c = new Vector2(R(), R());
                float radius = .03f + R() * .04f, depth = .5f + R() * .6f, aspect = .7f + R() * .3f, angle = R() * Mathf.PI;
                Stamp(height, c, radius * 1.6f, (p, h) =>
                {
                    float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                    var q = new Vector2(ca * p.x + sa * p.y, (-sa * p.x + ca * p.y) / aspect);
                    float d = q.magnitude / radius;
                    return h - depth * Mathf.Exp(-d * d * 2.2f);   // soft, no rim
                });
            }

            // Thumb smears.
            for (int k = 0; k < 18; k++)
            {
                var a = new Vector2(R(), R());
                float angle = R() * Mathf.PI * 2, length = .07f + R() * .12f, width = .025f + R() * .025f;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float depth = 1.1f + R() * .8f;
                Stamp(height, a, length + width * 2, (p, h) =>
                {
                    float along = Vector2.Dot(p, dir);
                    float across = Vector2.Dot(p, new Vector2(-dir.y, dir.x));
                    float t = Mathf.Clamp(along, -length * .5f, length * .5f);
                    float d = Mathf.Sqrt((along - t) * (along - t) + across * across) / width;   // 0 on the stroke's spine
                    if (d > 1.9f) return h;
                    float trough = -depth * Mathf.Exp(-d * d * 1.6f);
                    float lip = .3f * depth * Mathf.Exp(-Mathf.Pow((d - 1.25f) / .4f, 2));
                    float drag = .22f * Mathf.Sin(across / width * 26) * (1 - Smooth(.2f, .9f, d));
                    // Deeper where the thumb pressed first, fading out at the end of the stroke.
                    float press = Mathf.Lerp(1, .45f, Smooth(-length * .5f, length * .5f, along));
                    return h + (trough + drag) * press + lip;
                });
            }

            // Fingerprints: oval whorls pressed in, often only partly.
            for (int k = 0; k < 22; k++)
            {
                var c = new Vector2(R(), R());
                float radius = .03f + R() * .03f, aspect = .65f + R() * .2f, angle = R() * Mathf.PI;
                float ridges = 5 + R() * 2.5f, depth = .3f + R() * .3f;
                var cut = new Vector2(Mathf.Cos(R() * 6.283f), Mathf.Sin(R() * 6.283f));
                float cutAt = -.2f + R() * .9f;
                Stamp(height, c, radius * 1.1f, (p, h) =>
                {
                    float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                    var q = new Vector2(ca * p.x + sa * p.y, -sa * p.x + ca * p.y);
                    q.x /= aspect;
                    float d = q.magnitude / radius;
                    if (d > 1) return h;
                    float swirl = Mathf.Atan2(q.y, q.x);
                    float ridge = .5f + .5f * Mathf.Cos(2 * Mathf.PI * (d * ridges + .35f * Mathf.Sin(swirl + d * 2)));
                    float keep = 1 - Smooth(.7f, 1, d);
                    keep *= Smooth(cutAt - .25f, cutAt + .25f, Vector2.Dot(p / radius, cut));   // partial prints
                    return h - keep * depth * (.45f + .55f * ridge);
                });
            }

            // Sculpting-tool scratches.
            for (int k = 0; k < 10; k++)
            {
                var a = new Vector2(R(), R());
                float angle = R() * Mathf.PI * 2, length = .04f + R() * .08f, width = .0025f + R() * .002f;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Stamp(height, a, length, (p, h) =>
                {
                    float along = Vector2.Dot(p, dir);
                    if (Mathf.Abs(along) > length * .5f) return h;
                    float across = Vector2.Dot(p, new Vector2(-dir.y, dir.x)) / width;
                    float fade = 1 - Smooth(.3f, .5f, Mathf.Abs(along) / length);
                    return h - .5f * fade * Mathf.Exp(-across * across) + .15f * fade * Mathf.Exp(-Mathf.Pow(Mathf.Abs(across) - 1.6f, 2) * 2);
                });
            }

            // Specks of dust and fluff stuck on the clay.
            for (int k = 0; k < 45; k++)
            {
                var c = new Vector2(R(), R());
                float radius = .0015f + R() * .0015f;
                Stamp(height, c, radius, (p, h) => h + .2f * (1 - Smooth(.4f, 1, p.magnitude / radius)));
                Stamp(dust, c, radius, (p, h) => Mathf.Max(h, 1 - Smooth(.4f, 1, p.magnitude / radius)));
            }
        }

        /// <summary>Applies a feature around centre c (tile units), wrapping across the tile's edges.</summary>
        static void Stamp(float[] height, Vector2 c, float reach, Func<Vector2, float, float> paint)
        {
            int n = PrintSize;
            int r = Mathf.CeilToInt(reach * n) + 1;
            int cx = Mathf.RoundToInt(c.x * n), cy = Mathf.RoundToInt(c.y * n);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = ((cx + dx) % n + n) % n, y = ((cy + dy) % n + n) % n;
                    var p = new Vector2((cx + dx + .5f) / n - c.x, (cy + dy + .5f) / n - c.y);
                    int i = y * n + x;
                    height[i] = paint(p, height[i]);
                }
        }

        static Color[] PrintNormals(float[] height)
        {
            int n = PrintSize;
            const float strength = 3.2f;
            var result = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = height[y * n + (x + 1) % n] - height[y * n + (x - 1 + n) % n];
                    float dy = height[((y + 1) % n) * n + x] - height[((y - 1 + n) % n) * n + x];
                    var normal = new Vector3(-dx * strength, -dy * strength, 1).normalized;
                    result[y * n + x] = new Color(normal.x * .5f + .5f, normal.y * .5f + .5f, normal.z * .5f + .5f, 1);
                }
            return result;
        }

        /// <summary>Detail albedo (0.5 = no change): pressed-in marks a touch darker, dust specks darker still.</summary>
        /// <summary>
        /// Detail albedo (0.5 = no change). Grooves (fingerprint lines, smear edges, scratches) a little
        /// darker and the clay between them a little lighter, so the marks still show when the light
        /// comes from behind the camera and flattens the bumps. Dust specks darker.
        /// </summary>
        static Color[] PrintShading(float[] height, float[] dust)
        {
            int n = PrintSize;
            var broad = WrapBlur(height, n, 5, 2);
            var result = new Color[n * n];
            for (int i = 0; i < result.Length; i++)
            {
                float cavity = height[i] - broad[i];            // < 0 in grooves, > 0 on ridges
                float g = .5f * (1 + Mathf.Clamp(cavity * .8f, -.22f, .08f)) * (1 - .1f * Mathf.Clamp01(-height[i] * .5f));
                g *= 1 - .45f * dust[i];
                result[i] = new Color(g, g, g, 1);
            }
            return result;
        }

        static float[] WrapBlur(float[] source, int n, int radius, int passes)
        {
            var a = (float[])source.Clone();
            var b = new float[a.Length];
            for (int pass = 0; pass < passes; pass++)
                for (int axis = 0; axis < 2; axis++)
                {
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            float sum = 0;
                            for (int k = -radius; k <= radius; k++)
                            {
                                int xx = axis == 0 ? ((x + k) % n + n) % n : x;
                                int yy = axis == 1 ? ((y + k) % n + n) % n : y;
                                sum += a[yy * n + xx];
                            }
                            b[y * n + x] = sum / (2 * radius + 1);
                        }
                    (a, b) = (b, a);
                }
            return a;
        }

        // ------------------------------------------------------------------ helpers

        static Texture2D Save(string name, int w, int h, Color[] pixels, bool srgb, bool normalMap)
        {
            string path = TextureFolder + "/" + name + ".png";
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb);
            texture.SetPixels(pixels);
            texture.Apply();
            Directory.CreateDirectory(TextureFolder);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.wrapMode = name.StartsWith("ClayPrints") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = Mathf.Max(w, h);
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Lum(Color c) => c.r * .3f + c.g * .59f + c.b * .11f;

        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Quantises x into steps with soft ramps between them (painted bands, not hard posterising).</summary>
        static float SoftSteps(float x, float step)
        {
            float k = x / step, f = k - Mathf.Floor(k);
            return (Mathf.Floor(k) + Smooth(.3f, .7f, f)) * step;
        }

        /// <summary>0..1 streaks, like two clays not quite kneaded together.</summary>
        static float Marble(float u, float v)
        {
            float w = u * 9 + 2.2f * Mathf.Sin(v * 7 + 1.3f) + 1.4f * Mathf.Sin(u * 5.3f + v * 3.1f);
            float s = .5f + .5f * Mathf.Sin(w + .8f * Mathf.Sin(v * 13 + u * 4));
            return Mathf.Clamp01(.5f + (s - .5f) * .9f + .15f * Mathf.Sin(u * 23 + v * 17));
        }

        static float Fine(float u, float v) => .5f + .5f * Mathf.Sin(u * 61 + Mathf.Sin(v * 47) * 2) * Mathf.Sin(v * 53 + u * 11);
    }
}

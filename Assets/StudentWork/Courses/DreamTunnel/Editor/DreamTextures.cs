using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ABA.Tunnel.EditorTools
{
    /// <summary>
    /// Paints the course textures in code and saves them as PNGs (all seamless where they tile).
    /// Real world: faded blue-grey wallpaper with a throwaway sprig pattern and stains, dull grey
    /// floorboards, a rainy window. Other world: saturated warm damask, honey floorboards, a rug of
    /// concentric rings echoing the tunnel, a glowing night-garden window.
    /// </summary>
    public static class DreamTextures
    {
        public const string Folder = "Assets/StudentWork/Courses/DreamTunnel/Textures";

        public static Texture2D RealWallpaper() => Make("RealWallpaper", 512, 512, true, (u, v) =>
        {
            Color b = new Color(.47f, .52f, .56f);
            float stripe = Band(u * 6, .18f);                       // six pale stripes per tile
            Color c = Color.Lerp(b, new Color(.53f, .58f, .61f), stripe * .6f);
            float sprig = Dots(u * 6 + .5f, v * 6, .12f) + Dots(u * 6, v * 6 + .5f, .07f) * .6f;
            c = Color.Lerp(c, new Color(.40f, .45f, .47f), sprig * .5f);
            float stain = Mathf.Clamp01(Periodic(u, v, 2, 7) * 1.6f - .55f);
            c = Color.Lerp(c, new Color(.45f, .45f, .40f), stain * .55f);
            return c * (.94f + .06f * Periodic(u, v, 9, 3));
        });

        public static Texture2D RealFloor() => Make("RealFloor", 512, 512, true, (u, v) =>
            Planks(u, v, 8, new Color(.33f, .30f, .27f), .07f, .55f));

        public static Texture2D OtherWallpaper() => Make("OtherWallpaper", 512, 512, true, (u, v) =>
        {
            Color b = new Color(.62f, .16f, .14f);
            float x = Frac(u * 4), y = Frac(v * 4);
            // Diamond lattice with a quatrefoil in each diamond.
            float diamond = Mathf.Abs(x - .5f) + Mathf.Abs(y - .5f);
            float lattice = 1 - Smooth(.02f, .05f, Mathf.Abs(diamond - .5f));
            float r = new Vector2(x - .5f, y - .5f).magnitude;
            float angle = Mathf.Atan2(y - .5f, x - .5f);
            float petals = .16f + .07f * Mathf.Cos(angle * 4);
            float flower = 1 - Smooth(petals - .02f, petals + .01f, r);
            float heart = 1 - Smooth(.035f, .05f, r);
            Color gold = new Color(.95f, .67f, .27f), cream = new Color(1f, .86f, .55f);
            Color c = Color.Lerp(b, new Color(.74f, .25f, .16f), Band(u * 8, .5f) * .35f);
            c = Color.Lerp(c, gold, Mathf.Max(lattice, flower) * .9f);
            c = Color.Lerp(c, cream, heart);
            return c * (.95f + .05f * Periodic(u, v, 7, 11));
        });

        public static Texture2D OtherFloor() => Make("OtherFloor", 512, 512, true, (u, v) =>
            Planks(u, v, 8, new Color(.66f, .38f, .18f), .1f, .35f));

        public static Texture2D RingRug() => Make("RingRug", 512, 512, false, (u, v) =>
        {
            float r = new Vector2(u - .5f, v - .5f).magnitude * 2;
            if (r > 1) return new Color(.15f, .05f, .12f);
            Color[] rings = { new Color(.98f, .55f, .9f), new Color(.66f, .5f, .93f), new Color(.14f, .5f, .7f),
                              new Color(.95f, .62f, .2f), new Color(.16f, .28f, .66f), new Color(.85f, .2f, .3f) };
            float wobble = .02f * Mathf.Sin(Mathf.Atan2(v - .5f, u - .5f) * 7);
            float ring = Mathf.Max(0, r + wobble) * 9;
            int i = Mathf.FloorToInt(ring) % rings.Length;
            float edge = Frac(ring);
            Color c = rings[i] * (edge > .88f ? .55f : 1f);
            return Color.Lerp(c, new Color(.95f, .67f, .27f), r > .93f ? 1 : 0);
        });

        public static Texture2D RainWindow() => Make("RainWindow", 256, 512, false, (u, v) =>
        {
            Color c = Color.Lerp(new Color(.36f, .41f, .46f), new Color(.66f, .71f, .75f), v);
            float streak = 0;
            for (int i = 0; i < 9; i++)
            {
                float x = Frac(i * .618f + .13f), wobble = .01f * Mathf.Sin(v * 40 + i);
                streak = Mathf.Max(streak, (1 - Smooth(0, .012f, Mathf.Abs(u - x - wobble))) * Frac(v * 1.7f + i * .37f));
            }
            float drops = Dots(u * 10, v * 20, .1f) * (Hash(Mathf.Floor(u * 10), Mathf.Floor(v * 20)) > .6f ? 1 : 0);
            return c * (1 - .18f * streak) + new Color(.12f, .14f, .16f) * drops;
        });

        public static Texture2D NightWindow() => Make("NightWindow", 256, 512, false, (u, v) =>
        {
            Color c = Color.Lerp(new Color(.06f, .05f, .2f), new Color(.32f, .16f, .48f), v * v);
            float hills = .25f + .06f * Mathf.Sin(u * 9 + 1) + .04f * Mathf.Sin(u * 23);
            if (v < hills) c = new Color(.04f, .1f, .14f);
            for (int i = 0; i < 14; i++)
            {
                Vector2 p = new Vector2(Hash(i, 1), Mathf.Lerp(.08f, .55f, Hash(i, 2)));
                float d = (new Vector2(u, v * 2) - new Vector2(p.x, p.y * 2)).magnitude;
                c += new Color(1f, .75f, .4f) * Mathf.Exp(-d * d * 1800) * 1.4f + new Color(.9f, .5f, .8f) * Mathf.Exp(-d * d * 120) * .12f;
            }
            return c;
        });

        // ---- helpers ----

        static Color Planks(float u, float v, int count, Color wood, float variation, float grainAmount)
        {
            float row = v * count;
            int plank = Mathf.FloorToInt(row);
            float across = Frac(row);
            float offset = Hash(plank, 3);
            float along = Frac(u * 2 + offset);                        // two boards per tile per row
            int board = Mathf.FloorToInt(u * 2 + offset) % 2;
            float shade = 1 + (Hash(plank, board + 5) - .5f) * 2 * variation;
            float grain = Mathf.Sin((u * 2 + offset) * Mathf.PI * 20 + Mathf.Sin(across * 6 + plank) * 3) * .5f + .5f; // whole cycles: seamless
            Color c = wood * shade * (1 - grainAmount * .25f * grain);
            float gap = Mathf.Max(1 - Smooth(0, .04f, across), 1 - Smooth(0, .008f, Mathf.Min(along, 1 - along)));
            return Color.Lerp(c, c * .35f, gap);
        }

        // Shader-style smoothstep(edge0, edge1, x). (Unity's Mathf.SmoothStep(from, to, t) is different.)
        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }

        static float Frac(float x) => x - Mathf.Floor(x);
        static float Band(float x, float width) => 1 - Smooth(width * .4f, width * .5f, Mathf.Abs(Frac(x) - .5f));
        static float Dots(float x, float y, float radius) =>
            1 - Smooth(radius * .6f, radius, new Vector2(Frac(x) - .5f, Frac(y) - .5f).magnitude);
        static float Hash(float a, float b) => Frac(Mathf.Sin(a * 127.1f + b * 311.7f) * 43758.5453f);

        // Seamless soft noise: sum of sines with whole-number frequencies in u and v.
        static float Periodic(float u, float v, int f1, int f2)
        {
            float t = Mathf.PI * 2;
            return .5f + .25f * Mathf.Sin(t * (f1 * u + 2 * v) + 1.3f) + .15f * Mathf.Sin(t * (f2 * v - u) + 4.1f)
                 + .1f * Mathf.Sin(t * ((f1 + f2) * u + f1 * v));
        }

        static Texture2D Make(string name, int w, int h, bool tiling, Func<float, float, Color> paint)
        {
            string path = Folder + "/" + name + ".png";
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = paint((x + .5f) / w, (y + .5f) / h);
                    c.a = 1;
                    pixels[y * w + x] = c;
                }
            var texture = new Texture2D(w, h, TextureFormat.RGB24, false);
            texture.SetPixels(pixels);
            texture.Apply();
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = tiling ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}

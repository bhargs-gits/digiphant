using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ABA.Circus.EditorTools
{
    /// <summary>
    /// Paints the circus textures in code and saves them as PNGs. A slightly shabby, dusty big top:
    /// deep red and old-cream canvas stripes with seams and grime, sawdust, worn painted planks,
    /// a red and cream ring curb, twisted rope and gold-edged streamers.
    /// </summary>
    public static class CircusTextures
    {
        public const string Folder = "Assets/StudentWork/Courses/Circus/Textures";

        /// <summary>One red and one cream stripe across U; repeats every 8 units up the wall in V.</summary>
        public static Texture2D TentStripes() => Make("TentStripes", 512, 512, true, (u, v) =>
        {
            Color red = new Color(.50f, .07f, .09f), cream = new Color(.80f, .71f, .55f);
            float edge = Smooth(.47f, .5f, u) * (1 - Smooth(.97f, 1f, u));
            Color c = Color.Lerp(red, cream, edge);
            float seam = 1 - Smooth(.004f, .012f, Mathf.Min(Mathf.Abs(u - .5f), Mathf.Min(u, 1 - u)));
            c = Color.Lerp(c, c * .55f, seam * .8f);
            float stitch = seam * Band(v * 64, .4f);
            c = Color.Lerp(c, new Color(.85f, .78f, .6f), stitch * .25f);
            float grime = Mathf.Clamp01(Periodic(u, v, 3, 5) * 1.5f - .6f);
            c = Color.Lerp(c, c * new Color(.62f, .55f, .45f), grime * .6f);
            float weave = .96f + .04f * Hash(Mathf.Floor(u * 256), Mathf.Floor(v * 256));
            return c * weave * (.9f + .1f * Periodic(u, v, 9, 4));
        });

        public static Texture2D Sawdust() => Make("Sawdust", 512, 512, true, (u, v) =>
        {
            Color b = new Color(.52f, .40f, .27f);
            float speck = Hash(Mathf.Floor(u * 512), Mathf.Floor(v * 512));
            float chips = Hash(Mathf.Floor(u * 128), Mathf.Floor(v * 128));
            Color c = Color.Lerp(b, new Color(.70f, .57f, .38f), speck * .45f);
            c = Color.Lerp(c, new Color(.32f, .23f, .15f), Mathf.Clamp01(chips * 3 - 2.5f) * .8f);
            float trodden = Mathf.Clamp01(Periodic(u, v, 2, 3) * 1.6f - .5f);
            return Color.Lerp(c, c * .7f, trodden * .5f);
        });

        public static Texture2D RingFloor() => Make("RingFloor", 512, 512, false, (u, v) =>
        {
            float x = (u - .5f) * 2, y = (v - .5f) * 2;
            float radius = Mathf.Sqrt(x * x + y * y);
            float angle = Mathf.Atan2(y, x);
            float turn = angle / (Mathf.PI * 2);
            turn -= Mathf.Floor(turn);
            int sector = Mathf.FloorToInt(turn * 16);
            float sectorPosition = turn * 16 - sector;
            float starEdge = .61f + .13f * Mathf.Cos(angle * 16);

            Color teal = new Color(.035f, .27f, .24f);
            Color mint = new Color(.12f, .43f, .35f);
            Color ochre = new Color(.76f, .43f, .16f);
            Color cream = new Color(.94f, .76f, .48f);
            Color red = new Color(.43f, .055f, .06f);
            Color gold = new Color(.95f, .62f, .2f);

            Color c = sector % 2 == 0 ? teal : ochre;
            if (radius < starEdge) c = sector % 2 == 0 ? mint : cream;
            else c = sector % 2 == 0 ? red : ochre;
            if (radius < .22f) c = sector % 2 == 0 ? cream : red;

            float radialLine = 1 - Smooth(.012f, .028f, Mathf.Min(sectorPosition, 1 - sectorPosition));
            c = Color.Lerp(c, gold, radialLine * .72f);
            float bands = Mathf.Max(
                1 - Smooth(.008f, .018f, Mathf.Abs(radius - .22f)),
                1 - Smooth(.008f, .018f, Mathf.Abs(radius - .26f)),
                1 - Smooth(.008f, .018f, Mathf.Abs(radius - .76f)),
                1 - Smooth(.008f, .018f, Mathf.Abs(radius - .8f)),
                1 - Smooth(.008f, .018f, Mathf.Abs(radius - .96f)));
            c = Color.Lerp(c, gold, bands);

            float grain = .97f + .03f * Hash(Mathf.Floor(u * 512), Mathf.Floor(v * 512));
            return c * grain;
        });

        public static Texture2D Planks() => Make("CircusPlanks", 512, 512, true, (u, v) =>
        {
            const int count = 6;
            float x = u * count;
            int plank = Mathf.FloorToInt(x);
            float local = x - plank;
            float shift = Hash(plank, 3);
            Color wood = new Color(.36f, .2f, .13f);
            Color c = wood * (.85f + .3f * Hash(plank, 9));
            float grain = Mathf.Sin((v + shift) * 60 + Mathf.Sin(local * 9 + plank) * 2) * .5f + .5f;
            c = Color.Lerp(c, c * .75f, grain * .35f);
            // Flaking red paint.
            float paint = Mathf.Clamp01(Periodic(u, Frac(v + shift), 4, 6) * 2.2f - .7f);
            c = Color.Lerp(c, new Color(.46f, .1f, .09f), paint * .7f);
            float gap = 1 - Smooth(.0f, .04f, Mathf.Min(local, 1 - local));
            float joint = 1 - Smooth(0, .01f, Mathf.Abs(Frac(v + shift) - .5f));
            return Color.Lerp(c, c * .3f, Mathf.Max(gap, joint * .8f));
        });

        /// <summary>Repeats around the ring (24 times): a red block and a cream block, gold trim on top.</summary>
        public static Texture2D RingCurb() => Make("RingCurb", 256, 256, true, (u, v) =>
        {
            Color c = u < .5f ? new Color(.62f, .1f, .1f) : new Color(.86f, .78f, .62f);
            float gold = Smooth(.48f, .52f, v) * (1 - Smooth(.6f, .64f, v));
            c = Color.Lerp(c, new Color(.85f, .62f, .25f), gold);
            float edge = 1 - Smooth(0, .03f, Mathf.Min(Mathf.Abs(u - .5f), Mathf.Min(u, 1 - u)));
            c = Color.Lerp(c, c * .5f, edge);
            return c * (.88f + .12f * Periodic(u, v, 3, 2));
        });

        public static Texture2D Rope() => Make("Rope", 128, 128, true, (u, v) =>
        {
            float strand = Mathf.Sin((u + v) * Mathf.PI * 2 * 3) * .5f + .5f;
            Color c = Color.Lerp(new Color(.42f, .33f, .2f), new Color(.72f, .6f, .4f), strand);
            return c * (.9f + .1f * Hash(Mathf.Floor(u * 128), Mathf.Floor(v * 128)));
        });

        /// <summary>U across the streamer, V along it.</summary>
        public static Texture2D Streamer() => Make("Streamer", 128, 256, false, (u, v) =>
        {
            Color c = Color.Lerp(new Color(.72f, .12f, .12f), new Color(.85f, .3f, .14f), v);
            float trim = 1 - Smooth(.06f, .1f, Mathf.Min(u, 1 - u));
            c = Color.Lerp(c, new Color(.95f, .72f, .3f), trim);
            float diamond = 1 - Smooth(.08f, .1f, Mathf.Abs(u - .5f) + Mathf.Abs(Frac(v * 3) - .5f) * .6f);
            return Color.Lerp(c, new Color(.97f, .86f, .6f), diamond * .9f);
        });

        public static Texture2D Drum() => Make("CircusDrum", 512, 256, true, (u, v) =>
        {
            Color c = new Color(.55f, .08f, .1f);
            float diamonds = Mathf.Abs(Frac(u * 8) - .5f) * 2 - Mathf.Abs(v - .5f) * 2;
            c = Color.Lerp(c, new Color(.15f, .25f, .45f), Smooth(-.05f, 0, diamonds) * (1 - Smooth(.25f, .3f, diamonds)));
            float band = Smooth(.86f, .9f, v) + (1 - Smooth(.1f, .14f, v));
            c = Color.Lerp(c, new Color(.88f, .65f, .27f), Mathf.Clamp01(band));
            return c * (.9f + .1f * Periodic(u, v, 5, 3));
        });

        /// <summary>Heavy stage curtain: deep wine velvet in vertical folds, dusty at the bottom of each tile.</summary>
        public static Texture2D Velvet() => Make("Velvet", 512, 512, true, (u, v) =>
        {
            float fold = Mathf.Sin(u * Mathf.PI * 2 * 6 + Mathf.Sin(u * Mathf.PI * 2 * 2) * .8f) * .5f + .5f;
            Color c = Color.Lerp(new Color(.10f, .015f, .03f), new Color(.38f, .05f, .09f), Mathf.Pow(fold, 1.6f));
            c = Color.Lerp(c, c * new Color(1.1f, .9f, .9f), Periodic(u, v, 3, 4) * .3f);
            return c * (.93f + .07f * Hash(Mathf.Floor(u * 256), Mathf.Floor(v * 128)));
        });

        /// <summary>Dirty, stained cloth for the rags in the nasty tunnels.</summary>
        public static Texture2D Rag() => Make("Rag", 256, 256, true, (u, v) =>
        {
            Color c = Color.Lerp(new Color(.32f, .3f, .22f), new Color(.2f, .24f, .2f), Periodic(u, v, 2, 3));
            float stain = Mathf.Clamp01(Periodic(u, v, 4, 5) * 2 - 1.1f);
            c = Color.Lerp(c, new Color(.12f, .09f, .05f), stain * .8f);
            float weave = Band(u * 64, .5f) * .5f + Band(v * 64, .5f) * .5f;
            return c * (.85f + .15f * weave);
        });

        /// <summary>Bark-like streaks for roots (V runs along the root).</summary>
        public static Texture2D Root() => Make("Root", 128, 256, true, (u, v) =>
        {
            float streak = Mathf.Sin(u * Mathf.PI * 2 * 5 + Mathf.Sin(v * Mathf.PI * 2 * 3) * 1.5f) * .5f + .5f;
            Color c = Color.Lerp(new Color(.09f, .06f, .035f), new Color(.24f, .17f, .09f), streak);
            return c * (.85f + .15f * Hash(Mathf.Floor(u * 128), Mathf.Floor(v * 256)));
        });

        // ------------------------------------------------------------------ helpers

        // Shader-style smoothstep(edge0, edge1, x).
        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }

        static float Frac(float x) => x - Mathf.Floor(x);
        static float Band(float x, float width) => 1 - Smooth(width * .4f, width * .5f, Mathf.Abs(Frac(x) - .5f));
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

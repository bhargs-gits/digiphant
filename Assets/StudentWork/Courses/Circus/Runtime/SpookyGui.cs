using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The look of the course's on-screen text, after the user's "spooky notes" chat-widget reference:
    /// dark plum cards with a lilac shelf and a pale bookmark tab hanging underneath, a cobweb tucked
    /// into a corner, white die-cut stickers (skull, ghost, bat) stuck over an edge, ✦ sparkles, small
    /// letter-spaced capitals for labels and a rounded font.
    ///
    /// The font is Nunito (SIL Open Font License, see Resources/CircusFonts/Nunito-OFL.txt), loaded
    /// from Resources so nothing needs a scene reference. Without it, the default font is used in bold.
    /// Stickers and shapes are baked into small textures the first time they are drawn. IMGUI only.
    /// </summary>
    public static class SpookyGui
    {
        // ------------------------------------------------------------------ palette

        // Written as they should look on screen. Text uses them as they are; texture tints (panels,
        // lines, dots) are taken as linear in a linear-colour project, so the helpers below convert them.
        // Nearly solid: blending is done in linear colour, so a lighter card goes grey on the white End of the World.
        public static readonly Color Card = new Color(.13f, .08f, .22f, .97f);
        public static readonly Color Ink = new Color(.96f, .92f, 1f);
        public static readonly Color TitleInk = new Color(.98f, .86f, 1f);
        public static readonly Color Soft = new Color(.8f, .72f, .96f);
        public static readonly Color Lilac = new Color(.78f, .68f, 1f);
        public static readonly Color Violet = new Color(.58f, .42f, .98f);
        public static readonly Color Ribbon = new Color(.95f, .8f, 1f);
        public static readonly Color Outline = new Color(.15f, .09f, .24f);
        static readonly Color WebColor = new Color(.56f, .43f, .92f, .6f);
        static readonly Color PhotoBack = new Color(.5f, .34f, .9f);
        static readonly Color PhotoBat = new Color(.82f, .72f, 1f, .7f);
        static readonly Color Paper = new Color(.98f, .96f, 1f);
        static readonly Color Blush = new Color(1f, .62f, .74f);

        /// <summary>A screen colour as a texture tint.</summary>
        static Color Tint(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        public static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        // ------------------------------------------------------------------ fonts and text

        static Font semi, heavy, black;

        /// <summary>Body text.</summary>
        public static Font Semi => semi ? semi : semi = Resources.Load<Font>("CircusFonts/Nunito-SemiBold");
        /// <summary>Labels, movement lines and banner headings.</summary>
        public static Font Heavy => heavy ? heavy : heavy = Resources.Load<Font>("CircusFonts/Nunito-ExtraBold");
        /// <summary>The big stage title.</summary>
        public static Font Black => black ? black : black = Resources.Load<Font>("CircusFonts/Nunito-Black");

        public static GUIStyle Style(Font font, float size, TextAnchor anchor, bool wrap = true) => new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = Mathf.Max(6, Mathf.RoundToInt(size)),
            fontStyle = font ? FontStyle.Normal : FontStyle.Bold,
            alignment = anchor, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow,
            normal = { textColor = Color.white },
        };

        public static void Text(Rect r, string text, GUIStyle style, Color c)
        {
            GUI.color = c;
            GUI.Label(r, text, style);
        }

        static readonly GUIContent letter = new GUIContent();

        static float LetterWidth(char ch, GUIStyle style)
        {
            letter.text = ch.ToString();
            return style.CalcSize(letter).x - style.padding.horizontal;
        }

        /// <summary>Width of a letter-spaced line (IMGUI has no tracking, so letters are placed one by one).</summary>
        public static float TrackedWidth(string s, GUIStyle style, float spacing)
        {
            float w = 0;
            foreach (char ch in s) w += LetterWidth(ch, style) + spacing;
            return Mathf.Max(0, w - spacing);
        }

        /// <summary>Draws a letter-spaced line from x (use an upper-left, non-wrapping style). Returns where it ends.</summary>
        public static float Tracked(float x, float y, float height, string s, GUIStyle style, Color c, float spacing)
        {
            GUI.color = c;
            foreach (char ch in s)
            {
                float w = LetterWidth(ch, style);
                letter.text = ch.ToString();
                GUI.Label(new Rect(x - style.padding.left, y, w + style.padding.horizontal + 4, height), letter, style);
                x += w + spacing;
            }
            return x - spacing;
        }

        /// <summary>Shrinks a one-line letter-spaced style until the text fits the width.</summary>
        public static void Fit(GUIStyle style, ref float spacing, string s, float width)
        {
            float w = TrackedWidth(s, style, spacing);
            if (w <= width || w <= 0) return;
            float k = width / w;
            style.fontSize = Mathf.Max(6, Mathf.FloorToInt(style.fontSize * k));
            spacing *= k;
        }

        public static float LineHeight(GUIStyle style)
        {
            letter.text = "Ag";
            return style.CalcSize(letter).y;
        }

        // ------------------------------------------------------------------ cards

        public static void Panel(Rect r, Color c, float radius)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(r, WhiteTexture, ScaleMode.StretchToFill, true, 0, Tint(c), 0, radius);
        }

        public static void Border(Rect r, Color c, float width, float radius)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(r, WhiteTexture, ScaleMode.StretchToFill, true, 0, Tint(c), width, radius);
        }

        /// <summary>The lilac strip that peeks out under a card. Draw it before the card.</summary>
        public static void Shelf(Rect card, float unit, float alpha)
        {
            var r = Rect.MinMaxRect(card.x + unit * .9f, card.yMax - unit * .6f, card.xMax - unit * 1.4f, card.yMax + unit * .5f);
            GUI.color = Color.white;
            GUI.DrawTexture(r, Get(ref shelf, BakeShelf), ScaleMode.StretchToFill, true, 0, Fade(Color.white, .95f * alpha), 0, unit * .35f);
        }

        /// <summary>The notched bookmark tab hanging under a card, near its right end. Draw it before the card.</summary>
        public static void Bookmark(Rect card, float unit, float alpha)
        {
            var r = new Rect(card.xMax - unit * 6f, card.yMax - unit * .5f, unit * 1.6f, unit * 2.1f);
            GUI.color = Tint(Fade(Ribbon, alpha));
            GUI.DrawTexture(r, Get(ref bookmark, BakeBookmark));
        }

        /// <summary>
        /// A cobweb tucked into a corner. dirX and dirY point from the corner into the card
        /// (+1 right, +1 down in screen space).
        /// </summary>
        public static void Cobweb(Vector2 corner, float dirX, float dirY, float size, float width, float alpha)
        {
            Color c = Fade(WebColor, alpha);
            const int threads = 5;
            var dirs = new Vector2[threads];
            for (int i = 0; i < threads; i++)
            {
                float a = Mathf.Lerp(5, 85, i / (threads - 1f)) * Mathf.Deg2Rad;
                dirs[i] = new Vector2(Mathf.Cos(a) * dirX, Mathf.Sin(a) * dirY);
                Line(corner, corner + dirs[i] * size * (i % 2 == 0 ? 1f : .88f), width, c);
            }
            for (int ring = 1; ring <= 3; ring++)
            {
                float r = size * ring / 3.4f;
                for (int i = 0; i < threads - 1; i++)
                {
                    Vector2 a = corner + dirs[i] * r, b = corner + dirs[i + 1] * r;
                    // Each strand sags in toward the corner.
                    Vector2 mid = corner + (Vector2.Lerp(a, b, .5f) - corner) * .85f;
                    Line(a, mid, width * .8f, c);
                    Line(mid, b, width * .8f, c);
                }
            }
        }

        /// <summary>A four-pointed ✦ sparkle.</summary>
        public static void Sparkle(Vector2 centre, float size, Color c)
        {
            GUI.color = Tint(c);
            GUI.DrawTexture(new Rect(centre.x - size * .5f, centre.y - size * .5f, size, size), Get(ref sparkle, BakeSparkle));
        }

        public enum Sticker { Skull, Ghost, Bat }

        /// <summary>A white die-cut sticker with a dark outline, turned by angle degrees.</summary>
        public static void DrawSticker(Sticker which, Vector2 centre, float size, float angle, float alpha)
        {
            Texture2D tex = which == Sticker.Skull ? Get(ref skull, BakeSkull)
                          : which == Sticker.Ghost ? Get(ref ghost, BakeGhost)
                          : Get(ref bat, BakeBat);
            var matrix = GUI.matrix;
            if (angle != 0) GUIUtility.RotateAroundPivot(angle, centre);
            GUI.color = Fade(Color.white, alpha);
            GUI.DrawTexture(new Rect(centre.x - size * .5f, centre.y - size * .5f, size, size), tex);
            GUI.matrix = matrix;
        }

        /// <summary>A flat bat shape in one colour, for flying in the background.</summary>
        public static void BatShape(Vector2 centre, float size, float angle, Color c)
        {
            var matrix = GUI.matrix;
            if (angle != 0) GUIUtility.RotateAroundPivot(angle, centre);
            GUI.color = Tint(c);
            GUI.DrawTexture(new Rect(centre.x - size * .5f, centre.y - size * .5f, size, size), Get(ref batShape, BakeBatShape));
            GUI.matrix = matrix;
        }

        /// <summary>
        /// A tilted photo card with a ghost on it, and a violet card peeking out behind it (the
        /// reference's gift card). size is its width; it is a little taller than wide.
        /// </summary>
        public static void GhostPhoto(Vector2 centre, float size, float alpha, float t)
        {
            var matrix = GUI.matrix;
            float h = size * 1.12f;

            GUIUtility.RotateAroundPivot(9, centre);
            Panel(new Rect(centre.x - size * .62f, centre.y - h * .42f, size * .9f, h * .86f), Fade(PhotoBack, alpha), size * .05f);
            GUI.matrix = matrix;

            GUIUtility.RotateAroundPivot(-7 + 1.5f * Mathf.Sin(t * 1.3f), centre);
            var frame = new Rect(centre.x - size * .5f, centre.y - h * .5f, size, h);
            float line = size * .035f;
            Panel(new Rect(frame.x - line, frame.y - line, frame.width + line * 2, frame.height + line * 2), Fade(Outline, alpha), size * .08f);
            Panel(frame, Fade(Paper, alpha), size * .06f);
            float m = size * .08f;
            var inner = new Rect(frame.x + m, frame.y + m, frame.width - m * 2, frame.height - m * 2);
            GUI.color = Color.white;
            GUI.DrawTexture(inner, Get(ref photo, BakePhoto), ScaleMode.StretchToFill, true, 0, Fade(Color.white, alpha), 0, size * .03f);
            BatShape(new Vector2(inner.xMax - inner.width * .22f, inner.y + inner.height * .2f + size * .02f * Mathf.Sin(t * 3)),
                     inner.width * .34f, -12, Fade(PhotoBat, alpha));
            DrawSticker(Sticker.Ghost, new Vector2(inner.center.x - inner.width * .05f, inner.yMax - inner.width * .4f + size * .02f * Mathf.Sin(t * 2)),
                        inner.width * .92f, 0, alpha);
            GUI.matrix = matrix;
        }

        // ------------------------------------------------------------------ lines and dots

        public static void Line(Vector2 a, Vector2 b, float width, Color c) => LineRaw(a, b, width, Tint(c));

        public static void Dot(Vector2 centre, float r, Color c) => DotRaw(centre, r, Tint(c));

        /// <summary>A line with the colour used as the tint as it is (no colour-space conversion).</summary>
        public static void LineRaw(Vector2 a, Vector2 b, float width, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len > .5f)
            {
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
                GUI.color = c;
                float h = width * 16f / 13f;
                GUI.DrawTexture(new Rect(a.x, a.y - h * .5f, len, h), Get(ref stroke, BakeStroke));
                GUI.matrix = matrix;
            }
            DotRaw(a, width * .5f, c);   // round ends
            DotRaw(b, width * .5f, c);
        }

        /// <summary>A dot with the colour used as the tint as it is (no colour-space conversion).</summary>
        public static void DotRaw(Vector2 centre, float r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(centre.x - r, centre.y - r, r * 2, r * 2), Get(ref dot, BakeDot));
        }

        // ------------------------------------------------------------------ baked textures

        static Texture2D white, dot, stroke, sparkle, bookmark, shelf, photo, skull, ghost, bat, batShape;

        public static Texture2D WhiteTexture => Get(ref white, () => Bake(1, 1, false, (p, px) => Color.white));

        static Texture2D Get(ref Texture2D tex, System.Func<Texture2D> bake) => tex ? tex : tex = bake();

        /// <summary>shade gets p in [-1, 1] on both axes (y up) and the size of a pixel in those units.</summary>
        static Texture2D Bake(int w, int h, bool mips, System.Func<Vector2, float, Color> shade)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mips)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color[w * h];
            float px = 2f / Mathf.Max(1, Mathf.Min(w, h));
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = shade(new Vector2((x + .5f) / w * 2 - 1, (y + .5f) / h * 2 - 1), px);
            tex.SetPixels(pixels);
            tex.Apply(mips);
            return tex;
        }

        // Coverage of a signed distance (negative inside), antialiased over one pixel.
        static float Cover(float d, float px) => Mathf.Clamp01(.5f - d / px);

        static Texture2D BakeDot() => Bake(64, 64, false, (p, px) => new Color(1, 1, 1, Cover(p.magnitude - 1 + px, px)));

        // Solid in the middle, soft at the top and bottom edge, so rotated lines look smooth.
        static Texture2D BakeStroke() => Bake(1, 16, false, (p, px) =>
        {
            float y = (p.y + 1) * 8 - .5f;   // pixel row 0..15
            return new Color(1, 1, 1, Mathf.Clamp01(Mathf.Min(y, 15 - y) * .7f));
        });

        static Texture2D BakeSparkle() => Bake(64, 64, true, (p, px) =>
        {
            // An astroid: four long points with concave sides.
            float d = Mathf.Sqrt(Mathf.Abs(p.x)) + Mathf.Sqrt(Mathf.Abs(p.y)) - .97f;
            return new Color(1, 1, 1, Cover(d, px * 2.5f));
        });

        static Texture2D BakeBookmark() => Bake(32, 42, true, (p, px) =>
        {
            float notch = -1 + .5f * (1 - Mathf.Abs(p.x));   // a V cut into the bottom
            float d = Mathf.Max(Mathf.Abs(p.x) - 1 + px, notch - p.y);
            return new Color(1, 1, 1, Cover(d, px));
        });

        static Texture2D BakeShelf() => Bake(64, 1, false, (p, px) =>
            Color.Lerp(new Color(.4f, .26f, .8f), new Color(.8f, .64f, 1f), Mathf.SmoothStep(0, 1, p.x * .5f + .5f)));

        static Texture2D BakePhoto() => Bake(4, 64, false, (p, px) =>
            Color.Lerp(new Color(.42f, .27f, .82f), new Color(.72f, .58f, 1f), Mathf.SmoothStep(0, 1, p.y * .5f + .5f)));

        // A die-cut sticker: body (white) with an outline, dark details and pink cheeks on top.
        static Color StickerPixel(float body, float detail, float cheek, float px)
        {
            const float line = .08f;
            float outer = Cover(body - line * .5f, px), inner = Cover(body + line * .5f, px);
            Color c = Color.Lerp(Outline, Paper, inner);
            c = Color.Lerp(c, Blush, Cover(cheek, px) * inner * .85f);
            c = Color.Lerp(c, Outline, Cover(detail, px) * inner);
            c.a = outer;
            return c;
        }

        static float Circle(Vector2 p, float cx, float cy, float r) => new Vector2(p.x - cx, p.y - cy).magnitude - r;

        static float Ellipse(Vector2 p, float cx, float cy, float rx, float ry)
        {
            var q = new Vector2((p.x - cx) / rx, (p.y - cy) / ry);
            return (q.magnitude - 1) * Mathf.Min(rx, ry);
        }

        static float Box(Vector2 p, float cx, float cy, float hx, float hy, float round)
        {
            float dx = Mathf.Abs(p.x - cx) - hx + round, dy = Mathf.Abs(p.y - cy) - hy + round;
            return new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - round;
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
            return (pa - ba * h).magnitude - r;
        }

        static Vector2 Turn(Vector2 p, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(p.x * c - p.y * s, p.x * s + p.y * c);
        }

        static Texture2D BakeSkull() => Bake(128, 128, true, (p, px) =>
        {
            // A round sticker with a little skull drawn on it.
            float body = Circle(p, 0, 0, .86f);
            float skull = Mathf.Min(Circle(p, 0, .1f, .5f), Box(p, 0, -.3f, .27f, .2f, .08f));
            float detail = Mathf.Abs(skull) - .045f;
            detail = Mathf.Min(detail, Ellipse(p, -.19f, .06f, .13f, .15f));
            detail = Mathf.Min(detail, Ellipse(p, .19f, .06f, .13f, .15f));
            detail = Mathf.Min(detail, Segment(p, new Vector2(-.05f, -.09f), new Vector2(0, -.17f), .03f));
            detail = Mathf.Min(detail, Segment(p, new Vector2(.05f, -.09f), new Vector2(0, -.17f), .03f));
            for (int i = -1; i <= 1; i++)
                detail = Mathf.Min(detail, Segment(p, new Vector2(i * .1f, -.33f), new Vector2(i * .1f, -.46f), .025f));
            return StickerPixel(body, detail, 1, px);
        });

        static float GhostBody(Vector2 p)
        {
            float head = Circle(p, 0, .18f, .56f);
            // Three scallops along the hem.
            float hem = -.6f - .08f * Mathf.Cos(p.x / .373f * Mathf.PI * 2);
            float skirt = Mathf.Max(Mathf.Abs(p.x) - .56f, Mathf.Max(hem - p.y, p.y - .18f));
            return Mathf.Min(head, skirt);
        }

        static Texture2D BakeGhost() => Bake(128, 128, true, (p, px) =>
        {
            Vector2 q = Turn(p, 8) * 1.08f;
            float body = GhostBody(q) / 1.08f;
            float detail = Mathf.Min(Ellipse(q, -.19f, .16f, .075f, .1f), Ellipse(q, .19f, .16f, .075f, .1f));
            detail = Mathf.Min(detail, Ellipse(q, 0, .0f, .05f, .035f));
            float cheek = Mathf.Min(Ellipse(q, -.33f, .03f, .09f, .055f), Ellipse(q, .33f, .03f, .09f, .055f));
            return StickerPixel(body, detail / 1.08f, cheek / 1.08f, px);
        });

        static float BatBody(Vector2 p)
        {
            float d = Ellipse(p, 0, -.02f, .2f, .28f);
            d = Mathf.Min(d, Segment(p, new Vector2(-.1f, .18f), new Vector2(-.16f, .38f), .055f));
            d = Mathf.Min(d, Segment(p, new Vector2(.1f, .18f), new Vector2(.16f, .38f), .055f));
            for (int side = -1; side <= 1; side += 2)
            {
                float wing = Ellipse(p, side * .5f, .08f, .48f, .3f);
                float bites = Mathf.Min(Circle(p, side * .28f, -.24f, .15f), Mathf.Min(Circle(p, side * .56f, -.24f, .15f), Circle(p, side * .84f, -.16f, .13f)));
                d = Mathf.Min(d, Mathf.Max(wing, -bites));
            }
            return d;
        }

        static Texture2D BakeBat() => Bake(128, 128, true, (p, px) =>
        {
            Vector2 q = p * 1.12f;
            float detail = Mathf.Min(Circle(q, -.08f, .08f, .045f), Circle(q, .08f, .08f, .045f));
            return StickerPixel(BatBody(q) / 1.12f, detail / 1.12f, 1, px);
        });

        static Texture2D BakeBatShape() => Bake(96, 96, true, (p, px) =>
            new Color(1, 1, 1, Cover(BatBody(p * 1.05f) / 1.05f, px)));
    }
}

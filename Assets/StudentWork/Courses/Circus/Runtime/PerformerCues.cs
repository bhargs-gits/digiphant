using System.Collections.Generic;
using DigiPhant;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ABA.Circus
{
    /// <summary>
    /// On-screen instructions for the three performers, all the way through the circus course.
    ///
    /// Across the top of the stage view: where the elephant is and what the goal is there. Along
    /// the bottom: one card per performer: P1 steering, P2 walking, P3 speed (and the trunk, for the
    /// spider webs) (see <see cref="CircusRoles"/>). In the tunnels P2 drives forward alone, and P3's
    /// card becomes "Trunk": walking, steering and trunk. Each card shows the movement that person
    /// should make right now, with no subtitle: a head tilt to steer, and (with hand-up walking) a
    /// hand up to walk or go faster.
    ///
    /// A card lights up when the course is waiting on that person: P1 when the wind blows or the
    /// elephant slips on the tightrope or strays off the End of the World's path, P3 when a spider web
    /// blocks the nasty tunnel or connector.
    /// In the middle of the screen: each new stage's name and goal as the elephant gets there, a big
    /// "lift the trunk" prompt while a web holds the elephant, and "web torn" when it comes down.
    /// H hides and shows the instructions (for clean recordings).
    ///
    /// It attaches itself to the course when Play starts in a scene with a <see cref="CircusPath"/>,
    /// so the scene needs no rebuild. It only reads the course; it changes nothing. Play mode only.
    /// </summary>
    [DefaultExecutionOrder(1500)]
    public sealed class PerformerCues : MonoBehaviour
    {
        [Tooltip("Shown on the cards. P1 is the leftmost person in the unmirrored camera preview.")]
        public string[] names = { "P1", "P2", "P3" };
        public bool visible = true;

        // Card i is person i + 1, matching CircusRoles' defaults.
        static readonly string[] Roles = { "Steering", "Walking", "Speed" };
        const int Steer = 0, Walk = 1, Speed = 2;
        // Lavender, periwinkle and coral, from the spooky-notes reference's swatches.
        static readonly Color[] RoleColors = { new Color(.76f, .6f, 1f), new Color(.5f, .68f, 1f), new Color(1f, .6f, .5f) };

        /// <summary>The body movement a card asks for. Each one has a little animated figure.</summary>
        enum Move { Still, LeftHandUp, LeftHandDown, LeanLeft, LeanRight, Sway, Steps, RightHandUpDown, RightHandHighThenDrop, HandsApart }

        CircusPath path;
        CircusRoles roles;
        DigiPhantController controller;
        Tightrope rope;
        GardenReveal reveal;
        StrayDissolve stray;
        bool wasLost;
        readonly List<(Vector2 point, WebTear tear, GameObject web)> webs = new List<(Vector2, WebTear, GameObject)>();
        float nextWebScan;

        // What to show this frame.
        string title = "", goal = "";
        bool atWeb, straying;
        // The big message in the middle: a new stage's name, or a moment ("web torn").
        string bannerTitle = "", bannerText = "", lastTitle = "";
        float bannerStart = -10, bannerLength;
        // A new stage's name starts in the middle and then flies up into the top-left card, so it is
        // only ever in one place at a time.
        bool bannerIsStage;
        const float IntroFly = .8f;
        readonly Dictionary<string, int> websLeft = new Dictionary<string, int>();
        readonly Move[] move = new Move[3];
        readonly bool[] urgent = new bool[3];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void InstallInCircusScene()
        {
            if (!Application.isPlaying) return;
            foreach (var circusPath in FindObjectsByType<CircusPath>())
                if (circusPath && !circusPath.GetComponent<PerformerCues>())
                    circusPath.gameObject.AddComponent<PerformerCues>();
        }

        void Awake()
        {
            path = GetComponent<CircusPath>();
            roles = GetComponent<CircusRoles>();
            controller = FindAnyObjectByType<DigiPhantController>();
            rope = GetComponentInChildren<Tightrope>() ? GetComponentInChildren<Tightrope>() : FindAnyObjectByType<Tightrope>();
            reveal = GetComponent<GardenReveal>() ? GetComponent<GardenReveal>() : FindAnyObjectByType<GardenReveal>();
            stray = GetComponent<StrayDissolve>();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.hKey.wasPressedThisFrame) visible = !visible;
            if (!path || !path.travelRoot) return;

            Vector3 local = path.transform.InverseTransformPoint(path.travelRoot.position);
            Vector2 p = new Vector2(local.x, local.z);
            string region = path.CurrentName;
            if (string.IsNullOrEmpty(region))
            {
                int index = path.Locate(p);
                region = index >= 0 ? path.regions[index].name : "";
            }
            Decide(region, p);
            if (title != lastTitle)
            {
                lastTitle = title;
                if (!string.IsNullOrEmpty(title)) { Banner(title, goal, 4); bannerIsStage = true; }
            }
        }

        void Banner(string heading, string text, float seconds)
        {
            bannerTitle = heading; bannerText = text;
            bannerStart = Time.unscaledTime; bannerLength = seconds;
            bannerIsStage = false;
        }

        // ------------------------------------------------------------------ what each person does where

        void Say(string heading, string subheading, Move steer, Move speed, Move walk)
        {
            title = heading; goal = subheading;
            move[Steer] = steer; move[Speed] = speed; move[Walk] = walk;
        }

        void Decide(string region, Vector2 p)
        {
            urgent[0] = urgent[1] = urgent[2] = false;
            atWeb = straying = false;
            if (!stray) stray = GetComponent<StrayDissolve>();
            bool lost = stray && stray.Lost;
            if (lost && !wasLost) Banner("Crumbled away", "Back to the path. Stay between the pencil lines!", 3.5f);
            wasLost = lost;
            bool onRope = rope && rope.OnRope || region == "Tightrope";

            if (rope && rope.Falling)
            {
                Say("The wind won", "Back to the start. Try again!",
                    Move.Still,
                    Move.Still,
                    Move.Still);
                return;
            }

            if (onRope)
            {
                Say("The tightrope", "Stay in the middle of the rope. Watch out for the wind!",
                    Move.Sway,
                    Move.LeftHandUp,
                    Move.Steps);
                if (rope && rope.WindState != Tightrope.Wind.Calm)
                {
                    // The wind blows toward +x (the elephant's right) when WindDirection is +1: lean into it.
                    bool fromLeft = rope.WindDirection > 0;
                    move[Steer] = fromLeft ? Move.LeanLeft : Move.LeanRight;
                    move[Speed] = Move.LeftHandDown;
                    move[Walk] = Move.Still;
                    urgent[Steer] = true;
                }
                else if (rope && Mathf.Abs(rope.Drift) > rope.wobbleStart)
                {
                    bool slippingRight = rope.Drift > 0;
                    move[Steer] = slippingRight ? Move.LeanLeft : Move.LeanRight;
                    move[Speed] = Move.LeftHandDown;
                    urgent[Steer] = true;
                }
                return;
            }

            switch (region)
            {
                case "Start platform":
                case "Rope approach":
                    Say("The big top", "Walk along the tightrope to the platform at the far end.",
                        Move.Sway,
                        Move.LeftHandUp,
                        Move.Steps);
                    return;

                case "Far landing":
                case "Far platform":
                    Say("Choose a tunnel", "Things aren't what they seem.",
                        Move.Sway,
                        Move.LeftHandUp,
                        Move.Steps);
                    return;

                case "Pretty tunnel":
                    Say("The pretty tunnel", "Walk toward the white light.",
                        Move.Sway,
                        TunnelSpeedMove,
                        Move.Steps);
                    return;

                case "Nasty tunnel":
                case "Nasty connector":
                {
                    int left = WebsLeft(region, p, out bool blocked);
                    if (websLeft.TryGetValue(region, out int before) && left < before)
                        Banner("Web torn!", left == 0 ? "That was the last one. Walk on through!" : "Walk on to the next web.", 2.5f);
                    websLeft[region] = left;
                    atWeb = blocked;
                    string where = region == "Nasty tunnel" ? "The nasty tunnel" : "The nasty connector";
                    string count = left == 0 ? "All the webs are down. Walk on through!"
                                 : left == 1 ? "1 spider web left. The trunk tears it down."
                                 : $"{left} spider webs block the way. The trunk tears them down.";
                    if (blocked)
                    {
                        Say(where, count,
                            Move.Still,
                            Move.RightHandHighThenDrop,
                            Move.Still);
                        urgent[Speed] = true;
                    }
                    else
                        Say(where, count,
                            Move.Sway,
                            TunnelSpeedMove,
                            Move.Steps);
                    return;
                }

                case "End of the World":
                    Say("The end of the world", "Everything is dissolving. Follow the path to the round door.",
                        Move.Sway,
                        Move.LeftHandUp,
                        Move.Steps);
                    if (lost)
                    {
                        move[Steer] = Move.Still;
                        move[Speed] = Move.Still;
                        move[Walk] = Move.Still;
                    }
                    else if (stray && (stray.OffPath || stray.Danger > 0))
                    {
                        straying = stray.Danger > .1f;
                        move[Steer] = Move.Sway;
                        move[Speed] = Move.LeftHandDown;
                        move[Walk] = Move.Steps;
                        urgent[Steer] = true;
                    }
                    return;

                case "Garden":
                    if (reveal && reveal.Progress > .05f)
                        Say("Look down", "The whole garden is an elephant's face. You made it!",
                            Move.Still,
                            Move.RightHandUpDown,
                            Move.Still);
                    else
                        Say("The night garden", "Follow the lit path into the circle. Stop between the two ponds.",
                            Move.Sway,
                            Move.LeftHandUp,
                            Move.Steps);
                    return;

                default:
                    Say("", "",
                        Move.Sway,
                        Move.LeftHandUp,
                        Move.Steps);
                    return;
            }
        }

        // Looked up when needed: both components attach themselves at Play, in no set order.
        bool HandUpWalking => (roles || (roles = GetComponent<CircusRoles>())) && roles.handUpWalking;
        bool TrunkCard => (roles || (roles = GetComponent<CircusRoles>())) && roles.WalkerDriving;
        // In the tunnels P3 only has the trunk (the walker drives forward), so they wait for a web.
        Move TunnelSpeedMove => TrunkCard ? Move.Still : Move.LeftHandUp;
        string RoleTitle(int i) => i == Speed && TrunkCard ? "Trunk" : Roles[i];

        string Name(int i) => i < names.Length && !string.IsNullOrEmpty(names[i]) ? names[i] : "P" + (i + 1);

        bool Seated => controller && controller.upperBodyOnly;

        /// <summary>The movement in words, for the movement mode chosen in the DigiPhant panel.</summary>
        string MoveLabel(Move m)
        {
            switch (m)
            {
                case Move.LeftHandUp: return HandUpWalking ? "A hand up to go faster" : "Left hand up";
                case Move.LeftHandDown: return HandUpWalking ? "Hands down" : "Left hand down";
                case Move.LeanLeft: return "Tilt your head left";
                case Move.LeanRight: return "Tilt your head right";
                case Move.Sway: return "Tilt your head left or right";
                case Move.Steps: return HandUpWalking ? "A hand up to walk" : "Raise your hands in turn";
                case Move.RightHandUpDown: return "Right hand up";
                case Move.RightHandHighThenDrop: return "Right hand up high, then down";
                case Move.HandsApart: return "Spread your hands apart";
                default: return "Hold still";
            }
        }

        // ------------------------------------------------------------------ spider webs

        /// <summary>
        /// Webs still standing in a nasty route (CircusWebBarriers), and whether one is right in front
        /// of the elephant, where it stops and waits for the trunk.
        /// </summary>
        int WebsLeft(string regionName, Vector2 p, out bool blocked)
        {
            blocked = false;
            CircusPath.Region route = null;
            foreach (var r in path.regions) if (r.name == regionName) { route = r; break; }
            if (route == null || route.kind != CircusPath.Kind.Route) return 0;

            if (Time.time >= nextWebScan) ScanWebs();
            path.Project(route, p, out float s, out _, out _);
            int left = 0;
            foreach (float gate in CircusWebBarriers.GateDistances(route))
            {
                path.Sample(route, gate, out Vector2 gatePoint, out _);
                if (!WebStanding(gatePoint)) continue;
                left++;
                if (Mathf.Abs(gate - s) < CircusWebBarriers.ListenDistance) blocked = true;
            }
            return left;
        }

        bool WebStanding(Vector2 gatePoint)
        {
            foreach (var (point, tear, web) in webs)
            {
                if ((point - gatePoint).sqrMagnitude > 3.5f * 3.5f) continue;
                if (!web) continue;
                return tear ? !tear.Torn : web.activeInHierarchy;
            }
            return false;
        }

        // Barrier webs are made at runtime (and remade if the course is rebuilt), so look for them now and then.
        void ScanWebs()
        {
            nextWebScan = Time.time + 1;
            webs.Clear();
            // They're hidden (DontSave), so the ordinary scene search doesn't see them.
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (!t || !t.gameObject.scene.IsValid() || !t.name.StartsWith("Spider Web")) continue;
                if (t.parent && t.parent.name.StartsWith("Spider Web")) continue;
                var renderer = t.GetComponentInChildren<Renderer>(true);
                Vector3 c = path.transform.InverseTransformPoint(renderer ? renderer.bounds.center : t.position);
                webs.Add((new Vector2(c.x, c.z), t.GetComponent<WebTear>(), t.gameObject));
            }
        }

        // ------------------------------------------------------------------ drawing
        // The look follows the user's "spooky notes" reference (see SpookyGui): dark plum cards with a
        // lilac shelf and a bookmark tab underneath, letter-spaced labels, a cobweb in a corner and a
        // white sticker stuck over the edge.

        static readonly Color Ink = SpookyGui.Ink;
        static readonly SpookyGui.Sticker[] Stickers = { SpookyGui.Sticker.Skull, SpookyGui.Sticker.Ghost, SpookyGui.Sticker.Bat };

        void OnGUI()
        {
            if (!visible || !Application.isPlaying || !path) return;
            MakeTextures();
            GUI.depth = 5;   // behind the tightrope's fall fade

            // The stage view: the DigiPhant panel takes the left of the screen.
            // Work it out from the camera's normalised rect and the GUI's own screen size: pixelRect can be
            // measured against a different target than OnGUI draws to, which pushed the cards off screen.
            var cam = Camera.main;
            Rect norm = cam ? cam.rect : new Rect(0, 0, 1, 1);
            float sw = Screen.width, sh = Screen.height;
            Rect view = Rect.MinMaxRect(Mathf.Clamp01(norm.xMin) * sw, (1 - Mathf.Clamp01(norm.yMax)) * sh,
                                        Mathf.Clamp01(norm.xMax) * sw, (1 - Mathf.Clamp01(norm.yMin)) * sh);
            if (view.width < 50 || view.height < 50) view = new Rect(0, 0, sw, sh);
            float unit = Mathf.Max(8, view.height / 100);
            float pad = unit * 1.4f;
            float radius = unit * .7f;
            float t = Time.unscaledTime;
            float pulse = .5f + .5f * Mathf.Sin(t * 6);

            // A new stage's intro in the middle; the corner card only takes over as it flies there.
            float age = Time.unscaledTime - bannerStart;
            bool intro = bannerIsStage && age < bannerLength && !atWeb && !straying && !string.IsNullOrEmpty(title);
            float fly = intro ? Mathf.Clamp01((age - (bannerLength - IntroFly)) / IntroFly) : 1;
            float handover = Mathf.Clamp01((fly - .6f) / .4f);   // the last part of the flight crossfades in place

            // Where we are, and the goal there.
            Rect corner = default;
            if (!string.IsNullOrEmpty(title)) corner = TitleCard(view, unit, pad, t, intro ? handover : 1);

            // One card per performer along the bottom, like the reference's chat messages: name and role
            // in small letter-spaced capitals above, then inside the little figure doing the movement and
            // the movement in bold.
            float gap = unit * 2.4f;   // room for the stickers that stick out on the right
            float cardPad = unit * .9f;
            float cardW = (view.width - pad * 2 - gap * 2) / 3;
            float figure = unit * 6.5f;
            float figureX = unit * 1.3f;
            float textX = figureX + figure + cardPad * .7f;
            float textW = Mathf.Max(unit * 4, cardW - textX - unit * 3.6f);
            var moveStyle = SpookyGui.Style(SpookyGui.Heavy, unit * 1.85f, TextAnchor.UpperLeft);

            var moveH = new float[3];
            float cardH = figure;
            for (int i = 0; i < 3; i++)
            {
                moveH[i] = moveStyle.CalcHeight(new GUIContent(MoveLabel(move[i])), textW);
                cardH = Mathf.Max(cardH, moveH[i]);
            }
            cardH += cardPad * 2;
            float labelH = unit * 2.4f;
            float top = view.yMax - pad - unit * 1.7f - cardH;   // the shelf and the tab hang below the cards

            for (int i = 0; i < 3; i++)
            {
                var card = new Rect(view.x + pad + i * (cardW + gap), top, cardW, cardH);
                Color role = RoleColors[i];
                SpookyGui.Shelf(card, unit, 1);
                SpookyGui.Bookmark(card, unit, 1);
                SpookyGui.Panel(card, urgent[i] ? Color.Lerp(SpookyGui.Card, new Color(role.r * .4f, role.g * .3f, role.b * .5f, .94f), .55f) : SpookyGui.Card, radius);
                if (urgent[i]) SpookyGui.Border(card, new Color(role.r, role.g, role.b, .45f + .55f * pulse), unit * .3f, radius);
                SpookyGui.Cobweb(new Vector2(card.xMax - unit * .2f, card.y + unit * .2f), -1, 1, unit * 4.5f, unit * .09f, 1);

                Label(new Rect(card.x, card.y - labelH, card.width, labelH), unit, Name(i), RoleTitle(i), role);

                var figureBox = new Rect(card.x + figureX, card.y + (card.height - figure) * .5f, figure, figure);
                DrawFigure(figureBox, move[i], role, Seated, t);

                // The movement, centred beside the figure.
                float y = card.y + (card.height - moveH[i]) * .5f;
                SpookyGui.Sparkle(new Vector2(card.x, y + Mathf.Min(moveH[i], unit * 2.4f) * .5f), unit * 1.5f, SpookyGui.Lilac);
                SpookyGui.Text(new Rect(card.x + textX, y, textW, moveH[i]), MoveLabel(move[i]), moveStyle, SpookyGui.Ink);

                // The sticker jiggles when the course is waiting on this person.
                float wiggle = urgent[i] ? 12 * Mathf.Sin(t * 9) : 2.5f * Mathf.Sin(t * 1.4f + i * 2);
                SpookyGui.DrawSticker(Stickers[i], new Vector2(card.xMax - unit * 1.2f, card.y + Mathf.Min(card.height * .4f, unit * 4.2f)),
                                      unit * 4.6f, (i - 1) * 9 + wiggle, 1);
            }

            // In the middle: hold-up at a web (stays while it lasts), otherwise a new stage or moment.
            if (atWeb)
                Centre(view, unit, "Lift the trunk!", $"A spider web blocks the way. {Name(Speed)}: raise your right hand high, then drop it back down.", 1, pulse, RoleColors[Speed]);
            else if (straying)
                Centre(view, unit, "Back to the path!", $"The elephant is crumbling away. {Name(Steer)}: steer back between the pencil lines.", 1, pulse, RoleColors[Steer]);
            else if (intro)
                Centre(view, unit, bannerTitle, bannerText, Mathf.Min(Mathf.Clamp01(age / .25f), 1 - handover), 0, Ink,
                       corner, Mathf.SmoothStep(0, 1, Mathf.Clamp01(fly / .7f)));
            else if (!bannerIsStage && age < bannerLength && !string.IsNullOrEmpty(bannerTitle))
                Centre(view, unit, bannerTitle, bannerText, Mathf.Min(Mathf.Clamp01(age / .25f), Mathf.Clamp01((bannerLength - age) / .6f)), 0, Ink);

            var hint = SpookyGui.Style(SpookyGui.Semi, unit * 1.3f, TextAnchor.MiddleLeft, false);
            string keys = Application.isEditor
                ? "Keyboard: W/S walk · A/D turn · Shift run · Space trunk · R restart · H hide instructions"
                : "H hide instructions";
            // On a small dark pill, so it reads on the white End of the World too.
            float keysW = hint.CalcSize(new GUIContent(keys)).x;
            var keysBox = new Rect(view.xMax - pad - keysW - unit * 1.6f, top - labelH - unit * 2.6f, keysW + unit * 1.6f, unit * 2.2f);
            SpookyGui.Panel(keysBox, SpookyGui.Fade(SpookyGui.Card, .9f), unit * 1.1f);
            SpookyGui.Text(new Rect(keysBox.x + unit * .8f, keysBox.y, keysW, keysBox.height), keys, hint, SpookyGui.Lilac);
            GUI.color = Color.white;
        }

        /// <summary>"•• P1 • STEERING" in small letter-spaced capitals, above a card.</summary>
        static void Label(Rect r, float unit, string name, string role, Color roleColor)
        {
            var style = SpookyGui.Style(SpookyGui.Heavy, unit * 1.3f, TextAnchor.UpperLeft, false);
            float track = unit * .2f;
            string who = name.ToUpperInvariant(), what = role.ToUpperInvariant();
            float room = r.width - unit * 3.6f;
            float whoW = SpookyGui.TrackedWidth(who, style, track), whatW = SpookyGui.TrackedWidth(what, style, track);
            if (whoW + whatW > room && whoW + whatW > 0)
            {
                float k = room / (whoW + whatW);
                style.fontSize = Mathf.Max(6, Mathf.FloorToInt(style.fontSize * k));
                track *= k;
            }
            float line = SpookyGui.LineHeight(style);
            float y = r.y + (r.height - line) * .5f - unit * .15f;
            float mid = y + line * .52f;
            SpookyGui.Dot(new Vector2(r.x + unit * .35f, mid), unit * .2f, SpookyGui.Violet);
            SpookyGui.Dot(new Vector2(r.x + unit * .95f, mid), unit * .2f, SpookyGui.Violet);
            float x = SpookyGui.Tracked(r.x + unit * 2f, y, line, who, style, SpookyGui.Lilac, track);
            SpookyGui.Dot(new Vector2(x + unit * .8f, mid), unit * .16f, SpookyGui.Violet);
            SpookyGui.Tracked(x + unit * 1.6f, y, line, what, style, roleColor, track);
        }

        /// <summary>
        /// The stage's name in big letter-spaced capitals with a bobbing ghost, and the goal underneath.
        /// Returns where the card goes (also when alpha is 0 and nothing is drawn).
        /// </summary>
        Rect TitleCard(Rect view, float unit, float pad, float t, float alpha)
        {
            float icon = unit * 4.6f;
            float inset = unit * 1.6f;
            float w = Mathf.Min(view.width - pad * 2, unit * 58);
            float textX = inset + icon + unit * 1.4f;
            float textW = w - textX - unit * 4.5f;   // clear of the cobweb
            string heading = title.ToUpperInvariant();
            var titleStyle = SpookyGui.Style(SpookyGui.Black, unit * 3f, TextAnchor.UpperLeft, false);
            float track = unit * .16f;
            SpookyGui.Fit(titleStyle, ref track, heading, textW - unit * 2.5f);
            float th = SpookyGui.LineHeight(titleStyle);
            var goalStyle = SpookyGui.Style(SpookyGui.Semi, unit * 1.75f, TextAnchor.UpperLeft);
            float gh = goalStyle.CalcHeight(new GUIContent(goal), textW);
            float h = Mathf.Max(inset * 2 + th + gh, icon + inset * 2);
            var box = new Rect(view.x + pad, view.y + pad, w, h);
            if (alpha <= 0) return box;

            SpookyGui.Shelf(box, unit, alpha);
            SpookyGui.Bookmark(box, unit, alpha);
            SpookyGui.Panel(box, SpookyGui.Fade(SpookyGui.Card, alpha), unit * .8f);
            SpookyGui.Cobweb(new Vector2(box.xMax - unit * .2f, box.y + unit * .2f), -1, 1, unit * 6f, unit * .1f, alpha);

            // The ghost, bobbing, with two little dots under it.
            var ghostAt = new Vector2(box.x + inset + icon * .5f, box.y + inset + icon * .45f + unit * .25f * Mathf.Sin(t * 2));
            SpookyGui.DrawSticker(SpookyGui.Sticker.Ghost, ghostAt, icon, 4 * Mathf.Sin(t * 1.3f), alpha);
            float dotsY = Mathf.Min(box.y + inset + icon + unit * .3f, box.yMax - unit * .8f);
            SpookyGui.Dot(new Vector2(ghostAt.x - unit * .4f, dotsY), unit * .17f, SpookyGui.Fade(SpookyGui.Violet, alpha));
            SpookyGui.Dot(new Vector2(ghostAt.x + unit * .4f, dotsY), unit * .17f, SpookyGui.Fade(SpookyGui.Violet, alpha));

            float y = box.y + inset - unit * .3f;
            float end = SpookyGui.Tracked(box.x + textX, y, th, heading, titleStyle, SpookyGui.Fade(SpookyGui.TitleInk, alpha), track);
            SpookyGui.Sparkle(new Vector2(end + unit * 1.4f, y + th * .5f), unit * 1.3f, SpookyGui.Fade(SpookyGui.Lilac, alpha));
            SpookyGui.Text(new Rect(box.x + textX, y + th, textW, gh + unit), goal, goalStyle, SpookyGui.Fade(SpookyGui.Soft, alpha));

            // A bat flitting about beside the card.
            if (view.xMax - box.xMax > unit * 7)
                SpookyGui.BatShape(new Vector2(box.xMax + unit * 3.5f + unit * Mathf.Sin(t * .7f), box.y + unit * 2.5f + unit * .6f * Mathf.Sin(t * 2.3f)),
                                   unit * 3f, 8 * Mathf.Sin(t * 4.6f), SpookyGui.Fade(SpookyGui.Violet, .75f * alpha));
            GUI.color = Color.white;
            return box;
        }

        /// <summary>
        /// A big message across the middle of the stage view, like the reference's gift card: a tilted
        /// ghost photo on the left, the heading in letter-spaced capitals, a violet rule, then the text.
        /// With fly above 0 it shrinks and slides toward flyTo (0 in the middle, 1 there).
        /// </summary>
        void Centre(Rect view, float unit, string heading, string text, float alpha, float pulse, Color accent,
                    Rect flyTo = default, float fly = 0)
        {
            if (alpha <= 0) return;
            float t = Time.unscaledTime;
            float w = Mathf.Min(view.width * .8f, unit * 76);
            float photo = unit * 9.5f;
            float column = unit * 11.5f;              // the text starts right of the photo
            float colW = w - column - unit * 5f;      // and stays clear of the cobweb
            string hd = heading.ToUpperInvariant();
            var headStyle = SpookyGui.Style(SpookyGui.Heavy, unit * 3.4f, TextAnchor.UpperLeft, false);
            float track = unit * .3f;
            SpookyGui.Fit(headStyle, ref track, hd, colW);
            float hh = SpookyGui.LineHeight(headStyle);
            var textStyle = SpookyGui.Style(SpookyGui.Semi, unit * 2f, TextAnchor.UpperLeft);
            float th = textStyle.CalcHeight(new GUIContent(text), colW);
            float ruleGap = unit * .9f;
            float h = Mathf.Max(unit * 2.2f + hh + ruleGap * 2 + th + unit * 2.4f, photo * 1.1f);
            // Nudged right so the photo sticking out on the left keeps the whole thing centred.
            var box = new Rect(view.center.x - w * .5f + unit * 2, view.y + view.height * .3f - h * .5f, w, h);
            var saved = GUI.matrix;
            if (fly > 0 && flyTo.width > 0)
            {
                Vector2 at = Vector2.Lerp(box.position, flyTo.position, fly);
                float scale = Mathf.Lerp(1, flyTo.width / box.width, fly);
                GUI.matrix = saved * Matrix4x4.Translate(at) * Matrix4x4.Scale(new Vector3(scale, scale, 1)) * Matrix4x4.Translate(-box.position);
            }

            SpookyGui.Shelf(box, unit, alpha);
            SpookyGui.Bookmark(box, unit, alpha);
            SpookyGui.Panel(box, SpookyGui.Fade(SpookyGui.Card, alpha), unit * .9f);
            if (pulse > 0)
                SpookyGui.Border(box, new Color(accent.r, accent.g, accent.b, (.45f + .55f * pulse) * alpha), unit * .3f, unit * .9f);
            SpookyGui.Cobweb(new Vector2(box.xMax - unit * .2f, box.y + unit * .2f), -1, 1, unit * 8f, unit * .12f, alpha);

            SpookyGui.GhostPhoto(new Vector2(box.x + unit * 2.5f, box.center.y), photo, alpha, t);

            float x = box.x + column, y = box.y + unit * 2.2f;
            float ruleY = y + hh + ruleGap;
            for (int i = -1; i <= 1; i++)
                SpookyGui.Dot(new Vector2(x - unit * 1.6f, ruleY + i * unit * 1.3f), unit * .18f, SpookyGui.Fade(SpookyGui.Violet, alpha));
            SpookyGui.Tracked(x, y, hh, hd, headStyle, SpookyGui.Fade(SpookyGui.Ink, alpha), track);
            float ruleW = Mathf.Min(colW, Mathf.Max(SpookyGui.TrackedWidth(hd, headStyle, track), colW * .55f));
            SpookyGui.Panel(new Rect(x, ruleY - unit * .12f, ruleW, unit * .24f), SpookyGui.Fade(SpookyGui.Violet, alpha), unit * .12f);
            SpookyGui.Text(new Rect(x, ruleY + ruleGap, colW, th + unit), text, textStyle, SpookyGui.Fade(SpookyGui.Soft, alpha));

            float wiggle = pulse > 0 ? 10 * Mathf.Sin(t * 9) : 3 * Mathf.Sin(t * 1.7f);
            SpookyGui.DrawSticker(SpookyGui.Sticker.Bat, new Vector2(box.xMax - unit * 2.4f, box.yMax - unit * .6f), unit * 5f, -10 + wiggle, alpha);
            GUI.color = Color.white;
            GUI.matrix = saved;
        }

        // ------------------------------------------------------------------ the little figure

        /// <summary>
        /// A little rag doll doing the movement, drawn like a mirror: the person's left hand is on the
        /// left of the card. The parts that move glow in the performer's colour.
        /// </summary>
        void DrawFigure(Rect box, Move m, Color accent, bool seated, float t)
        {
            // Pose. Arms are keyframes of (elbow, hand) relative to the shoulder, x pointing outward.
            float lean = 0;
            float headTilt = 0;                // steering is a head tilt: only the head turns
            float armL = 0, armR = 0;          // 0 down, 1 up
            float spread = -1;                 // >= 0: both arms from together (0) to apart (1)
            bool hiBody = false, hiHead = false, hiL = false, hiR = false;
            switch (m)
            {
                case Move.LeftHandUp: armL = RaiseAndHold(t, 2.6f); hiL = true; break;
                case Move.LeftHandDown: armL = .5f - .5f * RaiseAndHold(t, 2.6f); hiL = true; break;
                case Move.LeanLeft: headTilt = -22 * RaiseAndHold(t, 2.6f); hiHead = true; break;
                case Move.LeanRight: headTilt = 22 * RaiseAndHold(t, 2.6f); hiHead = true; break;
                case Move.Sway: headTilt = 20 * Mathf.Sin(t * Mathf.PI * 2 / 2.4f); hiHead = true; break;
                case Move.Steps:
                {
                    if (HandUpWalking)
                    {
                        // Walking is a hand up (either hand): raise one and hold it.
                        armR = RaiseAndHold(t, 2.6f); hiR = true;
                        break;
                    }
                    float s = Mathf.Sin(t * Mathf.PI * 2 / 1.2f);
                    // Legs are moved with the arms: hands up in turn, never stomping.
                    armL = .5f + .5f * s; armR = .5f - .5f * s; hiL = hiR = true;
                    break;
                }
                case Move.RightHandUpDown: armR = .5f - .5f * Mathf.Cos(t * Mathf.PI * 2 / 2f); hiR = true; break;
                case Move.RightHandHighThenDrop:
                {
                    float c = t % 1.8f / 1.8f;   // quick up, short hold, drop, rest
                    armR = c < .25f ? Mathf.SmoothStep(0, 1, c / .25f) : c < .5f ? 1 : c < .6f ? Mathf.SmoothStep(1, 0, (c - .5f) / .1f) : 0;
                    hiR = true;
                    break;
                }
                case Move.HandsApart: spread = .5f - .5f * Mathf.Cos(t * Mathf.PI * 2 / 1.6f); hiL = hiR = true; break;
            }

            float s_ = box.height * .86f;
            Vector2 origin = new Vector2(box.center.x, box.yMax - box.height * .04f);
            Vector2 P(Vector2 v) => new Vector2(origin.x + v.x * s_, origin.y - v.y * s_);
            float a = -lean * Mathf.Deg2Rad;
            Vector2 R(Vector2 v) => new Vector2(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a));
            // The head tilts on the neck, on top of any body lean.
            float ha = a - headTilt * Mathf.Deg2Rad;
            Vector2 RH(Vector2 v) => new Vector2(v.x * Mathf.Cos(ha) - v.y * Mathf.Sin(ha), v.x * Mathf.Sin(ha) + v.y * Mathf.Cos(ha));

            float limb = .07f * s_;
            Color glow = new Color(accent.r, accent.g, accent.b, .55f);
            float halo = limb * 2.3f;
            Vector2 hip = new Vector2(0, seated ? .3f : .45f);

            // Where everything goes this frame.
            var legs = new (Vector2 hip, Vector2 knee, Vector2 foot)[2];
            var arms = new (Vector2 shoulder, Vector2 elbow, Vector2 hand)[2];
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                Vector2 h = hip + new Vector2(side * .06f, 0);
                if (seated) legs[i] = (h, new Vector2(side * .12f, .25f), new Vector2(side * .12f, .03f));
                else
                {
                    Vector2 foot = new Vector2(side * .09f, 0);
                    legs[i] = (h, Knee(h, foot, LegBone, side), foot);
                }

                Vector2 elbow, hand;
                if (spread >= 0)
                {
                    elbow = Vector2.Lerp(new Vector2(.12f, -.1f), new Vector2(.16f, .02f), spread);
                    hand = Vector2.Lerp(new Vector2(-.05f, -.05f), new Vector2(.32f, .06f), spread);
                }
                else
                {
                    float up = side < 0 ? armL : armR;
                    // Down, out to the side, straight up: swing through the side, not through the body.
                    elbow = Arc(up, .16f, 8);
                    hand = Arc(up, .32f, 0);
                }
                elbow.x *= side; hand.x *= side;
                Vector2 shoulder = hip + R(new Vector2(side * .1f, .29f));
                arms[i] = (shoulder, shoulder + R(elbow), shoulder + R(hand));
            }
            Vector2 head = hip + R(new Vector2(0, .35f)) + RH(new Vector2(0, .09f));
            float headR = .095f * s_;
            float hem = seated ? -.05f : -.17f;

            // A soft glow in the performer's colour behind the parts that move.
            for (int i = 0; i < 2; i++)
            {
                if (i == 0 ? hiL : hiR) { Line(P(arms[i].shoulder), P(arms[i].elbow), halo, glow); Line(P(arms[i].elbow), P(arms[i].hand), halo, glow); }
            }
            if (hiBody)
            {
                Dress(P, hip, hem, lean, s_, .035f, glow);
                Dot(P(head), headR * 1.6f, glow);
            }
            else if (hiHead) Dot(P(head), headR * 1.6f, glow);

            // Legs (and a stool when seated): cream stockings and red shoes.
            if (seated) Line(P(new Vector2(-.2f, .27f)), P(new Vector2(.2f, .27f)), limb * .5f, new Color(Ink.r, Ink.g, Ink.b, .3f));
            foreach (var leg in legs)
            {
                Line(P(leg.hip), P(leg.knee), limb, DollStocking);
                Line(P(leg.knee), P(leg.foot), limb, DollStocking);
                Dot(P(leg.foot), limb * .75f, DollShoe);
            }

            // Pinafore with two buttons, tilted with the body.
            Dress(P, hip, hem, lean, s_, 0, DollDress);
            Dot(P(hip + R(new Vector2(0, .2f))), .018f * s_, DollButton);
            Dot(P(hip + R(new Vector2(0, .1f))), .018f * s_, DollButton);

            // Yarn pigtails, face, fringe, eyes and cheeks.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 root = head + RH(new Vector2(side * .08f, .02f));
                Vector2 tip = head + RH(new Vector2(side * .17f, -.07f));
                Line(P(root), P(tip), limb * 1.15f, DollHair);
                Dot(P(tip), limb * .55f, DollHair);
            }
            Dot(P(head + RH(new Vector2(0, .012f))), headR * 1.08f, DollHair);
            Dot(P(head - RH(new Vector2(0, .012f))), headR, DollSkin);
            for (int side = -1; side <= 1; side += 2)
            {
                Dot(P(head + RH(new Vector2(side * .035f, -.005f))), .014f * s_, DollEye);
                Dot(P(head + RH(new Vector2(side * .055f, -.04f))), .015f * s_, DollCheek);
            }

            // Arms on top: short sleeves, then bare arms and hands.
            foreach (var arm in arms)
            {
                Line(P(arm.shoulder), P(arm.elbow), limb, DollSkin);
                Line(P(arm.elbow), P(arm.hand), limb, DollSkin);
                Line(P(arm.shoulder), P(Vector2.Lerp(arm.shoulder, arm.elbow, .55f)), limb * 1.35f, DollDress);
            }
        }

        static readonly Color DollDress = new Color(.52f, .56f, .96f);
        static readonly Color DollButton = new Color(.96f, .95f, 1f);
        static readonly Color DollHair = new Color(.95f, .45f, .2f);
        static readonly Color DollSkin = new Color(.96f, .86f, .76f);
        static readonly Color DollEye = new Color(.16f, .12f, .14f);
        static readonly Color DollCheek = new Color(.95f, .55f, .6f, .8f);
        static readonly Color DollStocking = new Color(.93f, .9f, .85f);
        static readonly Color DollShoe = new Color(.8f, .22f, .3f);

        // The pinafore: narrow at the shoulders, flared at the hem, turning about the hip with the body.
        void Dress(System.Func<Vector2, Vector2> P, Vector2 hip, float hem, float lean, float scale, float grow, Color c)
        {
            Vector2 top = P(hip + new Vector2(0, .31f + grow)), bottom = P(hip + new Vector2(0, hem - grow));
            float halfWidth = (DressHalfWidth + grow) * scale;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(lean, P(hip));
            GUI.color = c;
            GUI.DrawTexture(new Rect(top.x - halfWidth, top.y, halfWidth * 2, bottom.y - top.y), dress);
            GUI.matrix = matrix;
        }

        const float DressHalfWidth = .17f;

        // Thigh and shin length: just long enough that the legs stand straight at rest.
        static readonly float LegBone = new Vector2(.03f, .45f).magnitude * .5f + .001f;

        // Ease up, hold, ease back down, rest: a gesture you make and keep for a moment.
        static float RaiseAndHold(float t, float period)
        {
            float c = t % period / period;
            if (c < .25f) return Mathf.SmoothStep(0, 1, c / .25f);
            if (c < .7f) return 1;
            if (c < .9f) return Mathf.SmoothStep(1, 0, (c - .7f) / .2f);
            return 0;
        }

        // A point on an arm swinging out to the side: up 0 hangs down, 1 points straight up.
        static Vector2 Arc(float up, float reach, float bendDegrees)
        {
            float angle = (Mathf.Lerp(14, 172, up) + bendDegrees * Mathf.Sin(up * Mathf.PI)) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * reach;
        }

        // Two-bone leg: the knee bends outward when the foot lifts.
        static Vector2 Knee(Vector2 hip, Vector2 foot, float bone, int side)
        {
            Vector2 d = foot - hip;
            float len = d.magnitude;
            Vector2 mid = (hip + foot) * .5f;
            if (len >= bone * 2) return mid;
            float h = Mathf.Sqrt(bone * bone - len * len * .25f);
            Vector2 perp = new Vector2(-d.y, d.x).normalized;
            if (perp.x * side < 0) perp = -perp;
            return mid + perp * h;
        }

        // ------------------------------------------------------------------ drawing helpers

        Texture2D dress;

        void MakeTextures()
        {
            if (!dress)
            {
                // A flared shape: 60% as wide at the top as at the hem, with soft edges.
                const int w = 64, h = 96;
                dress = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int y = 0; y < h; y++)
                {
                    float half = Mathf.Lerp(w * .5f - 1, w * .3f, y / (h - 1f));
                    for (int x = 0; x < w; x++)
                        dress.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(half - Mathf.Abs(x + .5f - w * .5f) + .5f)));
                }
                dress.Apply();
            }
        }

        // The doll's colours were chosen by eye with the tint used as it is.
        static void Line(Vector2 a, Vector2 b, float width, Color c) => SpookyGui.LineRaw(a, b, width, c);

        static void Dot(Vector2 centre, float r, Color c) => SpookyGui.DotRaw(centre, r, c);
    }
}

using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// World-space overlays under the windows: name plates, speech bubbles and the rising combat text.
    /// Name plates as the second audit (section 27) saw them: GAME FUNCTIONS "permanently display the player names" (off
    /// by default) gives every player (own and others) the blue ribbon banner (part003 scroll) with the white name and the
    /// yellow rank/title (interface_main.ini [TopPos]); player ships get plain white text on a dark band ("X's ship").
    /// NPCs and monsters show a white name on a half-black box over the numbered HP bar while hovered, selected or with Alt;
    /// a selected NPC ship shows its hull, sail and sailor bars with their counts, and its name above them with Alt or the
    /// mouse over it (the BBO Alt plates, owner reference shots; the bar art is 0.70's part003 target-window bars). Names
    /// and counts use the 0.70 window font ST12 (VcoFonts).
    /// Speech bubbles: the white rounded part003 box with its tail, black 12 px text wrapped at ~100 px, shown for
    /// [time] chat_delay (5 s). Combat text: "Miss" in large grey serif, damage numbers in the server's colour, rising
    /// and fading.
    /// </summary>
    public sealed class WorldLabels : MonoBehaviour
    {
        /// <summary>QA (AgentBridge "names all"): every name tab shown as if Alt were held.</summary>
        public static bool ForceAll;
        /// <summary>QA (AgentBridge "names list"): the plates drawn in the last frame, "kind:name" each.</summary>
        internal static readonly List<string> Shown = new List<string>();

        static WorldLabels _instance;
        Canvas _canvas;
        RectTransform _root;
        sealed class Plate
        {
            public RectTransform Root;
            public Image Back, Back2, BarBack, Bar1, Bar1Back, Bar2, StallBack, NameBack, Marker, InfoBack;
            public Text Name, Stall, Info;
            // the numbered bars (hull / sail / sailors on a ship, HP on land): 0.70 part003 frame, fill and the count on it
            public readonly Image[] Frames = new Image[3], Fills = new Image[3];
            public readonly Text[] Numbers = new Text[3];
            public readonly Outline[] Halos = new Outline[3];
        }
        readonly List<Plate> _plates = new List<Plate>();
        sealed class Floater
        {
            public Text Text; public VcoBitmapText Bitmap; public Vector3 Pos; public float Born; public Color Color; public bool Fixed; public Vector3 Screen;
            public bool Gain; public float Width, Lift;
        }
        readonly List<Floater> _floaters = new List<Floater>();
        readonly Stack<Text> _pool = new Stack<Text>();
        readonly Stack<VcoBitmapText> _bitmapPool = new Stack<VcoBitmapText>();

        // The original's floating text (wn_3dwnd FUN_10179740 / FUN_10179d20, one routine for damage, heal and EXP): fonts.ini
        // [INTERFACE] bitmap glyphs tinted by the colour at full alpha, the screen point frozen where it appeared, the text's left
        // edge on it. A countdown of 50 engine ms runs down by Core.exe's whole-ms frame time and resets (remainder dropped), so
        // a step lands every floor(50/dt)+1 frames: 66.7 ms at 60 and at 30 fps. Each step: 5 px higher (768-line reference) and
        // 15/255 more transparent; alpha 255..15 is drawn for 16 steps, the 17th removes it: 1.13 s, 80 px, no hold or easing.
        const float FloatStep = 1f / 15f, FloatRiseStep = 5f, FloatAlphaStep = 15f / 255f;
        const int FloatSteps = 17;
        const float FloatSeconds = FloatStep * FloatSteps;
        // OpenVCO addition (not in 0.70): the original pushes every text at its object's projected point with no look at the
        // texts already up (wn_3dwnd FUN_1016aa20 -> vector push FUN_10179a40), so fast hits, the EXP of a kill and the hits
        // taken on the own head land on one another. A new text that would cover one still up is lifted above it by one
        // line; gains (EXP, heals, SP: "+...") start one line above the hit numbers of the same head. Each keeps the original
        // look, timing and rise from its own (lifted) spawn point; texts rise together, so the gap (a 24 px glyph cell plus
        // one rise step of phase) holds. A text is lifted at most FloatStack lines: past that the oldest text in its way gives
        // way (removed early), so a fast fight never stacks numbers far from their target.
        const float FloatLine = 30f, FloatClear = 30f, FloatPad = 4f;
        const int FloatStack = 4;
        sealed class Bubble { public int Speaker; public string Name; public RectTransform Box; public Text Text; public float Until; }
        readonly List<Bubble> _bubbles = new List<Bubble>();
        static Font _serif;
        static float _chatDelay = -1;

        static Font Serif => _serif != null ? _serif : (_serif = Font.CreateDynamicFontFromOSFont(new[] { "Times New Roman", "Georgia", "Serif" }, 22));

        public static WorldLabels Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("[OpenVCO WorldLabels]", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WorldLabels>();
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(VcoUiBuilder.ReferenceWidth, VcoUiBuilder.ReferenceHeight);
            scaler.matchWidthOrHeight = 1f;
            _instance._canvas = canvas;
            _instance._root = (RectTransform)go.transform;
            CombatFx.FloatingText += _instance.AddFloater;
            return _instance;
        }

        void OnDestroy() => CombatFx.FloatingText -= AddFloater;

        Text Make(int size)
        {
            Text t = _pool.Count > 0 ? _pool.Pop() : null;
            if (t == null)
            {
                var rt = UiKit.Node(_root, "label", 0, 0, 240, 20);
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0f);
                t = UiKit.Text(rt.gameObject, "", size, Color.white, TextAnchor.LowerCenter);
                var outline = rt.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, 0, 0, 0.8f);
                outline.effectDistance = new Vector2(1, -1);
            }
            t.font = UiStyle.Font;
            t.fontSize = size;
            t.fontStyle = FontStyle.Normal;
            t.gameObject.SetActive(true);
            return t;
        }

        void AddFloater(string text, Color color, Vector3 pos)
        {
            if (string.IsNullOrEmpty(text)) return;
            // the level-up notice is a pop-up: none while the HUD is hidden for screenshots (VcoUi.HudHidden)
            bool level = LevelUp(text);
            if (VcoUi.HudHidden && level) return;
            // A skill and its shared vocation experience can level the same actor in the same tick.
            if (level)
                foreach (var active in _floaters)
                    if (Time.time - active.Born < 0.25f && active.Pos == pos &&
                        (active.Bitmap != null ? active.Bitmap.Text : active.Text.text) == text) return;
            VcoBitmapText b = _bitmapPool.Count > 0 ? _bitmapPool.Pop() : VcoBitmapText.Create(_root, "floater", 0, 0);
            if (b != null)
            {
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0f, 1f);
                b.gameObject.SetActive(true);
                b.Color = color;
                b.Text = text;
                _floaters.Add(new Floater { Bitmap = b, Pos = pos, Born = Time.time, Color = color, Gain = IsGain(text), Width = b.Width });
                return;
            }
            // no INTERFACE font in the install: a bold serif of about its height
            var t = Make(20);
            t.font = Serif;
            t.fontStyle = FontStyle.Bold;
            t.text = text;
            t.color = color;
            _floaters.Add(new Floater { Text = t, Pos = pos, Born = Time.time, Color = color, Gain = IsGain(text), Width = t.preferredWidth });
        }

        /// <summary>EXP, heal and SP texts ("+N", "+N EXP", "+N Sea Battle EXP") ride their own lane over the hit numbers.</summary>
        static bool IsGain(string text) => text.StartsWith("+") || text.IndexOf("EXP", System.StringComparison.Ordinal) >= 0
            || LevelUp(text);

        /// <summary>The level-up notice; it comes in the player's language. The hit numbers are not looked up.</summary>
        static bool LevelUp(string text) => text.Length > 0 && (text[text.Length - 1] == '!' || text[text.Length - 1] == '\uff01')
            && Core.Loc.ToEnglish(text) is "Level Up!" or "Ship Level Up!";

        int FloaterStep(Floater f) => Mathf.Min(FloatSteps - 1, Mathf.FloorToInt((Time.time - f.Born) / FloatStep));

        /// <summary>Canvas x of the text's left edge and y of its base line now (gains and fallback Text are centred;
        /// bitmap damage numbers start at the point).</summary>
        Vector2 FloaterAt(Floater f, float scale, int step)
        {
            float x = f.Screen.x * scale - (f.Gain || f.Bitmap == null ? f.Width * 0.5f : 0f);
            return new Vector2(x, f.Screen.y * scale + f.Lift + step * FloatRiseStep);
        }

        /// <summary>Freezes a new text's screen point and lifts it clear of the texts still up (OpenVCO, see FloatLine).</summary>
        void PlaceFloater(Floater f, Camera cam, float scale)
        {
            f.Screen = cam.WorldToScreenPoint(f.Pos);
            f.Fixed = true;
            f.Lift = f.Gain ? FloatLine : 0f;
            if (f.Screen.z <= 0f) return;
            var passed = new List<Floater>();
            for (int guard = 0; guard < 4 * FloatStack + 4; guard++)
            {
                var at = FloaterAt(f, scale, 0);
                Floater hit = null;
                float top = float.MinValue;
                foreach (var o in _floaters)
                {
                    if (o == f || !o.Fixed || o.Screen.z <= 0f) continue;
                    var p = FloaterAt(o, scale, FloaterStep(o));
                    if (p.x >= at.x + f.Width + FloatPad || at.x >= p.x + o.Width + FloatPad) continue;
                    if (Mathf.Abs(p.y - at.y) < FloatClear && p.y > top) { top = p.y; hit = o; }
                }
                if (hit == null) return;
                passed.Add(hit);
                float lift = f.Lift + top + FloatClear - at.y;
                if (lift > FloatClear * FloatStack)
                {
                    // too high over its point: the oldest text in the way gives way (a hit number never pushes out an
                    // EXP or heal), and the new one starts again from its own point
                    Floater oldest = null;
                    foreach (var o in passed) if ((f.Gain || !o.Gain) && (oldest == null || o.Born < oldest.Born)) oldest = o;
                    if (oldest != null)
                    {
                        Retire(oldest);
                        passed.Clear();
                        f.Lift = f.Gain ? FloatLine : 0f;
                        continue;
                    }
                }
                f.Lift = lift;
            }
        }

        void Retire(Floater f)
        {
            if (f.Bitmap != null) { f.Bitmap.gameObject.SetActive(false); _bitmapPool.Push(f.Bitmap); }
            else { f.Text.gameObject.SetActive(false); f.Text.fontStyle = FontStyle.Normal; _pool.Push(f.Text); }
            _floaters.Remove(f);
        }

        // The labels canvas survives scene loads. Speaker IDs can refer to new actors after travel.
        internal static void ClearSpeechBubbles()
        {
            if (_instance == null) return;
            foreach (var bubble in _instance._bubbles)
            {
                bubble.Box.gameObject.SetActive(false);
                Object.Destroy(bubble.Box.gameObject);
            }
            _instance._bubbles.Clear();
        }

        /// <summary>Speech bubble over the speaker (by object id, else by name).</summary>
        public static void Say(int speakerId, string speaker, string text)
        {
            var w = Ensure();
            if (_chatDelay < 0)
            {
                var s = UiText.IniOf("interface_main.ini")?.GetSection("time");
                _chatDelay = (s?.GetInt("chat_delay") ?? 5000) / 1000f;
            }
            Bubble b = null;
            foreach (var x in w._bubbles) if (x.Speaker == speakerId && x.Name == speaker) b = x;
            if (b == null)
            {
                b = new Bubble { Speaker = speakerId, Name = speaker };
                var box = UiKit.Node(w._root, "bubble", 0, 0, 120, 40);
                box.anchorMin = box.anchorMax = Vector2.zero;
                box.pivot = new Vector2(0.5f, 0f);
                var bg = UiKit.Paint(box.gameObject, BubbleSprite, Color.white);
                bg.type = Image.Type.Sliced;
                var tail = UiKit.Image(box, "tail", 0, 0, 10, 8, VcoUi.Sprites.Sub("part003", 349, 109, 359, 117), Color.white);
                tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                tail.rectTransform.pivot = new Vector2(0.5f, 1f);
                tail.rectTransform.anchoredPosition = new Vector2(0, 2);
                var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(7, 7, 5, 6);
                layout.childControlWidth = layout.childControlHeight = true;
                var fit = box.gameObject.AddComponent<ContentSizeFitter>();
                fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                var tgo = new GameObject("text", typeof(RectTransform));
                tgo.transform.SetParent(box, false);
                b.Text = UiKit.Text(tgo, "", 12, Color.black, TextAnchor.UpperLeft, true);
                Object.Destroy(tgo.GetComponent<Shadow>());
                b.Text.lineSpacing = 1.35f;
                tgo.AddComponent<LayoutElement>();
                tail.transform.SetParent(box, false);
                tail.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                b.Box = box;
                w._bubbles.Add(b);
            }
            b.Text.text = (text ?? "").Replace("<", "\u2039").Replace(">", "\u203a");
            var le = b.Text.GetComponent<LayoutElement>();
            le.preferredWidth = Mathf.Min(b.Text.preferredWidth, 100f);
            b.Text.horizontalOverflow = b.Text.preferredWidth > 100f ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            b.Until = Time.time + _chatDelay;
            b.Box.gameObject.SetActive(true);
        }

        static Sprite _bubble;
        static Sprite BubbleSprite
        {
            get
            {
                if (_bubble != null) return _bubble;
                var s = VcoUi.Sprites.Sub("part003", 330, 46, 438, 105);
                if (s == null) return _bubble = UiStyle.White;
                _bubble = Sprite.Create(s.texture, s.rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
                return _bubble;
            }
        }

        enum PlateKind { Ribbon, Hover, PlayerShip, NpcShip, Pickup }

        /// <summary>50 % black as the original's gamma-space blend shows it (alpha 1 - 0.5^2.2 in this linear project).</summary>
        static readonly Color NameBoxColor = new Color(0, 0, 0, 0.78f);
        static Sprite MarkerFrame(int i) => i == 0 ? P3x("top", 0, 17, 32, 46) : P3x("top", 0, 11, 32, 50);
        static Sprite P3x(string tex, int l, int t, int r, int b) => VcoUi.Sprites.Sub(tex, l, t, r, b);

        static Sprite P3(int l, int t, int r, int b) => VcoUi.Sprites.Sub("part003", l, t, r, b);
        // part003: the scroll banner (0,336)-(240,383), the dark fading band (16,431)-(160,449), the red, white and dark bars
        // The scroll is drawn 9-sliced: the two bow ends (RibbonCap px each) keep their size and only the band between them
        // stretches, so a long name widens the scroll instead of running over the bows.
        static Sprite _ribbon;
        static Sprite Ribbon => _ribbon != null ? _ribbon : (_ribbon = Sliced(P3(0, 336, 240, 383), RibbonCap));
        /// <summary>The scroll at BBO's size and aspect (bbo.jpg, 1024x768: 227 px from bow tip to bow tip, the band 22 px
        /// tall between its gold edges): the 240 x 47 art at 226 x 43.</summary>
        const float RibbonWidth = 226f, RibbonHeight = 43f, RibbonCap = 56f;
        /// <summary>The band's gold edges are part003 rows 4 and 26 of the 47: the band's lower edge and its middle, in
        /// plate pixels up from the plate's bottom.</summary>
        static float RibbonBandLow => Mathf.Round(RibbonHeight * (47f - 26f) / 47f);
        static float RibbonBandMid => Mathf.Round(RibbonHeight * (47f - 15f) / 47f);
        /// <summary>The HP bar's top a few pixels under the band's lower edge, between the bows (owner feedback on bbo.jpg:
        /// the bar sits right under the ribbon).</summary>
        const float RibbonBarGap = 4f;
        /// <summary>Room the name leaves on each side of the band (the bows' rolls start ~48 px in, plus a few px of band).</summary>
        const float RibbonNameMargin = 56f;
        /// <summary>BBO's pale yellow player name (bbo.jpg glyph cores ~ 236,243,191 after the JPEG's colour smear).</summary>
        static readonly Color PlayerNameColor = new Color32(240, 244, 160, 255);
        /// <summary>The half-black box under an Alt plate's NPC, monster or ship name ("alt land bbo.jpg" / "alt sea bbo.jpg":
        /// 13-14 px tall, ~2 px wider than the text each side, 1 px above the first bar).</summary>
        const float AltNameBoxHeight = 13f, AltNameBoxPad = 2f, AltTitleBoxHeight = 12f;

        /// <summary>The title line of an NPC's Alt plate: his title when the server gives him a personal name and a title that
        /// the name does not already say (docs/npc-names.md); "" for monsters, walkers and the NPCs known by a role.</summary>
        static string TitleLine(Entity e, string shown)
        {
            string title = e.NpcTitle;
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(e.PersonalName)) return "";
            return string.Equals(title, shown, System.StringComparison.OrdinalIgnoreCase) ? "" : title;
        }
        static Sprite Band => P3(16, 431, 160, 449);
        static Sprite RedBar => P3(238, 437, 462, 448);
        static Sprite WhiteBar => P3(238, 455, 462, 465);
        static Sprite DarkBar => P3(4, 470, 233, 484);

        static string ShipName(Entity e)
        {
            string s = e.Text("S/Name");
            return s.Length > 0 ? s : (string.IsNullOrEmpty(e.Name) ? "" : e.Name + "'s ship");
        }

        Plate MakePlate()
        {
            var p = new Plate();
            p.Root = UiKit.Node(_root, "plate", 0, 0, 230, 34);
            p.Root.anchorMin = p.Root.anchorMax = Vector2.zero;
            p.Root.pivot = new Vector2(0.5f, 0f);
            // the banner texture is half transparent: two layers give the solid navy scroll of the original
            p.Back2 = UiKit.Image(p.Root, "back2", 0, 0, 230, 34, null, Color.white);
            p.Back2.raycastTarget = false;
            p.Back = UiKit.Image(p.Root, "back", 0, 0, 230, 34, null, Color.white);
            p.Back.raycastTarget = false;
            p.Back2.type = p.Back.type = Image.Type.Sliced;
            p.BarBack = UiKit.Image(p.Root, "barBack", 0, 0, 106, 9, null, Color.white);
            p.Bar1Back = UiKit.Image(p.Root, "bar1Back", 0, 0, 106, 9, null, new Color(0, 0, 0, 0.75f));
            p.Bar1 = UiKit.Image(p.Root, "bar1", 0, 0, 106, 9, null, Color.white);
            p.Bar2 = UiKit.Image(p.Root, "bar2", 0, 0, 106, 9, null, Color.white);
            foreach (var img in new[] { p.BarBack, p.Bar1Back, p.Bar1, p.Bar2 }) { img.raycastTarget = false; img.type = Image.Type.Filled; img.fillMethod = Image.FillMethod.Horizontal; }
            for (int i = 0; i < 3; i++)
            {
                p.Frames[i] = UiKit.Image(p.Root, "frame" + i, 0, 0, BarWidth, BarHeight, null, Color.white);
                p.Fills[i] = UiKit.Image(p.Root, "fill" + i, 0, 0, BarWidth, BarHeight, null, Color.white);
                p.Frames[i].raycastTarget = p.Fills[i].raycastTarget = false;
                var ng = new GameObject("number" + i, typeof(RectTransform));
                ng.transform.SetParent(p.Root, false);
                // the 0.70 window font ST12 (VcoFonts, the face of the 0.70 head names), crisp at its own pixel size
                p.Numbers[i] = UiKit.Text(ng, "", 12, BarNumberColor, TextAnchor.MiddleCenter);
                VcoFonts.Apply(p.Numbers[i], VcoFonts.Face.ST12);
                p.Numbers[i].raycastTarget = false;
                p.Numbers[i].alignByGeometry = true;
                p.Numbers[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                p.Numbers[i].verticalOverflow = VerticalWrapMode.Overflow;
                Object.Destroy(ng.GetComponent<Shadow>());
                // no rim on the dark bars; a soft one keeps the count readable on the white sail bar
                p.Halos[i] = ng.AddComponent<Outline>();
                p.Halos[i].effectDistance = new Vector2(1, -1);
            }
            var t = new GameObject("name", typeof(RectTransform));
            t.transform.SetParent(p.Root, false);
            p.Name = UiKit.Text(t, "", 12, Color.white, TextAnchor.MiddleCenter);
            VcoFonts.Apply(p.Name, VcoFonts.Face.ST12);
            p.Name.raycastTarget = false;
            p.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            p.Name.verticalOverflow = VerticalWrapMode.Overflow;
            // centred on the glyphs' ink, not their advances, and with a halo that is the same on both sides: UiKit's
            // drop shadow (1,-1) under the outline made the dark rim heavier on the right, so the white name read left of centre
            p.Name.alignByGeometry = true;
            // no outline or shadow: the 0.70 client prints head names plain white on a half-black box of the text's extent
            // (arena captures 53/56: box = text width + 1 px a side, 12 px tall, the scene at ~50 % under it)
            Object.Destroy(t.GetComponent<Shadow>());
            // BBO's Alt plates print NPC, monster and ship names the same way: white on the half-black box
            p.NameBack = UiKit.Image(p.Root, "nameBack", 0, 0, 10, 12, null, NameBoxColor);
            p.NameBack.raycastTarget = false;
            p.NameBack.transform.SetSiblingIndex(t.transform.GetSiblingIndex());
            // the selected object's marker (control.ini [Other_00000402_Other_00000453]: top.tga frames 0,17-32,46 and
            // 0,11-32,50), each drawn at its own size with the texture rows lined up, so the art keeps its size
            p.Marker = UiKit.Image(p.Root, "marker", 0, 0, 32, 29, null, Color.white);
            p.Marker.raycastTarget = false;
            // an open stall's title over the owner (the 0.70 client: cyan text on a dark band above the name)
            p.StallBack = UiKit.Image(p.Root, "stallBack", 0, 0, 200, 15, null, new Color(0.02f, 0.04f, 0.1f, 0.7f));
            p.StallBack.raycastTarget = false;
            var st = new GameObject("stall", typeof(RectTransform));
            st.transform.SetParent(p.Root, false);
            p.Stall = UiKit.Text(st, "", 12, new Color(0.35f, 0.95f, 1f), TextAnchor.MiddleLeft);
            p.Stall.raycastTarget = false;
            // profession and level of a hovered or selected player (Soldier96 rc8 BOTS-01): plain text on the half-black box
            // of the head names, under the ribbon's HP bar
            p.InfoBack = UiKit.Image(p.Root, "infoBack", 0, 0, 10, 14, null, NameBoxColor);
            p.InfoBack.raycastTarget = false;
            var it = new GameObject("info", typeof(RectTransform));
            it.transform.SetParent(p.Root, false);
            p.Info = UiKit.Text(it, "", 11, new Color32(236, 228, 200, 255), TextAnchor.MiddleCenter);
            p.Info.raycastTarget = false;
            p.Info.alignByGeometry = true;
            Object.Destroy(it.GetComponent<Shadow>());
            return p;
        }

        static void Place(Graphic g, float x, float y, float w, float h)
        {
            var rt = g.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>The five 0.70 professions, property WorkType 1-5 (research070 Professions, ebooktask EB040901-905). The second is
        /// "Imperial Guardian" as 0.70's own NewTask.idres names it ("Newbie Coutel (suitable for Imperial Guardian and Caribbean
        /// Pirate)", and namelist "Imperial Guardian's Clothes"); only the handbook text ebooktask.ini spells it "Empery Guardian".</summary>
        internal static string ProfessionName(int work) => work >= 1 && work <= Professions.Length ? Professions[work - 1] : "";
        static readonly string[] Professions = { "Royal Military Officer", "Imperial Guardian", "Caribbean Pirate", "Treasure Hunter", "Armed Businessman" };

        /// <summary>"Caribbean Pirate  Lv 57" for a player or playerbot: the profession (none before the route is chosen) and the
        /// vocation level WorkLevel, the level the 0.70 HUD shows on the portrait (the total skill level before it arrives).</summary>
        static string ProfessionLine(Entity e)
        {
            int work = e.Int("WorkType");
            int level = e.Properties.ContainsKey("WorkLevel") ? e.Int("WorkLevel") : e.Int("Level");
            string job = work >= 1 && work <= Professions.Length ? Professions[work - 1] : "No profession";
            return level > 0 ? job + "  Lv " + level : job;
        }

        /// <summary>An article on the ground: "Cutlass x 5 (belongs to Ann)", the owner as long as only he may take it.</summary>
        internal static string GroundName(Entity e)
        {
            string name = Loc.Tr(UiText.Get(e.Name));
            int amount = e.Int("Amount", 1);
            if (amount > 1) name += " x " + amount;
            string owner = e.Properties.TryGetValue("StallPlayerName", out object who) ? who as string : null;
            return string.IsNullOrEmpty(owner) ? name : string.Format(Loc.Tr("{0} (belongs to {1})"), name, owner);
        }

        static bool IsPickup(Entity e)
        {
            int sel = e.Int("SelectState", 1);
            if (sel == 8 || sel == 9 || sel == 10 || sel == 12) return true;
            // a thing that cannot be fought (a notice board): the server gives it no health, a scenery prop of ours never has any
            return e.Category == EntityCategory.Npc && (!e.Properties.ContainsKey("MaxHP") && !e.Properties.ContainsKey("RatioHP")
                || ItemModels.ItemModelIds.Kind(e.Int("Model")) == ItemModels.ItemModelKind.Prop);
        }

        // The numbered bars of the BBO Alt plates (owner reference shots bbo.jpg, "alt land bbo.jpg", "alt sea bbo.jpg"): a
        // thin rounded bar with "now/max" centred in small white text. The art is 0.70's own, part003 as control.ini draws the
        // selected-object window: the sea frame 144,30-233,41 ([Other_00000556HPOther_00000554]) with the hull red 237,56-323,63,
        // the sail white 237,68-323,75 and the sailors teal 237,44-323,51 (each at offset 2,2), the land HP red 145,9-284,16.
        // BBO's bars (bbo.jpg, "alt land/sea bbo.jpg"): 105 x 10 with the frame, stacked at an 11 px pitch on a ship.
        const float BarWidth = 105f, BarHeight = 10f, BarPitch = 11f;
        /// <summary>BBO's HP and hull fill is a dark red (bbo.jpg ~ 90,20,10 at its brightest row): part003's red bar
        /// darkened.</summary>
        static readonly Color DarkRedTint = new Color(0.45f, 0.32f, 0.3f);
        /// <summary>The count on a bar: BBO's small light figures with no rim (bbo.jpg "5690/5690", 7 px tall).</summary>
        static readonly Color BarNumberColor = new Color32(236, 226, 222, 255);
        static Sprite _frame;
        // (each crop starts at the art's first opaque row: the frame's and the fills' top rows in control.ini's rectangles
        // are empty, which drew the 10 px bar one row short and the count over its top edge)
        static Sprite Frame => _frame != null ? _frame : (_frame = Sliced(P3(144, 31, 233, 41), 5));
        static Sprite _hull, _sail, _crew, _hp;
        // (and each fill crop is the art's opaque columns only, both rounded ends whole: the old crops kept a transparent
        // column on the left, and the land red one on the right as well, so a full bar stopped a pixel short of the frame's
        // right edge (the dark inside showed there), while the sea fills lost their right end's last column)
        static Sprite HullFill => _hull != null ? _hull : (_hull = Sliced(P3(238, 57, 324, 63), 3));
        static Sprite SailFill => _sail != null ? _sail : (_sail = Sliced(P3(238, 69, 324, 75), 3));
        static Sprite CrewFill => _crew != null ? _crew : (_crew = Sliced(P3(238, 45, 324, 51), 3));
        static Sprite HpFill => _hp != null ? _hp : (_hp = Sliced(P3(146, 10, 283, 16), 3));

        static Sprite Sliced(Sprite s, float side)
            => s == null ? null : Sprite.Create(s.texture, s.rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(side, 0, side, 0));

        /// <summary>"now/max" of a pair of counts; the ratio of the max when "now" is not kept up to date for this object (the
        /// server sends other players' HP only as RatioHP).</summary>
        static string Count(Entity e, string now, string max, string ratio, out float fill)
        {
            int top = e.Int(max);
            int pct = e.Int(ratio, 100);
            // what blows still on their way have taken does not show yet (World/HealthDelay)
            float unseen = now == "HP" ? World.CombatFx.Unseen(e) : 0f;
            fill = Mathf.Clamp01(pct / 100f + unseen);
            if (top <= 0) return "";
            int value = e.Properties.ContainsKey(now) ? e.Int(now) : top * pct / 100;
            if (Mathf.Abs(100f * value / top - pct) > 1.5f) value = Mathf.RoundToInt(top * pct / 100f);
            value = Mathf.Clamp(value + Mathf.RoundToInt(unseen * top), 0, top);
            fill = Mathf.Clamp01((float)value / top);
            return value + "/" + top;
        }

        static void NumberBar(Plate p, int i, Sprite fill, float ratio, string text, float y, Color fallback, Color tint, bool rim = false)
        {
            var frame = p.Frames[i];
            frame.enabled = true;
            frame.sprite = Frame;
            frame.type = Frame != null ? Image.Type.Sliced : Image.Type.Simple;
            frame.color = Frame != null ? Color.white : new Color(0.1f, 0.12f, 0.1f, 0.8f);
            // on whole pixels: the frame crop starts with one empty column (the gold rim is columns 1..104 of the 105), so the
            // frame's left edge at -53 centres the rim on the plate; a centred 105 px rect would sit on half pixels
            float left = -Mathf.Ceil(BarWidth / 2f);
            Place(frame, left + BarWidth / 2f, y, BarWidth, BarHeight);
            var bar = p.Fills[i];
            bar.enabled = ratio > 0f;
            bar.sprite = fill;
            bar.type = fill != null ? Image.Type.Sliced : Image.Type.Simple;
            bar.color = fill != null ? tint : fallback;
            // the fill covers the frame's opening, columns 3..102 inside the rim (the frame crop's first column is empty, then
            // the gold rim and a black line), 2 rows in from the bottom (control.ini offsetY 2), and shortens from the right:
            // a full bar reaches the black line on both sides alike
            const float opening = 100f;
            var rt = bar.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(left + 3f, y + 2f);
            rt.sizeDelta = new Vector2(Mathf.Max(6f, Mathf.Round(opening * ratio)), BarHeight - 4f);
            var number = p.Numbers[i];
            number.enabled = text.Length > 0;
            number.text = text;
            p.Halos[i].effectColor = new Color(0, 0, 0, rim ? 0.45f : 0f);
            // the figures' ink (8 px) centred in the 10 px bar: the font's ink box sits one pixel high of its line box
            Place(number, 0, y - 1f, BarWidth, BarHeight);
        }

        static void Layout(Plate p, PlateKind kind, Entity e, string name, bool marked, bool hovered, bool pointed)
        {
            p.Root.gameObject.SetActive(true);
            p.Root.SetAsFirstSibling(); // under speech bubbles and combat text
            p.Name.color = Color.white;
            p.Name.enabled = true;
            p.BarBack.enabled = p.Bar1Back.enabled = p.Bar1.enabled = p.Bar2.enabled = false;
            for (int i = 0; i < 3; i++) p.Frames[i].enabled = p.Fills[i].enabled = p.Numbers[i].enabled = false;
            // a hovered, selected or Alt-shown player: the numbered HP bar under the ribbon
            bool ribbonBar = kind == PlateKind.Ribbon && (marked || hovered);
            p.Back2.enabled = kind == PlateKind.Ribbon && Ribbon != null;
            if (p.Back2.enabled) { p.Back2.sprite = Ribbon; Place(p.Back2, 0, 0, RibbonWidth, RibbonHeight); }
            // profession and level (tester rc8 BOTS-01, not a 0.70 line): only for the player under the mouse or selected, not
            // on the Alt plates (BBO's Alt plate is ribbon and HP bar only)
            string info = kind == PlateKind.Ribbon && (marked || pointed) ? ProfessionLine(e) : "";
            p.Info.enabled = p.InfoBack.enabled = info.Length > 0;
            if (info.Length > 0)
            {
                p.Info.text = info;
                // under the ribbon's bows (the HP bar now sits between them)
                float width = Mathf.Clamp(p.Info.preferredWidth + 8, 40, 240);
                Place(p.InfoBack, 0, -17, width, 14);
                Place(p.Info, 0, -17, width, 14);
            }
            // a stall owner (SelectState 21 + StallInfo, ClientSession.StartStall) carries the stall's title above the ribbon
            string stall = kind == PlateKind.Ribbon && e.Int("SelectState") == 21 ? e.Text("StallInfo") : "";
            p.StallBack.enabled = p.Stall.enabled = stall.Length > 0;
            if (stall.Length > 0)
            {
                p.Stall.text = stall;
                float width = Mathf.Clamp(p.Stall.preferredWidth + 10, 60, 260);
                Place(p.StallBack, 0, RibbonHeight + 6, width, 15);
                Place(p.Stall, 0, RibbonHeight + 6, width - 8, 15);
            }
            float top; // upper edge of the plate's art, for the selection marker
            float nameBoxY = -1, nameBoxH = 12f, nameBoxPad = 1f;
            switch (kind)
            {
                case PlateKind.Ribbon:
                {
                    string title = e.Text("Title");
                    // BBO prints the player's name yellow on the scroll (bbo.jpg); the rank / title keeps its own colour before it
                    p.Name.color = PlayerNameColor;
                    p.Name.text = (title.Length > 0 ? "<color=#ffffff>" + Loc.Tr(UiText.Get(title)) + "</color> " : "") + name;
                    // a name longer than the band widens the scroll (only the band between the bows stretches), centred
                    float nameWidth = Mathf.Ceil(p.Name.preferredWidth);
                    float ribbonWidth = Mathf.Max(RibbonWidth, nameWidth + 2f * RibbonNameMargin);
                    p.Back.enabled = true;
                    p.Back.sprite = Ribbon;
                    p.Back.type = Ribbon != null ? Image.Type.Sliced : Image.Type.Simple;
                    p.Back.color = p.Back.sprite != null ? Color.white : new Color(0.08f, 0.12f, 0.35f, 0.75f);
                    Place(p.Back, 0, 0, ribbonWidth, RibbonHeight);
                    if (p.Back2.enabled) Place(p.Back2, 0, 0, ribbonWidth, RibbonHeight);
                    // centred on the middle of the scroll's band (part003 rows 4..26 of the 47; the bows hang below it)
                    Place(p.Name, 0, RibbonBandMid - 8f, ribbonWidth - 2f * RibbonNameMargin + 8f, 16);
                    if (ribbonBar)
                    {
                        // the bar right under the band's lower edge, between the bows
                        string hp = Count(e, "HP", "MaxHP", "RatioHP", out float fill);
                        NumberBar(p, 0, HpFill, fill, hp, RibbonBandLow - RibbonBarGap - BarHeight, new Color(0.65f, 0.1f, 0.08f), DarkRedTint);
                    }
                    top = stall.Length > 0 ? RibbonHeight + 21 : RibbonHeight;
                    break;
                }
                case PlateKind.Pickup:
                    // a gathering object or a planted crop: the white name on the name box, no HP bar (Planting video
                    // reference: "[Nederland]'s foliage" over the hovered plant, "Ore stack" over ore)
                    p.Back.enabled = false;
                    p.Name.text = name;
                    Place(p.Name, 0, 0, e.Category == EntityCategory.Goods ? 420 : 200, 18);
                    nameBoxY = 3;
                    top = 18;
                    break;
                case PlateKind.PlayerShip:
                    p.Back.enabled = true;
                    p.Back.sprite = Band;
                    p.Back.type = Image.Type.Simple;
                    p.Back.color = p.Back.sprite != null ? Color.white : new Color(0, 0, 0, 0.5f);
                    Place(p.Back, 0, 0, 160, 18);
                    p.Name.text = name;
                    Place(p.Name, 0, 1, 200, 16);
                    top = 18;
                    break;
                case PlateKind.Hover:
                {
                    // "alt land bbo.jpg": the white name on a half-black box right over the numbered HP bar
                    p.Back.enabled = false;
                    p.Name.text = name;
                    string hp = Count(e, "HP", "MaxHP", "RatioHP", out float fill);
                    NumberBar(p, 0, HpFill, fill, hp, 0, new Color(0.65f, 0.1f, 0.08f), DarkRedTint);
                    nameBoxY = BarHeight + 1;
                    // OpenVCO (docs/npc-names.md, not 0.70): an NPC's title ("Skill Tutor") under his personal name, a size
                    // smaller in the profession line's cream, on its own half-black box between the name and the HP bar
                    string sub = e.Category == EntityCategory.Npc ? TitleLine(e, name) : "";
                    if (sub.Length > 0)
                    {
                        p.Info.enabled = p.InfoBack.enabled = true;
                        p.Info.text = sub;
                        Place(p.InfoBack, 0, nameBoxY, Mathf.Ceil(p.Info.preferredWidth) + 2f * AltNameBoxPad, AltTitleBoxHeight);
                        Place(p.Info, 0, nameBoxY, 240, AltTitleBoxHeight);
                        nameBoxY += AltTitleBoxHeight;
                    }
                    nameBoxH = AltNameBoxHeight;
                    nameBoxPad = AltNameBoxPad;
                    Place(p.Name, 0, nameBoxY, 240, nameBoxH);
                    top = nameBoxY + nameBoxH;
                    break;
                }
                default: // NPC ship
                {
                    // "no alt sea bbo.jpg" / "alt sea bbo.jpg": hull (red), sail (white) and sailors (teal) stacked, each with its
                    // count; the ship's name in white above them only with Alt or under the mouse
                    p.Back.enabled = false;
                    string hull = Count(e, "S/HP", "S/MaxHP", "RatioShipHP", out float hullFill);
                    if (e.Int("S/MaxHP") <= 0) hullFill = Mathf.Clamp01(e.Int("RatioShipHP", e.Int("RatioHP", 100)) / 100f);
                    string sail = Count(e, "S/SailHP", "S/MaxSailHP", "RatioSailHP", out float sailFill);
                    string crew = Count(e, "NumSailor", "NumSailorMax", "RatioSailorHP", out float crewFill);
                    NumberBar(p, 0, HullFill, hullFill, hull, 2 * BarPitch, new Color(0.65f, 0.1f, 0.08f), DarkRedTint);
                    NumberBar(p, 1, SailFill, sailFill, sail, BarPitch, new Color(0.9f, 0.9f, 0.9f), Color.white, true);
                    NumberBar(p, 2, CrewFill, crewFill, crew, 0, new Color(0.15f, 0.6f, 0.6f), Color.white);
                    p.Name.enabled = hovered;
                    p.Name.text = name;
                    top = 2 * BarPitch + BarHeight;
                    if (hovered)
                    {
                        // the name on the half-black box right over the hull bar
                        nameBoxY = top + 1;
                        nameBoxH = AltNameBoxHeight;
                        nameBoxPad = AltNameBoxPad;
                        Place(p.Name, 0, nameBoxY, 260, nameBoxH);
                        top = nameBoxY + nameBoxH;
                    }
                    break;
                }
            }
            p.NameBack.enabled = nameBoxY >= 0;
            if (nameBoxY >= 0) Place(p.NameBack, 0, nameBoxY, Mathf.Ceil(p.Name.preferredWidth) + 2f * nameBoxPad, nameBoxH);
            // the marker swaps its two crops every 3 frame steps of the animation table (~0.1 s at the 30 Hz UI tick)
            p.Marker.enabled = marked;
            if (marked)
            {
                int fi = (int)(Time.unscaledTime / 0.1f) % 2;
                var frame = MarkerFrame(fi);
                p.Marker.sprite = frame;
                p.Marker.color = frame != null ? Color.white : new Color(1f, 0.85f, 0.2f, 0.9f);
                // frame 1 (rows 11-50) is 6 rows taller above and 4 below frame 0 (rows 17-46): draw it 39 high and
                // 4 px lower so texture row 46 sits on the same line in both frames (squeezing it made the arrow pulse)
                if (fi == 0) Place(p.Marker, 0, top + 5, 32, 29);
                else Place(p.Marker, 0, top + 1, 32, 39);
            }
        }

        static void Bar(Image img, Sprite s, float fill, float x, float y, float w, float h, Color fallback)
        {
            img.sprite = s;
            img.color = s != null ? Color.white : fallback;
            img.type = s != null ? Image.Type.Filled : Image.Type.Simple;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillAmount = fill;
            Place(img, x, y, w, h);
            if (s == null) { var rt = img.rectTransform; rt.pivot = new Vector2(0f, 0f); rt.anchoredPosition = new Vector2(x - w / 2f, y); rt.sizeDelta = new Vector2(w * fill, h); }
        }

        /// <summary>The gathering plates placed this frame (name, screen point): with Alt, every tree of a timber felling
        /// district, ore heap and plant carries its district's or plant's name, and trees standing close together drew the
        /// same "Timber Felling District" plate on top of itself (owner rc10, London City: three times). A plate with the
        /// same name as one already placed within PickupMergeX x PickupMergeY reference pixels is left out; the hovered or
        /// selected one always shows. NPC plates of one name (patrol pairs) are merged the same way.</summary>
        readonly List<(string Name, Vector2 At)> _pickupNames = new List<(string, Vector2)>();
        const float PickupMergeX = 110f, PickupMergeY = 18f;

        /// <summary>NPC plates placed this frame with Alt (reference pixels): a plate that would land on one of them moves up
        /// a row, so a patrol pair of two names ("Guard" and "Soldier", Hamburg City) reads as two plates, not one smudge.</summary>
        readonly List<Vector2> _npcPlates = new List<Vector2>();
        const float NpcStackX = 100f, NpcStackY = 24f;

        Vector2 Unstacked(Vector2 at)
        {
            for (int guard = 0; guard < 6; guard++)
            {
                bool hit = false;
                foreach (var p in _npcPlates)
                    if (Mathf.Abs(p.x - at.x) < NpcStackX && Mathf.Abs(p.y - at.y) < NpcStackY) { hit = true; break; }
                if (!hit) break;
                at.y += NpcStackY;
            }
            _npcPlates.Add(at);
            return at;
        }

        bool SameNameNear(string name, Vector3 sp, float scale)
        {
            var at = new Vector2(sp.x * scale, sp.y * scale);
            foreach (var (n, p) in _pickupNames)
                if (n == name && Mathf.Abs(p.x - at.x) < PickupMergeX && Mathf.Abs(p.y - at.y) < PickupMergeY) return true;
            _pickupNames.Add((name, at));
            return false;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            var wc = WorldController.Instance;
            var ui = GameUi.Instance;
            bool show = cam != null && wc != null && ui != null && ui.Screen is HudScreen && !GameFlow.DevGui && !VcoUi.HudHidden;
            _canvas.enabled = show;
            int used = 0;
            Shown.Clear();
            _pickupNames.Clear();
            _npcPlates.Clear();
            float scale = _root.rect.height > 0 ? _root.rect.height / Screen.height : 1f;
            bool names = ClientConfig.Current.ShowPlayerNames;
            if (show)
            {
                var hovered = WorldController.Hovered;
                int target = ui.TargetId;
                // Alt held: every name tab at once, as if each were hovered (players, NPCs, monsters, wild plants and ore).
                // Not a 0.70 key (hotkey.ini / Suspend.ini bind Alt only with X, T and 1-5): BBO's, kept since it is only a
                // view (tester rc8 "Alt key shows names")
                bool all = ForceAll || VcoInput.Alt(Keyboard.current) && !VcoUi.Typing;
                foreach (var view in wc.Views.Values)
                {
                    // no plate while the model is still loading (nothing is drawn there yet)
                    if (view == null || view.Entity == null || !view.Loaded) continue;
                    var e = view.Entity;
                    bool player = e.Category == EntityCategory.Player || e.Category == EntityCategory.Self;
                    bool hover = hovered == view || all;
                    PlateKind kind;
                    if (view.IsShip)
                    {
                        if (player) { if (!names && !hover) continue; kind = PlateKind.PlayerShip; }
                        else if (hover || e.Id == target) kind = PlateKind.NpcShip;
                        else continue;
                        if (e.Int("Dead") != 0) continue;
                    }
                    // with the names option off a player still gets the ribbon while hovered or targeted (the 0.70 client: hover
                    // over a stall owner shows the name ribbon and the stall's title, AUDIT 104)
                    else if (player) { if (!names && !hover && e.Id != target) continue; kind = PlateKind.Ribbon; }
                    // gathering objects and crops (MouseShape.ini SelectState 8 ore, 9 timber, 10 field, 12 pick-up): the name
                    // on a dark box while hovered, no HP bar
                    else if ((hover || e.Id == target) && e.Category == EntityCategory.Npc && IsPickup(e)) kind = PlateKind.Pickup;
                    else if ((hover || e.Id == target) && e.Category == EntityCategory.Goods) kind = PlateKind.Pickup;
                    // NPCs and monsters: name and HP bar while hovered or selected
                    else if ((hover || e.Id == target) && (e.Category == EntityCategory.Npc || e.Category == EntityCategory.Monster)) kind = PlateKind.Hover;
                    else continue;
                    // an NPC by his personal name (the server's PersonalName, docs/npc-names.md), else his 0.70 name
                    string name = kind == PlateKind.PlayerShip ? ShipName(e) : e.Category == EntityCategory.Npc ? e.Shown : e.Category == EntityCategory.Goods ? GroundName(e) : e.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    var sp = cam.WorldToScreenPoint(view.transform.position + Vector3.up * view.LabelHeight);
                    if (sp.z < 0 || sp.z > (view.IsShip ? 600 : 70)) continue;
                    // the same for NPCs of one name standing close (a guard patrol pair walks 1.6 m apart and drew two "Guard"
                    // plates on top of each other, London City gate 890161/890162); monsters keep theirs (their HP differ)
                    if ((kind == PlateKind.Pickup || kind == PlateKind.Hover && e.Category == EntityCategory.Npc)
                        && hovered != view && e.Id != target && SameNameNear(kind + ":" + name, sp, scale)) continue;
                    if (used >= _plates.Count) _plates.Add(MakePlate());
                    var p = _plates[used++];
                    Layout(p, kind, e, name, e.Id == target && target != 0, hover, hovered == view);
                    Shown.Add(kind + ":" + name + " @" + p.Root.anchoredPosition);
                    var at = new Vector2(Mathf.Round(sp.x * scale), Mathf.Round(sp.y * scale) + 4);
                    if (kind == PlateKind.Hover && e.Category == EntityCategory.Npc && hovered != view && e.Id != target) at = Unstacked(at);
                    p.Root.anchoredPosition = at;
                }
            }
            for (int i = used; i < _plates.Count; i++) if (_plates[i].Root.gameObject.activeSelf) _plates[i].Root.gameObject.SetActive(false);
            // speech bubbles
            for (int i = _bubbles.Count - 1; i >= 0; i--)
            {
                var b = _bubbles[i];
                if (!show || Time.time > b.Until) { b.Box.gameObject.SetActive(false); if (Time.time > b.Until) { Object.Destroy(b.Box.gameObject); _bubbles.RemoveAt(i); } continue; }
                EntityView view = b.Speaker != 0 ? wc.ViewOf(b.Speaker) : null;
                if (view == null) foreach (var v in wc.Views.Values) if (v != null && v.Entity != null && v.Entity.Name == b.Name) { view = v; break; }
                if (view == null) { b.Box.gameObject.SetActive(false); continue; }
                var sp = cam.WorldToScreenPoint(view.transform.position + Vector3.up * (view.LabelHeight + 0.15f));
                bool on = sp.z > 0 && sp.z < (view.IsShip ? 400 : 60);
                b.Box.gameObject.SetActive(on);
                b.Box.anchoredPosition = new Vector2(sp.x * scale, sp.y * scale + 10);
            }
            for (int i = _floaters.Count - 1; i >= 0; i--)
                if (Time.time - _floaters[i].Born > FloatSeconds || !show) Retire(_floaters[i]);
            // new texts in arrival order, each placed against the ones already up
            for (int i = 0; i < _floaters.Count; i++)
                if (!_floaters[i].Fixed) { var before = _floaters[i]; PlaceFloater(before, cam, scale); i = _floaters.IndexOf(before); }
            for (int i = _floaters.Count - 1; i >= 0; i--)
            {
                var f = _floaters[i];
                var sp = f.Screen;
                // as the name plates: nothing for fights beyond 70 m
                bool visible = sp.z > 0 && sp.z < 70f;
                int step = FloaterStep(f);
                var c = f.Color;
                c.a = Mathf.Clamp01(1f - step * FloatAlphaStep);
                var at = new Vector2(sp.x * scale, sp.y * scale + f.Lift + step * FloatRiseStep);
                if (f.Bitmap != null)
                {
                    f.Bitmap.gameObject.SetActive(visible);
                    f.Bitmap.Color = c;
                    // Keep the drawn and collision-tested left edges identical throughout the rise.
                    var origin = FloaterAt(f, scale, step);
                    ((RectTransform)f.Bitmap.transform).anchoredPosition = new Vector2(Mathf.Round(origin.x), Mathf.Round(origin.y + 26f));
                }
                else
                {
                    f.Text.enabled = visible;
                    f.Text.color = c;
                    f.Text.rectTransform.anchoredPosition = at;
                }
            }
        }
    }

    /// <summary>Entry point for speech bubbles (see <see cref="WorldLabels"/>).</summary>
    public static class ChatBubbles
    {
        public static void Say(int speakerId, string speaker, string text) => WorldLabels.Say(speakerId, speaker, text);
    }
}

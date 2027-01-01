using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Character Property (Ctrl+C), the audited 2007 layout: a navy window docked on top of the bag at the right edge
    /// (together they are the original's one window, x 685..1022, y 137..625), title "Character Property" and the red X,
    /// tabs Basic / Skill / Society on the right. The left half is the paper doll: the player's 3D model (idle, slowly
    /// turning) between the eight equipment cells (interface_main.ini [Role] RoleEquip0-7 pictures; view 4). Basic lists
    /// HP, SP, Attack, Defense, Accuracy, Dodging R. and Load with icons; Skill is a 3-column grid of truncated skill names
    /// with levels, "Special Skill Point" and four special-skill cells; Society shows nation, reputation, rank, notoriety,
    /// title and "Amity with other countries". Drag a bag item onto a cell to equip it, right-click a worn item to take it off.
    /// </summary>
    public sealed class CharacterPanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        protected override bool SharesSlotWith(UiPanel other) => other is InventoryPanel;
        public const float Width = 349, Height = 300;
        enum Tab { Basic, Skill, Society }

        readonly List<ItemSlot> _equip = new List<ItemSlot>();
        readonly List<Text> _values = new List<Text>();
        readonly List<Text> _skillCells = new List<Text>();
        RectTransform[] _pages = new RectTransform[3];
        Image[] _tabs = new Image[3];
        Tab _tab;
        Text _specialPoints, _nation, _reputation, _rank, _notoriety, _title;
        RawImage _doll;
        PaperDoll _dollRig;

        public void Init()
        {
            Ui.Items += v => { if (IsOpen && v.Id == ViewId.Equipped) Refresh(); };
            Ui.Stats += _ => { if (IsOpen) Refresh(); };
            Ui.Table += t => { if (IsOpen && (t.Name == "Skill" || t.Name == "SkillAdv" || t.Name == "UniqueSkill" || t.Name == "CountryAmity")) Refresh(); };
            // the title list is made when it opens: one that is open shows the old titles
            Ui.Table += t => { if (IsOpen && t.Name == "TitleList") ScriptUi.CloseDropDown(); };
        }

        static Sprite P1(int l, int t, int r, int b) => VcoUi.Sprites.Sub("part001", l, t, r, b);
        static Sprite P3(int l, int t, int r, int b) => VcoUi.Sprites.Sub("part003", l, t, r, b);

        /// <summary>0.70: the role.tga sheet (draw.ini [Other_00000251_Other_00000262], role.tga 163,3-511,327).</summary>
        const string SheetDraw = "Other_00000251_Other_00000262";
        bool _v070;

        protected override VcoWindow Build()
        {
            var sheet = VcoUi.Sprites.Draw(SheetDraw);
            _v070 = sheet != null;
            return _v070 ? Build070(sheet) : BuildLegacy();
        }

        VcoWindow BuildLegacy()
        {
            var w = UiKit.Panel("characterSheet", null, Width, Height, 685, 137, false);
            var t = UiKit.Label(w.transform, 0, 4, Width, 18, "Character Property", 14, UiStyle.Gold, TextAnchor.UpperCenter, "lblTitle");
            t.fontStyle = FontStyle.Bold;
            UiKit.IconButton(w.transform, Width - 25, 2, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            UiKit.Image(w.transform, "rule", 4, 24, Width - 8, 2, UiStyle.White, new Color(0.75f, 0.6f, 0.3f, 0.8f));

            // tabs (right half, like the original)
            string[] names = { "Basic", "Skill", "Society" };
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                var b = UiKit.Button(w.transform, 150 + i * 65, 28, 62, 17, names[i], () => { _tab = (Tab)tab; ShowTab(); }, "tab" + i);
                _tabs[i] = b.GetComponent<Image>();
                var label = b.GetComponentInChildren<Text>();
                if (label != null) { label.fontSize = 11; FitText.Apply(label, 58); }
            }

            BuildDoll(w.transform);
            for (int i = 0; i < 3; i++) _pages[i] = UiKit.Node(w.transform, "page" + i, 150, 48, 196, 248);
            BuildBasic(_pages[0]);
            BuildSkill(_pages[1]);
            BuildSociety(_pages[2]);
            ShowTab();
            return w;
        }

        void ShowTab()
        {
            if (_v070) { ShowTab070(); return; }
            for (int i = 0; i < 3; i++)
            {
                if (_pages[i] != null) _pages[i].gameObject.SetActive(i == (int)_tab);
                if (_tabs[i] != null) _tabs[i].color = i == (int)_tab ? new Color(1f, 0.85f, 0.45f) : new Color(0.55f, 0.55f, 0.6f);
            }
        }


        // ==== 0.70 Character Property (wn_3dwnd DlgRole builder, dialogbox.cpp; RE of 0.70 wn_3dwnd.dll 100b2bd0) ==========
        //
        // One 349 x 530 window (draw Other_00000251_Other_00000813) docked right above the control panel (675, 96): the
        // role.tga sheet (348 x 324) over the bag page (roleshipcommon goods art, y 324; InventoryPanel draws it).
        // Sheet coordinates (all from the binary or interface_main.ini [Role]):
        //   model box Other_00000348_Other_00000349 142 x 270 at (12, 45); btn_changeModel / btn_normalizeModel (49, 4) in it;
        //     RoleEquip0-10 cells at their ini x, y inside the model box
        //   tabs Other_00000254_Other_00000347 (part3 61 x 19) at (156 / 221 / 286, 47): CommonUse 12-14 Basic / Skill / Society
        //   rules Other_00000251_Other_00000471 (157, 63), Other_00000251_Other_00000472 (154, 49)
        //   Basic: RoleAttrib0-15, roleattribbottom boxes 90 x RoleAttrib.h: 0-6 at (x, y + i h), 7-11 at (255, y + (i - 5) h),
        //     12-13 at (x, y + (i - 5) h + 6), 14-15 at (255, ...); photo (2, 6), caption ST12 (23, 10) 36 wide, value at
        //     36 + 20; JobType0-4 picture (92 x 46) at (255, 68) for WorkType 1-5
        //   Skill: Skill0-23 cells (skilltable) at Skill.x + (i % 3) w, Skill.y + (i / 3) h; name (4, 7) 32 wide, level
        //     (36, 6) colour 250,255,127; Vertical_Line (219, 68) / (281, 69); rule Other_00000251_Other_00001265 (158, 245);
        //     DlgRole 3 "Special Skill Point" (209, 250). OpenVCO: the real skills in two columns, names whole (Measure070)
        //   Society: RoleWorldAttrib0-3 photo (x, y), back (x + RoleWorldAttrib.w, y + 1) with caption (6, 10) and value
        //     (46, 10) (6 without caption); title photo (157, 169) and title box (190, 169); DlgRole 0 "Amity with other
        //     countries" (160, 209) over the RoleCity list
        const float SheetW = 348, SheetH = 324, BoxX = 12, BoxY = 45;
        /// <summary>"Change Clothes" inside the model box's coordinates: x as 0.70, raised into the title band (sheet y 27).</summary>
        const float ChangeX = 49, ChangeY = 27 - BoxY;
        internal static readonly Color32 TitleColor = new Color32(236, 200, 96, 255);
        static readonly Color32 TabText = new Color32(232, 224, 200, 255);
        static readonly Color32 SkillLevelColor = new Color32(250, 255, 127, 255);
        readonly Image[] _tabImages = new Image[3];
        Sprite _tabOn, _tabOff;
        Image _jobType;
        readonly List<(Text Name, Text Level)> _skills070 = new List<(Text, Text)>();
        readonly List<string> _skillKeys070 = new List<string>();
        readonly List<(string Expr, Text Value)> _world = new List<(string, Text)>();
        Text _titleValue;
        RectTransform _amity;
        RectTransform _dockedBag;
        Vector2 _bagAnchorMin, _bagAnchorMax, _bagPivot, _bagPosition;
        Vector3 _bagScale;

        static Sprite D(string name) => string.IsNullOrEmpty(name) ? null : VcoUi.Sprites.Draw(name.Trim());

        static Image Art(Transform parent, string draw, float x, float y, string name = null)
        {
            var s = D(draw);
            if (s == null) return null;
            return UiKit.Image(parent, name ?? draw, x, y, PaintedCaptions.Size(s).x, PaintedCaptions.Size(s).y, s, Color.white);
        }

        static string Common(int i, string fallback)
        {
            string v = UiText.IniOf("numtostring.ini")?.GetSection("CommonUse")?.Get(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.IsNullOrEmpty(v) ? fallback : UiText.Readable(v.Replace('\u0003', ' ').Trim());
        }

        static string RoleText(int i, string fallback)
        {
            string v = UiText.IniOf("numtostring.ini")?.GetSection("DlgRole")?.Get(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.IsNullOrEmpty(v) ? fallback : UiText.Readable(v.Replace('\u0003', ' ').Trim());
        }

        static float RoleNum(Formats.Ini.IniSection s, string key, float fallback)
        {
            string v = s?.Get(key);
            if (string.IsNullOrEmpty(v)) return fallback;
            v = v.Trim();
            int n = 0;
            while (n < v.Length && (char.IsDigit(v[n]) || v[n] == '-' || v[n] == '.')) n++;
            return n > 0 && float.TryParse(v.Substring(0, n), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : fallback;
        }

        static Color RoleColor(string argb, Color fallback)
        {
            var p = (argb ?? "").Split(',');
            if (p.Length < 4) return fallback;
            if (!byte.TryParse(p[0].Trim(), out byte a) || !byte.TryParse(p[1].Trim(), out byte r) || !byte.TryParse(p[2].Trim(), out byte g) || !byte.TryParse(p[3].Trim(), out byte b)) return fallback;
            return new Color32(r, g, b, a == 0 ? (byte)255 : a);
        }

        /// <summary>An ST12 label with the original's cut ("Defen..") at width w.</summary>
        static Text Cap(Transform parent, float x, float y, float w, string text, Color color, string name)
        {
            var l = UiKit.Label(parent, x, y, w + 24, 14, text, 12, color, TextAnchor.UpperLeft, name);
            l.horizontalOverflow = HorizontalWrapMode.Overflow;
            FitText.Apply(l, w);
            return l;
        }

        // ---- widths: the 0.70 sheet cut captions to 36 px ("Defen..", "Dama.."); OpenVCO shows them whole -----------------
        //
        // Every caption, skill name and society caption is measured in the window font (ST12) when the sheet is built. The
        // right column (Basic / Skill / Society pages) grows by _wide pixels when they need more than the 0.70 sheet's 348;
        // the sheet art is then drawn in three pieces with a plain band of it repeated in the middle (no rope hangers in it),
        // and the window docks with its right edge on the bag's right edge (it reaches further left than the bag).
        // Basic: captions wider than the widest left-column caption are set in two lines ("Critical Strike / Resist").

        float _wide;
        float W070 => SheetW + _wide;
        float _colL = 90, _colR = 90, _capL = 33, _capR = 33;
        // Skill: the 17 real skills of [Role] Skill0-23 (the "Repair" placeholders are left out). The 0.70 grid is three 62 px
        // columns filled row by row (Skill.w 62: Skill0 Voyage | Skill1 Bare-handed | Skill2 Timber-felling, Skill3 Sea
        // Battle | ...), which makes three groups read top to bottom: Voyage, Sea Battle, Eloquence; the fighting skills and
        // Medicine; the gathering and making skills. It cut "Bare-handed Fighting" to "Bare..", so the whole names sit in two
        // columns: the left one holds the first two 0.70 columns one after the other, the right one the third, each in the
        // 0.70 order (Cod rc8: "Skills are not in order"; the earlier layout poured the row-by-row list down two columns and
        // mixed the groups).
        readonly List<string> _skillOrder = new List<string>();
        int _skillRows = 8, _skillLeft = 8;
        readonly float[] _skillColW = { 62, 62 }, _skillName = { 32, 32 };
        readonly Dictionary<int, string> _basicCaption = new Dictionary<int, string>();
        readonly float[] _worldCap = new float[4];

        /// <summary>The width of s in the window font at size (a throw-away label of the sheet: Text.preferredWidth).</summary>
        static float TextWidth(Transform parent, string s, int size = 12)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            var t = UiKit.Label(parent, 0, 0, 10, 14, Core.Loc.Tr(s), size, Color.clear, TextAnchor.UpperLeft, "measure");
            float w = t.preferredWidth;
            t.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(t.gameObject);
            return Mathf.Ceil(w);
        }

        /// <summary>The narrowest way to set a caption in at most two lines (split at a space).</summary>
        static (float Width, string Text) TwoLines(Transform parent, string caption)
        {
            var best = (TextWidth(parent, caption), caption);
            for (int i = caption.IndexOf(' '); i > 0; i = caption.IndexOf(' ', i + 1))
            {
                string a = caption.Substring(0, i).TrimEnd(), b = caption.Substring(i + 1).TrimStart();
                float w = Mathf.Max(TextWidth(parent, a), TextWidth(parent, b));
                if (w < best.Item1) best = (w, a + "\n" + b);
            }
            return best;
        }

        static bool LeftColumn(int i) => i < 7 || i == 12 || i == 13;

        static string BasicCaption(Formats.Ini.IniSection role, int i) =>
            Core.Loc.Tr(UiText.Readable((role?.Get("RoleAttrib" + i + ".Caption") ?? "").Replace('\u0003', ' ').Trim()));

        static readonly string[] WorldValueSample = { "", "8888888", "888", "8888" };

        /// <summary>Measures the three pages and sets the column widths and _wide (see above).</summary>
        void Measure070(Transform w)
        {
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            // Basic: left column one line; right column one line, or two when wider than the left column's widest caption
            float valL = TextWidth(w, "8888"), valR = TextWidth(w, "888");
            float capL = 33, capR = 33;
            var right = new List<int>();
            for (int i = 0; i < 16; i++)
            {
                if (string.IsNullOrEmpty(role?.Get("RoleAttrib" + i + ".attrib"))) break;
                string c = BasicCaption(role, i);
                _basicCaption[i] = c;
                if (LeftColumn(i)) capL = Mathf.Max(capL, TextWidth(w, c));
                else right.Add(i);
            }
            foreach (int i in right)
            {
                string c = _basicCaption[i];
                float single = TextWidth(w, c);
                if (single > capL)
                {
                    var two = TwoLines(w, c);
                    if (two.Width < single) { _basicCaption[i] = two.Text; single = two.Width; }
                }
                capR = Mathf.Max(capR, single);
            }
            _capL = capL; _capR = capR;
            _colL = Mathf.Max(90, 23 + capL + 4 + valL + 3);
            _colR = Mathf.Max(90, 23 + capR + 4 + valR + 3);
            float basicNeed = 160 + _colL + 5 + _colR + 3;

            // Skill: two columns of name + level
            _skillOrder.Clear();
            int columns = Mathf.Max(1, Mathf.RoundToInt((SheetW - RoleNum(role, "Skill.x", 160)) / Mathf.Max(1f, RoleNum(role, "Skill.w", 62))));
            var grid = new List<string>[columns];
            for (int c = 0; c < columns; c++) grid[c] = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                string key = role?.Get("Skill" + i)?.Trim() ?? "";
                if (key.StartsWith("SKILL_", System.StringComparison.Ordinal)) grid[i % columns].Add(key);
            }
            for (int c = 0; c < columns; c++) _skillOrder.AddRange(grid[c]);
            _skillLeft = 0;
            for (int c = 0; c < Mathf.Max(1, columns - 1); c++) _skillLeft += grid[c].Count;
            _skillRows = Mathf.Max(1, Mathf.Max(_skillLeft, _skillOrder.Count - _skillLeft));
            float lvW = TextWidth(w, "888");
            for (int c = 0; c < 2; c++)
            {
                float name = 32;
                for (int j = c == 0 ? 0 : _skillLeft; j < (c == 0 ? _skillLeft : _skillOrder.Count); j++) name = Mathf.Max(name, TextWidth(w, UiText.Skill(_skillOrder[j])));
                _skillName[c] = name;
                _skillColW[c] = Mathf.Max(62, 4 + name + 7 + lvW + 4);
            }
            float skillNeed = 160 + _skillColW[0] + _skillColW[1] + 2;

            // Society: caption + value in the socitybuttom box (150) and the notoriety box beside the rank
            float socNeed = 0;
            for (int i = 0; i < 4; i++)
            {
                string c = UiText.Readable((role?.Get("RoleWorldAttrib" + i + ".Caption") ?? "").Replace('\u0003', ' ').Trim());
                _worldCap[i] = TextWidth(w, c);
            }
            socNeed = Mathf.Max(190 + Mathf.Max(6 + _worldCap[0] + 4 + 72, 6 + _worldCap[1] + 4 + TextWidth(w, WorldValueSample[1])) + 6,
                                283 + 6 + _worldCap[3] + 4 + TextWidth(w, WorldValueSample[3]) + 6);
            _wide = Mathf.Max(0, Mathf.Ceil(Mathf.Max(basicNeed, Mathf.Max(skillNeed, socNeed)) - SheetW));
            Debug.Log($"[OpenVCO.UI] character sheet widths: basic {basicNeed} (left {_colL}, right {_colR}), skill {skillNeed} ({_skillColW[0]} + {_skillColW[1]}), society {socNeed}: +{_wide}");
        }

        /// <summary>The 0.70 sheet's width (348 + _wide), measured first when the sheet has not been built yet. Ship Property takes
        /// the same width, so the two windows match when they stand side by side (as BBO's Ship's Attributes and Stats do).</summary>
        public float SheetWidth070()
        {
            if (Window == null && VcoUi.Canvas != null)
            {
                var probe = new GameObject("measure", typeof(RectTransform));
                probe.transform.SetParent(VcoUi.Canvas.transform, false);
                try { Measure070(probe.transform); }
                finally { UnityEngine.Object.Destroy(probe); }
            }
            return W070;
        }

        /// <summary>The role.tga sheet, widened by _wide: up to x 215, a repeated plain band (215..295), the rest shifted.</summary>
        void SheetArt(Transform w, Sprite sheet)
        {
            if (_wide <= 0) { UiKit.Image(w, "sheet", 0, 0, SheetW, SheetH, sheet, Color.white); return; }
            const float cut = 215, band = 80;
            SheetPiece(w, sheet, 0, cut, 0, "sheet");
            float x = cut, left = _wide;
            for (int n = 0; left > 0.01f; n++)
            {
                float pw = Mathf.Min(band, left);
                SheetPiece(w, sheet, cut, cut + pw, x, "sheetBand" + n);
                x += pw;
                left -= pw;
            }
            SheetPiece(w, sheet, cut, SheetW, cut + _wide, "sheetRight");
        }

        static void SheetPiece(Transform w, Sprite sheet, float from, float to, float at, string name)
        {
            var r = sheet.textureRect;
            float k = r.width / SheetW; // HD sheets are larger than 348
            var s = Sprite.Create(sheet.texture, new Rect(r.x + from * k, r.y, (to - from) * k, r.height), new Vector2(0, 1), sheet.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            UiKit.Image(w, name, at, 0, to - from, SheetH, s, Color.white);
        }

        /// <summary>A copy of a box sprite that stretches without blurring its frame (sliced, 3 px border).</summary>
        static Sprite Sliced(Sprite s)
        {
            if (s == null || s.border.sqrMagnitude > 0) return s;
            float b = Mathf.Min(3, Mathf.Floor(Mathf.Min(s.rect.width, s.rect.height) / 3));
            return Sprite.Create(s.texture, s.textureRect, new Vector2(0, 1), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>A draw.ini picture at its own size, wider by extra.</summary>
        static Image ArtWide(Transform parent, string draw, float x, float y, float extra, string name)
        {
            var s = D(draw);
            if (s == null) return null;
            return UiKit.Image(parent, name ?? draw, x, y, s.rect.width + extra, s.rect.height, extra > 0 ? Sliced(s) : s, Color.white);
        }

        VcoWindow Build070(Sprite sheet)
        {
            var w = UiKit.Panel("characterSheet", null, SheetW, SheetH, 675, 96, false);
            Measure070(w.transform);
            var wrt = (RectTransform)w.transform;
            wrt.anchorMin = wrt.anchorMax = wrt.pivot = Vector2.one;
            wrt.anchoredPosition = new Vector2(-1, -110); // leave the top-right HP and SP bars clear
            wrt.sizeDelta = new Vector2(W070, SheetH);
            var own = w.GetComponent<Image>();
            if (own != null) own.color = new Color(0, 0, 0, 0.001f); // the art is the frame; keep the window hit area
            SheetArt(w.transform, sheet);
            // title band of the sheet (y 26..48): "Stats" as the 0.70 capture (91-v070-visual/11-outfits)
            var t = UiKit.Label(w.transform, 0, 29, W070, 18, "Stats", 14, TitleColor, TextAnchor.UpperCenter, "lblTitle");
            t.fontStyle = FontStyle.Italic;
            var close = UiKit.IconButton(w.transform, W070 - 25, 26, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            var over = VcoUi.Sprites.Draw("BTN_INTO_CLOSEWINDOW");
            if (over != null) { close.transition = Selectable.Transition.SpriteSwap; close.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = VcoUi.Sprites.Draw("BTN_ENABLE_CLOSEWINDOW") ?? over }; }
            w.Add("btnClose", (RectTransform)close.transform);

            BuildDoll070(w.transform);

            // the tab strip of the right column and its rules
            ArtWide(w.transform, "Other_00000427_Other_00000428300X2", 157, 63, _wide, "Other_00000251_Other_00000471");
            Art(w.transform, "Other_00000427_Other_000004282X257", 154, 49, "Other_00000251_Other_00000472");
            _tabOff = D("Other_00000254_Other_00000404");
            _tabOn = D("Other_00000254_Other_00000405") ?? _tabOff;
            string[] caps = { Common(12, "Basic"), Common(13, "Skill"), Common(14, "Society") };
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                var b = UiKit.IconButton(w.transform, 156 + i * 65, 47, 61, 19, _tabOff ?? UiStyle.White, () => { _tab = (Tab)tab; ShowTab(); }, "tab" + i);
                b.transition = Selectable.Transition.None;
                _tabImages[i] = b.GetComponent<Image>();
                var l = UiKit.Label(b.transform, 0, 2, 61, 15, caps[i], 12, TabText, TextAnchor.MiddleCenter, "caption");
                l.raycastTarget = false;
                FitText.Apply(l, 58);
            }

            for (int i = 0; i < 3; i++) _pages[i] = UiKit.Node(w.transform, "page" + i, 0, 0, W070, SheetH);
            BuildBasic070(_pages[0]);
            BuildSkill070(_pages[1]);
            BuildSociety070(_pages[2]);
            ShowTab();
            return w;
        }

        void BuildDoll070(Transform w)
        {
            var box = UiKit.Node(w, "Other_00000348_Other_00000349", BoxX, BoxY, 142, 270);
            _doll = new GameObject("model", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var drt = (RectTransform)_doll.transform;
            drt.SetParent(box, false);
            drt.anchorMin = drt.anchorMax = new Vector2(0, 1);
            drt.pivot = new Vector2(0, 1);
            drt.anchoredPosition = Vector2.zero;
            drt.sizeDelta = new Vector2(142, 270);
            // the model faces the player and turns only while it is dragged with the left button (0.70 has no turn buttons)
            _doll.raycastTarget = true;
            _doll.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_doll.gameObject, deg => { if (_dollRig != null) _dollRig.Turn(deg); });

            // "Change Clothes" (btn_changeModel, changecloth.tga) and its pair btn_normalizeModel at (49, 4) in 0.70, over the
            // model's head; OpenVCO puts them in the title band above the box (sheet y 26..47, left of the centred title), so
            // the hat is never under them. The doll shows the
            // ChangeSuite outfit or the worn clothes; OpenVCO has no separate outfit look, so the pair only swaps
            var change = D("btn_changeModel");
            var normal = D("btn_normalizeModel");
            if (change != null)
            {
                Button bc = null, bn = null;
                bc = UiKit.IconButton(box, ChangeX, ChangeY, PaintedCaptions.Size(change).x, PaintedCaptions.Size(change).y, change, () => { bc.gameObject.SetActive(false); if (bn != null) bn.gameObject.SetActive(true); }, "btn_changeModel");
                if (normal != null)
                {
                    bn = UiKit.IconButton(box, ChangeX, ChangeY, PaintedCaptions.Size(normal).x, PaintedCaptions.Size(normal).y, normal, () => { bn.gameObject.SetActive(false); bc.gameObject.SetActive(true); }, "btn_normalizeModel");
                    bn.gameObject.SetActive(false);
                }
            }

            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            for (int i = 0; i < 16; i++)
            {
                string draw = role?.Get("RoleEquip" + Picture(i))?.Trim();
                if (string.IsNullOrEmpty(draw)) break;
                int at = Place(role, i);
                float x = RoleNum(role, "RoleEquip" + at + ".x", 3), y = RoleNum(role, "RoleEquip" + at + ".y", 12);
                var pic = UiKit.RimOf(D(draw));
                // the rim starts one line inside the 0.70 pictures
                var cell = UiKit.Slot(box, x + 1, y + 1, SlotFit.Rim, true, "RoleEquip" + i);
                if (pic != null) { cell.Frame.sprite = pic; cell.Frame.type = Image.Type.Simple; cell.Frame.color = Color.white; }
                WireEquip(cell, i);
            }
        }


        /// <summary>The off hand lies opposite the weapon and wears the weapon cell's picture; the second badge cell, which 0.70 has
        /// there, takes the place of the unused one it was drawn on (RoleEquip9, "belief"). Server cells stay as they are.</summary>
        static int Place(Formats.Ini.IniSection role, int i)
        {
            const int off = ViewId.OffHandSlot - 1, badge = off - 1;
            if (string.IsNullOrEmpty(role?.Get("RoleEquip" + off))) return i;
            return i == off ? badge : i == badge ? off : i;
        }

        static int Picture(int i) => i == ViewId.OffHandSlot - 1 ? 0 : i;

        static bool FromBag(ItemSlot source) => source.HasItem && source.View >= 1 && source.View <= 3 && UiText.Wearable(source.Payload as IDictionary<string, object>);

        GameObject _offHandLock, _swapHands;

        /// <summary>The empty off-hand cell says what goes in, or why nothing can now (a padlock then).</summary>
        void OffHandCell(ItemSlot cell)
        {
            if (_offHandLock == null)
            {
                _offHandLock = InventoryPanel.LockedMark((RectTransform)cell.transform, ((RectTransform)cell.transform).rect.width);
                foreach (var g in _offHandLock.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            }
            if (_swapHands == null)
            {
                // on the off hand's own cell, only while both hands hold a weapon
                var swap = UiKit.Button(cell.transform, ((RectTransform)cell.transform).rect.width - 20, -4, 24, 16, "<>", () => OffHand.Swap(Client), "swapHands");
                UiTooltip.Attach(swap, OffHand.SwapTip);
                _swapHands = swap.gameObject;
            }
            _swapHands.SetActive(OffHand.CanSwap);
            _offHandLock.SetActive(!cell.HasItem && OffHand.Closed() != null);
            if (!cell.HasItem) cell.Tooltip = OffHand.CellTip();
        }

        void WireEquip(ItemSlot cell, int i)
        {
            cell.View = ViewId.Equipped;
            cell.ShowDurability = true;
            cell.Index = i + 1;
            cell.RightClick = s => { if (s.HasItem) { Audio.ItemSounds.Play(s.Payload); Client?.Unequip(s.Index); } };
            cell.ClickFirst = s => ShopPanel.RepairClick(Ui, s);
            cell.LeftClick = s => ShopPanel.RepairClick(Ui, s);
            cell.DoubleClick = cell.RightClick;
            cell.Accepts = (target, source) => FromBag(source) || OffHand.Swaps(target, source);
            cell.Dropped = (target, source) =>
            {
                if (FromBag(source) || OffHand.Swaps(target, source)) OffHand.Wear(Client, target, source);
            };
            cell.DroppedOutside = s => { if (s.HasItem) Client?.Unequip(s.Index); };
            _equip.Add(cell);
            FitLight.Watch(cell);
        }

        void BuildBasic070(RectTransform p)
        {
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            float x0 = RoleNum(role, "RoleAttrib.x", 160), y0 = RoleNum(role, "RoleAttrib.y", 68), h = RoleNum(role, "RoleAttrib.h", 27);
            float xR = x0 + _colL + 5; // 0.70: 255
            var capColor = RoleColor(role?.Get("RoleAttrib.caption_color"), UiStyle.Caption);
            var valColor = RoleColor(role?.Get("RoleAttrib.value_color"), UiStyle.Value);
            var bottom = Sliced(D("roleattribbottom"));
            for (int i = 0; i < 16; i++)
            {
                string expr = role?.Get("RoleAttrib" + i + ".attrib")?.Trim();
                if (string.IsNullOrEmpty(expr)) break;
                float x, y;
                if (i < 7) { x = x0; y = y0 + i * h; }
                else if (i < 12) { x = xR; y = y0 + (i - 5) * h; }
                else if (i < 14) { x = x0; y = y0 + (i - 5) * h + 6; }
                else { x = xR; y = y0 + (i - 7) * h + 6; }
                bool left = LeftColumn(i);
                float bw = left ? _colL : _colR, cw = left ? _capL : _capR;
                var back = UiKit.Image(p, "attrib" + i, x, y, bw, h, bottom ?? UiStyle.Slot, Color.white, true);
                var photo = D(role.Get("RoleAttrib" + i + ".Photo"));
                if (photo != null) UiKit.Image(back.transform, "photo", 2, 6, photo.rect.width, photo.rect.height, photo, Color.white);
                string full = BasicCaption(role, i);
                string shown = _basicCaption.TryGetValue(i, out var s) ? s : full;
                Text cap;
                if (shown.IndexOf('\n') >= 0)
                {
                    // two lines in the 27 px box ("Critical Strike" / "Resist")
                    cap = UiKit.Label(back.transform, 23, 0, cw + 2, h, shown, 12, capColor, TextAnchor.MiddleLeft, "caption");
                    cap.lineSpacing = 0.82f;
                }
                else cap = Cap(back.transform, 23, 8, cw + 1, shown, capColor, "caption");
                cap.raycastTarget = false;
                UiTooltip.Attach(back, () => full + GearShare(expr));
                var v = UiKit.Label(back.transform, 23 + cw + 4, 8, bw - (23 + cw + 4) - 2, 14, "", 12, valColor, TextAnchor.UpperLeft, "value");
                v.horizontalOverflow = HorizontalWrapMode.Overflow;
                v.raycastTarget = false;
                _attribs.Add((expr, v));
            }
            // JobType0-4: the profession picture for WorkType 1-5 (route chosen with the profession window), top of the right column
            _jobType = UiKit.Image(p, "JobType", xR + Mathf.Max(0, (_colR - 92) / 2), 68, 92, 46, UiStyle.White, Color.white);
            _jobType.gameObject.SetActive(false);
        }

        void BuildSkill070(RectTransform p)
        {
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            float x0 = RoleNum(role, "Skill.x", 160), y0 = RoleNum(role, "Skill.y", 68), h = RoleNum(role, "Skill.h", 22);
            var cell = D("skilltable");
            var cellArt = Sliced(cell);
            float ch = cell != null ? cell.rect.height : h;
            for (int j = 0; j < _skillOrder.Count; j++)
            {
                string key = _skillOrder[j];
                int c = j < _skillLeft ? 0 : 1, r = c == 0 ? j : j - _skillLeft;
                float x = x0 + (c == 0 ? 0 : _skillColW[0]);
                var back = UiKit.Image(p, "Skill" + j, x, y0 + r * h, _skillColW[c] - 3, ch, cellArt ?? UiStyle.Slot, Color.white, true);
                string full = UiText.Skill(key);
                var name = Cap(back.transform, 4, 5, _skillName[c] + 1, full, UiStyle.Caption, "name");
                name.raycastTarget = false;
                var pick = back.gameObject.AddComponent<Button>();
                pick.targetGraphic = back;
                pick.navigation = new Navigation { mode = Navigation.Mode.None };
                pick.onClick.AddListener(() => { OpenVCO.Audio.VcoAudio.Click("SE3018"); _skillPick = key; Refresh(); });
                var lv = UiKit.Label(back.transform, 4 + _skillName[c] + 7, 4, 26, 14, "", 12, SkillLevelColor, TextAnchor.UpperLeft, "level");
                lv.raycastTarget = false;
                UiTooltip.Attach(back, () => SkillProgress(key, full));
                _skills070.Add((name, lv));
                _skillKeys070.Add(key);
            }
            float bottom = y0 + _skillRows * h;
            var line = Art(p, "Vertical_Line", x0 + _skillColW[0] - 3, y0);
            if (line != null) line.rectTransform.sizeDelta = new Vector2(line.rectTransform.sizeDelta.x, bottom - y0);
            ArtWide(p, "Other_00000251_Other_00001265", 158, bottom + 1, _wide, null);
            // the picked skill's experience (0.70 control track_skill at 210, 262: part2.tga trough 109 x 17 and blue fill 104 x 14
            // at 1, 2) and its special skills (four image_skill cells from y 284) [RE wn_3dwnd DlgRole builder 100b3516 / 100b3587]
            var trough = D("track_skill");
            float tw = trough != null ? trough.rect.width : 109, th = trough != null ? trough.rect.height : 17;
            // the two-column grid is three rows longer than the original one: points and bar share a line, so that the cells stay
            // above the bag
            float middle = 160 + (W070 - 164) / 2f, barX = W070 - 6 - tw, pointsW = barX - 166;
            _specialPoints = UiKit.Label(p, 162, bottom + 4, pointsW, 14, "", 12, UiStyle.Caption, TextAnchor.UpperLeft, "special", false);
            _specialPoints.raycastTarget = true;
            UiTooltip.Attach(_specialPoints, () => Core.Loc.Tr("Stunt Points of the picked skill: free / earned.\nA skill gives 1 when it is learned and 1 more every 4 levels.\nA Skill Tutor teaches special skills for them."));
            FitText.Apply(_specialPoints, pointsW);
            var bar = UiKit.Image(p, "track_skill", barX, bottom + 2, tw, th, trough ?? UiStyle.Slot, Color.white, true);
            var fill = VcoUi.Sprites.Sub("part2", 284, 378, 388, 392);
            _skillExp = UiKit.Image(bar.transform, "fill", 1, 2, 104, 14, fill ?? UiStyle.White, fill != null ? Color.white : (Color)UiStyle.Exp);
            _skillExp.type = Image.Type.Filled;
            _skillExp.fillMethod = Image.FillMethod.Horizontal;
            _skillExp.raycastTarget = false;
            UiTooltip.Attach(bar, () => _skillPick != null ? SkillProgress(_skillPick, UiText.Skill(_skillPick)) : null);
            for (int i = 0; i < StuntCells; i++)
            {
                var slot = UiKit.Slot(p, Mathf.Round(middle - StuntCells * 37 / 2f) + i * 37, bottom + 20, 36, true, "stunt" + i);
                slot.Index = i;
                slot.View = UiData.SkillKind;
                slot.ClickUses = true;
                _stunts070.Add(slot);
            }
        }

        const int StuntCells = 4;
        static readonly Color32 PickedColor = new Color32(255, 255, 0, 255);
        string _skillPick;
        Image _skillExp;
        readonly List<ItemSlot> _stunts070 = new List<ItemSlot>();

        /// <summary>The Skill page under the grid: the picked skill (the first one until a click, as in 0.70) drawn yellow, its
        /// free special skill points (Skill table, Point), its experience bar and the special skills learned from it.</summary>
        void RefreshSkillPick(UnityEngine.Color normal)
        {
            if (_skillPick == null && _skillKeys070.Count > 0) _skillPick = _skillKeys070[0];
            for (int i = 0; i < _skills070.Count; i++) _skills070[i].Name.color = _skillKeys070[i] == _skillPick ? (Color)PickedColor : normal;
            int points = 0, spent = 0;
            float share = 0;
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                    if (UiData.Cell(row, t, "Name") == _skillPick)
                    {
                        points = UiData.CellInt(row, t, "Point");
                        int max = UiData.CellInt(row, t, "ExpMax");
                        share = max > 0 ? Mathf.Clamp01((float)UiData.CellInt(row, t, "Exp") / max) : 0;
                    }
            if (_skillExp != null) _skillExp.fillAmount = share;
            int used = 0;
            var stunts = UiData.Table("UniqueSkill");
            if (stunts != null)
                for (int r = 0; r < stunts.Rows.Count && used < _stunts070.Count; r++)
                {
                    if (UiData.Cell(stunts.Rows[r], stunts, "Skill") != _skillPick) continue;
                    string key = UiData.Cell(stunts.Rows[r], stunts, "Name");
                    int index = r, level = UiData.CellInt(stunts.Rows[r], stunts, "Level");
                    bool passive = SkillPanel.IsPassive(key);
                    var slot = _stunts070[used++];
                    slot.Draggable = !passive;
                    slot.Set(UiData.SkillIcon(key), 0, key, SuspendTips.Special(key, level) + "\n" + UiTooltip.Left + (passive
                        ? "<color=#8fc8ff>Passive: it works by itself and cannot go on the shortcut bar.</color>"
                        : "<color=" + UiTooltip.Green + ">Click: use it. Drag it onto the shortcut bar (F1-F12).</color>"));
                    slot.LeftClick = slot.RightClick = passive ? (System.Action<ItemSlot>)null : s => Ui.CastSkill(index);
                }
            if (stunts != null)
                foreach (var row in stunts.Rows)
                    if (UiData.Cell(row, stunts, "Skill") == _skillPick) spent += UiData.CellInt(row, stunts, "Level");
            if (_specialPoints != null) _specialPoints.text = Core.Loc.Tr("Stunt Points") + ": " + points + " / " + (points + spent);
            for (int i = used; i < _stunts070.Count; i++)
            {
                _stunts070[i].Clear();
                _stunts070[i].LeftClick = _stunts070[i].RightClick = null;
            }
        }

        void BuildSociety070(RectTransform p)
        {
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            float pw = RoleNum(role, "RoleWorldAttrib.w", 33);
            float[] valW = { 72, 96, 48, 36 };
            for (int i = 0; i < 4; i++)
            {
                string expr = role?.Get("RoleWorldAttrib" + i + ".attrib")?.Trim();
                if (string.IsNullOrEmpty(expr)) break;
                float x = RoleNum(role, "RoleWorldAttrib" + i + ".x", 157), y = RoleNum(role, "RoleWorldAttrib" + i + ".y", 70 + i * 32);
                Art(p, role.Get("RoleWorldAttrib" + i + ".Photo"), x, y, "photo" + i);
                var backSprite = D(role.Get("RoleWorldAttrib" + i + ".WndBack"));
                string caption = UiText.Readable((role.Get("RoleWorldAttrib" + i + ".Caption") ?? "").Replace('\u0003', ' ').Trim());
                bool hasCaption = caption.Length > 0;
                float bw = backSprite != null ? backSprite.rect.width : 150, bh = backSprite != null ? backSprite.rect.height : 33;
                float capW = hasCaption ? _worldCap[i] : 0, valX = hasCaption ? 6 + capW + 4 : 6;
                // rows 0 / 1 reach the right edge of the (widened) column; the notoriety box takes what its caption needs
                if (i < 2) bw = Mathf.Max(bw, W070 - (x + pw) - 4);
                else if (i == 3) bw = Mathf.Max(bw, Mathf.Min(W070 - (x + pw) - 4, valX + valW[3] + 4));
                var backArt = (backSprite != null && bw > backSprite.rect.width ? Sliced(backSprite) : backSprite) ?? UiStyle.Slot;
                var back = UiKit.Image(p, "back" + i, x + pw, y + 1, bw, bh, backArt, Color.white, true);
                if (hasCaption) Cap(back.transform, 6, 9, capW + 1, caption, UiStyle.Caption, "caption").raycastTarget = false;
                float vw = Mathf.Max(valW[i], bw - valX - 4);
                var v = UiKit.Label(back.transform, valX, 9, vw, 14, "", 12, UiStyle.Value, TextAnchor.UpperLeft, "value");
                v.raycastTarget = false;
                FitText.Apply(v, vw);
                if (hasCaption) UiTooltip.Attach(back, () => caption);
                _world.Add((expr, v));
            }
            // title: Other_00000277_IDName00000027 picture (157, 169) and the Other_00000238_IDName00000027 box (190, 169,
            // socitybuttom, caption at 60, 10)
            Art(p, "Other_00000277_IDName00000027", 157, 169, "titlePhoto");
            var tb = D("socitybuttom");
            float tw = Mathf.Max(tb != null ? tb.rect.width : 150, W070 - 190 - 4);
            var titleArt = (tb != null && tw > tb.rect.width ? Sliced(tb) : tb) ?? UiStyle.Slot;
            var titleBack = UiKit.Image(p, "titleBox", 190, 169, tw, tb != null ? tb.rect.height : 33, titleArt, Color.white, true);
            // a drop-down list as in 0.70: the value centred, the btn_combox arrow at the right
            _titleValue = UiKit.Label(titleBack.transform, 20, 9, tw - 40, 14, Common(10, "Title"), 12, UiStyle.Value, TextAnchor.UpperCenter, "value");
            _titleValue.raycastTarget = false;
            FitText.Apply(_titleValue, tw - 40);
            var arrow = D("btn_combox_normal");
            if (arrow != null)
                UiKit.Image(titleBack.transform, "arrow", tw - 10 - arrow.rect.width, (titleBack.rectTransform.rect.height - arrow.rect.height) / 2f, arrow.rect.width, arrow.rect.height, arrow, Color.white);
            TitleList(titleBack);
            UiKit.Label(p, 160, 209, W070 - 164, 14, RoleText(0, "Amity with other countries"), 12, UiStyle.Caption, TextAnchor.UpperLeft, "amityCaption");
            UiKit.ScrollList(p, 160, 225, W070 - 164, 80, out var amityScroll, "textgridRoleCity", false);
            _amity = amityScroll.content;
        }

        /// <summary>
        /// A click on the title box drops down the titles the captain holds (table TitleList), "No title" first [RE wn_3dwnd
        /// CDlgRole: entry 0 sends an empty SetTitle, entry n the n-th title]. The server is told the English name.
        /// </summary>
        void TitleList(Image box)
        {
            box.raycastTarget = true;
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = box;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                OpenVCO.Audio.VcoAudio.Click("SE3018");
                var titles = new List<string> { "" };
                var t = UiData.Table("TitleList");
                if (t != null)
                    foreach (var row in t.Rows) titles.Add(UiData.Cell(row, t, "Name"));
                var names = titles.ConvertAll(TitleText);
                names[0] = Loc.Tr("No title");
                string held = UiData.Self?.Text("Title") ?? "";
                ScriptUi.DropDown((RectTransform)box.transform, names.ToArray(), Mathf.Max(0, titles.IndexOf(held)),
                    i => Client?.Command(i == 0 ? "SetTitle" : "SetTitle " + titles[i]));
            });
        }

        /// <summary>A title in the player's language.</summary>
        static string TitleText(string title) => title.Length > 0 ? Loc.Tr(UiText.Get(title)) : "";

        void ShowTab070()
        {
            ScriptUi.CloseDropDown();
            for (int i = 0; i < 3; i++)
            {
                if (_pages[i] != null) _pages[i].gameObject.SetActive(i == (int)_tab);
                if (_tabImages[i] != null) _tabImages[i].sprite = i == (int)_tab ? _tabOn : _tabOff;
            }
        }

        /// <summary>What worn gear takes off every blow (the server's GearReduction). Beside an axe's Block the Damage Reduction row shows
        /// the Block's share, so the row's tooltip names the gear's.</summary>
        int _gearReduction;

        string GearShare(string expr)
            => _gearReduction > 0 && expr.IndexOf("AddDamageSco0_", System.StringComparison.Ordinal) >= 0
                ? "\n" + string.Format(Loc.Tr("Your gear takes {0} % off every blow against you."), _gearReduction) : "";

        void Refresh070(Entity self)
        {
            _gearReduction = self.Int("GearReduction");
            // the 0.70 sheet shows the first property of an "HP / MaxHP" pair only ("HP 110", "SP 100" in the capture)
            foreach (var a in _attribs) a.Value.text = AttribValue(self, a.Expr.Split('/')[0]);
            int work = self.Int("WorkType");
            var job = work >= 1 && work <= 5 ? D(UiText.IniOf("interface_main.ini")?.GetSection("Role")?.Get("JobType" + (work - 1))) : null;
            _jobType.gameObject.SetActive(job != null);
            if (job != null) _jobType.sprite = job;

            var levels = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                    levels[UiData.Cell(row, t, "Name")] = UiData.CellInt(row, t, "Level");
            for (int i = 0; i < _skills070.Count; i++)
            {
                string key = _skillKeys070[i];
                _skills070[i].Level.text = key != null && levels.TryGetValue(key, out int lv) ? lv.ToString() : "";
            }
            RefreshSkillPick(UiStyle.Caption);
            foreach (var a in _world) a.Value.text = a.Expr == "CountryName" ? self.Text("CountryName") : AttribValue(self, a.Expr);
            string title = self.Text("Title");
            _titleValue.text = title.Length > 0 ? TitleText(title) : Common(10, "Title");
            FillAmity();
        }

        /// <summary>"Amity with other countries" (0.70 list textgridRoleCity): the server's CountryAmity table, nation and value.</summary>
        void FillAmity()
        {
            if (_amity == null) return;
            UiKit.Clear(_amity);
            var t = UiData.Table("CountryAmity");
            if (t == null) return;
            foreach (var row in t.Rows)
            {
                var name = UiKit.Row(_amity, UiData.Cell(row, t, "Name"), null, UiStyle.Text, 12, 16);
                var value = UiKit.Label(name.transform.parent, 0, 0, 40, 14, UiData.Cell(row, t, "Value"), 12, UiStyle.Value, TextAnchor.MiddleRight, "value");
                value.raycastTarget = false;
            }
        }

        static string SkillProgress(string key, string name)
        {
            var table = UiData.Table("Skill");
            if (table != null)
                foreach (var row in table.Rows)
                    if (UiData.Cell(row, table, "Name") == key)
                        return $"{name}\nEXP {UiData.CellInt(row, table, "Exp")} / {UiData.CellInt(row, table, "ExpMax")}";
            return name;
        }

        // The sheet owns dragging, stacking and closing. Keep the bag's standalone canvas
        // layout for callers such as the booth that need only the grid.
        void Dock070()
        {
            if (_dockedBag != null) return;
            var inventory = Ui.Panel<InventoryPanel>();
            if (!inventory.IsOpen) inventory.Show();
            var bag = inventory.Window;
            if (bag == null) return;
            var brt = _dockedBag = (RectTransform)bag.transform;
            _bagAnchorMin = brt.anchorMin;
            _bagAnchorMax = brt.anchorMax;
            _bagPivot = brt.pivot;
            _bagPosition = brt.anchoredPosition;
            _bagScale = brt.localScale;

            var rt = (RectTransform)Window.transform;
            if (rt.parent != brt.parent) rt.SetParent(brt.parent, false);
            // Scale the painted grid and its hit targets together, keeping the icons square.
            float scale = W070 / brt.rect.width;
            brt.SetParent(rt, false);
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1, 1);
            brt.anchoredPosition = new Vector2(0, -SheetH);
            brt.localScale = Vector3.one * scale;
            bag.enabled = false;
            rt.sizeDelta = new Vector2(W070, SheetH + 208 * scale);
            rt.SetAsLastSibling();
            UiDragHandle.Clamp(rt);
        }

        void Undock070()
        {
            if (_dockedBag == null) return;
            var brt = _dockedBag;
            _dockedBag = null;
            var rt = (RectTransform)Window.transform;
            brt.SetParent(rt.parent, false);
            brt.anchorMin = _bagAnchorMin;
            brt.anchorMax = _bagAnchorMax;
            brt.pivot = _bagPivot;
            brt.anchoredPosition = _bagPosition;
            brt.localScale = _bagScale;
            brt.GetComponent<VcoWindow>().enabled = true;
            rt.sizeDelta = new Vector2(W070, SheetH);
            Ui.Panel<InventoryPanel>().Hide();
        }

        // ---- paper doll ---------------------------------------------------------------------------------------------

        void BuildDoll(Transform w)
        {
            var area = UiKit.Node(w, "doll", 4, 30, 144, 266);
            UiKit.Image(area, "bg", 0, 0, 144, 266, UiStyle.White, new Color(0.02f, 0.04f, 0.12f, 0.6f));
            _doll = new GameObject("model", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var drt = (RectTransform)_doll.transform;
            drt.SetParent(area, false);
            drt.anchorMin = drt.anchorMax = new Vector2(0, 1);
            drt.pivot = new Vector2(0, 1);
            drt.anchoredPosition = new Vector2(30, -12);
            drt.sizeDelta = new Vector2(84, 240);
            _doll.raycastTarget = false;
            _doll.color = new Color(1, 1, 1, 0);

            // [Role] RoleEquip0..n: 1.21 has 8 cells (two columns, squeezed into the doll area); 0.70 has 11 (adds the second
            // trinket, ChangeSuite outfit, belief and instrument) whose positions already fit the 144x266 doll box as given
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            int count = 8;
            while (count < 16 && !string.IsNullOrEmpty(role?.Get("RoleEquip" + count))) count++;
            bool raw = count > 8;
            var ys = new float[count];
            var xs = new float[count];
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                int at = Place(role, i);
                xs[i] = role?.GetFloat("RoleEquip" + at + ".x", i < 4 ? 3 : 120) ?? (i < 4 ? 3 : 120);
                ys[i] = role?.GetFloat("RoleEquip" + at + ".y", 12 + (i % 4) * 60) ?? 12 + (i % 4) * 60;
                minY = Mathf.Min(minY, ys[i]); maxY = Mathf.Max(maxY, ys[i]);
            }
            float midX = 0;
            for (int i = 0; i < count; i++) midX += xs[i];
            midX /= count;
            for (int i = 0; i < count; i++)
            {
                string draw = role?.Get("RoleEquip" + Picture(i))?.Trim();
                float x = raw ? Mathf.Clamp(xs[i], 0, 108) : xs[i] < midX ? 4 : 104;
                float y = raw ? Mathf.Clamp(ys[i] - 4, 0, 230) : 8 + (maxY > minY ? (ys[i] - minY) / (maxY - minY) : i / 7f) * 218;
                var cell = UiKit.Slot(area, x, y, 36, true, "RoleEquip" + i);
                var pic = !string.IsNullOrEmpty(draw) ? UiKit.RimOf(VcoUi.Sprites.Draw(draw)) : null;
                if (pic != null) { cell.Frame.sprite = pic; cell.Frame.type = Image.Type.Simple; }
                cell.View = ViewId.Equipped;
                cell.Index = i + 1;
                cell.RightClick = s => { if (s.HasItem) { Audio.ItemSounds.Play(s.Payload); Client?.Unequip(s.Index); } };
            cell.ClickFirst = s => ShopPanel.RepairClick(Ui, s);
            cell.LeftClick = s => ShopPanel.RepairClick(Ui, s);
                cell.DoubleClick = cell.RightClick;
                // a bag item (picked up or dragged) onto an equipment cell is worn (the server swaps what was there);
                // only gear: a potion or a material dropped there used to be drunk or taken from the bag
                cell.Accepts = (target, source) => FromBag(source) || OffHand.Swaps(target, source);
                cell.Dropped = (target, source) =>
                {
                    if (FromBag(source) || OffHand.Swaps(target, source)) OffHand.Wear(Client, target, source);
                };
                cell.DroppedOutside = s => { if (s.HasItem) Client?.Unequip(s.Index); };
                _equip.Add(cell);
                FitLight.Watch(cell);
            }
        }

        protected override void OnShow()
        {
            if (_dollRig == null) _dollRig = _v070 ? PaperDoll.Create(284, 540) : PaperDoll.Create();
            _dollRig.Active = true;
            _dollRig.ResetView(); // facing the player again each time the window opens
            _doll.texture = _dollRig.Texture;
            _doll.color = Color.white;
            Dock();
        }

        protected override void OnHide()
        {
            ScriptUi.CloseDropDown();
            if (_dollRig != null) _dollRig.Active = false;
            Undock070();
        }

        /// <summary>Sits directly on top of the bag (same right edge), as one window.</summary>
        void Dock()
        {
            if (_v070) { Dock070(); return; }
            var bag = Ui.Panel<InventoryPanel>().Window;
            if (Window == null || bag == null) return;
            var rt = (RectTransform)Window.transform;
            var brt = (RectTransform)bag.transform;
            if (rt.parent != brt.parent) rt.SetParent(brt.parent, false);
            rt.anchorMin = brt.anchorMin;
            rt.anchorMax = brt.anchorMax;
            var corners = new Vector3[4];
            brt.GetWorldCorners(corners); // 0 bottom-left, 1 top-left
            rt.pivot = new Vector2(0, 0);
            rt.position = corners[1];
        }

        // ---- pages --------------------------------------------------------------------------------------------------

        // 0.70 [Role] RoleAttrib0-15: Photo (draw), Caption, attrib ("HP / MaxHP", "AT", "DoubleDamage" ...): two columns of 8
        readonly List<(string Expr, Text Value)> _attribs = new List<(string, Text)>();

        bool BuildAttribs070(RectTransform p)
        {
            var role = UiText.IniOf("interface_main.ini")?.GetSection("Role");
            if (string.IsNullOrEmpty(role?.Get("RoleAttrib8.attrib"))) return false;
            for (int i = 0; i < 16; i++)
            {
                string expr = role.Get("RoleAttrib" + i + ".attrib")?.Trim();
                if (string.IsNullOrEmpty(expr)) break;
                string caption = UiText.Readable((role.Get("RoleAttrib" + i + ".Caption") ?? "").Trim());
                string photo = role.Get("RoleAttrib" + i + ".Photo")?.Trim();
                float x = (i / 8) * 99, y = (i % 8) * 31;
                var box = UiKit.Image(p, "attribIcon" + i, x, y, 28, 28, UiStyle.Slot, null);
                var pic = !string.IsNullOrEmpty(photo) ? VcoUi.Sprites.Draw(photo) : null;
                if (pic != null) UiKit.Image(box.transform, "icon", 2, 2, 24, 24, pic, Color.white);
                var row = UiKit.Image(p, "attrib" + i, x + 30, y, 66, 28, UiStyle.Slot, new Color(1, 1, 1, 0.9f));
                var l = UiKit.Label(row.transform, 3, 1, 62, 13, caption, 10, new Color32(178, 173, 138, 255), TextAnchor.UpperLeft, "caption");
                FitText.Apply(l, 60);
                UiTooltip.Attach(row, () => caption);
                var v = UiKit.Label(row.transform, 3, 13, 62, 14, "", 11, new Color32(223, 185, 67, 255), TextAnchor.UpperLeft, "value");
                _attribs.Add((expr, v));
            }
            return true;
        }

        static string AttribValue(Entity self, string expr)
        {
            var parts = expr.Split('/');
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append('/');
                string name = parts[i].Trim();
                sb.Append(self.Properties.TryGetValue(name, out object v) && v != null
                    ? (v is float f ? f.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : System.Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))
                    : "0");
            }
            return sb.ToString();
        }

        void BuildBasic(RectTransform p)
        {
            if (BuildAttribs070(p)) return;
            string[] labels = { "HP", "SP", "Attack", "Defense", "Accuracy", "Dodging R.", "Load" };
            Sprite[] icons =
            {
                P1(362, 6, 382, 24), P1(360, 28, 382, 53), UiData.SkillIcon("US_FALCHION1"), UiData.SkillIcon("US_AXE3"),
                UiData.SkillIcon("US_SHOT3"), UiData.SkillIcon("US_SPEEDUP"), P3(119, 80, 142, 105),
            };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = i * 34;
                var box = UiKit.Image(p, "iconBox" + i, 0, y, 30, 30, UiStyle.Slot, null);
                if (icons[i] != null) UiKit.Image(box.transform, "icon", 3, 3, 24, 24, icons[i], Color.white);
                var row = UiKit.Image(p, "row" + i, 34, y, 160, 30, UiStyle.Slot, new Color(1, 1, 1, 0.9f));
                var l = UiKit.Label(row.transform, 6, 8, 64, 16, labels[i], 12, UiStyle.Text, TextAnchor.UpperLeft, "label");
                FitText.Apply(l, 60);
                _values.Add(UiKit.Label(row.transform, 70, 8, 88, 16, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "value"));
            }
        }

        void BuildSkill(RectTransform p)
        {
            for (int r = 0; r < 7; r++)
                for (int c = 0; c < 3; c++)
                {
                    var cell = UiKit.Image(p, "skill" + r + "_" + c, c * 65, r * 24, 63, 22, UiStyle.Slot, new Color(1, 1, 1, 0.75f));
                    var name = UiKit.Label(cell.transform, 4, 4, 42, 15, "", 11, new Color32(240, 220, 150, 255), TextAnchor.UpperLeft, "name");
                    FitText.Apply(name, 40);
                    _skillCells.Add(name);
                }
            _specialPoints = UiKit.Label(p, 0, 176, 196, 16, "", 12, UiStyle.Text, TextAnchor.UpperCenter, "special");
            UiKit.Image(p, "specialBar", 38, 194, 120, 12, UiStyle.Slot, null);
            for (int i = 0; i < 4; i++) UiKit.Slot(p, 8 + i * 46, 212, 36, true, "uskill" + i);
        }

        void BuildSociety(RectTransform p)
        {
            Text Row(string name, float y, float x, float w, Sprite icon, string label)
            {
                var ib = UiKit.Image(p, name + "Icon", x, y, 30, 30, UiStyle.Slot, null);
                if (icon != null) UiKit.Image(ib.transform, "icon", 3, 3, 24, 24, icon, Color.white);
                var row = UiKit.Image(p, name, x + 34, y, w - 34, 30, UiStyle.Slot, new Color(1, 1, 1, 0.9f));
                if (!string.IsNullOrEmpty(label)) FitText.Apply(UiKit.Label(row.transform, 6, 8, 46, 16, label, 12, UiStyle.Text, TextAnchor.UpperLeft, "label"), 44);
                return UiKit.Label(row.transform, string.IsNullOrEmpty(label) ? 6 : 56, 8, w - 96, 16, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "value");
            }
            _nation = Row("nation", 0, 0, 194, UiData.SkillIcon("US_ATTACK"), "Nation");
            _reputation = Row("reputation", 34, 0, 194, UiData.SkillIcon("US_TRADE"), "Reputation");
            _rank = Row("rank", 68, 0, 96, UiData.SkillIcon("US_CANNON"), null);
            _notoriety = Row("notoriety", 68, 98, 96, UiData.SkillIcon("US_HOOK"), "Notoriety");
            _title = Row("title", 102, 0, 194, UiData.SkillIcon("US_CHASE"), null);
            _title.raycastTarget = false;
            TitleList(_title.transform.parent.GetComponent<Image>());
            UiKit.Label(p, 2, 140, 190, 16, "Amity with other countries", 12, UiStyle.Text, TextAnchor.UpperLeft, "amityCaption");
            UiKit.ScrollList(p, 0, 158, 194, 88, out _, "amity", true);
        }

        public override void Refresh()
        {
            if (Window == null) return;
            if (!_v070) Dock();
            var self = UiData.Self;
            if (self == null) return;
            var eq = UiData.View(ViewId.Equipped);
            foreach (var cell in _equip)
            {
                if (eq != null && eq.Items.TryGetValue(cell.Index, out var item))
                    cell.Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item) + TipText.Hint("Right-click: take off"));
                else cell.Clear();
                if (cell.Index == ViewId.OffHandSlot) OffHandCell(cell);
            }
            if (_v070) { Refresh070(self); return; }
            string[] v =
            {
                self.Int("HP") + "/" + self.Int("MaxHP"), self.Int("SP") + "/" + self.Int("MaxSP"), self.Int("AT").ToString(),
                self.Int("DF").ToString(), self.Int("HitRatio").ToString(), self.Int("DodgeRatio").ToString(),
                UiText.Load(UiText.Float(self.Properties, "Load")) + "/" + UiText.Load(UiText.Float(self.Properties, "LoadMax")),
            };
            for (int i = 0; i < _values.Count && i < v.Length; i++) _values[i].text = v[i];
            foreach (var a in _attribs) a.Value.text = AttribValue(self, a.Expr);

            foreach (var c in _skillCells) c.text = "";
            var t = UiData.Table("Skill");
            if (t != null)
            {
                int n = 0;
                foreach (var row in t.Rows)
                {
                    if (n >= _skillCells.Count) break;
                    string key = UiData.Cell(row, t, "Name");
                    int level = UiData.CellInt(row, t, "Level");
                    // column-major like the original (Voyage, Eloquence, Sea Battle ... down the first column)
                    int col = n / 7, r = n % 7;
                    var cell = _skillCells[r * 3 + col];
                    cell.text = UiText.Skill(key);
                    var lv = cell.transform.parent.Find("lv")?.GetComponent<Text>()
                             ?? UiKit.Label(cell.transform.parent, 46, 4, 16, 15, "", 11, Color.white, TextAnchor.UpperRight, "lv");
                    lv.text = level.ToString();
                    n++;
                }
            }
            _specialPoints.text = Core.Loc.Tr("Stunt Points") + ": " + self.Int("SkillPoint");
            _nation.text = self.Text("CountryName");
            _reputation.text = self.Int("Credit").ToString();
            _rank.text = self.Int("Rank").ToString();
            _notoriety.text = self.Int("Notoriety").ToString();
            string title = self.Text("Title");
            _title.text = title.Length > 0 ? TitleText(title) : "Title";
        }

        /// <summary>Title and close button on the part7 big-window frame (title band at y 27-47) used by other sheets.</summary>
        public static void BigWindowChrome(VcoWindow w, string title)
        {
            var t = UiKit.Label(w.transform, 0, 29, 349, 18, title, 14, UiStyle.Gold, TextAnchor.UpperCenter, "lblTitle");
            t.fontStyle = FontStyle.Bold;
            w.Add("lblTitle", t.rectTransform);
            var close = UiKit.IconButton(w.transform, 320, 26, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            w.Add("btnClose", (RectTransform)close.transform);
        }
    }

    /// <summary>
    /// The player's model rendered into a texture for the paper doll: a copy far below the world, its own camera. It faces the
    /// player (as the 0.70 sheet shows it) and turns only by <see cref="Turn"/> (left-drag on the doll); each opening of the
    /// window faces it front again. The texture has no alpha channel and is cleared to the sheet's dark: the actor shader
    /// writes the texture's alpha, which on most 0.70 garments (TECHNIC 4) is a gloss mask near 0, so the RawImage used to
    /// blend the clothed body away and showed the world behind the sheet with only the weapon (alpha 1) visible.
    /// </summary>
    public sealed class PaperDoll : MonoBehaviour
    {
        const int Layer = 30;
        static readonly Vector3 Origin = new Vector3(0, -2000, 0);
        public RenderTexture Texture { get; private set; }
        Camera _cam;
        GameObject _model;
        string _key;
        int _stance = -1;
        /// <summary>Yaw that faces the doll camera (it looks down -Z from +Z; the actors face +Z).</summary>
        const float Front = 0f;
        float _yaw = Front;
        /// <summary>Behind the model: the role.tga sheet over a dark scene (the 0.70 capture's model box).</summary>
        static readonly Color Backdrop = new Color32(20, 19, 27, 255);
        bool _building;
        // frames left before the built model is framed (the idle clip has posed it and late attachments are on)
        int _fitIn;
        /// <summary>Free height above the hat and below the feet, of the picture's height.</summary>
        const float Margin = 0.07f;
        /// <summary>Of the picture's width, the part between the two columns of equipment cells (0.70 cells at x 3 and 104 of
        /// the 142 px box): the model, weapon included, is fitted into it as long as that keeps it at least MinScale of the
        /// height-fitted size.</summary>
        const float FreeWidth = 0.42f, MinScale = 0.5f;
        public bool Active { get => gameObject.activeSelf; set => gameObject.SetActive(value); }

        public static PaperDoll Create() => Create(168, 480);

        public int PetModel { get; set; }
        bool _pet;
        public static PaperDoll Create(int width, int height, bool pet = false)
        {
            var go = new GameObject("[PaperDoll]");
            DontDestroyOnLoad(go);
            go.transform.position = pet ? Origin + Vector3.down * 400 : Origin;
            var d = go.AddComponent<PaperDoll>();
            d._pet = pet;
            d._fixed = !pet && width > height * 0.45f; // the 0.70 window's picture; our older narrow one keeps its own fit
            if (pet) d._yaw = -42;
            // Pet previews are composited over the animated window backdrop.
            var format = pet ? RenderTextureFormat.ARGB32 :
                SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
            d.Texture = new RenderTexture(width, height, 24, format) { name = "paperdoll" };
            var camGo = new GameObject("dollCamera");
            camGo.transform.SetParent(go.transform, false);
            d._cam = camGo.AddComponent<Camera>();
            d._cam.targetTexture = d.Texture;
            d._cam.clearFlags = CameraClearFlags.SolidColor;
            d._cam.backgroundColor = pet ? Color.clear : Backdrop;
            d._cam.cullingMask = 1 << Layer;
            d._cam.fieldOfView = 24f;
            d._cam.nearClipPlane = 0.1f;
            d._cam.farClipPlane = pet ? 300f : 30f;
            d._cam.transform.localPosition = new Vector3(0, 0.95f, 5.2f);
            d._cam.transform.localRotation = Quaternion.Euler(2, 180, 0);
            if (Camera.main != null) Camera.main.cullingMask &= ~(1 << Layer);
            return d;
        }

        void Update()
        {
            var self = UiData.Self;
            if (self == null) return;
            var props = new Dictionary<string, int>();
            if (!_pet) foreach (string n in ActorFactory.AppearanceProperties)
                if (self.Properties.TryGetValue(n, out object value))
                    try { props[n] = System.Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture); } catch (System.Exception) { }
            int model = _pet ? PetModel : EntityView.ModelOf(self);
            // at sea the own object is the ship (Model = the hull): the sheet still shows the captain, from LandModel
            // (Soldier96 rc8 UI-04: the paper doll was empty at sea)
            if (!_pet && ShipFactory.IsShipModel(model)) model = self.Int("LandModel");
            string pack = _pet ? null : PackAvatar.PackIdOf(self.Properties);
            if (pack != null && CharacterPacks.Find(pack) == null) pack = null;
            string key = model + "|" + ActorFactory.AppearanceKey(props) + "|" + pack;
            if (key != _key && !_building && model != 0 && !ShipFactory.IsShipModel(model)) Build(model, props, key, pack);
            // ActionSet can arrive separately from the hand meshes.
            int stance = _pet ? 0 : DrawStroke.CarrySet(self.Int("ActionSet"), (self.Int(WeaponsAway.Property) & 2) != 0);
            if (_model != null && _stance != stance)
            {
                _stance = stance;
                if (_model.TryGetComponent(out ActorAnimator anim)) EntityView.PlayStanding(anim, stance);
                if (_data != null) PistolRest.Hold(_model, _data, stance);
                _fitIn = 3;
            }
            if (_model != null && _fitIn > 0 && --_fitIn == 0) Fit();
            if (_model != null) _model.transform.localRotation = Quaternion.Euler(0, _yaw, 0);
            if (Camera.main != null && (Camera.main.cullingMask & (1 << Layer)) != 0) Camera.main.cullingMask &= ~(1 << Layer);
        }

        /// <summary>
        /// Frames the posed model facing front: its drawn extent (skinned parts baked in the idle pose, hat, hand-held weapon)
        /// fills the picture's height less Margin above and below, centred; a model wider than the gap between the equipment
        /// cells (a long weapon held out) is moved further away, down to MinScale.
        /// </summary>
        void Fit()
        {
            if (_fixed) { Frame(); return; }
            var keep = _model.transform.localRotation;
            _model.transform.localRotation = Quaternion.Euler(0, _pet ? -42 : Front, 0);
            var toDoll = transform.worldToLocalMatrix;
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            void Add(Vector3 world)
            {
                var p = toDoll.MultiplyPoint3x4(world);
                if (!any) { min = max = p; any = true; }
                else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            }
            var baked = new Mesh();
            foreach (var r in _model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    // Use local vertices with the full transform below, including the rig's mirrored X.
                    smr.BakeMesh(baked, true);
                    var m = smr.transform.localToWorldMatrix;
                    foreach (var v in baked.vertices) Add(m.MultiplyPoint3x4(v));
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    var m = r.transform.localToWorldMatrix;
                    foreach (var v in mf.sharedMesh.vertices) Add(m.MultiplyPoint3x4(v));
                }
            }
            Destroy(baked);
            _model.transform.localRotation = keep;
            if (!any || max.y - min.y < 0.2f) return;
            float tanV = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * Mathf.Max(0.1f, _cam.aspect);
            float halfH = (max.y - min.y) * 0.5f / (1f - 2f * Margin);
            float distV = halfH / tanV;
            // The head of a long tool can extend farther than its handle. Centre the
            // complete grip between the slots, keeping the body close to the middle.
            float centreX = !_pet && _stance != 0 ? Mathf.Clamp((min.x + max.x) * 0.5f, -0.10f, 0.10f) : 0f;
            float halfW = Mathf.Max(centreX - min.x, max.x - centreX);
            float distW = halfW / ((_pet ? 0.88f : FreeWidth) * tanH);
            float dist = _pet ? Mathf.Max(distV, distW) : Mathf.Max(distV, Mathf.Min(distW, distV / MinScale));
            // the front of the model (its +Z extent) is what the camera sees first
            _cam.transform.localPosition = new Vector3(centreX, (min.y + max.y) * 0.5f, max.z + dist);
            _cam.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        /// <summary>The captain in the 0.70 window has one size whatever the hands hold, so that nothing jumps when weapons change (ours; owner,
        /// 2027-01-01): the picture is Tall metres high at the body, the soles stand Below of them over its lower edge, free of the sextant cell.
        /// Two upright pistols fit between the cells, one fits under the upper edge.</summary>
        const float Tall = 2.8f, Below = 0.155f;
        bool _fixed;

        void Frame()
        {
            // only a figure that would not fit otherwise (a tall character pack, a very high hat) is drawn smaller
            float top = 0f;
            var baked = new Mesh();
            foreach (var r in _model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled || !r.sharedMesh || _data != null && _data.Parts.Exists(p => p.Mesh == r.sharedMesh && p.IsHandItem)) continue;
                r.BakeMesh(baked, true);
                var m = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                foreach (var v in baked.vertices) top = Mathf.Max(top, m.MultiplyPoint3x4(v).y);
            }
            Destroy(baked);
            float tall = Mathf.Max(Tall, top / (1f - Below - 0.03f));
            _cam.transform.localPosition = new Vector3(0f, (0.5f - Below) * tall, tall * 0.5f / Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            _cam.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        /// <summary>Turns the model by degrees (left-drag on the doll).</summary>
        public void Turn(float degrees) => _yaw = Mathf.Repeat(_yaw + degrees, 360f);

        /// <summary>Faces the player again.</summary>
        public void ResetView() => _yaw = Front;

        ActorFactory.ActorData _data; // of the figure shown

        async void Build(int model, Dictionary<string, int> props, string key, string pack)
        {
            _building = true;
            try
            {
                var data = await ActorFactory.Instance.GetAsync(model, props);
                var loaded = pack != null ? await CharacterPacks.LoadAsync(pack) : null;
                if (this == null || data == null || !data.Drawable) return;
                if (_model != null) Destroy(_model);
                _model = ActorFactory.Instance.Instantiate(data, transform);
                if (loaded != null) PackAvatar.Attach(_model, data, loaded, props);
                OffhandArm.Rest(_model, data);
                _data = data;
                _model.transform.localPosition = Vector3.zero;
                foreach (var t in _model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                _stance = -1;
                float h = data.Recipe.Height > 0.2f ? data.Recipe.Height : 1.8f;
                _cam.transform.localPosition = new Vector3(0, h * 0.58f, h * 3.3f);
                _cam.transform.localRotation = Quaternion.Euler(0, 180, 0);
                if (_fixed) Frame();
                _key = key;
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] paper doll: " + e.Message); }
            finally { _building = false; }
        }
    }

    /// <summary>Left-drag on a model preview (paper doll, ship doll) turns the model: degrees per pixel of horizontal travel
    /// in the window's own units, so the turn feels the same at any resolution.</summary>
    public sealed class PreviewDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const float DegreesPerPixel = 1.2f;
        System.Action<float> _turn;

        public static PreviewDrag Attach(GameObject go, System.Action<float> turn)
        {
            var d = go.GetComponent<PreviewDrag>();
            if (d == null) d = go.AddComponent<PreviewDrag>();
            d._turn = turn;
            return d;
        }

        public void OnBeginDrag(PointerEventData e) { }
        public void OnEndDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || _turn == null) return;
            var canvas = GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0 ? canvas.rootCanvas.scaleFactor : 1f;
            // dragging right turns the model's front to the right of the screen, as a turntable under the cursor
            _turn(-e.delta.x / scale * DegreesPerPixel);
        }
    }
}

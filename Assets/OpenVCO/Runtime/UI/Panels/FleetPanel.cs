using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Ship Property (Ctrl+Z). 0.70 layout (interface_main.ini [Ship], the legacy INI window UILogic_Main builds; dlgShip.xml is
    /// not in dlgload.xml): the ship.tga sheet (draw Other_00000251_Other_00001263, 348 x 324) above the ship's bag
    /// dlgShipGoods.xml (349 x 188, tabs Equip / Article / Goods / Ammunition / Ship). Upper half: the flagship's 3D model
    /// (riding a gentle swell; left-drag turns it) between the sailor / sail / hull pictures (SAF0-2 with counts) and the equipment cells at the
    /// SHIP_ARMPOS_* places (armour, two cannons, grappling-only, hook, fishnet; ram, figurehead, mine on the right; view 10).
    /// Lower half: Maneuverability / Military Equipment / Structure levels with experience bars (ShipAttribT0-2) and the two
    /// columns of ShipAttrib0-11. Without the 0.70 art (1.21 install) the older code-framed sheet is used.
    /// Right-click (or drag off) a fitted cell to take it off, a side's cannons as one stack; drop ship gear or a stack of
    /// cannons from the bag onto the cells (or right-click it in the bag tabs) to fit it (cannons fill larboard, then
    /// starboard); left-click ammunition to load it; left-click another owned ship to make it the flagship.
    /// </summary>
    public sealed class FleetPanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        const string FrameDraw = "Other_00000251_Other_00001263";
        // the goods page art (roleshipcommon 160,3..509,211) is 208 tall: 188 of window + the money footer below it
        const float SheetH = 324, GoodsH = 188, GoodsArtH = 208;
        // the sheet's lower part (level boxes, attribute table) starts below the rule at y 205
        const float LowerY = 209;

        // BBO opens Ship's Attributes and Stats side by side as two windows of one size (BBO ScreenShot_0042/0069/0096). The
        // 0.70 character sheet grows by its measured _wide (CharacterPanel.SheetWidth070) and scales its bag to the new width;
        // this sheet grows by the same amount and scales its goods page the same way, so the outlines, mast headers, cells and
        // footers of the two windows line up.
        float _wide, _scale = 1;
        float W => 348 + _wide;

        public void Init()
        {
            Ui.Items += v => { if (IsOpen && (v.Id == 1 || v.Id == 2 || (v.Id >= ViewId.ShipEquip && v.Id <= 11))) Refresh(); };
            Ui.Stats += s => { if (IsOpen && _v070 && (s.ContainsKey("Money") || s.ContainsKey("NumSailor"))) Refresh(); };
        }

        bool _v070;

        protected override VcoWindow Build()
        {
            var frame = VcoUi.Sprites.Draw(FrameDraw);
            _v070 = frame != null;
            return _v070 ? Build070(frame) : BuildLegacy();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            if (_v070) Refresh070();
            else RefreshLegacy();
        }

        protected override void OnShow()
        {
            if (!_v070) return;
            if (_dollRig == null) _dollRig = ShipDoll.Create(_model.rectTransform.rect.width, _model.rectTransform.rect.height);
            _dollRig.Active = true;
            _dollRig.ResetView();
            _model.texture = _dollRig.Texture;
            _model.color = Color.white;
        }

        protected override void OnHide()
        {
            if (_dollRig != null) _dollRig.Active = false;
        }

        // ==== 0.70 Ship Property =========================================================================================

        /// <summary>One SHIP_ARMPOS cell: ini key, view-10 slot, empty picture (draw.ini, else a ship.tga cell).</summary>
        static readonly (string Key, int Slot, string Draw, string Tip)[] Arms =
        {
            // view 10 slots the server fills: 1 armour, 2 ram, 3 figurehead, 4 / 5 port / starboard cannons, 6 grappling hook,
            // 7-9 the three auxiliary cells (ClientSession.AuxiliaryCells)
            ("ARMOR", 1, "Other_00000277_S/ArmArmor", "Ship armour"),
            ("EMBOLON", 2, "Other_00000277_S/ArmEmbolon", "Ram"),
            ("STATUARY", 3, "Other_00000277_S/ArmStatuary", "Figurehead"),
            ("CANNON", 4, "Other_00000277_Other_00000457", "Port cannons"),
            ("CANNONR", 5, "Other_00000277_Other_00000457", "Starboard cannons"),
            // Soldier96 2026-12-27: the plain hook, not 0.70's "adminicleOnly" with the words "Grappling Only" painted into it
            ("OTHER3", 6, "Other_00000277_S/Hook", "Grappling hook or thrower (one of the two)"),
            // Three equal cells: 0.70 gives them one hover text (Suspend.ini Other_000010516-18: fishing net, torpedo, grappling,
            // one of each type). So they look alike: the empty frame (part2.tga 473,402) with a round shield we drew ourselves
            // (tools/ship-window-art; a later version of the game shows a shield there too, its picture is not used). Before, a
            // hook, a net and a faint mine stood here; players took the hook (rc12) and 0.70's hook-and-net "adminicle" (rc11)
            // for a second grappling cell, so none of the three may show a hook.
            ("OTHER2", 7, EmptyFrame, AuxiliaryTip),
            ("OTHER1", 8, EmptyFrame, AuxiliaryTip),
            ("TORPEDO", 9, EmptyFrame, AuxiliaryTip),
        };

        const string EmptyFrame = "Other_00000277_Other_00000458", AuxiliaryTip = "Auxiliary slot: fishing net, sea mines or the Sea Mermaid, one of each";
        /// <summary>The shields of the empty auxiliary cells by slot, hidden while something is fitted there.</summary>
        readonly Dictionary<int, Image> _shields = new Dictionary<int, Image>();

        /// <summary>[Ship] SAF0-2: sailors, sail, hull pictures with their count and a fill bar.</summary>
        static readonly (string Draw, string Now, string Max, string Tip)[] Saf =
        {
            ("Other_00000277_IDName00011046", "NumSailor", "NumSailorMax", "Sailors"),
            ("Other_00000277_Other_00000459", "S/SailHP", "S/MaxSailHP", "Sail durability"),
            ("Other_00000277_Other_00000021", "S/HP", "S/MaxHP", "Hull durability"),
        };

        static readonly string[] LevelExp = { "ExpMove", "ExpFight", "ExpLoad" };
        static readonly string[] LevelExpMax = { "ExpMaxMove", "ExpMaxFight", "ExpMaxLoad" };
        static readonly string[] TabNames = { "option0", "option1", "option2", "option3", "option4" };
        /// <summary>The tab captions in the other languages, short enough for a 44-wide tab.</summary>
        static readonly string[] TabWords = { "Gear tab", "Article tab", "Goods tab", "Ammo tab", "Sail tab" };
        readonly Dictionary<Text, string> _tabCaptions = new Dictionary<Text, string>();

        /// <summary>Five 44-wide tabs, each lying under its left neighbour's slanted edge: captions cut to the tab ("Equip..",
        /// "Ammu.." as the 1.21 capture), short words of their own in the other languages.</summary>
        void CaptionTabs(VcoWindow goods)
        {
            for (int i = 0; i < TabNames.Length; i++)
            {
                var b = goods.Find(TabNames[i]);
                if (b == null) continue;
                // the bar is free to the left of the tabs: the longer words of the other languages get wider ones
                bool english = Core.Loc.IsEnglish;
                b.anchoredPosition = new Vector2(english ? 105 + i * 44 : 15 + i * 62, b.anchoredPosition.y);
                b.sizeDelta = new Vector2(english ? 44 : 62, b.sizeDelta.y);
                foreach (var t in b.GetComponentsInChildren<Text>(true))
                {
                    if (!_tabCaptions.TryGetValue(t, out string caption)) _tabCaptions[t] = caption = Core.Loc.English(t.text);
                    t.text = Core.Loc.IsEnglish ? caption : Core.Loc.Tr(TabWords[i]);
                    FitText.Apply(t, english ? 40 : 46);
                }
            }
        }
        // the ship's own pages (Soldier96 rc6 SHIP-02: Equip and Article showed the character's bag): Equip 6, Article 7
        // (supplies), Goods 8 (the cabin), Ammunition 9, Ship 11
        static readonly int[] TabViews = { ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo, 9, ViewId.Ship };

        readonly List<ItemSlot> _arms = new List<ItemSlot>();
        // SHIP-07: the ship's cargo load bar (S/Load / S/LoadMax), as the character's load bar in the bag window
        Image _cargoFill;
        Text _cargoText;
        readonly List<(ItemSlot Cell, Image Fill)> _armBars = new List<(ItemSlot, Image)>();
        readonly List<(ItemSlot Cell, Image Fill, int Index)> _saf = new List<(ItemSlot, Image, int)>();
        readonly List<(Text Value, Image Fill, Text Exp)> _levels = new List<(Text, Image, Text)>();
        readonly List<(string Expr, Text Value)> _attribs = new List<(string, Text)>();
        readonly List<ItemSlot> _bagCells = new List<ItemSlot>(), _sixCells = new List<ItemSlot>();
        readonly List<GameObject> _bagLocks = new List<GameObject>();
        Text _type, _name;
        RawImage _model;
        ShipDoll _dollRig;
        VcoWindow _goods;
        RectTransform _bagHolder, _sixHolder;
        int _tab;
        /// <summary>Slots of the ship's Article page as last seen (InventoryPanel._capacity).</summary>
        int _articleSlots;

        static IniSection ShipIni => UiText.IniOf("interface_main.ini")?.GetSection("Ship");

        /// <summary>Leading number of an ini value ("210;237" -> 210).</summary>
        static float Num(IniSection s, string key, float fallback)
        {
            string v = s?.Get(key);
            if (string.IsNullOrEmpty(v)) return fallback;
            int i = 0;
            v = v.Trim();
            while (i < v.Length && (char.IsDigit(v[i]) || v[i] == '-' || v[i] == '.')) i++;
            return i > 0 && float.TryParse(v.Substring(0, i), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : fallback;
        }

        static Sprite Ship(int l, int t, int r, int b) => VcoUi.Sprites.Sub("ship", l, t, r, b);

        VcoWindow Build070(Sprite frame)
        {
            _wide = Ui != null ? Mathf.Max(0, Mathf.Round(Ui.Panel<CharacterPanel>().SheetWidth070() - 348)) : 0;
            _scale = W / 349f;
            var w = UiKit.Panel("fleetSheet", null, W, SheetH + GoodsArtH * _scale, 675, 110, false);
            var frameRect = (RectTransform)w.transform;
            frameRect.anchorMin = frameRect.anchorMax = frameRect.pivot = Vector2.one;
            // the character sheet's place (CharacterPanel: -1, -110): the two mast headers stand at one height
            frameRect.anchoredPosition = new Vector2(-1, -110);
            frameRect.sizeDelta = new Vector2(W, SheetH + GoodsArtH * _scale);
            var own = w.GetComponent<Image>();
            if (own != null) own.color = new Color(0, 0, 0, 0.001f); // the art is the frame; keep the window hit area
            // the sheet's title band and purple interior (ship.tga, frame 12..345 x 22..203 and 208..322) are see-through, as the
            // 0.70 window over the 3D scene; the HUD under the windows (the quest tracker, the sea figures) showed through the
            // ship preview and the title (rc10 screenshot). An opaque backing of the interior purple under the art keeps the look
            // and hides what is behind.
            foreach (var (top, bottom) in new[] { (22f, 204f), (208f, 323f) })
                UiKit.Image(w.transform, "backing" + top, 12, top, 334 + _wide, bottom - top, UiStyle.White, new Color32(4, 0, 16, 255)).raycastTarget = false;
            SheetArt(w.transform, frame);
            // title as the character sheet's "Stats" (BBO: both titles in the same italic gold)
            var title = UiKit.Label(w.transform, 0, 29, W, 18, "Ship Property", 14, CharacterPanel.TitleColor, TextAnchor.UpperCenter, "lblTitle");
            title.fontStyle = FontStyle.Italic;
            var close = UiKit.IconButton(w.transform, W - 25, 26, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            var over = VcoUi.Sprites.Draw("BTN_INTO_CLOSEWINDOW");
            if (over != null) { close.transition = Selectable.Transition.SpriteSwap; close.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = VcoUi.Sprites.Draw("BTN_ENABLE_CLOSEWINDOW") ?? over }; }
            w.Add("btnClose", (RectTransform)close.transform);

            var ini = ShipIni;
            // the model box: the purple area under the title band (frame y 48..204); [Ship] equipment coordinates are
            // relative to it (SAF0 y 24 + 24 = its top edge, the bottom row y 116 + 24 + 36 + bar ends above the rule at 205)
            const float box = 24;
            _model = new GameObject("model", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var mrt = (RectTransform)_model.transform;
            mrt.SetParent(w.transform, false);
            mrt.anchorMin = mrt.anchorMax = new Vector2(0, 1);
            mrt.pivot = new Vector2(0, 1);
            mrt.anchoredPosition = new Vector2(48, -48);
            mrt.sizeDelta = new Vector2(240 + _wide, 92);
            // left-drag turns the ship (it does not turn by itself); each opening shows it at the three-quarter view again
            _model.raycastTarget = true;
            _model.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_model.gameObject, deg => { if (_dollRig != null) _dollRig.Turn(deg); });
            _type = UiKit.Label(w.transform, 52, 50, 232 + _wide, 14, "", 11, UiStyle.Value, TextAnchor.UpperCenter, "lblShipType");
            _name = UiKit.Label(w.transform, 52, 63, 232 + _wide, 14, "", 11, UiStyle.Text, TextAnchor.UpperCenter, "lblShipName");
            FitText.Apply(_type, 230 + _wide);
            FitText.Apply(_name, 230 + _wide);

            for (int i = 0; i < Saf.Length; i++)
            {
                float x = Num(ini, "SAF" + i + ".x", 10), y = Num(ini, "SAF" + i + ".y", 24 + i * 46) + box;
                string draw = ini?.Get("SAF" + i)?.Trim();
                var cell = Cell(w.transform, x, y, "SAF" + i, VcoUi.Sprites.Draw(string.IsNullOrEmpty(draw) ? Saf[i].Draw : draw));
                cell.Draggable = false;
                cell.Count.gameObject.AddComponent<Outline>().effectColor = Color.black;
                _saf.Add((cell, Bar(w.transform, x, y + 38), i));
            }

            foreach (var a in Arms)
            {
                float x = Num(ini, "SHIP_ARMPOS_" + a.Key + "_X", 50), y = Num(ini, "SHIP_ARMPOS_" + a.Key + "_Y", 116) + box;
                // widened sheet: the right column moves with the frame, the bottom row spreads over the wider model box
                x = x >= 290 ? x + _wide : Mathf.Round(50 + (x - 50) * (240 + _wide) / 240);
                var cell = Cell(w.transform, x, y, "arm" + a.Slot, a.Draw != null ? VcoUi.Sprites.Draw(a.Draw) : null);
                if (ShipCells.Auxiliary(a.Slot)) _shields[a.Slot] = Shield(cell);
                cell.View = 10;
                cell.Index = a.Slot;
                cell.Tag = a.Slot;
                // fitted gear, cannons included (one stack a side), comes off into the bag by a right-click, a double click
                // or by picking it up and dropping it on the bag, the ship's goods page or outside the windows (in port only:
                // the server says so at sea). Player report "can't seem to take cannons off the ship": the cannon cells had
                // no handler at all.
                cell.Draggable = true;
                cell.RightClick = s => { if (s.HasItem) Client?.UseItem(10, s.Index); };
                cell.DoubleClick = cell.RightClick;
                cell.DroppedOutside = cell.RightClick;
                // a ram / hook / salvaged cannon from the bag is fitted by the server's right-click rule (FitShipArm)
                // (the bag tabs 1-3, or the ship's Equip / Article pages 6-7 where bought and unfitted gear waits)
                // an auxiliary article goes into the auxiliary cell it is dropped on, also from another one (the server's FitShipCell)
                cell.Accepts = (target, source) => source.HasItem && (source.View == 10 ? ShipCells.Moves(target, source)
                    : (source.View >= 1 && source.View <= 3 || source.View == ViewId.ShipEquip || source.View == ViewId.ShipArticle) && IsShipGear(source.Payload as IDictionary<string, object>));
                cell.Dropped = (target, source) =>
                {
                    if (!cell.Accepts(target, source)) return;
                    if (ShipCells.Kind(source.Payload as IDictionary<string, object>).Length > 0 && ShipCells.Auxiliary(target.Index)) ShipCells.Send(target, source);
                    else Client?.UseItem(source.View, source.Index);
                };
                // at a shop a click sells mines straight from their cell; the other gear has to come off first (the server says so)
                if (ShipCells.Auxiliary(a.Slot)) { cell.ClickFirst = s => ShipCells.HoldsMines(s) && SellFirst(s); cell.LeftClick = s => { if (ShipCells.HoldsMines(s)) SellFirst(s); }; }
                _arms.Add(cell);
                FitLight.Watch(cell);
                _armBars.Add((cell, Bar(w.transform, x, y + 38)));
            }

            BuildLevels(w.transform, ini);
            BuildAttribs(w.transform, ini);
            BuildGoods(w);
            return w;
        }

        /// <summary>
        /// The ship.tga sheet, widened by _wide as the character sheet is (CharacterPanel.SheetArt): the upper part (mast header,
        /// title band, model box) repeats the same plain band 215..295, so both mast headers look alike; the lower part widens
        /// the two columns of the attribute table by half each (bands 200..240 and 300..335 of their own plain interior).
        /// </summary>
        void SheetArt(Transform w, Sprite sheet)
        {
            if (_wide <= 0) { UiKit.Image(w, "sheet", 0, 0, 348, SheetH, sheet, Color.white); return; }
            float e1 = Mathf.Floor(_wide / 2);
            SheetStrip(w, sheet, 0, LowerY, new[] { (215f, 295f, _wide) }, "sheetTop");
            SheetStrip(w, sheet, LowerY, SheetH, new[] { (200f, 240f, e1), (300f, 335f, _wide - e1) }, "sheetLow");
        }

        /// <summary>The strip y0..y1 of the sheet in pieces: at each cut (From) the band From..To is repeated for Extra pixels
        /// and the rest of the strip moves right.</summary>
        static void SheetStrip(Transform w, Sprite sheet, float y0, float y1, (float From, float To, float Extra)[] cuts, string name)
        {
            float src = 0, at = 0;
            int n = 0;
            foreach (var c in cuts)
            {
                SheetPiece(w, sheet, src, c.From, y0, y1, at, name + n++);
                at += c.From - src;
                src = c.From;
                for (float left = c.Extra; left > 0.01f;)
                {
                    float pw = Mathf.Min(c.To - c.From, left);
                    SheetPiece(w, sheet, c.From, c.From + pw, y0, y1, at, name + n++);
                    at += pw;
                    left -= pw;
                }
            }
            SheetPiece(w, sheet, src, 348, y0, y1, at, name + n);
        }

        static void SheetPiece(Transform w, Sprite sheet, float x0, float x1, float y0, float y1, float at, string name)
        {
            var r = sheet.textureRect;
            float kx = r.width / 348f, ky = r.height / SheetH; // HD sheets are larger
            // texture rects count from the bottom
            var s = Sprite.Create(sheet.texture, new Rect(r.x + x0 * kx, r.y + r.height - y1 * ky, (x1 - x0) * kx, (y1 - y0) * ky), new Vector2(0, 1), sheet.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            UiKit.Image(w, name, at, y0, x1 - x0, y1 - y0, s, Color.white);
        }

        static ItemSlot Cell(Transform parent, float x, float y, string name, Sprite empty)
        {
            var (dx, dy, _) = empty != null ? SlotFit.RimIn(Mathf.RoundToInt(empty.rect.width), Mathf.RoundToInt(empty.rect.height)) : (0, 0, 0);
            var cell = UiKit.Slot(parent, x + dx, y + dy, SlotFit.Rim, true, name);
            if (empty != null) { cell.Frame.sprite = UiKit.RimOf(empty); cell.Frame.type = Image.Type.Simple; cell.Frame.color = Color.white; }
            return cell;
        }

        /// <summary>Our shield in an empty auxiliary cell (StreamingAssets/OpenVCO/ship-auxiliary.png, tools/ship-window-art).</summary>
        static Image Shield(ItemSlot cell)
        {
            var sprite = ShipCells.Shield;
            if (sprite == null) return null;
            var shield = UiKit.Image(cell.transform, "emptyAuxiliary", 2, 2, 32, 32, sprite, Color.white);
            shield.preserveAspect = true;
            shield.raycastTarget = false;
            shield.transform.SetSiblingIndex(0);
            return shield;
        }

        /// <summary>The bar strip under a ship.tga cell (4,42..41,48) with a fill.</summary>
        static Image Bar(Transform parent, float x, float y)
        {
            var bg = UiKit.Image(parent, "bar", x, y, 37, 6, Ship(4, 42, 41, 48) ?? UiStyle.White, Ship(4, 42, 41, 48) != null ? Color.white : new Color(0.1f, 0.1f, 0.1f));
            var fill = UiKit.Image(bg.transform, "fill", 2, 2, 33, 2, UiStyle.White, new Color(0.25f, 0.75f, 0.25f));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0;
            bg.gameObject.SetActive(false);
            return fill;
        }

        static void SetBar(Image fill, int now, int max)
        {
            bool show = max > 0;
            fill.transform.parent.gameObject.SetActive(show);
            if (!show) return;
            float r = Mathf.Clamp01((float)now / max);
            fill.fillAmount = r;
            fill.color = r > 0.5f ? new Color(0.25f, 0.75f, 0.25f) : r > 0.2f ? new Color(0.9f, 0.7f, 0.15f) : new Color(0.85f, 0.15f, 0.1f);
        }

        static bool IsShipGear(IDictionary<string, object> item) => UiText.IsShipGear(item);

        /// <summary>The mast and helm fitted to the flagship (ShipPartText).</summary>
        static string Parts => UiText.Str(UiData.Item(ViewId.Ship, 1), "ShipParts");

        static string Fitted(string line) => line.Length > 0 ? "\n<color=" + UiTooltip.Bright + ">" + line + "</color>" : "";

        string SafTip(int i)
        {
            var ship = UiData.Item(ViewId.Ship, 1);
            if (ship == null) return Saf[i].Tip;
            string extra = i == 0 && UiText.Int(ship, "NumSailorBad") > 0 ? "\n" + UiText.Int(ship, "NumSailorBad") + " wounded" : i == 1 ? Fitted(ShipPartText.Mast(Parts)) : "";
            return "<color=" + UiTooltip.Yellow + ">" + Saf[i].Tip + "</color>\n" + UiText.Int(ship, Saf[i].Now) + " / " + UiText.Int(ship, Saf[i].Max) + extra;
        }

        /// <summary>ShipAttribT0-2: icon (Photo x 16), box (Wnd x 52) every ShipAttribT_Height from y 214: "Maneuverability LV: n"
        /// and the experience to the next level on the ship.tga bar.</summary>
        void BuildLevels(Transform w, IniSection ini)
        {
            float px = Num(ini, "ShipAttribT_Photo.x", 16), py = Num(ini, "ShipAttribT_Photo.y", 214);
            float bx = Num(ini, "ShipAttribT_Wnd.x", 52), by = Num(ini, "ShipAttribT_Wnd.y", 214), step = Num(ini, "ShipAttribT_Height", 35);
            var capColor = IniColor(ini?.Get("ShipAttribT_DefaultCaptionColor"), UiStyle.Caption);
            var valColor = IniColor(ini?.Get("ShipAttribT_DefaultValueColor"), UiStyle.Value);
            string[] fallback = { "Maneuverability LV:", "Military Equipment LV:", "Structure LV:" };
            int[][] icons = { new[] { 4, 101, 37, 134 }, new[] { 4, 137, 37, 170 }, new[] { 4, 173, 37, 206 } };
            for (int i = 0; i < 3; i++)
            {
                string caption = Caption(ini?.Get("ShipAttribT" + i + ".Caption") ?? fallback[i]);
                Sprite icon = null;
                string tex = ini?.Get("ShipAttribT" + i + ".Image")?.Trim();
                string rect = ini?.Get("ShipAttribT" + i + ".image.Rect");
                if (!string.IsNullOrEmpty(tex) && !string.IsNullOrEmpty(rect))
                {
                    var p = rect.Split(',');
                    string name = System.IO.Path.GetFileNameWithoutExtension(tex.Replace('\\', '/'));
                    if (p.Length >= 4 && int.TryParse(p[0].Trim(), out int l) && int.TryParse(p[1].Trim(), out int t) && int.TryParse(p[2].Trim(), out int r) && int.TryParse(p[3].Trim(), out int b))
                        icon = VcoUi.Sprites.Sub(name, l, t, r, b);
                }
                icon = icon ?? Ship(icons[i][0], icons[i][1], icons[i][2], icons[i][3]);
                float y = py + i * step;
                if (icon != null) UiKit.Image(w, "levelIcon" + i, px, y, 32, 32, icon, Color.white);
                float yy = by + i * step;
                // caption cut to the box ("Maneuvera.." as the 1.21 capture), the level in the value colour after it
                var cap = UiKit.Label(w, bx + 2, yy + 2, 70, 13, caption, 10, capColor, TextAnchor.UpperLeft, "level" + i);
                FitText.Apply(cap, 68);
                var level = UiKit.Label(w, bx + 70, yy + 2, 16, 13, "", 10, valColor, TextAnchor.UpperRight, "levelValue" + i);
                var barBg = UiKit.Image(w, "levelBar" + i, bx + 4, yy + 17, 78, 11, UiStyle.White, new Color(0, 0, 0, 0.6f));
                var fill = UiKit.Image(barBg.transform, "fill", 1, 1, 76, 9, Ship(45, 101, 121, 107) ?? UiStyle.White, Ship(45, 101, 121, 107) != null ? Color.white : new Color(0.1f, 0.35f, 0.75f));
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                var exp = UiKit.Label(barBg.transform, 0, -1, 78, 12, "", 9, Color.white, TextAnchor.MiddleCenter, "exp");
                exp.gameObject.AddComponent<Outline>().effectColor = Color.black;
                UiTooltip.Attach(cap, () => caption);
                _levels.Add((level, fill, exp));
            }
        }

        /// <summary>ShipAttrib0-n at ShipAttrib.x/y, ShipAttribWidth wide: as many columns as fit the sheet (0.70: two of 100 on
        /// the 2 x 6 table painted at 144..341 x 212..317; 1.21: three of 64), row-major in ini order.</summary>
        void BuildAttribs(Transform w, IniSection ini)
        {
            float x0 = Num(ini, "ShipAttrib.x", 147), y0 = Num(ini, "ShipAttrib.y", 214);
            float cw = Num(ini, "ShipAttribWidth", 100), ch = Num(ini, "ShipAttribHeight", 16);
            var capColor = IniColor(ini?.Get("ShipAttrib_DefaultCaptionColor"), UiStyle.Caption);
            var valColor = IniColor(ini?.Get("ShipAttrib_DefaultValueColor"), UiStyle.Value);
            int n = 0;
            while (n < 24 && !string.IsNullOrEmpty(ini?.Get("ShipAttrib" + n + ".Value"))) n++;
            if (n == 0) return;
            int cols = Mathf.Max(1, Mathf.RoundToInt((344 - x0) / cw));
            int rows = (n + cols - 1) / cols;
            // widened sheet (SheetArt): two columns grow by half of _wide each
            float ColX(int c) => x0 + c * cw + (cols == 2 && c == 1 ? Mathf.Floor(_wide / 2) : 0);
            float ColW(int c) => cw + (cols == 2 ? (c == 0 ? Mathf.Floor(_wide / 2) : _wide - Mathf.Floor(_wide / 2)) : 0);
            // the 0.70 table rows are 17.5 apart (212..317); keep the ini height when the rows would not fit
            float pitch = Mathf.Max(ch, (317 - (y0 - 2)) / rows);
            for (int i = 0; i < n; i++)
            {
                string caption = Caption(ini.Get("ShipAttrib" + i + ".Caption") ?? "").TrimEnd(':', ' ');
                string expr = ini.Get("ShipAttrib" + i + ".Value").Trim();
                float x = ColX(i % cols), colW = ColW(i % cols), y = y0 - 2 + (i / cols) * pitch + (pitch - 14) / 2;
                var cap = UiKit.Label(w, x, y, colW - 30, 14, caption, 10, capColor, TextAnchor.MiddleLeft, "attrib" + i);
                FitText.Apply(cap, colW - 32);
                UiTooltip.Attach(cap, () => expr == "ShipRotate" ? caption + Fitted(ShipPartText.Helm(Parts)) : expr == "S/Level"
                    ? caption + "\nHull tier changes at the shipyard. Sailing, combat and trade raise the three attributes separately."
                    : caption);
                var v = UiKit.Label(w, x + colW - 32, y, 28, 14, "", 11, valColor, TextAnchor.MiddleRight, "value" + i);
                _attribs.Add((expr, v));
            }
        }

        /// <summary>An ini caption: the English build separates words with 0x03 ("Maneuverability\u0003LV:"); captions
        /// without it (1.21 "MaximumCannonAmount:") get their spaces back from UiText.Readable.</summary>
        static string Caption(string raw)
        {
            raw = (raw ?? "").Trim();
            return raw.IndexOf('\u0003') >= 0 ? raw.Replace('\u0003', ' ') : UiText.Readable(raw);
        }

        static Color IniColor(string argb, Color fallback)
        {
            if (string.IsNullOrEmpty(argb)) return fallback;
            var p = argb.Split(',');
            if (p.Length < 4) return fallback;
            if (!byte.TryParse(p[0].Trim(), out byte a) || !byte.TryParse(p[1].Trim(), out byte r) || !byte.TryParse(p[2].Trim(), out byte g) || !byte.TryParse(p[3].Trim(), out byte b)) return fallback;
            return new Color32(r, g, b, a);
        }

        /// <summary>
        /// SHIP-07 (Soldier96 rc8: "there is no load cargo on the ship unlike the player character"): the ship's load bar in the
        /// page footer, placed and drawn as the bag's (InventoryPanel.Footer070: picture at 50,182, track_manload2 at 75,185 with
        /// the roleshipcommon fill) and as BBO's Ship's Attributes footer, with "load/max" on it. The picture is the ship one
        /// beside the bag's in roleshipcommon (Other_00000427_Other_00000428152X36, 33,63..57,85). 0.70 shows the ship's load
        /// only as the "Loading Capacity" figure (dlgShipGoods.xml keeps just the comment of a load bar); the bar is from BBO.
        /// </summary>
        void BuildCargoBar(Transform host)
        {
            const float x = 75, y = 185;
            var pic = VcoUi.Sprites.Draw("Other_00000427_Other_00000428152X36");
            if (pic != null) UiKit.Image(host, "shipPicture", 50, 182, pic.rect.width, pic.rect.height, pic, Color.white);
            var track = VcoUi.Sprites.Draw("track_manload2");
            var bar = track != null
                ? UiKit.Image(host, "cargoLoad", x, y, track.rect.width, track.rect.height, track, Color.white, true)
                : UiKit.Image(host, "cargoLoad", x, y, 105, 14, UiStyle.Frame, new Color(0.1f, 0.08f, 0.05f), true);
            var fillSprite = VcoUi.Sprites.Sub("roleshipcommon", 9, 48, 106, 56);
            var rt = (RectTransform)bar.transform;
            _cargoFill = UiKit.Image(bar.transform, "fill", 3, 3, rt.sizeDelta.x - 8, rt.sizeDelta.y - 6, fillSprite ?? UiStyle.White, fillSprite != null ? Color.white : new Color(0.8f, 0.1f, 0.1f));
            _cargoFill.type = Image.Type.Filled;
            _cargoFill.fillMethod = Image.FillMethod.Horizontal;
            _cargoFill.fillAmount = 0;
            _cargoText = UiKit.Label(bar.transform, 0, 0, rt.sizeDelta.x, rt.sizeDelta.y, "", 9, Color.white, TextAnchor.MiddleCenter, "lblCargoLoad");
            _cargoText.raycastTarget = false;
            _cargoText.gameObject.AddComponent<Outline>().effectColor = Color.black;
            UiTooltip.Attach(bar, () =>
            {
                var ship = UiData.Item(ViewId.Ship, 1);
                return ship == null ? null : "<color=" + UiTooltip.Yellow + ">Cargo load</color>\n" + UiText.Int(ship, "S/Load") + " / " + UiText.Int(ship, "S/LoadMax");
            });
        }

        void RefreshCargoBar(IDictionary<string, object> ship)
        {
            if (_cargoFill == null) return;
            int load = ship != null ? UiText.Int(ship, "S/Load") : 0, max = ship != null ? UiText.Int(ship, "S/LoadMax") : 0;
            _cargoFill.fillAmount = max > 0 ? Mathf.Clamp01((float)load / max) : 0;
            if (_cargoText != null) _cargoText.text = ship != null ? load + "/" + max : "";
        }

        /// <summary>The ship's bag, dlgShipGoods.xml (left 675 top 429 = right under the sheet), as part of this window.</summary>
        void BuildGoods(VcoWindow w)
        {
            _goods = VcoUi.Open("dlgShipGoods");
            Transform host;
            if (_goods != null)
            {
                _goods.Draggable = false;
                var rt = (RectTransform)_goods.transform;
                rt.SetParent(w.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(0, -SheetH);
                rt.localScale = Vector3.one * _scale; // as the character sheet scales its docked bag (CharacterPanel.Dock070)
                for (int i = 0; i < TabNames.Length; i++)
                {
                    int tab = i;
                    _goods.On(TabNames[i], () => { _tab = tab; Refresh(); });
                }
                CaptionTabs(_goods);
                var goods = _goods;
                Core.Loc.Changed += () => { if (goods != null) CaptionTabs(goods); };
                host = rt;
            }
            else
            {
                var node = UiKit.Node(w.transform, "goods", 0, SheetH, 349, GoodsH);
                node.localScale = Vector3.one * _scale;
                var bg = VcoUi.Sprites.Draw("Other_00000259_Other_00001262");
                UiKit.Image(node, "bg", 0, 0, 349, GoodsH, bg ?? UiStyle.Frame, Color.white);
                string[] caps = { "Equip", "Article", "Goods", "Ammunition", "Ship" };
                for (int i = 0; i < caps.Length; i++)
                {
                    int tab = i;
                    var b = UiKit.Button(node, 105 + i * 44, 2, 44, 17, caps[i], () => { _tab = tab; Refresh(); }, TabNames[i]);
                    var t = b.GetComponentInChildren<Text>();
                    if (t != null) { t.fontSize = 10; FitText.Apply(t, 40); }
                }
                host = node;
            }

            // Equip / Article: the 9 x 4 page grid (viewrect 15,25,344,186), cells as the 0.70 bag (InventoryPanel)
            _bagHolder = UiKit.Node(host, "bagCells", 0, 0, 349, GoodsH);
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 9; c++)
                {
                    var at = SlotFit.Bag(c, r);
                    var cell = UiKit.Slot(_bagHolder, at.X, at.Y, SlotFit.BagCell, false, "cell" + (r * 9 + c));
                    cell.ShowDurability = true;
                    cell.Index = r * 9 + c + 1;
                    // right-click: ship equipment (armour, figurehead, ram, hook, net, cannons, mines: ItemType 13) is fitted to the
                    // ship (Soldier96 2026-12-18 SHIP-09: bought and unfitted gear now waits here, not in the bag); any other stack
                    // goes into the bag (provisions stay aboard: the server says so)
                    cell.RightClick = s =>
                    {
                        if (!s.HasItem) return;
                        if (UiText.Int(s.Payload as IDictionary<string, object>, "ItemType") == ShipEquipmentType) Client?.UseItem(s.View, s.Index);
                        else Client?.MoveShipItem(s.View, s.Index, 0);
                    };
                    cell.DoubleClick = cell.RightClick;
                    // dragged out of the windows: thrown away after a confirmation (SHIP-10), as from the bag
                    cell.DroppedOutside = AskThrowAway;
                    cell.ClickFirst = SellFirst;
                    cell.LeftClick = s => SellFirst(s);
                    // a stack dragged from the bag is stowed aboard (SHIP-03; the server checks the ship's load and the room);
                    // a fitted ram / hook dragged back onto the page is taken off into the bag
                    cell.Accepts = (target, source) => source.HasItem && (source.View == 10 || source.View >= ViewId.BagEquip && source.View <= ViewId.BagItems || SlotMoves.Accepts(target, source));
                    cell.Dropped = (target, source) =>
                    {
                        if (!source.HasItem || SlotMoves.Send(target, source)) return;
                        if (source.View == 10) Client?.UseItem(10, source.Index);
                        else if (source.View >= ViewId.BagEquip && source.View <= ViewId.BagItems) Client?.MoveShipItem(source.View, source.Index, target.View);
                    };
                    _bagCells.Add(cell);
                    var lockMark = InventoryPanel.LockedMark((RectTransform)cell.transform, 34);
                    InventoryPanel.LockedTip(lockMark, true);
                    _bagLocks.Add(lockMark);
                }
            // Goods / Ammunition / Ship: the six boxes of grid_6 (roleshipcommon 160,218: boxes at 45 + 46 i, 83)
            _sixHolder = UiKit.Node(host, "sixCells", 0, 0, 349, GoodsH);
            for (int i = 0; i < 6; i++)
            {
                var cell = UiKit.Slot(_sixHolder, 46 + i * 46, 84, SlotFit.Rim, false, "six" + i);
                // a click acts (loads the ammunition, changes the flagship); a drag takes goods or rounds out of the window to
                // throw them away after a confirmation, and in a shop's Sell mode a click sells them (Soldier96 2026-12-18
                // SHIP-10: "u cant sell ammo and goods, nor drop them to destroy them")
                cell.ClickUses = true;
                cell.LeftClick = SixClick;
                // cabin goods that were not bought (and seeds, materials) go into the bag, aboard or beside the Docker
                cell.RightClick = s => { if (s.HasItem && s.View == ViewId.Cargo) Client?.UseItem(ViewId.Cargo, s.Index); };
                cell.DroppedOutside = s => { if (s.View == ViewId.Cargo || s.View == 9) AskThrowAway(s); };
                cell.ClickFirst = SellFirst;
                _sixCells.Add(cell);
            }

            BuildCargoBar(host);

            // shipyard services the sheet kept (the shipyard NPC offers them too): a row under the equipment row of the model
            // box (cells end at y 176, their bars at 184; the rule is at 205), so the footer stays the bag's (load bar, silver).
            // No hire / dismiss: 0.70 dlgShip.xml has only its close button, sailors are the Docker's and the Tavern Keeper's.
            var c2 = (System.Func<GameClient>)(() => Client);
            string[] labels = { "Repair", "Rename", "My ships" };
            System.Action[] acts =
            {
                () => c2()?.RepairShip(),
                () => Ui.Panel<MessageBoxPanel>().Prompt("Please name the ship:", "", n => { if (n.Trim().Length > 0) c2()?.RenameShip(n.Trim()); }),
                () => { var list = Ui.Panel<MyShipsPanel>(); if (list.IsOpen) list.Hide(); else c2()?.Command("FleetList"); },
            };
            string[] names = { "btnRepair", "btnRename", "btnMyShips" };
            float bx = 50, span = 276 + _wide, bw = Mathf.Floor((span - (labels.Length - 1) * 6) / labels.Length);
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UiKit.Button(w.transform, bx + i * (bw + 6), 187, bw, 16, labels[i], acts[i], names[i]);
                var t = b.GetComponentInChildren<Text>();
                if (t != null) { t.fontSize = 10; FitText.Apply(t, bw - 8); }
            }
        }

        const int ShipEquipmentType = 13;

        /// <summary>rc10 player report "you still cant get rid of the ship goods": the drag-out discard (SHIP-10) was not
        /// discoverable; the ship pages, goods and ammunition say how (the 0.70 way: drag it out of the window, confirm).</summary>
        /// <summary>What the right click really does on the ship's Equip and Article pages: equipment is fitted, provisions stay,
        /// everything else goes into the bag. (The bag's own hint promised "use" or "equip" here.)</summary>
        static string ShipPageHint(IDictionary<string, object> item)
            => UiText.Int(item, "ItemType") == ShipEquipmentType || UiText.SeaMermaid(item) || UiText.IsProvision(item) ? UiText.RightClickHint(item)
                : TipText.Hint("Right-click: take it into your bag (aboard or at the Docker)");

        static readonly string DiscardHint = TipText.Hint("Drag it out of the window to destroy it");

        /// <summary>In a shop's (or the shipyard's) Sell mode a click on a ship page, the goods or the ammunition sells it. The catch
        /// lies on the Article page (server ClientSession.FishHold, Soldier96 2026-12-27): the Trader's window has no Sell button, so
        /// a click on caught goods there sells them, as a click on a cabin cell does; with the warehouse open a click on the Article
        /// page stores the stack, as from the bag.</summary>
        bool SellFirst(ItemSlot cell)
        {
            if (!cell.HasItem || cell.View == ViewId.Ship) return false;
            var shop = Ui.Panel<ShopPanel>();
            if (shop.SellMode || cell.View == ViewId.ShipArticle && shop.TraderTakes(cell))
            {
                shop.SellFrom(cell.View, cell);
                return true;
            }
            if (cell.View != ViewId.ShipArticle || !Ui.Panel<WarehousePanel>().IsOpen) return false;
            Client?.ClickItem(cell.View, cell.Index);
            return true;
        }

        /// <summary>"Destroy ...?" for a stack dragged off a ship page, the goods or the magazine (the server's RemoveItem).</summary>
        void AskThrowAway(ItemSlot cell) => PutAway.Ask(Ui, Client, cell);

        void SixClick(ItemSlot cell)
        {
            if (!cell.HasItem || SellFirst(cell)) return;
            int view = TabViews[_tab];
            if (view == 9) Client?.ClickItem(9, cell.Index); // load this ammunition
            else if (view == ViewId.Ship && cell.Index != 1)
            {
                int index = cell.Index;
                string name = UiText.Str(cell.Payload as IDictionary<string, object>, "S/Name", UiText.ItemName(cell.Payload as IDictionary<string, object>));
                Ui.Panel<MessageBoxPanel>().Ask("Make " + name + " your flagship?", () => Client?.ChangeShip(index));
            }
        }

        void Refresh070()
        {
            var ship = UiData.Item(ViewId.Ship, 1);
            if (ship != null)
            {
                string company = CompanyShipPanel.Label(UiText.Int(ship, ItemModels.CompanyShips.Property));
                _type.text = "Ship Type: " + (company.Length > 0 ? company : UiText.Get(UiText.Str(ship, "ShipType")));
                _name.text = "Ship Name: " + UiText.Str(ship, "S/Name", UiText.ItemName(ship));
            }
            else
            {
                _type.text = "You have no ship.";
                _name.text = "Buy one at a shipyard.";
            }
            foreach (var s in _saf)
            {
                int now = ship != null ? UiText.Int(ship, Saf[s.Index].Now) : 0, max = ship != null ? UiText.Int(ship, Saf[s.Index].Max) : 0;
                s.Cell.Count.text = ship != null ? now.ToString() : "";
                s.Cell.Tooltip = SafTip(s.Index);
                SetBar(s.Fill, now, max);
            }
            var view = UiData.View(10);
            for (int i = 0; i < _arms.Count; i++)
            {
                var cell = _arms[i];
                if (view != null && view.Items.TryGetValue(cell.Index, out var item))
                {
                    cell.Set(UiData.ItemIcon(item), UiText.Int(item, "Amount", 1), item, UiText.ItemTooltip(item) + "\n<color=" + UiTooltip.Yellow + ">" + (cell.Index == 4 || cell.Index == 5 ? "Right-click: take this side's cannons off (in port)" : "Right-click: take it off (in port)") + "</color>");
                    SetBar(_armBars[i].Fill, UiText.Int(item, "DFG"), UiText.Int(item, "DFGMax"));
                    if (_shields.TryGetValue(cell.Index, out var under) && under != null) under.enabled = false;
                }
                else
                {
                    cell.Clear();
                    cell.Tooltip = "<color=" + UiTooltip.Yellow + ">" + Arms[i].Tip + "</color>";
                    SetBar(_armBars[i].Fill, 0, 0);
                    if (_shields.TryGetValue(cell.Index, out var shield) && shield != null) shield.enabled = true;
                }
            }
            for (int i = 0; i < _levels.Count; i++)
            {
                var l = _levels[i];
                string[] lv = { "LevelMove", "LevelFight", "LevelLoad" };
                int level = ship != null ? UiText.Int(ship, lv[i]) : 0;
                l.Value.text = ship != null ? level.ToString() : "";
                int exp = ship != null ? UiText.Int(ship, LevelExp[i]) : 0, max = ship != null ? UiText.Int(ship, LevelExpMax[i]) : 0;
                bool capped = level > 0 && max == 0 && ship.ContainsKey(LevelExpMax[i]);
                l.Fill.fillAmount = capped ? 1f : max > 0 ? Mathf.Clamp01((float)exp / max) : 0;
                l.Exp.text = capped ? "MAX" : ship != null ? exp + "/" + max : "";
            }
            foreach (var a in _attribs)
            {
                a.Value.text = ship != null ? AttribValue(ship, a.Expr) : "";
                if (a.Expr != "ShipRotate") continue;
                bool helm = ShipPartText.Helm(Parts).Length > 0;
                if (_plainValue == default) _plainValue = a.Value.color;
                a.Value.color = helm ? new Color32(120, 230, 110, 255) : _plainValue;
            }
            RefreshCargoBar(ship);

            // the bag part
            bool bag = _tab < 2;
            if (_goods != null)
                for (int i = 0; i < 5; i++)
                {
                    _goods.SetVisible("page" + i, i == _tab);
                    var b = _goods.Find(TabNames[i]);
                    var img = b != null ? b.GetComponent<Image>() : null;
                    if (img != null) img.color = i == _tab ? Color.white : new Color(0.6f, 0.6f, 0.6f);
                    if (b != null && i == _tab) b.SetAsLastSibling();
                }
            _bagHolder.gameObject.SetActive(bag);
            _sixHolder.gameObject.SetActive(!bag);
            _bagHolder.SetAsLastSibling();
            _sixHolder.SetAsLastSibling();
            int tabView = TabViews[_tab];
            if (bag)
            {
                // the ship's own Equip (6) / Article (7) page, its slots as the server numbers them
                var v = UiData.View(tabView);
                int capacity = v != null && v.Capacity > 0 ? v.Capacity
                    : tabView == ViewId.ShipEquip ? ViewId.ShipEquipSlots : _articleSlots > 0 ? _articleSlots : ViewId.ShipArticleBaseSlots;
                for (int k = 0; k < _bagCells.Count; k++)
                {
                    var cell = _bagCells[k];
                    cell.View = tabView;
                    cell.Index = k + 1;
                    bool locked = cell.Index > capacity;
                    cell.Draggable = !locked;
                    _bagLocks[k].SetActive(locked);
                    cell.enabled = !locked;
                    var item = locked ? null : UiData.Item(cell.View, cell.Index);
                    if (item != null)
                        cell.Set(UiData.ItemIcon(item), UiText.Int(item, "Amount", 1), item, UiText.ItemTooltip(item) + ShipPageHint(item) + DiscardHint);
                    else cell.Clear();
                }
                if (tabView == ViewId.ShipArticle && v != null && capacity != _articleSlots) _articleSlots = InventoryPanel.Grown(_bagCells, _articleSlots, capacity);
            }
            else
            {
                var items = UiData.Items(tabView);
                for (int i = 0; i < _sixCells.Count; i++)
                {
                    var cell = _sixCells[i];
                    cell.View = tabView;
                    cell.Draggable = tabView == ViewId.Cargo || tabView == 9;
                    if (i < items.Count)
                    {
                        var it = items[i].Value;
                        cell.Index = items[i].Key;
                        string tip = UiText.ItemTooltip(it);
                        if (tabView == ViewId.Ship) tip = (cell.Index == 1 ? "<color=" + UiTooltip.Yellow + ">Flagship</color>\n" : "") + "<b>" + UiText.Str(it, "S/Name", UiText.ItemName(it)) + "</b>\n" + (UiText.Int(it, ItemModels.CompanyShips.Property) is var mark && mark > 0 ? CompanyShipPanel.Label(mark) + "\n" : "") + UiText.Get(UiText.Str(it, "ShipType"))
                            + "\nHull " + UiText.Int(it, "S/HP") + "/" + UiText.Int(it, "S/MaxHP") + (cell.Index == 1 ? "" : "\n<color=" + UiTooltip.Yellow + ">Click: make it the flagship</color>") + string.Concat(ShipPartText.Lines(UiText.Str(it, "ShipParts")).ConvertAll(Fitted));
                        else if (tabView == 9) tip += "\n<color=" + UiTooltip.Yellow + ">Click: load this ammunition</color>" + DiscardHint;
                        else if (tabView == ViewId.Cargo) tip += (UiText.Int(it, "Cost") > 0 ? TipText.Hint("Sell it to a Trader") : TipText.Hint("Right-click: take it into your bag (aboard or at the Docker)")) + DiscardHint;
                        cell.Set(UiData.ItemIcon(it), UiText.Int(it, "Amount", 1), it, tip);
                    }
                    else cell.Clear();
                }
            }
            var self = UiData.Self;
            if (self != null && _goods != null) _goods.SetText("lblMoney", UiText.Money(self.Int("Money")));
        }

        Color _plainValue;

        /// <summary>A [Ship] ShipAttribN.Value: property names joined by '/' ("S/LoadMax" is one name; values the server
        /// does not send read 0). ShipRotate falls back to S/RotSpeed.</summary>
        static string AttribValue(IDictionary<string, object> ship, string expr)
        {
            if (ship.ContainsKey(expr)) return UiText.Int(ship, expr).ToString();
            if (expr == "ShipRotate") return UiText.Int(ship, "S/RotSpeed").ToString();
            return "0";
        }

        // ==== legacy (1.21 install without ship.tga): the code-framed sheet ===============================================

        Text _stats;
        readonly List<ItemSlot> _cargo = new List<ItemSlot>(), _guns = new List<ItemSlot>(), _ammo = new List<ItemSlot>();
        RectTransform _ships;
        ItemSlot _flag;

        VcoWindow BuildLegacy()
        {
            var w = UiKit.Panel("fleetSheet", null, 349, 511, 675, 115, false, VcoUi.Sprites.Draw("Other_00000251_Other_00000269"));
            CharacterPanel.BigWindowChrome(w, "Ship");
            _flag = UiKit.Slot(w.transform, 18, 54, 40, true, "flagship");
            _flag.Draggable = false;
            _stats = UiKit.Label(w.transform, 66, 52, 270, 120, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "stats", true);
            UiKit.Label(w.transform, 18, 176, 100, 14, "Cargo", 12, UiStyle.Gold);
            for (int i = 0; i < ViewId.CargoSlots; i++) _cargo.Add(LegacyCell(w, 18 + i * 42, 192, ViewId.Cargo));
            UiKit.Label(w.transform, 18, 236, 100, 14, "Cannons", 12, UiStyle.Gold);
            for (int i = 0; i < 6; i++) _guns.Add(LegacyCell(w, 18 + i * 42, 252, 10));
            UiKit.Label(w.transform, 18, 296, 100, 14, "Ammunition", 12, UiStyle.Gold);
            for (int i = 0; i < 6; i++) _ammo.Add(LegacyCell(w, 18 + i * 42, 312, 9));
            UiKit.Label(w.transform, 18, 356, 200, 14, "Your ships", 12, UiStyle.Gold);
            _ships = UiKit.ScrollList(w.transform, 14, 372, 322, 90, out _, "ships");
            var c = (System.Func<GameClient>)(() => Client);
            UiKit.Button(w.transform, 16, 470, 75, 22, "Repair", () => c()?.RepairShip(), "btnRepair");
            UiKit.Button(w.transform, 96, 470, 75, 22, "Rename", () => Ui.Panel<MessageBoxPanel>().Prompt("Please name the ship:", "", n => { if (n.Trim().Length > 0) c()?.RenameShip(n.Trim()); }), "btnRename");
            return w;
        }

        static ItemSlot LegacyCell(VcoWindow w, float x, float y, int view)
        {
            var s = UiKit.Slot(w.transform, x, y, 36, true, "v" + view);
            s.View = view;
            s.Draggable = false;
            return s;
        }

        void RefreshLegacy()
        {
            var ship = UiData.Item(ViewId.Ship, 1);
            if (ship != null)
            {
                _flag.Set(UiData.ItemIcon(ship), 0, ship, UiText.ItemTooltip(ship));
                _stats.text = "<b><color=#ffd66e>" + UiText.Str(ship, "S/Name", UiText.ItemName(ship)) + "</color></b>  <color=#b2ad8a>" + UiText.Get(UiText.Str(ship, "ShipType")) + "</color>"
                    + "\nHull " + UiText.Int(ship, "S/HP") + "/" + UiText.Int(ship, "S/MaxHP") + "    Sail " + UiText.Int(ship, "S/SailHP") + "/" + UiText.Int(ship, "S/MaxSailHP")
                    + "\nSailors " + UiText.Int(ship, "NumSailor") + "/" + UiText.Int(ship, "NumSailorMax") + (UiText.Int(ship, "NumSailorBad") > 0 ? "  (" + UiText.Int(ship, "NumSailorBad") + " wounded)" : "")
                    + "\nGuns " + UiText.Int(ship, "S/NumCannonL") + " port / " + UiText.Int(ship, "S/NumCannonR") + " starboard"
                    + "\nCargo " + UiText.Int(ship, "S/Load") + "/" + UiText.Int(ship, "S/LoadMax") + "    Turn " + UiText.Int(ship, "S/RotSpeed")
                    + "\nLevels: sailing " + UiText.Int(ship, "LevelMove") + ", battle " + UiText.Int(ship, "LevelFight") + ", load " + UiText.Int(ship, "LevelLoad")
                    + "\nProvisions " + (UiData.Self?.Int("SupplySum") ?? 0) + "  (" + (UiData.Self?.Int("SupplyDay") ?? 0) + " days)";
            }
            else { _flag.Clear(); _stats.text = "You have no ship. Buy one at a shipyard."; }
            Fill(_cargo, ViewId.Cargo);
            Fill(_guns, 10);
            Fill(_ammo, 9);
            UiKit.Clear(_ships);
            foreach (var pair in UiData.Items(ViewId.Ship))
            {
                int index = pair.Key;
                var s = pair.Value;
                bool flagship = index == 1;
                UiKit.Row(_ships, (flagship ? "<color=#ffd66e>" + Core.Loc.Tr("[Flagship]") + "</color> " : "<color=#b2ad8a>" + Core.Loc.Tr("[Make flagship]") + "</color> ") + UiText.Str(s, "S/Name", UiText.ItemName(s))
                    + "   <color=#b2ad8a>" + UiText.Get(UiText.Str(s, "ShipType")) + "  " + Core.Loc.Tr("hull") + " " + UiText.Int(s, "S/HP") + "/" + UiText.Int(s, "S/MaxHP") + "</color>",
                    flagship ? (System.Action)null : () => Client?.ChangeShip(index), UiStyle.Text, 12, 18);
            }
        }

        static void Fill(List<ItemSlot> cells, int view)
        {
            var items = UiData.Items(view);
            for (int i = 0; i < cells.Count; i++)
            {
                if (i < items.Count) { cells[i].Index = items[i].Key; cells[i].Set(UiData.ItemIcon(items[i].Value), UiText.Int(items[i].Value, "Amount", 1), items[i].Value, UiText.ItemTooltip(items[i].Value)); }
                else cells[i].Clear();
            }
        }
    }

    /// <summary>
    /// The flagship rendered into a texture for Ship Property (like the character's <see cref="PaperDoll"/>): a ShipFactory
    /// copy far below the world on its own layer and camera, scaled to a fixed size, riding a gentle swell. It shows the
    /// three-quarter view and turns only by <see cref="Turn"/> (left-drag on the picture).
    /// </summary>
    public sealed class ShipDoll : MonoBehaviour
    {
        const int Layer = 30;
        // apart from the paper doll (0, -2000, 0) so neither camera sees the other's model
        static readonly Vector3 Origin = new Vector3(3000, -2000, 0);
        /// <summary>Shows this hull model instead of the flagship (the rebuild window's preview); 0 = the flagship.</summary>
        public int ModelOverride;
        /// <summary>Ship properties shown instead of the flagship's (the dye window's preview: S/SailTex, S/Color).</summary>
        public readonly System.Collections.Generic.Dictionary<string, int> Overrides = new System.Collections.Generic.Dictionary<string, int>();
        /// <summary>A sea under the ship, in daylight at any hour, turning by so many degrees a second, or one picture only.</summary>
        public bool Sea, Daylight, Still;
        public float Spin;
        GameObject _sea;
        int _stands;
        const float Size = 4f;
        public RenderTexture Texture { get; private set; }
        Camera _cam;
        Transform _pivot;
        GameObject _model;
        string _key;
        const float View = 215f;
        float _yaw = View, _layerCheck;
        Vector3 _half = Vector3.one;
        public bool Active { get => gameObject.activeSelf; set => gameObject.SetActive(value); }

        public static ShipDoll Create(float width, float height) => Create(width, height, Origin);

        /// <summary>A doll at its own place (two dolls must stand apart: each camera sees the whole layer).</summary>
        public static ShipDoll Create(float width, float height, Vector3 origin)
        {
            var go = new GameObject("[ShipDoll]");
            DontDestroyOnLoad(go);
            go.transform.position = origin;
            var d = go.AddComponent<ShipDoll>();
            int w = Mathf.Max(64, Mathf.RoundToInt(width * 2)), h = Mathf.Max(32, Mathf.RoundToInt(height * 2));
            d.Texture = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { name = "shipdoll" };
            d._pivot = new GameObject("pivot").transform;
            d._pivot.SetParent(go.transform, false);
            var camGo = new GameObject("shipDollCamera");
            camGo.transform.SetParent(go.transform, false);
            d._cam = camGo.AddComponent<Camera>();
            d._cam.targetTexture = d.Texture;
            d._cam.clearFlags = CameraClearFlags.SolidColor;
            d._cam.backgroundColor = new Color(0, 0, 0, 0);
            d._cam.cullingMask = 1 << Layer;
            d._cam.fieldOfView = 22f;
            d._cam.nearClipPlane = 0.1f;
            d._cam.farClipPlane = 60f;
            d._cam.aspect = (float)w / h;
            if (Camera.main != null) Camera.main.cullingMask &= ~(1 << Layer);
            return d;
        }

        void Update()
        {
            var ship = ModelOverride != 0 ? null : UiData.Item(ViewId.Ship, 1);
            int model = ModelOverride != 0 ? ModelOverride : ship != null ? UiText.Int(ship, "ShipModel", UiText.Int(ship, "Model")) : 0;
            if (model == 0 && UiData.Self != null && ShipFactory.IsShipModel(EntityView.ModelOf(UiData.Self))) model = EntityView.ModelOf(UiData.Self);
            System.Func<string, int?> prop = n => Overrides.TryGetValue(n, out int over) ? over : ship != null && ship.ContainsKey(n) ? UiText.Int(ship, n) : (int?)null;
            string key = model != 0 && ShipFactory.IsShipModel(model) ? ShipFactory.Key(model, prop) : "";
            if (key != _key && (key.Length == 0 || ShipFactory.Ready(model, prop))) { Build(model, prop, key); _stands = 0; }
            if (Still) { _cam.enabled = _model != null && _stands < 3; if (_model != null) _stands++; }
            else if (_model != null)
            {
                float t = Time.unscaledTime;
                _yaw = Mathf.Repeat(_yaw + Spin * Time.unscaledDeltaTime, 360f);
                // a gentle swell: rise and fall, a little roll and pitch
                _pivot.localPosition = new Vector3(0, Mathf.Sin(t * 1.1f) * 0.06f, 0);
                _pivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.8f) * 1.5f, _yaw, Mathf.Sin(t * 0.95f + 1f) * 2.5f);
                if (t > _layerCheck) { _layerCheck = t + 1f; SetLayer(); }
            }
            if (Camera.main != null && (Camera.main.cullingMask & (1 << Layer)) != 0) Camera.main.cullingMask &= ~(1 << Layer);
        }

        void OnEnable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Before;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += After;
        }

        void OnDisable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Before;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= After;
        }

        Color _tint;
        void Before(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam)
        {
            if (!Daylight || cam != _cam) return;
            _tint = Shader.GetGlobalColor("_VcoUnbakedTint");
            Shader.SetGlobalColor("_VcoUnbakedTint", Color.white);
        }

        void After(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam)
        {
            if (Daylight && cam == _cam) Shader.SetGlobalColor("_VcoUnbakedTint", _tint);
        }

        static Mesh _water;
        static Material _waterMat;

        /// <summary>A round sheet of sea about the ship, paler towards the sky at its edge.</summary>
        void Water(float level)
        {
            if (_water == null)
            {
                var v = new System.Collections.Generic.List<Vector3>(); var c = new System.Collections.Generic.List<Color>(); var t = new System.Collections.Generic.List<int>(); var n = new System.Collections.Generic.List<Vector3>();
                float[] rings = { 0, 4, 9, 18, 34, 58 };
                Color near = new Color(0.010f, 0.040f, 0.085f), far = new Color(0.107f, 0.216f, 0.319f);
                const int around = 24;
                for (int r = 0; r < rings.Length; r++)
                    for (int i = 0; i <= around; i++)
                    {
                        float a = i * Mathf.PI * 2 / around;
                        v.Add(new Vector3(Mathf.Cos(a) * rings[r], 0, Mathf.Sin(a) * rings[r])); n.Add(Vector3.up);
                        c.Add(Color.Lerp(near, far, r / (rings.Length - 1f)));
                        if (r == 0 || i == 0) continue;
                        int p = r * (around + 1) + i, q = p - around - 1;
                        t.AddRange(new[] { p, p - 1, q, q, p - 1, q - 1 });
                    }
                _water = new Mesh { name = "doll sea" };
                _water.SetVertices(v); _water.SetNormals(n); _water.SetColors(c); _water.SetUVs(0, new Vector2[v.Count]); _water.SetUVs(2, new Vector4[v.Count]); _water.SetTriangles(t, 0);
                _waterMat = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = "doll sea" };
                _waterMat.SetFloat("_VcoModelFade", 0f);
            }
            if (_sea == null)
            {
                _sea = new GameObject("sea") { layer = Layer };
                _sea.transform.SetParent(transform, false);
                _sea.AddComponent<MeshFilter>().sharedMesh = _water;
                var mr = _sea.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _waterMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _sea.transform.localPosition = new Vector3(0, level, 0);
        }

        /// <summary>Turns the ship by degrees (left-drag on the picture).</summary>
        public void Turn(float degrees) => _yaw = Mathf.Repeat(_yaw + degrees, 360f);

        /// <summary>Back to the three-quarter view.</summary>
        public void ResetView() => _yaw = View;

        void Build(int model, System.Func<string, int?> prop, string key)
        {
            _key = key;
            if (_model != null) Destroy(_model);
            _model = null;
            if (key.Length == 0) return;
            _pivot.localPosition = Vector3.zero;
            _pivot.localRotation = Quaternion.identity;
            _pivot.localScale = Vector3.one;
            GameObject go;
            try { go = ShipFactory.Instantiate(model, prop, _pivot); }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] ship doll: " + e.Message); return; }
            if (go == null) return;
            _model = go;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var info = go.GetComponent<ShipModel>();
            if (info != null && info.Seafoam != null && !Sea) info.Seafoam.enabled = false; // no water band without a sea
            foreach (var trail in go.GetComponentsInChildren<TrailRenderer>(true)) trail.enabled = false;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
            SetLayer();

            // centre the hull at the pivot and scale its length to Size
            Bounds b = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is TrailRenderer || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!any) return;
            go.transform.position -= b.center - _pivot.position;
            float length = Mathf.Max(b.size.x, b.size.z, 0.01f);
            float s = Size / length;
            _pivot.localScale = Vector3.one * s;
            _half = b.extents * s;

            // frame it: the whole ship from a little above, whichever way it faces while turning
            float vHalf = Mathf.Max(_half.y, 0.3f) * 1.04f, hHalf = Mathf.Max(_half.x, _half.z) * 0.98f;
            float vFov = _cam.fieldOfView * Mathf.Deg2Rad * 0.5f;
            float hFov = Mathf.Atan(Mathf.Tan(vFov) * _cam.aspect);
            float dist = Mathf.Max(vHalf / Mathf.Tan(vFov), hHalf / Mathf.Tan(hFov)) + hHalf * 0.3f;
            if (Sea)
            {
                // from a boat: the horizon behind the hull, the masts against the sky
                float level = go.transform.position.y - _pivot.position.y; // the model's own y 0 is the water line
                Water(level);
                float eye = level + _half.y * 0.34f;
                _cam.transform.localPosition = new Vector3(0, eye, -dist);
                _cam.transform.localRotation = Quaternion.Euler(Mathf.Atan2(eye, dist) * Mathf.Rad2Deg, 0, 0);
                return;
            }
            if (Still) { _pivot.localRotation = Quaternion.Euler(0, _yaw, 0); }
            var rot = Quaternion.Euler(10f, 0, 0);
            _cam.transform.localRotation = rot;
            _cam.transform.localPosition = rot * new Vector3(0, 0, -dist);
        }

        void SetLayer()
        {
            if (_model == null) return;
            foreach (var t in _model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        }

        void OnDestroy()
        {
            if (Texture != null) Texture.Release();
        }
    }
}

using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The bag (DlgRoleGoods.xml, docked bottom-right above the wheel): Equipment / Article / Item tabs = views 1-3 of 18
    /// cells, the load gauge and silver. Right-click (or double-click) uses or equips. Moving (sticky pick-up as
    /// the original, or drag-and-drop by option; ItemSlot / ItemPickup): onto the character sheet equips, onto the shortcut bar
    /// makes a shortcut, onto warehouse / trade / booth / shop cells stores / offers / sells, out of the windows discards
    /// (asked first). In shop Sell mode and with the mail window open a left click sells / posts at once; in drag-and-drop
    /// mode also with trading, a booth or a warehouse open (offers / stores).
    /// </summary>
    public sealed class InventoryPanel : UiPanel, IUiInit
    {
        /// <summary>The Ship Property equipment cells (FleetPanel, server SeaPackets.ShipEquipmentView).</summary>
        const int ShipGearView = 10;
        public override bool RightSlot => true;
        internal void BringToFront() => Window?.BringToFront();
        protected override bool SharesSlotWith(UiPanel other) => other is CharacterPanel || other is BoothPanel;
        static readonly string[] Tabs = { "option0", "option1", "option2", "option3" };
        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        readonly List<GameObject> _locks = new List<GameObject>();
        int _tab = 2;
        bool _v070;
        /// <summary>0.70 tab lefts: wn_3dwnd's DlgRole builder creates the bag tabs (Other_00000254_Other_00000393, part3 61 x 19,
        /// CommonUse 2 / 11 / 4) at x 16 / 60 / 104, y 2 of the bag page, overlapping, the selected one on top; the XML's
        /// 108 / 173 / 238 are not used (live capture 91-v070-visual/11-outfits).</summary>
        static readonly float[] TabX070 = { 16, 60, 104, 148 };
        /// <summary>The fourth page is ours: what the pack animal carries. Its tab is there while the player has an animal.</summary>
        const int AnimalTab = 3;
        Button _manage;
        const float TabW070 = 61;
        /// <summary>The tab captions in the other languages: about 40 px, and "Article" and "Item" are the same word in most.</summary>
        static readonly string[] TabWords070 = { "Gear tab", "Material tab", "Item tab", "Animal tab" };
        Image _loadFill;

        public void Init()
        {
            Ui.Items += v => { if (IsOpen && (v.Id == View || v.Id == ViewId.Equipped)) Refresh(); };
            Ui.Stats += s => { if (IsOpen && (s.ContainsKey("Money") || s.ContainsKey("Load"))) Refresh(); };
            // an authentication reaches the open bag after the proof has left it: the other proofs of that discovery get their line
            Ui.Table += t => { if (IsOpen && t.Name == "task_finding") Refresh(); };
        }

        int View => _tab == AnimalTab ? ViewId.PackGoods : _tab + 1;

        /// <summary>Opens the bag on what the animal carries.</summary>
        public void ShowAnimal() { if (!PackTrain.Has) return; _tab = AnimalTab; if (IsOpen) Refresh(); else Show(); }

        /// <summary>The animal, its load or its packs changed (scPackTrain).</summary>
        internal void AnimalChanged()
        {
            if (!PackTrain.Has && _tab == AnimalTab) { _tab = 2; _capacity = 0; }
            if (Window != null && _v070) PlaceTabs070(Window);
            if (IsOpen) Refresh();
        }

        /// <summary>The fourth tab, made after the third (0.70's own window has three).</summary>
        void AddAnimalTab(VcoWindow w)
        {
            var third = w.Find(Tabs[2]);
            if (third == null) return;
            var tab = (RectTransform)Object.Instantiate(third.gameObject, third.parent, false).transform;
            tab.name = Tabs[AnimalTab];
            if (!_v070) tab.anchoredPosition += new Vector2(65, 0);
            foreach (var t in tab.GetComponentsInChildren<Text>(true))
            {
                var fit = t.GetComponent<FitText>();
                if (fit != null) Object.DestroyImmediate(fit);
                t.text = "Animal";
            }
            w.Add(Tabs[AnimalTab], tab);
            var press = tab.GetComponentInChildren<Button>(true);
            if (press != null) { press.onClick.RemoveAllListeners(); press.onClick.AddListener(() => { _tab = AnimalTab; Refresh(); }); }
            else w.On(Tabs[AnimalTab], () => { _tab = AnimalTab; Refresh(); });
        }
        /// <summary>Slots of the bag as last seen (the view is gone for a moment while it grows).</summary>
        int _capacity;
        bool _half;
        Button _more;

        /// <summary>The tip of a locked cell, which itself takes no pointer: how to open more slots.</summary>
        internal static void LockedTip(GameObject mark, bool ship)
        {
            var rt = (RectTransform)mark.transform;
            if (mark.GetComponent<Graphic>() == null) UiKit.Paint(mark, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            UiTooltip.Attach(rt, () => SlotUnlocks.LockedTip(ship));
        }

        /// <summary>A grown page: its new cells glow once, the first time they are seen.</summary>
        internal static int Grown(List<ItemSlot> cells, int before, int now)
        {
            if (before > 0)
                foreach (var cell in cells) if (cell.Index > before && cell.Index <= now) SlotGlow.Show(cell);
            return now;
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgRoleGoods");
            if (w == null) w = UiKit.Panel("dlgRoleGoods", "Bag", 349, 188);
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                w.On(Tabs[i], () => { _tab = tab; Refresh(); });
            }
            _v070 = Client070Dialogs.Available;
            AddAnimalTab(w);
            // 2007: 6 x 3 cells as painted on part3 (110,33) pitch 39 x 42. 0.70: the 9 x 4 grid of the page art
            // (window_template control.ini RectGrid 19,31,344,181; live capture: 34 px cells, 36 x 37.5 apart); cells past
            // the bag's size (the server's 18 per tab) are drawn locked, as the 0.70 client draws them.
            _v070 = Client070Dialogs.Available;
            int cols = _v070 ? 9 : 6, rows = _v070 ? 4 : 3;
            float x0 = _v070 ? 19 : 110, y0 = _v070 ? 31 : 33, pitchX = _v070 ? 325f / 9 : 39, pitchY = _v070 ? 150f / 4 : 42, size = _v070 ? 34 : 36;
            var holder = UiKit.Node(w.transform, "cells", 0, 0, 349, 188);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var cell = UiKit.Slot(holder, Mathf.Round(x0 + c * pitchX), Mathf.Round(y0 + r * pitchY), size, false, "cell" + (r * cols + c));
                    cell.ShowDurability = true;
                    cell.Index = r * cols + c + 1;
                    cell.LeftClick = Click;
                    cell.RightClick = Use;
                    cell.DroppedOutside = Discard;
                    // equipment -> bag unequips, warehouse -> bag takes out (both modes); another cell of the tab moves it there
                    // ... and a stack from the ship's Equip / Article page (Ship Property) is taken off the ship (SHIP-03)
                    cell.Accepts = (target, source) => target.View == ViewId.PackGoods ? PackTrain.Takes(target, source) : source.HasItem && (source.View == ViewId.PackGoods || source.View == ViewId.PackWorn || source.View == ViewId.Equipped || source.View == PetPanel.Head || WarehousePanel.IsStore(source.View)
                        || source.View == ViewId.ShipEquip || source.View == ViewId.ShipArticle || source.View == ShipGearView || SlotMoves.Accepts(target, source));
                    cell.Dropped = (target, source) =>
                    {
                        if (!source.HasItem || PackTrain.Drop(Ui, target, source) || SlotMoves.Send(target, source)) return;
                        if (source.View == PetPanel.Head) Feeds.Send("PetRoster take " + PetPanel.Id(source));
                        else if (source.View == ViewId.Equipped) Client?.Unequip(source.Index);
                        else if (WarehousePanel.IsStore(source.View)) Ui.Panel<WarehousePanel>().Take(source);
                        else if (source.View == ViewId.ShipEquip || source.View == ViewId.ShipArticle) Client?.MoveShipItem(source.View, source.Index, View);
                        // fitted ship gear (Ship Property cells, view 10) dropped on the bag comes off the ship
                        else if (source.View == ShipGearView) Client?.UseItem(ShipGearView, source.Index);
                    };
                    // sticky mode: Sell mode and the mail window still act on the click (no cell to drop on there)
                    cell.ClickFirst = ClickActs;
                    _cells.Add(cell);
                    var locked = LockedMark((RectTransform)cell.transform, size);
                    if (locked.GetComponent<Graphic>() == null) UiKit.Paint(locked, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
                    UiTooltip.Attach((RectTransform)locked.transform, () => _tab == AnimalTab ? "Better packs on the animal give more room." : SlotUnlocks.LockedTip(false));
                    _locks.Add(locked);
                }
            // the beta's 6 x 3 window shows half of a grown bag at a time
            if (!_v070) _more = UiKit.Button(w.transform, 300, 14, 42, 16, "1/2", () => { _half = !_half; Refresh(); }, "btnMoreSlots");
            if (_v070) { PlaceTabs070(w); Footer070(w); Core.Loc.Changed += () => { if (w != null) PlaceTabs070(w); }; }
            var load = w.Find("pb_Load");
            if (load != null)
            {
                var img = load.GetComponent<Image>();
                if (img != null)
                {
                    _loadFill = img;
                    img.type = Image.Type.Filled;
                    img.fillMethod = Image.FillMethod.Vertical;
                    img.fillOrigin = 0;
                }
            }
            // the 0.70 bag has no close button (it closes with the character window; the old one sat on a locked cell)
            if (!_v070) UiKit.IconButton(w.transform, 323, 162, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            // 0.70: "1 Key Wardrobe" right of the bag tabs (control.ini [btnChangeArm], created by wn_3dwnd in code) opens the
            // one-key outfit window dlgChangeArm (audit 72, 11-outfits)
            _manage = UiKit.Button(w.transform, _v070 ? 265 : 270, 2, 75, 17, "Manage", () => Ui.Panel<PackAnimalPanel>().Toggle(), "btnPackAnimal");
            if (_manage.GetComponentInChildren<Text>() is Text manage) manage.fontSize = 10;
            w.Add("btnPackAnimal", (RectTransform)_manage.transform);
            UiTooltip.Attach(_manage, "Your pack animal: its packs, its name and what it does");
            if (Client070Dialogs.Available)
            {
                var wardrobe = VcoUi.Sprites.Draw("btnSetChangeArm_Normal");
                Button wb;
                if (wardrobe != null)
                {
                    var drawn = PaintedCaptions.Size(wardrobe);
                    // live 0.70 capture: x 265 on the tab row (right of the moved tabs, clear of the close button)
                    wb = UiKit.IconButton(w.transform, _v070 ? 265 : 349 - 4 - drawn.x, 2, drawn.x, drawn.y, wardrobe, () => Ui.Panel<ChangeArmPanel>().Toggle(), "btnChangeArm");
                    var over = VcoUi.Sprites.Draw("btnSetChangeArm_MouseInto");
                    if (over != null) { wb.transition = Selectable.Transition.SpriteSwap; wb.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = over }; }
                }
                else
                {
                    wb = UiKit.Button(w.transform, 270, 2, 75, 17, "1 Key Wardrobe", () => Ui.Panel<ChangeArmPanel>().Toggle(), "btnChangeArm");
                    var t = wb.GetComponentInChildren<Text>();
                    if (t != null) t.fontSize = 10;
                }
                w.Add("btnChangeArm", (RectTransform)wb.transform);
                UiTooltip.Attach(wb, "<color=" + UiTooltip.Yellow + ">1 Key Wardrobe</color>");
            }
            return w;
        }

        protected override void OnHide()
        {
            var sheet = Ui.Panel<CharacterPanel>();
            if (sheet.IsOpen && Window.transform.parent == sheet.Window.transform) sheet.Hide();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            bool animal = _tab == AnimalTab;
            if (_manage != null) _manage.gameObject.SetActive(animal);
            Window.Find("btnChangeArm")?.gameObject.SetActive(!animal);
            Window.Find(Tabs[AnimalTab])?.gameObject.SetActive(PackTrain.Has);
            for (int i = 0; i < Tabs.Length; i++)
            {
                var b = Window.Find(Tabs[i]);
                var img = b != null ? b.GetComponent<Image>() : null;
                if (img != null) img.color = i == _tab ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            }
            if (_v070) StackTabs070();
            var view = UiData.View(View);
            int capacity = view != null && view.Capacity > 0 ? view.Capacity : animal ? PackTrain.Slots : _capacity > 0 ? _capacity : ViewId.BagBaseSlots;
            if (_more != null)
            {
                _more.gameObject.SetActive(capacity > _cells.Count);
                if (capacity <= _cells.Count) _half = false;
                var label = _more.GetComponentInChildren<Text>();
                if (label != null) label.text = _half ? "2/2" : "1/2";
            }
            for (int k = 0; k < _cells.Count; k++) _cells[k].Index = k + 1 + (_half ? _cells.Count : 0);
            if (view != null && !animal && capacity != _capacity) _capacity = Grown(_cells, _capacity, capacity);
            for (int k = 0; k < _cells.Count; k++)
            {
                var cell = _cells[k];
                cell.View = View;
                bool locked = cell.Index > capacity;
                _locks[k].SetActive(locked);
                // a locked cell takes no clicks, hover or drops (a disabled handler gets no pointer events)
                cell.enabled = !locked;
                if (locked) { cell.Clear(); continue; }
                if (view != null && view.Items.TryGetValue(cell.Index, out var item))
                    cell.Set(UiData.ItemIcon(item), UiText.Int(item, "Amount", 1), item, UiText.ItemTooltip(item, Ui.Panel<ShopPanel>().SellMode) + (animal ? PackTrain.TakeHint : UiText.RightClickHint(item) + PackTrain.PutHint(item)));
                else cell.Clear();
            }
            var self = UiData.Self;
            if (self != null)
            {
                Window.SetText("lblMoney", UiText.Money(self.Int("Money")));
                if (_loadFill != null && animal) _loadFill.fillAmount = PackTrain.LoadMax > 0 ? Mathf.Clamp01(PackTrain.Load / PackTrain.LoadMax) : 0;
                else if (_loadFill != null) _loadFill.fillAmount = self.Int("LoadMax") > 0 ? Mathf.Clamp01(UiText.Float(self.Properties, "Load") / self.Int("LoadMax")) : 0;
            }
        }

        /// <summary>0.70 bag footer, created by the DlgRole builder (bag page coordinates = DlgRole y - 324): the red
        /// btnLock (Other_00000254_Other_00000442, part3 27 x 27, help CtrlT00000010) at (15, 177), the bag picture
        /// Other_00000427_Other_00000428152X35 at (50, 182) and the load gauge track_manload2 (105 x 14, fill roleshipcommon
        /// 9,48-106,56 at 3, 3) at (75, 185); lblMoney stays where the XML puts it (250, 181).</summary>
        void Footer070(VcoWindow w)
        {
            var lockUp = VcoUi.Sprites.Draw("Other_00000443_Other_00000436");
            if (lockUp != null)
            {
                var b = UiKit.IconButton(w.transform, 15, 177, lockUp.rect.width, lockUp.rect.height, lockUp, () => { }, "btnLock");
                var lockIn = VcoUi.Sprites.Draw("Other_00000443_Other_00000437");
                if (lockIn != null) { b.transition = Selectable.Transition.SpriteSwap; b.spriteState = new SpriteState { highlightedSprite = lockIn, pressedSprite = lockIn }; }
                string help = UiText.Get("CtrlT00000010");
                if (!string.IsNullOrEmpty(help) && help != "CtrlT00000010") UiTooltip.Attach(b, help);
            }
            var bagPic = VcoUi.Sprites.Draw("Other_00000427_Other_00000428152X35");
            if (bagPic != null) UiKit.Image(w.transform, "bagPicture", 50, 182, bagPic.rect.width, bagPic.rect.height, bagPic, Color.white);
            var track = VcoUi.Sprites.Draw("track_manload2");
            if (track != null)
            {
                var t = UiKit.Image(w.transform, "track_manload2", 75, 185, track.rect.width, track.rect.height, track, Color.white, true);
                var fillSprite = VcoUi.Sprites.Sub("roleshipcommon", 9, 48, 106, 56);
                _loadFill = UiKit.Image(t.transform, "fill", 3, 3, 97, 8, fillSprite ?? UiStyle.White, fillSprite != null ? Color.white : new Color(0.8f, 0.1f, 0.1f));
                _loadFill.type = Image.Type.Filled;
                _loadFill.fillMethod = Image.FillMethod.Horizontal;
                _loadFill.fillAmount = 0;
                UiTooltip.Attach(t, () =>
                {
                    var self = UiData.Self;
                    if (_tab == AnimalTab) return "<color=" + UiTooltip.Yellow + ">" + Core.Loc.Tr("Load of the animal") + "</color>\n" + PackTrain.LoadText;
                    return self == null ? null : "<color=" + UiTooltip.Yellow + ">" + Core.Loc.Tr("Load of the bag") + "</color>\n" + UiText.Load(UiText.Float(self.Properties, "Load")) + " / " + UiText.Load(UiText.Float(self.Properties, "LoadMax"));
                });
            }
        }

        /// <summary>0.70: moves the three tabs to where the 0.70 client draws them and re-fits their captions ("Equip..").</summary>
        static readonly Dictionary<Text, string> TabCaptions070 = new Dictionary<Text, string>();

        static void PlaceTabs070(VcoWindow w)
        {
            for (int i = 0; i < Tabs.Length; i++)
            {
                var rt = w.Find(Tabs[i]);
                if (rt == null) continue;
                // other languages have longer words: the tabs stand 18 further apart, up to the wardrobe button's free side
                float wider = Core.Loc.IsEnglish ? 0 : PackTrain.Has ? 13 : 18;
                rt.anchoredPosition = new Vector2(TabX070[i] + i * wider, rt.anchoredPosition.y);
                rt.sizeDelta = new Vector2(TabW070 + wider, rt.sizeDelta.y);
                foreach (var t in rt.GetComponentsInChildren<Text>(true))
                {
                    var fit = t.GetComponent<FitText>();
                    if (fit != null && !string.IsNullOrEmpty(fit.Full)) t.text = fit.Full;
                    if (!TabCaptions070.TryGetValue(t, out string caption)) TabCaptions070[t] = caption = t.text;
                    t.text = Core.Loc.IsEnglish ? caption : Core.Loc.Tr(TabWords070[i]);
                    // the caption area left of the tab's slanted edge ("Equipment" -> "Equip.." as captured). In the other
                    // languages the words are whole: they fit what the next tab leaves of this one ("Teçhizat" lost its t)
                    FitText.Apply(t, Core.Loc.IsEnglish ? TabW070 - 21 : TabX070[1] - TabX070[0] + wider - 12);
                }
            }
        }

        /// <summary>0.70 overlapping tabs: the left one over the right one, the selected tab over both.</summary>
        void StackTabs070()
        {
            for (int i = Tabs.Length - 1; i >= 0; i--) Window.Find(Tabs[i])?.SetAsLastSibling();
            Window.Find(Tabs[_tab])?.SetAsLastSibling();
        }

        /// <summary>The locked-cell mark of the 0.70 bag: the cell darkened, a faint cross and a small padlock bottom-right.</summary>
        internal static GameObject LockedMark(RectTransform cell, float size)
        {
            // 0.70: the "Lock" draw (roleshipcommon 70,62-105,97) over the cell
            var lockArt = VcoUi.Sprites.Draw("Lock");
            if (lockArt != null)
            {
                var img = UiKit.Image(cell, "locked", 0, 0, size, size, lockArt, Color.white);
                img.gameObject.SetActive(false);
                return img.gameObject;
            }
            var root = UiKit.Node(cell, "locked", 0, 0, size, size).gameObject;
            Bar(root.transform, size / 2, size / 2, size, size, 0, new Color(0, 0, 0, 0.45f));
            var line = new Color(0.42f, 0.36f, 0.24f, 0.45f);
            float diag = size * 1.3f;
            Bar(root.transform, size / 2, size / 2, diag, 1.5f, 45, line);
            Bar(root.transform, size / 2, size / 2, diag, 1.5f, -45, line);
            var gold = new Color(0.55f, 0.45f, 0.25f, 0.85f);
            float bx = size - 8, by = size - 6;
            Bar(root.transform, bx, by, 9, 7, 0, gold);                 // body
            Bar(root.transform, bx - 3, by - 5.5f, 1.5f, 5, 0, gold);   // shackle
            Bar(root.transform, bx + 3, by - 5.5f, 1.5f, 5, 0, gold);
            Bar(root.transform, bx, by - 8, 7.5f, 1.5f, 0, gold);
            root.SetActive(false);
            return root;
        }

        static void Bar(Transform parent, float cx, float cy, float w, float h, float angle, Color color)
        {
            var go = new GameObject("bar", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            rt.sizeDelta = new Vector2(w, h);
            rt.localRotation = Quaternion.Euler(0, 0, angle);
            var img = go.GetComponent<Image>();
            img.sprite = UiStyle.White;
            img.color = color;
            img.raycastTarget = false;
        }

        void Click(ItemSlot cell)
        {
            if (!cell.HasItem) return;
            var c = Client;
            if (c == null) return;
            if (cell.View == ViewId.PackGoods) { ClickActs(cell); return; }
            if (ShopPanel.RepairClick(Ui, cell)) return;
            if (Ui.Panel<ShopPanel>().SellMode || Ui.Panel<ShopPanel>().TraderTakes(cell)) { Ui.Panel<ShopPanel>().SellFrom(cell.View, cell); return; }
            if (Ui.Panel<BoothOtherPanel>().SellMode) { Ui.Panel<BoothOtherPanel>().SellFrom(cell); return; }
            if (Ui.Panel<TradePanel>().IsOpen) { Ui.Panel<TradePanel>().Offer(cell); return; }
            if (Ui.Panel<BoothPanel>().IsOpen) { Ui.Panel<BoothPanel>().Offer(cell); return; }
            if (Ui.Panel<WarehousePanel>().IsOpen) { c.ClickItem(cell.View, cell.Index); return; }
            if (Ui.Panel<MailPanel>().IsOpen) { Ui.Panel<MailPanel>().Attach(cell); return; }
        }

        /// <summary>Sticky item move: window modes that take a bag click at once instead of a pick-up: shop Sell (the
        /// mode cursor shows over own items, audit 101), the mail parcel and the open warehouse. Trade and booth take a picked-up
        /// item on their cells.</summary>
        bool ClickActs(ItemSlot cell)
        {
            if (!cell.HasItem) return false;
            // the animal's goods are sold in a shop as the bag's are; letters and booths take from the bag only
            if (cell.View == ViewId.PackGoods)
            {
                if (!Ui.Panel<ShopPanel>().SellMode) return false;
                Ui.Panel<ShopPanel>().SellFrom(cell.View, cell);
                return true;
            }
            if (ShopPanel.RepairClick(Ui, cell)) return true;
            if (Ui.Panel<ShopPanel>().SellMode || Ui.Panel<ShopPanel>().TraderTakes(cell)) { Ui.Panel<ShopPanel>().SellFrom(cell.View, cell); return true; }
            if (Ui.Panel<BoothOtherPanel>().SellMode) { Ui.Panel<BoothOtherPanel>().SellFrom(cell); return true; }
            if (Ui.Panel<MailPanel>().IsOpen) { Ui.Panel<MailPanel>().Attach(cell); return true; }
            // "Click something in your bag to store it here": the click picked the article up instead (Codex, round 8); dragging still carries it
            if (Ui.Panel<WarehousePanel>().IsOpen) { Client?.ClickItem(cell.View, cell.Index); return true; }
            return false;
        }

        void Use(ItemSlot cell)
        {
            if (cell.HasItem && cell.View == ViewId.PackGoods) { PackTrain.Take(Ui, cell); return; }
            if (cell.HasItem && PackTrain.Has && Core.VcoInput.Ctrl(Core.VcoInput.Keys)) { PackTrain.Put(Ui, cell); return; }
            if (!cell.HasItem || UiText.IsProvision(cell.Payload as IDictionary<string, object>)) return;
            // letter paper: right-click opens the "Message" scroll (second audit section 20)
            if (cell.Payload is IDictionary<string, object> item && MailPanel.IsPaper(item)) { Ui.Panel<MailPanel>().Compose(""); return; }
            if (PetPanel.Register(cell)) return;
            // at a Trader a right-click sells trade goods as a left click does (it said "This article cannot be used directly.")
            if (Ui.Panel<ShopPanel>().TraderTakes(cell)) { Ui.Panel<ShopPanel>().SellFrom(cell.View, cell); return; }
            // a right-click equip sounds as the drag and drop does (viewsound.ini; Soldier96 AUDIO-01)
            if (UiText.Wearable(cell.Payload as IDictionary<string, object>)) Audio.ItemSounds.Play(cell.Payload);
            Client?.UseItem(cell.View, cell.Index);
        }

        void Discard(ItemSlot cell)
        {
            if (cell.View == ViewId.PackGoods) PackTrain.Throw(Ui, cell);
            else PutAway.Ask(Ui, Client, cell);
        }
    }
}

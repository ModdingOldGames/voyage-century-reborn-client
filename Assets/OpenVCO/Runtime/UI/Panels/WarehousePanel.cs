using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Warehouse / bank keeping box (DlgDepot.xml, views 26 and 30): opens with the view, click an item to take it back
    /// (TakeUp), left-click bag items to store them.
    /// </summary>
    public sealed class WarehousePanel : UiPanel, IUiInit
    {
        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        int _view = ViewId.Warehouse, _row;
        GridPager _bar;
        protected internal override int MenuNpc => TiedTo;

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != ViewId.Warehouse && v.Id != ViewId.KeepingBox) return;
                var c = Client;
                if (c != null && c.World.Views.ContainsKey(v.Id))
                {
                    bool opens = !IsOpen;
                    if (opens) TieToDialogueNpc();
                    _view = v.Id;
                    Show();
                    if (opens) BringBag(sheet: true);
                }
                else if (v.Id == _view) Hide();
            };
        }

        // the NPC menu opens at the same 0,185: it moves under the warehouse while both are open (UI overlap, rc8 report)
        protected override void OnShow()
        {
            var menu = Ui.Panel<NpcDialogPanel>();
            if (menu.IsOpen) menu.DockUnder(this);
        }

        protected override void OnHide()
        {
            Ui.Panel<NpcDialogPanel>().Undock();
            TakeBagAway();
        }

        // ---- the warehouse in ship's timber (with the new conversation window): the same cells in a wooden frame

        const float W = 366, Step = 50, Seen = 3;
        bool _wood;
        RectTransform _body;
        Text _load, _title;
        string _shownLoad;
        Scrollbar _track;
        int _lit = -1;
        string _laid;

        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _cells.Clear();
            _bar = null;
            _track = null;
            Dispose();
        }

        VcoWindow BuildTimber()
        {
            const float at = 25, H = 266;
            var w = TimberKit.Bare("dlgDepot", W, H, 0, 185);
            w.gameObject.AddComponent<TimberKit.Wheel>().Turn = by => Turn(_row + by);
            _body = UiKit.Stretch(w.transform, "body");
            float y = TimberKit.Inner + 56;
            for (int i = 0; i < 18; i++)
            {
                float x = at + i % 6 * Step, cy = y + i / 6 * Step;
                UiKit.Image(_body, "rim", x, cy, 46, 46, UiStyle.White, new Color32(160, 116, 40, 255));
                UiKit.Image(_body, "well", x + 1, cy + 1, 44, 44, UiStyle.White, new Color32(24, 18, 14, 255));
                var cell = UiKit.Slot(_body, x + 1, cy + 1, 44, false, "cell" + i);
                Wire(cell);
                w.Know(cell);
            }
            _track = TimberKit.Track(_body, W - TimberKit.Inner - 18, y, Seen * Step - 4, v => Turn(Mathf.RoundToInt(v * Mathf.Max(0, Rows - (int)Seen))));
            _load = TimberKit.Write(_body, at, y + Seen * Step, W - 2 * at, 22, "", 15, new Color32(246, 230, 187, 255), TextAnchor.MiddleCenter, false, "labLoad");
            TimberKit.Outlined(_load);
            TimberKit.Frame(_body, W, H, null, null);
            TimberKit.Title(_body, W - 26, "");
            _title = _body.Find("lblTitle").GetComponent<Text>();
            TimberKit.Timber(_body, W, H);
            TimberKit.Close(_body, W, Dismiss, "Close");
            return w;
        }

        /// <summary>Every row the captain has, also the empty ones he bought (the server's WarehouseSpace); the account storage
        /// shows the rows that hold something.</summary>
        int Rows
        {
            get
            {
                int slots = UiData.View(_view)?.Capacity ?? 0;
                return (Mathf.Max(UiData.Items(_view).Count, slots < SharedStorageMinSlots ? slots : 0) + 5) / 6;
            }
        }

        void Turn(int row)
        {
            row = Mathf.Clamp(row, 0, Mathf.Max(0, Rows - (int)Seen));
            if (row == _row) return;
            _row = row;
            Refresh();
        }

        internal override bool HasArrows => _wood;

        /// <summary>Left and right go through the cells, and once one is lit up, down and Enter work on it too; before that these
        /// belong to the talk above.</summary>
        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            int next = _lit;
            switch (key)
            {
                case "left": next = _lit < 0 ? 0 : _lit - 1; break;
                case "right": next = _lit + 1; break;
                case "up" when _lit >= 0: next = _lit - 6; break;
                case "down" when _lit >= 0: next = _lit + 6; break;
                case "enter" when _lit >= 0: Take(_cells[_lit]); return true;
                case "pageup": Turn(_row - (int)Seen); return true;
                case "pagedown": Turn(_row + (int)Seen); return true;
                default: return false;
            }
            if (next >= _cells.Count && _row < Rows - Seen) { Turn(_row + 1); next -= 6; }
            else if (next < 0 && _row > 0) { Turn(_row - 1); next += 6; }
            if (next >= _cells.Count) next = _lit;
            if (_lit >= 0) _cells[_lit].Highlight.enabled = false;
            _lit = next < 0 ? -1 : next; // up from the first row: back to the talk
            if (_lit >= 0) _cells[_lit].Highlight.enabled = true;
            return true;
        }

        void Wire(ItemSlot cell)
        {
            cell.LeftClick = Take;
            // the click takes out at once, as the talk and the tip say; dragging carries it to the bag
            cell.ClickFirst = c => { if (!c.HasItem) return false; Take(c); return true; };
            cell.RightClick = Take;
            // a picked-up (or dragged) bag item clicked onto a cell is stored: the same Select the bag click sends
            cell.Accepts = (target, source) => source.HasItem && source.View >= ViewId.BagEquip && source.View <= ViewId.BagItems;
            cell.Dropped = (target, source) => { if (target.Accepts(target, source)) Client?.ClickItem(source.View, source.Index); };
            _cells.Add(cell);
        }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            _lit = -1;
            if (_wood) return BuildTimber();
            // DlgDepot.xml left 0 top 185 (1.21 audit: "Storage" at the left edge under the minimap, where the NPC menu was)
            var w = OpenXml("dlgDepot", 0, 185);
            if (w == null) w = UiKit.Panel("dlgDepot", "Warehouse", 347, 269, 0, 185);
            // imgDepot (draw.ini Other_00000251_Other_00000856: part7 0,454-41,469) cuts the English art "Warehouse" (ink 0..58)
            // to "Wareho"; the full word at the same left 147 centres on the 347 px frame (176), so it is drawn whole
            var title = w.Get<Image>("imgDepot");
            var full = VcoUi.Sprites.Sub("part7", 0, 454, 59, 469);
            if (title != null && full != null)
            {
                title.sprite = full;
                title.rectTransform.sizeDelta = new Vector2(59, 15);
            }
            var bar = w.Find("gridItems")?.Find("scrollbar");
            if (bar != null) _bar = GridPager.Hook(w, bar, row => { _row = row; Refresh(); });
            // gridItems (Grid/GridItems) at 35,40: the wells of its art
            var holder = UiKit.Node(w.transform, "cells", 35, 40, 302, 160);
            for (int i = 0; i < 18; i++)
            {
                var cell = UiKit.Slot(holder, GridPager.ItemsX(i % 6), GridPager.ItemsY(i / 6), 36, false, "cell" + i);
                Wire(cell);
            }
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var view = UiData.View(_view);
            var items = UiData.Items(_view);
            int maxRow = Mathf.Max(0, Rows - (int)Seen);
            _row = Mathf.Clamp(_row, 0, maxRow);
            for (int i = 0; i < _cells.Count; i++)
            {
                int k = _row * 6 + i;
                var cell = _cells[i];
                cell.View = _view;
                if (k < items.Count)
                {
                    cell.Index = items[k].Key;
                    cell.Set(UiData.ItemIcon(items[k].Value), UiText.Int(items[k].Value, "Amount", 1), items[k].Value, UiText.ItemTooltip(items[k].Value) + TipText.Hint("Click: take out"));
                }
                else cell.Clear();
            }
            if (_bar != null) _bar.Sync(_row, maxRow);
            // labLoad: "Load:" and "%d/%d" of the player's BoxLoad / BoxMaxLoad (UILogic_Main dlgDepot; 1.21 audit "Load:100/500")
            if (_wood)
            {
                TimberKit.Follow(_track, _row, (int)Seen, Rows);
                _title.text = Core.Loc.Tr(view != null && view.Capacity >= SharedStorageMinSlots ? "Account storage" : "Warehouse");
                _load.text = LoadWords();
                return;
            }
            Window.SetText("labLoad", LoadWords());
        }

        string LoadWords()
        {
            var self = UiData.Self;
            if (!_wood) return self != null ? "Load:" + UiText.Load(UiText.Float(self.Properties, "BoxLoad")) + "/" + (int)UiText.Float(self.Properties, "BoxMaxLoad") : "";
            return self != null && UiText.Float(self.Properties, "BoxMaxLoad") > 0 ? string.Format(Core.Loc.Tr("Load: {0} of {1}"), UiText.Load(UiText.Float(self.Properties, "BoxLoad")), UiText.Money((int)UiText.Float(self.Properties, "BoxMaxLoad"))) : "";
        }

        /// <summary>The server tells the load after the box is open, and again after every deposit.</summary>
        public override void Tick()
        {
            if (!IsOpen) return;
            string words = LoadWords();
            if (words == _shownLoad) return;
            _shownLoad = words;
            if (_wood) _load.text = words; else Window.SetText("labLoad", words);
        }

        /// <summary>Walked away from the storekeeper: Goodbye, so the server deletes the storage view too (UI-03).</summary>
        protected override void OnWalkedAway() => ByeToTiedNpc();

        /// <summary>A warehouse view this large is the account's shared storage (server EconomyRules.SharedStorageSlots 240).</summary>
        const int SharedStorageMinSlots = 100;

        /// <summary>The warehouse / keeping box views.</summary>
        public static bool IsStore(int view) => view == ViewId.Warehouse || view == ViewId.KeepingBox;

        /// <summary>Take an item out (a click on it; or, moved onto the bag, the picked-up / dragged warehouse item).</summary>
        public void Take(ItemSlot cell)
        {
            if (!cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            int amount = UiText.Int(item, "Amount", 1);
            int view = cell.View, index = cell.Index;
            if (amount <= 1) Client?.TakeUp(view, index, 1);
            else Ui.Panel<QuantityPanel>().Ask("How many do you take out?", UiText.ItemName(item), 1, amount, 0, n => Client?.TakeUp(view, index, n), emptyIsAll: true);
        }
    }
}

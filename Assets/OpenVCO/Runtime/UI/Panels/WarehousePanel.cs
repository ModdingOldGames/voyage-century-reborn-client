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

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != ViewId.Warehouse && v.Id != ViewId.KeepingBox) return;
                var c = Client;
                if (c != null && c.World.Views.ContainsKey(v.Id))
                {
                    if (!IsOpen) TieToDialogueNpc();
                    _view = v.Id;
                    Show();
                    Ui.Panel<InventoryPanel>().Show();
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

        protected override void OnHide() => Ui.Panel<NpcDialogPanel>().Undock();

        protected override VcoWindow Build()
        {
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
                cell.LeftClick = Take;
                cell.RightClick = Take;
                // a picked-up (or dragged) bag item clicked onto a cell is stored: the same Select the bag click sends
                cell.Accepts = (target, source) => source.HasItem && source.View >= ViewId.BagEquip && source.View <= ViewId.BagItems;
                cell.Dropped = (target, source) => { if (target.Accepts(target, source)) Client?.ClickItem(source.View, source.Index); };
                _cells.Add(cell);
            }
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var view = UiData.View(_view);
            var items = UiData.Items(_view);
            int maxRow = Mathf.Max(0, (items.Count - 1) / 6 - 2);
            _row = Mathf.Clamp(_row, 0, maxRow);
            for (int i = 0; i < _cells.Count; i++)
            {
                int k = _row * 6 + i;
                var cell = _cells[i];
                cell.View = _view;
                if (k < items.Count)
                {
                    cell.Index = items[k].Key;
                    cell.Set(UiData.ItemIcon(items[k].Value), UiText.Int(items[k].Value, "Amount", 1), items[k].Value, UiText.ItemTooltip(items[k].Value) + "\n<color=#8a8070>Click: take out</color>");
                }
                else cell.Clear();
            }
            if (_bar != null) _bar.Sync(_row, maxRow);
            // labLoad: "Load:" and "%d/%d" of the player's BoxLoad / BoxMaxLoad (UILogic_Main dlgDepot; 1.21 audit "Load:100/500")
            var self = UiData.Self;
            Window.SetText("labLoad", self != null ? "Load:" + (int)UiText.Float(self.Properties, "BoxLoad") + "/" + (int)UiText.Float(self.Properties, "BoxMaxLoad") : "");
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
            else Ui.Panel<QuantityPanel>().Ask("How many do you take out?", UiText.ItemName(item), 1, amount, 0, n => Client?.TakeUp(view, index, n));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The spoils window of a kill, dlgCollect (UI/main/dlg/DlgCollect.xml, left 0 top 185, 347x269; the same file in Bounty
    /// Bay Online 1.9) [RE of UILogic_Main 0.70, behaviour only]: its gridItems shows item view 25. The window opens when
    /// the server creates the view, a left click on a cell takes that item ("Select 25 0 &lt;slot&gt;"; the server answers
    /// with the "[Gain]" notice, UI/GainNotices.cs), the close button only hides it, and the server deleting the view (everything taken, the corpse
    /// gone, a scene change) hides it. 0.70 has no "take all" button: with dlgAutoPlay's auto-collect on, dlgCollect opens no
    /// window and the auto play takes the items. OpenVCO takes everything the same way, without a window, when the Control
    /// Panel option "Auto loot" is Yes (openvco.json AutoLoot, the default). While the autopilot farms with "Pick up loot", or
    /// with its "Open Autoloot" (Autopilot window, Pick Up) and no script running, the autopilot takes the spoils by its
    /// Pick Up filters instead and no window opens.
    /// </summary>
    public sealed class LootPanel : UiPanel, IUiInit
    {
        /// <summary>Item view of the spoils window (UILogic_Main dlgCollect binds gridItems to 0x19).</summary>
        public const int SpoilsView = 25;
        const int Columns = 6, Rows = 3;

        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        readonly HashSet<int> _asked = new HashSet<int>();
        bool _present;

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != SpoilsView) return;
                var c = Client;
                var view = c?.World.View(SpoilsView);
                if (view == null)
                {
                    _present = false;
                    _asked.Clear();
                    Hide();
                    return;
                }
                bool created = !_present;
                _present = true;
                if (ScriptLoots)
                {
                    // the autopilot's Pick Up filters take what they allow (OpenVCO.Bots Looting); no window, as 0.70
                    if (IsOpen) Hide();
                    return;
                }
                if (ClientConfig.Current.AutoLoot)
                {
                    if (IsOpen) Hide();
                    TakeAll(c, view);
                    return;
                }
                // dlgCollect::OnCreateView shows the window and brings it to the front; later changes only refresh it
                if (created) Show();
                else if (IsOpen) Refresh();
            };
        }

        /// <summary>Whether the autopilot takes the spoils by its Pick Up filters (the 0.70 auto play's Open Autoloot: dlgCollect
        /// asks dlgAutoPlay instead of opening): the farm with "Pick up loot", or "Open Autoloot" while no script runs. What a
        /// filter leaves stays in the view without a window.</summary>
        static bool ScriptLoots
        {
            get
            {
                var captain = Captain.Instance;
                var p = captain.Profile;
                if (p == null) return false;
                return captain.Mode == AutopilotMode.Farm ? p.Farm.Loot : captain.Mode == AutopilotMode.Off && p.PickUp.Always;
            }
        }

        void TakeAll(GameClient c, ItemView view)
        {
            bool sounded = false;
            foreach (var pair in view.Items.ToList())
            {
                if (_asked.Contains(pair.Key)) continue;
                if (!sounded) { Audio.ItemSounds.Play(pair.Value); sounded = true; }
                _asked.Add(pair.Key); // once each: a full bag does not make it ask again and again
                c.ClickItem(SpoilsView, pair.Key);
            }
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgCollect", 0, 185);
            if (w == null) w = UiKit.Panel("dlgCollect", "Spoils", 347, 269, 0, 185);
            // gridItems (Grid/GridItems) at 35,40: the wells of its art, as dlgDepot
            var holder = UiKit.Node(w.transform, "cells", 35, 40, 302, 160);
            for (int i = 0; i < Columns * Rows; i++)
            {
                var cell = UiKit.Slot(holder, GridPager.ItemsX(i % Columns), GridPager.ItemsY(i / Columns), 36, false, "cell" + i);
                cell.Draggable = false;
                cell.LeftClick = Take;
                cell.RightClick = Take;
                _cells.Add(cell);
            }
            var bar = w.Find("gridItems")?.Find("scrollbar");
            if (bar != null) bar.gameObject.SetActive(false);
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var items = UiData.Items(SpoilsView);
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                cell.View = SpoilsView;
                // the grid places an item at its slot (the server's index, 1-based), as the 0.70 grid does
                var found = items.FirstOrDefault(p => p.Key == i + 1);
                if (found.Value != null)
                {
                    cell.Index = found.Key;
                    cell.Set(UiData.ItemIcon(found.Value), UiText.Int(found.Value, "Amount", 1), found.Value,
                        UiText.ItemTooltip(found.Value) + "\n<color=#8a8070>Click: take</color>");
                }
                else
                {
                    cell.Index = i + 1;
                    cell.Clear();
                }
            }
        }

        void Take(ItemSlot cell)
        {
            if (!cell.HasItem) return;
            Audio.ItemSounds.Play(cell.Payload);
            Client?.ClickItem(SpoilsView, cell.Index);
        }
    }
}

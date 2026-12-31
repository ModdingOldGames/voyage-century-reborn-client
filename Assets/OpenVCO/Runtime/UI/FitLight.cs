using System;
using System.Collections.Generic;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// While an article is held or dragged, the cell of the character sheet or the Ship Property window it goes to is lit green, as
    /// Bounty Bay Online does (Soldier96 2026-12-26; owner's yes). Only the cell the server really uses: its FitCells property
    /// ("E5,6", "E9,4:SKILL_SEWING", "S4,5", "S7,8,9:MINE": sheet, cells in the order they are tried, kind of tool). Nothing is lit for an
    /// article whose requirements are not met.
    /// </summary>
    public static class FitLight
    {
        const int ShipGear = 10;
        static readonly Color Green = new Color(0.25f, 1f, 0.35f, 1f), Wash = new Color(0.2f, 1f, 0.3f, 0.28f);

        sealed class Lamp { public ItemSlot Cell; public Image Edge, Fill; }

        static readonly List<Lamp> Lamps = new List<Lamp>();
        static bool _lit;

        /// <summary>Makes an equipment cell light up for what fits it.</summary>
        public static void Watch(ItemSlot cell)
        {
            var node = UiKit.Stretch((RectTransform)cell.transform, "fitWash", 1, 1, 1, 1);
            var fill = UiKit.Paint(node.gameObject, UiStyle.White, Wash);
            node = UiKit.Stretch((RectTransform)cell.transform, "fitEdge", 0, 0, 0, 0);
            var edge = UiKit.Paint(node.gameObject, UiStyle.CellHover, Green);
            fill.raycastTarget = edge.raycastTarget = false;
            fill.enabled = edge.enabled = false;
            Lamps.Add(new Lamp { Cell = cell, Edge = edge, Fill = fill });
        }

        /// <summary>Per frame (VcoCursor.LateUpdate).</summary>
        public static void Tick()
        {
            var source = ItemSlot.Dragging;
            if (source == null && !_lit) return;
            var item = source != null && source.HasItem && FromPack(source.View) ? source.Payload as IDictionary<string, object> : null;
            string fits = item != null && !ItemUsability.Unusable(item) ? UiText.Str(item, "FitCells") : "";
            // the server names the main hand for every weapon; a one-handed one also goes into the off hand, and either hand's into the other
            bool second = OffHand.Takes(item), between = source != null && source.View == ViewId.Equipped;
            _lit = false;
            for (int i = Lamps.Count - 1; i >= 0; i--)
            {
                var lamp = Lamps[i];
                if (lamp.Cell == null) { Lamps.RemoveAt(i); continue; }
                bool on = between ? OffHand.Swaps(lamp.Cell, source)
                    : fits.Length > 1 && (Lights(fits, UiText.Str(item, "Name"), lamp.Cell.View, lamp.Cell.Index, Worn) || second && lamp.Cell.View == ViewId.Equipped && lamp.Cell.Index == ViewId.OffHandSlot);
                if (lamp.Edge.enabled != on) lamp.Edge.enabled = lamp.Fill.enabled = on;
                _lit |= on;
            }
        }

        static bool FromPack(int view) => view >= 1 && view <= 3 || view == ViewId.ShipEquip || view == ViewId.ShipArticle;

        static IDictionary<string, object> Worn(int view, int cell) => UiData.Item(view, cell);

        /// <summary>Whether the cell takes the article (server: ClientSession.WearCell, FitShipArm, FitCannons).</summary>
        public static bool Lights(string fits, string name, int view, int cell, Func<int, int, IDictionary<string, object>> worn)
        {
            if (fits.Length < 2 || view != (fits[0] == 'S' ? ShipGear : ViewId.Equipped)) return false;
            int colon = fits.IndexOf(':');
            string kind = colon < 0 ? "" : fits.Substring(colon);
            var cells = new List<int>();
            foreach (string part in (colon < 0 ? fits.Substring(1) : fits.Substring(1, colon - 1)).Split(','))
                if (int.TryParse(part, out int n)) cells.Add(n);
            if (!cells.Contains(cell)) return false;
            if (cells.Count == 1) return true;
            if (view == ShipGear)
            {
                // cannons: every side that is empty or has the same type; auxiliary articles: every empty cell, or their kind's own
                var there = worn(view, cell);
                return there == null || UiText.Str(there, "Name") == name || kind.Length > 0 && UiText.Str(there, "FitCells").EndsWith(kind, StringComparison.Ordinal);
            }
            // the cell with the same kind of tool, else a free one, else the first
            if (kind.Length > 0)
                foreach (int n in cells)
                    if (worn(view, n) is { } same && UiText.Str(same, "FitCells").EndsWith(kind, StringComparison.Ordinal)) return n == cell;
            foreach (int n in cells) if (worn(view, n) == null) return n == cell;
            return cells[0] == cell;
        }
    }
}

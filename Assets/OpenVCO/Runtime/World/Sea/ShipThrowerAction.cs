using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// SHIP-14 (an OpenVCO addition; 0.70 throws with the Grappling stunt from the one grappling cell): the thrower has its
    /// own cell (view 10, one of the auxiliary cells 7-9: ShipCells) beside the grappling hook of cell 6, and its own sea bar
    /// action "Throw" (server ClientSession.ThrowerFunction). The action sends the word as a command; the server throws with
    /// the Grappling stunt's level, SP and cooldown at the current target.
    /// </summary>
    public static class ShipThrowerAction
    {
        const int Cell = 7;
        public const string Function = "ShipThrower";
        /// <summary>The picture when the cell is empty: the Greek Fire Thrower's (IDName00003604).</summary>
        const int EmptyPhoto = 190591;

        /// <summary>The fitted thrower, null without one.</summary>
        public static Dictionary<string, object> CellItem => UI.ShipCells.Find(UI.ShipCells.Thrower, Cell);

        public static Sprite Icon()
        {
            var item = CellItem;
            int photo = item != null ? UI.UiText.Int(item, "Photo", 0) : 0;
            if (photo == 0) photo = EmptyPhoto;
            return UI.VcoUi.Sprites != null ? UI.VcoUi.Sprites.Icon(photo) : null;
        }

        /// <summary>Why Throw cannot be used now, null when it can.</summary>
        public static string Unusable()
        {
            if (!UI.UiData.AtSea) return "A thrower is used at sea.";
            if (CellItem == null) return "No thrower is fitted: put one into an auxiliary slot of the ship window in port.";
            return null;
        }

        public static string Tooltip()
        {
            var item = CellItem;
            string thrower = item != null ? UI.UiText.Get(UI.UiText.Str(item, "Name")) : "no thrower fitted";
            string why = Unusable();
            return "<color=" + UI.UiTooltip.Yellow + ">" + Core.Loc.Tr("Throw") + "</color>\n" + Core.Loc.Tr(thrower)
                + "\n" + Core.Loc.Tr("Throws at the ship you attack, with the Grappling stunt (its SP and its wait).")
                + (why != null ? "\n<color=#ff8060>" + Core.Loc.Tr(why) + "</color>" : "");
        }

        /// <summary>The Throw action (bar key, click, Command window).</summary>
        public static void Use()
        {
            var hud = UI.GameUi.Instance?.Screen as UI.HudScreen;
            string why = Unusable();
            if (why != null) { hud?.ShowPrompt(why); return; }
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            c?.Command(Function);
        }
    }
}

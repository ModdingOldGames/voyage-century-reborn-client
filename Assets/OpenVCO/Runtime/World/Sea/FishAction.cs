using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// "Fish" (ours, server ClientSession.FishHere): the At Sea row of the Command window, and the sea bar once dragged there.
    /// It sends the word as a command; the server casts the net in the offshore water the ship lies in (the Harvest script's
    /// Gather step) and says why not (no skill, no net, no fishing ground here, the ship moving). The net then casts again by
    /// itself while the ship lies still. Before, a player could fish only through the Harvest script (Soldier96 2026-12-26).
    /// </summary>
    public static class FishAction
    {
        public const string Function = "Fish";
        const string Skill = "SKILL_HALIEUTICS";

        /// <summary>0.70's Fishing skill picture (draw.ini SKILL_HALIEUTICS_icon, as the skill window; skilllphoto.ini has none).</summary>
        public static Sprite Icon() => UI.VcoUi.Sprites?.Draw(Skill + "_icon") ?? UI.UiData.SkillIcon(Skill);

        /// <summary>Why Fish cannot be used now, null when it can (the server checks the rest).</summary>
        public static string Unusable() => UI.UiData.AtSea ? null : "Fishing is done from your ship at sea.";

        public static string Tooltip()
        {
            string why = Unusable();
            return "<color=" + UI.UiTooltip.Yellow + ">" + Core.Loc.Tr("Fish") + "</color>\n"
                + Core.Loc.Tr("Casts your fishing net in the offshore waters around a port. The ship must lie still; the net then casts again by itself. Needs the Fishing skill and a fishing net (fitted or in the bag).")
                + (why != null ? "\n<color=#ff8060>" + Core.Loc.Tr(why) + "</color>" : "");
        }

        /// <summary>The Fish action (bar key, click, Command window).</summary>
        public static void Use()
        {
            var hud = UI.GameUi.Instance?.Screen as UI.HudScreen;
            string why = Unusable();
            if (why != null) { hud?.ShowPrompt(Core.Loc.Tr(why)); return; }
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            c?.Command(Function);
        }
    }
}

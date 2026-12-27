using System;
using System.IO;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// Soldier96 2026-12-26: a click on the cannon-ball icons did nothing although their tip promised another kind, and the
    /// shipyard's "How many?" for balls sold by the lot read as rounds (400 typed, 4,000 rounds bought). These fail when lost.
    /// </summary>
    static class SeaHudChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string hud = File.ReadAllText(Path.Combine(runtime, "UI", "Screens", "HudScreen.cs"));
            string shop = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "ShopPanel.cs"));
            check(hud.Contains("_ammoIconL.gameObject.AddComponent<Button>().onClick.AddListener(() => NextAmmo(true))")
                && hud.Contains("_ammoIconR.gameObject.AddComponent<Button>().onClick.AddListener(() => NextAmmo(false))"), "sea HUD: a click on either cannon-ball icon loads another kind");
            check(hud.Contains("Client.Command(\"NextAmmo \" + (left ? \"L \" : \"R \")") && hud.Contains("You have no other kind of cannon ball aboard."), "sea HUD: the click sends NextAmmo and says when there is no other kind");
            string command = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "CommandPanel.cs"));
            string entity = File.ReadAllText(Path.Combine(runtime, "World", "EntityView.cs"));
            check(hud.Contains("slot.DoubleClick = s => UseHot(s.Index);"), "shortcut bar: a double click uses the shortcut and does not remove it (Greek Fire Thrower vanished)");
            check(command.Contains("if (name == World.ShipThrowerAction.Function) return World.ShipThrowerAction.Unusable() == null ? Color.white : DisabledTint;")
                && hud.Contains("_cooldowns.TryGetValue(\"s:US_HOOK\", out var hook)"), "shortcut bar: the thrower greys when it can not be thrown and shows the Grappling wait");
            check(hud.Contains("bool captain = !land && target.Category == EntityCategory.Player && target.Int(\"Photo\", 0) > 0;"), "target frame: a player's ship at sea shows its captain's face");
            check(command.Contains("actions.Add((World.FishAction.Icon(), World.FishAction.Tooltip(), World.FishAction.Use, World.FishAction.Function, false));")
                && hud.Contains("name == OpenVCO.World.FishAction.Function) { OpenVCO.World.FishAction.Use(); return; }"), "Command window: Fish in the At Sea row and on the sea bar");
            check(entity.Contains("if (BattlefieldDoor(ModelOf(Entity))) return;"), "sea map: a battlefield marker keeps its size in the world when the camera zooms in");
            check(shop.Contains("How many lots of {0} rounds of {1} do you want to buy (1-{2})?") && shop.Contains("{0} × {1} = {2} rounds, {3} silver"), "shipyard: balls sold by the lot are asked for in lots and the rounds shown while typing");
        }
    }
}

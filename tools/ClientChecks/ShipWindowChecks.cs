using System;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// The empty cells of the ship window (Soldier96 2026-12-27): one plain hook, then three equal auxiliary cells with our own
    /// shield. Players took a hook or 0.70's hook-and-net picture in those three for a second grappling cell (rc11, rc12), so
    /// none of them may show one. The mines and the thrower are found by article, not by cell.
    /// </summary>
    static class ShipWindowChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string panel = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "FleetPanel.cs"));
            string cells = File.ReadAllText(Path.Combine(runtime, "UI", "ShipCells.cs"));
            check(Regex.IsMatch(panel, @"\(""OTHER3"", 6, ""Other_00000277_S/Hook"", ""Grappling hook or thrower \(one of the two\)""\)"), "ship window: the grappling cell shows the plain hook, no words");
            foreach (string cell in new[] { @"""OTHER2"", 7", @"""OTHER1"", 8", @"""TORPEDO"", 9" })
                check(Regex.IsMatch(panel, @"\(" + cell + @", EmptyFrame, AuxiliaryTip\)"), "ship window: auxiliary cell " + cell + " is like the other two");
            check(!Regex.IsMatch(panel, @"\d, ""adminicle"), "ship window: no hook-and-net picture and no painted words");
            check(panel.Contains("_shields[a.Slot] = Shield(cell)") && cells.Contains("ship-auxiliary.png"), "ship window: the empty auxiliary cells show our shield");
            check(File.Exists(Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "ship-auxiliary.png")), "ship window: the shield picture is there");
            foreach (string file in new[] { "MineAim.cs", "ShipThrowerAction.cs" })
                check(File.ReadAllText(Path.Combine(runtime, "World", "Sea", file)).Contains("UI.ShipCells.Find("), "sea: " + file + " finds its article in any auxiliary cell");
            // the catch lies on the Article page (server ClientSession.FishHold): sold to a Trader and stored at the warehouse from there
            check(panel.Contains("cell.View == ViewId.ShipArticle && shop.TraderTakes(cell)"), "ship window: a click on caught goods on the Article page sells them to a Trader");
            check(panel.Contains("Ui.Panel<WarehousePanel>().IsOpen) return false;") && panel.Contains("Client?.ClickItem(cell.View, cell.Index);"), "ship window: with the warehouse open a click on the Article page stores the stack");
        }
    }
}
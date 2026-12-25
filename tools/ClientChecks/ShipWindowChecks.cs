using System;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// The empty mine cell of the ship window shows the Mechanical Mine faintly, not the grey hook-and-net picture (player report
    /// on rc11, released in rc12). The change was once left behind on the rc12 line, so it is held here: these fail when it is lost.
    /// </summary>
    static class ShipWindowChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string panel = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "FleetPanel.cs"));
            string aim = File.ReadAllText(Path.Combine(runtime, "World", "Sea", "MineAim.cs"));
            check(Regex.IsMatch(panel, @"\(""TORPEDO"", 9, null, ""Sea mines""\)"), "ship window: the mine cell has no hook-and-net picture and is called Sea mines");
            check(panel.Contains("_mineFaint = MineFaint(cell)") && panel.Contains("Icon(MineAim.EmptyPhoto)"), "ship window: the empty mine cell shows the faint mine");
            check(Regex.IsMatch(aim, @"EmptyPhoto = 190534;"), "ship window: the faint mine is 0.70's Mechanical Mine (190534)");
        }
    }
}

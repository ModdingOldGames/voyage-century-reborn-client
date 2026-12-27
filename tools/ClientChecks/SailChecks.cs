using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// Sails of two yards that share corner names are both drawn (SailGroups; Soldier96 2026-12-26: the Caraoelle Sailboat showed a
    /// yard without its sail). Grouped by name alone, the second yard's corners overwrote the first's.
    /// </summary>
    static class SailChecks
    {
        public static void Run(Action<bool, string> check)
        {
            var lateens = new List<(int, string)> { (1, "st701_1"), (1, "st701_2"), (1, "st701_3"), (2, "st701_1"), (2, "st701_2"), (2, "st701_3") };
            check(SailGroups.Keys(lateens).Distinct().Count() == 2, "sails: two yards with the same corner names make two sails");
            var jib = new List<(int, string)> { (0, "st102_1"), (3, "st102_2"), (3, "st102_3") };
            check(SailGroups.Keys(jib).Distinct().Count() == 1, "sails: one sail whose corners lie on two parts stays one");
            check(SailGroups.Keys(new List<(int, string)> { (0, "rope") })[0] == null, "sails: a label without a corner number is no corner");

            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string ships = client == null ? null : Path.Combine(client, "resource", "MODELS", "object", "ship");
            if (ships == null || !Directory.Exists(ships)) { Console.WriteLine("skip  sails of the 0.70 hulls: VCO_CLIENT_PATH names no 0.70 install"); return; }
            int Sails(int ship, params string[] files)
            {
                var labels = new List<(int, string)>();
                for (int p = 0; p < files.Length; p++)
                {
                    string path = Path.Combine(ships, ship.ToString(), files[p] + ".gm");
                    if (!File.Exists(path)) return -1;
                    labels.AddRange(GmModel.Load(path).Labels.Where(l => l.NodeName.StartsWith("sail", StringComparison.OrdinalIgnoreCase)).Select(l => (p, l.Name)));
                }
                return SailGroups.Keys(labels).Where(k => k != null).Distinct().Count();
            }
            check(Sails(2011070, "2211470_rey24_01", "2211770_rey27_01") == 2, "sails: the Caraoelle Sailboat's main and mizzen yards carry a sail each");
            check(Sails(2011010, "2211110_rey11_02", "2211410_rey11_02") >= 2, "sails: the Cruiser's fore and main yards carry their own sails");
        }
    }
}

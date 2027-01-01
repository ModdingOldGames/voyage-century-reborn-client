using System;
using System.IO;
using System.Linq;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>Every ship shows one of 0.70's large pictures at sea, never its small article picture enlarged (owner, 2027-01-01:
    /// the portrait of a level 10.5 ship was coarse).</summary>
    static class ShipPictureChecks
    {
        public static void Run(Action<bool, string> check)
        {
            check(ShipPictures.Number(2011047) == 16 && ShipPictures.Number(2011048) == 23 && ShipPictures.Number(2011049) == 27, "ship pictures: the ships between level 10 and 11 show the hull 0.70 draws them on");
            check(ShipPictures.Number(2011001) == 1 && ShipPictures.Number(6011001) == 1 && ShipPictures.Number(6011047) == 16, "ship pictures: the twin on the world map shows the same");
            check(ShipPictures.Number(2019002, 2011028) == 28, "ship pictures: one of our own ships shows the hull it stands in for, not the 0.70 ship with the same last digits");
            check(ShipPictures.Number(3320205) == 0 && ShipPictures.Number(0) == 0, "ship pictures: none for what is no ship");
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string icons = client == null ? null : Path.Combine(client, "resource", "TEXTURES", "interface", "icon");
            if (icons == null || !Directory.Exists(icons)) { Console.WriteLine("skip  ship pictures of the install: VCO_CLIENT_PATH names no 0.70 install"); return; }
            int[] sold = Enumerable.Range(1, 10).Concat(Enumerable.Range(12, 10)).Concat(Enumerable.Range(23, 10)).Concat(Enumerable.Range(34, 16)).Concat(Enumerable.Range(61, 10)).ToArray();
            var bare = sold.Where(n => !File.Exists(Path.Combine(icons, 200100 + ShipPictures.Number(2011000 + n) + ".tga.tx")) && !File.Exists(Path.Combine(icons, 2011000 + n + ".tga.tx"))).ToList();
            check(bare.Count == 0, "ship pictures: every 0.70 ship has one" + (bare.Count > 0 ? ", not " + string.Join(", ", bare) : ""));
        }
    }
}

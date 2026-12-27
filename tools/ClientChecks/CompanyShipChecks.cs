using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.ItemModels;

namespace OpenVCO.ClientChecks
{
    /// <summary>The looks of the companies' ships: mark, stand-in hulls, place of the figurehead, the one sail with the badge.</summary>
    static class CompanyShipChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            check(CompanyShips.Company(35) == 3 && CompanyShips.Grade(35) == 5 && CompanyShips.Company(11) == 1 && CompanyShips.Grade(11) == 1, "company ships: 11 is East India I, 35 Black Pennant V");
            check(new int?[] { null, 0, 1, 5, 10, 16, 41, 99, -11 }.All(m => CompanyShips.Company(m) == 0 && CompanyShips.Grade(m) == 0), "company ships: any other mark is a normal ship");
            string models = Path.GetFullPath(Path.Combine(runtime, "..", "..", "StreamingAssets", "ItemModels"));
            var stand = ItemModelPackage.ReadFallbacks(Path.Combine(models, ItemModelPackage.FallbackFile));
            var hulls = (from c in new[] { 0, 1, 2 } from g in Enumerable.Range(1, 5) select 2019020 + c * 10 + g).ToList();
            check(hulls.All(h => CompanyShips.IsCompanyHull(h) && ItemModelIds.Kind(h) == ItemModelKind.Ship && !ItemModelIds.IsTest(h)), "company ships: 15 hull numbers of our own");
            check(hulls.All(h => stand.TryGetValue(h, out int f) && f / 1000 == 2011), "company ships: every hull has a 0.70 stand-in in fallbacks.json");
            check(hulls.Where(h => stand.TryGetValue(h, out int f) && !CompanyShips.TryPlace(f, out _)).Count() == 0, "company ships: the figurehead has a place on every stand-in");
            foreach (int c in new[] { 1, 2, 3 })
                check(ItemModelIds.Kind(CompanyShips.Figurehead(c)) == ItemModelKind.Figurehead && Directory.GetDirectories(Path.Combine(models, "figureheads"), CompanyShips.Figurehead(c) + "_*").Length == 1
                    && Directory.GetFiles(Path.Combine(models, "sails"), 2990000 + c + "*.png", SearchOption.AllDirectories).Length == 3, "company " + c + ": figurehead, plain cloth, cloth with the badge and its back are there");
            // the largest hull is about 92 m long; a port without a row for that length would show no ship
            var rows = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(runtime, "World", "Town", "PortShipBerths.cs")), @"new Berth\((\d+),.*, (\d+)f\)")
                .Select(m => (Scene: m.Groups[1].Value, Max: int.Parse(m.Groups[2].Value))).GroupBy(r => r.Scene).ToList();
            check(rows.Count > 10 && rows.All(s => s.Any(r => r.Max == 0 || r.Max >= 100)), "company ships: every port with berths has one for the largest hull (" + rows.Count + " ports)");
            check(CompanyShips.PlainField(2990001).From > 0.2f && CompanyShips.PlainField(2990002) == (0f, 1f) && CompanyShips.ClothOf(2990003) == 3 && CompanyShips.ClothOf(2910004) == 0, "company ships: cloth numbers, and the East India field without its stripes");
            var sails = new List<EmblemSail> { new EmblemSail(false, 2, 400), new EmblemSail(true, 1, 200), new EmblemSail(true, 2, 90), new EmblemSail(true, 2, 120) };
            check(CompanyShips.EmblemSail(sails) == 3, "badge: the largest square sail of the main mast");
            check(CompanyShips.EmblemSail(sails.Take(2).ToList()) == 1, "badge: without one, the largest square sail");
            check(CompanyShips.EmblemSail(new List<EmblemSail> { new EmblemSail(false, 1, 153), new EmblemSail(false, 2, 231), new EmblemSail(false, 3, 61) }) == 1, "badge: on a ship with only triangular sails, the largest");
            check(CompanyShips.EmblemSail(new List<EmblemSail>()) == -1, "badge: none without sails");
        }
    }
}

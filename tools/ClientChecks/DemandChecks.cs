using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>Every demand of every article has its line in the article's window. Needs the server's catalogue (VCO_SERVER_DATA,
    /// the "data/game" folder) and the player's install (VCO_CLIENT_PATH); left out without them.</summary>
    static class DemandChecks
    {
        public static void Run(Action<bool, string> check)
        {
            var ring = ItemDemands.Lines("SKILL_EXCHANGE", 91, 0, -1, k => k, t => t);
            check(ring.Count == 1 && ring[0] == "Needs SKILL_EXCHANGE 91", "a second skill has a line of its own");
            check(ItemDemands.Lines("A,B,C", 40, 3, 1, k => k, t => t).Count == 3, "a choice of skills, a rank and a sex are three lines");
            check(ItemDemands.Lines("", 0, 0, -1, k => k, t => t).Count == 0, "nothing asked for, nothing said");
            check(ItemDemands.Lines("", 0, 0, -1, k => k, t => t, "Mine").SequenceEqual(new[] { "Needs a merchant ship" }), "a mine names the merchant ship it needs");

            string data = Environment.GetEnvironmentVariable("VCO_SERVER_DATA"), install = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            if (string.IsNullOrEmpty(data) || string.IsNullOrEmpty(install)) { Console.WriteLine("  (demands of the catalogue not checked: VCO_SERVER_DATA is not set)"); return; }
            string tips = Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(install, "resource", "ini", "window", "suspend", "data", "suspend_goods.ini")));
            int articles = 0, two = 0;
            var hidden = new SortedSet<string>();
            void Walk(JsonElement e, string key)
            {
                if (e.ValueKind != JsonValueKind.Object) return;
                var needs = e.EnumerateObject().Where(p => p.Name.StartsWith("Need", StringComparison.Ordinal)).ToList();
                if (needs.Count > 0)
                {
                    articles++;
                    if (needs.Count(p => !p.Name.EndsWith("Level", StringComparison.Ordinal) || p.Name == "NeedShipLevel" || p.Name == "NeedWorkLevel") > 1) two++;
                    foreach (var p in needs)
                        if (!ItemDemands.Own.Contains(p.Name) && !tips.Contains("{" + p.Name + "}")) hidden.Add(key + " " + p.Name);
                }
                foreach (var p in e.EnumerateObject()) Walk(p.Value, p.Name);
            }
            foreach (string file in new[] { Path.Combine("generated", "items.json"), "itemprops.json" })
                using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, file)))) Walk(doc.RootElement, "");
            check(articles > 900 && hidden.Count == 0, hidden.Count == 0 ? articles + " articles ask for something, " + two + " for two things: each demand has its line" : "demands without a line: " + string.Join("; ", hidden.Take(20)));
        }
    }
}

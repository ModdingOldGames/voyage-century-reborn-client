using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>The trade route window (TradeRoutesPanel): its titles and messages are whole sentences with a text in every language,
    /// and the line beside the name follows the number of rounds.</summary>
    static class RouteWindowChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string code = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "TradeRoutesPanel.cs"));
            check(!Regex.IsMatch(code, "\\b(?:OpenPicker|Say)\\((?:GoodsName\\(|\"[^\"]*\"\\s*\\+)"), "no title or message of the route window is put together from English pieces");
            Match rounds = Regex.Match(code, "Stepper\\(\"Rounds[^\\n]*");
            check(rounds.Success && rounds.Value.Contains("UpdateInfo()"), "the line beside the route's name follows the rounds");

            check(File.ReadAllText(Path.Combine(runtime, "UI", "UiText.cs")).Contains("Loc.Goods(keyOrText + \".name\")")
                && Regex.IsMatch(code, "string GoodsName\\(string key\\) => [^;]*UiText\\.Get\\(key\\)")
                && code.Contains("m => GoodsName(m.Value)"), "the route window and its running messages name a good by its own name (goods.json)");
            var templates = new HashSet<string>();
            foreach (Match call in Regex.Matches(code, "string\\.Format\\(Core\\.Loc\\.Tr\\(([^)]*?(?:\"[^\"]*\"[^)\"]*)+)\\)"))
                foreach (Match text in Regex.Matches(call.Groups[1].Value, "\"([^\"]*)\"")) templates.Add(text.Groups[1].Value);
            check(templates.Count >= 14, "the filled texts of the route window are found (" + templates.Count + ")");
            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                string path = Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language, "client-ui.json");
                var table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                var goods = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(path), "goods.json")));
                check(goods.ContainsKey("IDName00003418.name"), language + ": oranges have their own name as a good, not the colour's");
                var left = templates.Where(t => !table.ContainsKey(t)).ToList();
                check(left.Count == 0, language + ": the route window has a text for every line it fills" + (left.Count > 0 ? ", missing: " + string.Join(" | ", left) : ""));
            }
        }
    }
}

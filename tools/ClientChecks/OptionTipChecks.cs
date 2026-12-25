using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The tips of the settings (ControlPanel): caption and text come out translated in every language.</summary>
    static class OptionTipChecks
    {
        const string Literal = "\"((?:[^\"\\\\]|\\\\.)*)\"";

        public static void Run(Action<bool, string> check, string runtime)
        {
            string code = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "ControlPanel.cs"));
            var tips = new List<string>();
            // whole tips; the one with a folder's name in it (HD textures) is not a fixed text
            foreach (Match m in Regex.Matches(code, "UiTooltip\\.Yellow \\+ (" + Literal + "(?:\\s*\\+\\s*" + Literal + ")*)\\);"))
                tips.Add("<color=#dfb943" + Text(m.Groups[1].Value));
            // the camera rows: caption and text apart
            foreach (Match m in Regex.Matches(code, "Row\\(\"cbx\\w+\", " + Literal + ", \\d+,[^\"]*?" + Literal + "\\);"))
                tips.Add("<color=#dfb943>" + Regex.Unescape(m.Groups[1].Value) + "</color>\n" + Regex.Unescape(m.Groups[2].Value));
            check(tips.Count >= 12, "the tips of the settings are found (" + tips.Count + ")");

            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                string path = Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language, "client-ui.json");
                var table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                string Exact(string s) => table.TryGetValue(s, out string t) ? t : null;
                var left = new List<string>();
                foreach (string tip in tips)
                {
                    var lines = new HashSet<string>((OptionTip.Translate(tip, Exact) ?? tip).Split('\n'));
                    left.AddRange(tip.Split('\n').Where(l => l.Length > 0 && lines.Contains(l)));
                }
                check(left.Count == 0, language + ": the tips of the settings have no English line" + (left.Count > 0 ? ": " + string.Join(" | ", left) : ""));
            }
            check(OptionTip.Translate("<color=#fff>A</color>\n<color=#fff>B</color>", s => "x") == null, "an article's tip with several coloured runs is left to TipText");
        }

        static string Text(string literals) => string.Concat(Regex.Matches(literals, Literal).Select(m => Regex.Unescape(m.Groups[1].Value)));
    }
}

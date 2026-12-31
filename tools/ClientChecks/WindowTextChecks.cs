using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>What the windows say against what they do: clicks of the Command window and the ship's pages, words put together, proofs.</summary>
    static class WindowTextChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string Code(params string[] path) => File.ReadAllText(Path.Combine(new[] { runtime, "UI" }.Concat(path).ToArray()));

            string command = Code("Panels", "CommandPanel.cs");
            check(Regex.IsMatch(command, @"slot\.LeftClick = slot\.RightClick = s => act\(\);\s+slot\.DoubleClick = s => \{ \};"),
                "Command window: a left click uses every function, as the right click, and a double click uses it once");
            string hud = Code("Screens", "HudScreen.cs");
            check(!hud.Contains("Right-click</color> an icon to use it"), "Command window: its button says that a click uses an icon");
            string fleet = Code("Panels", "FleetPanel.cs");
            check(fleet.Contains("UiText.ItemTooltip(item) + ShipPageHint(item)"), "ship's Equip and Article pages: the hint names what the right click does there");

            string tip = Code("UiTooltip.cs");
            int set = tip.IndexOf("t.text = line;"), read = tip.IndexOf("line = t.text;"), measured = tip.IndexOf("gen.Populate(line.Length");
            check(set > 0 && read > set && measured > read, "tooltips: the box is measured by the words shown, not by their English");

            var words = new List<string> { "Water: ", "HD textures: ", "Yes", "No", "Original", "Enhanced", "Enhanced High", "Click</color> an icon to use it; drag it onto the Shortcut Bar." };
            check(!Regex.IsMatch(Code("Panels", "ControlPanel.cs"), "\\.text = \"[^\"]+\" \\+"), "Control Panel: no label puts English words together after the translation");
            check(hud.Contains("Core.Loc.Tr(prefix) + speaker"), "chat: the channel word before a line is translated");
            var prefixes = Regex.Matches(hud, "prefix = \"(\\[[^\"]+)\"").Select(m => m.Groups[1].Value).Where(w => w != "[GM]").Distinct().ToList();
            check(prefixes.Count >= 7, "chat: the channel words are found (" + prefixes.Count + ")");
            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                string folder = Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language);
                var known = new HashSet<string>();
                foreach (string file in new[] { "client-ui.json", "strings-by-english.json" })
                    known.UnionWith(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(folder, file))).Keys);
                var missing = words.Concat(prefixes).Where(w => !known.Contains(w) && !known.Any(k => w.Length > 30 && k.EndsWith(w, StringComparison.Ordinal))).ToList();
                check(missing.Count == 0, language + ": display labels and channel words are in the table" + (missing.Count > 0 ? ": " + string.Join(" | ", missing) : ""));
            }

            check(InstallNumbers.Fix("can hold about 1,0000 audience, some even over 40,000; 4,000,000 dan at 12,5000") == "can hold about 10,000 audience, some even over 40,000; 4,000,000 dan at 125,000",
                "install texts: 1,0000 is 10,000, right numbers stay");
            check(Code("Panels", "InventoryPanel.cs").Contains("t.Name == \"task_finding\") Refresh();"), "bag: an open bag follows an authentication at once");
            int State(string key) => key == "done" ? 1 : key == "open" ? 0 : -1;
            check(ProofLine.Done("done", State) && ProofLine.Done("new|done", State) && !ProofLine.Done("done|open", State) && !ProofLine.Done("new", State) && !ProofLine.Done("", State),
                "a proof says 'Already authenticated' only when an identifier takes no more of it");
        }
    }
}

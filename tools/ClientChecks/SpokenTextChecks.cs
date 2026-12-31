using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>Every text the client asks for in the player's language (Loc.Tr("...") and Find NPC's Say("...")) is in the tables of
    /// all languages; and the lines put together from a caption and somebody else's sentence are translated part by part.</summary>
    static class SpokenTextChecks
    {
        static readonly Regex Asked = new Regex("(?:Loc\\.Tr|\\bSay)\\((?:[^\"();]*\\? )?\"((?:[^\"\\\\]|\\\\.)*)\"(?=\\s*[,):])(?:\\s*: \"((?:[^\"\\\\]|\\\\.)*)\"(?=\\s*[,)]))?");
        /// <summary>A caption stuck in front of a sentence that is not known here: no table knows the whole ("Last: " + status).</summary>
        static readonly Regex Stuck = new Regex("\"(?:Running|Last|Pick up|Find NPC|Auto Navigate to|Market): ?\" ?\\+|>(?:Ready to hand in|Journal|Quest available)[:<]");

        /// <summary>The names of the quests in the trade route window: a text for each in every language, found by the translator, and no
        /// name of the original game readable in the file. Chinese: 471 names stand in the original's own table, on the player's computer only.</summary>
        static void QuestNames(Action<bool, string> check, string runtime)
        {
            string data = Environment.GetEnvironmentVariable("VCO_SERVER_DATA");
            string quests = string.IsNullOrEmpty(data) ? null : Path.Combine(data, "generated", "quests.json");
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (quests != null && File.Exists(quests))
                using (var read = JsonDocument.Parse(File.ReadAllText(quests))) Collect(read.RootElement, names);
            else Console.WriteLine("  (names of the quests not checked: VCO_SERVER_DATA is not set)");
            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                var table = Formats.I18n.FlatJson.Parse(File.ReadAllText(Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language, "quest-names.json")));
                check(table.Keys.All(k => k.StartsWith(Formats.I18n.HiddenKey.LatePrefix, StringComparison.Ordinal)), language + ": the names of the quests are kept by hash only");
                if (names.Count == 0) continue;
                var translator = new Formats.I18n.Translator(language);
                translator.AddTable(table);
                var unknown = names.Where(n => !table.ContainsKey(Formats.I18n.HiddenKey.Late(n))).ToList();
                int empty = names.Count(n => translator.Exact(n) == null);
                check(names.Count > 1000 && unknown.Count == 0 && empty <= (language == "zh" ? 471 : 0),
                    language + ": " + names.Count + " names of quests, " + empty + " without a text of ours" + (unknown.Count > 0 ? ", unknown: " + string.Join(" | ", unknown.Take(5)) : ""));
            }
        }

        static void Collect(JsonElement e, HashSet<string> names)
        {
            if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Collect(x, names);
            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("Giver", out _) && e.TryGetProperty("Name", out var name) && name.GetString() is string text && text.Length > 0) names.Add(text);
            foreach (var x in e.EnumerateObject()) Collect(x.Value, names);
        }

        public static void Run(Action<bool, string> check, string runtime)
        {
            var asked = new Dictionary<string, string>(StringComparer.Ordinal);
            var stuck = new List<string>();
            foreach (string file in Directory.GetFiles(runtime, "*.cs", SearchOption.AllDirectories))
            {
                string code = File.ReadAllText(file);
                foreach (Match m in Asked.Matches(code))
                    foreach (string raw in new[] { m.Groups[1].Value, m.Groups[2].Value })
                        if (Regex.IsMatch(raw, "[A-Za-z]{2}") && raw[0] != '/') asked[Regex.Unescape(raw)] = Path.GetFileName(file);   // "/sail" is a command
                foreach (Match m in Stuck.Matches(code)) stuck.Add(Path.GetFileName(file) + " " + m.Value);
            }
            check(asked.Count > 500, "the texts the client asks for are found (" + asked.Count + ")");
            check(stuck.Count == 0, "no caption is put before a sentence untranslated" + (stuck.Count > 0 ? ": " + string.Join(" | ", stuck) : ""));
            QuestNames(check, runtime);
            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                var known = new HashSet<string>(StringComparer.Ordinal);
                foreach (string table in Directory.GetFiles(Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language), "*.json"))
                    using (var read = JsonDocument.Parse(File.ReadAllText(table)))
                        if (read.RootElement.ValueKind == JsonValueKind.Object)
                            foreach (var row in read.RootElement.EnumerateObject()) known.Add(row.Name);
                var missing = asked.Where(a => !known.Contains(a.Key)).Select(a => a.Key + " (" + a.Value + ")").ToList();
                check(missing.Count == 0, language + ": every text the client asks for is in the tables" + (missing.Count > 0 ? ": " + string.Join(" | ", missing) : ""));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The tips of the skills: no "Requirement:null", and every line of ours in the player's language. The tooltip translates
    /// coloured runs only, so a plain one has to be translated where it is written.</summary>
    static class SkillTipChecks
    {
        static readonly Regex Plain = new Regex("(?:Append\\(|\\+ ?|\\? ?|: ?)\"((?:\\\\n)?[A-Z][a-z]+(?: |:)[^\"]*)\"");

        public static void Run(Action<bool, string> check, string runtime)
        {
            check(NoDemand.IsEmpty("\\1c4292852035#Requirement:\\1c4294856704#\u0003null") && NoDemand.IsEmpty("\\1c4292852035#(Talent\u0003Required:\u0003Null)"), "a requirement of null is left out");
            check(!NoDemand.IsEmpty("\\1c4292852035#Requirement:\\1c4294856704#Sword 30") && !NoDemand.IsEmpty("Annull: annulled"), "a real requirement stays");
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string hover = client == null ? null : Path.Combine(client, "resource", "ini", "window", "suspend", "data", "Suspend.ini");
            if (hover != null && File.Exists(hover))
            {
                var with = File.ReadAllLines(hover, Encoding.Latin1).Where(l => Regex.IsMatch(l, "\\bnull\\b", RegexOptions.IgnoreCase)).ToList();
                var left = with.Where(l => !NoDemand.IsEmpty(l.Substring(l.IndexOf('=') + 1).Trim())).ToList();
                check(with.Count > 70 && left.Count == 0, "no hover text of 0.70 shows \"null\" (" + with.Count + " lines)" + (left.Count > 0 ? ": " + left[0] : ""));
            }

            string tips = File.ReadAllText(Path.Combine(runtime, "UI", "SuspendTips.cs")), tutor = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "SkillTutorPanel.cs"));
            string route = File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "Feeds070Panels.cs"));
            string special = Between(tips, "public static string Special(", "public sealed class StuntLevels") + Between(tips, "public static string Skill(", "public static string SelfProp(");
            string lessons = Between(tutor, "string MissingRequirement(", "\n    }\n}");
            // what stands inside Loc.Tr(...) is translated, also the second of two ("Next level" : "Level 1")
            var raw = Plain.Matches(Regex.Replace(special + lessons, "Tr\\((?:[^\"()]*\\? )?\"[^\"]+\"(?:\\s*: \"[^\"]+\")?", "Tr(")).Select(m => m.Groups[1].Value).ToList();
            check(raw.Count == 0, "no line of a skill's tip is written untranslated" + (raw.Count > 0 ? ": " + string.Join(" | ", raw) : ""));

            var said = Regex.Matches(special + lessons, "Tr\\((?:[^\"()]*\\? )?\"([^\"]+)\"(?:\\s*: \"([^\"]+)\")?").SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value })
                .Concat(Regex.Matches(Between(route, "PointHints =", "};"), "\"([^\"]+)\"").Select(m => m.Groups[1].Value)).Where(s => s.Length > 0).Distinct().ToList();
            check(said.Count >= 16, "the lines of the skills' tips are found (" + said.Count + ")");
            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                var table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language, "client-ui.json")));
                var missing = said.Where(s => !table.TryGetValue(s, out string t) || t == s).ToList();
                check(missing.Count == 0, language + ": the tips of the skills have no English line" + (missing.Count > 0 ? ": " + string.Join(" | ", missing) : ""));
            }
        }

        static string Between(string text, string from, string to)
        {
            text = text.Replace("\r", "");
            int a = text.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : text.IndexOf(to, a, StringComparison.Ordinal);
            if (b < 0) throw new InvalidOperationException("not found: " + from);
            return text.Substring(a, b - a);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>The server's lines and 0.70's hover texts come in the player's language: no window compares one with English words
    /// as it came. Use a number or a command, Loc.ToEnglish / Loc.Tagged, or SuspendTips.Render(.., english: true).</summary>
    static class ServerWordChecks
    {
        static readonly Regex Raw = new Regex("(?<!English\\()\\b(?:m|msg|message|line|entry|option)\\.Text(?:\\s*\\?\\?\\s*\"\")?\\)?\\s*(?:\\.(?:StartsWith|EndsWith|Contains|IndexOf)\\(|==\\s*)\"([^\"]*[A-Za-z]{3}[^\"]*)\"");
        static readonly Regex Command = new Regex("^[A-Za-z]*[a-z][A-Z]\\w* ?$");   // "TownSeats ": script commands are not translated
        static readonly Regex Tip = new Regex("(\\w+)\\s*=\\s*SuspendTips\\.Render\\((?![^;]*english: true)");

        public static void Run(Action<bool, string> check, string runtime)
        {
            var found = new List<string>();
            int files = 0;
            foreach (string file in Directory.GetFiles(runtime, "*.cs", SearchOption.AllDirectories))
            {
                files++;
                string code = File.ReadAllText(file), name = Path.GetFileName(file);
                foreach (Match m in Raw.Matches(code)) if (!Command.IsMatch(m.Groups[1].Value)) found.Add(name + ": " + m.Value);
                foreach (Match m in Tip.Matches(code))
                {
                    // the text drawn from the hover file, searched for a word within the same method
                    int end = code.IndexOf("\n        }", m.Index, StringComparison.Ordinal);
                    string rest = code.Substring(m.Index, (end < 0 ? code.Length : end) - m.Index);
                    if (Regex.IsMatch(rest, "\\b" + m.Groups[1].Value + "\\.(?:StartsWith|EndsWith|Contains|IndexOf)\\(\"[A-Za-z]{3}")) found.Add(name + ": " + m.Value + "...");
                }
            }
            check(files > 100, "the client's source is read (" + files + " files)");
            check(found.Count == 0, "no text of the server or of a tooltip is compared with English words as it came" + (found.Count > 0 ? ": " + string.Join("; ", found) : ""));
        }
    }
}

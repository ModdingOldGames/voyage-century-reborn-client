using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenVCO.ClientChecks
{
    /// <summary>Every choice in the Control Panel does something: its value is read outside the settings windows.</summary>
    static class SettingUseChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            string panels = Path.Combine(runtime, "UI", "Panels");
            var saved = new HashSet<string>();
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(panels, "ControlPanel.cs")), "v => (?:\\{[^}]*?)?c\\.(\\w+) = ")) saved.Add(m.Groups[1].Value);
            saved.Remove("DisplayType"); // which preset is ticked
            check(saved.Count >= 30, "the choices of the Control Panel are found (" + saved.Count + ")");

            var windows = new[] { "ControlPanel.cs", "SettingsPanel.cs", "ClientConfig.cs" };
            string code = string.Join("\n", Directory.GetFiles(runtime, "*.cs", SearchOption.AllDirectories).Where(f => !windows.Contains(Path.GetFileName(f))).Select(File.ReadAllText));
            if (code.Contains("VoicePercent")) saved.Remove("VoiceVolume"); // read through this property
            var unread = saved.Where(name => !Regex.IsMatch(code, "\\b" + name + "\\b")).ToList();
            check(unread.Count == 0, "every choice of the Control Panel is used by the game" + (unread.Count > 0 ? ": not " + string.Join(", ", unread) : ""));
        }
    }
}

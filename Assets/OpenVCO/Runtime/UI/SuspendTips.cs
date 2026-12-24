using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Formats.Ini;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original hover tooltips ("suspend" boxes): ini/window/suspend/data/Suspend.ini (912 sections in 0.70, 420 in 1.21)
    /// and Buffs_suspend.ini (856 / 102). A section is named after the control, skill, item key or buff it describes; its
    /// lines are "n.item = text" (n = 0, 1, ...; "n.Center" centres one). Text segments start with "\1c&lt;ARGB decimal&gt;#"
    /// (colour), "${Name}" is a property of the player / ship (VIEW,11,1 lines name the ship view) and the English build lost
    /// its spaces, which <see cref="UiText.Readable"/> restores. Lines whose only text is an unknown property are dropped.
    /// </summary>
    public static class SuspendTips
    {
        static IniFile _suspend, _buffs;
        static bool _loaded;

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            _suspend = LoadIni("ini/window/suspend/data/Suspend.ini");
            _buffs = LoadIni("ini/window/suspend/data/Buffs_suspend.ini");
        }

        static IniFile LoadIni(string rel)
        {
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find(rel);
                return path != null ? IniFile.Load(path) : null;
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] " + rel + ": " + e.Message); return null; }
        }

        /// <summary>True when Suspend.ini (or Buffs_suspend.ini) has a section of that name.</summary>
        public static bool Has(string section)
        {
            Load();
            return Find(section) != null;
        }

        static IniSection Find(string section)
        {
            if (string.IsNullOrEmpty(section)) return null;
            return _suspend?.GetSection(section) ?? _buffs?.GetSection(section);
        }

        /// <summary>Rich text of a tooltip section, properties read through <paramref name="prop"/> (null = unknown).</summary>
        public static string Render(string section, Func<string, string> prop = null)
        {
            Load();
            var s = Find(section);
            if (s == null) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < 32; i++)
            {
                string item = s.Get(i.ToString(CultureInfo.InvariantCulture) + ".item");
                if (item == null) { if (i > 2) break; continue; }
                string line = Line(item.Trim(), prop);
                if (string.IsNullOrEmpty(line)) continue;
                if (sb.Length > 0) sb.Append('\n');
                // lines are left-aligned unless the section flags "n.Center" (the Buy button tip: centred title, body left)
                sb.Append(s.HasFlag(i.ToString(CultureInfo.InvariantCulture) + ".Center") ? UiTooltip.Center : UiTooltip.Left);
                sb.Append(line);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        static string Line(string item, Func<string, string> prop)
        {
            var sb = new StringBuilder();
            bool open = false, any = false;
            int i = 0;
            while (i < item.Length)
            {
                // \1c<argb>#  colour change
                if (item[i] == '\\' && i + 2 < item.Length && item[i + 1] == '1' && (item[i + 2] == 'c' || item[i + 2] == 'C'))
                {
                    int hash = item.IndexOf('#', i + 3);
                    if (hash > 0 && uint.TryParse(item.Substring(i + 3, hash - i - 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint argb))
                    {
                        if (open) sb.Append("</color>");
                        sb.Append("<color=#").Append(((argb >> 16) & 0xff).ToString("x2")).Append(((argb >> 8) & 0xff).ToString("x2"))
                          .Append((argb & 0xff).ToString("x2")).Append('>');
                        open = true;
                        i = hash + 1;
                        continue;
                    }
                }
                int end = item.IndexOf("\\1c", i, StringComparison.OrdinalIgnoreCase);
                if (end < 0) end = item.Length;
                if (end == i) { sb.Append(item[i]); i++; continue; }
                string text = Substitute(item.Substring(i, end - i), prop, ref any);
                if (text == null) return null; // a line about a property this client does not know
                string own = Core.Loc.Hover(item.Substring(i, end - i), name => name.StartsWith("_", StringComparison.Ordinal) ? "" : prop?.Invoke(name) ?? "");
                sb.Append(Escape(own ?? UiText.Readable(text)));
                i = end;
            }
            if (open) sb.Append("</color>");
            string r = sb.ToString().Trim();
            return r.Length == 0 || r == "0" ? null : r;
        }

        static string Substitute(string text, Func<string, string> prop, ref bool any)
        {
            if (text.IndexOf('$') < 0) return text;
            var sb = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                int d = text.IndexOf("${", i, StringComparison.Ordinal);
                if (d < 0) { sb.Append(text, i, text.Length - i); break; }
                sb.Append(text, i, d - i);
                int close = text.IndexOf('}', d + 2);
                if (close < 0) { sb.Append(text, d, text.Length - d); break; }
                string name = text.Substring(d + 2, close - d - 2);
                string v = name.StartsWith("_", StringComparison.Ordinal) ? "" : prop?.Invoke(name);
                if (v == null) return null;
                sb.Append(v);
                any = true;
                i = close + 1;
            }
            return sb.ToString();
        }

        static string Escape(string s) => s.Replace("<", "\u2039").Replace(">", "\u203a");

        static readonly System.Text.RegularExpressions.Regex Markup = new System.Text.RegularExpressions.Regex("<[^>]+>|[\u0002\u0004]");
        static readonly System.Text.RegularExpressions.Regex LevelLine = new System.Text.RegularExpressions.Regex(@"^\s*Level\s*(\d+)\s*[:\uff1a]\s*(.+)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// Hover text of a special skill (stunt or profession skill), Soldier96 rc6 SKILL-03: its 0.70 Suspend.ini text (for a
        /// profession skill the route window's KEY1 variant first: requirement, highest level, type, the per-level table),
        /// then the player's level and, from that table, what the current and the next level do. <paramref name="level"/>
        /// -1 leaves the level lines out; <paramref name="max"/> 0 = not known.
        /// </summary>
        public static string Special(string key, int level = -1, int max = 0, string section = null)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string tip = key.StartsWith("WORK_USKILL_", StringComparison.Ordinal) ? Render(key + "1", SelfProp) : null;
            if (tip == null && !string.IsNullOrEmpty(section)) tip = Render(section, SelfProp);
            tip = tip ?? Render(key, SelfProp);
            var sb = new StringBuilder(tip ?? "<color=" + UiTooltip.Yellow + ">" + UiText.Skill(key) + "</color>");
            if (level < 0) return sb.ToString();
            var levels = Levels(tip);
            sb.Append('\n').Append(UiTooltip.Left).Append("<color=").Append(UiTooltip.Bright).Append('>')
              .Append(level > 0 ? "Your level: " + level + (max > 0 ? " / " + max : "") : "Not learned yet").Append("</color>");
            // the 0.70 stunt texts name no numbers: the server's table of every level (StuntEffects) instead of now / next
            string table = levels.Count == 0 ? StuntTable(key, level) : null;
            if (table != null) return sb.Append('\n').Append(table).ToString();
            if (level > 0 && levels.TryGetValue(level, out string now))
                sb.Append('\n').Append(UiTooltip.Left).Append("Now: <color=").Append(UiTooltip.Green).Append('>').Append(now).Append("</color>");
            if (levels.TryGetValue(level + 1, out string next))
                sb.Append('\n').Append(UiTooltip.Left).Append(level > 0 ? "Next level: " : "Level 1: ").Append("<color=").Append(UiTooltip.Green).Append('>').Append(next).Append("</color>");
            else if (level > 0 && max > 0 && level >= max)
                sb.Append('\n').Append(UiTooltip.Left).Append("Highest level reached.");
            return sb.ToString();
        }

        /// <summary>A special skill's server data (usEffect): SP cost, cooldown in seconds (0 passive), highest level, and per
        /// level the skill level it needs, its silver price and its effect.</summary>
        public sealed class StuntLevels
        {
            public string Skill;
            public int Sp, Cooldown, Max;
            public int[] Needs = new int[0], Costs = new int[0];
            public string[] Effects = new string[0];
        }

        static readonly Dictionary<string, StuntLevels> _stunts = new Dictionary<string, StuntLevels>();

        /// <summary>The server's per-level table of a special skill, null before the server sent it.</summary>
        public static StuntLevels Stunt(string key) => key != null && _stunts.TryGetValue(key, out var s) ? s : null;

        /// <summary>Reads "usEffect key skill sp cooldown max needs,.. costs,.. effect1 .. effectN" (server ClientSession.Skills).</summary>
        public static void ReadStunt(string[] w)
        {
            if (w == null || w.Length < 7) return;
            var s = new StuntLevels { Skill = w[1] };
            int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Sp);
            int.TryParse(w[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Cooldown);
            int.TryParse(w[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Max);
            s.Needs = Ints(w[5]);
            s.Costs = Ints(w[6]);
            var effects = new List<string>();
            for (int i = 7; i < w.Length; i++) effects.Add(OpenVCO.Protocol.ScriptText.Untoken(w[i]));
            s.Effects = effects.ToArray();
            _stunts[w[0]] = s;
        }

        static int[] Ints(string csv)
        {
            var parts = (csv ?? "").Split(',');
            var r = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i]);
            return r;
        }

        static string Seconds(int s) => s >= 60 && s % 60 == 0 ? (s / 60) + " min" : s + " s";

        /// <summary>
        /// The full per-level table of a special skill from the server (StuntEffects): SP and cooldown, then every level with the
        /// skill level it needs and what it does; the player's level is marked. Null when the server sent none.
        /// </summary>
        public static string StuntTable(string key, int level)
        {
            var s = Stunt(key);
            if (s == null || s.Effects.Length == 0) return null;
            string skill = s.Skill;
            var sb = new StringBuilder();
            sb.Append(UiTooltip.Left).Append("<color=").Append(UiTooltip.Bright).Append('>')
              .Append(s.Cooldown > 0 ? "Active: " + s.Sp + " SP, cooldown " + Seconds(s.Cooldown) : "Passive").Append("</color>");
            for (int i = 0; i < s.Effects.Length; i++)
            {
                int lv = i + 1;
                bool mine = lv == level;
                string need = i < s.Needs.Length && s.Needs[i] > 0 ? " <color=#8a8070>(" + (!string.IsNullOrEmpty(skill) ? UiText.Skill(skill) + " " : "skill ") + s.Needs[i] + ")</color>" : "";
                sb.Append('\n').Append(UiTooltip.Left)
                  .Append(mine ? "<color=" + UiTooltip.Green + "><b>" : lv < level ? "<color=#b2ad8a>" : "<color=#d8d0b8>")
                  .Append("Lv ").Append(lv).Append(mine ? "</b>" : "").Append(": ").Append(s.Effects[i]).Append("</color>").Append(need);
            }
            return sb.ToString();
        }

        /// <summary>The "Level n: effect" lines of a rendered tip (the profession skills' per-level table), by level.</summary>
        public static Dictionary<int, string> Levels(string tip)
        {
            var levels = new Dictionary<int, string>();
            if (string.IsNullOrEmpty(tip)) return levels;
            foreach (string line in tip.Split('\n'))
            {
                var m = LevelLine.Match(Markup.Replace(line, "").Trim());
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) levels[n] = m.Groups[2].Value.Trim();
            }
            return levels;
        }

        /// <summary>Hover text of a skill (SKILL_*): its name and level, then its 0.70 Suspend.ini description.</summary>
        public static string Skill(string key, int level = -1)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string head = UiTooltip.Center + "<color=" + UiTooltip.Yellow + ">" + UiText.Skill(key) + "</color>" + (level > 0 ? "  Level " + level : level == 0 ? "  (not learned)" : "");
            string body = Render(key, SelfProp);
            return string.IsNullOrEmpty(body) ? head : head + "\n" + body;
        }

        /// <summary>A property reader over the player (and their ship view for S/ names) for tooltip substitution.</summary>
        public static string SelfProp(string name)
        {
            var self = UiData.Self;
            if (self == null) return null;
            object v = null;
            if (self.Properties != null && self.Properties.TryGetValue(name, out var pv)) v = pv;
            if (v == null && name == "HOURS_PLAYTIME") return (UiText.Int(self.Properties, "TotalOnlineTime") / 3600).ToString(CultureInfo.InvariantCulture);
            if (v == null && name == "MINUTES_PLAYTIME") return (UiText.Int(self.Properties, "TotalOnlineTime") / 60 % 60).ToString(CultureInfo.InvariantCulture);
            if (v == null) return null;
            return v is float f ? f.ToString("0.#", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }
}

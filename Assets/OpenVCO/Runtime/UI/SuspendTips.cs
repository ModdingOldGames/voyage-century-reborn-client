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
                sb.Append(Escape(UiText.Readable(text)));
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

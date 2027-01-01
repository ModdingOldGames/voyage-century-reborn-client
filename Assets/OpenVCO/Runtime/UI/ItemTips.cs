using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// Item tooltips as the 0.70 client builds them from ini/window/suspend/data/suspend_goods.ini [Other_00001054]:
    /// line 0 "$5{QualityLevel}${Name}" (the name, coloured by numtostring.ini [QualityLevel]: 0/1 near-white 0xFFFFFBE7,
    /// 2 green, 3..5 rarer colours), then every [common] line whose properties the item has (in the file's order, zero
    /// values hidden: "1.Common / 1.ZeroHide"), then the item's own [only] lines ("&lt;NameKey&gt;.n"). All lines are
    /// left-aligned ("n.left"; 1.21 centred them). Line colours come from the "\1c&lt;ARGB&gt;#" codes (gold 0xFFDFB943 for
    /// Level / Weight / Durability / type, near-white 0xFFFFFBE7 for stats, yellow 0xFFFFFF00 for Amount / Unit Price,
    /// green 0xFF0AF804 for requirements). Value codes (Suspend.ini header): ${X} raw, $f{X} percent, $2=k{X} [format] k
    /// (0 "%+d", 1 zero-hide), $3{X} milliseconds and $4{X} minutes as hours / minutes / seconds, $5{X} numtostring.ini
    /// [X] entry for the value, $6{X} the same or the raw value. Floats print with two decimals ("Fire Angle 90.00").
    /// </summary>
    public static class ItemTips
    {
        static readonly List<string> Common = new List<string>();
        static readonly Dictionary<string, List<string>> Only = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> Format = new Dictionary<string, string>();
        static bool _loaded, _ok;
        const uint DefaultColor = 0xFFFFFBE7;
        static readonly System.Text.RegularExpressions.Regex Decimals = new System.Text.RegularExpressions.Regex(@"(\d)\. (\d\d)(?!\d)");

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find("ini/window/suspend/data/suspend_goods.ini");
                if (path == null) return;
                var bytes = File.ReadAllBytes(path);
                var sb = new StringBuilder(bytes.Length);
                foreach (byte b in bytes) sb.Append((char)b);
                string section = "";
                foreach (string raw in sb.ToString().Split('\n'))
                {
                    string line = Formats.I18n.HoverText.Clean(raw).Trim().Replace('\u0003', ' ');
                    if (line.Length == 0 || line[0] == ';' || line.StartsWith("//", StringComparison.Ordinal)) continue;
                    if (line[0] == '[')
                    {
                        int close = line.IndexOf(']');
                        section = close > 0 ? line.Substring(1, close - 1).Trim().ToLowerInvariant() : "";
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    if (section == "common")
                    {
                        // 0.70 lists "item=...", 1.21 numbers them "0=..."; both in file order
                        if (value.Length > 0) Common.Add(value);
                    }
                    else if (section == "only")
                    {
                        int dot = key.LastIndexOf('.');
                        if (dot <= 0) continue;
                        string name = key.Substring(0, dot);
                        if (!Only.TryGetValue(name, out var list)) Only[name] = list = new List<string>();
                        list.Add(value);
                    }
                    else if (section == "format") Format[key] = value;
                }
                _ok = Common.Count > 0;
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] suspend_goods.ini: " + e.Message); }
        }

        /// <summary>Tooltip of an item (null when suspend_goods.ini is missing). &lt;paramref name="showPrice"/&gt; keeps the
        /// "Unit Price" line (the server's ShowPrice, sent with shop shelves and, while selling, with the bag).</summary>
        public static string Render(IDictionary<string, object> item, bool showPrice)
        {
            Load();
            if (!_ok || item == null) return null;
            var lines = new List<string>();
            string name = Line("$5{QualityLevel}${Name}", item, false);
            if (!string.IsNullOrEmpty(name)) lines.Add(name);
            foreach (string fmt in Common)
            {
                if (!showPrice && fmt.IndexOf("{ShowPrice}", StringComparison.Ordinal) >= 0) continue;
                // a telescope's needs stand together, red when missing (ItemUsability.ShipNeeds)
                if (fmt.IndexOf("{NeedShipLevel}", StringComparison.Ordinal) >= 0 && UiText.Int(item, "NeedShipMove") > 0) continue;
                // where the original names the skills: the second one, the noble rank and the sex follow the first (ItemDemands)
                if (fmt.IndexOf("{NeedSkillEx}", StringComparison.Ordinal) >= 0)
                {
                    string more = SkillChoice.Line(item, true);
                    if (more.Length > 0) lines.Add(more.Substring(1));
                }
                string l = Line(fmt, item, true);
                if (string.IsNullOrEmpty(l)) continue;
                // "Profession Requirement" of an article for another profession (Lorantes: a pirate in a guardian's armour)
                if (fmt.IndexOf("{NeedWork}", StringComparison.Ordinal) >= 0 && ItemUsability.WrongProfession(item))
                    l = ColourRun.Replace(l, "<color=" + WrongColour + ">");
                lines.Add(l);
            }
            string key = UiText.Str(item, "Name");
            string instead = RebornTips.Description(key), note = RebornTips.Note(key);
            if (instead != null) lines.Add(instead);
            else if (key.Length > 0 && Only.TryGetValue(key, out var own))
            {
                bool told = false;
                foreach (string fmt in own)
                {
                    string l = Line(fmt, item, false, true);
                    if (!string.IsNullOrEmpty(l)) lines.Add(l);
                    // "Skill: Bombardment Evading" alone told nobody what it does (Soldier96)
                    if (told || fmt.IndexOf("Skill:", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    told = true;
                    foreach (string line in SkillLines(key)) lines.Add("<color=" + SkillColour + ">" + line + "</color>");
                }
            }
            if (note != null) lines.Add(note);
            if (lines.Count == 0) return null;
            var sb = new StringBuilder();
            foreach (string l in lines)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(UiTooltip.Left).Append(l);
            }
            return sb.ToString();
        }

        const string SkillColour = "#b2ad8a", WrongColour = "#ff4a3a";
        static readonly System.Text.RegularExpressions.Regex ColourRun = new System.Text.RegularExpressions.Regex("<color=#[0-9a-f]{6}>");
        static Dictionary<string, string> _skills;

        /// <summary>What an article's skill does and how it works, in the chosen language: made from the server's effect values
        /// (StreamingAssets/OpenVCO/article-skills.json, copied by the server repo's tools/sync-unity.sh).</summary>
        static List<string> SkillLines(string article)
        {
            if (_skills == null)
            {
                _skills = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    string path = Path.Combine(Application.streamingAssetsPath, "OpenVCO", Formats.I18n.ArticleSkill.File);
                    if (File.Exists(path)) _skills = Formats.I18n.FlatJson.Parse(File.ReadAllText(path));
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] " + Formats.I18n.ArticleSkill.File + ": " + e.Message); }
            }
            return Formats.I18n.ArticleSkill.Of(_skills, article)?.Lines(Core.Loc.Tr) ?? new List<string>();
        }

        /// <summary>One line: values substituted, then colour codes turned into rich text. Null hides the line (a Common
        /// line about a property the item lacks, or whose values are all zero). A <paramref name="description"/> is a hover
        /// text of the 0.70 file, looked up in the hover table (Loc.Hover).</summary>
        static string Line(string fmt, IDictionary<string, object> item, bool common, bool description = false)
        {
            // "#hideX," prefixes name [hideX] property pairs that the zero-hide rule already covers
            if (fmt.StartsWith("#hide", StringComparison.Ordinal))
            {
                int comma = fmt.IndexOf(',');
                if (comma < 0) return null;
                fmt = fmt.Substring(comma + 1);
            }
            var sb = new StringBuilder();
            int props = 0, nonZero = 0, i = 0;
            while (i < fmt.Length)
            {
                int d = fmt.IndexOf('$', i);
                if (d < 0) { sb.Append(fmt, i, fmt.Length - i); break; }
                int open = fmt.IndexOf('{', d);
                int close = open > 0 ? fmt.IndexOf('}', open) : -1;
                if (open < 0 || close < 0 || open - d > 4) { sb.Append(fmt, i, d - i + 1); i = d + 1; continue; }
                sb.Append(fmt, i, d - i);
                string code = fmt.Substring(d + 1, open - d - 1), prop = fmt.Substring(open + 1, close - open - 1);
                i = close + 1;
                bool has = item.TryGetValue(prop, out object v) && v != null;
                if (prop.StartsWith("/", StringComparison.Ordinal)) has = false;
                // suspend_goods.ini appends a separately coloured, optional forge bonus to the base stat.
                // An absent or zero bonus must not suppress the whole Attack / Defense / Damage line.
                if (props > 0 && prop.EndsWith("_f", StringComparison.Ordinal) && (!has || IsZero(v))) continue;
                props++;
                if (!has)
                {
                    if (common) return null;
                    continue;
                }
                bool zero = IsZero(v);
                if (!zero) nonZero++;
                string text = Value(code, prop, v, out bool hide);
                if (UiText.IsPlainRing(item, v)) text = Core.Loc.Tr("Ring");
                if (hide && common) return null;
                sb.Append(text);
            }
            if (common && (props == 0 || nonZero == 0)) return null;
            return Rich(sb.ToString(), description);
        }

        static bool IsZero(object v)
        {
            switch (v)
            {
                case string s: return s.Length == 0 || s == "0";
                case float f: return Math.Abs(f) < 1e-6f;
                case double db: return Math.Abs(db) < 1e-9;
                case bool b: return !b;
                default:
                    try { return Convert.ToDouble(v, CultureInfo.InvariantCulture) == 0; }
                    catch (Exception) { return false; }
            }
        }

        static string Plain(string prop, object v)
        {
            switch (v)
            {
                case float f: return f.ToString("0.00", CultureInfo.InvariantCulture);
                case double db: return db.ToString("0.00", CultureInfo.InvariantCulture);
                case string s:
                    if (prop == "Name") return UiText.Get(s);
                    // the kind of article, not the healing skill of the same English name
                    if (prop == "GoodsType" && s == "Medicine") return Core.Loc.Exact("Medicine (article)") ?? s;
                    if (prop.StartsWith("NeedSkill", StringComparison.Ordinal) && !prop.EndsWith("Level", StringComparison.Ordinal)) return UiText.Skill(s);
                    return UiText.Get(s);
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        static string Value(string code, string prop, object v, out bool hide)
        {
            hide = false;
            if (code.Length == 0) return Plain(prop, v);
            double n = 0;
            try { n = Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch (Exception) { }
            if (code == "f") return (n * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
            if (code.StartsWith("2", StringComparison.Ordinal))
            {
                string k = code.Length > 2 && code[1] == '=' ? code.Substring(2) : "";
                Format.TryGetValue(k, out string f);
                f = (f ?? "").Trim();
                if (f.Equals("zerohide", StringComparison.OrdinalIgnoreCase)) { hide = Math.Abs(n) < 1e-9; return Plain(prop, v); }
                if (f == "%+d") return ((long)Math.Round(n)).ToString("+0;-0;0", CultureInfo.InvariantCulture);
                if (f == "%+f") return n.ToString("+0.000000;-0.000000;0.000000", CultureInfo.InvariantCulture);
                return Plain(prop, v);
            }
            if (code == "3" || code == "4")
            {
                long s = code == "3" ? (long)(n / 1000) : (long)(n * 60);
                string fmt = UiText.Ini("formatstring.ini", "fmt", code == "3" ? "suspend_time" : "suspend_hhmm");
                long h = s / 3600, m = s / 60 % 60, sec = s % 60;
                return code == "3" ? h + " hours " + m + " minutes " + sec + " seconds" : h + " hours " + m + " minutes";
            }
            if (code == "5" || code == "6")
            {
                string key = Convert.ToString(v, CultureInfo.InvariantCulture);
                string text = UiText.IniOf("numtostring.ini")?.GetSection(prop)?.Get(key);
                // the profession by the name it has everywhere else ("Emperor's Guardian" is the Imperial Guardian); its colour stays
                if (text != null && prop == "NeedWork" && int.TryParse(key, out int work) && WorldLabels.ProfessionName(work) is { Length: > 0 } name)
                    return text.Substring(0, text.LastIndexOf('#') + 1) + name;
                if (text != null) return text.Replace('\u0003', ' ').Trim();
                return code == "6" ? Plain(prop, v) : "";
            }
            return Plain(prop, v);
        }

        /// <summary>"\1c&lt;ARGB decimal&gt;#" colour runs to rich text (default colour 0xFFFFFBE7), "\1f..#" font codes
        /// dropped, words of the space-less English build split.</summary>
        static string Rich(string s, bool description)
        {
            var sb = new StringBuilder();
            uint color = DefaultColor;
            int i = 0;
            var run = new StringBuilder();
            void Flush()
            {
                if (run.Length == 0) return;
                // the word splitter also parts "1.00": a value's decimals stay together
                string own = description ? Core.Loc.Hover(run.ToString(), _ => "") : null;
                string text = (own ?? Decimals.Replace(UiText.Readable(run.ToString()), "$1.$2")).Replace("<", "\u2039").Replace(">", "\u203a");
                run.Clear();
                if (text.Length == 0) return;
                sb.Append("<color=#").Append(((color >> 16) & 0xff).ToString("x2")).Append(((color >> 8) & 0xff).ToString("x2"))
                  .Append((color & 0xff).ToString("x2")).Append('>').Append(text).Append("</color>");
            }
            while (i < s.Length)
            {
                if (s[i] == '\\' && i + 2 < s.Length && s[i + 1] == '1' && (s[i + 2] == 'c' || s[i + 2] == 'C' || s[i + 2] == 'f' || s[i + 2] == 'F'))
                {
                    int hash = s.IndexOf('#', i + 3);
                    if (hash > 0)
                    {
                        bool isColor = s[i + 2] == 'c' || s[i + 2] == 'C';
                        if (isColor && uint.TryParse(s.Substring(i + 3, hash - i - 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint argb))
                        {
                            Flush();
                            color = argb;
                        }
                        i = hash + 1;
                        continue;
                    }
                }
                run.Append(s[i]);
                i++;
            }
            Flush();
            string r = sb.ToString();
            return r.Length == 0 ? null : r;
        }
    }
}

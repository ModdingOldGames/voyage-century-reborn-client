using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// The client's language (server repo docs/i18n.md). English is the source and the fallback: every text the UI shows is
    /// looked up in the chosen language's tables, and a text they do not know stays English. The tables live in
    /// StreamingAssets/OpenVCO/i18n/&lt;lang&gt;/ (copied from the server repo by its tools/sync-unity.sh): English-keyed
    /// files map an English text (or a template with {0} holes) to the translation; strings.json is keyed by the install's
    /// namelist / TextList / ui keys and is matched to the English the install holds. Server text (system messages,
    /// dialogue, quests, Codex) arrives translated: the login names the language, "Language xx" switches it.
    /// </summary>
    public static class Loc
    {
        static Translator _t = new Translator(Languages.English);
        // the other way round (translation -> English) for the few places that read server text (SeaBattleFx, trade asks)
        static Translator _back = new Translator(Languages.English);
        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> Reverse = new Dictionary<string, string>(StringComparer.Ordinal);
        static bool _stringsFilled;
        static int _fillFailures;

        /// <summary>Raised after the language changed and its tables are loaded.</summary>
        public static event Action Changed;

        public static string Language => _t.Language;
        public static bool IsEnglish => _t.IsEnglish;
        /// <summary>Chinese: the 0.70 bitmap faces have no glyphs for it; a CJK font is used instead (VcoFonts).</summary>
        public static bool Cjk => Languages.IsCjk(_t.Language);
        public static string Folder => Path.Combine(Application.streamingAssetsPath, "OpenVCO", "i18n");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            // the server sends text with characters past Latin-1 (Chinese, Turkish ğ ş ı) as UTF-8
            WireText.DecodeUtf8 = true;
            try { Load(ClientConfig.Current.Language); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.Loc] " + e.Message); }
        }

        /// <summary>The text in the current language (the English itself when no table knows it).</summary>
        public static string Tr(string english)
        {
            if (_t.IsEnglish || string.IsNullOrEmpty(english)) return english;
            if (Cache.TryGetValue(english, out var hit)) return hit;
            string text = _t.Exact(english)
                // long texts (chat logs, server pages that arrive translated) only by their exact entry
                ?? (english.Length > Longest ? english : _t.Translate(english));
            if (Cache.Count > 8192) Cache.Clear();
            Cache[english] = text;
            return text;
        }

        /// <summary>For search boxes: the text as the player reads it, or its English, holds what he typed.</summary>
        public static bool Holds(string english, string wanted)
            => SearchText.Contains(english, wanted) || !_t.IsEnglish && !string.IsNullOrEmpty(english) && SearchText.Contains(Tr(english), wanted);

        /// <summary>The text's own entry, null without one (nothing is put together from parts).</summary>
        public static string Exact(string english) => _t.IsEnglish ? null : _t.Exact(english);

        /// <summary>A page of our own text, line by line: it is too long to be looked up as one.</summary>
        public static string Page(string english)
            => _t.IsEnglish || string.IsNullOrEmpty(english) ? english : string.Join("\n", Array.ConvertAll(english.Split('\n'), Tr));

        /// <summary>The English of a text the server sent translated (templates included), for code that recognises a
        /// message by its English words; the text itself when no table knows it.</summary>
        public static string ToEnglish(string text)
        {
            if (_t.IsEnglish || string.IsNullOrEmpty(text)) return text;
            if (text.Length > Longest) return Reverse.TryGetValue(text, out var known) ? known : text;
            return _back.TryTranslate(text, out string english) ? english : text;
        }

        /// <summary>A trade good's description, or with ".name" its name, by goods key; null without a translation.</summary>
        public static string Goods(string key) => _t.IsEnglish ? null : _t.Key(TextFixes.GoodsTable, key);

        /// <summary>A piece of a 0.70 hover text in the chosen language, null when it has no translation.</summary>
        public static string Hover(string raw, Func<string, string> property)
        {
            string text = HoverText.Translate(_t, raw, property);
            if (MissingText.Enabled && text == null && !_t.IsEnglish)
            {
                string key = HoverText.Key(raw, new List<string>());
                if (key.Length > 3) MissingText.Add("hover", key, "");
            }
            return text;
        }

        /// <summary>A text that is in the chosen language already (sent translated by the server, or one of our own).</summary>
        public static bool IsTranslated(string text) => Reverse.ContainsKey(text) || (text.Length <= Longest && _back.TryTranslate(text, out _));

        /// <summary>Longer texts (the chat log) are looked up as a whole only: putting them together from known sentences took
        /// 19 s for 20 chat lines and froze the client.</summary>
        const int Longest = 400;

        /// <summary>The English a translated name stands for (item pictures and look-ups that key by the English name).</summary>
        public static string English(string text)
            => !_t.IsEnglish && text != null && Reverse.TryGetValue(text, out var english) ? english : text;

        /// <summary>Switches the language: saves it, loads the tables, tells the server and retranslates the open windows.</summary>
        public static void Set(string code)
        {
            code = Languages.Normalize(code);
            var cfg = ClientConfig.Current;
            if (cfg.Language != code) { cfg.Language = code; cfg.Save(); }
            if (code == _t.Language) return;
            Load(code);
            try { OpenVCO.Net.NetSession.Instance?.Client?.SetLanguage(code); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.Loc] " + e.Message); }
            Changed?.Invoke();
        }

        /// <summary>The login's language (GameClientOptions.Language).</summary>
        public static string LoginLanguage => ClientConfig.Current.Language ?? Languages.English;

        static void Load(string code)
        {
            code = Languages.Normalize(code);
            var t = new Translator(code);
            var back = new Translator(code) { FromParts = false };
            Cache.Clear();
            Reverse.Clear();
            _stringsFilled = false;
            _fillFailures = 0;
            int files = 0;
            if (code != Languages.English)
            {
                // the original game's tables first, then our own: a later table wins per entry, so a correction in data/i18n
                // beats the official text (as on the server)
                var paths = TableFiles(code);
                if (paths.Count > 0)
                {
                    foreach (string path in paths)
                    {
                        string name = Path.GetFileNameWithoutExtension(path);
                        var table = FlatJson.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
                        if (name == "strings" || name == "official-strings") t.AddKeyed("strings", table);
                        else if (name == HoverText.Table || name == TextFixes.GoodsTable) t.AddKeyed(name, table);
                        else
                        {
                            t.AddTable(table);
                            var inverted = new Dictionary<string, string>(StringComparer.Ordinal);
                            foreach (var e in table)
                                if (!string.IsNullOrEmpty(e.Value) && e.Value != e.Key && !inverted.ContainsKey(e.Value)) inverted[e.Value] = e.Key;
                            back.AddTable(inverted);
                            foreach (var e in table)
                                if (!string.IsNullOrEmpty(e.Value) && !e.Key.StartsWith("_", StringComparison.Ordinal) && !Reverse.ContainsKey(e.Value)) Reverse[e.Value] = e.Key;
                        }
                        files++;
                    }
                }
                else Debug.LogWarning("[OpenVCO.Loc] no tables for " + code + " in " + Folder + ": English text");
            }
            if (MissingText.Enabled) t.Missed = (part, template) => { if (template != null) MissingText.Add("part", part, template); };
            _t = t;
            _back = back;
            FillStrings();
            Debug.Log("[OpenVCO.Loc] language " + code + ": " + files + " tables, " + t.Count + " entries");
        }

        /// <summary>The tables of a language in the order they are loaded. A release holds no text of the original game: the
        /// official Chinese and the entries that belong to an original sentence are made by setup from the player's own 0.70
        /// files (server repo docs/i18n.md, "Published tables") and lie with the installed server's data. Without them those
        /// texts stay English.</summary>
        static List<string> TableFiles(string code)
        {
            var official = new List<string>();
            var own = new List<string>();
            string folder = Path.Combine(Folder, code);
            if (Directory.Exists(folder))
                foreach (string path in Directory.GetFiles(folder, "*.json"))
                    (Path.GetFileName(path).StartsWith("official-", StringComparison.Ordinal) ? official : own).Add(path);
            string installed = InstalledTables();
            if (installed != null)
            {
                foreach (string name in new[] { "strings", "names" })
                    if (File.Exists(Path.Combine(installed, "i18n", code, name + ".json"))) official.Add(Path.Combine(installed, "i18n", code, name + ".json"));
                foreach (string name in new[] { "client-ui", "names", "system", "strings-by-english", "company-quests", HoverText.Table })
                    if (File.Exists(Path.Combine(installed, "i18n-own", code, name + ".json"))) own.Add(Path.Combine(installed, "i18n-own", code, name + ".json"));
            }
            official.Sort(StringComparer.Ordinal);
            official.AddRange(own);
            return official;
        }

        /// <summary>Server/data/game/generated of this installation (beside the player, or beside the GameData folder setup
        /// made: the macOS player lies inside its app), null in a development checkout.</summary>
        static string InstalledTables()
        {
            foreach (string root in new[] { ClientConfig.AppFolder, Above(ClientConfig.Current.ClientPath, 2) })
            {
                if (string.IsNullOrEmpty(root)) continue;
                string folder = Path.Combine(root, "Server", "data", "game", "generated");
                if (Directory.Exists(folder)) return folder;
            }
            return null;
        }

        static string Above(string path, int steps)
        {
            for (; steps > 0 && !string.IsNullOrEmpty(path); steps--) path = Path.GetDirectoryName(path.TrimEnd('/', '\\'));
            return path;
        }

        /// <summary>Matches the keyed table to the install's English (namelist, TextList, ui); retried until the UI
        /// definitions of the install are loaded.</summary>
        public static void FillStrings()
        {
            if (_stringsFilled || _t.IsEnglish) return;
            try
            {
                if (!OpenVCO.UI.VcoUi.Available) return;
                var english = OpenVCO.UI.VcoUi.Library.Text.Entries;
                _t.FillKeyed("strings", english);
                _t.AddByEnglish("strings", english);
                foreach (var e in english)
                    if (_t.Key("strings", e.Key) is string text && !Reverse.ContainsKey(text)) Reverse[text] = e.Value.Trim();
                _stringsFilled = true;
                Cache.Clear();
            }
            catch (Exception e)
            {
                // the install's UI tables are not readable yet: tried again later (LocSweep, once a second), a few times
                if (++_fillFailures >= 5) { _stringsFilled = true; Debug.LogWarning("[OpenVCO.Loc] install text: " + e.Message); }
            }
        }
    }
}

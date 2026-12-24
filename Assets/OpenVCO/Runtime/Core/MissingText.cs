using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// For the search for untranslated text (server repo tools/i18n/missing.py): with "-i18nlog &lt;file&gt;" on the command line
    /// every text shown on screen that no translation table knows is counted, with the window it stands in, and written to
    /// that file every few seconds. Off without the argument. Player names and typed text are in it too: a developer's tool,
    /// the file stays where the argument says.
    /// </summary>
    public static class MissingText
    {
        static string _file;
        static bool _looked, _changed;
        static float _next;
        static readonly Dictionary<string, int> Seen = new Dictionary<string, int>(StringComparer.Ordinal);

        public static bool Enabled
        {
            get
            {
                if (_looked) return _file != null;
                _looked = true;
                var args = ClientArgs.All;
                int at = Array.IndexOf(args, "-i18nlog");
                if (at >= 0 && at + 1 < args.Length) _file = args[at + 1];
                return _file != null;
            }
        }

        /// <summary>kind: "shown" (a text on screen; place = its window), "part" (the untranslated part of a known template;
        /// place = the template).</summary>
        public static void Add(string kind, string english, string place)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(english) || Seen.Count > 20000) return;
            string key = kind + "\t" + english + "\t" + place;
            Seen.TryGetValue(key, out int n);
            Seen[key] = n + 1;
            _changed = true;
        }

        /// <summary>Once a frame or less often: writes the file when something was added.</summary>
        public static void Flush()
        {
            if (!_changed || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;
            _changed = false;
            var sb = new StringBuilder("{");
            foreach (var e in Seen)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append('\n').Append(Quote(e.Key)).Append(": ").Append(e.Value);
            }
            try { File.WriteAllText(_file, sb.Append("\n}\n").ToString(), new UTF8Encoding(false)); }
            catch (IOException) { _changed = true; }
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}

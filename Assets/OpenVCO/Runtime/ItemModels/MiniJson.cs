using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenVCO.ItemModels
{
    /// <summary>A read-only JSON value (glTF headers and model .json files; Unity's JsonUtility cannot read either). A
    /// missing member is an empty value, so a chain of lookups never throws.</summary>
    public readonly struct JsonValue
    {
        readonly object _v;
        JsonValue(object v) => _v = v;

        public bool Exists => _v != null;
        public bool IsArray => _v is List<object>;
        public bool IsObject => _v is Dictionary<string, object>;
        public bool IsNumber => _v is double;
        public bool IsString => _v is string;
        public JsonValue this[string name] => _v is Dictionary<string, object> d && d.TryGetValue(name, out var v) ? new JsonValue(v) : default;
        public JsonValue this[int i] => _v is List<object> l && i >= 0 && i < l.Count ? new JsonValue(l[i]) : default;
        public int Count => _v is List<object> l ? l.Count : _v is Dictionary<string, object> d ? d.Count : 0;
        public IEnumerable<string> Names => _v is Dictionary<string, object> d ? d.Keys : (IEnumerable<string>)Array.Empty<string>();
        public string Text(string fallback = null) => _v is string s ? s : fallback;
        public double Number(double fallback = 0) => _v is double d ? d : fallback;
        public float Float(float fallback = 0) => _v is double d ? (float)d : fallback;
        public int Int(int fallback = 0) => _v is double d && d >= int.MinValue && d <= int.MaxValue ? (int)d : fallback;
        public bool Bool(bool fallback = false) => _v is bool b ? b : fallback;

        public IEnumerable<JsonValue> Items()
        {
            for (int i = 0, n = IsArray ? Count : 0; i < n; i++) yield return this[i];
        }

        public static JsonValue Parse(string text)
        {
            int at = 0;
            if (text.Length > 0 && text[0] == '\uFEFF') at = 1;
            object v = Value(text, ref at, 0);
            Space(text, ref at);
            if (at != text.Length) throw Bad(text, at, "text after the end");
            return new JsonValue(v);
        }

        static FormatException Bad(string t, int at, string what)
        {
            int line = 1;
            for (int i = 0; i < at && i < t.Length; i++) if (t[i] == '\n') line++;
            return new FormatException($"JSON: {what} at line {line}");
        }

        static void Space(string t, ref int at)
        {
            while (at < t.Length && (t[at] == ' ' || t[at] == '\t' || t[at] == '\r' || t[at] == '\n')) at++;
        }

        static object Value(string t, ref int at, int depth)
        {
            if (depth > 64) throw Bad(t, at, "nested too deeply");
            Space(t, ref at);
            if (at >= t.Length) throw Bad(t, at, "unexpected end");
            char c = t[at];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                at++;
                Space(t, ref at);
                if (at < t.Length && t[at] == '}') { at++; return d; }
                while (true)
                {
                    Space(t, ref at);
                    if (at >= t.Length || t[at] != '"') throw Bad(t, at, "a member name in quotes expected");
                    string name = Str(t, ref at);
                    Space(t, ref at);
                    if (at >= t.Length || t[at] != ':') throw Bad(t, at, "':' expected");
                    at++;
                    d[name] = Value(t, ref at, depth + 1);
                    Space(t, ref at);
                    if (at < t.Length && t[at] == ',') { at++; continue; }
                    if (at < t.Length && t[at] == '}') { at++; return d; }
                    throw Bad(t, at, "',' or '}' expected");
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                at++;
                Space(t, ref at);
                if (at < t.Length && t[at] == ']') { at++; return l; }
                while (true)
                {
                    l.Add(Value(t, ref at, depth + 1));
                    Space(t, ref at);
                    if (at < t.Length && t[at] == ',') { at++; continue; }
                    if (at < t.Length && t[at] == ']') { at++; return l; }
                    throw Bad(t, at, "',' or ']' expected");
                }
            }
            if (c == '"') return Str(t, ref at);
            if (Word(t, ref at, "true")) return true;
            if (Word(t, ref at, "false")) return false;
            if (Word(t, ref at, "null")) return null;
            int start = at;
            while (at < t.Length && (char.IsDigit(t[at]) || t[at] == '-' || t[at] == '+' || t[at] == '.' || t[at] == 'e' || t[at] == 'E')) at++;
            if (at > start && double.TryParse(t.Substring(start, at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return n;
            throw Bad(t, start, "a value expected");
        }

        static bool Word(string t, ref int at, string word)
        {
            if (string.CompareOrdinal(t, at, word, 0, word.Length) != 0) return false;
            at += word.Length;
            return true;
        }

        static string Str(string t, ref int at)
        {
            var sb = new StringBuilder();
            for (at++; at < t.Length; at++)
            {
                char c = t[at];
                if (c == '"') { at++; return sb.ToString(); }
                if (c != '\\') { sb.Append(c); continue; }
                if (++at >= t.Length) break;
                switch (t[at])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (at + 4 >= t.Length || !int.TryParse(t.Substring(at + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int u)) throw Bad(t, at, "bad \\u escape");
                        sb.Append((char)u);
                        at += 4;
                        break;
                    default: sb.Append(t[at]); break;
                }
            }
            throw Bad(t, at, "unterminated string");
        }
    }
}

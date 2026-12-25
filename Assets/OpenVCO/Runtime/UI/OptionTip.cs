using System;
using System.Text;

namespace OpenVCO.UI
{
    /// <summary>
    /// The tip of a setting: one coloured caption, then plain text ("<color=#...>Free camera</color>\nLook up from ..."). The
    /// tables hold the text of each literal of the code, so a tip put together from several is found piece by piece.
    /// </summary>
    public static class OptionTip
    {
        const string Open = "<color=", Close = "</color>";

        /// <summary>The tip in the chosen language, null when it is not the tip of a setting. <paramref name="exact"/> gives a
        /// text's entry or null; a piece without one stays English.</summary>
        public static string Translate(string tip, Func<string, string> exact)
        {
            if (string.IsNullOrEmpty(tip) || !tip.StartsWith(Open, StringComparison.Ordinal) || tip.IndexOf(Open, Open.Length, StringComparison.Ordinal) >= 0) return null;
            int start = tip.IndexOf('>'), close = tip.IndexOf(Close, StringComparison.Ordinal);
            int body = close + Close.Length;
            if (start < 0 || close < start || body + 1 >= tip.Length || tip[body] != '\n') return null;

            var sb = new StringBuilder(tip.Length + 80);
            sb.Append(tip, 0, start);
            int at = start;   // caption and text together, as most of the settings write them
            if (!Piece(tip, ref at, body + 1, exact, sb))
            {
                string caption = tip.Substring(start + 1, close - start - 1);
                sb.Append('>').Append(exact(caption) ?? caption).Append(Close).Append('\n');
                at = body + 1;
            }
            while (at < tip.Length)
            {
                if (Piece(tip, ref at, at + 1, exact, sb)) continue;
                int line = tip.IndexOf('\n', at);
                int next = line < 0 ? tip.Length : line + 1;
                sb.Append(tip, at, next - at);
                at = next;
            }
            return sb.ToString();
        }

        /// <summary>Appends the longest run of whole lines from <paramref name="at"/> that has an entry.</summary>
        static bool Piece(string tip, ref int at, int least, Func<string, string> exact, StringBuilder sb)
        {
            for (int end = tip.Length; end >= least; end = tip.LastIndexOf('\n', end - 2) + 1)
            {
                if (exact(tip.Substring(at, end - at)) is { } text)
                {
                    sb.Append(text);
                    at = end;
                    return true;
                }
                if (end < 2) break;
            }
            return false;
        }
    }
}

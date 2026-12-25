using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Running text with names in it that can be clicked, laid out word by word (the Voyage Log and the conversation window).
    /// A name stays together when it fits on the line; each piece of a longer one can be clicked on its own.
    /// </summary>
    public static class LinkedText
    {
        public sealed class Link { public string Id, Tip; public Action Go; public Color Colour; }

        const string Opening = "([{„“«¿¡";

        /// <summary>Makes the label of a run of words: parent, x, y, width, height, words, colour.</summary>
        public delegate Text Maker(RectTransform parent, float x, float y, float w, float h, string words, Color colour);

        /// <summary>Lays the text out from y and returns the y below its last line.</summary>
        public static float Lay(RectTransform p, float x, float y, float width, float pitch, string text, Dictionary<string, Link> links,
            Color plain, float space, Maker make, Action<Text, Link, float> dress)
        {
            if (string.IsNullOrWhiteSpace(text)) return y;
            string names = string.Join("|", links.Keys.OrderByDescending(n => n.Length).Select(Regex.Escape));
            // Chinese has no blanks between words: a line may break after any character, and a name stands right next to one
            string pattern = Loc.Cjk ? (names.Length == 0 ? "" : "(?:" + names + ")|") + @"[A-Za-z0-9'-]+|\S"
                : names.Length == 0 ? @"\S+" : @"(?<!\w)(?:" + names + @")(?!\w)|[\w'-]+|[^\s\w]";
            var probe = make(p, 0, 0, width, 20, "", plain);
            float Measure(string s) { probe.text = s; return Mathf.Ceil(probe.preferredWidth); }
            float cursor = 0;
            string run = "";
            void Flush()
            {
                if (run.Length == 0) return;
                float length = Measure(run);
                make(p, x + cursor, y, length, pitch, run, plain);
                cursor += length;
                run = "";
            }
            int last = 0;
            foreach (Match m in Regex.Matches(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string word = m.Value;
                bool linked = links.TryGetValue(word, out var link);
                string gap = (m.Index > last && (run.Length > 0 || cursor > 0)) ? " " : "";
                last = m.Index + word.Length;
                if (cursor + Measure(run + gap + word) > width && (cursor > 0 || run.Length > 0))
                {
                    // no line begins with a full stop or ends with an opening bracket
                    bool tied = gap.Length == 0 && !Loc.Cjk, carry = tied && run.Length > 0 && Opening.IndexOf(run[run.Length - 1]) >= 0;
                    if (!(tied && word.Length == 1 && char.IsPunctuation(word[0]) && Opening.IndexOf(word[0]) < 0))
                    {
                        string open = carry ? run.Substring(run.Length - 1) : "";
                        if (carry) run = run.Substring(0, run.Length - 1).TrimEnd();
                        Flush(); cursor = 0; y += pitch; gap = "";
                        run = open;
                    }
                }
                if (!linked)
                {
                    if (word.Length > 16 && Measure(word) > width)
                    {
                        foreach (var ch in word)
                        {
                            if (Measure(run + ch) > width) { Flush(); cursor = 0; y += pitch; }
                            run += ch;
                        }
                    }
                    else run += gap + word;
                    continue;
                }
                Flush();
                if (gap.Length > 0) cursor += space;
                while (word.Length > 0)
                {
                    int take = word.Length;
                    while (take > 1 && Measure(word.Substring(0, take)) > width) take--;
                    if (take < word.Length && word.LastIndexOf(' ', take) > 0) take = word.LastIndexOf(' ', take);
                    string part = word.Substring(0, take);
                    float len = Measure(part);
                    var label = make(p, x + cursor, y, len, pitch, part, link.Colour);
                    label.name = link.Id;
                    dress(label, link, len);
                    cursor += len;
                    word = word.Substring(take).TrimStart();
                    if (word.Length > 0) { cursor = 0; y += pitch; }
                }
            }
            Flush();
            UnityEngine.Object.Destroy(probe.gameObject);
            probe.gameObject.SetActive(false);
            return y + pitch;
        }
    }
}

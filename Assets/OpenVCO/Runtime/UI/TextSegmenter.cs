using System;
using System.Collections.Generic;
using System.Text;

namespace OpenVCO.UI
{
    /// <summary>
    /// Puts back the spaces that the English 0.70 data files lost inside lower-case runs ("Inthe17Century" ->
    /// "In the 17 Century", "IfHullDurabilityislessthan0" -> "If Hull Durability is less than 0"). <see cref="UiText.Spaced"/>
    /// already splits at case and digit changes; this splits what is left by dynamic programming over a vocabulary of the
    /// install's own spaced texts (idres tables) plus common English words, cheapest segmentation wins.
    /// </summary>
    public static class TextSegmenter
    {
        static Dictionary<string, double> _cost;
        static double _unknownBase;

        // common English words (function words and the game's frequent terms); the install's spaced texts add the rest
        const string Common =
            "a an the and or but if then than that this these those there their they them he she his her him it its is are was were be been being " +
            "to of in on at by for with from into onto over under after before during within without about above below up down out off again " +
            "can could will would shall should may might must do does did done have has had having not no yes only also very more most less least " +
            "you your yours we our us i me my who whom whose which what when where why how all any each every both few many much some such own same " +
            "other another one two three four five six seven eight nine ten first second third once twice per via so as just even still too " +
            "get gets got give gives given go goes going gone make makes made take takes taken use used uses using need needs see seen find found " +
            "click left right mouse key keys press button window bar menu item items skill skills level levels ship ships sea port ports city cities " +
            "task tasks quest quests player players character characters money silver gold point points time times day days hour hours minute minutes " +
            "second seconds attack defense damage hp sp exp experience increase increases increased decrease decreases decreased reduce reduces " +
            "chance target targets enemy enemies monster monsters npc npcs guild team fleet trade trading goods cargo cannon cannons sail sails " +
            "hull sailors sailor captain crew weapon weapons equip equipped equipment wear wearing buy sell bought sold price cost costs costing " +
            "able available unable reach reached return returns returned move moves moving speed rate effect effects effective while until " +
            "new old high higher highest low lower lowest big small large long short full half whole total each every certain special normal " +
            "will can choose chosen select selected open close opened closed show shows shown help helps learn learned learning improve improved " +
            "improvement upgrade upgraded upgrading enhance enhances enhanced recover recovered recovery restore restores automatically " +
            "accomplish accomplishing complete completed completing finish finished gain gains gained obtain obtained receive received " +
            "here now well way ways part parts place places world area areas land island islands water ocean coast " +
            "sink sinks sank sunk visit visited detail details inspect inspecting others friend friends making grouping rest resting reading " +
            "story background feature features control controls visual angle option options setting settings shortcut " +
            "battle battles fight fighting war wars navy pirate pirates merchant merchants alliance tavern bank shipyard dock docker " +
            "repair repairs repaired sailing navigation navigate explore exploring exploration discover discovered treasure " +
            "mission missions reward rewards rewarded require requires required requirement demand submit carry deliver delivered " +
            "kill killed hunt hunting collect collecting gather gathering mine mining lumber planting fishing craft crafting " +
            "potion potions food provisions supply supplies weight load cargo hold storage warehouse " +
            "country countries nation nations empire king queen people person anyone someone something nothing everything " +
            "become becomes became begin began beginning start started end ended until since already always never often sometimes " +
            "try tries tried want wants wanted know knows known think say says said tell told ask asked answer call called " +
            "keep kept let lets put set sets same different difference between among against along around across through " +
            "fast faster slow slower strong stronger weak power powerful health healthy tired fatigue ill unhealthy " +
            "win wins won lose loses lost defeat defeated victory success successful fail failed failure " +
            "maritime bellwether transportation transport expansion ordinary practice business guide novice newbie ";

        static void Load()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            void Add(string w, int n)
            {
                if (w.Length == 0) return;
                counts.TryGetValue(w, out int c);
                counts[w] = c + n;
            }
            foreach (string w in Common.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) Add(w, 40);
            try
            {
                foreach (var kv in VcoUi.Library.Text.Entries)
                {
                    string s = kv.Value;
                    if (string.IsNullOrEmpty(s) || s.IndexOf(' ') < 0) continue;
                    var sb = new StringBuilder();
                    for (int i = 0; i <= s.Length; i++)
                    {
                        char c = i < s.Length ? s[i] : ' ';
                        if (c < 128 && char.IsLetter(c)) { sb.Append(char.ToLowerInvariant(c)); continue; }
                        if (sb.Length >= 3 && sb.Length <= 14) Add(sb.ToString(), 1);
                        sb.Clear();
                    }
                }
            }
            catch (Exception) { }
            // single letters other than a / i only through the unknown path; corpus words seen once (pinyin names, typos)
            // are dropped, the common list keeps its own
            foreach (char ch in "bcdefghjklmnopqrstuvwxyz") counts.Remove(ch.ToString());
            var rare = new List<string>();
            foreach (var kv in counts) if (kv.Value < 2 && kv.Key.Length < 6) rare.Add(kv.Key);
            foreach (string r in rare) counts.Remove(r);
            double total = 0;
            foreach (var v in counts.Values) total += v;
            _cost = new Dictionary<string, double>(counts.Count, StringComparer.Ordinal);
            foreach (var kv in counts) _cost[kv.Key] = Math.Log(total / kv.Value);
            _unknownBase = Math.Log(total) + 6;
        }

        /// <summary>True when the lower-case word is in the vocabulary.</summary>
        public static bool Known(string lower)
        {
            if (_cost == null) Load();
            return _cost.ContainsKey(lower);
        }

        /// <summary>Splits every letter run of the text that is not a known word into its cheapest word sequence.</summary>
        public static string Split(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            if (_cost == null) Load();
            var sb = new StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                if (!IsLetter(text[i])) { sb.Append(text[i]); i++; continue; }
                int j = i;
                while (j < text.Length && IsLetter(text[j])) j++;
                sb.Append(SplitRun(text.Substring(i, j - i)));
                i = j;
            }
            return sb.ToString();
        }

        const double WordPenalty = 2.0;

        /// <summary>Cost of a word: known words by frequency, inflections of known stems (-s, -es, -ies, -ed, -ing, -er,
        /// -ly) a little more, anything else as an unknown chunk.</summary>
        static double Cost(string w)
        {
            if (_cost.TryGetValue(w, out double known)) return known;
            double best = double.MaxValue;
            void Try(int cut, string add, double extra)
            {
                if (w.Length - cut < 3) return;
                string stem = w.Substring(0, w.Length - cut) + add;
                if (_cost.TryGetValue(stem, out double c) && c + extra < best) best = c + extra;
            }
            if (w.EndsWith("ies", StringComparison.Ordinal)) Try(3, "y", 1.0);
            if (w.EndsWith("es", StringComparison.Ordinal)) Try(2, "", 1.0);
            if (w.EndsWith("s", StringComparison.Ordinal)) Try(1, "", 0.8);
            if (w.EndsWith("ied", StringComparison.Ordinal)) Try(3, "y", 1.0);
            if (w.EndsWith("ed", StringComparison.Ordinal)) { Try(2, "", 1.0); Try(1, "", 1.0); }
            if (w.EndsWith("ing", StringComparison.Ordinal)) { Try(3, "", 1.0); Try(3, "e", 1.0); if (w.Length > 5 && w[w.Length - 4] == w[w.Length - 5]) Try(4, "", 1.0); }
            if (w.EndsWith("ed", StringComparison.Ordinal) && w.Length > 4 && w[w.Length - 3] == w[w.Length - 4]) Try(3, "", 1.0);
            if (w.EndsWith("er", StringComparison.Ordinal)) { Try(2, "", 1.2); Try(1, "", 1.2); }
            if (w.EndsWith("ly", StringComparison.Ordinal)) Try(2, "", 1.2);
            return best < double.MaxValue ? best : _unknownBase + 3.0 * w.Length;
        }

        static bool IsLetter(char c) => c < 128 && char.IsLetter(c) || c == '\'';

        static string SplitRun(string run)
        {
            if (run.Length < 5) return run;
            string lower = run.ToLowerInvariant();
            if (_cost.ContainsKey(lower)) return run;
            // a capitalised word followed by lower-case: split only the lower-case run behind a known head
            int n = lower.Length;
            var best = new double[n + 1];
            var back = new int[n + 1];
            for (int k = 1; k <= n; k++) best[k] = double.MaxValue;
            for (int end = 1; end <= n; end++)
            {
                for (int start = Math.Max(0, end - 16); start < end; start++)
                {
                    if (best[start] == double.MaxValue) continue;
                    string w = lower.Substring(start, end - start);
                    double c = Cost(w) + WordPenalty;
                    if (w == "'s" || w.StartsWith("'", StringComparison.Ordinal)) c = 1;
                    if (best[start] + c < best[end]) { best[end] = best[start] + c; back[end] = start; }
                }
            }
            // keep the run when the split is no cheaper than leaving it whole as one unknown word
            double whole = _unknownBase + 3.0 * n + WordPenalty;
            if (best[n] >= whole) return run;
            var cuts = new List<int>();
            for (int k = n; k > 0; k = back[k]) cuts.Add(back[k]);
            cuts.Reverse();
            // a capitalised run is usually one word the vocabulary lacks ("Transportation"): no one-letter pieces in it
            if (char.IsUpper(run[0]))
                for (int c = 0; c < cuts.Count; c++)
                {
                    int s = cuts[c], e = c + 1 < cuts.Count ? cuts[c + 1] : n;
                    if (e - s == 1) return run;
                }
            var sb = new StringBuilder(n + cuts.Count);
            for (int c = 0; c < cuts.Count; c++)
            {
                int s = cuts[c], e = c + 1 < cuts.Count ? cuts[c + 1] : n;
                if (c > 0 && run[s] != '\'') sb.Append(' ');
                sb.Append(run, s, e - s);
            }
            return sb.ToString();
        }
    }
}

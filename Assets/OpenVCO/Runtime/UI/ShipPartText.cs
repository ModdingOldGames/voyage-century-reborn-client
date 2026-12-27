using System.Collections.Generic;
using System.Globalization;

namespace OpenVCO.UI
{
    /// <summary>
    /// The mast and helm a shipwright fitted to a ship (ours, no 0.70 source says what they were for): the server names them as
    /// "mast level,percent,helm level,percent" on the ship and in the list of the captain's ships.
    /// </summary>
    public static class ShipPartText
    {
        const string MastLine = "Level {0} Mast fitted: +{1} % sail health", HelmLine = "Level {0} Helm fitted: +{1} % rate of turn";

        /// <summary>What the mast says, "" when none is fitted.</summary>
        public static string Mast(string parts) => Line(parts, 0, MastLine);

        public static string Helm(string parts) => Line(parts, 2, HelmLine);

        /// <summary>The lines of what is fitted: none, one or two.</summary>
        public static List<string> Lines(string parts)
        {
            var lines = new List<string>();
            foreach (string line in new[] { Mast(parts), Helm(parts) }) if (line.Length > 0) lines.Add(line);
            return lines;
        }

        static string Line(string parts, int at, string words)
        {
            string[] n = (parts ?? "").Split(',', ':');
            return n.Length >= at + 2 && int.TryParse(n[at], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) && level > 0
                ? string.Format(Core.Loc.Tr(words), level, n[at + 1]) : "";
        }

        /// <summary>What a mast or helm in the bag is for, or null for any other article. 0.70: IDName00003918-3936 are the masts of
        /// level 1-10, 3938-3956 the helms, the odd numbers their drawings.</summary>
        public static string Use(string article)
        {
            if (article == null || article.Length != 14 || !article.StartsWith("IDName0000", System.StringComparison.Ordinal)
                || !int.TryParse(article.Substring(10), NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 3918 || n > 3956 || n % 2 != 0) return null;
            bool mast = n < 3938;
            int level = (n - (mast ? 3918 : 3938)) / 2 + 1;
            return string.Format(Core.Loc.Tr(mast ? "A shipwright fits it to a ship of level {0} free of charge: +3 % sail health until her next rebuild."
                : "A shipwright fits it to a ship of level {0} free of charge: +3 % rate of turn until her next rebuild."), level == 10 ? "10, 11, 12" : level.ToString(CultureInfo.InvariantCulture))
                + "\n" + Core.Loc.Tr("A rebuild does not need it.");
        }
    }
}

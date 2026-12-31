using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Core;

namespace OpenVCO.UI
{
    /// <summary>
    /// Item tips in the chosen language. A tip arrives as lines of coloured runs ("&lt;color=#dfb943&gt;Level 5&lt;/color&gt;"), which the
    /// tables do not know as a whole: each run is looked up by itself. A run that starts with one of the shared captions
    /// (<see cref="Captions"/>: "Level", "Weight", "Attack Power" ...) keeps its value and changes the caption only. Texts that
    /// are translated already, names and unknown texts stay as they are.
    /// </summary>
    public static class TipText
    {
        /// <summary>Captions of the shared lines of every article's tip, as <see cref="ItemTips"/> prints them. The longest
        /// match wins; blanks and capitals do not count.</summary>
        static readonly string[] Captions =
        {
            "Gear Position:", "Experience", "Profession Requirement:", "Profession Level:", "Rank of Nobility:", "Skill Requirement:", "Requirement:",
            "Requirement", "Level", "Attack Power", "Defense", "Accuracy", "Dodge", "Blocking Rate", "Load Increase", "Critical Strike Rate",
            "Critical Strike Resist Rate", "Damage Bonus", "Damage Reduction", "Attack Speed", "HP recovery speed", "SP recovery speed", "Weapon Level", "Structure Level",
            "Maneuverability Level", "Cannon Attack Power", "Cannon Fight Radius", "Plus Firing Angle", "Fire Angle", "Loading Time", "Plus Firing Range",
            "Burning Probability", "Smoke Probability", "Hull Damaging Force", "Sailors Damaging Force", "Sail Damaging Force", "Ramming Force",
            "Ship's Hull Durability", "Sail Durability", "Ship's Hull durability increased", "Sail Durability Increases", "Loading Capacity Increases",
            "Loading Capacity", "Sail Speed Increases", "Ship Minimum Speed Increases", "Ship maximum speed Increases", "Square Sail Propulsion Increases",
            "Square Sail Propulsion", "fore-and-aft Sail Propulsion Increases", "fore-and-aft Sail Propulsion", "Oar Propulsion Increases", "Oar Propulsion",
            "Maximum Sailor Amount Increases", "Maximum Sailor Amount", "Maximum Cannon Amount Increases", "Maximum Cannon Amount", "Ship Turning Degree",
            "Sailor Damage Decreased", "Ship's Sail Damage Decreased", "Ship's Hull Damage Decreased", "Ramming Damage Decreased", "Burning Rate Decreased",
            "Smog Rate Decreased", "Grappling Distance", "Burning Time", "Burnt Injuries", "Smoke Duration", "Smog Degree", "Sail Type",
            "Detonation Time", "Explosion Radius", "Explosion Damages", "Triggered explosion Radius", "Amount", "Equipment Install Requirement Ship Level",
            "Treasure Map Level", "Available times", "Seller", "Cannon Hit Accuracy", "Ship Dodge Rate", "Bait Level", "Technique Increased", "Reaction Increased",
            "Physique Increased", "Willpower Increased", "Parry Increased", "Single Unit Weight", "Durability", "Weight", "Unit Price", "Producer", "HP", "SP"
        };

        /// <summary>Article types and wear positions a tip shows as they come from the server or numtostring.ini; listed here so
        /// that they are in the client's own table (docs/i18n.md: tools/i18n/extract.py reads the texts of the code).</summary>
        public static readonly string[] Kinds =
        {
            "Axe", "Badge", "Bag", "Chart", "Clothes", "Drawing", "Falchion", "Figurehead", "Gun", "Hat", "Hook", "Logbook", "Material", "Medicine",
            "Necklace", "Ram", "Ring", "Ship Armor", "Ship Chest", "Ship Part", "Sword", "Task", "Telescope", "Trade Goods", "Weapon", "Tool", "Thrower",
            "Assistance", "Charm", "Belief", "Equipment", "Bound", "Bound after being picked up.", "Bound after being equipped."
        };

        /// <summary>A grey line under a tip that says what a click does.</summary>
        public static string Hint(string english) => "\n<color=#8a8070>" + english + "</color>";

        /// <summary>The tip with every coloured run in the chosen language.</summary>
        public static string Localize(string tip)
        {
            if (Loc.IsEnglish || string.IsNullOrEmpty(tip) || tip.IndexOf("<color=", StringComparison.Ordinal) < 0) return tip;
            if (OptionTip.Translate(tip, Loc.Exact) is { } option) return option;
            var sb = new StringBuilder(tip.Length + 40);
            int i = 0;
            while (true)
            {
                int open = tip.IndexOf("<color=", i, StringComparison.Ordinal);
                int start = open < 0 ? -1 : tip.IndexOf('>', open) + 1;
                int end = start <= 0 ? -1 : tip.IndexOf('<', start);
                if (end < 0) { sb.Append(tip, i, tip.Length - i); return sb.ToString(); }
                sb.Append(tip, i, start - i).Append(Run(tip.Substring(start, end - start)));
                i = end;
            }
        }

        static string Run(string text)
        {
            string trimmed = text.Trim();
            if (trimmed.Length == 0) return text;
            string done = Loc.Tr(trimmed);
            if (done == trimmed) done = Captioned(trimmed) ?? trimmed;
            return done == trimmed ? text : text.Replace(trimmed, done);
        }

        static string Captioned(string text)
        {
            string best = null;
            int rest = 0;
            foreach (string caption in Captions)
            {
                if (best != null && caption.Length <= best.Length) continue;
                int at = After(text, caption);
                if (at < 0) continue;
                best = caption;
                rest = at;
            }
            if (best == null) return null;
            string value = text.Substring(rest).Trim();
            return Loc.Tr(best) + (value.Length == 0 ? "" : " " + Loc.Tr(value));
        }

        /// <summary>Position after the caption at the start of a text (blanks and capitals ignored), -1 when it does not start
        /// with it or the word goes on.</summary>
        static int After(string text, string caption)
        {
            int i = 0;
            foreach (char c in caption)
            {
                if (c == ' ') continue;
                while (i < text.Length && text[i] == ' ') i++;
                if (i >= text.Length || char.ToLowerInvariant(text[i]) != char.ToLowerInvariant(c)) return -1;
                i++;
            }
            return i < text.Length && char.IsLetter(text[i]) && caption[caption.Length - 1] != ':' ? -1 : i;
        }

        /// <summary>A copy's quality in the server's words ("Fine work, +2 attack, worn 60 %"), part by part.</summary>
        public static string Quality(string label)
        {
            if (Loc.IsEnglish || string.IsNullOrEmpty(label)) return label;
            var parts = label.Split(new[] { ", " }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                string[] w = parts[i].Split(' ');
                if (parts[i] == "Fine work") parts[i] = Loc.Tr("Fine work");
                else if (w.Length == 2 && w[1] == "attack") parts[i] = Loc.Tr($"{w[0]} attack bonus");
                else if (w.Length == 2 && w[1] == "defence") parts[i] = Loc.Tr($"{w[0]} defence bonus");
                else if (w.Length >= 2 && w[0] == "worn" && int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int worn)) parts[i] = Loc.Tr($"worn {worn} %");
                else if (Formats.I18n.GearPoints.Translate(parts[i], Loc.Tr) is { } said) parts[i] = said; // "damage taken -5 %"
            }
            return string.Join(", ", parts);
        }
    }
}

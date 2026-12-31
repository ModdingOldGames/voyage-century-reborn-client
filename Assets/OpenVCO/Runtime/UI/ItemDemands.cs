using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.UI
{
    /// <summary>
    /// What an article asks of its wearer beyond the lines of 0.70's own window (suspend_goods.ini [common]): that window has a line for
    /// NeedSkill, NeedWork, NeedWorkLevel and NeedShipLevel, and none for the second skill, the noble rank and the sex, which are the
    /// server's own. An article that asks for two things shows both, whether the player meets them or not (the Attractive Finger Ring
    /// showed Voyage 91 and hid Eloquence 91). Without Unity, so that tools/ClientChecks can go through the whole catalogue.
    /// </summary>
    public static class ItemDemands
    {
        /// <summary>Asked for as what it is: a level of its own is said with the thing it belongs to.</summary>
        public static readonly string[] Own = { "NeedAnySkill", "NeedAnySkillLevel", "NeedRank", "NeedSex", "NeedShipMove" };

        static readonly string[] Titles = { "Warrior", "Hero", "Knight", "Chevalier", "Baronet", "Baron", "Viscount", "Count", "Marquis", "Duke", "Arch-Duke", "Royal Highness" };

        public static string[] Skills(string any) => (any ?? "").Split(',').Select(k => k.Trim()).Where(k => k.Length > 0).ToArray();

        /// <summary>The lines, in the player's language. <paramref name="skill"/> names a skill key, <paramref name="tr"/> translates.</summary>
        public static List<string> Lines(string any, int anyLevel, int rank, int sex, Func<string, string> skill, Func<string, string> tr, string goods = "")
        {
            var lines = new List<string>();
            string[] keys = Skills(any);
            if (keys.Length > 2)
                lines.Add(string.Format(tr("Needs one of these skills at level {0}:"), anyLevel) + "\n" + string.Join(", ", keys.Select(skill)));
            else if (keys.Length > 0) lines.Add(string.Format(tr("Needs {0} {1}"), string.Join(" / ", keys.Select(skill)), Math.Max(1, anyLevel)));
            if (rank > 0) lines.Add(string.Format(tr("Needs noble rank {0} ({1})"), rank, tr(Titles[Math.Min(rank, Titles.Length) - 1])));
            if (sex == 0 || sex == 1) lines.Add(tr(sex == 1 ? "For women only" : "For men only"));
            // the server lays mines from merchant ships only (ClientSession.MineRefusal); the original line names the ship's level
            if (goods == "Mine") lines.Add(tr("Needs a merchant ship"));
            return lines;
        }
    }
}

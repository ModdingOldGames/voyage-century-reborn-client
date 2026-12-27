using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// A pistol in the off hand beside a one-handed sword or falchion (server cell ViewId.OffHandSlot, docs/design/dual-wielding.md
    /// of the server). What the player's screen knows of it: who may, why not, what the tips say, whether it is loaded, and
    /// which special skills the weapons in his hands allow. The server decides; these rules only explain it.
    /// </summary>
    public static class OffHand
    {
        /// <summary>Both weapon skills must have this level (server rules.json Combat.OffHandSkillLevel).</summary>
        public const int SkillLevel = 40;
        const string Sword = "SKILL_SWORD", Falchion = "SKILL_FALCHION", Axe = "SKILL_AXE", Shot = "SKILL_SHOT";

        public static Dictionary<string, object> Weapon => UiData.Item(ViewId.Equipped, ViewId.OffHandSlot);
        static Dictionary<string, object> Main => UiData.Item(ViewId.Equipped, 1);

        /// <summary>The weapon skill an article fights with, null when it is no weapon.</summary>
        static string SkillOf(IDictionary<string, object> item)
        {
            switch (item == null ? 0 : UiText.Int(item, "Kind"))
            {
                case 5: return Sword;
                case 6: return Falchion;
                case 7: return Axe;
                case 8: return Shot;
                default: return null;
            }
        }

        static bool BothHands(IDictionary<string, object> item) => UiText.Int(item, "TwoHanded") > 0;
        static bool Blade(IDictionary<string, object> item) => SkillOf(item) is Sword or Falchion && !BothHands(item);
        static bool Pistol(IDictionary<string, object> item) => SkillOf(item) == Shot && !BothHands(item);
        static bool Trained(string skill) => ItemUsability.Current.SkillLevel(skill) >= SkillLevel;
        static string Needs(string skill) => string.Format(Loc.Tr("needs {0} {1}"), Loc.Tr(UiText.Skill(skill)), SkillLevel);

        /// <summary>Why nothing can go into the off hand now, null when a pistol can.</summary>
        public static string Closed()
        {
            var main = Main;
            if (SkillOf(main) != null && BothHands(main)) return string.Format(Loc.Tr("{0} needs both hands."), UiText.ItemName(main));
            if (!Blade(main)) return Loc.Tr("Take a one-handed sword or a falchion into the main hand first.");
            if (!Trained(SkillOf(main))) return string.Format(Loc.Tr("Off hand: {0}"), Needs(SkillOf(main)));
            if (!Trained(Shot)) return string.Format(Loc.Tr("Off hand: {0}"), Needs(Shot));
            return null;
        }

        /// <summary>Whether putting on this article takes it to the off hand now (server: ClientSession.WearCell).</summary>
        public static bool Takes(IDictionary<string, object> item) => Pistol(item) && Closed() == null;

        /// <summary>The hover text of the empty cell.</summary>
        public static string CellTip()
        {
            string why = Closed();
            return "<color=" + UiTooltip.Yellow + ">" + Loc.Tr("Off hand: a pistol beside a one-handed sword or falchion") + "</color>"
                + (why == null ? "" : "\n<color=" + SlotUnlocks.BadColor + ">" + why + "</color>");
        }

        /// <summary>The lines about hands on a weapon's tip, "" for everything else.</summary>
        public static string Note(IDictionary<string, object> item)
        {
            if (SkillOf(item) == null || !item.ContainsKey("AddAT")) return "";
            string Line(string color, string text) => "\n<color=" + color + ">" + text + "</color>";
            if (BothHands(item)) return Line(SlotUnlocks.Dim, Loc.Tr("Needs both hands."));
            if (!Pistol(item)) return Blade(item) ? Line(SlotUnlocks.Dim, Loc.Tr("One hand: leaves the other free for a pistol.")) : "";
            var main = Main;
            string blade = Blade(main) ? SkillOf(main) : Trained(Sword) || !Trained(Falchion) ? Sword : Falchion;
            string missing = !Trained(Shot) ? Needs(Shot) : !Trained(blade) ? Needs(blade) : null;
            string note = Line(missing == null ? UiTooltip.Green : SlotUnlocks.BadColor, missing == null ? Loc.Tr("Off hand: yes") : string.Format(Loc.Tr("Off hand: no, {0}"), missing))
                + Line(SlotUnlocks.Dim, string.Format(Loc.Tr("Right-click: goes to the off hand beside a one-handed sword or falchion (both skills at {0}), otherwise to the main hand. To use it alone, take the blade off first."), SkillLevel))
                + Line(SlotUnlocks.Dim, Loc.Tr("In the off hand only its shot counts, with at most the attack of the blade: no HP, no accuracy."));
            var worn = Weapon;
            if (worn != null && !ReferenceEquals(worn, item) && !(UiText.Str(worn, "Name") == UiText.Str(item, "Name") && Attack(worn) == Attack(item)))
            {
                int more = Attack(item) - Attack(worn);
                note += Line(more > 0 ? UiTooltip.Green : more < 0 ? SlotUnlocks.BadColor : SlotUnlocks.Dim,
                    string.Format(Loc.Tr("Off hand now: {0}, attack {1} ({2})"), UiText.ItemName(worn), Attack(worn), more.ToString("+0;-0;0", CultureInfo.InvariantCulture)));
            }
            return note;
        }

        static int Attack(IDictionary<string, object> item) => UiText.Int(item, "AddAT") + UiText.Int(item, "AddAT_f");

        // ---- loaded or not ---------------------------------------------------------------------------------------------

        static int _blow = int.MinValue, _ready = int.MinValue;
        static float _from, _until;

        /// <summary>Follows the own character: every blow of the off hand starts the reload the server names before it.</summary>
        public static void Follow(Entity self)
        {
            if (self == null) return;
            int blow = self.Int(OpenVCO.World.OffhandArm.Blow), ready = self.Int("OffHandReady");
            if (blow == _blow && ready == _ready) return;
            _blow = blow; _ready = ready;
            _from = Time.unscaledTime;
            _until = _from + Mathf.Clamp(ready, 0, 60000) / 1000f;
        }

        /// <summary>Seconds until the pistol is loaded, 0 when it is.</summary>
        public static float Loading => Mathf.Max(0f, _until - Time.unscaledTime);

        public static string StateTip()
        {
            int left = Mathf.CeilToInt(Loading);
            return "<color=" + UiTooltip.Yellow + ">" + UiText.ItemName(Weapon) + "</color>\n<color=" + (left > 0 ? SlotUnlocks.Dim : UiTooltip.Green) + ">"
                + (left > 0 ? string.Format(Loc.Tr("The pistol in the off hand is being loaded: {0} s."), left) : Loc.Tr("The pistol in the off hand is loaded.")) + "</color>";
        }

        // ---- special skills --------------------------------------------------------------------------------------------

        /// <summary>Why the weapons in the hands do not allow a special skill, null when they do or it asks for none.</summary>
        public static string Refusal(string stunt)
        {
            var t = UiData.Table("UniqueSkill");
            int row = SkillPanel.SpecialRow(stunt);
            if (row < 0) return null;
            string skill = UiData.Cell(t.Rows[row], t, "Skill");
            if (skill != Sword && skill != Falchion && skill != Axe && skill != Shot) return null;
            var main = Main;
            // a felling axe, a pickaxe or a hoe swings as an axe (server ClientSession.FightingSkill)
            string held = SkillOf(main) ?? (main != null && UiText.Str(main, "GatherSkill").Length > 0 ? Axe : null);
            if (held == skill || SkillOf(Weapon) == skill) return null;
            return string.Format(Loc.Tr("You hold no weapon for this skill ({0})."), Loc.Tr(UiText.Skill(skill)));
        }
    }
}

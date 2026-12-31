using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The second weapon: any one-handed weapon in the off hand beside any other (server cell ViewId.OffHandSlot, docs/design/dual-wielding.md
    /// of the server). What the player's screen knows of it: who may, why not, what the tips say, whether it is loaded, and
    /// which special skills the weapons in his hands allow. The server decides; these rules only explain it.
    /// </summary>
    public static class OffHand
    {
        /// <summary>Both weapon skills must have this level (server rules.json Combat.OffHandSkillLevel).</summary>
        public const int SkillLevel = 10;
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
        static bool OneHanded(IDictionary<string, object> item) => SkillOf(item) != null && !BothHands(item);
        static bool Pistol(IDictionary<string, object> item) => SkillOf(item) == Shot && !BothHands(item);
        /// <summary>Its own blows deal more (server: ClientSession.Heavy, rules.json Combat.HeavyWeaponPercent).</summary>
        static bool Heavy(IDictionary<string, object> item) => SkillOf(item) == Axe || SkillOf(item) is Sword or Falchion && BothHands(item);
        const int HeavyPercent = 15;
        static bool Trained(string skill) => ItemUsability.Current.SkillLevel(skill) >= SkillLevel;
        static string Needs(string skill) => string.Format(Loc.Tr("needs {0} {1}"), Loc.Tr(UiText.Skill(skill)), SkillLevel);

        /// <summary>Why nothing can go into the off hand now, null when something can: beside a trained one-handed weapon at least one
        /// of the same skill.</summary>
        public static string Closed()
        {
            var main = Main;
            if (SkillOf(main) != null && BothHands(main)) return string.Format(Loc.Tr("{0} needs both hands."), Loc.Tr(UiText.ItemName(main)));
            if (!OneHanded(main)) return Loc.Tr("Take a one-handed weapon in the main hand first.");
            if (!Trained(SkillOf(main))) return string.Format(Loc.Tr("Off hand: {0}"), Needs(SkillOf(main)));
            return null;
        }

        /// <summary>Whether this article may go into the off hand now (server: ClientSession.MayHoldInOffHand).</summary>
        public static bool Takes(IDictionary<string, object> item) => OneHanded(item) && Trained(SkillOf(item)) && Closed() == null;

        /// <summary>A weapon in each hand: they can change places.</summary>
        public static bool CanSwap => OneHanded(Main) && Weapon != null;

        static bool Hand(int cell) => cell == 1 || cell == ViewId.OffHandSlot;

        /// <summary>The weapon of one hand is dragged onto the other hand's cell.</summary>
        public static bool Swaps(ItemSlot target, ItemSlot source)
            => source.HasItem && source.View == ViewId.Equipped && target.View == ViewId.Equipped && source.Index != target.Index && Hand(source.Index) && Hand(target.Index) && CanSwap;

        /// <summary>An article from the bag is dropped on a worn cell: a one-handed weapon on a hand goes into that hand, everything else where the
        /// server puts it.</summary>
        public static void Wear(GameClient client, ItemSlot target, ItemSlot source)
        {
            if (Swaps(target, source)) Swap(client);
            else if (Hand(target.Index) && OneHanded(source.Payload as IDictionary<string, object>))
                client?.Command("WearHand " + source.View + " " + source.Index + " " + target.Index + " " + UiText.Str(source.Payload as IDictionary<string, object>, "Name"));
            else client?.UseItem(source.View, source.Index);
        }

        public static void Swap(GameClient client) => client?.Command("SwapHands");

        static string Line(string color, string text) => "\n<color=" + color + ">" + text + "</color>";

        static string Counts => Loc.Tr("Attack and hit of each weapon count for its own blows; HP, dodge, defence and skills count from both.");

        /// <summary>The hover text of the empty cell.</summary>
        public static string CellTip()
        {
            string why = Closed();
            return "<color=" + UiTooltip.Yellow + ">" + Loc.Tr("Off hand: any one-handed weapon beside the one in the main hand") + "</color>"
                + Line(why == null ? SlotUnlocks.Dim : SlotUnlocks.BadColor, why ?? Counts);
        }

        /// <summary>The hover text of the swap button.</summary>
        public static string SwapTip() => "<color=" + UiTooltip.Yellow + ">" + Loc.Tr("Swap hands") + "</color>" + Line(SlotUnlocks.Dim, Loc.Tr("The weapons of both hands change places. You can also drag one onto the other."));

        /// <summary>What the kind is good for beside another weapon.</summary>
        static string Use(string skill) => skill switch
        {
            Sword => Loc.Tr("Good for heavy blows: with Critical Stab some of them strike twice as hard. Beside a falchion it brings Sword Dance."),
            Falchion => Loc.Tr("Good for speed: with Lightning Slash some blows cut twice. Beside a sword it brings Fury Slash, which quickens both hands."),
            Axe => Loc.Tr("Good for hard blows: Thunder Hack, Defensive Stance and Rage of God work from either hand, Block only in the main hand."),
            _ => Loc.Tr("Good for the opening: a heavy shot from up to 6 m before the blades cross, and Wounding Shot holds whoever runs."),
        };

        /// <summary>The lines about hands on a weapon's tip, "" for everything else.</summary>
        public static string Note(IDictionary<string, object> item)
        {
            if (SkillOf(item) == null || !item.ContainsKey("AddAT")) return "";
            string heavy = Heavy(item) ? Line(SlotUnlocks.Dim, string.Format(Loc.Tr("Heavy weapon: its own blows and special skills deal {0} % more damage."), HeavyPercent)) : "";
            if (BothHands(item)) return Line(SlotUnlocks.Dim, Loc.Tr("Needs both hands.")) + heavy;
            string own = SkillOf(item), other = OneHanded(Main) ? SkillOf(Main) : own;
            string missing = !Trained(own) ? Needs(own) : !Trained(other) ? Needs(other) : null;
            string note = Line(SlotUnlocks.Dim, Loc.Tr("One hand: goes into either hand, beside any other one-handed weapon. Right-click fills the empty hand, otherwise it changes the main hand; drag it onto a cell to choose the hand.")) + heavy
                + Line(missing == null ? UiTooltip.Green : SlotUnlocks.BadColor, missing == null ? Loc.Tr("Off hand: yes") : string.Format(Loc.Tr("Off hand: no, {0}"), missing))
                + Line(SlotUnlocks.Dim, Use(own));
            var worn = Weapon;
            if (worn != null && !ReferenceEquals(worn, item) && !(UiText.Str(worn, "Name") == UiText.Str(item, "Name") && Attack(worn) == Attack(item)))
            {
                int more = Attack(item) - Attack(worn);
                note += Line(more > 0 ? UiTooltip.Green : more < 0 ? SlotUnlocks.BadColor : SlotUnlocks.Dim,
                    string.Format(Loc.Tr("Off hand now: {0}, attack {1} ({2})"), Loc.Tr(UiText.ItemName(worn)), Attack(worn), more.ToString("+0;-0;0", CultureInfo.InvariantCulture)));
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
            if (!Pistol(Weapon))
                return "<color=" + UiTooltip.Yellow + ">" + Loc.Tr(UiText.ItemName(Weapon)) + "</color>\n<color=" + SlotUnlocks.Dim + ">" + Loc.Tr("The blade in the off hand strikes after every third blow of the main hand.") + "</color>";
            int left = Mathf.CeilToInt(Loading);
            return "<color=" + UiTooltip.Yellow + ">" + Loc.Tr(UiText.ItemName(Weapon)) + "</color>\n<color=" + (left > 0 ? SlotUnlocks.Dim : UiTooltip.Green) + ">"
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

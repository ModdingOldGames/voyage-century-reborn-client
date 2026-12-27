using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Skill book: the skill table (level, experience, points) with promoted levels (SkillAdv), the special skills
    /// (UniqueSkill rows with their skilllphoto.ini pictures: click to use, drag to the shortcut bar) and the crafting
    /// recipes (MakingItem: query materials, make).
    /// </summary>
    public sealed class SkillPanel : UiPanel, IUiInit
    {
        int _tab;
        RectTransform _list;
        Text _info;
        string _recipe;

        public void Init()
        {
            Ui.Table += t => { if (IsOpen) Refresh(); };
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb == "MIRes" && IsOpen && _info != null)
                {
                    var sb = new System.Text.StringBuilder(Loc.Tr("Materials") + ":");
                    for (int i = 0; i + 3 < cmd.Words.Length; i += 4)
                    {
                        sb.Append("\n  ").Append(UiText.Material(cmd.Words[i + 2])).Append(" x").Append(cmd.Words[i + 1]).Append(cmd.Words[i + 3] != "0" ? " <color=#ff8060>(" + Loc.Tr("missing " + cmd.Words[i + 3]) + ")</color>" : "");
                        string note = UiText.MaterialNote(cmd.Words[i + 2]);
                        if (note != "") sb.Append("\n  ").Append(note);
                    }
                    _info.text = sb.ToString();
                }
                if (cmd.Verb == "MakingItemTimer" && IsOpen && _info != null && cmd.Int(0) > 0) _info.text = "Crafting... " + (cmd.Int(0) / 1000f).ToString("0.0") + " s";
            };
        }

        protected override VcoWindow Build()
        {
            var bg = VcoUi.Sprites.Draw("Other_00000251_Other_00000269");
            var w = UiKit.Panel("skillBook", null, 349, 511, 360, 120, false, bg);
            CharacterPanel.BigWindowChrome(w, "Skills");
            string[] tabs = { "Skills", "Special", "Crafting" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int tab = i;
                var face = VcoUi.Sprites.Draw("BTN_OUT_SHIP");
                var b = UiKit.Button(w.transform, 14 + i * 64, 52, 61, 19, tabs[i], () => { _tab = tab; Refresh(); }, "tab" + i);
                if (face != null) { var img = b.GetComponent<Image>(); img.sprite = face; img.type = Image.Type.Simple; b.transition = Selectable.Transition.ColorTint; UiKit.Tint(b); }
            }
            // the way to the profession skills, whose key Soldier96 found only by trial (2026-12-26 UI-12): Ctrl+S does the same
            if (Client070Dialogs.Available)
            {
                var b = UiKit.Button(w.transform, 211, 52, 124, 19, "Profession skills", () => Ui.ToggleProfession(), "btnProfession");
                var face = VcoUi.Sprites.Draw("BTN_OUT_SHIP");
                if (face != null) { var img = b.GetComponent<Image>(); img.sprite = face; img.type = Image.Type.Simple; b.transition = Selectable.Transition.ColorTint; UiKit.Tint(b); }
                var label = b.GetComponentInChildren<Text>();
                if (label != null) FitText.Apply(label, 118);
                UiTooltip.Attach(b, () => Loc.Tr(UiTooltip.Caption("Profession skills", "Ctrl+S")) + "\n" + Loc.Tr("Spend your profession points here."));
            }
            UiKit.Image(w.transform, "line", 13, 71, 322, 3, VcoUi.Sprites.Draw("Other_00000687") ?? UiStyle.White);
            _list = UiKit.ScrollList(w.transform, 14, 78, 322, 340, out _, "list");
            _info = UiKit.Label(w.transform, 18, 424, 314, 76, "", 12, UiStyle.Caption, TextAnchor.UpperLeft, "info", true);
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            for (int i = 0; i < 3; i++)
            {
                var b = Window.transform.Find("tab" + i);
                if (b != null) b.GetComponent<Image>().color = i == _tab ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            }
            UiKit.Clear(_list);
            if (_tab == 0) Skills();
            else if (_tab == 1) Specials();
            else Crafting();
        }

        void Skills()
        {
            var t = UiData.Table("Skill");
            var adv = UiData.Table("SkillAdv");
            _info.text = "Skills rise as you use them. Skill tutors in the cities teach new skills and promote mastered ones.";
            if (t == null) return;
            foreach (var row in t.Rows)
            {
                string key = UiData.Cell(row, t, "Name");
                int level = UiData.CellInt(row, t, "Level");
                int.TryParse(UiData.Cell(row, t, "Exp"), out int exp);
                int.TryParse(UiData.Cell(row, t, "ExpMax"), out int max);
                int advLevel = 0;
                if (adv != null) foreach (var a in adv.Rows) if (UiData.Cell(a, adv, "Name") == key) advLevel = UiData.CellInt(a, adv, "Level");
                var line = UiKit.Row(_list, "<color=#ffd66e>" + Core.Loc.Tr(UiText.Skill(key)) + "</color>   " + Core.Loc.Tr("Lv") + " " + level + (advLevel > 0 ? "   <color=#b2ad8a>" + Core.Loc.Tr("rank") + " " + advLevel + "</color>" : "")
                    + "\n<color=#b2ad8a>" + exp + " / " + max + "   " + Core.Loc.Tr("points") + " " + UiData.CellInt(row, t, "Point") + "</color>", null, UiStyle.Text, 12, 30);
                // no <size=10> here: the row draws in the 0.70 ST12 bitmap face, and a non-dynamic font draws nothing
                // for a size override, so the whole second line ("exp / points") was missing
                var bar = UiKit.Bar(line.transform.parent, 196, 18, 110, 8, UiStyle.Exp, out var label, "exp");
                bar.fillAmount = max > 0 ? Mathf.Clamp01((float)exp / max) : 0;
                label.text = "";
                bar.transform.parent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                // what the skill does, from the 0.70 Suspend.ini (Soldier96 rc6 SKILL-03)
                string skill = key;
                int lv = level;
                UiTooltip.Attach(line.transform.parent, () => SuspendTips.Skill(skill, lv));
            }
        }

        void Specials()
        {
            var t = UiData.Table("UniqueSkill");
            _info.text = "Click a special skill to use it, or drag it onto the shortcut bar. Passive skills work by themselves.";
            if (t == null || t.Rows.Count == 0) { UiKit.Row(_list, "<color=#8a8070>You haven't learned any special skill yet.</color>"); return; }
            for (int r = 0; r < t.Rows.Count; r++)
            {
                var row = t.Rows[r];
                string key = UiData.Cell(row, t, "Name");
                int index = r;
                int level = UiData.CellInt(row, t, "Level");
                // passive skills (command grid 0) are marked and cannot be used or put on the shortcut bar (SKILL-02)
                bool passive = UiData.CellInt(row, t, "Value") == 0;
                // the line starts right of the 36 px icon (it was indented with spaces and the icon hid the start of the
                // name) and stays within the row: a line too long ends in ".." with the full text on hover (FitText)
                var line = UiKit.Row(_list, "<color=#ffd66e>" + UiText.Skill(key) + "</color>  Lv " + level
                    + (passive ? "  <color=#8fc8ff>(Passive)</color>" : "")
                    + "  <color=#b2ad8a>" + UiText.Skill(UiData.Cell(row, t, "Skill")) + "</color>", passive ? (System.Action)null : () => Ui.CastSkill(index), UiStyle.Text, 12, 40);
                const int textLeft = 3 + 36 + 6;
                var rowLayout = line.transform.parent.GetComponent<HorizontalLayoutGroup>();
                if (rowLayout != null) rowLayout.padding = new RectOffset(textLeft, 3, 1, 1);
                line.horizontalOverflow = HorizontalWrapMode.Overflow;
                FitText.Apply(line, _list.rect.width - textLeft - 3);
                var slot = UiKit.Slot(line.transform.parent, 3, 2, 36, true, "icon");
                slot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                slot.View = UiData.SkillKind;
                slot.Draggable = !passive;
                slot.ClickUses = true;
                string tip = SuspendTips.Special(key, level) + "\n" + UiTooltip.Left + (passive
                    ? "<color=#8fc8ff>Passive: it works by itself and cannot go on the shortcut bar.</color>"
                    : "<color=" + UiTooltip.Green + ">Click: use it. Drag it onto the shortcut bar (F1-F12).</color>");
                slot.Set(UiData.SkillIcon(key), 0, key, tip);
                slot.LeftClick = passive ? (System.Action<ItemSlot>)null : s => Ui.CastSkill(index);
                slot.RightClick = passive ? (System.Action<ItemSlot>)null : s => Ui.CastSkill(index);
            }
        }

        /// <summary>The UniqueSkill row of a special skill, -1 when not learned.</summary>
        public static int SpecialRow(string key)
        {
            var t = UiData.Table("UniqueSkill");
            if (t == null || string.IsNullOrEmpty(key)) return -1;
            for (int r = 0; r < t.Rows.Count; r++) if (UiData.Cell(t.Rows[r], t, "Name") == key) return r;
            return -1;
        }

        /// <summary>A learned special skill that works without being used: the server's command grid (UniqueSkill Value)
        /// 0, the skills the Command window leaves out. It has no place on the shortcut bar (Soldier96 rc6 SKILL-02).</summary>
        public static bool IsPassive(string key)
        {
            var t = UiData.Table("UniqueSkill");
            int r = SpecialRow(key);
            return r >= 0 && UiData.CellInt(t.Rows[r], t, "Value") == 0;
        }

        /// <summary>The player's level of a learned special skill (0 = not learned).</summary>
        public static int SpecialLevel(string key)
        {
            var t = UiData.Table("UniqueSkill");
            int r = SpecialRow(key);
            return r >= 0 ? UiData.CellInt(t.Rows[r], t, "Level") : 0;
        }

        void Crafting()
        {
            var t = UiData.Table("MakingItem");
            var skills = new HashSet<string>();
            var st = UiData.Table("Skill");
            if (st != null) foreach (var row in st.Rows) skills.Add(UiData.Cell(row, st, "Name"));
            _info.text = _recipe == null ? "Pick a recipe to see its materials." : _info.text;
            if (t == null) return;
            int shown = 0;
            foreach (var row in t.Rows)
            {
                string name = UiData.Cell(row, t, "Name"), kind = UiData.Cell(row, t, "Kind");
                if (skills.Count > 0 && !skills.Contains(kind) && shown > 40) continue;
                string recipe = name;
                UiKit.Row(_list, UiText.Get(name) + "   <color=#b2ad8a>" + UiText.Skill(kind) + "</color>   <color=#ffd66e>" + Core.Loc.Tr("[make]") + "</color>", () => Pick(recipe), UiStyle.Text, 12, 17);
                if (++shown > 160) break;
            }
        }

        void Pick(string recipe)
        {
            var c = Client;
            if (c == null) return;
            if (_recipe == recipe) { c.Command("MakingItem " + recipe); _info.text = "Crafting " + UiText.Get(recipe) + "..."; return; }
            _recipe = recipe;
            _info.text = UiText.Get(recipe) + ": asking for the materials... (click again to make it)";
            c.Command("QMI " + recipe);
        }
    }
}

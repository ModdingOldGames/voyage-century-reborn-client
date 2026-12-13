using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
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
                    var sb = new System.Text.StringBuilder("Materials:");
                    for (int i = 0; i + 3 < cmd.Words.Length; i += 4)
                        sb.Append("\n  ").Append(UiText.Material(cmd.Words[i + 2])).Append(" x").Append(cmd.Words[i + 1]).Append(cmd.Words[i + 3] != "0" ? " <color=#ff8060>(missing " + cmd.Words[i + 3] + ")</color>" : "");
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
                var line = UiKit.Row(_list, "<color=#ffd66e>" + UiText.Skill(key) + "</color>   Lv " + level + (advLevel > 0 ? "   <color=#b2ad8a>rank " + advLevel + "</color>" : "")
                    + "\n<size=10><color=#b2ad8a>" + exp + " / " + max + "   points " + UiData.CellInt(row, t, "Point") + "</color></size>", null, UiStyle.Text, 12, 30);
                var bar = UiKit.Bar(line.transform.parent, 196, 18, 110, 8, UiStyle.Exp, out var label, "exp");
                bar.fillAmount = max > 0 ? Mathf.Clamp01((float)exp / max) : 0;
                label.text = "";
                bar.transform.parent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }
        }

        void Specials()
        {
            var t = UiData.Table("UniqueSkill");
            _info.text = "Click a special skill to use it, or drag it onto the shortcut bar.";
            if (t == null || t.Rows.Count == 0) { UiKit.Row(_list, "<color=#8a8070>You haven't learned any special skill yet.</color>"); return; }
            for (int r = 0; r < t.Rows.Count; r++)
            {
                var row = t.Rows[r];
                string key = UiData.Cell(row, t, "Name");
                int index = r;
                var line = UiKit.Row(_list, "          <color=#ffd66e>" + UiText.Skill(key) + "</color>   Lv " + UiData.CellInt(row, t, "Level")
                    + "   <color=#b2ad8a>" + UiText.Skill(UiData.Cell(row, t, "Skill")) + "</color>", () => Client?.UseSkill(index), UiStyle.Text, 12, 40);
                var slot = UiKit.Slot(line.transform.parent, 3, 2, 36, true, "icon");
                slot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                slot.View = UiData.SkillKind;
                slot.Set(UiData.SkillIcon(key), 0, key, "<color=#ffd66e><b>" + UiText.Skill(key) + "</b></color>" + (ItemSlot.Sticky ? "\nClick to pick it up, then click the shortcut bar" : "\nDrag to the shortcut bar"));
                slot.LeftClick = s => Client?.UseSkill(index);
                // sticky item move: a left click picks the icon up for the shortcut bar, a right click (or the row) uses it
                slot.RightClick = s => Client?.UseSkill(index);
            }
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
                UiKit.Row(_list, UiText.Get(name) + "   <color=#b2ad8a>" + UiText.Skill(kind) + "</color>   <color=#ffd66e>[make]</color>", () => Pick(recipe), UiStyle.Text, 12, 17);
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

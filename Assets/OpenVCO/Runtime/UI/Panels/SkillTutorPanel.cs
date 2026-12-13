using System.Collections.Generic;
using OpenVCO.Client;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Skill tutor (control.ini DLG_SKILLTUOR on part6: Skill / Stunt / Title tabs): opened by ShowSkillTeacher, filled by
    /// laSkill / laAdvSkill (learn, promote), laUSkill (special skills) and laTitle (titles); each row sends Skill kind key.
    /// </summary>
    public sealed class SkillTutorPanel : UiPanel, IUiInit
    {
        readonly List<(string Key, int Price)> _learn = new List<(string, int)>();
        readonly List<(string Key, int Price)> _promote = new List<(string, int)>();
        readonly List<(string Skill, string Key, int Level, int Price)> _special = new List<(string, string, int, int)>();
        readonly List<(string Key, string Title, int Price)> _titles = new List<(string, string, int)>();
        int _tab;
        RectTransform _list, _grid;
        Text _info, _status;
        GameObject _buttons;
        string _picked;

        // the original Skill page (dlgSkillTutor.xml PAGE_SKILL; second audit section 26): four groups of round icons
        static readonly (string Title, string[] Keys)[] Groups =
        {
            ("Initial Skill", new[] { "SKILL_SEABATTLE", "SKILL_HAND", "SKILL_SPEECHCRAFT", "SKILL_NAVIGATE" }),
            ("Fighting Skill", new[] { "SKILL_FALCHION", "SKILL_SWORD", "SKILL_AXE", "SKILL_SHOT", "SKILL_LEECHCRAFT" }),
            ("Collecting Skill", new[] { "SKILL_MINING", "SKILL_LUMBER", "SKILL_HALIEUTICS", "SKILL_PLANTING" }),
            ("Producing Skill", new[] { "SKILL_FOUNDRY", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING", "SKILL_SEWING" }),
        };

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                switch (cmd.Verb)
                {
                    case "ShowSkillTeacher":
                        // the original server closes the NPC menu first (CloseMenu); the tutor takes its place
                        Ui.Panel<NpcDialogPanel>().Hide();
                        Show();
                        break;
                    case "laSkill":
                        _learn.Clear();
                        for (int i = 0; i + 1 < cmd.Words.Length; i += 2) _learn.Add((cmd.Words[i], cmd.Int(i + 1)));
                        if (IsOpen) Refresh();
                        break;
                    case "laAdvSkill":
                        _promote.Clear();
                        for (int i = 0; i + 1 < cmd.Words.Length; i += 2) _promote.Add((cmd.Words[i], cmd.Int(i + 1)));
                        if (IsOpen) Refresh();
                        break;
                    case "laUSkill":
                        _special.Clear();
                        for (int i = 0; i + 3 < cmd.Words.Length; i += 4) _special.Add((cmd.Words[i], cmd.Words[i + 1], cmd.Int(i + 2), cmd.Int(i + 3)));
                        if (IsOpen) Refresh();
                        break;
                    case "laTitle":
                        _titles.Clear();
                        for (int i = 0; i + 2 < cmd.Words.Length; i += 3) _titles.Add((cmd.Words[i], cmd.Words[i + 1], cmd.Int(i + 2)));
                        if (IsOpen) Refresh();
                        break;
                }
            };
        }

        protected override VcoWindow Build()
        {
            // control.ini [DLG_SKILLTUOR] x 0 y 185
            var w = OpenXml("DLG_SKILLTUOR", 0, 185);
            if (w == null) w = UiKit.Panel("DLG_SKILLTUOR", "Skill Tutor", 346, 421, 0, 185);
            foreach (string n in new[] { "lblSkillbegin", "lblSkillInfo", "lblTitleInfo", "lblUSkillInfo", "imageUSkill", "mlistUSkillInfo", "gridUSkill", "lblUSkillBegin", "lblSkillPoint" })
                w.SetVisible(n, false);
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                w.On("btnOption" + i, () => { _tab = tab; Refresh(); });
            }
            var title = UiKit.Label(w.transform, 0, 4, 346, 16, "Skill Tutor", 13, UiStyle.Gold, TextAnchor.UpperCenter, "title");
            title.fontStyle = FontStyle.Bold;
            _list = UiKit.ScrollList(w.transform, 10, 50, 326, 300, out _, "list");
            _info = UiKit.Label(w.transform, 14, 356, 318, 56, "", 12, UiStyle.Caption, TextAnchor.UpperLeft, "info", true);
            _grid = UiKit.Node(w.transform, "skillGrid", 0, 44, 346, 320);
            _status = UiKit.Label(w.transform, 10, 366, 326, 16, "", 11, UiStyle.Text, TextAnchor.UpperCenter, "status", true);
            var buttons = UiKit.Node(w.transform, "buttons", 0, 394, 346, 22);
            _buttons = buttons.gameObject;
            var c = (System.Func<GameClient>)(() => Client);
            UiKit.Button(buttons, 20, 0, 76, 20, "Learn", () => Act(1), "btnStudy");
            UiKit.Button(buttons, 135, 0, 76, 20, "Promote", () => Act(2), "btnPromotion");
            UiKit.Button(buttons, 250, 0, 76, 20, "Demote", () => (Ui.Screen as HudScreen)?.ShowPrompt("Demoting skills is not available."), "btnDemotion");
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            for (int i = 0; i < 3; i++)
            {
                var b = Window.Find("btnOption" + i);
                var img = b != null ? b.GetComponent<Image>() : null;
                if (img != null) img.color = i == _tab ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            }
            UiKit.Clear(_list);
            var c = Client;
            bool grid = _tab == 0;
            _grid.gameObject.SetActive(grid);
            _status.gameObject.SetActive(grid);
            _buttons.SetActive(grid);
            _list.parent.parent.gameObject.SetActive(!grid);
            _info.gameObject.SetActive(!grid);
            if (grid) { BuildGrid(); return; }
            int money = UiData.Self?.Int("Money") ?? 0;
            _info.text = "Silver: <color=#ffd66e>" + UiText.Money(money) + "</color>\nClick a line to learn, promote or buy it.";
            if (_tab == 0)
            {
                Header("Learn");
                foreach (var (key, price) in _learn) Line(UiText.Skill(key), price, () => c?.TutorSkill(1, key));
                if (_learn.Count == 0) UiKit.Row(_list, "<color=#8a8070>  This tutor has nothing new to teach you.</color>");
                Header("Promote");
                foreach (var (key, price) in _promote) Line(UiText.Skill(key), price, () => c?.TutorSkill(2, key));
                if (_promote.Count == 0) UiKit.Row(_list, "<color=#8a8070>  No skill is ready for promotion.</color>");
            }
            else if (_tab == 1)
            {
                Header("Special skills");
                foreach (var (skill, key, level, price) in _special)
                    Line(UiText.Skill(key) + " <color=#b2ad8a>(" + UiText.Skill(skill) + " " + level + ")</color>", price, () => c?.TutorSkill(3, key));
                if (_special.Count == 0) UiKit.Row(_list, "<color=#8a8070>  No special skill available.</color>");
            }
            else
            {
                Header("Titles");
                foreach (var (key, title, price) in _titles) Line(UiText.Spaced(UiText.Get(title)), price, () => c?.TutorSkill(4, key));
                if (_titles.Count == 0) UiKit.Row(_list, "<color=#8a8070>  No title can be applied for.</color>");
            }
        }

        void BuildGrid()
        {
            UiKit.Clear(_grid);
            var levels = new Dictionary<string, int>();
            var t = UiData.Table("Skill");
            if (t != null) foreach (var row in t.Rows) levels[UiData.Cell(row, t, "Name")] = UiData.CellInt(row, t, "Level");
            float y = 4;
            foreach (var (title, keys) in Groups)
            {
                UiKit.Label(_grid, 0, y, 346, 14, title, 12, UiStyle.Caption, TextAnchor.UpperCenter, "group");
                y += 16;
                float x0 = 173 - keys.Length * 62 / 2f;
                for (int i = 0; i < keys.Length; i++)
                {
                    string key = keys[i];
                    float x = x0 + i * 62 + 11;
                    var icon = UiKit.IconButton(_grid, x, y, 40, 40, VcoUi.Sprites.Draw(key + "_icon") ?? UiData.SkillIcon(key) ?? UiStyle.Frame, () => Pick(key), "icon_" + key);
                    bool known = levels.TryGetValue(key, out int level) && level > 0;
                    icon.GetComponent<Image>().color = known || Price(_learn, key) >= 0 ? Color.white : new Color(0.55f, 0.55f, 0.55f);
                    if (key == _picked) UiKit.Image(icon.transform, "picked", -2, -2, 44, 44, UiStyle.Frame, new Color(1f, 0.85f, 0.3f));
                    if (known) UiKit.Label(icon.transform, 26, 26, 16, 14, level.ToString(), 10, Color.white, TextAnchor.MiddleCenter, "level");
                    {
                        // names under the icons end in ".." within their column (the original cut "Fou..", "Alche.."); full name on hover
                        var nl = UiKit.Label(_grid, x - 10, y + 41, 60, 14, UiText.Skill(key), 10, UiStyle.Text, TextAnchor.UpperCenter, "name");
                        nl.horizontalOverflow = HorizontalWrapMode.Overflow;
                        FitText.Apply(nl, 58);
                    }
                    UiTooltip.Attach(icon.GetComponent<Image>(), () => "<color=" + UiTooltip.Yellow + ">" + UiText.Skill(key) + "</color>" + (levels.TryGetValue(key, out int l) && l > 0 ? "  Level " + l : "") + "\n" + Describe(key));
                }
                y += 58;
            }
            if (_picked == null) _status.text = "Click skill icon to select and operate!";
        }

        /// <summary>skill_info.ini [key] into = the skill's description (spaces lost in the file are put back).</summary>
        static string Describe(string key) => UiText.Spaced(UiText.IniOf("skill_info.ini")?.GetSection(key)?.Get("into")?.Trim() ?? "");

        static int Price(List<(string Key, int Price)> list, string key)
        {
            foreach (var (k, p) in list) if (k == key) return p;
            return -1;
        }

        void Pick(string key)
        {
            _picked = key;
            int learn = Price(_learn, key), promote = Price(_promote, key);
            _status.text = learn >= 0 ? "Learning [" + UiText.Skill(key) + "] costs [" + learn + "]. Do you want to learn?"
                : promote >= 0 ? "Promoting [" + UiText.Skill(key) + "] to the next phase costs [" + promote + "]."
                : "[" + UiText.Skill(key) + "] cannot be learned or promoted here now.";
            BuildGrid();
        }

        void Act(int kind)
        {
            if (_picked == null) { _status.text = "Click skill icon to select and operate!"; return; }
            string key = _picked;
            int price = Price(kind == 1 ? _learn : _promote, key);
            if (price < 0) { _status.text = kind == 1 ? "You cannot learn [" + UiText.Skill(key) + "] now." : "[" + UiText.Skill(key) + "] is not ready for promotion."; return; }
            Ui.Panel<MessageBoxPanel>().Ask((kind == 1 ? "Learning [" : "Promoting [") + UiText.Skill(key) + "] costs [" + price + "]. Do you want to " + (kind == 1 ? "learn" : "promote") + "?",
                () => Client?.TutorSkill(kind, key));
        }

        void Header(string text) => UiKit.Row(_list, "<b><color=#ffd66e>" + text + "</color></b>", null, null, 13, 20);

        void Line(string name, int price, System.Action action)
        {
            UiKit.Row(_list, "   " + name + "   <color=#ffe08a>" + (price > 0 ? UiText.Money(price) + " silver" : "free") + "</color>", () =>
                Ui.Panel<MessageBoxPanel>().Ask(name + (price > 0 ? " for " + UiText.Money(price) + " silver?" : "?"), action), UiStyle.Text, 12, 18);
        }
    }
}

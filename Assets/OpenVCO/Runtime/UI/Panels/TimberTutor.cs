using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Skill Tutor in ship's timber (with the new conversation window): the pages of the classic one (SkillTutorPanel.cs) as
    /// rows with whole names, levels and prices. Skills and titles stand in two columns; the special skills beside the skill they
    /// belong to. What the picked row costs or lacks is on the sheet, and the boards below it act as the classic buttons do.
    /// </summary>
    public sealed partial class SkillTutorPanel
    {
        const float W = 520, At = 19, Wide = W - 2 * At, RowH = 30;
        const int Rows = 9;
        bool _wood;
        int _first, _lines;
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();
        static readonly Color Cream = new Color32(246, 230, 187, 255), Dim = new Color32(176, 166, 140, 255), Gilt = new Color32(255, 220, 110, 255),
            Bad = new Color32(255, 150, 120, 255), Ink = new Color32(43, 28, 14, 255);

        internal override bool HasArrows => _wood;

        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _body = null;
            foreach (var slots in _slots) slots.Clear();
            _stuntViews.Clear();
            _rows.Clear();
            for (int i = 0; i < 3; i++) _pages[i] = null;
            _resetPage = null;
            _resetRows = null;
            _resetInfo = null;
            _scroll = null;
            _thumb = null;
            Dispose();
        }

        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            switch (key)
            {
                case "left": SetTab((_tab + 3) % 4); return true;
                case "right": SetTab((_tab + 1) % 4); return true;
                case "pageup": Turn(_first - Rows); return true;
                case "pagedown": Turn(_first + Rows); return true;
                case "down" when _keys.At == Rows - 1 && _first + Rows < _lines: Turn(_first + 1); return true;
                case "up" when _keys.At == 0 && _first > 0: Turn(_first - 1); return true;
                default: return _keys.Press(key);
            }
        }

        void Turn(int row)
        {
            row = Mathf.Clamp(row, 0, Mathf.Max(0, _lines - Rows));
            if (row == _first) return;
            _first = row;
            Refresh();
        }

        sealed class Entry
        {
            public Sprite Icon;
            public string Name, Right;
            public int Price;
            public Color Tone = Cream;
            public Color RightTone = Gilt;
            public float Indent;
            public bool Picked, Heading;
            public Action Pick;
            public Func<string> Tip;
        }

        static string At_(int level) => string.Format(Loc.Tr("level {0}"), level);
        static string Silver(int price) => string.Format(Loc.Tr("{0} silver"), UiText.Money(price));

        /// <summary>A price question: the original's line in the classic window, one in plain words here.</summary>
        string Costs(string section, string name, int price)
        {
            if (!_wood) return Fmt(section, name, price.ToString(CultureInfo.InvariantCulture));
            string words = section == "StudySkill" || section == "StudyUSkill" ? "Learn {0} for {1} silver?" : section == "StudySkillAdv" ? "Raise the limit of {0} for {1} silver?"
                : section == "StudyTitle" ? "Apply for the title {0} for {1} silver?" : "Raise {0} by one level for {1} silver?";
            return string.Format(Loc.Tr(words), Loc.Tr(name), UiText.Money(price));
        }

        static Sprite Face(string key) => VcoUi.Sprites.Draw(key + "_icon") ?? UiData.SkillIcon(key);

        void Row(Entry e, float x, float y, float wide)
        {
            if (e.Heading)
            {
                Outlined(Write(_body, x + 8, y, wide - 16, RowH - 2, e.Name, 16, Gilt, TextAnchor.MiddleLeft, true));
                return;
            }
            var row = Board(_body, "row", x, y, wide, RowH, "board");
            row.Answer.Chosen = e.Picked;
            float left = 10 + e.Indent;
            if (e.Icon != null)
            {
                UiKit.Image(row.Words, "icon", left - 3, 2, 26, 26, e.Icon, e.Tone == Dim ? new Color(0.5f, 0.5f, 0.5f) : Color.white);
                left += 29;
            }
            var right = Write(row.Words, wide - 114, 0, 100, RowH, e.Right ?? "", 15, e.RightTone, TextAnchor.MiddleRight, true, "right");
            if (e.Price > 0 && (_numbers || right.preferredWidth > 101))
            {
                _numbers = true; // one price without room for the word: every price of this page is a number only
                right.text = UiText.Money(e.Price);
            }
            Smaller(right, 100, 11);
            var name = Write(row.Words, left, 0, wide - left - 14, RowH, e.Name, ClientConfig.Current.ConversationTextSize > 0 ? 18 : 16, e.Tone, TextAnchor.MiddleLeft, false, "name");
            float room = wide - left - 14 - (string.IsNullOrEmpty(e.Right) ? 0 : Mathf.Min(100, right.preferredWidth) + 8);
            Smaller(name, room, 11);
            if (name.preferredWidth > room + 1 && e.Price > 0 && !_numbers)
            {
                _numbers = true;
                right.text = UiText.Money(e.Price);
                Smaller(name, wide - left - 14 - right.preferredWidth - 8, 11);
            }
            Outlined(right);
            Outlined(name);
            row.Lay(name, null, e.Pick);
            _keys.Add(row.Answer, e.Pick);
            Window.Know(row.Face);
            if (e.Tip != null) UiTooltip.Attach(row.Face, e.Tip);
        }

        bool _numbers;
        int _numbersTab = -1;

        void RefreshTimber()
        {
            if (_numbersTab != _tab) { _numbersTab = _tab; _numbers = false; }
            bool had = _numbers;
            LayTimber();
            if (_numbers && !had) LayTimber(); // the rows above the first long one, too
        }

        void LayTimber()
        {
            var levels = new Dictionary<string, int>();
            var points = new Dictionary<string, int>();
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                {
                    string name = UiData.Cell(row, t, "Name");
                    levels[name] = UiData.CellInt(row, t, "Level");
                    points[name] = UiData.CellInt(row, t, "Point");
                }
            int Level(string key) => levels.TryGetValue(key, out int l) ? l : 0;
            for (int i = StuntPage; i <= TitlePage; i++) if (_picked[i] != null && Level(_picked[i]) <= 0) _picked[i] = null;

            int lit = _keys.At;
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _body = UiKit.Stretch(Window.transform, "body");
            if (Window.GetComponent<Wheel>() == null) Window.gameObject.AddComponent<Wheel>().Turn = by => Turn(_first + by);

            float y = Inner + Head + 3, each = (Wide + 4) / 4 - 4;
            string[] names = { "Skill", "Stunt", "Title", "Reset" };
            for (int i = 0; i < 4; i++)
            {
                int tab = i;
                var plank = Button(_body, "tab" + i, At + i * (each + 4), y, each, 30, Loc.Tr(names[i]), () => SetTab(tab));
                plank.Answer.Chosen = i == _tab;
                Window.Know(plank.Face);
            }
            y += 36;

            float half = Wide / 2 - 2;
            string words;
            bool bad = false;
            var acts = new List<(string Words, Action Go)>();
            if (_tab == SkillPage || _tab == TitlePage)
            {
                var list = new List<Entry>();
                foreach (var slot in Slots)
                {
                    string key = slot.Key;
                    int level = Level(key);
                    if (_tab == TitlePage && level <= 0) continue;
                    var e = new Entry { Icon = Face(key), Name = Named(key), Picked = _picked[_tab] == key, Pick = () => Pick(key), Tip = () => SkillTip(key) };
                    if (_tab == TitlePage)
                    {
                        bool can = _titles.TryGetValue(key, out var next) && next.Title.Length > 0;
                        e.Right = can && level >= next.Level ? Silver(next.Fee) : At_(level);
                        if (can && level >= next.Level) e.Price = (int)next.Fee;
                        if (!can || level < next.Level) e.RightTone = Cream;
                    }
                    else if (level > 0) { e.Right = At_(level); e.RightTone = Cream; }
                    else
                    {
                        int price = Price(_learn, key);
                        e.Tone = Dim;
                        e.Right = price >= 0 ? Silver(price) : "";
                        e.Price = (int)price;
                        if (MissingRequirement(key, levels) != null) e.RightTone = Bad;
                    }
                    list.Add(e);
                }
                _lines = Rows;
                int down = Mathf.Max(1, (list.Count + 1) / 2);
                for (int i = 0; i < list.Count; i++) Row(list[i], At + i / down * (half + 4), y + i % down * RowH, half);
                string picked = _picked[_tab];
                if (_tab == SkillPage)
                {
                    words = SkillWords(levels);
                    bad = picked != null && Level(picked) <= 0 && Price(_learn, picked) >= 0 && MissingRequirement(picked, levels) != null;
                    acts.Add(("Learn", () => SkillAct(1)));
                    acts.Add(("Promote", () => SkillAct(2)));
                    acts.Add(("Demote", () => SkillAct(5)));
                }
                else
                {
                    words = TitleWords(levels);
                    acts.Add(("Apply", ApplyTitle));
                }
            }
            else if (_tab == StuntPage)
            {
                var skills = new List<string>();
                foreach (var slot in Slots) if (Level(slot.Key) > 0) skills.Add(slot.Key);
                _lines = skills.Count;
                _first = Mathf.Clamp(_first, 0, Mathf.Max(0, _lines - Rows));
                bool bar = _lines > Rows;
                for (int i = 0; i < Rows && _first + i < _lines; i++)
                {
                    string key = skills[_first + i];
                    Row(new Entry { Icon = Face(key), Name = Named(key), Right = At_(Level(key)), RightTone = Cream, Picked = key == _picked[StuntPage], Pick = () => Pick(key), Tip = () => SkillTip(key) },
                        At, y + i * RowH, half - (bar ? 16 : 0));
                }
                if (bar) Bar(At + half - 13, y);
                string of = _picked[StuntPage];
                var stunts = of == null ? new List<Stunt>() : _stunts.FindAll(s => s.Skill == of);
                if (_stunt != null && !stunts.Exists(s => s.Key == _stunt)) _stunt = null;
                float x = At + half + 4;
                for (int i = 0; i < stunts.Count && i < Rows - 1; i++)
                {
                    var s = stunts[i];
                    Row(new Entry
                    {
                        Icon = UiData.SkillIcon(s.Key), Name = Named(s.Key), Tone = s.Level > 0 ? Cream : Dim, RightTone = s.Level > 0 ? Cream : Dim,
                        Right = s.Level + " / " + s.Top, Picked = s.Key == _stunt, Pick = () => { _stunt = s.Key; Refresh(); }, Tip = () => StuntTip(s),
                    }, x, y + i * RowH, half);
                }
                if (stunts.Count > 0)
                    Outlined(Write(_body, x + 8, y + (Rows - 1) * RowH, half - 16, RowH - 2, string.Format(Loc.Tr("Points to spend: {0}"), points.TryGetValue(of, out int p) ? p : 0), 16, Gilt, TextAnchor.MiddleLeft, true, "points"));
                var now = PickedStunt;
                words = now != null ? (now.Level >= now.Top ? Named(now.Key) + ": " + Loc.Tr("this tutor has no higher level of it to teach.")
                        : string.Format(Loc.Tr("{0}, level {1}: {2} silver and one point. Needs {3} at level {4}."), Named(now.Key), now.Level + 1, UiText.Money(now.Cost), Named(now.Skill), now.Needs))
                    : of != null && stunts.Count == 0 ? Num("SkillTutor_USKILL", 2) : null;
                bad = now != null && now.Level < now.Top && Level(now.Skill) < now.Needs;
                acts.Add(("Learn", () => StuntAct(false)));
                acts.Add(("Upgrade", () => StuntAct(true)));
                acts.Add(("Efface", Efface));
            }
            else
            {
                var list = Returns();
                _lines = list.Count;
                _first = Mathf.Clamp(_first, 0, Mathf.Max(0, _lines - Rows));
                bool bar = _lines > Rows;
                for (int i = 0; i < Rows && _first + i < _lines; i++) Row(list[_first + i], At, y + i * RowH, Wide - (bar ? 16 : 0));
                if (bar) Bar(At + Wide - 13, y);
                if (!list.Exists(e => e.Picked)) _reset = (0, null);
                words = list.Count == 0 ? Loc.Tr("You have nothing to give back yet.")
                    : _reset.Kind == 0 ? Loc.Tr("This is free, and what you paid for your lessons comes back.") + CreditHeld() : Consequences(_reset.Kind, _reset.Key, true);
                // the colours of the dark classic page cannot be read on parchment
                words = words.Replace("#ff8060", "#8e1c10").Replace("#ffd070", "#6a4300");
                acts.Add(("Reset", () => { if (_reset.Kind == 0) Say(NeedPick); else AskReset(_reset.Kind, _reset.Key); }));
            }
            y += Rows * RowH + 4;

            const float sheet = 92;
            var paper = UiKit.Node(_body, "paper", At + 4, y, Wide - 8, sheet);
            var info = Write(paper, 14, 6, Wide - 36, sheet - 12, words == null ? Loc.Tr("Choose a row in the list.") : Loc.Tr(words), 16, bad ? new Color32(142, 28, 16, 255) : (Color32)Ink, TextAnchor.UpperLeft, false, "info");
            info.supportRichText = true;
            info.horizontalOverflow = HorizontalWrapMode.Wrap;
            info.verticalOverflow = VerticalWrapMode.Truncate;
            info.resizeTextForBestFit = true;
            info.resizeTextMinSize = 11;
            info.resizeTextMaxSize = 16;
            Sheet(paper, Wide - 8, sheet);
            y += sheet + 6;

            acts.Add(("Back", Back));
            float wide = (Wide + 4) / Mathf.Max(3, acts.Count) - 4, from = At + Wide - acts.Count * (wide + 4) + 4;
            for (int i = 0; i < acts.Count; i++)
            {
                var plank = Button(_body, "btn" + acts[i].Words, from + i * (wide + 4), y, wide, 34, Loc.Tr(acts[i].Words), acts[i].Go);
                _keys.Add(plank.Answer, acts[i].Go);
                Window.Know(plank.Face);
            }
            y += 34 + 4 + Inner;
            Frame(_body, W, y, Client?.World.Find(TiedTo != 0 ? TiedTo : Ui.Panel<NpcDialogPanel>().NpcId), Client != null ? Loc.Tr(UiData.SceneName(Client.World.SceneId) ?? "") : "");
            Timber(_body, W, y);
            Close(_body, W, Back, "Back");
            var w = (RectTransform)Window.transform;
            w.sizeDelta = new Vector2(W, y);
            if (Mathf.Abs(w.anchoredPosition.x - ConversationView.X) < 0.5f)
                w.anchoredPosition = new Vector2(ConversationView.X, -Mathf.Clamp(592 - y, 24f, ConversationView.Y));
            UiDragHandle.Clamp(w);
            if (lit >= 0 && lit < _keys.Count) _keys.Light(lit);
        }

        void Bar(float x, float y)
            => Follow(Track(_body, x, y, Rows * RowH - 2, v => Turn(Mathf.RoundToInt(v * Mathf.Max(0, _lines - Rows)))), _first, Rows, _lines);

        /// <summary>The lines of the Reset page, in the order of the classic one.</summary>
        List<Entry> Returns()
        {
            var list = new List<Entry>();
            void Heading(string english) => list.Add(new Entry { Heading = true, Name = Loc.Tr(english) });
            void Add(int kind, string key, Sprite icon, string name, float indent)
            {
                long silver = Silver(kind, key);
                list.Add(new Entry { Icon = icon, Name = name, Indent = indent, Right = silver > 0 ? "+" + UiText.Money(silver) : "", RightTone = new Color32(170, 226, 140, 255),
                    Picked = _reset.Kind == kind && _reset.Key == key, Pick = () => { _reset = (kind, key); Refresh(); } });
            }
            var special = _taken.FindAll(t => t.Type == "S");
            var pools = _taken.FindAll(t => t.Type == "P");
            var promoted = _taken.FindAll(t => t.Type == "D");
            if (special.Count > 0) Heading("Special skills");
            if (special.Count > 1) Add(6, All, null, Loc.Tr("All special skills"), 0);
            foreach (var slot in Slots)
            {
                var of = special.FindAll(t => t.Skill == slot.Key);
                if (of.Count == 0) continue;
                Add(6, slot.Key, Face(slot.Key), Named(slot.Key), 0);
                foreach (var t in of) Add(6, t.Key, UiData.SkillIcon(t.Key), Named(t.Key) + "  " + t.Level, 22);
            }
            if (pools.Count > 0) Heading("Profession points");
            if (pools.Count > 1) Add(7, All, null, Loc.Tr("All profession points"), 0);
            foreach (var t in pools) Add(7, t.Key, null, Loc.Tr(PoolName(t.Key)) + "  " + t.Level, 0);
            if (promoted.Count > 0) Heading("Promoted skills");
            foreach (var slot in Slots)
                foreach (var t in promoted)
                    if (t.Key == slot.Key) Add(5, t.Key, Face(t.Key), Named(t.Key) + "  " + t.Level + " > " + t.Kept, 0);
            return list;
        }
    }
}

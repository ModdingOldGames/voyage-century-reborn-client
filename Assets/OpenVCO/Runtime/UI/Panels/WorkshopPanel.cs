using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Workshop: all recipes of the six crafts in one window of ship's timber, in place of the Compose window (which stays
    /// for the classic setting). Left the list, by groups, with a mark for what can be made now; right the chosen article on
    /// parchment with its needs, where to get them, and the numbers the server works with; below it how many, and Make. The
    /// work itself is <see cref="Workshop"/>'s and goes on while this window is closed. Plan: server docs/design/crafting-window.md.
    /// </summary>
    public sealed class WorkshopPanel : UiPanel, IUiInit
    {
        const float W = 880, H = 640, Top = 110, X = 368, PW = W - X - 21, PH = 384, ListTop = Top + 57, ListEnd = H - 78, RowH = 39, HeadH = 26;
        static readonly Color Ink = TimberYard.Ink, Cream = TimberYard.Cream, Gilt = TimberYard.Gilt, Short = TimberYard.Short,
            Pale = new Color32(200, 190, 165, 255), Sepia = new Color32(122, 58, 24, 255), Dim = new Color32(104, 84, 58, 255), Far = new Color32(178, 168, 146, 255),
            Green = new Color32(38, 98, 36, 255), Link = new Color32(28, 72, 112, 255), Good = new Color32(170, 230, 140, 255), Bad = new Color32(255, 140, 112, 255);

        enum State { Ready, Lack, Low, Drawing }

        struct Line { public string Group; public int Can, All; public Workshop.Row Row; public State State; }

        readonly List<Line> _lines = new List<Line>();
        readonly Dictionary<string, string> _picked = new Dictionary<string, string>();   // the last article of each skill
        readonly HashSet<string> _open = new HashSet<string>(), _shut = new HashSet<string>();
        readonly List<Workshop.Row> _fit = new List<Workshop.Row>();   // every article that search and filters leave, also in shut groups
        readonly List<(string Key, int Pieces)> _way = new List<(string, int)>();                                  // the articles one came from, for "Back to"
        RectTransform _body, _tabs, _list, _sheet;
        InputField _search, _number;
        Image _bar;
        Text _progress;
        Scrollbar _track;
        string _owner, _skill, _chosen, _find = "", _lang;
        bool _onlyNow, _unlearned = true, _better, _typing, _focus;
        int _pieces = 1, _scroll;
        float _askAt, _listBy, _freshAt;

        internal override bool HasArrows => true;
        internal override void Restyle() { if (Window == null) return; Hide(); _body = null; Dispose(); }
        protected override VcoWindow Build() => Bare("dlgWorkshop", W, H, 72, 36);

        static bool New => NpcDialogPanel.New;

        public void Init()
        {
            Ui.Script += (cmd, m) => Workshop.Hear(cmd);
            Workshop.Changed += what =>
            {
                if (!IsOpen) return;
                if (what == "list") { Restore(); Refresh(); }
                else if (what == "recipe") { if (Workshop.Told.Soon && Workshop.Told.K == _chosen) _askAt = Time.unscaledTime + 2; Sheet(); } // the server is still looking up the places
                else { if (_chosen != null && (what == "piece" || Workshop.Now == null)) _askAt = Time.unscaledTime; Fill(); Sheet(); }
            };
            Ui.Items += v =>
            {
                if (!IsOpen) return;
                if (v.Id == ComposePanel.RecipeView) _freshAt = Time.unscaledTime;
                else if (v.Id == Protocol.ViewId.BagArticle || v.Id == Protocol.ViewId.BagItems || v.Id == Protocol.ViewId.BagEquip || v.Id == Protocol.ViewId.Equipped) { _freshAt = Time.unscaledTime + 0.1f; _askAt = Time.unscaledTime + 0.4f; }
            };
            Ui.Table += t => { if (IsOpen && (t.Name == "MakingItem" || t.Name == "Skill")) { _freshAt = Time.unscaledTime + 0.1f; _askAt = Time.unscaledTime + 0.4f; } };
        }

        // ---- opening -----------------------------------------------------------------------------------------------------

        /// <summary>The Workshop on the tab of a craft; without one, as it was left. The classic setting has the Compose window.</summary>
        public void Open(string skill = null)
        {
            if (!New)
            {
                if (skill == null) foreach (string s in Workshop.Skills) if (skill == null && Workshop.Level(s) > 0) skill = s;
                Ui.Panel<ComposePanel>().Open(skill);
                return;
            }
            Remembered();
            if (skill != null && skill != _skill) Turn(skill);
            if (IsOpen) { Window.BringToFront(); Refresh(); }
            else Show();
        }

        /// <summary>The icon: a second click closes it again.</summary>
        public void Use() { if (IsOpen) Hide(); else Open(); }

        string Key(string field) => "Workshop." + _owner + "." + field;

        void Remembered()
        {
            string me = Client != null ? Client.World.Self.Name : "";
            if (_owner == me) return;
            _owner = me;
            _picked.Clear(); _open.Clear(); _shut.Clear(); _way.Clear();
            _find = "";
            _pieces = 1;
            foreach (string s in Workshop.Skills) if (PlayerPrefs.GetString(Key(s), "") is string last && last.Length > 0) _picked[s] = last;
            _onlyNow = PlayerPrefs.GetInt(Key("now"), 0) == 1;
            _unlearned = PlayerPrefs.GetInt(Key("unlearned"), 1) == 1;
            _better = PlayerPrefs.GetInt(Key("better"), 0) == 1;
            _skill = PlayerPrefs.GetString(Key("skill"), "");
            if (Array.IndexOf(Workshop.Skills, _skill) < 0)
            {
                _skill = Workshop.Skills[0];
                foreach (string s in Workshop.Skills) if (Workshop.Level(s) > Workshop.Level(_skill)) _skill = s;
            }
            _chosen = null;
        }

        protected override void OnShow()
        {
            Remembered();
            if (Workshop.Now != null) (Ui.Screen as HudScreen)?.ClearNotices(); // the boxes of the last pieces lie over the bar
            var w = (RectTransform)Window.transform;
            float wide = ((RectTransform)w.parent).rect.width;
            w.anchoredPosition = new Vector2(Mathf.Max(0, Mathf.Round((wide - W) / 2)), -36);
            UiDragHandle.Clamp(w);
            _listBy = Time.unscaledTime + 5;
            Workshop.Ask();
            if (Workshop.Recipes.Count > 0) Restore();
        }

        protected override void OnHide() => UiTooltip.Hide();

        /// <summary>The article chosen last on this tab, else the first that can be made, else the first.</summary>
        void Restore()
        {
            if (_chosen != null && Workshop.ByKey.ContainsKey(_chosen)) { Ask(); return; }
            _chosen = null;
            if (Workshop.Now == null && (_onlyNow || !_unlearned || _find.Length > 0)) { Fill(); Keep(); return; }
            string wanted = Workshop.Now != null && Workshop.Now.Skill == _skill ? Workshop.Now.Key : _picked.TryGetValue(_skill, out string last) ? last : null;
            if (wanted == null || !Workshop.ByKey.ContainsKey(wanted))
            {
                Fill();
                var known = Workshop.Known();
                var bag = Workshop.Bag();
                Workshop.Row first = null;
                foreach (var r in Workshop.Recipes)
                {
                    if (r.S != _skill) continue;
                    var s = StateOf(r, known, bag);
                    if (s == State.Ready) { first = r; break; }
                    if (first == null || s == State.Lack && StateOf(first, known, bag) != State.Lack) first = r;
                }
                wanted = first?.K;
            }
            if (wanted != null) Choose(wanted, true);
        }

        /// <summary>A search or a filter has changed: when it hides the chosen article, the one chosen last on this tab is taken, else
        /// the first that is left; with none left the page says so. A running series keeps its page.</summary>
        void Keep()
        {
            if (Workshop.Now != null || _fit.Count > 0 && _chosen != null && _fit.Exists(r => r.K == _chosen)) return;
            _way.Clear();
            if (_fit.Count == 0) { _chosen = null; if (Window != null && _body != null) { List(); Sheet(); } return; }
            var next = _picked.TryGetValue(_skill, out string last) ? _fit.Find(r => r.K == last) : null;
            Choose((next ?? _fit[0]).K, true);
        }

        void Turn(string skill)
        {
            _skill = skill;
            PlayerPrefs.SetString(Key("skill"), skill);
            _chosen = null;
            _way.Clear();
            _scroll = 0;
            if (Workshop.Recipes.Count > 0) Restore();
        }

        void Choose(string key, bool show = false)
        {
            if (!Workshop.ByKey.TryGetValue(key, out var row)) return;
            if (_chosen != key) { SetPieces(1); if (Workshop.Now == null) Workshop.Last = null; }
            _chosen = key;
            if (row.S != _skill) { _skill = row.S; PlayerPrefs.SetString(Key("skill"), _skill); }
            _picked[_skill] = key;
            PlayerPrefs.SetString(Key(_skill), key);
            _shut.Remove(row.G);
            _open.Add(row.G);
            Ask();
            if (Window == null || _body == null) return;
            Fill();
            if (show) Reveal();
            Tabs(); List(); Sheet();
        }

        void Ask()
        {
            if (_chosen == null) return;
            _askAt = 0;
            Workshop.Ask(_chosen);
            Client?.Command("QMI " + _chosen); // the article itself, view 27: its values and its tooltip
        }

        void To(string material)
        {
            if (_chosen != null) _way.Add((_chosen, _pieces));
            if (_find.Length > 0) SetFind("");
            Choose(material, true);
        }

        void Back()
        {
            if (_way.Count == 0) return;
            var (key, pieces) = _way[_way.Count - 1];
            _way.RemoveAt(_way.Count - 1);
            Choose(key, true);
            SetPieces(pieces);
            Sheet();
        }

        // ---- the list ----------------------------------------------------------------------------------------------------

        static State StateOf(Workshop.Row r, HashSet<string> known, Dictionary<string, int> bag, bool better = false) =>
            !known.Contains(r.K) ? State.Drawing : r.L > Workshop.Level(r.S) ? State.Low : Workshop.Enough(r, bag, better, 1) > 0 ? State.Ready : State.Lack;

        bool Fits(Workshop.Row r)
        {
            var c = CultureInfo.InvariantCulture.CompareInfo;
            const CompareOptions loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            return c.IndexOf(Workshop.Name(r.K), _find, loose) >= 0 || c.IndexOf(UiText.Get(r.K), _find, loose) >= 0;
        }

        /// <summary>The rows that are to be seen: of this craft, or while something is searched for, of all six.</summary>
        void Fill()
        {
            _lines.Clear();
            _fit.Clear();
            var known = Workshop.Known();
            var bag = Workshop.Bag();
            var levels = new Dictionary<string, int>();
            foreach (string s in Workshop.Skills) levels[s] = Workshop.Level(s);
            var groups = new List<string>();
            var rows = new Dictionary<string, List<Line>>();
            bool search = _find.Length > 0;
            foreach (var r in Workshop.Recipes)
            {
                if (search ? !Fits(r) : r.S != _skill) continue;
                var state = !known.Contains(r.K) ? State.Drawing : r.L > levels[r.S] ? State.Low : Workshop.Enough(r, bag, _better, 1) > 0 ? State.Ready : State.Lack;
                if (!_unlearned && state == State.Drawing || _onlyNow && state != State.Ready) continue;
                if (!rows.TryGetValue(r.G, out var list)) { rows[r.G] = list = new List<Line>(); if (r.S == _skill) groups.Insert(Mine(groups, rows), r.G); else groups.Add(r.G); }
                list.Add(new Line { Row = r, State = state });
            }
            foreach (string g in groups)
            {
                var list = rows[g];
                list.Sort((a, b) => a.Row.L != b.Row.L ? a.Row.L.CompareTo(b.Row.L) : string.CompareOrdinal(a.Row.K, b.Row.K));
                int can = 0;
                foreach (var l in list) if (l.State == State.Ready) can++;
                _lines.Add(new Line { Group = g, Can = can, All = list.Count });
                foreach (var l in list) _fit.Add(l.Row);
                if (Unfolded(g)) _lines.AddRange(list);
            }
        }

        /// <summary>Groups of the craft that is open stand before those of the others.</summary>
        int Mine(List<string> groups, Dictionary<string, List<Line>> rows)
        {
            int n = 0;
            while (n < groups.Count && rows[groups[n]].Count > 0 && rows[groups[n]][0].Row.S == _skill) n++;
            return n;
        }

        bool Unfolded(string group) => !_shut.Contains(group) && (_open.Contains(group) || _find.Length > 0 || _onlyNow);

        static float High(Line l) => l.Row == null ? HeadH : RowH;

        /// <summary>The last row from which the list may start, so that its end is at the bottom.</summary>
        int Deepest()
        {
            float room = ListEnd - ListTop;
            int i = _lines.Count;
            while (i > 0 && (room -= High(_lines[i - 1])) >= 0) i--;
            return i;
        }

        int LastSeen(int from)
        {
            float room = ListEnd - ListTop;
            int i = from;
            while (i < _lines.Count && (room -= High(_lines[i])) >= 0) i++;
            return i - 1;
        }

        void Reveal()
        {
            int at = _lines.FindIndex(l => l.Row != null && l.Row.K == _chosen);
            if (at < 0) return;
            if (at <= _scroll) _scroll = Mathf.Max(0, at - 1);
            while (LastSeen(_scroll) < at && _scroll < at) _scroll++;
            _scroll = Mathf.Clamp(_scroll, 0, Deepest());
        }

        void Turn(int to)
        {
            to = Mathf.Clamp(to, 0, Deepest());
            if (to == _scroll) return;
            _scroll = to;
            List();
        }

        void SetFind(string words)
        {
            _find = words;
            _typing = true;
            if (_search != null) _search.text = words;
            _typing = false;
            _scroll = 0;
            _shut.Clear();
        }

        // ---- keys --------------------------------------------------------------------------------------------------------

        internal override bool KeyIn(string key)
        {
            switch (key)
            {
                case "down": Step(1); return true;
                case "up": Step(-1); return true;
                case "left": SetPieces(_pieces - 1); Sheet(); return true;
                case "right": SetPieces(_pieces + 1); Sheet(); return true;
                case "pagedown": Turn(LastSeen(_scroll)); return true;
                case "pageup": Turn(_scroll - 9); return true;
                case "enter": return Workshop.Now == null && Make(); // while something is being made, Enter is the chat's
                default: return false;
            }
        }

        void Step(int by)
        {
            int at = _lines.FindIndex(l => l.Row != null && l.Row.K == _chosen);
            for (int i = at + by; i >= 0 && i < _lines.Count; i += by)
                if (_lines[i].Row != null) { _way.Clear(); Choose(_lines[i].Row.K, true); return; }
        }

        public override void Tick()
        {
            Workshop.Tick();
            if (!IsOpen || _body == null) return;
            float now = Time.unscaledTime;
            if (_lang != Loc.Language) { _body = null; Refresh(); return; }
            if (Workshop.Recipes.Count == 0 && now > _listBy)
            {
                // a server without the Workshop: the Compose window works with every one
                string skill = _skill;
                Hide();
                Ui.Panel<ComposePanel>().Open(skill);
                return;
            }
            if (_askAt > 0 && now >= _askAt) { _askAt = 0; if (_chosen != null) Workshop.Ask(_chosen); }
            if (_freshAt > 0 && now >= _freshAt) { _freshAt = 0; Fill(); Tabs(); List(); Sheet(); }
            if (_bar != null && Workshop.Now is Workshop.Series s && s.Ms > 0)
                _bar.rectTransform.sizeDelta = new Vector2((PW - 2) * Mathf.Clamp01((s.Tried + Mathf.Clamp01((now - s.Since) * 1000f / s.Ms)) / s.Total), 28);
            if (_focus) { _focus = false; _search.ActivateInputField(); }
            var kb = VcoInput.Keys;
            if (kb == null || VcoUi.Typing || VcoInput.Ctrl(kb) || VcoInput.Alt(kb) || Ui.Panel<MessageBoxPanel>().IsOpen) return;
            if (kb.tabKey.wasPressedThisFrame)
            {
                int at = Array.IndexOf(Workshop.Skills, _skill), step = VcoInput.Shift(kb) ? 5 : 1;
                SetFind("");
                Turn(Workshop.Skills[(at + step) % 6]);
                Refresh();
            }
            else if (kb.fKey.wasPressedThisFrame) _focus = true; // a frame later, or the f lands in the box
        }

        // ---- drawing -----------------------------------------------------------------------------------------------------

        public override void Refresh()
        {
            if (Window == null) return;
            if (_body == null || _lang != Loc.Language) Ground();
            Fill();
            _scroll = Mathf.Clamp(_scroll, 0, Deepest());
            Tabs(); List(); Sheet();
        }

        /// <summary>What does not change: the timber, the name board, the boxes to type in, the legend and the keys.</summary>
        void Ground()
        {
            foreach (Transform old in Window.transform) if (old.name == "body") { old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject); }
            _lang = Loc.Language;
            _body = UiKit.Stretch(Window.transform, "body");
            Frame(_body, W, H, null, null);
            Picture(_body, "plank", 200, 22, W - 400, 42, "name");
            var title = Write(_body, 210, 23, W - 420, 24, Loc.Tr("Workshop"), 20, Color.white, TextAnchor.MiddleCenter, true, "lblTitle", heading: true);
            Smaller(title, W - 420, 13);
            title.gameObject.AddComponent<TextGradient>();
            Outlined(title);
            Words(_body, 210, 44, W - 420, 15, Loc.Tr("What do you want to make?"), 12, new Color32(236, 217, 172, 255), TextAnchor.MiddleCenter);

            _tabs = UiKit.Stretch(_body, "tabs");
            _list = UiKit.Stretch(_body, "list");
            _sheet = UiKit.Stretch(_body, "sheet");
            _search = Entry(_body, "inSearch", 21, Top - 1, 340, false, 40);
            _search.text = _find;
            if (_search.placeholder == null)
            {
                var hint = Write((RectTransform)_search.transform, 9, 0, 300, 30, Loc.Tr("Search..."), 14, Pale, TextAnchor.MiddleLeft, name: "hint");
                hint.fontStyle = FontStyle.Italic;
                _search.placeholder = hint;
                hint.enabled = _find.Length == 0;
            }
            _search.onValueChanged.AddListener(words =>
            {
                if (_typing) return;
                _find = (words ?? "").Trim();
                _scroll = 0;
                _shut.Clear();
                Fill();
                List();
                Keep();
            });
            OnEnter(_search, () =>
            {
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                foreach (var l in _lines) if (l.Row != null) { Choose(l.Row.K, true); break; }
            });
            Window.Add("inSearch", (RectTransform)_search.transform);
            _number = Entry(_body, "inNumber", X + 124, Top + PH + 23, 48, true, 3);
            _number.textComponent.alignment = TextAnchor.MiddleCenter;
            _number.text = "1";
            _number.onValueChanged.AddListener(words =>
            {
                if (_typing) return;
                _pieces = int.TryParse(words, out int n) ? Mathf.Clamp(n, 1, 999) : 1;
                Sheet();
            });
            OnEnter(_number, () => { UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null); if (Workshop.Now == null) Make(); });

            string[] legend = { "can be made", "material missing", "skill too low", "drawing not learned" };
            for (int i = 0; i < 4; i++)
            {
                float x = 26 + i % 2 * 168, y = H - 74 + i / 2 * 18;
                Mark(_body, x, y + 2, 14, (State)i);
                Words(_body, x + 20, y, 145, 18, Loc.Tr(legend[i]), 13, Pale, TextAnchor.MiddleLeft);
            }
            float at = 25;
            foreach (string words in new[] { "Arrows, Enter", "Tab: next craft", "F: search", "Esc: close" })
            {
                var t = Words(_body, at, H - 38, 100, 17, Loc.Tr(words), 12, Pale, TextAnchor.MiddleLeft);
                at += Mathf.Min(100, t.preferredWidth) + 16;
            }
            Timber(_body, W, H);
            TimberKit.Close(_body, W, Dismiss, "Close");
            var wheel = Window.gameObject.GetComponent<Wheel>() ?? Window.gameObject.AddComponent<Wheel>();
            wheel.Turn = by => Turn(_scroll + by * 2);
        }

        static Text Words(RectTransform p, float x, float y, float w, float h, string words, int size, Color colour, TextAnchor side, bool bold = false, int least = 9)
        {
            var t = Write(p, x, y, w, h, words, size, colour, side, bold);
            Smaller(t, w, least);
            if (t.preferredWidth > w + 1) Shorten(t, w);
            if (colour.grayscale > 0.45f) Outlined(t);
            return t;
        }

        /// <summary>A caption still too wide at its smallest ends in "...".</summary>
        static void Shorten(Text t, float width)
        {
            string words = t.text;
            for (int n = words.Length - 1; n > 0 && t.preferredWidth > width; n--) t.text = words.Substring(0, n).TrimEnd() + "...";
        }

        static void Empty(RectTransform part)
        {
            for (int i = part.childCount - 1; i >= 0; i--) { var c = part.GetChild(i).gameObject; c.SetActive(false); UnityEngine.Object.Destroy(c); }
        }

        static void Well(RectTransform p, float x, float y, float w, float h, Color32 fill, Color32 edge)
        {
            UiKit.Image(p, "rim", x, y, w, h, UiStyle.White, edge);
            UiKit.Image(p, "well", x + 1, y + 1, w - 2, h - 2, UiStyle.White, fill);
        }

        static void Mark(RectTransform p, float x, float y, float s, State state)
        {
            if (state == State.Ready || state == State.Low) UiKit.Image(p, "mark", x, y, s, s, SlotUnlocks.Symbol(state == State.Ready)).raycastTarget = false;
            else Picture(p, "mark", x, y, s, s, "OpenVCO/Workshop/" + (state == State.Lack ? "mark-lack" : "mark-drawing"));
        }

        static RectTransform Cell(RectTransform p, float x, float y, float s, int photo, bool dim)
        {
            Well(p, x - 2, y - 2, s + 4, s + 4, new Color32(20, 12, 6, 255), new Color32(150, 112, 50, 255));
            var icon = VcoUi.Sprites.Icon(photo);
            return UiKit.Image(p, "icon", x, y, s, s, icon != null ? icon : UiStyle.White, icon == null ? new Color(0, 0, 0, 0) : dim ? new Color(0.5f, 0.5f, 0.5f) : Color.white).rectTransform;
        }

        /// <summary>A board whose words are drawn by the caller, in his own colours.</summary>
        Plank Free(RectTransform p, string name, float x, float y, float w, float h, string size, bool chosen, Action go)
        {
            var board = Board(p, name, x, y, w, h, size);
            board.Answer.Chosen = chosen;
            board.Lay(Write(board.Words, 0, 0, 1, 1, "", 10, Color.white, TextAnchor.UpperLeft), null, go);
            Window.Know(board.Face);
            return board;
        }

        Plank Small(RectTransform p, string name, float x, float y, float w, float h, string words, Action go)
        {
            var board = Free(p, name, x, y, w, h, "half", false, go);
            Words(board.Words, 5, 0, w - 10, h, words, 14, Cream, TextAnchor.MiddleCenter);
            return board;
        }

        void Tabs()
        {
            Empty(_tabs);
            const float each = (W - 42) / 6;
            for (int i = 0; i < 6; i++)
            {
                string skill = Workshop.Skills[i];
                int level = Workshop.Level(skill);
                bool on = skill == _skill;
                var tab = Free(_tabs, "tab" + skill, 21 + i * each, 70, each - 4, 34, "half", on, () => { SetFind(""); Turn(skill); Refresh(); });
                string name = Loc.Tr(UiText.Skill(skill));
                Words(tab.Words, 8, 0, each - (level > 0 ? 44 : 20), 34, name, 15, on ? Gilt : level > 0 ? Cream : Far, level > 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, on, 10);
                if (level > 0) Words(tab.Words, each - 44, 0, 32, 34, level.ToString(CultureInfo.InvariantCulture), 14, on ? Gilt : Pale, TextAnchor.MiddleRight);
                UiTooltip.Attach(tab.Face, () => name + "\n" + (level > 0 ? string.Format(Loc.Tr("Your skill level: {0}"), level) : Loc.Tr("Not learned yet. The Skill Tutor in the big cities teaches it.")));
            }
        }

        void Tick(float x, float w, string words, bool on, string tip, Action turn)
        {
            float y = Top + 32;
            Well(_list, x, y + 3, 16, 16, new Color32(16, 10, 6, 255), new Color32(170, 128, 60, 255));
            if (on) UiKit.Image(_list, "tick", x + 1, y + 3, 14, 14, SlotUnlocks.Symbol(true)).raycastTarget = false;
            Words(_list, x + 21, y, w - 21, 22, words, 13, Cream, TextAnchor.MiddleLeft);
            Hit(_list, x, y, w, 22, tip, turn);
        }

        /// <summary>A clear face that is clicked.</summary>
        void Hit(RectTransform p, float x, float y, float w, float h, string tip, Action go)
        {
            var face = UiKit.Image(p, "hit", x, y, w, h, UiStyle.White, new Color(0, 0, 0, 0), true);
            if (go != null)
            {
                var b = face.gameObject.AddComponent<Button>();
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => go());
            }
            Window.Know(face);
            if (tip != null) UiTooltip.Attach(face, () => tip);
        }

        void List()
        {
            Empty(_list);
            _track = null;
            Tick(22, 168, Loc.Tr("Only what I can make now"), _onlyNow, null, () => { _onlyNow = !_onlyNow; PlayerPrefs.SetInt(Key("now"), _onlyNow ? 1 : 0); _scroll = 0; Fill(); List(); Keep(); });
            Tick(196, 164, Loc.Tr("Also show unlearned"), _unlearned, Loc.Tr("Articles whose drawing you have not learned, with the place where it is to be had."),
                () => { _unlearned = !_unlearned; PlayerPrefs.SetInt(Key("unlearned"), _unlearned ? 1 : 0); _scroll = 0; Fill(); List(); Keep(); });
            if (_lines.Count == 0)
            {
                // an empty list says why, in one sentence: here while a page stays open beside it, else on the empty page (Sheet)
                if (Workshop.Recipes.Count == 0) Wrapped(_list, 30, ListTop + 12, 310, Loc.Tr("The master is laying out the drawings..."), 14, 20, Cream);
                else if (_chosen != null) Wrapped(_list, 30, ListTop + 12, 310, WhyEmpty(), 14, 20, Cream);
                return;
            }
            float y = ListTop;
            for (int i = _scroll; i < _lines.Count && y + High(_lines[i]) <= ListEnd + 0.5f; i++)
            {
                var l = _lines[i];
                if (l.Row == null)
                {
                    string g = l.Group;
                    bool open = Unfolded(g);
                    Well(_list, 21, y + 1, 320, HeadH - 3, new Color32(66, 40, 18, 255), new Color32(120, 86, 40, 255));
                    Words(_list, 29, y, 16, HeadH - 2, open ? "\u2013" : "+", 15, Gilt, TextAnchor.MiddleCenter, true);
                    Words(_list, 48, y, 200, HeadH - 2, Loc.Tr(g), 14, Gilt, TextAnchor.MiddleLeft, true);
                    Words(_list, 250, y, 84, HeadH - 2, l.Can + " / " + l.All, 13, l.Can > 0 ? Good : Pale, TextAnchor.MiddleRight);
                    Hit(_list, 21, y, 320, HeadH - 2, string.Format(Loc.Tr("{0} of {1} can be made now"), l.Can, l.All), () =>
                    {
                        if (Unfolded(g)) { _open.Remove(g); _shut.Add(g); } else { _shut.Remove(g); _open.Add(g); }
                        Fill();
                        _scroll = Mathf.Clamp(_scroll, 0, Deepest());
                        List();
                    });
                    y += HeadH;
                    continue;
                }
                var r = l.Row;
                bool on = r.K == _chosen;
                var row = Free(_list, "row" + r.K, 21, y, 320, RowH - 2, "tall", on, () => { _way.Clear(); Choose(r.K); });
                Cell(row.Words, 8, 5, 27, r.P, l.State == State.Low || l.State == State.Drawing);
                var colour = on ? Gilt : l.State == State.Ready ? Cream : l.State == State.Lack ? (Color)new Color32(226, 206, 160, 255) : Far;
                string name = Workshop.Name(r.K);
                TwoLines(row.Words, 43, 0, 202, RowH - 2, name, colour, on);
                Words(row.Words, 246, 0, 48, RowH - 2, Loc.Tr("Lv") + " " + r.L, 13, r.L > Workshop.Level(r.S) ? Bad : Pale, TextAnchor.MiddleRight);
                Mark(row.Words, 298, 10, 17, l.State);
                string tip = "<color=" + UiTooltip.Yellow + ">" + name + "</color>\n" + Loc.Tr(UiText.Skill(r.S)) + " " + r.L + "\n" + Loc.Tr(new[] { "can be made", "material missing", "skill too low", "drawing not learned" }[(int)l.State]);
                UiTooltip.Attach(row.Face, () => tip);
                y += RowH;
            }
            int deepest = Deepest();
            _track = Track(_list, 346, ListTop + 1, ListEnd - ListTop - 4, v => Turn(Mathf.RoundToInt(v * Deepest())));
            TimberKit.Follow(_track, _scroll, _lines.Count - deepest, _lines.Count);
        }

        static void TwoLines(RectTransform p, float x, float y, float w, float h, string words, Color colour, bool bold)
        {
            var t = Write(p, x, y, w, h, words, 15, colour, TextAnchor.MiddleLeft, bold);
            Outlined(t);
            if (t.preferredWidth <= w) return;
            t.fontSize = 13;
            if (t.preferredWidth <= w) return;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.lineSpacing = 0.85f;
            if (t.preferredHeight > h) t.fontSize = 11;
        }

        // ---- the parchment -----------------------------------------------------------------------------------------------

        void SetPieces(int n)
        {
            _pieces = Mathf.Clamp(n, 1, 999);
            if (_number == null) return;
            _typing = true;
            _number.text = _pieces.ToString(CultureInfo.InvariantCulture);
            _typing = false;
        }

        bool Make()
        {
            if (_chosen == null || Workshop.Now != null || !Workshop.ByKey.TryGetValue(_chosen, out var r)) return false;
            if (StateOf(r, Workshop.Known(), Workshop.Bag(), _better) != State.Ready || Workshop.Enough(r, Workshop.Bag(), _better, _pieces) < _pieces) return true;
            Workshop.Start(r, _pieces, _better);
            return true;
        }

        static string Thousands(long n) => UiText.Money(n);

        string WhyEmpty() => _find.Length > 0 ? Loc.Tr("Nothing here fits your search or filter.")
            : _onlyNow ? Loc.Tr("Nothing can be made now with what is in your bag. Take off the tick above to see everything.") : Loc.Tr("Nothing learned here yet.");

        void Sheet()
        {
            if (_sheet == null) return;
            Empty(_sheet);
            _bar = null;
            _progress = null;
            _number.gameObject.SetActive(false);
            var paper = UiKit.Node(_sheet, "paper", X, Top, PW, PH);
            if (_chosen == null || !Workshop.ByKey.TryGetValue(_chosen, out var r))
            {
                TimberKit.Sheet(paper, PW, PH);
                if (Workshop.Recipes.Count > 0 && _fit.Count == 0)
                    Wrapped(paper, 60, PH / 2 - 24, PW - 120, WhyEmpty(), 16, 22, Dim);
                return;
            }
            var told = Workshop.Told != null && Workshop.Told.K == _chosen ? Workshop.Told : null;
            var bag = Workshop.Bag();
            var state = StateOf(r, Workshop.Known(), bag, _better);
            int have = Workshop.Level(r.S);
            const float x = 16, w = PW - 32;
            float y = 11;

            var product = UiData.Items(ComposePanel.RecipeView) is var shown && shown.Count > 0 && UiText.Str(shown[0].Value, "Name") == _chosen ? shown[0].Value : null;
            var icon = Cell(paper, x + 2, y + 2, 48, r.P, false);
            Smaller(Write(paper, x + 64, y - 2, w - 64, 27, Workshop.Name(r.K), 20, Ink, TextAnchor.MiddleLeft, true), w - 64, 13);
            if (_way.Count > 0) Small(paper, "btnWay", x + 64, y + 27, w - 64, 26, string.Format(Loc.Tr("Back to {0}"), Workshop.Name(_way[_way.Count - 1].Key)), Back);
            else if (product != null) Smaller(Write(paper, x + 64, y + 27, w - 64, 20, Effect(product), 14, Dim, TextAnchor.MiddleLeft), w - 64, 10);
            if (product != null)
            {
                var face = UiKit.Image(paper, "tip", x, y, _way.Count > 0 ? 54 : w, 52, UiStyle.White, new Color(0, 0, 0, 0), true);
                Window.Know(face);
                UiTooltip.Attach(face, () => UiText.ItemTooltip(product));
            }
            y += 57;

            void Fact(string words, string value, State? mark = null)
            {
                Smaller(Write(paper, x, y, 138, 20, Loc.Tr(words), 14, Dim, TextAnchor.MiddleLeft), 138, 10);
                float at = x + 142;
                if (mark is State m) { Picture(paper, "mark", at, y + 3, 14, 14, m == State.Ready ? "tick" : "cross"); at += 19; }
                Smaller(Write(paper, at, y, w - (at - x), 20, value, 14, mark == null ? Ink : mark == State.Ready ? Green : Short, TextAnchor.MiddleLeft, mark != null), w - (at - x), 10);
                y += 20;
            }
            string craft = Loc.Tr(UiText.Skill(r.S));
            Fact("Skill", string.Format(Loc.Tr("{0} {1} (yours: {2})"), craft, r.L, have), have >= r.L ? State.Ready : State.Low);
            if (told != null)
            {
                string tool = told.ToolName.Length > 0 ? Workshop.Name(told.ToolName) : "";
                if (told.Tool == "ok") Fact("Tool", tool, State.Ready);
                else if (told.Tool == "none") Fact("Tool", string.Format(Loc.Tr("{0}, not worn"), tool), State.Low);
                else if (told.Tool == "weak") Fact("Tool", string.Format(Loc.Tr("{0} is too weak for this"), tool), State.Low);
                if (have >= r.L) Fact("Chance of success", told.Chance + "%");
                if (have >= r.L && told.FineMost > 0) Fact("Better than +1", string.Format(Loc.Tr("{0}%, up to +{1}"), told.Fine, told.FineMost));
                Fact("Skill EXP", told.Exp == 0 ? Loc.Tr("none, your skill is at its limit") : told.Chance < 100 ? string.Format(Loc.Tr("{0} (failed: {1})"), Thousands(told.Exp), Thousands(told.FailExp)) : Thousands(told.Exp));
                Fact("Time", string.Format(Loc.Tr("{0} s and {1} SP a piece"), (told.Ms / 1000f).ToString("0.#", CultureInfo.InvariantCulture), told.Sp));
                if (told.Chance < 100) Fact("If it fails", Loc.Tr(told.Loss <= 0 ? "the materials are kept" : told.Loss >= 100 ? "the materials are lost" : told.Loss == 50 ? "half of the materials is lost" : "part of the materials is lost"));
            }
            y = Mathf.Max(y + 3, 172);

            string need = _pieces == 1 ? Loc.Tr("To make it") : string.Format(Loc.Tr("For {0} pieces"), _pieces);
            var head = Write(paper, x, y, w, 19, need, 15, Sepia, TextAnchor.MiddleCenter, true);
            float side = (w - head.preferredWidth) / 2 - 10;
            UiKit.Image(paper, "rule", x, y + 9, side, 1, UiStyle.White, Sepia);
            UiKit.Image(paper, "rule", x + w - side, y + 9, side, 1, UiStyle.White, Sepia);
            y += 22;
            int kinds = r.M.Length;
            bool two = kinds > 4;
            float high = Mathf.Min(41, (PH - 6 - y) / (two ? (kinds + 1) / 2 : Mathf.Max(1, kinds))), wide = two ? (w - 14) / 2 : w;
            int lacking = 0;
            for (int i = 0; i < kinds; i++)
                if (!Need(paper, two ? x + i % 2 * (wide + 14) : x, y + (two ? i / 2 : i) * high, wide, high, two, r, i, bag, told)) lacking++;
            TimberKit.Sheet(paper, PW, PH);
            Foot(r, state, have, lacking, bag, told);
        }

        static string Effect(IDictionary<string, object> item)
        {
            var parts = new List<string>();
            foreach (var (key, words) in new[] { ("AddAT", "Attack"), ("AddDF", "Defence"), ("AddMaxHP", "HP"), ("AddMaxSP", "SP"), ("AddShipMaxHP", "Hull"), ("AddSailHP", "Sail") })
                if (UiText.Int(item, key) is int v && v != 0) parts.Add(Loc.Tr(words) + (v > 0 ? " +" : " ") + v);
            string skill = UiText.Str(item, "NeedSkill");
            if (skill.Length > 0) parts.Add(string.Format(Loc.Tr("needs {0} {1}"), Loc.Tr(UiText.Skill(skill)), UiText.Int(item, "NeedSkillLevel")));
            else if (UiText.Int(item, "NeedShipMove") > 0) parts.Add(string.Format(Loc.Tr("for a ship of level {0} with Maneuverability {1}"), UiText.Int(item, "NeedShipLevel"), UiText.Int(item, "NeedShipMove")));
            else if (UiText.Int(item, "NeedShipLevel") > 0) parts.Add(string.Format(Loc.Tr("for a ship of level {0}"), UiText.Int(item, "NeedShipLevel")));
            return parts.Count > 0 ? string.Join("   ", parts) : Loc.Tr("Point at the picture to see what it does.");
        }

        /// <summary>One material: true when the bag holds enough of it. A missing one says where it is to be had.</summary>
        bool Need(RectTransform p, float x, float y, float w, float h, bool narrow, Workshop.Row r, int i, Dictionary<string, int> bag, Workshop.Recipe told)
        {
            string key = r.M[i];
            int need = r.N[i] * _pieces, held = Workshop.Held(key, bag, _better);
            var m = told != null && told.Materials != null && i < told.Materials.Length ? told.Materials[i] : null;
            bool ok = held >= need, craft = !ok && Workshop.ByKey.ContainsKey(key);
            float ic = Mathf.Min(h - 8, 30);
            int photo = m != null ? m.P : Workshop.ByKey.TryGetValue(key, out var own) ? own.P : 0;
            Cell(p, x + 2, y + (h - ic) / 2 - 1, ic, photo, false);
            float tx = x + ic + 11, right = x + w;
            string name = Workshop.Name(key), count = string.Format(Loc.Tr("{0} needed, {1} in bag"), need, held);
            var from = m?.From ?? Array.Empty<Workshop.Source>();
            var best = Array.Find(from, s => Leads(s));
            bool stored = m != null && !ok && m.Store > 0 && held + m.Store >= need;
            string tip = Tip(name, held, m, from, craft);
            Hit(p, x, y, w, h, tip, null);
            if (narrow && !stored) count = string.Format(Loc.Tr("{0} needed, have {1}"), need, held); // half a sheet wide, a button beside it
            if (craft && !(narrow && stored)) { right -= narrow ? 62 : 86; Small(p, "btnRecipe" + i, right + 4, y + 3, x + w - right - 4, Mathf.Min(28, h - 6), Loc.Tr("Recipe"), () => To(key)); }
            else if (!ok && narrow && !stored && best != null) { right -= 62; Small(p, "btnFind" + i, right + 4, y + 3, 58, Mathf.Min(28, h - 6), Loc.Tr("Find"), () => Follow(best)); }
            var colour = ok ? Green : Short;
            if (narrow)
            {
                Words(p, tx, y, right - tx, h / 2 + 1, name, 13, Ink, TextAnchor.MiddleLeft, true);
                float at = tx;
                if (ok) { Picture(p, "mark", tx, y + h / 2 + 1, 12, 12, "tick"); at += 15; }
                Words(p, at, y + h / 2 - 1, right - at, h / 2, stored ? string.Format(Loc.Tr("{0} needed, {1} in bag, {2} in storage"), need, held, m.Store) : count, 12, colour, TextAnchor.MiddleLeft, true, 8);
                return ok;
            }
            float half = (right - tx) * 0.52f;
            float top = ok ? y + (h - 20) / 2 - 1 : y;
            Words(p, tx, top, half, 20, name, 15, Ink, TextAnchor.MiddleLeft, true);
            Words(p, tx + half, top, right - tx - half - (ok ? 20 : 6), 20, count, 14, colour, TextAnchor.MiddleRight, true);
            if (ok) { Picture(p, "mark", right - 16, top + 3, 14, 14, "tick"); return true; }
            if (stored) { Words(p, tx, y + 18, right - tx - 4, 16, string.Format(Loc.Tr("{0} in your storage, fetch them first"), m.Store), 13, Dim, TextAnchor.MiddleLeft); return false; }
            float left = tx;
            string make = craft && m != null ? string.Format(Loc.Tr("Make it: {0} {1}"), Loc.Tr(UiText.Skill(m.Skill)), m.Level) : "";
            if (best != null) left += Leading(p, tx, y + 18, (right - tx) * (make.Length > 0 ? 0.62f : 1) - 4, 16, best) + 12;
            if (make.Length > 0) Words(p, left, y + 18, right - left - 4, 16, make, 12, Dim, TextAnchor.MiddleLeft);
            else if (best == null && told != null && !told.Soon) Words(p, left, y + 18, right - left - 4, 16, Loc.Tr("No known place. The Codex (Ctrl+G) may know more."), 12, Dim, TextAnchor.MiddleLeft);
            return false;
        }

        /// <summary>Words that are clicked to go there; returns their width.</summary>
        float Leading(RectTransform p, float x, float y, float w, float h, Workshop.Source s)
        {
            var t = Words(p, x, y, w, h, Said(s), 13, Link, TextAnchor.MiddleLeft);
            float wide = Mathf.Min(w, t.preferredWidth);
            UiKit.Image(p, "under", x, y + h - 1, wide, 1, UiStyle.White, Link).raycastTarget = false;
            Hit(p, x, y, wide, h, Said(s, true) + "\n<color=" + UiTooltip.Green + ">" + Loc.Tr(Walks(s) ? "Click: go there" : "Click: look it up in the Codex") + "</color>", () => Follow(s));
            return wide;
        }

        static bool Walks(Workshop.Source s) => s.Go != null && (s.Go.Scene > 0 || s.Go.Spots != null && s.Go.Spots.Length > 0);
        static bool Leads(Workshop.Source s) => Walks(s) || s.Kind == "pirates" || s.Kind == "codex";

        static string Said(Workshop.Source s, bool full = false)
        {
            string place = Loc.Tr(s.Place);
            switch (s.Kind)
            {
                case "sell": return string.Format(Loc.Tr("Buy: {0}, {1}"), Loc.Tr(s.Title), place);
                case "gather": return string.Format(Loc.Tr(full ? "Gather: {0}, {1} (material level {2})" : "Gather: {0}, {1}"), Loc.Tr(UiText.Skill(s.Name)), place, s.Level);
                case "hunt": return string.Format(Loc.Tr("From monsters: {0}, {1}"), Loc.Tr(s.Name), place);
                case "quest": return string.Format(Loc.Tr("Reward of the task: {0}"), Loc.Tr(s.Name));
                case "pirates": return Loc.Tr("From pirate ships at sea");
                default: return Loc.Tr("See the Codex");
            }
        }

        static string Tip(string name, int held, Workshop.Material m, Workshop.Source[] from, bool craft)
        {
            var tip = new System.Text.StringBuilder("<color=" + UiTooltip.Yellow + ">").Append(name).Append("</color>");
            tip.Append('\n').Append(string.Format(Loc.Tr("In your bag: {0}"), held));
            if (m != null && m.Store > 0) tip.Append('\n').Append(string.Format(Loc.Tr("In your storage: {0} (does not count here)"), m.Store));
            foreach (var s in from) tip.Append('\n').Append(Said(s, true));
            if (m != null && m.Skill.Length > 0) tip.Append('\n').Append(string.Format(Loc.Tr("Make it: {0} {1}"), Loc.Tr(UiText.Skill(m.Skill)), m.Level));
            return tip.ToString();
        }

        void Follow(Workshop.Source s)
        {
            if (!Walks(s))
            {
                if (_chosen != null) Ui.Panel<CodexPanel>().Open("item", ItemOf(s) ?? _chosen);
                return;
            }
            var finder = NpcFinderController.Instance;
            bool started = finder != null && (s.Go.Spots != null && s.Go.Spots.Length > 0 ? finder.TravelToHunt(s.Go.Name, s.Go.Spots) : finder.TravelToContact(s.Go.Id, s.Go.Name, s.Go.Scene, s.Go.X, s.Go.Z));
            if (started) Hide();
            else (Ui.Screen as HudScreen)?.ShowPrompt(Loc.Tr("No route from here."));
        }

        /// <summary>The article a source belongs to: a material of the recipe, or its drawing.</summary>
        static string ItemOf(Workshop.Source s)
        {
            var t = Workshop.Told;
            if (t == null) return null;
            if (t.From != null && Array.IndexOf(t.From, s) >= 0) return t.Drawing;
            foreach (var m in t.Materials) if (m.From != null && Array.IndexOf(m.From, s) >= 0) return m.K;
            return null;
        }

        void Foot(Workshop.Row r, State state, int have, int lacking, Dictionary<string, int> bag, Workshop.Recipe told)
        {
            float y = Top + PH + 4;
            var work = Workshop.Now;
            if (work != null)
            {
                string name = Workshop.Name(work.Key);
                Words(_sheet, X + 4, y, PW - 8, 18, name, 14, Gilt, TextAnchor.MiddleLeft, true);
                // plain colours: a thin frame, a dark track, and a fill that only grows wider
                UiKit.Image(_sheet, "barFrame", X, y + 19, PW, 30, UiStyle.White, new Color32(140, 104, 48, 255));
                UiKit.Image(_sheet, "barTrack", X + 1, y + 20, PW - 2, 28, UiStyle.White, new Color32(22, 14, 8, 255));
                _bar = UiKit.Image(_sheet, "bar", X + 1, y + 20, 0, 28, UiStyle.White, new Color32(142, 104, 38, 255));
                _progress = Words(_sheet, X + 12, y + 19, 190, 30, string.Format(Loc.Tr("Making {0} of {1}"), Mathf.Min(work.Total, work.Tried + 1), work.Total), 15, Cream, TextAnchor.MiddleLeft, true);
                Words(_sheet, X + 206, y + 19, PW - 218, 30, Workshop.Result(work), 13, Cream, TextAnchor.MiddleRight, true);
                var stop = Board(_sheet, "btnStop", X, y + 53, PW, 42, "board");
                var halt = Write(stop.Words, 10, 0, PW - 20, 42, Loc.Tr(work.Ending ? "Stops after this piece" : "Stop"), 19, Cream, TextAnchor.MiddleCenter, true);
                Smaller(halt, PW - 20, 12);
                Outlined(halt);
                stop.Lay(halt, null, Workshop.Stop);
                stop.Answer.Off = work.Ending;
                Window.Know(stop.Face);
                UiTooltip.Attach(stop.Face, () => Loc.Tr("The piece in hand is finished, then the work ends. You may close this window meanwhile: the work goes on."));
                Better(y + 98);
                return;
            }

            int most = state == State.Ready ? Workshop.Enough(r, bag, _better, 999) : 0;
            bool can = state == State.Ready && _pieces <= most && (told == null || told.Tool == "" || told.Tool == "ok");
            // the line under the parchment: the result of the last series, else what is missing, else that all is there
            if (Workshop.Last is Workshop.Series last && last.Key == r.K)
                Words(_sheet, X + 4, y, PW - 8, 18, Workshop.Result(last) + (Workshop.Why(last.Reason) is string why && why.Length > 0 ? "   " + why : ""), 14, last.Reason.Length > 0 && last.Reason != "stopped" ? Bad : Good, TextAnchor.MiddleLeft, true);
            else if (state == State.Ready || state == State.Lack)
            {
                bool tool = told != null && (told.Tool == "none" || told.Tool == "weak");
                string words = lacking > 0 ? lacking == 1 ? Loc.Tr("One material is missing.") : string.Format(Loc.Tr("{0} materials are missing."), lacking)
                    : tool ? Loc.Tr(told.Tool == "weak" ? "You need a better tool for this." : "Put on your tool first.") : string.Format(Loc.Tr("The materials are enough for {0}."), most);
                Mark(_sheet, X + 4, y + 2, 14, lacking > 0 ? State.Lack : tool ? State.Low : State.Ready);
                Words(_sheet, X + 24, y, PW - 28, 18, words, 14, lacking > 0 || tool ? Bad : Good, TextAnchor.MiddleLeft);
            }

            if (state == State.Ready || state == State.Lack)
            {
                Words(_sheet, X + 4, y + 19, 86, 30, Loc.Tr("How many"), 14, Cream, TextAnchor.MiddleLeft);
                _number.gameObject.SetActive(true);
                _number.textComponent.color = can ? Gilt : Bad;
                Small(_sheet, "btnLess", X + 92, y + 20, 28, 28, "\u2013", () => { SetPieces(_pieces - 1); Sheet(); });
                Small(_sheet, "btnMore", X + 176, y + 20, 28, 28, "+", () => { SetPieces(_pieces + 1); Sheet(); });
                Small(_sheet, "btnOne", X + 212, y + 20, 38, 28, "1", () => { SetPieces(1); Sheet(); });
                Small(_sheet, "btnTen", X + 254, y + 20, 42, 28, "10", () => { SetPieces(10); Sheet(); });
                var all = Small(_sheet, "btnMost", X + 300, y + 20, PW - 300, 28, string.Format(Loc.Tr("Most ({0})"), most), () => { SetPieces(most); Sheet(); });
                all.Answer.Off = most == 0;
                UiTooltip.Attach(all.Face, () => Loc.Tr("As many as the materials in your bag allow."));
            }
            else
            {
                Mark(_sheet, X + 6, y + 14, 18, state);
                if (state == State.Low) Words(_sheet, X + 32, y + 8, PW - 40, 30, string.Format(Loc.Tr("You need {0} {1}. Yours is {2}."), Loc.Tr(UiText.Skill(r.S)), r.L, have), 15, Bad, TextAnchor.MiddleLeft);
                else
                {
                    Words(_sheet, X + 32, y, PW - 40, 22, Loc.Tr("You have not learned the drawing for this yet."), 15, Bad, TextAnchor.MiddleLeft);
                    var from = told?.From != null ? Array.Find(told.From, s => Leads(s)) : null;
                    if (from != null)
                    {
                        var t = Words(_sheet, X + 32, y + 23, PW - 40, 20, Said(from), 14, Gilt, TextAnchor.MiddleLeft);
                        float wide = Mathf.Min(PW - 40, t.preferredWidth);
                        UiKit.Image(_sheet, "under", X + 32, y + 42, wide, 1, UiStyle.White, Gilt).raycastTarget = false;
                        string all = "";
                        foreach (var s in told.From) all += (all.Length > 0 ? "\n" : "") + Said(s, true);
                        Hit(_sheet, X + 32, y + 23, wide, 20, all + "\n<color=" + UiTooltip.Green + ">" + Loc.Tr(Walks(from) ? "Click: go there" : "Click: look it up in the Codex") + "</color>", () => Follow(from));
                    }
                    else if (told != null && !told.Soon) Words(_sheet, X + 32, y + 23, PW - 40, 20, Loc.Tr("No known place. The Codex (Ctrl+G) may know more."), 13, Pale, TextAnchor.MiddleLeft);
                }
            }
            var make = Board(_sheet, "btnMake", X, y + 53, PW, 42, "board");
            var go = Write(make.Words, 10, 0, PW - 20, 42, string.Format(Loc.Tr("Make {0}"), _pieces), 19, Cream, TextAnchor.MiddleCenter, true);
            Smaller(go, PW - 20, 12);
            Outlined(go);
            make.Lay(go, null, () => Make());
            make.Answer.Off = !can;
            make.Answer.Chosen = can;
            Window.Know(make.Face);
            Better(y + 98);
        }

        void Better(float y)
        {
            Well(_sheet, X + 4, y + 1, 15, 15, new Color32(16, 10, 6, 255), new Color32(170, 128, 60, 255));
            if (_better) UiKit.Image(_sheet, "tick", X + 5, y + 2, 13, 13, SlotUnlocks.Symbol(true)).raycastTarget = false;
            Words(_sheet, X + 25, y - 1, PW - 30, 19, Loc.Tr("Use better materials when these run out"), 13, Cream, TextAnchor.MiddleLeft);
            Hit(_sheet, X + 2, y - 1, PW - 4, 19, Loc.Tr("A higher material of the same kind may stand in for the one the recipe asks for."), () =>
            {
                if (Workshop.Now != null) return; // a series keeps what it began with
                _better = !_better;
                PlayerPrefs.SetInt(Key("better"), _better ? 1 : 0);
                Fill(); List(); Sheet();
            });
        }
    }
}

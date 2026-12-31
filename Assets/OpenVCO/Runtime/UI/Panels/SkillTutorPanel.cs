using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Skill Tutor window, the 0.70 dlgSkillTutor (UI/main/dlg/DlgSkillTutor.xml at 0,185, 346 x 421, frame
    /// Other_00000251_Other_00000333; its pages use the userSkillTutor.xml groups of 44 x 44 icon boxes): tabs Skill / Stunt
    /// / Title (RadioButton/SkillTutor). The server opens it with ShowSkillTeacher and fills it with laSkill / laAdvSkill
    /// (lessons and promotions), laUSkill + laUSkill+ (stunts: skill key level cost top needs) and laTitle (next title of
    /// each skill: skill title fee level); every button sends "Skill kind key" (1 learn, 2 promote, 3 learn / upgrade a
    /// stunt, 4 apply for a title, 5 demote, 6 erase special skills, 7 take profession points back). The Reset tab is
    /// ours (server ClientSession.SkillReset): 0.70 only has Demote and Efface, for item mall points.
    /// Skill page: every skill, the ones not learned under the imagebox_skill cover (DislabeColor 200,0,0,0) with a grey
    /// name, Learn / Promote / Demote. Stunt and Title pages: only learned skills, in the same places; the Stunt page
    /// scrolls the groups above its divider (uskill_scrollbar) and lists the picked skill's stunts in imgUSkill1-4 with
    /// "Stunt Point". Texts: the 0.70 formatstring.ini / numtostring.ini [SkillTutor_*] lines, cut with ".." in their
    /// labels like the original, the whole line on hover.
    /// </summary>
    public sealed partial class SkillTutorPanel : UiPanel, IUiInit
    {
        protected internal override int MenuNpc => TiedTo;

        sealed class Stunt
        {
            public string Skill, Key;
            public int Level, Cost, Top, Needs;
        }

        sealed class SlotView
        {
            public RectTransform Box;
            public Image Icon, Cover, Picked;
            public Text Level, Name;
            public GameObject Label;
        }

        sealed class StuntView
        {
            public RectTransform Box;
            public Image Icon, Picked;
            public Text Level;
            public Stunt Stunt;
        }

        /// <summary>One entry of laReset: what a reset would take and return.</summary>
        sealed class Taken
        {
            /// <summary>S a special skill, P a pool of profession points, D a promoted skill, C the lesson credit held.</summary>
            public string Type, Key, Skill;
            /// <summary>Levels (S, D) or points spent (P); what stays; silver back; lesson credit back (S), held (C) or a free
            /// promotion (D).</summary>
            public int Level, Kept, Silver, Credit;
        }

        const int SkillPage = 0, StuntPage = 1, TitlePage = 2, ResetPage = 3;
        static readonly string[] Pages = { "PAGE_SKILL", "PAGE_USKILL", "PAGE_TITLE" };
        static readonly string[] Tabs = { "btnSkill", "btnUSkill", "btnTitle" };

        /// <summary>userSkillTutor.xml: group, icon box, its name label, the skill shown there.</summary>
        static readonly (string Group, string Image, string Label, string Key)[] Slots =
        {
            ("SkillGroup_DEFAULT", "imgCannon", "lblCannon", "SKILL_SEABATTLE"),
            ("SkillGroup_DEFAULT", "imgHand", "lblHand", "SKILL_HAND"),
            ("SkillGroup_DEFAULT", "imgSpeechcraft", "lblSpeechcraft", "SKILL_SPEECHCRAFT"),
            ("SkillGroup_DEFAULT", "imgNavigate", "lblNavigate", "SKILL_NAVIGATE"),
            ("SkillGroup_FIGHT", "imgFalchion", "lblFalchion", "SKILL_FALCHION"),
            ("SkillGroup_FIGHT", "imgSword", "lblSword", "SKILL_SWORD"),
            ("SkillGroup_FIGHT", "imgAxe", "lblAxe", "SKILL_AXE"),
            ("SkillGroup_FIGHT", "imgShot", "lblShot", "SKILL_SHOT"),
            ("SkillGroup_FIGHT", "imgLeechcraft", "lblLeechcraft", "SKILL_LEECHCRAFT"),
            ("SkillGroup_GATHER", "imgMining", "lblMining", "SKILL_MINING"),
            ("SkillGroup_GATHER", "imgLumber", "lblLumber", "SKILL_LUMBER"),
            ("SkillGroup_GATHER", "imgHalieutics", "lblHalieutics", "SKILL_HALIEUTICS"),
            ("SkillGroup_GATHER", "imgPlanting", "lblPlanting", "SKILL_PLANTING"),
            ("SkillGroup_MAKE", "imgFoundry", "lblFoundry", "SKILL_FOUNDRY"),
            ("SkillGroup_MAKE", "imgAlchemy", "lblAlchemy", "SKILL_ALCHEMY"),
            ("SkillGroup_MAKE", "imgShipBuilding", "lblShipBuilding", "SKILL_SHIPBUILDING"),
            ("SkillGroup_MAKE", "imgSewing", "lblSewing", "SKILL_SEWING"),
        };

        static readonly string[] Groups = { "SkillGroup_DEFAULT", "SkillGroup_FIGHT", "SkillGroup_GATHER", "SkillGroup_MAKE" };

        /// <summary>Names of learned skills (the gold of the audit capture, 223,185,67) and the others (70,70,70).</summary>
        static readonly Color32 NameOn = new Color32(223, 185, 67, 255), NameOff = new Color32(70, 70, 70, 255);

        readonly List<(string Key, int Price)> _learn = new List<(string, int)>();
        readonly List<(string Key, int Price)> _promote = new List<(string, int)>();
        /// <summary>laSkillNeed: the skill (or "*" any battle skill) and level a lesson builds on (SKILL-04).</summary>
        readonly Dictionary<string, (string Skill, int Level)> _needs = new Dictionary<string, (string, int)>();
        readonly List<Stunt> _stunts = new List<Stunt>();
        readonly Dictionary<string, (string Title, int Fee, int Level)> _titles = new Dictionary<string, (string, int, int)>();
        readonly Dictionary<string, SlotView>[] _slots = { new Dictionary<string, SlotView>(), new Dictionary<string, SlotView>(), new Dictionary<string, SlotView>() };
        readonly List<StuntView> _stuntViews = new List<StuntView>();
        readonly string[] _picked = new string[3];
        readonly Transform[] _pages = new Transform[3];
        int _tab;
        string _stunt;
        readonly List<Taken> _taken = new List<Taken>();
        Transform _resetPage;
        RectTransform _resetRows;
        Text _resetInfo;
        /// <summary>The picked line of the Reset page: the request's kind and key.</summary>
        (int Kind, string Key) _reset;
        string _skillInfoDefault = "", _titleInfoDefault = "";
        ScrollRect _scroll;
        RectTransform _thumb;
        float _thumbTop, _thumbRange;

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
                        // the tutor's window closes when the player walks away from the tutor, as the menu did (UI-03)
                        TieToDialogueNpc();
                        break;
                    case "laSkill":
                        Pairs(cmd, _learn);
                        if (IsOpen) Refresh();
                        break;
                    case "laSkillNeed":
                        _needs.Clear();
                        for (int i = 0; i + 2 < cmd.Words.Length; i += 3) _needs[cmd.Words[i]] = (cmd.Words[i + 1], cmd.Int(i + 2));
                        if (IsOpen) Refresh();
                        break;
                    case "laAdvSkill":
                        Pairs(cmd, _promote);
                        if (IsOpen) Refresh();
                        break;
                    case "laUSkill":
                    case "laUSkill+":
                        if (cmd.Verb == "laUSkill") _stunts.Clear();
                        for (int i = 0; i + 5 < cmd.Words.Length; i += 6)
                            _stunts.Add(new Stunt { Skill = cmd.Words[i], Key = cmd.Words[i + 1], Level = cmd.Int(i + 2), Cost = cmd.Int(i + 3), Top = cmd.Int(i + 4), Needs = cmd.Int(i + 5) });
                        if (IsOpen) Refresh();
                        break;
                    case "usEffect":
                        // what every level of a special skill does (server StuntEffects), for all stunt tooltips
                        SuspendTips.ReadStunt(cmd.Words);
                        if (IsOpen) Refresh();
                        break;
                    case "laTitle":
                        _titles.Clear();
                        for (int i = 0; i + 3 < cmd.Words.Length; i += 4)
                            _titles[cmd.Words[i]] = (cmd.Words[i + 1] == "-" ? "" : cmd.Words[i + 1], cmd.Int(i + 2), cmd.Int(i + 3));
                        if (IsOpen) Refresh();
                        break;
                    case "laReset":
                    case "laReset+":
                        if (cmd.Verb == "laReset") _taken.Clear();
                        for (int i = 0; i + 6 < cmd.Words.Length; i += 7)
                            _taken.Add(new Taken { Type = cmd.Words[i], Key = cmd.Words[i + 1], Skill = cmd.Words[i + 2], Level = cmd.Int(i + 3), Kept = cmd.Int(i + 4), Silver = cmd.Int(i + 5), Credit = cmd.Int(i + 6) });
                        FillResetRows();
                        if (IsOpen) Refresh();
                        break;
                }
            };
        }

        static void Pairs(ScriptCommand cmd, List<(string, int)> list)
        {
            list.Clear();
            for (int i = 0; i + 1 < cmd.Words.Length; i += 2) list.Add((cmd.Words[i], cmd.Int(i + 1)));
        }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            if (_wood) return TimberKit.Bare("dlgSkillTutor", W, 500, ConversationView.X, ConversationView.Y);
            var w = OpenXml("dlgSkillTutor", 0, 185);
            if (w == null) return UiKit.Panel("dlgSkillTutor", "Skill Tutor", 346, 421, 0, 185);
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                _pages[i] = (Transform)w.Find(Pages[i]) ?? Deep(w.transform, Pages[i]);
                w.On(Tabs[i], () => SetTab(tab));
                if (_pages[i] == null) continue;
                foreach (var slot in Slots) BuildSlot(i, slot.Group, slot.Image, slot.Label, slot.Key);
            }
            // controls of the same name on two pages (btnStudy) raise one click name: the page shown decides
            w.On("btnStudy", () => { if (_tab == StuntPage) StuntAct(false); else SkillAct(1); });
            w.On("btnPromotion", () => SkillAct(2));
            w.On("btnDemotion", () => SkillAct(5));
            w.On("btnUpgrade", () => StuntAct(true));
            w.On("btnForget", Efface);
            w.On("btnBack", Back);
            w.On("btnApply", ApplyTitle);
            var skillInfo = Label(SkillPage, "lblSkillInfo");
            if (skillInfo != null) _skillInfoDefault = skillInfo.text;
            var titleInfo = Label(TitlePage, "lblTitleInfo");
            if (titleInfo != null) _titleInfoDefault = titleInfo.text;
            BuildStuntPage();
            BuildResetPage(w);
            return w;
        }

        static Transform Deep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var hit = Deep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        Text Label(int page, string name)
        {
            var t = Deep(_pages[page], name);
            return t != null ? t.GetComponentInChildren<Text>(true) : null;
        }

        static void Clickable(RectTransform box, Graphic target, UnityEngine.Events.UnityAction click)
        {
            var button = box.gameObject.GetComponent<Button>() ?? box.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(click);
        }

        static Text Badge(RectTransform box, float x, float y, float w, float h, int size)
        {
            var t = UiKit.Label(box, x, y, w, h, "", size, Color.white, TextAnchor.LowerRight, "level");
            t.raycastTarget = false;
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(1, -1);
            return t;
        }

        static Sprite PickedFrame => VcoUi.Sprites.Sub("part18", 151, 118, 195, 162) ?? UiStyle.Frame;

        void BuildSlot(int page, string group, string image, string label, string key)
        {
            var g = Deep(_pages[page], group);
            var box = Deep(g, image) as RectTransform;
            if (box == null) return;
            var v = new SlotView { Box = box };
            // the skill picture (draw.ini SKILL_*_icon, 44 x 44 on loginjm5.tga) fills the gbtn_skill box
            v.Icon = UiKit.Image(box, "icon", 0, 0, 44, 44, VcoUi.Sprites.Draw(key + "_icon") ?? UiData.SkillIcon(key) ?? UiStyle.Frame, Color.white, true);
            // imagebox_skill DislabeColor 200,0,0,0: the cover over a skill not learned
            v.Cover = UiKit.Image(box, "cover", 0, 0, 44, 44, UiStyle.White, new Color32(0, 0, 0, 200));
            v.Picked = UiKit.Image(box, "picked", 0, 0, 44, 44, PickedFrame, Color.white);
            v.Level = Badge(box, 14, 27, 28, 16, 12);
            Clickable(box, v.Icon, () => Pick(key));
            UiTooltip.Attach(v.Icon, () => SkillTip(key));
            var lbl = Deep(g, label) as RectTransform;
            if (lbl != null)
            {
                // the name centred under its icon and cut with ".." ("Bare-ha..", "Sword-pl..") as in the audit capture
                lbl.anchoredPosition = new Vector2(box.anchoredPosition.x - 8, lbl.anchoredPosition.y);
                lbl.sizeDelta = new Vector2(60, lbl.sizeDelta.y);
                v.Label = lbl.gameObject;
                v.Name = lbl.GetComponentInChildren<Text>(true);
                if (v.Name != null)
                {
                    v.Name.text = UiText.Skill(key);
                    v.Name.alignment = TextAnchor.UpperCenter;
                    FitText.Apply(v.Name, 58);
                }
            }
            _slots[page][key] = v;
        }

        /// <summary>
        /// The Stunt page: its four groups move into a viewport above the divider (y 56-296) that scrolls with the wheel and
        /// the uskill_scrollbar arrows; imgUSkill1-4 become the picked skill's stunt buttons.
        /// </summary>
        void BuildStuntPage()
        {
            var page = _pages[StuntPage] as RectTransform;
            if (page == null) return;
            var viewport = UiKit.Node(page, "uskill_view", 0, 56, 322, 240);
            UiKit.Paint(viewport.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UiKit.Node(viewport, "content", 0, 0, 322, 304);
            foreach (string name in Groups)
            {
                var group = Deep(page, name) as RectTransform;
                if (group == null) continue;
                Vector2 at = group.anchoredPosition;
                group.SetParent(content, false);
                group.anchoredPosition = new Vector2(at.x, at.y + 56);
            }
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = content;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 24;
            _scroll.inertia = false;
            _scroll.onValueChanged.AddListener(_ => PlaceThumb());
            var bar = Deep(page, "uskill_scrollbar") as RectTransform;
            if (bar != null)
            {
                bar.SetAsLastSibling();
                var sub = Deep(bar, "btn_sub") as RectTransform;
                var add = Deep(bar, "btn_add") as RectTransform;
                _thumb = Deep(bar, "btn_track") as RectTransform;
                if (sub != null && sub.GetComponent<Button>() is Button up) up.onClick.AddListener(() => ScrollBy(-37));
                if (add != null && add.GetComponent<Button>() is Button down) down.onClick.AddListener(() => ScrollBy(37));
                if (_thumb != null && sub != null && add != null)
                {
                    _thumbTop = -sub.anchoredPosition.y + sub.sizeDelta.y;
                    _thumbRange = Mathf.Max(0, -add.anchoredPosition.y - _thumbTop - _thumb.sizeDelta.y);
                }
            }
            for (int k = 1; k <= 4; k++)
            {
                var box = Deep(page, "imgUSkill" + k) as RectTransform;
                if (box == null) continue;
                var v = new StuntView { Box = box };
                v.Icon = UiKit.Image(box, "icon", 0, 0, 36, 36, UiStyle.Frame, Color.white, true);
                v.Picked = UiKit.Image(box, "picked", -4, -4, 44, 44, PickedFrame, Color.white);
                v.Level = Badge(box, 8, 21, 27, 14, 11);
                Clickable(box, v.Icon, () =>
                {
                    if (v.Stunt == null) return;
                    _stunt = v.Stunt.Key;
                    Refresh();
                });
                UiTooltip.Attach(v.Icon, () => v.Stunt != null ? StuntTip(v.Stunt) : null);
                _stuntViews.Add(v);
            }
            foreach (string hidden in new[] { "imgUSkill", "lblUSkillBegin" })
            {
                var t = Deep(page, hidden);
                if (t != null) t.gameObject.SetActive(false);
            }
        }

        void ScrollBy(float pixels)
        {
            if (_scroll == null) return;
            float range = _scroll.content.rect.height - _scroll.viewport.rect.height;
            if (range <= 0) return;
            _scroll.verticalNormalizedPosition = Mathf.Clamp01(_scroll.verticalNormalizedPosition - pixels / range);
        }

        void PlaceThumb()
        {
            if (_thumb == null || _scroll == null) return;
            _thumb.anchoredPosition = new Vector2(_thumb.anchoredPosition.x, -(_thumbTop + (1f - _scroll.verticalNormalizedPosition) * _thumbRange));
        }

        /// <summary>
        /// Handbook capture (ItemCapture): the 44 x 44 box of a skill on the Skill page, or the first stunt box of the Stunt
        /// page holding the special skill, drawn as for a learned one (no cover, no level, not picked). Null when the window
        /// has no such box or the stunt no picture.
        /// </summary>
        public RectTransform CaptureBox(string key, bool stunt)
        {
            if (Window == null || _pages[0] == null) return null;
            for (int i = 0; i < 3; i++) _picked[i] = null;
            _stunt = null;
            _tab = stunt ? StuntPage : SkillPage;
            Refresh();
            if (stunt)
            {
                var sprite = UiData.SkillIcon(key);
                if (_stuntViews.Count == 0 || sprite == null) return null;
                var v = _stuntViews[0];
                v.Stunt = null;
                v.Box.gameObject.SetActive(true);
                v.Icon.sprite = sprite;
                v.Icon.color = Color.white;
                v.Level.text = "";
                v.Picked.gameObject.SetActive(false);
                return v.Box;
            }
            if (!_slots[SkillPage].TryGetValue(key, out var s)) return null;
            s.Cover.gameObject.SetActive(false);
            s.Picked.gameObject.SetActive(false);
            s.Level.text = "";
            return s.Box;
        }

        /// <summary>
        /// Handbook capture (ItemCapture): the Stunt page with a skill picked and its special skills in the four boxes, in the
        /// order given (as the tutor lists them to a captain who has none yet), every skill box drawn as learned. Returns the
        /// window. The skill rows scroll to the picked one, as a player would.
        /// </summary>
        public RectTransform CaptureStuntPage(string skill, IList<string> stunts)
        {
            if (Window == null || _pages[0] == null) return null;
            for (int i = 0; i < 3; i++) _picked[i] = null;
            _stunt = null;
            _tab = StuntPage;
            _picked[StuntPage] = skill;
            Refresh();
            foreach (var pair in _slots[StuntPage])
            {
                var v = pair.Value;
                v.Box.gameObject.SetActive(true);
                if (v.Label != null) v.Label.SetActive(true);
                v.Cover.gameObject.SetActive(false);
                v.Picked.gameObject.SetActive(pair.Key == skill);
                v.Level.text = "";
                if (v.Name != null) v.Name.color = NameOn;
            }
            for (int k = 0; k < _stuntViews.Count; k++)
            {
                var v = _stuntViews[k];
                var sprite = k < stunts.Count ? UiData.SkillIcon(stunts[k]) : null;
                v.Stunt = null;
                v.Box.gameObject.SetActive(sprite != null);
                if (sprite == null) continue;
                v.Icon.sprite = sprite;
                v.Icon.color = Color.white;
                v.Level.text = "";
                v.Picked.gameObject.SetActive(false);
            }
            var none = Label(StuntPage, "lblUSkillInfo");
            if (none != null) none.gameObject.SetActive(false);
            var prompt = Label(StuntPage, "lblUSkill");
            if (prompt != null) prompt.text = Num("SkillTutor_USKILL", 0);
            bool low = System.Array.Exists(Slots, s => s.Key == skill && (s.Group == "SkillGroup_MAKE" || s.Group == "SkillGroup_GATHER"));
            if (_scroll != null) { _scroll.verticalNormalizedPosition = low ? 0f : 1f; PlaceThumb(); }
            return Window.transform as RectTransform;
        }

        void SetTab(int tab)
        {
            _tab = tab;
            _first = 0;
            _keys.Light(-1);
            Refresh();
        }

        protected override void OnShow()
        {
            _tab = SkillPage;
            for (int i = 0; i < 3; i++) _picked[i] = null;
            _stunt = null;
            _reset = (0, null);
            _first = 0;
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        public override void Refresh()
        {
            if (_wood) { if (Window != null) RefreshTimber(); return; }
            if (Window == null || _pages[0] == null) return;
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
            if (_resetPage != null) _resetPage.gameObject.SetActive(_tab == ResetPage);
            if (Window.Find("btnReset") is RectTransform resetTab) Interact.Select(resetTab, _tab == ResetPage);
            for (int i = 0; i < 3; i++)
            {
                if (_pages[i] != null) _pages[i].gameObject.SetActive(i == _tab);
                var tab = Window.Find(Tabs[i]);
                if (tab != null) Interact.Select(tab, i == _tab);
            }
            if (_tab == ResetPage) { RefreshResetPage(); return; }
            if (_picked[_tab] != null && _tab != SkillPage && (!levels.TryGetValue(_picked[_tab], out int lv) || lv <= 0)) _picked[_tab] = null;
            foreach (var pair in _slots[_tab])
            {
                string key = pair.Key;
                var v = pair.Value;
                bool known = levels.TryGetValue(key, out int level) && level > 0;
                bool shown = known || _tab == SkillPage;
                v.Box.gameObject.SetActive(shown);
                if (v.Label != null) v.Label.SetActive(shown);
                if (!shown) continue;
                v.Cover.gameObject.SetActive(!known);
                v.Picked.gameObject.SetActive(key == _picked[_tab]);
                v.Level.text = known ? level.ToString(CultureInfo.InvariantCulture) : "";
                if (v.Name != null) v.Name.color = known ? NameOn : NameOff;
            }
            if (_tab == SkillPage) RefreshSkillPage(levels);
            else if (_tab == StuntPage) RefreshStuntPage(points);
            else RefreshTitlePage(levels);
        }

        void RefreshSkillPage(Dictionary<string, int> levels)
        {
            var info = Label(SkillPage, "lblSkillInfo");
            if (info != null) info.text = SkillWords(levels) ?? _skillInfoDefault;
        }

        /// <summary>What the tutor can do with the picked skill; null when none is picked.</summary>
        string SkillWords(Dictionary<string, int> levels)
        {
            string key = _picked[SkillPage];
            if (key == null) return null;
            int learn = Price(_learn, key), promote = Price(_promote, key);
            int level = levels.TryGetValue(key, out int l) ? l : 0;
            string missing = learn >= 0 && level <= 0 ? MissingRequirement(key, levels) : null;
            if (missing != null) return _wood ? missing : "<color=#ff8060>" + missing + "</color>";
            if (learn >= 0) return Costs("StudySkill", UiText.Skill(key), learn);
            if (level <= 0) return UiText.Skill(key) + ": this tutor cannot teach it.";
            if (promote >= 0) return Costs("StudySkillAdv", UiText.Skill(key), promote);
            return Num("SkillTutor_SKILL", level < 31 ? 1 : 0);
        }

        void RefreshStuntPage(Dictionary<string, int> points)
        {
            string key = _picked[StuntPage];
            var stunts = new List<Stunt>();
            if (key != null) foreach (var s in _stunts) if (s.Skill == key) stunts.Add(s);
            if (_stunt != null && !stunts.Exists(s => s.Key == _stunt)) _stunt = null;
            var prompt = Label(StuntPage, "lblUSkill");
            var none = Label(StuntPage, "lblUSkillInfo");
            bool any = stunts.Count > 0;
            if (prompt != null) prompt.text = key == null || any ? Num("SkillTutor_USKILL", 0) : "";
            if (none != null)
            {
                none.gameObject.SetActive(key != null && !any);
                none.text = Num("SkillTutor_USKILL", 2);
            }
            for (int k = 0; k < _stuntViews.Count; k++)
            {
                var v = _stuntViews[k];
                v.Stunt = k < stunts.Count ? stunts[k] : null;
                v.Box.gameObject.SetActive(v.Stunt != null);
                if (v.Stunt == null) continue;
                v.Icon.sprite = UiData.SkillIcon(v.Stunt.Key) ?? UiStyle.Frame;
                // a stunt not learned yet is dimmed like a skill not learned
                v.Icon.color = v.Stunt.Level > 0 ? Color.white : new Color(0.45f, 0.45f, 0.45f);
                v.Level.text = v.Stunt.Level > 0 ? v.Stunt.Level.ToString(CultureInfo.InvariantCulture) : "";
                v.Picked.gameObject.SetActive(v.Stunt.Key == _stunt);
            }
            foreach (string name in new[] { "lblSkillPointTitle", "lblSkillPoint" })
            {
                var l = Deep(_pages[StuntPage], name);
                if (l != null) l.gameObject.SetActive(any);
            }
            var value = Label(StuntPage, "lblSkillPoint");
            if (value != null) value.text = key != null && points.TryGetValue(key, out int p) ? p.ToString(CultureInfo.InvariantCulture) : "0";
        }

        void RefreshTitlePage(Dictionary<string, int> levels)
        {
            var info = Label(TitlePage, "lblTitleInfo");
            if (info != null) info.text = TitleWords(levels) ?? _titleInfoDefault;
        }

        string TitleWords(Dictionary<string, int> levels)
        {
            string key = _picked[TitlePage];
            if (key == null) return null;
            int level = levels.TryGetValue(key, out int l) ? l : 0;
            if (!_titles.TryGetValue(key, out var next) || next.Title.Length == 0 || level < next.Level) return Num("SkillTutor_TITLE", 1);
            return Costs("StudyTitle", next.Title, next.Fee);
        }

        void Pick(string key)
        {
            _picked[_tab] = key;
            if (_tab == StuntPage) _stunt = null;
            Refresh();
        }

        // ---- actions -------------------------------------------------------------------------------------------------

        void Say(string text) => (Ui.Screen as HudScreen)?.ShowPrompt(text);

        static string NeedPick => "Click skill icon to select and operate!";

        /// <summary>Skill page: 1 learn, 2 promote, 5 demote, each after the original's question.</summary>
        void SkillAct(int kind)
        {
            string key = _picked[SkillPage];
            if (key == null) { Say(NeedPick); return; }
            string name = UiText.Skill(key);
            if (kind == 1)
            {
                int price = Price(_learn, key);
                if (price < 0) { Say(name + ": this tutor cannot teach it."); return; }
                // a requirement not met is said at once, instead of a question the server would refuse (SKILL-04)
                string missing = MissingRequirement(key, SkillLevels());
                if (missing != null) { Ui.Panel<MessageBoxPanel>().Info(missing); return; }
                Ui.Panel<MessageBoxPanel>().Ask(Costs("StudySkill", name, price), () => Client?.TutorSkill(1, key));
            }
            else if (kind == 2)
            {
                int price = Price(_promote, key);
                if (price < 0) { Say(Num("SkillTutor_SKILL", 1)); return; }
                Ui.Panel<MessageBoxPanel>().Ask(Costs("StudySkillAdv", name, price), () => Client?.TutorSkill(2, key));
            }
            else if (key == "SKILL_NAVIGATE") Say(Loc.Tr("Voyage is promoted from birth and stays so."));
            else if (!_taken.Exists(t => t.Type == "D" && t.Key == key)) Say(Loc.Tr("Only a promoted skill can be demoted."));
            else AskReset(5, key);
        }

        Stunt PickedStunt => _stunt == null ? null : _stunts.Find(s => s.Key == _stunt);

        /// <summary>Stunt page Learn (a stunt not learned yet) / Upgrade (one learned): "Skill 3 key" after the question.</summary>
        void StuntAct(bool upgrade)
        {
            var s = PickedStunt;
            if (s == null) { Say(Num("SkillTutor_USKILL", 0)); return; }
            string name = UiText.Skill(s.Key);
            if (upgrade && s.Level <= 0) { Say(name + ": learn it first."); return; }
            if (!upgrade && s.Level > 0) { Say(name + ": already learned; Upgrade raises it."); return; }
            if (s.Level >= s.Top) { Say(name + ": this tutor has no higher level of it to teach."); return; }
            Ui.Panel<MessageBoxPanel>().Ask(Costs(upgrade ? "UpgradeUSkill" : "StudyUSkill", name, s.Cost), () => Client?.TutorSkill(3, s.Key));
        }

        void Efface()
        {
            var s = PickedStunt;
            if (s == null || s.Level <= 0) { Say(Num("SkillTutor_USKILL", 0)); return; }
            if (!_taken.Exists(t => t.Type == "S" && t.Key == s.Key)) { Say(Loc.Tr("This special skill came with its skill and stays.")); return; }
            AskReset(6, s.Key);
        }

        // ---- the Reset page (server ClientSession.SkillReset) -----------------------------------------------------------

        const string All = "ALL";
        /// <summary>The name in the player's language: a line made of several pieces is in no table as a whole.</summary>
        static string Named(string key) => Loc.Tr(UiText.Skill(key));
        static readonly Color32 Info = new Color32(178, 173, 138, 255);

        void BuildResetPage(VcoWindow w)
        {
            // the fourth tab is a copy of the third, one step on
            var title = w.Find("btnTitle");
            if (title == null) return;
            var tab = (RectTransform)UnityEngine.Object.Instantiate(title.gameObject, title.parent).transform;
            tab.name = "btnReset";
            tab.anchoredPosition = title.anchoredPosition + new Vector2(60, 0);
            SetCaption(tab, "Reset");
            w.Add("btnReset", tab);
            OnClick(tab, () => SetTab(ResetPage));

            var page = UiKit.Node(w.transform, "PAGE_RESET", 0, 0, 346, 421);
            _resetPage = page;
            UiKit.Label(page, 10, 47, 326, 16, Loc.Tr("Choose what the tutor shall take back."), 12, NameOn, TextAnchor.MiddleCenter);
            _resetRows = UiKit.ScrollList(page, 4, 66, 338, 214, out _);
            Divider(page, 284);
            _resetInfo = UiKit.Label(page, 12, 290, 322, 96, "", 12, Info, TextAnchor.UpperLeft, "resetInfo", true);
            Divider(page, 388);
            Copy(w, "btnForget", page, "btnResetNow", 100, "Reset", () => { if (_reset.Kind == 0) Say(NeedPick); else AskReset(_reset.Kind, _reset.Key); });
            Copy(w, "btnBack", page, "btnResetBack", 182, null, Back);
            FillResetRows();
        }

        /// <summary>A button of the Stunt page once more on this page, so it has the same face.</summary>
        static void Copy(VcoWindow w, string from, Transform page, string name, float x, string caption, System.Action click)
        {
            var source = w.Find(from);
            if (source == null) { UiKit.Button(page, x, 392, 65, 22, Loc.Tr(caption ?? "Back"), click, name); return; }
            var button = (RectTransform)UnityEngine.Object.Instantiate(source.gameObject, page).transform;
            button.name = name;
            button.anchoredPosition = new Vector2(x, source.anchoredPosition.y);
            if (caption != null) SetCaption(button, caption);
            w.Add(name, button);
            OnClick(button, click);
        }

        /// <summary>A copied control brings none of its listeners along.</summary>
        static void OnClick(Transform control, System.Action click)
        {
            var button = control.GetComponent<Button>() ?? control.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => Audio.VcoAudio.Click("SE3018"));
            button.onClick.AddListener(() => click());
        }

        static void SetCaption(Transform button, string caption)
        {
            var text = button.GetComponentInChildren<Text>(true);
            if (text == null) return;
            text.text = Loc.Tr(caption);
            FitText.Apply(text, 54);
        }

        static void Divider(Transform page, float y) =>
            UiKit.Image(page, "divide", 2, y, 342, 1, UiStyle.White, new Color32(150, 100, 30, 255));

        void FillResetRows()
        {
            if (_resetRows == null) return;
            UiKit.Clear(_resetRows);
            _rows.Clear();
            var special = _taken.FindAll(t => t.Type == "S");
            var pools = _taken.FindAll(t => t.Type == "P");
            var promoted = _taken.FindAll(t => t.Type == "D");
            if (special.Count > 0) Header("Special skills");
            if (special.Count > 1) Line(6, All, null, Loc.Tr("All special skills"), 0);
            foreach (var slot in Slots)
            {
                var of = special.FindAll(t => t.Skill == slot.Key);
                if (of.Count == 0) continue;
                Line(6, slot.Key, VcoUi.Sprites.Draw(slot.Key + "_icon") ?? UiData.SkillIcon(slot.Key), Named(slot.Key), 0);
                foreach (var t in of) Line(6, t.Key, UiData.SkillIcon(t.Key), Named(t.Key) + "  " + t.Level, 22);
            }
            if (pools.Count > 0) Header("Profession points");
            if (pools.Count > 1) Line(7, All, null, Loc.Tr("All profession points"), 0);
            foreach (var t in pools) Line(7, t.Key, null, Loc.Tr(PoolName(t.Key)) + "  " + t.Level, 0);
            if (promoted.Count > 0) Header("Promoted skills");
            foreach (var slot in Slots)
                foreach (var t in promoted)
                    if (t.Key == slot.Key) Line(5, t.Key, VcoUi.Sprites.Draw(t.Key + "_icon") ?? UiData.SkillIcon(t.Key), Named(t.Key) + "  " + t.Level + " > " + t.Kept, 0);
            if (_rows.Count == 0) UiKit.Row(_resetRows, Loc.Tr("You have nothing to give back yet."), null, NameOff);
        }

        static string PoolName(string pool) => pool == "Sea" ? "Sea points" : pool == "Land" ? "Land points" : "Production points";

        readonly List<(int Kind, string Key, Image Mark)> _rows = new List<(int, string, Image)>();

        void Header(string english) => UiKit.Row(_resetRows, Loc.Tr(english), null, NameOn, 12, 18).alignment = TextAnchor.MiddleCenter;

        void Line(int kind, string key, Sprite icon, string name, float indent)
        {
            var text = UiKit.Row(_resetRows, name, () => { _reset = (kind, key); Refresh(); }, Color.white, 12, 22);
            var row = (RectTransform)text.transform.parent;
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset((int)indent + 26, 100, 1, 1);
            var mark = UiKit.Image(row, "mark", 0, 0, 320, 22, UiStyle.White, new Color32(200, 140, 40, 70));
            mark.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            mark.transform.SetAsFirstSibling();
            _rows.Add((kind, key, mark));
            if (icon != null)
            {
                var picture = UiKit.Image(row, "icon", indent + 3, 1, 20, 20, icon, Color.white);
                picture.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }
            long silver = Silver(kind, key);
            var price = UiKit.Label(row, 222, 0, 94, 22, silver > 0 ? "+" + UiText.Money(silver) : "", 12, new Color32(150, 210, 120, 255), TextAnchor.MiddleRight);
            price.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        }

        /// <summary>The special skills a request takes: one, all of a skill (a demotion too), or every one.</summary>
        List<Taken> Erased(int kind, string key) => _taken.FindAll(t => t.Type == "S"
            && (kind == 5 ? t.Skill == key : kind == 6 && (key == All || t.Skill == key || t.Key == key)));

        List<Taken> Pools(string key) => _taken.FindAll(t => t.Type == "P" && (key == All || t.Key == key));

        /// <summary>Silver the request brings back.</summary>
        long Silver(int kind, string key)
        {
            long sum = 0;
            foreach (var t in Erased(kind, key)) sum += t.Silver;
            if (kind == 5 && _taken.Find(t => t.Type == "D" && t.Key == key) is Taken down) sum += down.Silver;
            return sum;
        }

        void RefreshResetPage()
        {
            if (_resetInfo == null) return;
            if (!_rows.Exists(r => r.Kind == _reset.Kind && r.Key == _reset.Key)) _reset = (0, null);
            foreach (var r in _rows) r.Mark.enabled = r.Kind == _reset.Kind && r.Key == _reset.Key;
            _resetInfo.text = _reset.Kind == 0
                ? Loc.Tr("This is free, and what you paid for your lessons comes back.") + CreditHeld()
                : Consequences(_reset.Kind, _reset.Key, true);
        }

        string CreditHeld() => _taken.Find(t => t.Type == "C") is Taken c
            ? "\n" + string.Format(Loc.Tr("Lesson credit: {0} silver. It pays for special skills only."), UiText.Money(c.Credit)) : "";

        /// <summary>What the request returns and takes, a line each; the long form tells everything, the short one fits the five lines of
        /// the question box.</summary>
        string Consequences(int kind, string key, bool full)
        {
            var lines = new List<string>();
            var erased = Erased(kind, key);
            if (kind == 5 && _taken.Find(t => t.Type == "D" && t.Key == key) is Taken down)
            {
                lines.Add("<color=#ff8060>" + (down.Level > down.Kept
                    ? string.Format(Loc.Tr("{0} falls from Level {1} to Level {2}. These levels and their experience are lost."), Named(key), down.Level, down.Kept)
                    : string.Format(Loc.Tr("{0} is no longer promoted and stops at Level {1}."), Named(key), down.Kept)) + "</color>");
                if (full) lines.Add(Loc.Tr("One place for a promoted skill is free again."));
            }
            int points = 0;
            if (kind == 7) foreach (var t in Pools(key)) points += t.Level;
            else foreach (var t in erased) points += t.Level - t.Kept;
            if (points > 0 && (full || kind != 5)) lines.Add(string.Format(Loc.Tr("Points free again: {0}."), points));
            long silver = Silver(kind, key);
            if (silver > 0) lines.Add(string.Format(Loc.Tr("Silver you get back: {0}."), UiText.Money(silver)));
            long credit = 0;
            foreach (var t in erased) credit += t.Credit;
            if (credit > 0 && (full || kind != 5)) lines.Add(string.Format(Loc.Tr("Lesson credit for special skills: {0} silver."), UiText.Money(credit)));
            if (kind == 5 && _taken.Exists(t => t.Type == "D" && t.Key == key && t.Credit > 0)) lines.Add(Loc.Tr("Your next promotion is free."));
            if (kind == 7) lines.Add(Loc.Tr("The special skills of your profession bought with them are lost. Your profession stays."));
            else if (erased.Count > (full ? 6 : 1)) lines.Add(string.Format(Loc.Tr("You lose {0} special skills."), erased.Count));
            else if (erased.Count > 0) lines.Add(string.Format(Loc.Tr("You lose: {0}."), string.Join(", ", erased.ConvertAll(t => Named(t.Key) + " " + t.Level))));
            if (!full) return string.Join("\n", lines);
            foreach (var t in erased)
                if (_stunts.Find(s => s.Key == t.Key) is Stunt here && here.Top < t.Level)
                {
                    lines.Add("<color=#ffd070>" + string.Format(Loc.Tr("This tutor teaches special skills only up to Level {0}."), here.Top) + "</color>");
                    break;
                }
            if (erased.Exists(t => t.Kept > 0)) lines.Add(Loc.Tr("What came with a gathering skill stays at Level 1."));
            return string.Join("\n", lines);
        }

        /// <summary>The one question before a reset, with what comes back and what is lost.</summary>
        void AskReset(int kind, string key)
        {
            string what = kind == 5 ? string.Format(Loc.Tr("Demote {0}?"), Named(key))
                : kind == 7 ? Loc.Tr(key == All ? "Take back all profession points?" : key == "Sea" ? "Take back the sea points?" : key == "Land" ? "Take back the land points?" : "Take back the production points?")
                : key == All ? Loc.Tr("Erase all special skills?")
                : string.Format(Loc.Tr(_taken.Exists(t => t.Skill == key)
                    ? "Erase all special skills of {0}?"
                    : "Erase {0}?"), Named(key));
            Ui.Panel<MessageBoxPanel>().Ask(what + "\n" + Consequences(kind, key, false), () => Client?.TutorSkill(kind, key), null, this);
        }

        /// <summary>Back: the tutor gives way to the NPC's menu again (the dialogue it replaced).</summary>
        void Back()
        {
            int npc = Ui.Panel<NpcDialogPanel>().NpcId;
            Hide();
            if (npc != 0) Client?.Interact(npc);
        }

        void ApplyTitle()
        {
            string key = _picked[TitlePage];
            if (key == null) { Say(NeedPick); return; }
            if (!_titles.TryGetValue(key, out var next) || next.Title.Length == 0) { Say(Num("SkillTutor_TITLE", 1)); return; }
            // the info line above is already the question ("Applying for the [Merchant] title costs [3500] silvers. Do you want to apply?")
            Client?.TutorSkill(4, key);
        }

        // ---- texts ---------------------------------------------------------------------------------------------------

        static int Price(List<(string Key, int Price)> list, string key)
        {
            foreach (var (k, p) in list) if (k == key) return p;
            return -1;
        }

        static string Readable(string s) => UiText.Readable(s ?? "").Trim();

        /// <summary>numtostring.ini [section] line i, spaces restored.</summary>
        static string Num(string section, int i) =>
            Readable(UiText.IniOf("numtostring.ini")?.Get(section, i.ToString(CultureInfo.InvariantCulture)) ?? "");

        /// <summary>formatstring.ini [section] fmt with its numbered slots filled in; the English file's lost spaces put back.</summary>
        static string Fmt(string section, params string[] args)
        {
            string f = UiText.IniOf("formatstring.ini")?.Get(section, "fmt")?.Trim();
            if (string.IsNullOrEmpty(f)) return string.Join(" ", args);
            var parts = Regex.Split(f, @"\$\{(\d+)\}");
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i % 2 == 1)
                {
                    int n = int.Parse(parts[i], CultureInfo.InvariantCulture);
                    sb.Append(n < args.Length ? args[n] : "");
                    continue;
                }
                string piece = Readable(parts[i]);
                piece = Regex.Replace(piece, @"(\w)\[$", "$1 [");
                piece = Regex.Replace(piece, @"^\]\s*(\w)", "] $1");
                if (i > 0 && piece.Length > 0 && char.IsLetter(piece[0])) piece = " " + piece;
                if (i + 1 < parts.Length && piece.Length > 0 && char.IsLetter(piece[piece.Length - 1])) piece += " ";
                sb.Append(piece);
            }
            return sb.ToString();
        }

        static Dictionary<string, int> SkillLevels()
        {
            var levels = new Dictionary<string, int>();
            var t = UiData.Table("Skill");
            if (t != null) foreach (var row in t.Rows) levels[UiData.Cell(row, t, "Name")] = UiData.CellInt(row, t, "Level");
            return levels;
        }

        static readonly string[] BattleSkills = { "SKILL_HAND", "SKILL_FALCHION", "SKILL_SWORD", "SKILL_AXE", "SKILL_SHOT" };

        /// <summary>What the lesson builds on and the player lacks (server laSkillNeed), null when nothing blocks it.</summary>
        string MissingRequirement(string key, Dictionary<string, int> levels)
        {
            if (!_needs.TryGetValue(key, out var need) || need.Level <= 0) return null;
            if (need.Skill == "*")
            {
                foreach (string s in BattleSkills) if (levels.TryGetValue(s, out int l) && l >= need.Level) return null;
                return string.Format(Loc.Tr("{0} needs a battle skill at Level {1} first."), Named(key), need.Level);
            }
            int have = levels.TryGetValue(need.Skill, out int lv) ? lv : 0;
            return have >= need.Level ? null
                : string.Format(Loc.Tr("{0} needs {1} Level {2} first (yours: {3})."), Named(key), Named(need.Skill), need.Level, have);
        }

        string SkillTip(string key)
        {
            var t = UiData.Table("Skill");
            int level = 0;
            if (t != null) foreach (var row in t.Rows) if (UiData.Cell(row, t, "Name") == key) level = UiData.CellInt(row, t, "Level");
            // name, level and the 0.70 Suspend.ini description of the skill (SKILL-03)
            string tip = SuspendTips.Skill(key, level);
            if (_tab == SkillPage && level <= 0 && Price(_learn, key) is int learn && learn >= 0)
            {
                tip += "\n" + string.Format(Loc.Tr("Learning costs {0} silver."), UiText.Money(learn));
                string missing = MissingRequirement(key, SkillLevels());
                if (missing != null) tip += "\n<color=#ff8060>" + missing + "</color>";
                else if (_needs.TryGetValue(key, out var need) && need.Level > 0)
                    tip += "\n" + (need.Skill == "*" ? string.Format(Loc.Tr("Needs a battle skill at Level {0}."), need.Level) : string.Format(Loc.Tr("Needs {0} Level {1}."), Named(need.Skill), need.Level));
            }
            if (_tab == TitlePage && _titles.TryGetValue(key, out var next) && next.Title.Length > 0)
                tip += "\n" + string.Format(Loc.Tr("Next title: [{0}] at Level {1}, {2} silver."), next.Title, next.Level, UiText.Money(next.Fee));
            return tip;
        }

        static string StuntTip(Stunt s)
        {
            // the 0.70 text with what this level and the next do (SKILL-03)
            string tip = SuspendTips.Special(s.Key, s.Level, s.Top);
            if (s.Level < s.Top)
                tip += "\n" + string.Format(Loc.Tr(s.Level > 0 ? "Upgrading costs {0} silver and 1 stunt point; it needs {1} Level {2}."
                    : "Learning costs {0} silver and 1 stunt point; it needs {1} Level {2}."), UiText.Money(s.Cost), Named(s.Skill), s.Needs);
            return tip;
        }
    }
}

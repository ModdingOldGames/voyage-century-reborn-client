using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using OpenVCO.Client;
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
    /// stunt, 4 apply for a title, 5 demote, 6 efface a stunt).
    /// Skill page: every skill, the ones not learned under the imagebox_skill cover (DislabeColor 200,0,0,0) with a grey
    /// name, Learn / Promote / Demote. Stunt and Title pages: only learned skills, in the same places; the Stunt page
    /// scrolls the groups above its divider (uskill_scrollbar) and lists the picked skill's stunts in imgUSkill1-4 with
    /// "Stunt Point". Texts: the 0.70 formatstring.ini / numtostring.ini [SkillTutor_*] lines, cut with ".." in their
    /// labels like the original, the whole line on hover.
    /// </summary>
    public sealed class SkillTutorPanel : UiPanel, IUiInit
    {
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

        const int SkillPage = 0, StuntPage = 1, TitlePage = 2;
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
            Refresh();
        }

        protected override void OnShow()
        {
            _tab = SkillPage;
            for (int i = 0; i < 3; i++) _picked[i] = null;
            _stunt = null;
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        public override void Refresh()
        {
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
            for (int i = 0; i < 3; i++)
            {
                if (_pages[i] != null) _pages[i].gameObject.SetActive(i == _tab);
                var tab = Window.Find(Tabs[i]);
                if (tab != null) Interact.Select(tab, i == _tab);
            }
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
            if (info == null) return;
            string key = _picked[SkillPage];
            if (key == null) { info.text = _skillInfoDefault; return; }
            int learn = Price(_learn, key), promote = Price(_promote, key);
            int level = levels.TryGetValue(key, out int l) ? l : 0;
            string missing = learn >= 0 && level <= 0 ? MissingRequirement(key, levels) : null;
            if (missing != null) info.text = "<color=#ff8060>" + missing + "</color>";
            else if (learn >= 0) info.text = Fmt("StudySkill", UiText.Skill(key), learn.ToString(CultureInfo.InvariantCulture));
            else if (level <= 0) info.text = UiText.Skill(key) + ": this tutor cannot teach it.";
            else if (promote >= 0) info.text = Fmt("StudySkillAdv", UiText.Skill(key), promote.ToString(CultureInfo.InvariantCulture));
            else if (level < 31) info.text = Num("SkillTutor_SKILL", 1);
            else info.text = Num("SkillTutor_SKILL", 0);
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
            if (info == null) return;
            string key = _picked[TitlePage];
            if (key == null) { info.text = _titleInfoDefault; return; }
            int level = levels.TryGetValue(key, out int l) ? l : 0;
            if (!_titles.TryGetValue(key, out var next) || next.Title.Length == 0 || level < next.Level) info.text = Num("SkillTutor_TITLE", 1);
            else info.text = Fmt("StudyTitle", next.Title, next.Fee.ToString(CultureInfo.InvariantCulture));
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
                Ui.Panel<MessageBoxPanel>().Ask(Fmt("StudySkill", name, price.ToString(CultureInfo.InvariantCulture)), () => Client?.TutorSkill(1, key));
            }
            else if (kind == 2)
            {
                int price = Price(_promote, key);
                if (price < 0) { Say(Num("SkillTutor_SKILL", 1)); return; }
                Ui.Panel<MessageBoxPanel>().Ask(Fmt("StudySkillAdv", name, price.ToString(CultureInfo.InvariantCulture)), () => Client?.TutorSkill(2, key));
            }
            else Ui.Panel<MessageBoxPanel>().Ask(Fmt("LetheSkill", name), () => Client?.TutorSkill(5, key));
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
            Ui.Panel<MessageBoxPanel>().Ask(Fmt(upgrade ? "UpgradeUSkill" : "StudyUSkill", name, s.Cost.ToString(CultureInfo.InvariantCulture)), () => Client?.TutorSkill(3, s.Key));
        }

        void Efface()
        {
            var s = PickedStunt;
            if (s == null || s.Level <= 0) { Say(Num("SkillTutor_USKILL", 0)); return; }
            string key = s.Key;
            Ui.Panel<MessageBoxPanel>().Ask(Fmt("LetheUSkill", UiText.Skill(key)), () => Client?.TutorSkill(6, key));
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
                return UiText.Skill(key) + " needs a battle skill at Level " + need.Level + " first.";
            }
            int have = levels.TryGetValue(need.Skill, out int lv) ? lv : 0;
            return have >= need.Level ? null
                : UiText.Skill(key) + " needs " + UiText.Skill(need.Skill) + " Level " + need.Level + " first (yours: " + have + ").";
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
                tip += "\nLearning costs " + UiText.Money(learn) + " silver.";
                string missing = MissingRequirement(key, SkillLevels());
                if (missing != null) tip += "\n<color=#ff8060>" + missing + "</color>";
                else if (_needs.TryGetValue(key, out var need) && need.Level > 0)
                    tip += "\nNeeds " + (need.Skill == "*" ? "a battle skill" : UiText.Skill(need.Skill)) + " Level " + need.Level + ".";
            }
            if (_tab == TitlePage && _titles.TryGetValue(key, out var next) && next.Title.Length > 0)
                tip += "\nNext title: [" + next.Title + "] at Level " + next.Level + ", " + UiText.Money(next.Fee) + " silver.";
            return tip;
        }

        static string StuntTip(Stunt s)
        {
            // the 0.70 text with what this level and the next do (SKILL-03)
            string tip = SuspendTips.Special(s.Key, s.Level, s.Top);
            if (s.Level < s.Top)
                tip += "\n" + (s.Level > 0 ? "Upgrading" : "Learning") + " costs " + UiText.Money(s.Cost) + " silver and 1 stunt point; it needs "
                       + UiText.Skill(s.Skill) + " Level " + s.Needs + ".";
            return tip;
        }
    }
}

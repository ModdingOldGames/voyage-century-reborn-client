using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 Interact window (Ctrl+X, the wheel's interaction button): DlgConsortia.xml, 349 x 511 at (675, 114) docked
    /// right / bottom (tamode 192), title art Other_00000251_Other_00000432, six top tabs (RadioButton/Consortia 61 x 19 at
    /// 10 + 55 i, 47: Make Team / Guild / Friend-making / Special / Merchant Alliance / Fleet) over page0..page5.
    /// Each page is its own panel in the right-hand column (the slot rule keeps one open), each with a private copy of the
    /// XML window so the pages keep their own state; a tab click opens that page's panel.
    /// </summary>
    public static class Interact
    {
        public const string Xml = "dlgConsortia";
        /// <summary>RadioButton/Consortia_TMList, Consortia_Friend caption colour (255,232,191,32).</summary>
        public static readonly Color32 Gold = new Color32(232, 191, 32, 255);

        /// <summary>Builds one copy of DlgConsortia.xml showing page <paramref name="page"/> with that tab pressed.</summary>
        public static VcoWindow Build(GameUi ui, string alias, int page)
        {
            UiElement root = null;
            try { root = VcoUi.Library.Open(Xml); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (root == null) return null;
            var w = VcoUiBuilder.BuildWindow(root, alias, (RectTransform)VcoUi.Canvas.transform, VcoUi.Library, VcoUi.Sprites);
            VcoUi.Adopt(alias, w);
            var t = w.transform;
            for (int i = 0; i < 6; i++)
            {
                var p = t.Find("page" + i);
                if (p != null) p.gameObject.SetActive(i == page);
            }
            for (int i = 0; i < 6; i++)
            {
                int tab = i;
                var b = t.Find("option" + i);
                if (b == null) continue;
                Select(b, i == page);
                var button = b.GetComponent<Button>();
                if (button != null) button.onClick.AddListener(() => { if (tab != page) Open(ui, tab); });
            }
            // the affairs close button (same corner as btnQuit) only shows on the guild affairs sub-pages
            var affair = t.Find("btnCloseAffair");
            if (affair != null) affair.gameObject.SetActive(false);
            return w;
        }

        public static void Open(GameUi ui, int tab)
        {
            switch (tab)
            {
                case 0: ui.Panel<PartyPanel>().Show(); break;
                case 1: ui.Panel<GuildPanel>().Show(); break;
                case 2: ui.Panel<FriendsPanel>().Show(); break;
                case 3: ui.Panel<SpecialPanel>().Show(); break;
                default: (ui.Screen as HudScreen)?.ShowPrompt(tab == 4 ? "Merchant Alliance: not kept by this server yet." : "Fleet: not kept by this server yet."); break;
            }
        }

        /// <summary>A radio button's pressed look (its draw_mousedown art) on or off.</summary>
        public static void Select(Transform t, bool on)
        {
            if (t == null) return;
            var img = t.GetComponent<Image>();
            if (img == null) return;
            var face = t.GetComponent<RadioFace>();
            if (face == null)
            {
                face = t.gameObject.AddComponent<RadioFace>();
                var b = t.GetComponent<Button>();
                face.Off = img.sprite;
                face.On = b != null && b.spriteState.pressedSprite != null ? b.spriteState.pressedSprite : img.sprite;
            }
            img.sprite = on ? face.On : face.Off;
        }

        sealed class RadioFace : MonoBehaviour { public Sprite Off, On; }

        /// <summary>The caption of a control (its own text, or a centred ST12 label made for it).</summary>
        public static Text Caption(Transform t, string text, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, float inset = 0)
        {
            if (t == null) return null;
            var c = t.Find("caption");
            Text label = c != null ? c.GetComponent<Text>() : null;
            if (label == null)
            {
                var rt = UiKit.Stretch(t, "caption", inset, 0, inset, 0);
                label = UiKit.Text(rt.gameObject, "", 12, color, anchor);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            label.color = color;
            label.alignment = anchor;
            label.text = text ?? "";
            return label;
        }

        /// <summary>Label text by path (the XML label's own Text).</summary>
        public static void Set(Transform root, string path, string text)
        {
            var t = root != null ? root.Find(path) : null;
            var label = t != null ? t.GetComponentInChildren<Text>(true) : null;
            if (label != null) label.text = text ?? "";
        }

        /// <summary>A click on a decoded control found by path (names repeat across the pages, so paths, not names).</summary>
        public static void Click(Transform root, string path, System.Action a)
        {
            var t = root != null ? root.Find(path) : null;
            var b = t != null ? t.GetComponent<Button>() : null;
            if (b != null) b.onClick.AddListener(() => a());
        }

        /// <summary>A transparent click area over a row picture (the decoded pictures do not take clicks).</summary>
        public static Button Hit(Transform t, System.Action a, System.Action twice = null)
        {
            if (t == null) return null;
            var img = t.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            else
            {
                img = t.gameObject.AddComponent<Image>();
                img.sprite = UiStyle.White;
                img.color = new Color(0, 0, 0, 0);
            }
            var b = t.GetComponent<Button>() ?? t.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            float last = -1;
            b.onClick.AddListener(() =>
            {
                if (twice != null && Time.unscaledTime - last < 0.35f) { last = -1; twice(); return; }
                last = Time.unscaledTime;
                a();
            });
            return b;
        }

        /// <summary>A combo box shown as its read-only face with one value (the drop list stays closed).</summary>
        public static void Combo(Transform combo, string value)
        {
            if (combo == null) return;
            var list = combo.Find("listbox");
            if (list != null) list.gameObject.SetActive(false);
            var input = combo.GetComponentInChildren<InputField>(true);
            if (input != null)
            {
                input.text = value;
                input.interactable = false;
                if (input.textComponent != null) input.textComponent.color = new Color32(178, 173, 138, 255);
            }
        }
    }

    /// <summary>
    /// Interact > Make Team (page0): ten member slots rbTMList0-9 (RadioButton/Consortia_TMList 145 x 26 at 51, 96 + 35 i,
    /// gold names), the selected member's photo box, "Navigate mode" (Pilotage) and "Collect mode" (Normal) combos, and
    /// Leave / Invite / Upgrade / Dismiss along the bottom (y 486). Members come from the Team table.
    /// </summary>
    public sealed class PartyPanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        string _selected;
        readonly List<string> _names = new List<string>();

        // a team shows as member frames on the HUD; this page refreshes when open (the original never popped it up)
        readonly List<int> _memberIds = new List<int>();
        Button _mode, _loot, _role, _aid, _summon, _assign;
        int SelectedId => _names.IndexOf(_selected) is int index && index >= 0 ? _memberIds[index] : 0;
        bool Leader => _names.Count > 1 && _names[0] == Client?.World.Self.Name;

        public void Init() => Ui.Table += t => { if (t.Name == "Team" && IsOpen) Refresh(); };

        void NextRole()
        {
            if (_selected == null || !Ui.Party.TryGetValue(SelectedId, out var mate)) return;
            string role = mate.Role == "Medic" ? "Guard" : mate.Role == "Guard" ? "Attack" : "Medic";
            Client?.Command("TeamRole " + _selected + " " + role);
        }

        static void SetButton(Button button, string caption, bool enabled)
        {
            button.interactable = enabled;
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null) text.text = caption;
        }

        protected override VcoWindow Build()
        {
            var w = Interact.Build(Ui, "dlgConsortia#team", 0);
            if (w == null) return UiKit.Panel("teamPanel", "Interact", 349, 511, 675, 114);
            var p = w.transform.Find("page0");
            p.Find("comboBox_TMType")?.gameObject.SetActive(false);
            p.Find("comboBox_CollectGoods")?.gameObject.SetActive(false);
            // Both anonymous header sprites resolve to "Pickup Mode" in the English data.
            foreach (RectTransform child in p)
                if (Mathf.Approximately(child.anchoredPosition.x, 230) && child.GetComponent<Image>() != null)
                    child.gameObject.SetActive(false);
            UiKit.Label(p, 214, 205, 110, 21, "Sailing", 14, Interact.Gold, TextAnchor.MiddleCenter);
            UiKit.Label(p, 214, 274, 110, 21, "Loot distribution", 14, Interact.Gold, TextAnchor.MiddleCenter);
            _mode = UiKit.Button(p, 214, 231, 110, 23, "Pilotage",
                () => Client?.Command("ChangeTeamOceanMode " + (1 - Ui.SailingMode)), "sailingMode");
            _loot = UiKit.Button(p, 214, 300, 110, 23, "Killer",
                () => Client?.Command("TeamLoot " + ((Ui.LootMode + 1) % 3)), "lootMode");
            _assign = UiKit.Button(p, 214, 328, 110, 23, "Give to selected",
                () => Client?.Command("TeamLoot 3 " + _selected), "assignLoot");
            _role = UiKit.Button(p, 214, 360, 110, 23, "Bot role", NextRole, "botRole");
            _aid = UiKit.Button(p, 214, 389, 110, 23, "First aid kit",
                () => Client?.Command("TeamAid " + SelectedId), "aid");
            _summon = UiKit.Button(p, 214, 418, 110, 23, "Summon bots",
                () => Client?.SayOn(OpenVCO.Protocol.ChatChannel.Team, "all summon"), "summonBots");
            for (int i = 0; i < 10; i++)
            {
                int slot = i;
                Interact.Click(p, "rbTMList" + i, () =>
                {
                    _selected = slot < _names.Count ? _names[slot] : null;
                    if (_selected != null && Ui.Party.TryGetValue(SelectedId, out var mate) && mate.Here) Ui.PickTeammate(SelectedId);
                    Refresh();
                });
            }
            var c = (System.Func<GameClient>)(() => Client);
            Interact.Click(p, "btnFallOut", () => c()?.LeaveTeam());
            Interact.Click(p, "btnRequestTeam", () => Ui.Panel<RequestTeamPanel>().Ask(n => c()?.InviteToTeam(n)));
            Interact.Click(p, "btnAdvance", () =>
            {
                if (Leader && _selected != null && _selected != _names[0]) Client?.Command("ChangeCaptain " + _selected);
            });
            Interact.Click(p, "btnKickOut", () => { if (_selected != null) c()?.KickFromTeam(_selected); });
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var p = Window.transform.Find("page0");
            if (p == null) return;
            _names.Clear();
            _memberIds.Clear();
            var t = UiData.Table("Team");
            if (t != null)
                foreach (var row in t.Rows)
                {
                    string name = UiData.Cell(row, t, "Name");
                    if (!string.IsNullOrEmpty(name)) { _names.Add(name); _memberIds.Add(GameUi.TeamId(row, t)); }
                }
            if (_selected != null && !_names.Contains(_selected)) _selected = null;
            Ui.Party.TryGetValue(SelectedId, out var selected);
            string loot = Ui.LootMode == 1 ? "Leader" : Ui.LootMode == 2 ? "Round robin"
                : Ui.LootMode == 3 && _memberIds.Contains(Ui.LootRecipient) ? _names[_memberIds.IndexOf(Ui.LootRecipient)] : "Killer";
            SetButton(_mode, Ui.SailingMode == 0 ? "Pilotage" : "Free sailing", Leader);
            SetButton(_loot, _names.Count > 1 ? loot : "Killer", Leader);
            SetButton(_assign, "Give to selected", Leader && _selected != null);
            SetButton(_role, selected?.Role ?? "Bot role", Leader && selected != null && selected.Role != "Player");
            SetButton(_aid, "Use cabinet", selected != null && selected.Here);
            SetButton(_summon, "Summon bots", Leader);
            var portrait = p.Find("image_photo")?.GetComponent<Image>();
            if (portrait != null && t != null && _selected != null)
            {
                var image = VcoUi.Sprites.Icon(UiData.CellInt(t.Rows[_names.IndexOf(_selected)], t, "Photo"));
                if (image != null) portrait.sprite = image;
            }
            if (portrait != null) portrait.enabled = _selected != null;
            for (int i = 0; i < 10; i++)
            {
                var slot = p.Find("rbTMList" + i);
                string name = i < _names.Count ? _names[i] : "";
                string label = i == 0 && name.Length > 0 ? "* " + name : name;
                if (name.Length > 0 && Ui.Party.TryGetValue(_memberIds[i], out var m) && m.Role != "Player") label += "  " + m.Role;
                Interact.Caption(slot, label, Interact.Gold);
                Interact.Select(slot, name.Length > 0 && name == _selected);
            }
        }
    }

    /// <summary>
    /// Interact > Friend-making (page2): "Name List" with the count, Hail-fellow / Blacklist tabs (RadioButton/
    /// Consortia_Friend), ten name rows (99 x 33 backs at 22, 108 + 35 i) with the select bar Other_00000701, Join / Delete,
    /// and on the right the selected player's photo and Name / Nationality / Rank of nobility / Total Skill Level /
    /// Profession / Level (GetPlayerInfo answer UpdatePlayerInfo). A double click whispers (OpenVCO).
    /// </summary>
    public sealed class FriendsPanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        public static readonly Color32 Online = new Color32(0, 255, 0, 255), Offline = new Color32(128, 128, 128, 255);
        const string DeedsRow = "wndObjInfo6";
        bool _black;
        int _top;
        string _selected;
        readonly List<(string Name, bool Online)> _rows = new List<(string, bool)>();
        bool _dirty, _online;
        Image _photo;

        public void Init()
        {
            // The server clears and refills the roster in separate messages.
            Ui.Table += t => { if (IsOpen && (t.Name == "Friends" || t.Name == "Blacklist")) _dirty = true; };
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb != "UpdatePlayerInfo" || !IsOpen || _black || !_online
                    || !string.Equals(_selected, cmd.Word(0), System.StringComparison.OrdinalIgnoreCase)) return;
                var p = Window.transform.Find("page2");
                if (_photo != null)
                {
                    _photo.sprite = cmd.Int(1) > 0 ? VcoUi.Sprites.Icon(cmd.Int(1)) : null;
                    _photo.enabled = _photo.sprite != null;
                }
                Interact.Set(p, "wndObjInfo0/lblObjInfo0", cmd.Word(0));
                Interact.Set(p, "wndObjInfo1/lblObjInfo1", cmd.Word(4));
                Interact.Set(p, "wndObjInfo2/lblObjInfo2", UiText.Get(cmd.Word(2)));
                Interact.Set(p, "wndObjInfo3/lblObjInfo3", cmd.Word(3));
                // "Empery Guardian / Imperial Guardian": one of the two names is enough for the narrow field
                Interact.Set(p, "wndObjInfo4/lblObjWork", UiText.Get(cmd.Word(5)).Split(new[] { " / " }, System.StringSplitOptions.None)[0]);
                Interact.Set(p, "wndObjInfo5/lblObjLevel", cmd.Int(6) > 0 ? cmd.Word(6) : "");
                Interact.Set(p, DeedsRow + "/lblObjLevel", cmd.Words.Length > 7 ? cmd.Word(7) : "");
                var info = p != null ? p.Find("lblInfo") : null;
                if (info != null) info.gameObject.SetActive(false);
            };
        }

        protected override VcoWindow Build()
        {
            var w = Interact.Build(Ui, "dlgConsortia#friends", 2);
            if (w == null) return UiKit.Panel("friendsPanel", "Interact", 349, 511, 675, 114);
            var p = w.transform.Find("page2");
            // Keep the original frame and fit the captain's face inside its gold border.
            var frame = p.Find("Member_Photo");
            if (frame != null)
            {
                _photo = UiKit.Image(frame, "portrait", 2, 2, 52, 52, null, Color.white);
                _photo.enabled = false;
            }
            // Long profession names need two lines. Give the rank and total their own space too.
            for (int i = 2; i <= 4; i++)
            {
                var row = p.Find("wndObjInfo" + i);
                var value = row?.Find(i == 4 ? "lblObjWork" : "lblObjInfo" + i);
                if (value == null) continue;
                foreach (var label in row.GetComponentsInChildren<Text>(true))
                {
                    bool data = label.transform.IsChildOf(value);
                    if (!data) label.text = i == 2 ? "Noble rank" : i == 3 ? "Total skills" : "Profession";
                    var rt = (RectTransform)label.transform.parent;
                    rt.anchoredPosition = new Vector2(data ? 78 : 8, -1);
                    rt.sizeDelta = new Vector2(data ? 70 : 66, 31);
                    label.alignment = TextAnchor.MiddleLeft;
                    label.horizontalOverflow = HorizontalWrapMode.Wrap;
                }
            }
            // OpenVCO: the captain's achievements, one row more under the level
            var last = p.Find("wndObjInfo5") as RectTransform;
            if (last != null && p.Find("wndObjInfo4") is RectTransform above)
            {
                var row = (RectTransform)UnityEngine.Object.Instantiate(last.gameObject, p).transform;
                row.name = DeedsRow;
                row.anchoredPosition = last.anchoredPosition + (last.anchoredPosition - above.anchoredPosition);
                var value = row.Find("lblObjLevel");
                foreach (var label in row.GetComponentsInChildren<Text>(true))
                    if (value == null || !label.transform.IsChildOf(value)) label.text = "Achievements";
            }
            Interact.Click(p, "rbOption0", () => { _black = false; _top = 0; _selected = null; Refresh(); });
            Interact.Click(p, "rbOption1", () => { _black = true; _top = 0; _selected = null; Refresh(); });
            Interact.Click(p, "btnAddChat", () => Ui.Panel<MessageBoxPanel>().Prompt(_black ? "Add to the blacklist:" : "Add a friend:", "", n => { if (n.Trim().Length > 0) Client?.AddFriend(n.Trim(), _black); }));
            Interact.Click(p, "btnDelChat", () => { if (_selected != null) { string n = _selected; bool b = _black; Ui.Panel<MessageBoxPanel>().Ask("Remove " + n + "?", () => Client?.RemoveFriend(n, b)); } });
            foreach (var list in new[] { "mulList_Friend", "mulList_Black" })
            {
                Interact.Click(p, list + "/scrollbar/btn_sub", () => { _top = Mathf.Max(0, _top - 1); Refresh(); });
                Interact.Click(p, list + "/scrollbar/btn_add", () => { _top = Mathf.Max(0, Mathf.Min(_top + 1, _rows.Count - 10)); Refresh(); });
                var l = p.Find(list);
                if (l != null) { var img = l.GetComponent<Image>(); if (img != null) img.raycastTarget = false; }
            }
            for (int i = 0; i < 10; i++)
            {
                int slot = i;
                Interact.Hit(p.Find("mulList_back" + i), () => Pick(slot), () => Whisper(slot));
            }
            // no player picked yet: the info rows stay empty and the offline note hidden
            var info = p.Find("lblInfo");
            if (info != null)
            {
                var note = info.GetComponentInChildren<Text>(true);
                if (note != null) note.text = "This friend is offline.";
                // the achievements row stands where the note was: it moves up between the portrait and the name
                if (info is RectTransform spot && p.Find("wndObjInfo0") is RectTransform first)
                    spot.anchoredPosition = new Vector2(spot.anchoredPosition.x, first.anchoredPosition.y + 30);
                info.gameObject.SetActive(false);
            }
            return w;
        }

        /// <summary>The profile block of any player in the world, friend or not (a click on the target window's portrait):
        /// the same GetPlayerInfo answer the 0.70 page shows for a friend, so a playerbot's profession and level can be read
        /// too (Soldier96 BOTS-01). The 0.70 target window itself prints only the name.</summary>
        public void Inspect(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            Show();
            if (Window == null) return;
            if (_black) { _black = false; Refresh(); }
            _inspected = name;
            _selected = name;
            ShowProfile(true);
            Refresh();
        }

        string _inspected;

        /// <summary>The name shown in the profile block (QA).</summary>
        public string Profile => IsOpen ? _selected : null;

        void Pick(int slot)
        {
            int i = _top + slot;
            if (i >= _rows.Count) return;
            _inspected = null;
            _selected = _rows[i].Name;
            ShowProfile(_rows[i].Online);
            Refresh();
        }

        void ShowProfile(bool online)
        {
            _online = online;
            if (_photo != null) { _photo.enabled = false; _photo.sprite = null; }
            var p = Window.transform.Find("page2");
            Interact.Set(p, "wndObjInfo0/lblObjInfo0", _selected);
            foreach (var k in new[] { "wndObjInfo1/lblObjInfo1", "wndObjInfo2/lblObjInfo2", "wndObjInfo3/lblObjInfo3", "wndObjInfo4/lblObjWork", "wndObjInfo5/lblObjLevel", DeedsRow + "/lblObjLevel" }) Interact.Set(p, k, "");
            var info = p.Find("lblInfo");
            if (info != null) info.gameObject.SetActive(!_black && _selected != null && !online);
            if (online) Client?.RequestPlayerInfo(_selected);
        }

        public override void Tick()
        {
            if (_dirty) Refresh();
        }

        protected override void OnHide()
        {
            _selected = null;
            _inspected = null;
            _online = false;
        }

        void Whisper(int slot)
        {
            int i = _top + slot;
            if (i < _rows.Count) (Ui.Screen as HudScreen)?.StartWhisper(_rows[i].Name);
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var p = Window.transform.Find("page2");
            if (p == null) return;
            Interact.Select(p.Find("rbOption0"), !_black);
            Interact.Select(p.Find("rbOption1"), _black);
            var lf = p.Find("mulList_Friend"); if (lf != null) lf.gameObject.SetActive(!_black);
            var lb = p.Find("mulList_Black"); if (lb != null) lb.gameObject.SetActive(_black);
            _rows.Clear();
            var t = UiData.Table(_black ? "Blacklist" : "Friends");
            if (t != null)
                foreach (var row in t.Rows)
                {
                    // Friends is a bit field: online=1, listed=2, blocked=4.
                    int state = UiData.CellInt(row, t, "State");
                    if (_black || (state & 2) != 0)
                        _rows.Add((UiData.Cell(row, t, "Name"), !_black && (state & 1) != 0));
                }
            _dirty = false;
            int picked = _selected == null ? -1 : _rows.FindIndex(row => row.Name == _selected);
            if (picked < 0 && _selected != null && _selected == _inspected) { }
            else if (picked < 0) { _selected = null; ShowProfile(false); }
            else if (_rows[picked].Online != _online) ShowProfile(_rows[picked].Online);
            _top = Mathf.Clamp(_top, 0, Mathf.Max(0, _rows.Count - 10));
            int online = 0;
            foreach (var r in _rows) if (r.Online) online++;
            Interact.Set(p, "lblFriendNum", _black ? _rows.Count.ToString() : online + "/" + _rows.Count);
            int selectedRow = -1;
            for (int i = 0; i < 10; i++)
            {
                int k = _top + i;
                var back = p.Find("mulList_back" + i);
                string name = k < _rows.Count ? _rows[k].Name : "";
                bool on = k < _rows.Count && (_black || _rows[k].Online);
                // MultiListBox/Consortia_FriendMemberList viewrect 16,12 in the list at 10,106: names left-aligned 4 px into
                // the 99 x 33 back; online friends green (1.21 capture 63-social/27: 0,255,0), offline grey
                Interact.Caption(back, name, _black ? (Color)UiStyle.TextDim : on ? (Color)Online : (Color)Offline, TextAnchor.MiddleLeft, 4);
                if (name.Length > 0 && name == _selected) selectedRow = i;
            }
            foreach (var bar in new[] { "wndSelectBar_Friend", "wndSelectBar_Black" })
            {
                var b = p.Find(bar) as RectTransform;
                if (b == null) continue;
                bool mine = (bar == "wndSelectBar_Black") == _black;
                b.gameObject.SetActive(mine && selectedRow >= 0);
                if (selectedRow >= 0) b.anchoredPosition = new Vector2(23, -(110 + 35 * selectedRow));
                b.SetAsLastSibling();
            }
        }
    }

    /// <summary>Interact > Special (page3): 0.70's list of masters and apprentices (DlgConsortia.xml "name (honor points) /
    /// position / relationship"; its English "Title" means the name, the captain's own titles are chosen on the Society tab).
    /// This game has no masters and apprentices, so the rows stay empty and the buttons only answer.</summary>
    public sealed class SpecialPanel : UiPanel
    {
        public override bool RightSlot => true;

        protected override VcoWindow Build()
        {
            var w = Interact.Build(Ui, "dlgConsortia#special", 3);
            if (w == null) return UiKit.Panel("specialPanel", "Interact", 349, 511, 675, 114);
            var p = w.transform.Find("page3");
            foreach (var b in new[] { "btnPrivateChat", "btnTeam", "btnRelease" })
                Interact.Click(p, b, () => (Ui.Screen as HudScreen)?.ShowPrompt("This page lists masters and apprentices, which this game does not have. Your own title is chosen in the character window, Society tab."));
            return w;
        }
    }

    /// <summary>
    /// Interact > Guild (page1, LogicTAB over its own page0-3 with the Guild / Members / Affairs / Military tabs at
    /// 10 + 61 i, 67): the guild detail (ConsDetail: lblGuild_0 name, 1 membership, 2 limit, 3 fund, 4 HQ, 5 business,
    /// 6 industry, 7 level; allied / hostile guilds from list 4; tenet), members (list 1) in the name / duty / state
    /// rows, affairs (applicants list 2: Accept / Refuse; dismiss a member; the tenet) and the static Military page. The
    /// guild register (ShowAllCons) opens the "Join Guild" window (DlgConsortiaApply.xml).
    /// </summary>
    public sealed class GuildPanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        readonly Dictionary<int, List<string[]>> _lists = new Dictionary<int, List<string[]>>();
        static readonly int[] Widths = { 5, 9, 5, 0, 3 };
        static readonly string[] Duties = { "Member", "Executive Officer", "Director", "Vice Leader", "Leader" };
        string[] _detail;
        int _tab, _affair, _top;
        string _selected;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                switch (cmd.Verb)
                {
                    case "ct":
                        List(cmd.Int(0)).Clear();
                        break;
                    case "ut":
                    {
                        int list = cmd.Fields.Length > 0 && int.TryParse(cmd.Fields[0], out int l) ? l : -1;
                        int width = list >= 0 && list < Widths.Length && Widths[list] > 0 ? Widths[list] : 1;
                        var rows = List(list);
                        for (int i = 1; i + width <= cmd.Fields.Length; i += width)
                        {
                            var cells = new string[width];
                            System.Array.Copy(cmd.Fields, i, cells, 0, width);
                            rows.RemoveAll(r => r[0] == cells[0]);
                            rows.Add(cells);
                        }
                        break;
                    }
                    case "dt":
                        if (cmd.Fields.Length > 1 && int.TryParse(cmd.Fields[0], out int dl)) List(dl).RemoveAll(r => r[0] == cmd.Fields[1]);
                        break;
                    case "ConsDetail":
                        _detail = cmd.Fields;
                        break;
                    case "ConsAllApplicant":
                    {
                        var rows = List(2);
                        rows.Clear();
                        for (int i = 1; i < cmd.Fields.Length; i++) rows.Add(new[] { cmd.Fields[i], "", "", "", "" });
                        break;
                    }
                    case "ShowAllCons":
                        Ui.Panel<GuildApplyPanel>().Show();
                        break;
                    case "ShowCreateCons":
                        Create();
                        break;
                    default:
                        return;
                }
                if (IsOpen) Refresh();
                var apply = Ui.Panel<GuildApplyPanel>();
                if (apply.IsOpen) apply.Refresh();
            };
        }

        public List<string[]> List(int id)
        {
            if (!_lists.TryGetValue(id, out var l)) _lists[id] = l = new List<string[]>();
            return l;
        }

        Transform Page => Window != null ? Window.transform.Find("page1") : null;

        protected override VcoWindow Build()
        {
            var w = Interact.Build(Ui, "dlgConsortia#guild", 1);
            if (w == null) return UiKit.Panel("guildPanel", "Interact", 349, 511, 675, 114);
            var p = w.transform.Find("page1");
            for (int i = 0; i < 4; i++)
            {
                int tab = i;
                Interact.Click(p, "option" + i, () => { _tab = tab; _affair = 0; _top = 0; Refresh(); });
            }
            // Members: rows of the grid, the selected member below
            for (int r = 1; r <= 5; r++)
            {
                int row = r - 1;
                for (int col = 1; col <= 3; col++) Interact.Hit(p.Find("page1/mulList_back" + r + col), () => PickMember(row));
            }
            Interact.Click(p, "page1/textgrid_GuildMember/scrollbar/btn_sub", () => { _top = Mathf.Max(0, _top - 1); Refresh(); });
            Interact.Click(p, "page1/textgrid_GuildMember/scrollbar/btn_add", () => { _top++; Refresh(); });
            // Affairs: the menu (btnAffair1-8 open sub-pages 1-8), applicants on page6, dismiss on page5, tenet on page2
            for (int i = 1; i <= 8; i++)
            {
                int sub = i;
                Interact.Click(p, "page2/page0/btnAffair" + i, () => { _affair = sub; _selected = null; Refresh(); });
            }
            Interact.Click(w.transform, "btnCloseAffair", () => { _affair = 0; Refresh(); });
            var c = (System.Func<GameClient>)(() => Client);
            Interact.Click(p, "page2/page6/btnIncept", () => { if (_selected != null) c()?.AnswerGuildApplicant(_selected, true); });
            Interact.Click(p, "page2/page6/btnReject", () => { if (_selected != null) c()?.AnswerGuildApplicant(_selected, false); });
            Interact.Click(p, "page2/page5/btnMemberRemove", () => { if (_selected != null) { string n = _selected; Ui.Panel<MessageBoxPanel>().Ask("Dismiss " + n + " from the guild?", () => c()?.ExpelGuildMember(n)); } });
            Interact.Click(p, "page2/page2/btnModiTenet", () => Ui.Panel<MessageBoxPanel>().Prompt("Guild tenet:", _detail != null && _detail.Length > 2 ? _detail[2] : "", s => { if (s.Trim().Length > 0) c()?.SetGuildTenet(s.Trim()); }));
            Interact.Click(p, "page2/page0/btnAffairFunc0", () => Ui.Panel<MessageBoxPanel>().Ask("Leave your guild?", () => c()?.QuitGuild()));
            var tenet = p.Find("page0/edit_Tenet")?.GetComponent<InputField>();
            if (tenet != null) tenet.readOnly = true;
            return w;
        }

        void PickMember(int row)
        {
            var rows = List(1);
            int i = _top + row;
            if (i >= rows.Count) return;
            _selected = rows[i][0];
            Refresh();
        }

        protected override void OnShow() { _affair = 0; }

        public override void Refresh()
        {
            var p = Page;
            if (p == null) return;
            for (int i = 0; i < 4; i++)
            {
                var sub = p.Find("page" + i);
                if (sub != null) sub.gameObject.SetActive(i == _tab);
                Interact.Select(p.Find("option" + i), i == _tab);
            }
            var affairClose = Window.transform.Find("btnCloseAffair");
            if (affairClose != null) affairClose.gameObject.SetActive(_tab == 2 && _affair > 0);
            var quit = Window.transform.Find("btnQuit");
            if (quit != null) quit.gameObject.SetActive(!(_tab == 2 && _affair > 0));
            if (_tab == 0) Detail(p.Find("page0"));
            else if (_tab == 1) Members(p.Find("page1"));
            else if (_tab == 2) Affairs(p.Find("page2"));
        }

        /// <summary>A guild symbol: the 0.70 emblem TEXTURES/interface/ConFlag/&lt;flag&gt;.tga (0-30; GUILD-01).</summary>
        internal static Sprite Emblem(int flag) => flag >= 0 ? VcoUi.Sprites.File("TEXTURES/interface/ConFlag/" + flag + ".tga") : null;

        internal static void ShowEmblem(Transform image, string flag)
        {
            if (image == null) return;
            // the Join Guild rows' flag box (ConsortiaApply.xml SelectElement: C3DImageBox "imgFlag" 36 x 36) has no
            // draw_default, so the builder gave it no Image: add one, below the row's hit area
            var img = image.GetComponent<Image>();
            if (img == null)
            {
                img = image.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.preserveAspect = true;
            }
            var sprite = int.TryParse(flag, out int f) ? Emblem(f) : null;
            img.sprite = sprite;
            img.color = sprite != null ? Color.white : new Color(0, 0, 0, 0);
        }

        static Transform Deep(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        void Detail(Transform g)
        {
            bool has = _detail != null && _detail.Length >= 11;
            string D(int i) => has ? _detail[i] : "";
            ShowEmblem(Deep(g, "imgPhoto_Guild"), has ? D(1) : "");
            Interact.Set(g, "lblGuild_0", has ? D(3) : "You are not in a guild.");
            Interact.Set(g, "lblGuild_1", D(4));
            Interact.Set(g, "lblGuild_2", D(5));
            Interact.Set(g, "lblGuild_3", D(6));
            Interact.Set(g, "lblGuild_4", has ? UiText.Get(D(7)) : "");
            Interact.Set(g, "lblGuild_5", D(8));
            Interact.Set(g, "lblGuild_6", D(9));
            Interact.Set(g, "lblGuild_7", D(10));
            Interact.Set(g, "lblGuild_8", has ? "0" : "");
            Interact.Set(g, "lblGuild_9", has ? "0" : "");
            var tenet = g.Find("edit_Tenet")?.GetComponent<InputField>();
            if (tenet != null) tenet.text = D(2);
            // allied (relation 2) and hostile (1 war, 5 hostile) guilds in the 99 x 33 rows of each column
            var allied = new List<string>();
            var hostile = new List<string>();
            foreach (var r in List(4))
            {
                string rel = r.Length > 1 ? r[1] : "";
                if (rel == "2") allied.Add(r[0]);
                else if (rel == "1" || rel == "5") hostile.Add(r[0]);
            }
            for (int i = 0; i < 3; i++)
            {
                Interact.Caption(g.Find("mulList_back" + i), i < allied.Count ? allied[i] : "", Interact.Gold);
                Interact.Caption(g.Find("mulList_back" + (i + 3)), i < hostile.Count ? hostile[i] : "", Interact.Gold);
            }
        }

        void Members(Transform g)
        {
            var rows = List(1);
            _top = Mathf.Clamp(_top, 0, Mathf.Max(0, rows.Count - 5));
            for (int r = 0; r < 5; r++)
            {
                int i = _top + r;
                var row = i < rows.Count ? rows[i] : null;
                // 1.21 capture 68-guild/06-members: name / department ("-") / duty, centred, green when online
                bool on = row != null && row.Length > 3 && row[3] == "1";
                Color colour = row != null && row[0] == _selected ? (Color)UiStyle.Gold : on ? (Color)FriendsPanel.Online : (Color)FriendsPanel.Offline;
                Interact.Caption(g.Find("mulList_back" + (r + 1) + "1"), row?[0] ?? "", colour);
                Interact.Caption(g.Find("mulList_back" + (r + 1) + "2"), row == null ? "" : row.Length > 1 && row[1].Length > 0 ? row[1] : "-", colour);
                int duty = row != null && row.Length > 2 && int.TryParse(row[2], out int d) ? Mathf.Clamp(d, 0, 4) : -1;
                Interact.Caption(g.Find("mulList_back" + (r + 1) + "3"), duty >= 0 ? Duties[duty] : "", colour);
            }
            string[] sel = null;
            foreach (var r in rows) if (r[0] == _selected) sel = r;
            Interact.Set(g, "wndObjInfo0/lblObjInfo0", sel?[0] ?? "");
            Interact.Set(g, "wndObjInfo1/lblObjInfo1", sel != null && sel.Length > 5 ? UiText.Get(sel[5]) : "");
            Interact.Set(g, "wndObjInfo2/lblObjInfo2", sel != null && sel.Length > 6 ? UiText.Get(sel[6]) : "");
            Interact.Set(g, "wndObjInfo3/lblObjInfo3", sel != null && sel.Length > 7 ? sel[7] : "");
            Interact.Set(g, "wndObjInfo4/lblObjInfo4", sel != null && sel.Length > 8 ? sel[8] : "");
        }

        void Affairs(Transform g)
        {
            for (int i = 0; i <= 8; i++)
            {
                var sub = g.Find("page" + i);
                if (sub != null) sub.gameObject.SetActive(i == _affair);
            }
            if (_affair == 5 || _affair == 6)
            {
                // dismiss (page5: members) / applicants (page6: Accept / Refuse) in the sub-page's own rows
                var page = g.Find("page" + _affair);
                var rows = List(_affair == 6 ? 2 : 1);
                var labels = new List<Transform>();
                if (page != null)
                    foreach (Transform child in page)
                        if (child.name.StartsWith("mulList_back")) labels.Add(child);
                for (int i = 0; i < labels.Count; i++)
                {
                    int k = i;
                    string name = i < rows.Count ? rows[i][0] : "";
                    Interact.Caption(labels[i], name, name == _selected ? (Color)UiStyle.Gold : (Color)Interact.Gold);
                    if (labels[i].GetComponent<Button>() == null)
                        Interact.Hit(labels[i], () =>
                        {
                            var list = List(_affair == 6 ? 2 : 1);
                            if (k < list.Count) { _selected = list[k][0]; Refresh(); }
                        });
                }
            }
        }

        int _flag;

        /// <summary>"Create a Guild" (dlgConsortiaCreate.xml, centre 362..709 x 185..455): Guild Name, Guild Symbol with the
        /// blue arrows, G Tenet, Yes (second audit section 21).</summary>
        void Create()
        {
            var w = VcoUi.Open("dlgConsortiaCreate");
            if (w == null) { CreateByPrompts(); return; }
            w.SetVisible("wndChooseImg", false);
            w.SetText("lblTitle", "Create a Guild");
            for (int i = 0; i < 32; i++) ShowEmblem(w.Find("imgFlag" + i), i.ToString());
            void ShowFlag()
            {
                var src = w.Find("imgFlag" + _flag)?.GetComponent<Image>();
                var dst = w.Find("imgFlag")?.GetComponent<Image>();
                if (src != null && dst != null) { dst.sprite = src.sprite; dst.color = Color.white; }
            }
            ShowFlag();
            // 0.70 ships 31 emblems (ConFlag/0-30)
            w.On("btnPre", () => { _flag = (_flag + 30) % 31; ShowFlag(); });
            w.On("btnNext", () => { _flag = (_flag + 1) % 31; ShowFlag(); });
            w.On("btnOK", () =>
            {
                string name = (w.GetText("inputName") ?? "").Trim();
                // the tenet's box only: "inputMsg" is the page around all fields, and its first text is the caption "Guild Name"
                string tenet = (w.GetText("editinput") ?? "").Trim().Replace('\n', ' ');
                if (name.Length == 0) { Ui.Panel<MessageBoxPanel>().Info("Enter the guild name."); return; }
                Client?.CreateGuild(name, _flag, tenet.Length > 0 ? tenet : "-");
                w.Close();
            });
        }

        void CreateByPrompts()
        {
            var box = Ui.Panel<MessageBoxPanel>();
            box.Prompt("Name of the new guild (founding needs the guild official):", "", name =>
            {
                if (name.Trim().Length == 0) return;
                box.Prompt("Tenet of " + name.Trim() + ":", "Fair winds", tenet => Client?.CreateGuild(name.Trim(), 0, tenet.Trim().Length > 0 ? tenet.Trim() : "-"));
            });
        }
    }

    /// <summary>
    /// "Join Guild" (DlgConsortiaApply.xml at 0, 185, the NPC side): four guild rows Element0-3 (name on the 153 x 35
    /// back, flag box), the selected guild's Commercialization / Industrialization and G Tenet, Join. Rows come from the
    /// guild register (list 0: name, flag, commerce, industry, tenet) the server sends with ShowAllCons.
    /// </summary>
    public sealed class GuildApplyPanel : UiPanel
    {
        int _top;
        string _selected;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgConsortiaApply");
            if (w == null) return UiKit.Panel("dlgConsortiaApply", "Join Guild", 346, 421, 0, 185);
            var t = w.transform;
            for (int i = 0; i < 4; i++)
            {
                int row = i;
                Interact.Hit(t.Find("wndSelect/Element" + i), () => Pick(row));
                var hover = t.Find("wndSelect/Element" + i + "/imgMouseOn");
                if (hover != null) hover.gameObject.SetActive(false);
            }
            foreach (var n in new[] { "wndSelect/imgMouseOn", "wndSelect/imgSelected", "btnSortB" })
            {
                var x = t.Find(n);
                if (x != null) x.gameObject.SetActive(false);
            }
            Interact.Click(t, "wndSelect/scrollbar/btn_sub", () => { _top = Mathf.Max(0, _top - 1); Refresh(); });
            Interact.Click(t, "wndSelect/scrollbar/btn_add", () => { _top++; Refresh(); });
            Interact.Click(t, "btnAdd", () => { if (_selected != null) Client?.JoinGuild(_selected); });
            var edit = t.Find("editinput")?.GetComponent<InputField>();
            if (edit != null) edit.readOnly = true;
            return w;
        }

        List<string[]> Rows => Ui.Panel<GuildPanel>().List(0);

        // DlgConsortiaApply opens at (0, 185) where the NPC dialogue stands: 0.70 replaces the dialogue (GUILD-01 overlap)
        protected override void OnShow() { if (Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Hide(); }

        void Pick(int row)
        {
            int i = _top + row;
            if (i < Rows.Count) { _selected = Rows[i][0]; Refresh(); }
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var t = Window.transform;
            var rows = Rows;
            _top = Mathf.Clamp(_top, 0, Mathf.Max(0, rows.Count - 4));
            string[] sel = null;
            for (int i = 0; i < 4; i++)
            {
                int k = _top + i;
                var r = k < rows.Count ? rows[k] : null;
                GuildPanel.ShowEmblem(t.Find("wndSelect/Element" + i + "/imgFlag"), r != null && r.Length > 1 ? r[1] : "");
                var label = t.Find("wndSelect/Element" + i + "/lblName")?.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = r?[0] ?? "";
                    label.color = r != null && r[0] == _selected ? (Color)UiStyle.Gold : (Color)Interact.Gold;
                }
            }
            foreach (var r in rows) if (r[0] == _selected) sel = r;
            Interact.Set(t, "lblMarket", sel != null && sel.Length > 2 ? sel[2] : "");
            Interact.Set(t, "lblIndustry", sel != null && sel.Length > 3 ? sel[3] : "");
            var edit = t.Find("editinput")?.GetComponent<InputField>();
            if (edit != null) edit.text = sel != null && sel.Length > 4 ? sel[4] : "";
        }
    }
}

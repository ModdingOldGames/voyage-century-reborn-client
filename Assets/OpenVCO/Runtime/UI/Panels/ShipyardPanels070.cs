using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Docker's dock (0.70 dlgDock.xml, left 0 top 185, Other_00000251_Other_00000291 box): "Current Ship" (UITEXT59)
    /// with imgCurShip at 20,55 and its lines at 70,65; "Dock" (UITEXT60) with two rows imgShip1 / imgShip2 at 20,115 /
    /// 20,158 (lines at 70,125 / 70,168) paged by scroll_dock; imgSelected marks the chosen row (280 x 40); "Take out Ship"
    /// (UITEXT61, btnPopShip) and Close. Fed by the server's dock view 19 (ClientSession.Fleet OpenDock: index 1 = the
    /// flagship, then the docked ships with ShipType, Level and PortCity). A ship docked in another port says where she lies
    /// (formatstring [shipplace] "X is located at Y").
    /// </summary>
    public sealed partial class DockPanel : UiPanel, IUiInit
    {
        protected internal override int MenuNpc => TiedTo;

        public const int View = 19;
        const int Rows = 2;
        static readonly float[] RowY = { 115, 158 };

        ItemSlot _current;
        Text _currentText;
        readonly List<ItemSlot> _slots = new List<ItemSlot>();
        readonly List<Text> _texts = new List<Text>();
        int _scroll, _selected;
        GridPager _dockBar;

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != View) return;
                var c = Client;
                if (c == null) return;
                if (!c.World.Views.ContainsKey(View)) { Hide(); return; }
                if (Ui.Panel<MyShipsPanel>().HasDock) return; // the server sent the whole fleet as a list
                if (!IsOpen) { _scroll = 0; _selected = 0; Ui.Panel<RebuildPanel>().Hide(); TieToDialogueNpc(); Show(); }
                else Refresh();
            };
        }

        /// <summary>Walked away from the docker: Goodbye, so the server deletes the dock view too (UI-03).</summary>
        protected override void OnWalkedAway() => ByeToTiedNpc();

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            if (_wood) return BuildTimber();
            var w = OpenXml("dlgDock", 0, 185) ?? UiKit.Panel("dlgDock", "Dock", 347, 270, 0, 185);
            foreach (string n in new[] { "mlist1", "mlist2", "mlist3", "imgMouseOn" }) w.SetVisible(n, false);
            _current = UiKit.Slot(w.transform, 20, 55, 36, true, "curShip");
            _current.Draggable = false;
            _currentText = UiKit.Label(w.transform, 62, 55, 250, 42, "", 11, UiStyle.Text, TextAnchor.UpperLeft, "curShipText", true);
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                var slot = UiKit.Slot(w.transform, 20, RowY[i], 36, true, "dockShip" + (i + 1));
                slot.Draggable = false;
                slot.LeftClick = _ => Select(row);
                _slots.Add(slot);
                var t = UiKit.Label(w.transform, 62, RowY[i], 250, 40, "", 11, UiStyle.Text, TextAnchor.UpperLeft, "dockShipText" + (i + 1), true);
                t.raycastTarget = true;
                var b = t.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => Select(row));
                _texts.Add(t);
            }
            var bar = w.Find("scroll_dock");
            if (bar != null) _dockBar = GridPager.Hook(w, bar, row => { _scroll = row; Refresh(); });
            w.On("btnPopShip", TakeOut);
            w.On("btnClose", Hide);
            return w;
        }

        /// <summary>Docked ships: every view-19 entry after the flagship (index 1).</summary>
        static List<KeyValuePair<int, Dictionary<string, object>>> Docked()
        {
            var all = UiData.Items(View);
            all.RemoveAll(p => p.Key == 1);
            return all;
        }

        void Select(int row)
        {
            var docked = Docked();
            int i = _scroll + row;
            if (i >= docked.Count) return;
            _selected = docked[i].Key;
            Refresh();
        }

        void TakeOut()
        {
            if (_selected <= 1) { Ui.Panel<MessageBoxPanel>().Info("Please select a ship in the dock first."); return; }
            Client?.Command("ChangeShip " + _selected.ToString(CultureInfo.InvariantCulture));
        }

        static string Lines(IDictionary<string, object> s, bool flagship)
        {
            string name = UiText.Str(s, "Name");
            string type = UiText.Get(UiText.Str(s, "ShipType"));
            string port = UiText.Str(s, "PortCity");
            return "<color=#ffd66e>" + name + "</color>\n" + type + "  Lv " + UiText.Int(s, "Level")
                + (port.Length > 0 ? "\n" + (flagship ? "Moored at " + port : name + " is located at " + port) : "");
        }

        public override void Refresh()
        {
            if (Window == null) return;
            if (_wood) { RefreshTimber(); return; }
            var flag = UiData.Item(View, 1);
            if (flag != null) { _current.Set(UiData.ItemIcon(flag), 0, flag, Lines(flag, true)); _currentText.text = Lines(flag, true); }
            else { _current.Clear(); _currentText.text = ""; }
            var docked = Docked();
            int maxRow = Mathf.Max(0, docked.Count - Rows);
            _scroll = Mathf.Clamp(_scroll, 0, maxRow);
            if (_dockBar != null) _dockBar.Sync(_scroll, maxRow);
            if (docked.FindIndex(p => p.Key == _selected) < 0) _selected = 0;
            int selRow = -1;
            for (int r = 0; r < Rows; r++)
            {
                int i = _scroll + r;
                if (i < docked.Count)
                {
                    var s = docked[i].Value;
                    _slots[r].Index = docked[i].Key;
                    _slots[r].Set(UiData.ItemIcon(s), 0, s, Lines(s, false) + "\n<color=" + UiTooltip.Yellow + ">Click, then Take out Ship</color>");
                    _texts[r].text = Lines(s, false);
                    if (docked[i].Key == _selected) selRow = r;
                }
                else { _slots[r].Clear(); _texts[r].text = r == 0 && docked.Count == 0 ? "No ship is waiting in the dock." : ""; }
            }
            var mark = Window.Find("imgSelected");
            if (mark != null)
            {
                mark.gameObject.SetActive(selRow >= 0);
                if (selRow >= 0) mark.anchoredPosition = new Vector2(mark.anchoredPosition.x, -RowY[selRow]);
            }
            Window.SetInteractable("btnPopShip", _selected > 1);
        }

        public override void Tick()
        {
            // the dock replaces the NPC menu in the same left rectangle (as the shop does)
            if (IsOpen && Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Hide();
        }
    }

    /// <summary>
    /// Ship Rebuild (0.70 dlgShipRebuild.xml, left 0 top 185, Other_00000251_Other_00000333): the class radios Battle Ship /
    /// Merchant Ship / Adventure Ship (CtrlT00000231-233), the 3D model box (WndModelShip 73,60, btnCurrent / btnChange: the
    /// flagship now or the chosen rebuild), up to five ships of the class (WndShipType 40,178, 56 apart), "Requirement for
    /// reconstruction" (UITEXT135) and "Rebuild Effect:" (CtrlT00000236), Rebuild / Back to menu. Fed by the server's rebuild
    /// view 28 (ClientSession.Fleet OpenRebuild: ShipKind, Level, ShipModel, ShipRebuildCost) after the ShowRebuildShip
    /// script; a click asks QueryRebuildShip, answered by RebuildShipEffect (hull / sail / cannon / load change) and
    /// RebuildShipNeed (one token per requirement, "+" met / "-" missing); RebuildShipResult closes it or says why not.
    /// The requirement list and the effect line use the space of the original's material icons and nine effect boxes.
    /// </summary>
    public sealed partial class RebuildPanel : UiPanel, IUiInit
    {
        protected internal override int MenuNpc => TiedTo;

        public const int View = 28;
        static readonly string[] KindRadios = { "btRWarship", "btRTrader", "btRAdventure" };

        /// <summary>The shipwright's "Ships, dock and refit" option (server FleetOption.Menu 240).</summary>
        const int FleetMenuOption = 240;
        int _kind = -1, _selected, _npc;
        bool _showTarget = true;
        readonly List<ItemSlot> _ships = new List<ItemSlot>();
        Text _need, _effect, _hint;
        RawImage _model;
        ShipDoll _doll;
        readonly List<string> _needLines = new List<string>();
        string _effectLine = "", _ports = "";
        /// <summary>Minutes to sail to each of _ports, 0 = not known; empty from an older server.</summary>
        string _minutes = "";
        int _tier, _next, _morePorts;
        bool _here;

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != View) return;
                var c = Client;
                if (c == null) return;
                if (!c.World.Views.ContainsKey(View)) Hide();
                else if (IsOpen) Refresh();
            };
            Ui.Script += (cmd, m) =>
            {
                switch (cmd.Verb)
                {
                    case "ShowRebuildShip":
                        _kind = -1; _selected = 0; _needLines.Clear(); _effectLine = ""; _showTarget = true;
                        _change.Clear();
                        // her level, the next one (0 = none is left), 1 when this yard does it, else the nearest yards that do, and how many more
                        _tier = cmd.Int(0); _next = cmd.Int(1); _here = cmd.Int(2) != 0;
                        _ports = UiText.Spaced(cmd.Word(3)); _morePorts = cmd.Int(4); _minutes = cmd.Word(5) ?? "";
                        // both windows stand at 0,185 (the NPC menu's place): the rebuild window replaces the dock
                        Ui.Panel<DockPanel>().Hide();
                        _npc = Ui.Panel<NpcDialogPanel>().NpcId;
                        TieToDialogueNpc();
                        Show();
                        PickFirst();
                        break;
                    case "RebuildShipEffect":
                    {
                        var parts = new List<string>();
                        for (int i = 0; i + 1 < cmd.Words.Length; i += 2)
                        {
                            int d = cmd.Int(i + 1);
                            _change[cmd.Word(i)] = d;
                            string label = cmd.Word(i) == "Cannon" ? "Cannons" : cmd.Word(i);
                            parts.Add(label + " " + (d >= 0 ? "+" : "") + d);
                        }
                        _effectLine = string.Join("   ", parts);
                        Refresh();
                        break;
                    }
                    case "RebuildShipNeed":
                        _needLines.Clear();
                        foreach (string w in cmd.Words) _needLines.Add(UiText.Spaced(w));
                        Refresh();
                        break;
                    case "RebuildShipResult":
                    {
                        bool close = cmd.Int(0) != 0;
                        string text = UiText.Spaced(cmd.Word(1));
                        if (close) Hide();
                        if (text.Length > 0) Ui.Panel<MessageBoxPanel>().Info(text);
                        break;
                    }
                }
            };
        }

        public override void Tick()
        {
            // the rebuild window takes the NPC menu's place, as the dock does: the menu's text showed through it (Soldier96
            // 2026-12-18 SHIP-11); "Back to menu" asks the shipwright's menu again
            if (IsOpen && Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Hide();
        }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            if (_wood) return BuildTimber();
            var w = OpenXml("dlgShipRebuild", 0, 185) ?? UiKit.Panel("dlgShipRebuild", "Ship Rebuild", 347, 425, 0, 185);
            for (int k = 0; k < KindRadios.Length; k++)
            {
                int kind = k;
                w.On(KindRadios[k], () => { _kind = kind; _selected = 0; _needLines.Clear(); _effectLine = ""; Refresh(); });
            }
            w.On("btnCurrent", () => { _showTarget = false; Refresh(); });
            w.On("btnChange", () => { _showTarget = true; Refresh(); });
            w.On("btnOk", Rebuild);
            // "Back to menu" (CtrlT00000237): back to the shipwright's "Ships, dock and refit" menu
            w.On("btnCancel", () => { Hide(); if (_npc != 0) Client?.ChooseOption(_npc, FleetMenuOption); });
            // the model box (WndModelShip 73,60): the flagship or the chosen rebuild, turning like Ship Property's doll
            var box = w.Find("WndModelShip");
            float bx = 73, by = 60, bw = 200, bh = 100;
            if (box != null && box.rect.width > 40) { bw = box.rect.width; bh = Mathf.Max(60, box.rect.height); }
            _model = new GameObject("rebuildModel", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var mrt = (RectTransform)_model.transform;
            // inside WndModelShip, right after its ModelBox, so the box's NOW / VIEW arrows (btnCurrent / btnChange at
            // y 68, later children) stay drawn above the turning ship
            var modelBox = box != null ? box.Find("ModelShip") : null;
            mrt.SetParent(box != null ? box : w.transform, false);
            mrt.anchorMin = mrt.anchorMax = new Vector2(0, 1);
            mrt.pivot = new Vector2(0, 1);
            mrt.anchoredPosition = box != null ? Vector2.zero : new Vector2(bx, -by);
            mrt.sizeDelta = new Vector2(bw, Mathf.Min(bh, 100));
            _model.raycastTarget = true; // left-drag turns the hull (it does not turn by itself)
            _model.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_model.gameObject, deg => { if (_doll != null) _doll.Turn(deg); });
            if (modelBox != null) mrt.SetSiblingIndex(modelBox.GetSiblingIndex() + 1);
            else if (box != null) mrt.SetAsFirstSibling();
            foreach (string arrow in new[] { "btnCurrent", "btnChange" }) { var a = w.Find(arrow); if (a != null) a.SetAsLastSibling(); }
            FitKindTabs(w);
            for (int i = 0; i < 5; i++)
            {
                int n = i;
                var slot = UiKit.Slot(w.transform, 40 + 56 * i, 178, 36, true, "rebuildShip" + i);
                slot.Draggable = false;
                slot.LeftClick = s => Choose(s.Index);
                _ships.Add(slot);
            }
            foreach (string n in new[] { "imgSelect", "mblRes", "lbls4", "lblMoney" }) w.SetVisible(n, false);
            for (int i = 0; i < 7; i++) w.SetVisible("imageStuff" + i, false);
            for (int i = 0; i < 9; i++) w.SetVisible("imageChange" + i, false);
            _hint = w.Get<Text>("lblNoSelect");
            w.SetVisible("lbls3", false);
            _need = UiKit.Label(w.transform, 8, 236, 332, 112, "", 10, UiStyle.Text, TextAnchor.UpperLeft, "needList", true);
            var effTitle = w.Find("lbls2");
            if (effTitle != null) effTitle.anchoredPosition = new Vector2(effTitle.anchoredPosition.x, -352);
            _effect = UiKit.Label(w.transform, 8, 368, 332, 20, "", 11, UiStyle.Value, TextAnchor.UpperLeft, "effectLine", true);
            return w;
        }

        /// <summary>
        /// The class tabs (RadioButton/Option at 3 / 64 / 124, 60 wide) were made for two Chinese characters; the English
        /// captions "Battle Ship", "Merchant Ship", "Adventure Ship" are cut to "Merchant S..". The tabs are widened to
        /// their caption across the row up to the close button (x 322), the caption drawn whole.
        /// </summary>
        static void FitKindTabs(VcoWindow w)
        {
            string[] keys = { "CtrlT00000231", "CtrlT00000232", "CtrlT00000233" };
            float[] widths = { 84, 100, 108 };
            float x = 3;
            for (int k = 0; k < KindRadios.Length; k++)
            {
                var tab = w.Find(KindRadios[k]);
                if (tab == null) continue;
                tab.anchoredPosition = new Vector2(x, tab.anchoredPosition.y);
                tab.sizeDelta = new Vector2(widths[k], tab.sizeDelta.y);
                foreach (var t in tab.GetComponentsInChildren<Text>(true))
                {
                    var fit = t.GetComponent<FitText>();
                    if (fit != null) fit.enabled = false;
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                    t.alignment = TextAnchor.MiddleCenter;
                    var trt = t.rectTransform;
                    if (trt != tab) { trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero; }
                    string full = UiText.Get(keys[k]);
                    t.text = full.Length > 0 && full != keys[k] ? full : t.text.Replace("..", "");
                }
                x += widths[k] + 1;
            }
        }

        protected override void OnShow()
        {
            if (_doll == null) _doll = ShipDoll.Create(_model.rectTransform.rect.width, _model.rectTransform.rect.height, new Vector3(6000, -2000, 0));
            _doll.Active = true;
            _doll.ResetView();
            _model.texture = _doll.Texture;
            _model.color = Color.white;
        }

        protected override void OnHide()
        {
            if (_doll != null) _doll.Active = false;
        }

        /// <summary>Walked away from the shipwright: Goodbye, so the server deletes the rebuild list too (UI-03).</summary>
        protected override void OnWalkedAway() => ByeToTiedNpc();

        List<KeyValuePair<int, Dictionary<string, object>>> Offers()
        {
            var all = UiData.Items(View);
            if (_kind >= 0) all.RemoveAll(p => UiText.Int(p.Value, "ShipKind") != _kind);
            // the classic window has five places: only what can be done now
            if (!_wood) all.RemoveAll(p => !NextFor(p.Value));
            else all.Sort((a, b) => UiText.Int(a.Value, "Level") != UiText.Int(b.Value, "Level") ? UiText.Int(a.Value, "Level").CompareTo(UiText.Int(b.Value, "Level")) : a.Key.CompareTo(b.Key));
            return all;
        }

        /// <summary>Her flagship is one of the three between level 10 and 11.</summary>
        static bool HalfNow => UiText.HalfLevel(UiText.Int(UiData.Item(ViewId.Ship, 1), "ShipModel"));

        /// <summary>This yard can make her into this ship now: one of the next level, or from 10 also the half level between.</summary>
        bool NextFor(IDictionary<string, object> ship)
        {
            int grade = UiText.Int(ship, "Level");
            return UiText.HalfLevel(UiText.Int(ship, "ShipModel")) ? grade == _tier && !HalfNow : _here && grade == _next;
        }

        bool Passed(IDictionary<string, object> ship)
        {
            int grade = UiText.Int(ship, "Level");
            return grade < _tier || grade == _tier && (HalfNow || !UiText.HalfLevel(UiText.Int(ship, "ShipModel")));
        }

        /// <summary>The first ship of the class she can become now is chosen by itself; without one the list stands at her level.</summary>
        void PickFirst()
        {
            if (!_wood || Window == null) return;
            var offers = Offers();
            int at = offers.FindIndex(p => NextFor(p.Value));
            int beside = at >= 0 ? at : offers.FindIndex(p => UiText.Int(p.Value, "Level") > _tier);
            _top = (beside >= 0 ? beside : offers.Count) - 1; // the row before it stays in sight; Refresh keeps it inside the list
            if (at >= 0) Choose(offers[at].Key);
            else Refresh();
        }

        void Choose(int index)
        {
            if (index <= 0) return;
            _selected = index;
            _showTarget = true;
            _change.Clear();
            _needLines.Clear();
            _effectLine = "";
            Client?.Command("QueryRebuildShip 0 " + index.ToString(CultureInfo.InvariantCulture));
            Refresh();
        }

        void Rebuild()
        {
            if (_selected <= 0) { Ui.Panel<MessageBoxPanel>().Info("Please select the type of ship that you want to rebuild!"); return; }
            var item = UiData.Item(View, _selected);
            string name = item != null ? UiText.Get(UiText.Str(item, "Name")) : "the new ship";
            if (_wood && item != null) { AskTimber(item, name); return; }
            Ui.Panel<MessageBoxPanel>().Ask(string.Format(Core.Loc.Tr("Rebuild your ship for {1} silver? Her new type: {0}."), Core.Loc.Tr(name), UiText.Money(item != null ? UiText.Int(item, "ShipRebuildCost") : 0)),
                () => Client?.Command("RebuildShip 0 " + _selected.ToString(CultureInfo.InvariantCulture)));
        }


        public override void Refresh()
        {
            if (Window == null) return;
            if (_kind < 0)
            {
                // open on the flagship's own class, else the first class offered
                var cur = UiData.Item(ViewId.Ship, 1);
                int k = cur != null ? UiText.Int(cur, "ShipKind") : 0;
                var all = UiData.Items(View);
                _kind = all.Exists(p => UiText.Int(p.Value, "ShipKind") == k) ? k : all.Count > 0 ? UiText.Int(all[0].Value, "ShipKind") : 0;
            }
            var offers = Offers();
            if (_wood) { RefreshTimber(offers); return; }
            for (int i = 0; i < _ships.Count; i++)
            {
                if (i < offers.Count)
                {
                    var s = offers[i].Value;
                    _ships[i].Index = offers[i].Key;
                    _ships[i].Set(UiData.ItemIcon(s), 0, s, "<b>" + UiText.Get(UiText.Str(s, "Name")) + "</b>\nLevel " + UiText.ShipLevel(s)
                        + "\nRebuild: " + UiText.Money(UiText.Int(s, "ShipRebuildCost")) + " silver coins");
                    _ships[i].Frame.color = offers[i].Key == _selected ? new Color(1f, 0.85f, 0.3f) : Color.white;
                }
                else _ships[i].Clear();
            }
            var sel = _selected > 0 ? UiData.Item(View, _selected) : null;
            var flag = UiData.Item(ViewId.Ship, 1);
            Window.SetText("lblShipType", sel != null && _showTarget ? UiText.Get(UiText.Str(sel, "Name"))
                : flag != null ? UiText.Get(UiText.Str(flag, "ShipType")) : "");
            if (_doll != null) _doll.ModelOverride = sel != null && _showTarget ? UiText.Int(sel, "ShipModel") : 0;
            if (_hint != null) _hint.gameObject.SetActive(sel == null);
            if (sel == null) _need.text = offers.Count == 0 ? "No ship of this class can be rebuilt here." : "";
            else
            {
                var sb = new System.Text.StringBuilder();
                foreach (string line in _needLines)
                {
                    if (line.Length == 0) continue;
                    if (sb.Length > 0) sb.Append('\n');
                    bool ok = line[0] == '+';
                    string text = line[0] == '+' || line[0] == '-' ? line.Substring(1) : line;
                    sb.Append("<color=").Append(ok ? "#9be07a" : "#ff6a5a").Append('>').Append(text).Append("</color>");
                }
                _need.text = sb.ToString();
            }
            _effect.text = sel != null ? _effectLine : "";
            Window.SetInteractable("btnOk", sel != null);
        }
    }
}

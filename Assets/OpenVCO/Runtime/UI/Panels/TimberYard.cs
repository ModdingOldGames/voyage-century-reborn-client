using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>What the dock and the repair page share: the lines of a ship on parchment and the frame round them.</summary>
    static class TimberYard
    {
        public const float W = 480, At = 21, Wide = W - 2 * At;
        public static readonly Color Ink = new Color32(43, 28, 14, 255), Cream = new Color32(246, 230, 187, 255), Gilt = new Color32(255, 220, 110, 255),
            Short = new Color32(142, 28, 16, 255);

        public static RectTransform Clean(VcoWindow window, ref RectTransform body, BoardKeys keys)
        {
            if (body != null) { body.gameObject.SetActive(false); UnityEngine.Object.Destroy(body.gameObject); }
            keys.Clear();
            return body = UiKit.Stretch(window.transform, "body");
        }

        /// <summary>The boards at the foot and the timber round the whole window.</summary>
        public static void Close(VcoWindow window, RectTransform body, BoardKeys keys, float y, int npc, Action back, params (string Words, Action Go, bool Off)[] acts)
        {
            float each = (Wide + 4) / Mathf.Max(2, acts.Length) - 4;
            for (int i = 0; i < acts.Length; i++)
            {
                var plank = Button(body, "btn" + i, At + i * (each + 4), y, each, 34, Loc.Tr(acts[i].Words), acts[i].Off ? null : acts[i].Go);
                plank.Answer.Off = acts[i].Off;
                keys.Add(plank.Answer, acts[i].Off ? null : acts[i].Go);
                window.Know(plank.Face);
            }
            y += 34 + 4 + Inner;
            var c = GameUi.Instance != null ? GameUi.Instance.Client : null;
            Frame(body, W, y, c?.World.Find(npc), c != null ? Loc.Tr(UiData.SceneName(c.World.SceneId) ?? "") : "");
            Timber(body, W, y);
            TimberKit.Close(body, W, back, "Back");
            var w = (RectTransform)window.transform;
            w.sizeDelta = new Vector2(W, y);
            UiDragHandle.Clamp(w);
        }

        /// <summary>A ship's picture and three lines: her name, her type and level, where she lies.</summary>
        public static float Ship(RectTransform body, float y, IDictionary<string, object> ship, string where)
        {
            var paper = UiKit.Node(body, "ship", At + 4, y, Wide - 8, 72);
            var icon = UiData.ItemIcon(ship);
            if (icon != null) UiKit.Image(paper, "icon", 10, 12, 48, 48, icon, Color.white);
            Smaller(Write(paper, 70, 5, Wide - 90, 22, UiText.Str(ship, "S/Name", UiText.Str(ship, "Name")), 18, Ink, TextAnchor.MiddleLeft, true), Wide - 90, 12);
            string company = CompanyShipPanel.Label(UiText.Int(ship, ItemModels.CompanyShips.Property));
            Smaller(Write(paper, 70, 27, Wide - 90, 20, (company.Length > 0 ? company : Loc.Tr(UiText.Get(UiText.Str(ship, "ShipType")))) + ", " + string.Format(Loc.Tr("level {0}"), UiText.Int(ship, "Level")), 15, Ink, TextAnchor.MiddleLeft), Wide - 90, 11);
            Smaller(Write(paper, 70, 47, Wide - 90, 20, where, 15, Ink, TextAnchor.MiddleLeft), Wide - 90, 11);
            Sheet(paper, Wide - 8, 72);
            return y + 80;
        }
    }

    public sealed partial class DockPanel
    {
        const int Seen = 6;
        bool _wood;
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();

        internal override bool HasArrows => _wood;
        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _slots.Clear();
            _texts.Clear();
            _dockBar = null;
            _body = null;
            Dispose();
        }

        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            int all = Docked().Count;
            switch (key)
            {
                case "pageup": Turn(_scroll - Seen); return true;
                case "pagedown": Turn(_scroll + Seen); return true;
                case "down" when _keys.At == Seen - 1 && _scroll + Seen < all: Turn(_scroll + 1); return true;
                case "up" when _keys.At == 0 && _scroll > 0: Turn(_scroll - 1); return true;
                default: return _keys.Press(key);
            }
        }

        void Turn(int row)
        {
            row = Mathf.Clamp(row, 0, Mathf.Max(0, Docked().Count - Seen));
            if (row == _scroll) return;
            _scroll = row;
            Refresh();
        }

        VcoWindow BuildTimber()
        {
            var w = Bare("dlgDock", TimberYard.W, 400, ConversationView.X, ConversationView.Y);
            w.gameObject.AddComponent<Wheel>().Turn = by => Turn(_scroll + by);
            return w;
        }

        void RefreshTimber()
        {
            int lit = _keys.At;
            var body = TimberYard.Clean(Window, ref _body, _keys);
            float y = Inner + Head + 5;
            var flag = UiData.Item(View, 1);
            if (flag != null)
            {
                string port = UiText.Str(flag, "PortCity");
                y = TimberYard.Ship(body, y, flag, port.Length > 0 ? string.Format(Loc.Tr("Your flagship, moored at {0}"), Loc.Tr(port)) : Loc.Tr("Your flagship"));
            }
            Outlined(Write(body, TimberYard.At + 8, y, 300, 24, Loc.Tr("Ships in the dock"), 17, TimberYard.Gilt, TextAnchor.MiddleLeft, true));
            y += 27;
            var docked = Docked();
            int rows = Mathf.Clamp(docked.Count, 1, Seen);
            _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, docked.Count - Seen));
            if (docked.FindIndex(p => p.Key == _selected) < 0) _selected = 0;
            float wide = TimberYard.Wide - (docked.Count > Seen ? 16 : 0);
            if (docked.Count == 0) Outlined(Write(body, TimberYard.At + 8, y, wide - 16, 30, Loc.Tr("No ship is waiting in the dock."), 16, TimberYard.Cream, TextAnchor.MiddleLeft));
            for (int i = 0; i < rows && _scroll + i < docked.Count; i++)
            {
                int key = docked[_scroll + i].Key;
                var ship = docked[_scroll + i].Value;
                var row = Board(body, "ship" + i, TimberYard.At, y + i * 32, wide, 30, "board");
                row.Answer.Chosen = key == _selected;
                var icon = UiData.ItemIcon(ship);
                if (icon != null) UiKit.Image(row.Words, "icon", 8, 2, 26, 26, icon, Color.white);
                var port = Write(row.Words, wide - 144, 0, 130, 30, Loc.Tr(UiText.Str(ship, "PortCity")), 15, TimberYard.Gilt, TextAnchor.MiddleRight, true);
                Smaller(port, 130, 11);
                var name = Write(row.Words, 42, 0, 200, 30, UiText.Str(ship, "Name") + ", " + Loc.Tr(UiText.Get(UiText.Str(ship, "ShipType"))) + " " + UiText.Int(ship, "Level"), 16, TimberYard.Cream, TextAnchor.MiddleLeft);
                Smaller(name, wide - 42 - 14 - Mathf.Min(130, port.preferredWidth) - 8, 11);
                Outlined(port);
                Outlined(name);
                void Choose() { _selected = key; Refresh(); }
                row.Lay(name, null, Choose);
                _keys.Add(row.Answer, Choose);
                Window.Know(row.Face);
                UiTooltip.Attach(row.Face, () => Lines(ship, false));
            }
            if (docked.Count > Seen)
                Follow(Track(body, TimberYard.At + TimberYard.Wide - 13, y, rows * 32 - 2, v => Turn(Mathf.RoundToInt(v * Mathf.Max(0, Docked().Count - Seen)))), _scroll, Seen, docked.Count);
            y += rows * 32 + 6;
            TimberYard.Close(Window, body, _keys, y, TiedTo != 0 ? TiedTo : Ui.Panel<NpcDialogPanel>().NpcId, Dismiss, ("Take out Ship", TakeOut, _selected <= 1), ("Back", Dismiss, false));
            if (lit >= 0 && lit < _keys.Count) _keys.Light(lit);
        }
    }

    /// <summary>
    /// The shipyard's "Repair hull and sail" as a page of its own (with the new conversation window): the ship, what is left of
    /// hull and sail, the price and the player's silver. The classic look keeps the question in the small box.
    /// </summary>
    public sealed class RepairPanel : UiPanel, IUiInit
    {
        int _fee;
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();
        protected internal override int MenuNpc => TiedTo;
        internal override bool HasArrows => true;
        internal override bool KeyIn(string key) => _keys.Press(key);
        internal override void Restyle() { if (Window != null) { Hide(); Dispose(); _body = null; } }

        public void Init() => Ui.Stats += s => { if (IsOpen && s.ContainsKey("Money")) Refresh(); };

        public void Offer(int fee)
        {
            _fee = fee;
            TieToDialogueNpc();
            Show();
            Refresh();
        }

        protected override void OnShow() => Ui.Panel<NpcDialogPanel>().Hide();
        protected override void OnWalkedAway() => ByeToTiedNpc();
        protected override VcoWindow Build() => Bare("dlgRepair", TimberYard.W, 300, ConversationView.X, ConversationView.Y);

        public override void Refresh()
        {
            if (Window == null) return;
            var body = TimberYard.Clean(Window, ref _body, _keys);
            float y = Inner + Head + 5;
            var ship = UiData.Item(ViewId.Ship, 1);
            if (ship != null) y = TimberYard.Ship(body, y, ship, Loc.Tr("Your flagship"));
            const float high = 104;
            var paper = UiKit.Node(body, "paper", TimberYard.At + 4, y, TimberYard.Wide - 8, high);
            void Line(int i, string words, string right, bool bad)
            {
                var name = Write(paper, 14, 5 + i * 24, 220, 24, Loc.Tr(words), 16, TimberYard.Ink, TextAnchor.MiddleLeft);
                Smaller(name, 220, 11);
                Write(paper, 230, 5 + i * 24, TimberYard.Wide - 8 - 244, 24, right, 17, bad ? TimberYard.Short : TimberYard.Ink, TextAnchor.MiddleRight, true);
            }
            int silver = UiData.Self?.Int("Money") ?? 0;
            int Of(string key) => ship != null ? UiText.Int(ship, key) : 0;
            Line(0, "Hull", Of("S/HP") + " / " + Of("S/MaxHP"), Of("S/HP") < Of("S/MaxHP"));
            Line(1, "Sail", Of("S/SailHP") + " / " + Of("S/MaxSailHP"), Of("S/SailHP") < Of("S/MaxSailHP"));
            Line(2, "The repair costs", _fee > 0 ? UiText.Money(_fee) : Loc.Tr("nothing"), _fee > silver);
            Line(3, "Your silver", UiText.Money(silver), false);
            Sheet(paper, TimberYard.Wide - 8, high);
            y += high + 10;
            // too little silver is no reason to refuse here: the yard has its own answer for a wreck (EmergencyRepair)
            TimberYard.Close(Window, body, _keys, y, TiedTo != 0 ? TiedTo : Ui.Panel<NpcDialogPanel>().NpcId, Dismiss, ("Repair", () => { Client?.RepairShip(); Dismiss(); }, false), ("Back", Dismiss, false));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// Ship rebuilding in ship's timber (with the new conversation window): the ship, the choices as rows two lines high (ship
    /// names are long), what changes, and what the rebuild takes with a tick or a cross. The server tells only the change of
    /// hull, sail, cannons and load, so no figure "afterwards" is shown; "now" is the flagship's own.
    /// </summary>
    public sealed partial class RebuildPanel
    {
        const float W = 580, At = 21, Wide = W - 2 * At, PicW = 210, RowH = 46;
        const int Seen = 5;
        bool _wood;
        int _top, _rows, _all;
        Scrollbar _bar; // stays while the rows are laid anew, or a drag on it would end at the first row
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();
        readonly Dictionary<string, int> _change = new Dictionary<string, int>();
        static readonly Color Cream = new Color32(246, 230, 187, 255), Gilt = new Color32(255, 220, 110, 255), Ink = new Color32(43, 28, 14, 255),
            Good = new Color32(32, 84, 44, 255), Bad = new Color32(142, 28, 16, 255),
            Past = new Color32(176, 160, 128, 255), Now = new Color32(170, 226, 140, 255);

        internal override bool HasArrows => _wood;
        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _ships.Clear();
            _body = null;
            _bar = null;
            _model = null;
            _need = _effect = _hint = null;
            Dispose();
        }

        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            if (key == "left" || key == "right") { Class((_kind + (key == "right" ? 1 : 2)) % 3); return true; }
            // the list goes on above and below the rows in sight
            if (key == "down" && _rows > 0 && _keys.At == _rows - 1 && _top + Seen < _all) { Turn(_top + 1); return true; }
            if (key == "up" && _keys.At == 0 && _top > 0) { Turn(_top - 1); return true; }
            if (key == "pageup" || key == "pagedown") { Turn(_top + (key == "pageup" ? -Seen : Seen)); return true; }
            return _keys.Press(key);
        }

        void Turn(int row)
        {
            row = Mathf.Clamp(row, 0, Mathf.Max(0, _all - Seen));
            if (row == _top) return;
            _top = row;
            Refresh();
        }

        void Class(int kind)
        {
            _kind = kind;
            _selected = 0;
            _needLines.Clear();
            _change.Clear();
            _effectLine = "";
            _keys.Light(-1);
            PickFirst();
        }

        VcoWindow BuildTimber()
        {
            var w = Bare("dlgShipRebuild", W, 600, ConversationView.X, 40);
            w.gameObject.AddComponent<Wheel>().Turn = by => Turn(_top + by);
            _model = UiKit.Node(w.transform, "rebuildModel", At + 5, Inner + Head + 42, PicW - 10, 5 * RowH - 44).gameObject.AddComponent<RawImage>();
            _model.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_model.gameObject, deg => { if (_doll != null) _doll.Turn(deg); });
            _bar = Track((RectTransform)w.transform, W - At - 13, Inner + Head + 40, Seen * RowH - 2, v => Turn(Mathf.RoundToInt(v * Mathf.Max(0, _all - Seen))));
            return w;
        }

        /// <summary>Back to the shipwright's "Ships, dock and refit" menu, as the classic window's button.</summary>
        void ToMenu() { Hide(); if (_npc != 0) Client?.ChooseOption(_npc, FleetMenuOption); }

        void RefreshTimber(List<KeyValuePair<int, Dictionary<string, object>>> offers)
        {
            int lit = _keys.At;
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _body = UiKit.Stretch(Window.transform, "body");
            _body.SetAsFirstSibling();
            float y = Inner + Head + 3, each = (Wide + 4) / 3 - 4;
            string[] classes = { "CtrlT00000231", "CtrlT00000232", "CtrlT00000233" };
            for (int i = 0; i < 3; i++)
            {
                int kind = i;
                var plank = Button(_body, KindRadios[i], At + i * (each + 4), y, each, 30, Loc.Tr(UiText.Get(classes[i])), () => Class(kind));
                plank.Answer.Chosen = i == _kind;
                Window.Know(plank.Face);
            }
            y += 37;
            // the ship in her frame, the choices beside her
            UiKit.Image(_body, "rim", At + 3, y, PicW - 6, 5 * RowH - 40, UiStyle.White, new Color32(160, 116, 40, 255));
            UiKit.Image(_body, "sea", At + 4, y + 1, PicW - 8, 5 * RowH - 42, UiStyle.White, UiStyle.ShipGround);
            var sel = _selected > 0 ? UiData.Item(View, _selected) : null;
            for (int i = 0; i < 2; i++)
            {
                bool after = i == 1;
                void Turn() { _showTarget = after; Refresh(); }
                var plank = Button(_body, after ? "btnChange" : "btnCurrent", At + 3 + i * (PicW / 2 - 1), y + 5 * RowH - 36, PicW / 2 - 5, 30, Loc.Tr(after ? "Rebuilt" : "Today"), sel != null ? Turn : (Action)null);
                plank.Answer.Chosen = sel != null ? after == _showTarget : !after;
                if (after) plank.Answer.Off = sel == null;
                Window.Know(plank.Face);
            }
            _all = offers.Count;
            _top = Mathf.Clamp(_top, 0, Mathf.Max(0, _all - Seen));
            _rows = Mathf.Min(Seen, _all - _top);
            float x = At + PicW + 4, wide = Wide - PicW - 4 - (_all > Seen ? 17 : 0);
            Follow(_bar, _top, Seen, _all);
            int mine = UiText.Int(UiData.Item(ViewId.Ship, 1), "ShipModel");
            for (int i = 0; i < _rows; i++)
            {
                int key = offers[_top + i].Key;
                var s = offers[_top + i].Value;
                int grade = UiText.Int(s, "Level");
                bool past = Passed(s), now = NextFor(s);
                string mark = UiText.Int(s, "ShipModel") == mine ? "your ship" : grade == _tier && !UiText.HalfLevel(UiText.Int(s, "ShipModel")) ? "her level now" : past ? "passed" : now ? "next" : "";
                var row = Board(_body, "rebuildShip" + i, x, y + i * RowH, wide, RowH - 2, "tall");
                row.Answer.Chosen = key == _selected;
                var icon = UiData.ItemIcon(s);
                if (icon != null) UiKit.Image(row.Words, "icon", 9, 6, 32, 32, icon, past ? new Color(1, 1, 1, 0.55f) : Color.white);
                var name = Write(row.Words, 48, 2, wide - 60, 21, Loc.Tr(UiText.Get(UiText.Str(s, "Name"))), 16, past ? Past : Cream, TextAnchor.MiddleLeft, true);
                Smaller(name, wide - 60, 11);
                var price = Write(row.Words, wide - 164, 22, 150, 19, string.Format(Loc.Tr("{0} silver"), UiText.Money(UiText.Int(s, "ShipRebuildCost"))), 15, past ? Past : Gilt, TextAnchor.MiddleRight, true);
                float left = wide - 68 - price.preferredWidth;
                var level = Write(row.Words, 48, 22, left, 19, string.Format(Loc.Tr("level {0}"), UiText.ShipLevel(s)) + (mark.Length > 0 ? ", " + Loc.Tr(mark) : ""), 14, past ? Past : now ? Now : Cream, TextAnchor.MiddleLeft);
                Smaller(level, left, 10);
                foreach (var t in new[] { name, level, price }) Outlined(t);
                row.Lay(name, null, () => Choose(key));
                _keys.Add(row.Answer, () => Choose(key));
                Window.Know(row.Face);
            }
            y += 5 * RowH + 2;

            var flag = UiData.Item(ViewId.Ship, 1);
            // what changes, in four cells
            var paper = UiKit.Node(_body, "change", At + 4, y, Wide - 8, 50);
            var cells = new[] { ("Hull", "S/MaxHP", "Hull"), ("Sail", "S/MaxSailHP", "Sail"), ("Cannons", "CabinCannonMax", "Cannon"), ("Cargo", "S/LoadMax", "Load") };
            float cell = (Wide - 28) / 4;
            for (int i = 0; i < 4; i++)
            {
                var (words, now, change) = cells[i];
                Smaller(Write(paper, 10 + i * cell, 4, cell - 6, 20, Loc.Tr(words), 14, Ink, TextAnchor.MiddleLeft), cell - 6, 10);
                string have = flag != null && now.Length > 0 && flag.ContainsKey(now) ? UiText.Money(UiText.Int(flag, now)) : "";
                var value = Write(paper, 10 + i * cell, 24, cell - 6, 22, have, 16, Ink, TextAnchor.MiddleLeft, true);
                if (sel == null || !_change.TryGetValue(change, out int by)) continue;
                var more = Write(paper, 10 + i * cell + (have.Length > 0 ? value.preferredWidth + 8 : 0), 24, 60, 22, (by > 0 ? "+" : by < 0 ? "\u2212" : "\u00b1") + UiText.Money(Math.Abs(by)), 15, by < 0 ? Bad : by > 0 ? Good : Ink, TextAnchor.MiddleLeft, true);
                Smaller(more, cell - 6 - (have.Length > 0 ? value.preferredWidth + 8 : 0), 10);
            }
            Sheet(paper, Wide - 8, 50);
            y += 58;

            const int down = 7;
            const float high = down * 20 + 14;
            paper = UiKit.Node(_body, "need", At + 4, y, Wide - 8, high);
            if (sel == null)
                Write(paper, 14, 0, Wide - 36, high, Nothing(), 16, Ink, TextAnchor.MiddleCenter, pitch: 21);
            else
            {
                var lines = _needLines.FindAll(l => l.Length > 0);
                float col = lines.Count > down ? (Wide - 8) / 2 : Wide - 8;
                for (int i = 0; i < lines.Count && i < 2 * down; i++)
                {
                    bool ok = lines[i][0] != '-';
                    string text = lines[i][0] == '+' || lines[i][0] == '-' ? lines[i].Substring(1) : lines[i];
                    float lx = 10 + i / down * col, ly = 7 + i % down * 20;
                    Picture(paper, "mark", lx, ly + 4, 12, 12, ok ? "tick" : "cross");
                    Smaller(Write(paper, lx + 19, ly, col - 36, 20, Need(text), 15, ok ? Ink : Bad, TextAnchor.MiddleLeft), col - 36, 10);
                }
            }
            Sheet(paper, Wide - 8, high);
            y += high + 9;

            bool may = sel != null && NextFor(sel) && !_needLines.Exists(l => l.StartsWith("-")); // what is missing stands in red above
            // a level she has, or one further on, says so on the button itself; what is missing for the next stands on the paper
            bool other = sel != null && !NextFor(sel) && _needLines.Count > 0;
            var go = Button(_body, "btnOk", At, y, Wide / 2 - 2, 34, other ? Need(_needLines[0].TrimStart('-')) : Loc.Tr("Rebuild"), may ? Rebuild : (Action)null);
            go.Answer.Off = !may;
            _keys.Add(go.Answer, may ? Rebuild : (Action)null);
            var back = Button(_body, "btnCancel", At + Wide / 2 + 2, y, Wide / 2 - 2, 34, Loc.Tr("Back"), ToMenu);
            _keys.Add(back.Answer, ToMenu);
            Window.Know(go.Face);
            Window.Know(back.Face);
            y += 34 + 4 + Inner;
            Frame(_body, W, y, Client?.World.Find(_npc), Client != null ? Loc.Tr(UiData.SceneName(Client.World.SceneId) ?? "") : "");
            Timber(_body, W, y);
            Close(_body, W, ToMenu, "Back");
            ((RectTransform)Window.transform).sizeDelta = new Vector2(W, y);
            UiDragHandle.Clamp((RectTransform)Window.transform);
            if (_doll != null) _doll.ModelOverride = sel != null && _showTarget ? UiText.Int(sel, "ShipModel") : 0;
            if (lit >= 0 && lit < _keys.Count) _keys.Light(lit);
        }

        /// <summary>What the paper says while no ship is chosen: why none of this class is next, and where to sail for it.</summary>
        string Nothing()
        {
            if (_next == 0) return Loc.Tr("She has been rebuilt as far as her frames allow.");
            if (_here) return string.Format(Loc.Tr("This yard has no level {0} ship of this class for you. Look at the other classes."), _next);
            string words = string.Format(Loc.Tr("Her next level is {0}. This yard cannot build it."), _next);
            if (_ports.Length < 2) return words;
            words += "\n" + string.Format(Loc.Tr("Nearest yards that can: {0}"), string.Join(", ", Array.ConvertAll(_ports.Split(','), port => Loc.Tr(port.Trim()) + Sail(Array.IndexOf(_ports.Split(','), port)))));
            return _morePorts > 0 ? words + "\n" + string.Format(Loc.Tr("Other ports that can: {0}"), _morePorts) : words;
        }

        /// <summary>" (about 4 min)": how long her voyage to the port of this place takes.</summary>
        string Sail(int place)
        {
            var minutes = _minutes.Split(',');
            return place < minutes.Length && int.TryParse(minutes[place], out int n) && n > 0
                ? "\u00a0(" + string.Format(Loc.Tr("about {0} min"), UiText.Money(n)).Replace(' ', '\u00a0') + ")" : "";
        }

        static readonly Regex Coins = new Regex(@"^(\d+) silver coins$");
        static readonly Regex Goods = new Regex(@"^(\d+) x (.+) \((\d+)\)$"), Craft = new Regex(@"^Ship (.+) Level (\d+) \(now (\d+)\)$"), Yard = new Regex("^Only at (.+)$");

        static string Grouped(string digits) => long.TryParse(digits, out long n) ? UiText.Money(n) : digits;

        /// <summary>A requirement line of the server (ClientSession.RebuildNeeds) in the player's language: names one by one.</summary>
        static string Need(string line)
        {
            var m = Goods.Match(line);
            if (m.Success) return Grouped(m.Groups[1].Value) + " \u00d7 " + Loc.Tr(m.Groups[2].Value) + " (" + Grouped(m.Groups[3].Value) + ")";
            m = Coins.Match(line);
            if (m.Success) return string.Format(Loc.Tr("{0} silver coins"), Grouped(m.Groups[1].Value));
            m = Craft.Match(line);
            if (m.Success)
            {
                var names = m.Groups[1].Value.Split(new[] { " and " }, StringSplitOptions.None);
                // one row for the whole line: a row "{0} and {1}" of its own would match, and change, any text with an "and" in it
                if (names.Length == 2) return string.Format(Loc.Tr("Ship: {0} and {1} level {2} (now {3})"), Loc.Tr(names[0]), Loc.Tr(names[1]), m.Groups[2].Value, m.Groups[3].Value);
                return string.Format(Loc.Tr("Ship: {0} level {1} (now {2})"), Loc.Tr(m.Groups[1].Value), m.Groups[2].Value, m.Groups[3].Value);
            }
            m = Yard.Match(line);
            if (m.Success) return string.Format(Loc.Tr("Only at {0}"), string.Join(", ", Array.ConvertAll(m.Groups[1].Value.Split(new[] { ", " }, StringSplitOptions.None), n => Loc.Tr(n))));
            return Loc.Tr(line);
        }

        /// <summary>The last question, with what stays and what is lost (server ClientSession.RebuildShip: the ship keeps her name,
        /// levels, equipment, cargo and crew; the sails are plain again and guns without a port are gone).</summary>
        void AskTimber(IDictionary<string, object> item, string name)
        {
            var flag = UiData.Item(ViewId.Ship, 1);
            string words = string.Format(Loc.Tr("Rebuild your ship for {1} silver? Her new type: {0}."), Loc.Tr(name), UiText.Money(UiText.Int(item, "ShipRebuildCost")))
                + "\n" + Loc.Tr("She keeps her name, levels, equipment, cargo and crew.")
                + "\n" + Loc.Tr("Used up: the materials in the list. Dyed sails become plain again.");
            if (ShipPartText.Lines(UiText.Str(flag, "ShipParts")).Count > 0) words += "\n<color=#8f2a1e>" + Loc.Tr("Her fitted mast and helm are lost too.") + "</color>";
            if (_change.TryGetValue("Cannon", out int guns) && guns < 0 && flag != null && UiText.Int(flag, "S/NumCannonL") + UiText.Int(flag, "S/NumCannonR") > 0)
                words += "\n<color=#8f2a1e>" + Loc.Tr("She will have fewer gun ports. Mounted cannons without a port are lost.") + "</color>";
            int index = _selected;
            Ui.Panel<MessageBoxPanel>().Ask(words, () => Client?.Command("RebuildShip 0 " + index.ToString(CultureInfo.InvariantCulture)));
        }
    }
}

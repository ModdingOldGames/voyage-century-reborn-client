using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Core;
using OpenVCO.Rendering;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The shipwright's dye window (an OpenVCO addition: 0.70 has no such window, its dlgShipDecorate is the figurehead's; the
    /// server is ClientSession.OpenDye). Two pages, Hull and Sails; each pattern is a board with its name, price and the dye it
    /// takes, with how many the captain has in the bag and the ship's hold together, in red when that is too few. A click on
    /// a pattern shows it on the ship beside the list (the preview turns like the rebuild window's); Dye applies it (ShipDye /
    /// SailDye &lt;key&gt;), the server answers with the new counts (DyeShipDone).
    /// </summary>
    public sealed class DyePanel : UiPanel, IUiInit
    {
        protected internal override int MenuNpc => TiedTo;

        sealed class Need
        {
            public string Item = "";
            public int Count, Have, Photo;
            public bool Enough => Have >= Count;
        }

        sealed class Pattern
        {
            public bool Sail;
            public string Key = "", Label = "";
            public int Value, Price;
            public readonly List<Need> Needs = new List<Need>();
            public bool Enough => Needs.TrueForAll(n => n.Enough);
            public int Photo => Needs.Count > 0 ? Needs[0].Photo : 0;
        }

        static string Material(Need n) => Loc.Tr(UiText.Get(n.Item));

        const float W = 640, At = 21, Wide = W - 2 * At, PicW = 220, RowH = 44;
        const int FleetMenuOption = 240; // the shipwright's "Ships, dock and refit" menu (server FleetOption.Menu)
        static readonly Color Cream = new Color32(246, 230, 187, 255), Gilt = new Color32(255, 220, 110, 255), Ink = new Color32(43, 28, 14, 255),
            Bad = new Color32(255, 120, 96, 255), BadInk = new Color32(142, 28, 16, 255);

        readonly List<Pattern> _patterns = new List<Pattern>();
        readonly BoardKeys _keys = new BoardKeys();
        bool _dyeable, _sailPage;
        int _hull, _sails, _npc;
        Pattern _chosen;
        RectTransform _body;
        RawImage _model;
        ShipDoll _doll;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                switch (cmd.Verb)
                {
                    case "DyeShipList":
                        _patterns.Clear();
                        _dyeable = cmd.Int(0) != 0;
                        _hull = cmd.Int(1);
                        _sails = cmd.Int(2);
                        break;
                    case "DyeShipRow":
                    {
                        // page key value price item need have photo label [item need have photo]...
                        var p = new Pattern { Sail = cmd.Int(0) != 0, Key = cmd.Word(1), Value = cmd.Int(2), Price = cmd.Int(3), Label = UiText.Spaced(cmd.Word(8)) };
                        if (cmd.Word(4) != "-" && cmd.Word(4).Length > 0)
                            p.Needs.Add(new Need { Item = cmd.Word(4), Count = cmd.Int(5), Have = cmd.Int(6), Photo = cmd.Int(7) });
                        for (int at = 9; cmd.Word(at).Length > 0; at += 4)
                            p.Needs.Add(new Need { Item = cmd.Word(at), Count = cmd.Int(at + 1), Have = cmd.Int(at + 2), Photo = cmd.Int(at + 3) });
                        _patterns.Add(p);
                        break;
                    }
                    case "ShowDyeShip":
                        _chosen = null;
                        _sailPage = !_dyeable;
                        _npc = Ui.Panel<NpcDialogPanel>().NpcId;
                        TieToDialogueNpc();
                        Show();
                        Refresh();
                        break;
                    case "DyeShipDone":
                        if (_chosen != null) _chosen = _patterns.Find(p => p.Sail == _chosen.Sail && p.Key == _chosen.Key);
                        if (IsOpen) Refresh();
                        break;
                }
            };
        }

        public override void Tick()
        {
            // the window takes the NPC menu's place, as the rebuild window does
            if (IsOpen && Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Hide();
        }

        internal override bool HasArrows => true;

        internal override bool KeyIn(string key)
        {
            if (key == "left" || key == "right") { Page(!_sailPage); return true; }
            return _keys.Press(key);
        }

        protected override VcoWindow Build()
        {
            var w = Bare("dlgShipDye", W, 560, ConversationView.X, 40);
            _model = UiKit.Node(w.transform, "dyeModel", At + 5, Inner + Head + 44, PicW - 10, 8 * RowH - 50).gameObject.AddComponent<RawImage>();
            _model.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_model.gameObject, deg => { if (_doll != null) _doll.Turn(deg); });
            return w;
        }

        protected override void OnShow()
        {
            if (_doll == null) _doll = ShipDoll.Create(_model.rectTransform.rect.width, _model.rectTransform.rect.height, new Vector3(9000, -2000, 0));
            _doll.Active = true;
            _doll.ResetView();
            _model.texture = _doll.Texture;
            _model.color = Color.white;
            Preview();
        }

        protected override void OnHide()
        {
            if (_doll != null) { _doll.Overrides.Clear(); _doll.Active = false; }
        }

        protected override void OnWalkedAway() => ByeToTiedNpc();

        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _body = null;
            _model = null;
            Dispose();
        }

        void Page(bool sails)
        {
            if (sails == _sailPage) return;
            _sailPage = sails;
            _chosen = null;
            _keys.Light(-1);
            Refresh();
        }

        void Choose(Pattern p)
        {
            _chosen = p;
            Refresh();
        }

        void ToMenu() { Hide(); if (_npc != 0) Client?.ChooseOption(_npc, FleetMenuOption); }

        void Apply()
        {
            var p = _chosen;
            if (p == null || !p.Enough) return;
            Client?.Command((p.Sail ? "SailDye " : "ShipDye ") + p.Key);
        }

        /// <summary>The chosen pattern on the ship: S/SailTex for sails, S/Color for the hull (ShipFactory reads both).</summary>
        void Preview()
        {
            if (_doll == null) return;
            _doll.Overrides.Clear();
            if (_chosen != null) _doll.Overrides[_chosen.Sail ? "S/SailTex" : ShipFactory.ColorProperty] = _chosen.Value;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            int lit = _keys.At;
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _body = UiKit.Stretch(Window.transform, "body");
            _body.SetAsFirstSibling();
            float y = Inner + Head + 3, half = (Wide - 4) / 2;
            for (int i = 0; i < 2; i++)
            {
                bool sails = i == 1;
                var tab = Button(_body, sails ? "tabSails" : "tabHull", At + i * (half + 4), y, half, 30, Loc.Tr(sails ? "Sails" : "Hull"), () => Page(sails));
                tab.Answer.Chosen = sails == _sailPage;
                Window.Know(tab.Face);
            }
            y += 37;
            float listH = 8 * RowH;
            UiKit.Image(_body, "rim", At + 3, y, PicW - 6, listH - 6, UiStyle.White, new Color32(160, 116, 40, 255));
            UiKit.Image(_body, "sea", At + 4, y + 1, PicW - 8, listH - 8, UiStyle.White, new Color32(16, 26, 34, 255));

            var page = _patterns.FindAll(p => p.Sail == _sailPage);
            float x = At + PicW + 4, wide = Wide - PicW - 4, colW = (wide - 4) / 2;
            int current = _sailPage ? _sails : _hull;
            if (!_sailPage && !_dyeable)
            {
                var paper = UiKit.Node(_body, "noPaint", x + 4, y, wide - 8, 80);
                Write(paper, 12, 0, wide - 32, 80, Loc.Tr("This hull cannot be painted."), 16, Ink, TextAnchor.MiddleCenter);
                Sheet(paper, wide - 8, 80);
                page.Clear();
            }
            for (int i = 0; i < page.Count && i < 16; i++)
            {
                var p = page[i];
                float rx = x + i / 8 * (colW + 4), ry = y + i % 8 * RowH;
                var row = Board(_body, "pattern" + i, rx, ry, colW, RowH - 2, "tall");
                row.Answer.Chosen = p == _chosen || (_chosen == null && p.Value == current);
                if (p.Photo != 0 && VcoUi.Sprites != null)
                {
                    var icon = VcoUi.Sprites.Icon(p.Photo);
                    if (icon != null) UiKit.Image(row.Words, "dye", 7, 6, 30, 30, icon, Color.white);
                }
                var name = Write(row.Words, 42, 1, colW - 50, 20, Loc.Tr(p.Label) + (p.Value == current ? " \u2713" : ""), 14, Cream, TextAnchor.MiddleLeft, true);
                Smaller(name, colW - 50, 10);
                string cost = string.Format(Loc.Tr("{0} silver"), UiText.Money(p.Price));
                var price = Write(row.Words, 42, 21, colW / 2 - 24, 18, cost, 13, Gilt, TextAnchor.MiddleLeft);
                Smaller(price, colW / 2 - 24, 9);
                Text have = null;
                if (p.Needs.Count > 0)
                {
                    // the materials still short, or all there: "3 / 7 short" like the rebuild window's part count
                    int ready = p.Needs.FindAll(n => n.Enough).Count;
                    have = Write(row.Words, colW / 2 + 18, 21, colW / 2 - 26, 18,
                        ready.ToString(CultureInfo.InvariantCulture) + " / " + p.Needs.Count.ToString(CultureInfo.InvariantCulture), 13, p.Enough ? Cream : Bad, TextAnchor.MiddleRight, true);
                }
                foreach (var t in new[] { name, price, have }) if (t != null) Outlined(t);
                var mine = p;
                row.Lay(name, null, () => Choose(mine));
                _keys.Add(row.Answer, () => Choose(mine));
                Window.Know(row.Face);
                UiTooltip.Attach(row.Face, () =>
                {
                    var tip = new System.Text.StringBuilder(Loc.Tr(mine.Label)).Append('\n').Append(cost);
                    foreach (var n in mine.Needs)
                        tip.Append('\n').Append(string.Format(Loc.Tr("Takes {0} \u00d7 {1}; you have {2} in your bag and hold."), n.Count, Material(n), n.Have));
                    return tip.ToString();
                });
            }
            y += listH + 4;

            // what the chosen pattern takes, in words; what is missing in red
            var need = UiKit.Node(_body, "need", At + 4, y, Wide - 8, 58);
            string line;
            bool ok = _chosen != null && _chosen.Enough && _chosen.Value != current;
            if (_chosen == null) line = Loc.Tr("Choose a pattern to see it on your ship.");
            else if (_chosen.Value == current) line = Loc.Tr("Your ship already wears this.");
            else if (_chosen.Needs.Count == 0) line = string.Format(Loc.Tr("{0} silver"), UiText.Money(_chosen.Price));
            else
            {
                // every material with its count; the short ones carry what the captain has
                var parts = new List<string>();
                foreach (var n in _chosen.Needs)
                    parts.Add(n.Enough ? n.Count.ToString(CultureInfo.InvariantCulture) + " \u00d7 " + Material(n)
                        : string.Format(Loc.Tr("{0} \u00d7 {1} (you have {2})"), n.Count, Material(n), n.Have));
                line = string.Format(Loc.Tr("{0} silver and {1}"), UiText.Money(_chosen.Price), string.Join(", ", parts));
            }
            var words = Write(need, 12, 0, Wide - 32, 58, line, 15, _chosen != null && !_chosen.Enough ? BadInk : Ink, TextAnchor.MiddleCenter, _chosen != null && !_chosen.Enough);
            Smaller(words, Wide - 32, 10);
            Sheet(need, Wide - 8, 58);
            y += 66;

            var go = Button(_body, "btnOk", At, y, Wide / 2 - 2, 34, Loc.Tr("Dye"), ok ? Apply : (Action)null);
            go.Answer.Off = !ok;
            _keys.Add(go.Answer, ok ? Apply : (Action)null);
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
            Preview();
            if (lit >= 0 && lit < _keys.Count) _keys.Light(lit);
        }
    }
}

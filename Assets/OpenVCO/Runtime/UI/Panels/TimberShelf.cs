using System.Collections.Generic;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The item shops, the provisions and the shipyard's shop in ship's timber: one shelf at a time as rows with the whole name,
    /// the price, and the reason when the player cannot use or pay for an article. A click buys (no Buy mode is needed); Sell and
    /// Repair work as in the classic window, and an article dropped on the shelf is sold. The rows' cells are the classic
    /// window's, so everything that acts on them is the same code (ShopPanel.cs).
    /// </summary>
    public sealed partial class ShopPanel
    {
        const int MostRows = 9;
        RectTransform _shelfBody;
        Text _shelfPurse;
        string _shelfLaid;
        bool _woodShelf;
        int _rowsLaid;
        Scrollbar _shelfTrack;
        readonly List<Text> _rowName = new List<Text>(), _rowNote = new List<Text>(), _rowPrice = new List<Text>();
        readonly List<AnswerBoard> _rowBoard = new List<AnswerBoard>();
        readonly BoardKeys _shelfKeys = new BoardKeys(), _marketKeys = new BoardKeys();
        Plank _sellPlank, _repairPlank;

        static int Letters => ClientConfig.Current.ConversationTextSize > 0 ? 18 : 16;

        VcoWindow BuildTimberShelf()
        {
            _woodShelf = true;
            _shelfLaid = null;
            var w = Bare("dlgBuyGoods", MarketW, 480, ConversationView.X, ConversationView.Y);
            w.gameObject.AddComponent<Wheel>().Turn = by => Scroll(_scrollRow + by);
            BuildMarket(w.transform);
            return w;
        }

        void Scroll(int row)
        {
            int last = Mathf.Max(0, UiData.Items(ShopView).Count - _rowsLaid);
            row = Mathf.Clamp(row, 0, last);
            if (row == _scrollRow) return;
            _scrollRow = row;
            Refresh();
        }

        string TabName(int view)
        {
            if (IsShipyard) return view == 22 ? "Ships" : view == 20 ? "Ammunition" : view == 17 ? "Parts" : "Equipment";
            return Names.TryGetValue(view, out var n) ? n : "Item";
        }

        void LayShelf(List<int> tabs, int rows, bool bar, bool cargo)
        {
            var w = (RectTransform)Window.transform;
            if (_shelfBody != null) { _shelfBody.gameObject.SetActive(false); Object.Destroy(_shelfBody.gameObject); }
            _cells.Clear();
            _cargoCells.Clear();
            _rowName.Clear();
            _rowNote.Clear();
            _rowPrice.Clear();
            _rowBoard.Clear();
            _shelfKeys.Clear();
            _rowsLaid = rows;
            _shelfBody = UiKit.Stretch(w, "body");
            float y = Inner + Head + 3;
            if (tabs.Count > 1)
            {
                float each = (RowWide + 4) / tabs.Count - 4;
                for (int i = 0; i < tabs.Count; i++)
                {
                    int tab = _views.IndexOf(tabs[i]);
                    void Turn() { _tab = tab; _picked = true; _scrollRow = 0; _shelfKeys.Light(-1); Refresh(); }
                    var plank = Button(_shelfBody, TabButtons[Mathf.Min(tab, TabButtons.Length - 1)], RowAt + i * (each + 4), y, each, 30, Loc.Tr(TabName(tabs[i])), Turn);
                    plank.Answer.Chosen = tab == _tab;
                    Window.Know(plank.Face);
                }
                y += 34;
            }
            float wide = bar ? RowWide - 16 : RowWide;
            y = ShelfHead(y, wide);
            float top = y;
            for (int i = 0; i < rows; i++, y += RowH) ShelfRow(i, y, wide);
            _shelfTrack = bar ? Track(_shelfBody, RowAt + RowWide - 13, top, rows * RowH - 2, at => Scroll(Mathf.RoundToInt(at * Mathf.Max(0, UiData.Items(ShopView).Count - _rowsLaid)))) : null;
            y += 5;
            if (cargo)
            {
                Outlined(Write(_shelfBody, RowAt + 8, y, 170, 38, Loc.Tr("Your hold"), 16, Cream, TextAnchor.MiddleLeft));
                for (int i = 0; i < ViewId.CargoSlots; i++)
                {
                    UiKit.Image(_shelfBody, "well", RowAt + 190 + i * 42, y, 38, 38, UiStyle.White, new Color32(24, 18, 14, 255));
                    var cell = UiKit.Slot(_shelfBody, RowAt + 191 + i * 42, y + 1, 36, false, "cargo" + i);
                    cell.LeftClick = cell.RightClick = s => SellFrom(ViewId.Cargo, s);
                    cell.Draggable = false;
                    _cargoCells.Add(cell);
                }
                y += 42;
            }
            _shelfPurse = Write(_shelfBody, RowAt + 8, y, 250, 22, "", 16, Gold, TextAnchor.MiddleLeft, true, "purse");
            Outlined(_shelfPurse);
            Outlined(Write(_shelfBody, RowAt + RowWide - 228, y, 220, 22, Loc.Tr("Arrows, Enter") + "     " + Loc.Tr("Esc back"), 12, Quiet, TextAnchor.MiddleRight, false, "keys"));
            y += 25;
            float third = (RowWide - 8) / 3;
            void Sell() { _sell = !_sell; _buy = false; _repair = false; Refresh(); if (_sell) GameUi.ShowCharacter(Ui); }
            void Repair()
            {
                _repair = !_repair; _sell = false; _buy = false; Refresh();
                if (_repair) RepairBegins(Ui);
            }
            _sellPlank = Button(_shelfBody, "btnSell", RowAt, y, third, 34, Loc.Tr("Sell"), Sell);
            _repairPlank = Button(_shelfBody, "btnRepair", RowAt + third + 4, y, third, 34, Loc.Tr("Repair"), Repair);
            var back = Button(_shelfBody, "btnBack", RowAt + 2 * (third + 4), y, third, 34, Loc.Tr("Back"), Dismiss);
            UiTooltip.Attach(_sellPlank.Face, () => Loc.Tr("Press this button, then click the article in your bag that you want to sell"));
            _shelfKeys.Add(_sellPlank.Answer, Sell);
            _shelfKeys.Add(_repairPlank.Answer, Repair);
            _shelfKeys.Add(back.Answer, Dismiss);
            foreach (var plank in new[] { _sellPlank, _repairPlank, back }) Window.Know(plank.Face);
            y += 34 + 4 + Inner;
            Frame(_shelfBody, MarketW, y, Client?.World.Find(_npc), Client != null ? Loc.Tr(UiData.SceneName(Client.World.SceneId) ?? "") : "");
            Timber(_shelfBody, MarketW, y);
            Close(_shelfBody, MarketW, Dismiss, "Back");
            ItemDropZone.Cover(_shelfBody, MarketW, y, "Put it down here to sell it", source => SellsHere(null, source), source => SellFrom(source.View, source));
            w.sizeDelta = new Vector2(MarketW, y);
            if (Mathf.Abs(w.anchoredPosition.x - ConversationView.X) < 0.5f || Ui.SetAside(w))
                w.anchoredPosition = new Vector2(w.anchoredPosition.x, -Mathf.Clamp(592 - y, 24f, ConversationView.Y));
            UiDragHandle.Clamp(w);
            _shelfBody.SetAsFirstSibling();
        }

        float ShelfHead(float y, float wide)
        {
            var name = Write(_shelfBody, RowAt + 8, y, 236, 24, Loc.Tr("Goods for sale"), 17, Color.white, TextAnchor.MiddleLeft, true, "head", heading: true);
            name.gameObject.AddComponent<TextGradient>();
            Outlined(name);
            var price = Write(_shelfBody, RowAt + wide - 164, y + 3, 150, 20, Loc.Tr("You pay each"), 14, Gold, TextAnchor.MiddleRight, true);
            Smaller(price, 150, 10);
            Outlined(price);
            return y + 25;
        }

        void ShelfRow(int i, float y, float wide)
        {
            var row = Board(_shelfBody, "row" + i, RowAt, y, wide, RowH, "board");
            UiKit.Image(row.Words, "well", 6, 1, 28, 28, UiStyle.White, new Color32(24, 18, 14, 255));
            var cell = UiKit.Slot(row.Words, 7, 2, 26, false, "cell" + i);
            cell.Draggable = false;
            void Buy(ItemSlot s) { _buy = true; Click(s); _buy = false; }
            cell.LeftClick = cell.RightClick = Buy;
            cell.Accepts = SellsHere;
            cell.Dropped = (target, source) => { if (SellsHere(target, source)) SellFrom(source.View, source); };
            float right = wide - 14;
            var name = Write(row.Words, 43, 0, 212, RowH, "", Letters, Cream, TextAnchor.MiddleLeft, false, "name");
            var note = Write(row.Words, right - 300, 0, 228, RowH, "", 13, Loss, TextAnchor.MiddleRight, true, "note");
            var price = Write(row.Words, right - 90, 0, 90, RowH, "", Letters + 1, Gold, TextAnchor.MiddleRight, true, "price");
            foreach (var t in new[] { name, note, price }) Outlined(t);
            row.Lay(name, null, null);
            row.Face.gameObject.AddComponent<RowCell>().Cell = cell;
            UiTooltip.Attach(row.Face, () => cell.Tooltip ?? "");
            _shelfKeys.Add(row.Answer, () => Buy(cell));
            Window.Know(row.Face);
            _cells.Add(cell);
            _rowName.Add(name);
            _rowNote.Add(note);
            _rowPrice.Add(price);
            _rowBoard.Add(row.Answer);
        }

        /// <summary>Smaller letters down to 11, then a cut with an ellipsis; true when it was cut.</summary>
        static bool Shorten(Text t, float width)
        {
            Smaller(t, width, 11);
            string words = t.text;
            for (int n = words.Length - 1; n > 0 && t.preferredWidth > width; n--) t.text = words.Substring(0, n).TrimEnd(' ', '/', '(') + "\u2026";
            return t.text != words;
        }

        void RefreshTimberShelf()
        {
            var tabs = new List<int>();
            int most = 0;
            foreach (int v in _views)
            {
                int n = UiData.Items(v).Count;
                if (n == 0 && v != ShopView) continue;
                tabs.Add(v);
                most = Mathf.Max(most, n);
            }
            bool cargo = _views.Contains(ViewId.TradeGoods);
            int rows = Mathf.Clamp(most, 4, cargo ? MostRows - 1 : MostRows);
            string laid = string.Join(",", tabs) + " " + _tab + " " + rows + " " + (most > rows) + " " + cargo + " " + _npc + " " + Loc.Language + " " + Letters;
            if (laid != _shelfLaid) { _shelfLaid = laid; LayShelf(tabs, rows, most > rows, cargo); }
            int view = ShopView, silver = UiData.Self != null ? UiData.Self.Int("Money") : 0;
            var items = UiData.Items(view);
            int last = Mathf.Max(0, items.Count - rows);
            _scrollRow = Mathf.Clamp(_scrollRow, 0, last);
            for (int i = 0; i < rows; i++)
            {
                int k = _scrollRow + i;
                bool has = k < items.Count;
                _rowBoard[i].Off = !has;
                if (!has)
                {
                    _cells[i].Clear();
                    _rowName[i].text = _rowNote[i].text = _rowPrice[i].text = "";
                    continue;
                }
                var item = items[k].Value;
                int price = PriceOf(view, items[k].Key, item), amount = UiText.Int(item, "Amount", 1);
                _cells[i].View = view;
                _cells[i].Index = items[k].Key;
                string why = view == ViewId.TradeGoods ? WhyNot(item, price, silver, UiData.Items(ViewId.Cargo).Count)
                    : price > silver ? Loc.Tr("too little silver") : ItemUsability.Reason(item);
                _rowNote[i].text = why;
                _rowNote[i].fontSize = 13;
                _rowPrice[i].text = price > 0 ? UiText.Money(price) : "";
                _rowPrice[i].color = price > silver ? new Color32(176, 172, 160, 255) : Gold;
                _rowPrice[i].fontSize = Letters + 1;
                _rowName[i].text = (amount > 1 ? amount + " \u00d7 " : "") + Loc.Tr(UiText.ItemName(item));
                _rowName[i].fontSize = Letters;
                float room = _rowBoard[i].GetComponent<RectTransform>().sizeDelta.x - 14 - Mathf.Max(64, _rowPrice[i].preferredWidth + 10) - 43;
                _rowNote[i].rectTransform.anchoredPosition = new Vector2(43 + room - 228, 0);
                // "needs Mining / Timber-felling / Planting / Fishing 1" lay over the name: smaller, then cut, the whole of it in the tip
                // a short name leaves the reason more room
                bool cut = Shorten(_rowNote[i], Mathf.Min(228f, Mathf.Max(room * 0.45f, room - _rowName[i].preferredWidth - 10)));
                _cells[i].Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item, true) + (cut ? "\n<color=#ff7a3c>" + why + "</color>" : ""));
                Shorten(_rowName[i], room - (why.Length > 0 ? _rowNote[i].preferredWidth + 10 : 0));
            }
            Follow(_shelfTrack, _scrollRow, rows, items.Count);
            _sellPlank.Answer.Chosen = _sell;
            _repairPlank.Answer.Chosen = _repair;
            VcoCursor.Mode = _sell ? 16 : _repair ? 17 : (int?)null;
            VcoCursor.ModeApplies = s => !_cells.Contains(s) && (IsOwnView(s.View) || IsMineCell(s) && _sell);
            _shelfPurse.text = _sell ? Loc.Tr("Click an article in your bag.") : string.Format(Loc.Tr("Your silver: {0}"), UiText.Money(silver));
            _shelfPurse.fontSize = 16;
            Smaller(_shelfPurse, 250, 11);
            var crates = UiData.Items(ViewId.Cargo);
            for (int i = 0; i < _cargoCells.Count; i++)
            {
                var pair = crates.Find(p => p.Key == i + 1);
                if (pair.Value == null) { _cargoCells[i].Clear(); continue; }
                _cargoCells[i].View = ViewId.Cargo;
                _cargoCells[i].Index = pair.Key;
                _cargoCells[i].Set(UiData.ItemIcon(pair.Value), UiText.Int(pair.Value, "Amount", 1), pair.Value, UiText.ItemTooltip(pair.Value));
            }
        }

        internal override bool HasArrows => _woodShelf;

        internal override bool KeyIn(string key)
        {
            if (!_woodShelf) return false;
            if (MarketOnly) return _marketKeys.Press(key);
            int at = _shelfKeys.At;
            switch (key)
            {
                case "left": case "right":
                {
                    for (int i = 1; i <= _views.Count; i++)
                    {
                        int next = ((_tab + (key == "right" ? i : -i)) % _views.Count + _views.Count) % _views.Count;
                        if (UiData.Items(_views[next]).Count == 0) continue;
                        if (next == _tab) return true;
                        _tab = next;
                        break;
                    }
                    _picked = true;
                    _scrollRow = 0;
                    Refresh();
                    return true;
                }
                case "pageup": Scroll(_scrollRow - _rowsLaid); return true;
                case "pagedown": Scroll(_scrollRow + _rowsLaid); return true;
                case "down" when at == _rowsLaid - 1 && _scrollRow + _rowsLaid < UiData.Items(ShopView).Count: Scroll(_scrollRow + 1); return true;
                case "up" when at == 0 && _scrollRow > 0: Scroll(_scrollRow - 1); return true;
                default: return _shelfKeys.Press(key);
            }
        }
    }
}

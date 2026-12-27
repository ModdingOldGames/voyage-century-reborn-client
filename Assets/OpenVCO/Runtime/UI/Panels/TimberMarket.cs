using System.Collections.Generic;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Trader's window in ship's timber (with the new conversation window; the classic one keeps DlgBourse.xml): the goods
    /// for sale one below the other with their whole names, and under them the crates in the player's hold. A row is a click
    /// target like its picture. The cells are the same ones the classic window has, so buying, selling, dragging and tooltips
    /// are the same code (ShopPanel.cs).
    /// </summary>
    public sealed partial class ShopPanel
    {
        const float MarketW = 520, RowH = 30, RowAt = 19, RowWide = MarketW - 2 * RowAt, PriceRight = 368, OldRight = RowWide - 14;
        static readonly Color Cream = new Color32(246, 230, 187, 255), Quiet = new Color32(220, 203, 156, 255), Gold = new Color32(255, 220, 110, 255),
            Gain = new Color32(158, 232, 130, 255), Loss = new Color32(255, 150, 128, 255), PaperInk = new Color32(43, 28, 14, 255);

        VcoWindow _timber;
        RectTransform _timberBody;
        Text _purse, _hint;
        string _laid;

        /// <summary>The other look was chosen in the Control Panel.</summary>
        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            if (_market != null) Object.Destroy(_market.gameObject);
            _market = null;
            _bourse = _timber = null;
            _laid = null;
            foreach (var cells in new[] { _goodsCells, _cabinCells, _cells, _cargoCells }) cells.Clear();
            foreach (var texts in new[] { _goodsBadge, _cabinBadge, _goodsName, _goodsBuy, _goodsPrice, _cabinName, _cabinBuy, _cabinCost }) texts.Clear();
            _shelfBar = null;
            _shelfBody = null;
            _shelfTrack = null;
            _shelfLaid = null;
            _titleDraw = null;
            _hint = null;
            Dispose();
        }

        void BuildTimberMarket()
        {
            _timber = UiKit.Panel("market", "", MarketW, 560, ConversationView.X, ConversationView.Y, false);
            foreach (Transform child in _timber.transform) child.gameObject.SetActive(false);
            UiKit.Paint(_timber.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            _timber.CloseRequested += Dismiss;
            _market = (RectTransform)_timber.transform;
            _market.gameObject.SetActive(false);
        }

        void LayMarket(int goods, int crates)
        {
            if (_timberBody != null) { _timberBody.gameObject.SetActive(false); Object.Destroy(_timberBody.gameObject); }
            foreach (var cells in new[] { _goodsCells, _cabinCells }) cells.Clear();
            foreach (var texts in new[] { _goodsBadge, _cabinBadge, _goodsName, _goodsBuy, _goodsPrice, _cabinName, _cabinBuy, _cabinCost }) texts.Clear();
            _marketKeys.Clear();
            _timberBody = UiKit.Stretch(_market, "body");
            float y = Inner + Head + 1;
            y = Heads(y, Loc.Tr("Goods for sale"), Loc.Tr("You pay each"), Loc.Tr("List price"), out _taxText);
            for (int i = 0; i < goods; i++, y += RowH) GoodsRow("goods" + i, y, false);
            y = Heads(y + 5, "", Loc.Tr("You get each"), Loc.Tr("You paid"), out _cabinCaption);
            for (int i = 0; i < crates; i++, y += RowH) GoodsRow("cabin" + i, y, true);
            if (crates == 0)
            {
                Outlined(Write(_timberBody, RowAt + 14, y, RowWide - 28, RowH, Loc.Tr(GoodsInBag() ? "Click trade goods in your bag to sell them." : "Your hold is empty."), 15, Quiet, TextAnchor.MiddleLeft));
                y += RowH;
            }
            y += 9;
            // what the goods are: the picture and words of buyview.ini, on parchment
            const float paperH = 62;
            var paper = UiKit.Node(_timberBody, "paper", RowAt + 3, y, RowWide - 6, paperH);
            _balePicture = UiKit.Image(paper, "picture", 6, 5, 52, 52, null);
            _balePicture.preserveAspect = true;
            _balePicture.enabled = false;
            _baleText = Write(paper, 66, 4, RowWide - 6 - 76, paperH - 8, "", 15, PaperInk, TextAnchor.MiddleLeft, false, "intro");
            _baleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hint = Write(paper, 14, 4, RowWide - 34, paperH - 8, Loc.Tr("Point at goods to read about them. Click them to buy or sell."), 15, PaperInk, TextAnchor.MiddleCenter, false, "hint", pitch: 19);
            _baleShown = null;
            Sheet(paper, RowWide - 6, paperH);
            y += paperH + 8;
            _purse = Write(_timberBody, RowAt + 14, y, 220, 34, "", 16, Gold, TextAnchor.MiddleLeft, true, "purse");
            Outlined(_purse);
            var back = Button(_timberBody, "btnBack", MarketW - RowAt - 226, y, 226, 34, Loc.Tr("Back"), Dismiss);
            _marketKeys.Add(back.Answer, Dismiss);
            _timber.Know(back.Face);
            y += 34 + 4 + Inner;
            var npc = Client?.World.Find(_npc);
            Frame(_timberBody, MarketW, y, npc, Client != null ? Loc.Tr(UiData.SceneName(Client.World.SceneId) ?? "") : "");
            Timber(_timberBody, MarketW, y);
            Close(_timberBody, MarketW, Dismiss, "Back");
            ItemDropZone.Cover(_timberBody, MarketW, y, "Put it down here to sell it", TraderTakes, source => SellFrom(source.View, source));
            _market.sizeDelta = new Vector2(MarketW, y);
            // as high as it must be to end above the chat, unless the player moved it
            if (Mathf.Abs(_market.anchoredPosition.x - ConversationView.X) < 0.5f)
                _market.anchoredPosition = new Vector2(ConversationView.X, -Mathf.Clamp(592 - y, 24f, ConversationView.Y));
            UiDragHandle.Clamp(_market);
        }

        /// <summary>Trade goods in the bag, which the hold list does not show.</summary>
        static bool GoodsInBag()
        {
            foreach (var pair in UiData.Items(ViewId.BagItems)) if (UiText.Int(pair.Value, "ItemType") == 14) return true;
            return false;
        }

        /// <summary>The line over a list: what it is, and what its two prices are. Returns the y below it.</summary>
        float Heads(float y, string title, string price, string old, out Text free)
        {
            var name = Write(_timberBody, RowAt + 8, y, 236, 24, title, 17, Color.white, TextAnchor.MiddleLeft, true, "head", heading: true);
            name.gameObject.AddComponent<TextGradient>();
            Outlined(name);
            var first = Write(_timberBody, RowAt + PriceRight - 110, y + 3, 110, 20, price, 14, Gold, TextAnchor.MiddleRight, true);
            var second = Write(_timberBody, RowAt + OldRight - 96, y + 3, 96, 20, old, 13, Quiet, TextAnchor.MiddleRight);
            Smaller(first, 110, 10);
            Smaller(second, 96, 10);
            Outlined(first);
            Outlined(second);
            free = title.Length > 0 ? Write(_timberBody, RowAt + 12 + Mathf.Min(170, name.preferredWidth), y + 3, 80, 20, "", 13, Quiet, TextAnchor.MiddleLeft) : name;
            if (title.Length > 0) Outlined(free);
            return y + 25;
        }

        void GoodsRow(string name, float y, bool mine)
        {
            var row = Board(_timberBody, name + "Row", RowAt, y, RowWide, RowH, "board");
            UiKit.Image(row.Words, "well", 6, 1, 28, 28, UiStyle.White, new Color32(24, 18, 14, 255));
            var cell = UiKit.Slot(row.Words, 7, 2, 26, false, name);
            cell.Draggable = false;
            System.Action<ItemSlot> use;
            if (mine) use = s => { ShowBale(s); SellFrom(ViewId.Cargo, s); };
            else
            {
                use = s => { ShowBale(s); _buy = true; Click(s); _buy = false; };
                cell.Accepts = SellsHere;
                cell.Dropped = (target, source) => { if (SellsHere(target, source)) SellFrom(source.View, source); };
            }
            cell.LeftClick = use;
            cell.RightClick = use;
            var title = Write(row.Words, 43, 0, 212, RowH, "", 16, Cream, TextAnchor.MiddleLeft, false, "name");
            var mark = Write(row.Words, 100, 0, PriceRight - 168, RowH, "", 13, Gain, TextAnchor.MiddleRight, true, "mark");
            var price = Write(row.Words, PriceRight - 90, 0, 90, RowH, "", 17, Gold, TextAnchor.MiddleRight, true, "price");
            var old = Write(row.Words, OldRight - 90, 0, 90, RowH, "", 14, Quiet, TextAnchor.MiddleRight, false, "old");
            foreach (var t in new[] { title, mark, price, old }) Outlined(t);
            row.Lay(title, old, null);
            row.Answer.Hover = on => { row.Answer.Lit = on; if (on) ShowBale(cell); };
            row.Face.gameObject.AddComponent<RowCell>().Cell = cell;
            _marketKeys.Add(row.Answer, () => use(cell));
            UiTooltip.Attach(row.Face, () => cell.Tooltip ?? "");
            _timber.Know(row.Face);
            (mine ? _cabinCells : _goodsCells).Add(cell);
            (mine ? _cabinBadge : _goodsBadge).Add(mark);
            (mine ? _cabinName : _goodsName).Add(title);
            (mine ? _cabinBuy : _goodsBuy).Add(price);
            (mine ? _cabinCost : _goodsPrice).Add(old);
        }

        /// <summary>A row's name and the word beside it share the room before the price; the name gives way.</summary>
        static void Fit(Text name, string words, Text mark)
        {
            name.text = words;
            name.fontSize = 16;
            Smaller(name, PriceRight - 68 - 43 - (mark.text.Length > 0 ? mark.preferredWidth + 10 : 0), 11);
        }

        /// <summary>Why these goods cannot be bought now, as the server's MostBuyable decides; "" when they can.</summary>
        static string WhyNot(IDictionary<string, object> item, int price, int silver, int crates)
        {
            if (ItemUsability.GoodsAboveTrade(item, ItemUsability.Current)) return string.Format(Loc.Tr("needs {0} {1}"), Loc.Tr("Purchasing"), UiText.Int(item, "Level"));
            if (price > silver) return Loc.Tr("too little silver");
            var ship = UiData.Item(ViewId.Ship, 1);
            int most = ship != null ? UiText.Int(ship, "S/LoadMax") : 0;
            if (most > 0 && UiText.Float(ship, "S/Load") + UiText.Float(item, "Weight") > most) return Loc.Tr("no room in the hold");
            if (crates >= ViewId.CargoSlots)
            {
                foreach (var crate in UiData.Items(ViewId.Cargo)) if (UiText.Str(crate.Value, "Name") == UiText.Str(item, "Name")) return "";
                return Loc.Tr("no room in the hold");
            }
            return "";
        }

        void RefreshTimberMarket()
        {
            var goods = UiData.Items(ViewId.TradeGoods);
            var cargo = UiData.Items(ViewId.Cargo);
            int n = Mathf.Min(goods.Count, 6), crates = Mathf.Min(cargo.Count, ViewId.CargoSlots);
            string laid = n + " " + crates + " " + _npc + " " + Loc.Language;
            if (laid != _laid) { _laid = laid; LayMarket(n, crates); }
            int silver = UiData.Self != null ? UiData.Self.Int("Money") : 0;
            for (int i = 0; i < n; i++)
            {
                var item = goods[i].Value;
                int price = PriceOf(ViewId.TradeGoods, goods[i].Key, item), list = _goodsPrices.TryGetValue(goods[i].Key, out int m) && m > 0 ? m : price;
                _goodsCells[i].View = ViewId.TradeGoods;
                _goodsCells[i].Index = goods[i].Key;
                _goodsCells[i].Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item, true));
                _goodsPrice[i].text = list > 0 ? UiText.Money(list) : "";
                int discount = _goodsDiscount.TryGetValue(goods[i].Key, out int d) ? d : 0;
                string why = WhyNot(item, price, silver, crates);
                _goodsBadge[i].text = why.Length > 0 ? why : discount > 0 ? "-" + discount + "%" : "";
                _goodsBadge[i].color = why.Length > 0 ? Loss : Gain;
                _goodsBuy[i].text = price > 0 ? UiText.Money(price) : "";
                _goodsBuy[i].color = why.Length > 0 ? new Color32(176, 172, 160, 255) : Gold;
                Fit(_goodsName[i], Loc.Tr(UiText.ItemName(item)), _goodsBadge[i]);
            }
            _taxText.text = _tax > 0 ? string.Format(Loc.Tr("Tax {0}%"), _tax) : "";
            var self = UiData.Self;
            string ship = self != null ? self.Text("S/Name") : "";
            if (ship.Length == 0 && self != null) ship = self.Text("ShipName");
            _cabinCaption.text = ship.Length > 0 ? string.Format(Loc.Tr("Hold: {0}"), ship) : Loc.Tr("Your hold");
            _cabinCaption.fontSize = 17;
            Smaller(_cabinCaption, 236, 12);
            for (int i = 0; i < crates; i++)
            {
                var item = cargo[i].Value;
                int amount = UiText.Int(item, "Amount", 1), offer = UiText.Int(item, "ShowPrice"), cost = UiText.Int(item, "Cost");
                _cabinCells[i].View = ViewId.Cargo;
                _cabinCells[i].Index = cargo[i].Key;
                _cabinCells[i].Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item));
                _cabinBuy[i].text = offer > 0 ? UiText.Money(offer) : "";
                _cabinBuy[i].color = offer > cost ? Gain : offer < cost ? Loss : Cream;
                _cabinCost[i].text = cost > 0 ? UiText.Money(cost) : "";
                // gain or loss of a crate in figures too, for eyes that do not tell the two colours apart
                _cabinBadge[i].text = offer > 0 && cost > 0 && offer != cost ? (offer > cost ? "+" : "\u2212") + UiText.Money(Mathf.Abs(offer - cost)) : "";
                _cabinBadge[i].color = offer > cost ? Gain : Loss;
                Fit(_cabinName[i], amount + " \u00d7 " + Loc.Tr(UiText.ItemName(item)), _cabinBadge[i]);
            }
            _purse.text = string.Format(Loc.Tr("Your silver: {0}"), UiText.Money(self != null ? self.Int("Money") : 0));
            _purse.fontSize = 16;
            Smaller(_purse, 216, 11);
        }
    }
}

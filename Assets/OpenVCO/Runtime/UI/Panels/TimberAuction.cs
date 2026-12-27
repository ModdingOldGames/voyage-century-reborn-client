using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The auction house in ship's timber (with the new conversation window). The commands, tables and views are the classic
    /// window's (Feeds070Panels.cs); prices are the price of one piece on both pages (server AuctionLot.Price), and the house takes
    /// no fee. The Buy page shows no time left, because the server sends none for other captains' lots.
    /// </summary>
    public sealed partial class AuctionPanel
    {
        const float W = 640, At = 20, Wide = W - 2 * At, RowH = 30;
        const int BuyRows = 7, SellRows = 10;
        bool _wood;
        string _laid;
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();
        readonly Dictionary<string, string> _typed = new Dictionary<string, string>();
        readonly List<InputField> _boxes = new List<InputField>();
        readonly List<(Plank Row, ItemSlot Cell, Text Name, Text A, Text B, Text C)> _lots = new List<(Plank, ItemSlot, Text, Text, Text, Text)>();
        Text _page, _lot, _total, _why, _purse, _count;
        Plank _buyPlank, _offerPlank, _pricePlank, _backPlank;
        static readonly Color Cream = new Color32(246, 230, 187, 255), Gilt = new Color32(255, 220, 110, 255), Pale = new Color32(214, 202, 168, 255),
            Bad = new Color32(255, 150, 120, 255), Ink = new Color32(43, 28, 14, 255);

        /// <summary>The auction house stands at the bank clerk's counter: Back leads to his talk, and walking away closes it.</summary>
        protected internal override int MenuNpc => _wood ? TiedTo : 0;
        protected override void OnWalkedAway() { Feeds.Send("AskPostSellClose"); ByeToTiedNpc(); }

        internal override bool HasArrows => _wood;
        internal override void Restyle()
        {
            if (Window == null) return;
            Hide();
            _sellIcons.Clear();
            _buyIcons.Clear();
            _consign = null;
            _body = null;
            _laid = null;
            Dispose();
        }

        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            switch (key)
            {
                case "left": case "right": Page(!_sell); return true;
                case "pageup": if (!_sell) Turn("AskPostSellPrev "); return true;
                case "pagedown": if (!_sell) Turn("AskPostSellNext "); return true;
                default: return _keys.Press(key);
            }
        }

        VcoWindow BuildTimber()
        {
            _laid = null;
            _x = ConversationView.X;
            var w = Bare("dlgLeaveExchange", W, 560, _x, 60);
            w.CloseRequested += () => Feeds.Send("AskPostSellClose");
            return w;
        }

        void ShowBag()
        {
            if (_wood && _sell && !Ui.Panel<InventoryPanel>().IsOpen) Ui.Panel<InventoryPanel>().Show();
        }

        void Leave() => Window.RequestClose();

        void Page(bool sell)
        {
            _sell = sell;
            _keys.Light(-1);
            Feeds.Send(sell ? "AskPostSellPageSell" : "AskPostSellPageSearch");
            Refresh();
            ShowBag();
        }

        void Turn(string verb)
        {
            _selBuy = 0;
            _advanced = _quality > 0 || Feeds.Input(Window, "inputLevelFrom").Trim().Length > 0 || Feeds.Input(Window, "inputLevelEnd").Trim().Length > 0;
            Feeds.Send(verb + Criteria());
        }

        InputField Box(string name, float x, float y, float wide, bool number, int limit, Action enter = null)
        {
            var box = Entry(_body, name, x, y, wide, number, limit);
            if (_typed.TryGetValue(name, out string had)) box.text = had;
            box.onValueChanged.AddListener(s => { _typed[name] = s; Figures(); });
            if (enter != null) OnEnter(box, enter);
            Window.Add(name, (RectTransform)box.transform);
            _boxes.Add(box);
            return box;
        }

        /// <summary>A word in front of a control; returns where the control begins.</summary>
        float Word(float x, float y, string english, float most)
        {
            var t = Write(_body, x, y, most, 30, Loc.Tr(english), 15, Pale, TextAnchor.MiddleLeft);
            Smaller(t, most, 10);
            Outlined(t);
            return x + Mathf.Min(most, t.preferredWidth) + 7;
        }

        Plank Act(string name, float x, float y, float wide, string words, Action go, float high = 30)
        {
            var plank = Button(_body, name, x, y, wide, high, words, go);
            _keys.Add(plank.Answer, go);
            Window.Know(plank.Face);
            return plank;
        }

        string QualityWords() => _quality == 0 ? Loc.Tr("Any quality") : string.Format(Loc.Tr("{0} or better"), Loc.Tr(UiText.Get("CtrlT0000151" + (2 + _quality))));

        float _x = ConversationView.X;

        void Lay()
        {
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _boxes.Clear();
            _lots.Clear();
            _sellIcons.Clear();
            _buyIcons.Clear();
            _buyPlank = _offerPlank = _pricePlank = _backPlank = null;
            _consign = null;
            _body = UiKit.Stretch(Window.transform, "body");
            float y = Inner + 48;
            for (int i = 0; i < 2; i++)
            {
                bool sell = i == 1;
                var plank = Button(_body, sell ? "radioSell" : "radioBuy", At + i * (Wide / 2 + 2), y, Wide / 2 - 2, 30, Loc.Tr(sell ? "Sell" : "Buy"), () => Page(sell));
                plank.Answer.Chosen = sell == _sell;
                Window.Know(plank.Face);
            }
            y += 36;
            y = _sell ? LaySell(y) : LayBuy(y);
            y += 34 + 4 + Inner;
            Frame(_body, W, y, null, null);
            Title(_body, W - 26, Loc.Tr("Auction House"));
            Timber(_body, W, y);
            Close(_body, W, Leave, "Close");
            var frame = (RectTransform)Window.transform;
            frame.sizeDelta = new Vector2(W, y);
            if (Mathf.Abs(frame.anchoredPosition.x - _x) < 0.5f) // else it was moved by hand
            {
                // on a 4:3 screen the page for selling makes room for the bag, which articles are taken from
                _x = _sell ? Mathf.Clamp(((RectTransform)frame.parent).rect.width - 344 - W, 8, ConversationView.X) : ConversationView.X;
                frame.anchoredPosition = new Vector2(_x, frame.anchoredPosition.y);
            }
            UiDragHandle.Clamp((RectTransform)Window.transform);
        }

        void Head(float x, float y, float wide, string english, TextAnchor side)
        {
            var t = Write(_body, x, y, wide, 22, Loc.Tr(english), 14, Gilt, side, true);
            Smaller(t, wide, 9);
            Outlined(t);
        }

        void Lot(int i, float y, float price, float a, float b, Action pick, Action twice, Action<ItemSlot> right)
        {
            var row = Board(_body, "lot" + i, At, y, Wide, RowH, "board");
            UiKit.Image(row.Words, "well", 6, 1, 28, 28, UiStyle.White, new Color32(24, 18, 14, 255));
            var cell = UiKit.Slot(row.Words, 7, 2, 26, false, "lotCell" + i);
            cell.Index = i + 1;
            cell.Draggable = false;
            cell.LeftClick = _ => pick();
            if (twice != null) cell.DoubleClick = _ => twice();
            if (right != null) cell.RightClick = right;
            Text Column(float edge, float wide, Color tone, bool bold)
            {
                var t = Write(row.Words, edge - At - wide, 0, wide, RowH, "", 15, tone, TextAnchor.MiddleRight, bold);
                Outlined(t);
                return t;
            }
            var name = Write(row.Words, 43, 0, 200, RowH, "", ClientConfig.Current.ConversationTextSize > 0 ? 18 : 16, Cream, TextAnchor.MiddleLeft);
            Outlined(name);
            var lot = (row, cell, name, Column(price, 100, Gilt, true), Column(a, 70, Cream, false), b > 0 ? Column(b, 120, Pale, false) : null);
            row.Lay(name, null, null);
            row.Face.gameObject.AddComponent<RowCell>().Cell = cell;
            UiTooltip.Attach(row.Face, () => cell.Tooltip ?? "");
            _keys.Add(row.Answer, pick);
            Window.Know(row.Face);
            _lots.Add(lot);
        }

        const float Price = At + 372, Left = At + 452, Seller = At + Wide - 12, SellPrice = At + 480, SellTime = At + Wide - 12;

        float LayBuy(float y)
        {
            void Search() => Turn("AskPostSellSearch ");
            float x = Word(At + 4, y, "Name", 60);
            Box("inputNameSearch", x, y, 158 - (x - At), false, 32, Search);
            x = Word(At + 170, y, "Level", 56);
            Box("inputLevelFrom", x, y, 42, true, 3, Search);
            Outlined(Write(_body, x + 42, y, 14, 30, "\u2013", 15, Pale, TextAnchor.MiddleCenter));
            Box("inputLevelEnd", x + 56, y, 42, true, 3, Search);
            Plank quality = null;
            x += 106;
            quality = Act("btnQuality", x, y, At + Wide - 116 - x, QualityWords(), () => { _quality = (_quality + 1) % 5; _laid = null; Refresh(); });
            UiTooltip.Attach(quality.Face, () => Loc.Tr("Click for the next quality"));
            Act("btnBuySearch", At + Wide - 112, y, 112, Loc.Tr("Search"), Search);
            y += 34;
            Head(At + 43, y, 200, "Article", TextAnchor.MiddleLeft);
            Head(Price - 110, y, 110, "Price each", TextAnchor.MiddleRight);
            Head(Left - 70, y, 70, "Pieces", TextAnchor.MiddleRight);
            Head(Seller - 120, y, 120, "Seller", TextAnchor.MiddleRight);
            y += 22;
            for (int i = 0; i < BuyRows; i++, y += RowH)
            {
                int k = i;
                Lot(i, y, Price, Left, Seller, () => SelectBuy(k + 1), () => { SelectBuy(k + 1); Buy(); }, null);
                _buyIcons.Add(_lots[i].Cell);
            }
            y += 4;
            Act("btnPrePage", At, y, 130, Loc.Tr("Previous page"), () => Turn("AskPostSellPrev "));
            _page = Write(_body, At + 140, y, Wide - 280, 30, "", 15, Pale, TextAnchor.MiddleCenter);
            Outlined(_page);
            Act("btnNextPage", At + Wide - 130, y, 130, Loc.Tr("Next page"), () => Turn("AskPostSellNext "));
            y += 38;
            var paper = UiKit.Node(_body, "paper", At + 4, y, Wide - 8, 52);
            _lot = Write(paper, 14, 2, Wide - 36, 24, "", 16, Ink, TextAnchor.MiddleLeft, true);
            _why = Write(paper, 14, 26, Wide - 36, 22, "", 15, new Color32(142, 28, 16, 255), TextAnchor.MiddleLeft);
            Sheet(paper, Wide - 8, 52);
            y += 60;
            x = Word(At + 4, y, "Amount", 70);
            void Step(int by) { var box = Window.Get<InputField>("inputBuyAmount"); box.text = Mathf.Clamp(Amount() + by, 1, Mathf.Max(1, Most())).ToString(CultureInfo.InvariantCulture); }
            Act("btnLess", x, y, 30, "\u2212", () => Step(-1));
            Box("inputBuyAmount", x + 34, y, 58, true, 5, Buy);
            Act("btnMore", x + 96, y, 30, "+", () => Step(1));
            Act("btnAll", x + 130, y, 62, Loc.Tr("All"), () => Window.Get<InputField>("inputBuyAmount").text = Mathf.Max(1, Most()).ToString(CultureInfo.InvariantCulture));
            float locked = x + 204;
            if (PickedLocked)
            {
                locked = Word(locked, y, "Password", 84);
                Box("inputBuyPwd", locked, y, At + Wide - locked - 2, false, 16, Buy);
            }
            y += 34;
            _total = Write(_body, At + 6, y, Wide / 2 - 10, 24, "", 16, Gilt, TextAnchor.MiddleLeft, true);
            _purse = Write(_body, At + Wide / 2, y, Wide / 2 - 8, 24, "", 16, Cream, TextAnchor.MiddleRight);
            Outlined(_total);
            Outlined(_purse);
            y += 28;
            _buyPlank = Act("btnLeaveBuy", At, y, Wide / 2 - 2, Loc.Tr("Buy"), Buy, 34);
            Act("btnBack", At + Wide / 2 + 2, y, Wide / 2 - 2, Loc.Tr("Back"), Leave, 34);
            return y;
        }

        float LaySell(float y)
        {
            var paper = UiKit.Node(_body, "paper", At + 4, y, Wide - 8, 56);
            _lot = Write(paper, 66, 4, Wide - 90, 24, "", 16, Ink, TextAnchor.MiddleLeft, true);
            _why = Write(paper, 66, 28, Wide - 90, 22, "", 14, Ink, TextAnchor.MiddleLeft);
            Sheet(paper, Wide - 8, 56);
            UiKit.Image(paper, "well", 11, 7, 42, 42, UiStyle.White, new Color32(24, 18, 14, 255));
            _consign = UiKit.Slot(paper, 12, 8, 40, false, "consign");
            _consign.View = 40;
            _consign.Index = 1;
            _consign.Draggable = false; // the article stays in the bag until it is offered
            _consign.Dropped = (target, source) => { if (source.HasItem) Feeds.Send("AskPostSellPut " + source.View + " " + source.Index); };
            _consign.RightClick = s => { if (s.HasItem) Feeds.Send("Select 40 0 1"); };
            Window.Know(_consign);
            y += 64;
            float x = Word(At + 4, y, "Price each", 96);
            Box("inputMoney", x, y, 98, true, 9, Offer);
            x += 106;
            for (int i = 0; i < 2; i++)
            {
                int hours = 24 * (i + 1);
                var plank = Act("hours" + hours, x, y, 88, string.Format(Loc.Tr("{0} hours"), hours), () => { _hours = hours; _laid = null; Refresh(); });
                plank.Answer.Chosen = _hours == hours;
                x += 92;
            }
            x = Word(x + 4, y, "Password", 84);
            Box("inputPwd", x, y, At + Wide - x - 2, false, 16, Offer);
            UiTooltip.Attach(_boxes[_boxes.Count - 1].GetComponent<Graphic>(), () => Loc.Tr("Only those who know the password can buy. Leave it empty to sell to everyone."));
            y += 34;
            _total = Write(_body, At + 6, y, Wide - 220, 32, "", 15, Gilt, TextAnchor.MiddleLeft, true);
            Outlined(_total);
            _purse = null;
            _offerPlank = Act("btnLeaveSell", At + Wide - 206, y, 206, Loc.Tr("Offer for sale"), Offer, 32);
            y += 36;
            _count = Write(_body, At + 12, y, 240, 22, "", 14, Gilt, TextAnchor.MiddleLeft, true);
            Outlined(_count);
            Head(SellPrice - 120, y, 120, "Price each", TextAnchor.MiddleRight);
            Head(SellTime - 100, y, 100, "Time left", TextAnchor.MiddleRight);
            y += 22;
            for (int i = 0; i < SellRows; i++, y += RowH)
            {
                int k = i;
                Lot(i, y, SellPrice, SellTime, 0, () => SelectSell(k + 1), null, _ => { if (Find(41, k + 1) != null) Unsell(k + 1); });
                _sellIcons.Add(_lots[i].Cell);
            }
            y += 6;
            float each = (Wide + 4) / 3 - 4;
            _pricePlank = Act("btnChangePrice", At, y, each, Loc.Tr("Change price"), ChangePrice, 34);
            _backPlank = Act("btnTakeBack", At + each + 4, y, each, Loc.Tr("Take back"), () =>
            {
                if (Find(41, _selSell) == null) Ui.Panel<MessageBoxPanel>().Info("Choose one of your lots in the list first.");
                else Unsell(_selSell);
            }, 34);
            Act("btnBack", At + 2 * (each + 4), y, each, Loc.Tr("Back"), Leave, 34);
            return y;
        }

        bool PickedLocked => !_sell && _selBuy > 0 && Find(40, _selBuy) is { } r && r.Cell(5).Trim().Length > 0;
        int Amount() => int.TryParse(Feeds.Input(Window, "inputBuyAmount"), out int n) && n > 0 ? n : 1;
        int Most() => _selBuy > 0 && Find(40, _selBuy) is { } r && int.TryParse(r.Cell(4), out int n) ? n : 0;
        static long Number(string s) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;

        /// <summary>The totals and what stands in the way of them, while amounts and prices are typed.</summary>
        void Figures()
        {
            if (_body == null || _total == null) return;
            long silver = UiData.Self?.Int("Money") ?? 0;
            if (_sell)
            {
                var held = UiData.Item(40, 1) ?? ItemAt(40, 1);
                long each = Number(Feeds.Input(Window, "inputMoney").Trim());
                _total.text = held != null && each > 0 ? string.Format(Loc.Tr("All sold: {0} silver. There is no fee."), UiText.Money(each * UiText.Int(held, "Amount", 1))) : Loc.Tr("The auction house takes no fee.");
                _total.fontSize = 15;
                Smaller(_total, Wide - 220, 10);
                return;
            }
            var row = _selBuy > 0 ? Find(40, _selBuy) : null;
            if (Most() > 0 && Amount() > Most() && Window.Get<InputField>("inputBuyAmount") is { } pieces)
            {
                pieces.text = Most().ToString(System.Globalization.CultureInfo.InvariantCulture); // never more than the lot holds
                pieces.MoveTextEnd(false);
                return; // the new number has counted already
            }
            int amount = Mathf.Min(Amount(), Mathf.Max(1, Most()));
            long cost = row != null ? Number(row.Cell(3)) * amount : 0;
            string mine = UiData.Self != null ? UiData.Self.Name : null;
            string why = row == null ? "" : mine != null && string.Equals(Feeds.Text(row.Cell(6)), mine, StringComparison.OrdinalIgnoreCase) ? Loc.Tr("This is your own lot.")
                : cost > silver ? Loc.Tr("Too little silver for this amount.")
                : PickedLocked && Feeds.Input(Window, "inputBuyPwd").Trim() != row.Cell(5).Trim() ? Loc.Tr("This lot is locked: type its password.") : "";
            // nothing in the way: what a Trader pays for the piece, before it is bought
            string pays = why.Length == 0 && row != null ? UiText.TraderPays(ItemAt(39, _selBuy)) : "";
            _why.text = why.Length > 0 ? why : pays;
            _why.color = why.Length > 0 ? (Color)new Color32(142, 28, 16, 255) : Ink;
            _why.fontSize = 15;
            Smaller(_why, Wide - 36, 10);
            _total.text = row != null ? string.Format(Loc.Tr("Total: {0} silver"), UiText.Money(cost)) : "";
            _purse.text = string.Format(Loc.Tr("Your silver: {0}"), UiText.Money(silver));
            foreach (var t in new[] { _total, _purse }) { t.fontSize = 16; Smaller(t, Wide / 2 - 10, 11); }
            _buyPlank.Answer.Off = row == null || why.Length > 0;
        }

        void RefreshTimber()
        {
            string laid = _sell + " " + PickedLocked + " " + _quality + " " + _hours + " " + Loc.Language + " " + ClientConfig.Current.ConversationTextSize;
            if (laid != _laid) { int lit = _keys.At; _laid = laid; Lay(); if (lit >= 0 && lit < _keys.Count) _keys.Light(lit); }
            int table = _sell ? 41 : 40, view = _sell ? 41 : 39, picked = _sell ? _selSell : _selBuy, own = 0;
            for (int i = 0; i < _lots.Count; i++)
            {
                var (row, cell, name, a, b, c) = _lots[i];
                var r = Find(table, i + 1);
                var item = r != null ? ItemAt(view, i + 1) : null;
                row.Answer.Off = r == null;
                row.Answer.Chosen = r != null && picked == i + 1;
                if (r == null)
                {
                    cell.Clear();
                    cell.Tooltip = "";
                    name.text = a.text = b.text = "";
                    if (c != null) c.text = "";
                    continue;
                }
                own++;
                bool locked = r.Cell(5).Trim().Length > 0;
                if (item != null) cell.Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item) + (_sell ? TipText.Hint("Right-click: take back") : ""));
                int many = item != null ? UiText.Int(item, "Amount", 1) : 1;
                string pet = UiText.PetInside(item);
                name.supportRichText = pet.Length > 0;
                name.lineSpacing = pet.Length > 0 ? 0.82f : 1;
                name.text = Loc.Tr(Feeds.Text(r.Cell(1))) + (_sell && many > 1 ? " \u00d7 " + many : "") + (pet.Length > 0 ? "\n<size=12><color=#e8c878>" + pet + "</color></size>" : "");
                a.text = UiText.Money(Number(r.Cell(3)));
                b.text = r.Cell(4).Trim();
                if (c != null) { c.text = Feeds.Text(r.Cell(6)); c.fontSize = 15; Smaller(c, 120, 10); }
                // a whistle with a pet takes both lines of the row
                name.fontSize = pet.Length > 0 ? 13 : ClientConfig.Current.ConversationTextSize > 0 ? 18 : 16;
                float room = (_sell ? SellPrice : Price) - At - 43 - Mathf.Max(60, a.preferredWidth) - 10;
                Lock(row, room, locked, out float taken);
                Smaller(name, room - taken, 11);
            }
            if (_sell)
            {
                var held = UiData.Item(40, 1) ?? ItemAt(40, 1);
                if (held != null)
                {
                    _consign.Set(UiData.ItemIcon(held), UiText.Int(held, "Amount", 1), held, UiText.ItemTooltip(held) + TipText.Hint("Right-click: take it out of the sale slot"));
                    _lot.text = UiText.Int(held, "Amount", 1) + " \u00d7 " + Loc.Tr(UiText.ItemName(held));
                    string pays = UiText.TraderPays(held);
                    _why.text = pays.Length > 0 ? pays : Loc.Tr("A right click takes it out again.");
                }
                else
                {
                    _consign.Clear();
                    _lot.text = Loc.Tr("Put an article from your bag here.");
                    _why.text = Loc.Tr("Drag it, or click it in the bag and then this slot.");
                }
                _why.fontSize = 14;
                Smaller(_why, Wide - 90, 10);
                _count.text = string.Format(Loc.Tr("Your lots: {0} of {1}"), own, SellRows);
                _offerPlank.Answer.Off = held == null || own >= SellRows;
                _pricePlank.Answer.Off = _backPlank.Answer.Off = Find(41, _selSell) == null;
            }
            else
            {
                int page = Feeds.SelfInt("PsSearchPage");
                _page.text = page > 0 ? string.Format(Loc.Tr("Page {0}"), page) : own == 0 ? Loc.Tr("No lot matches.") : "";
                var r = _selBuy > 0 ? Find(40, _selBuy) : null;
                _lot.text = r != null ? string.Format(Loc.Tr("{0}, {1} left, sold by {2}"), Loc.Tr(Feeds.Text(r.Cell(1))) + (UiText.PetInside(ItemAt(39, _selBuy)) is string inside && inside.Length > 0 ? " (" + inside + ")" : ""), r.Cell(4).Trim(), Feeds.Text(r.Cell(6))) : Loc.Tr("Choose a lot in the list.");
            }
            _lot.fontSize = 16;
            Smaller(_lot, Wide - (_sell ? 90 : 36), 11);
            Figures();
        }

        /// <summary>A small padlock and the word beside a lot that asks for a password, apart from its name.</summary>
        static void Lock(Plank row, float room, bool locked, out float taken)
        {
            taken = 0;
            var old = row.Words.Find("lock");
            if (old != null) { old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject); }
            if (!locked) return;
            var mark = UiKit.Node(row.Words, "lock", 0, 0, 90, RowH);
            var word = Write(mark, 17, 0, 70, RowH, Loc.Tr("locked"), 13, Bad, TextAnchor.MiddleLeft, true);
            Smaller(word, 70, 9);
            Outlined(word);
            taken = 17 + Mathf.Min(70, word.preferredWidth) + 10;
            mark.anchoredPosition = new Vector2(43 + room - taken + 6, 0);
            var brass = new Color32(233, 182, 58, 255);
            UiKit.Image(mark, "body", 1, 14, 11, 9, UiStyle.White, brass);
            UiKit.Image(mark, "left", 2.5f, 8, 2, 6, UiStyle.White, brass);
            UiKit.Image(mark, "right", 8.5f, 8, 2, 6, UiStyle.White, brass);
            UiKit.Image(mark, "top", 2.5f, 7, 8, 2, UiStyle.White, brass);
            UiKit.Image(mark, "hole", 5.5f, 17, 2, 3, UiStyle.White, new Color32(24, 18, 14, 255));
        }
    }
}

using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Player trade: opens when the server creates the exchange views (12 mine, 13 theirs), closes when it deletes them.
    /// Left-click bag items to offer them (SetExchange), offer silver, lock (SureExchange), confirm (DoExchange) or cancel.
    /// Framed like the original shop boxes (part8 "Sell/Buy" frame).
    /// </summary>
    public sealed class TradePanel : UiPanel, IUiInit
    {
        readonly List<ItemSlot> _mine = new List<ItemSlot>(), _theirs = new List<ItemSlot>();
        InputField _money;
        Text _status, _theirMoney, _myMoney;
        bool _locked;

        public void Init()
        {
            Ui.Items += v =>
            {
                if (v.Id != ViewId.TradeMine && v.Id != ViewId.TradeTheirs) return;
                var c = Client;
                bool open = c != null && (c.World.Views.ContainsKey(ViewId.TradeMine) || c.World.Views.ContainsKey(ViewId.TradeTheirs));
                // the partner (the server's PartnerId on their view): the trade window closes and the trade is cancelled
                // when the two walk apart (Soldier96 rc6 UI-03)
                int partner = UiText.Int(UiData.View(ViewId.TradeTheirs)?.Properties, "PartnerId");
                // a changed offer or a failed trade unlocks both sides on the server: my tick follows it
                var mine = UiData.View(ViewId.TradeMine)?.Properties;
                if (mine != null && mine.ContainsKey("IsReady")) _locked = UiText.Int(mine, "IsReady") != 0;
                if (open) { if (partner != 0) TiedTo = partner; Show(); GameUi.ShowCharacter(Ui); }
                else { _locked = false; TiedTo = 0; Hide(); }
            };
        }

        protected override void OnWalkedAway() => Client?.CancelTrade();

        protected override VcoWindow Build()
        {
            // "Trade" top-left over the minimap (second audit section 24): the other side's 6 slots and OK tick above, mine
            // below, Yes / Cancel at the foot; silver can be offered under my slots
            // DlgRoleBuy.xml: left 0 top 0, frame Other_00000333 (346 x 421, as DLG_SKILLTUOR); Grid6 wells at grid + (4 + 39i, 17):
            // gridPlayerItems 69,40, gridRoleItems 69,205 (1.21 audit 20-trade-item-in: rims at x 73, y 57 / 222)
            var w = UiKit.Panel("playerTrade", "Trade", 346, 421, 0, 0, true);
            for (int i = 0; i < 12; i++)
            {
                var t = UiKit.Slot(w.transform, 73 + (i % 6) * 39, 57, 36, true, "their" + i);
                if (i >= 6) { t.gameObject.SetActive(false); }
                t.Draggable = false;
                _theirs.Add(t);
                var m = UiKit.Slot(w.transform, 73 + (i % 6) * 39, 222, 36, true, "mine" + i);
                if (i >= 6) m.gameObject.SetActive(false);
                m.Draggable = false;
                // a picked-up (or dragged) bag item clicked onto my side is offered, as the bag click offers it
                m.Accepts = (target, source) => source.HasItem && source.View >= ViewId.BagEquip && source.View <= ViewId.BagItems;
                m.Dropped = (target, source) => { if (target.Accepts(target, source)) Offer(source); };
                _mine.Add(m);
            }
            _theirTick = Tick(w, 240, 134, "theirOk", null);
            _theirMoney = UiKit.Label(w.transform, 74, 102, 230, 14, "", 12, UiStyle.Value, TextAnchor.UpperLeft, "theirMoney");
            UiKit.Image(w.transform, "divider", 4, 200, 338, 2, UiStyle.White, new Color(0.55f, 0.42f, 0.2f, 0.9f));
            _myTick = Tick(w, 240, 314, "myOk", () => { _locked = !_locked; Client?.LockTrade(_locked); Refresh(); });
            _myMoney = UiKit.Label(w.transform, 74, 270, 60, 14, "Silver:", 12, UiStyle.Caption, TextAnchor.UpperLeft, "myMoneyCap");
            _money = UiKit.Input(w.transform, 122, 268, 80, 21, "0", false, 9, "inputMoney");
            _money.contentType = InputField.ContentType.IntegerNumber;
            UiKit.Button(w.transform, 208, 268, 60, 21, "Offer", () => { if (int.TryParse(_money.text, out int n)) Client?.OfferMoney(n); }, "btnMoney");
            _status = UiKit.Label(w.transform, 14, 348, 319, 30, "", 11, UiStyle.Caption, TextAnchor.UpperCenter, "status", true);
            // button strip at 11,381: btnOK 66,8 and btnCancel 185,8 (Button/Default)
            UiKit.Button(w.transform, 77, 389, 64, 22, "Yes", () => Client?.ConfirmTrade(), "btnConfirm");
            UiKit.Button(w.transform, 196, 389, 64, 22, "Cancel", () => Client?.CancelTrade(), "btnCancel");
            w.CloseRequested += () => Client?.CancelTrade();
            return w;
        }

        Toggle _theirTick, _myTick;

        static Toggle Tick(VcoWindow w, float x, float y, string name, System.Action click)
        {
            var box = UiKit.Node(w.transform, name, x, y, 14, 14);
            var bg = UiKit.Paint(box.gameObject, UiStyle.White, new Color(0.1f, 0.1f, 0.12f), true);
            var mark = UiKit.Image(box, "mark", 3, 3, 8, 8, UiStyle.White, new Color(1f, 0.85f, 0.3f));
            var t = box.gameObject.AddComponent<Toggle>();
            t.targetGraphic = bg;
            t.graphic = mark;
            t.isOn = false;
            t.interactable = click != null;
            if (click != null) t.onValueChanged.AddListener(_ => click());
            UiKit.Label(w.transform, x + 22, y - 3, 40, 20, "OK", 15, UiStyle.Gold, TextAnchor.UpperLeft, name + "Caption");
            return t;
        }

        public void Offer(ItemSlot cell)
        {
            if (!cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            int amount = UiText.Int(item, "Amount", 1);
            int view = cell.View, index = cell.Index;
            if (amount <= 1) Client?.OfferItem(view, index, 1);
            else Ui.Panel<QuantityPanel>().Ask("How many do you offer?", UiText.ItemName(item), 1, amount, 0, n => Client?.OfferItem(view, index, n), emptyIsAll: true);
        }

        public override void Refresh()
        {
            if (Window == null) return;
            Fill(_theirs, ViewId.TradeTheirs);
            Fill(_mine, ViewId.TradeMine);
            var theirs = UiData.View(ViewId.TradeTheirs);
            var mine = UiData.View(ViewId.TradeMine);
            int theirMoney = theirs != null ? UiText.Int(theirs.Properties, "Money", UiText.Int(theirs.Properties, "ExchangeMoney")) : 0;
            _theirMoney.text = "Silver offered: " + UiText.Money(theirMoney);
            string their = theirs != null && UiText.Int(theirs.Properties, "Sure") != 0 ? "<color=#7fe07f>They locked their offer.</color>" : "They are choosing...";
            // the server flags the partner's view with IsReady (confirmed) / IsOk (finished); older builds sent Sure
            bool theirsSure = theirs != null && (UiText.Int(theirs.Properties, "Sure") != 0 || UiText.Int(theirs.Properties, "IsReady") != 0 || UiText.Int(theirs.Properties, "IsOk") != 0);
            _status.text = _locked && theirsSure ? "Both sides are ready. Click Yes to finish." : theirsSure ? "The other side is ready to complete the trade. Tick OK." : "Both sides have to tick Confirm before the trade can be completed";
            if (_theirTick != null) _theirTick.SetIsOnWithoutNotify(theirsSure);
            if (_myTick != null) _myTick.SetIsOnWithoutNotify(_locked);
        }

        static void Fill(List<ItemSlot> cells, int view)
        {
            var items = UiData.Items(view);
            for (int i = 0; i < cells.Count; i++)
            {
                if (i < items.Count) cells[i].Set(UiData.ItemIcon(items[i].Value), UiText.Int(items[i].Value, "Amount", 1), items[i].Value, UiText.ItemTooltip(items[i].Value));
                else cells[i].Clear();
            }
        }

        public override void Tick() => Refresh();
    }
}

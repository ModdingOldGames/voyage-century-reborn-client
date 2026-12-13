using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Shops (DlgBuyGoods.xml "Sell/Buy"): the server's shop views as the three shelf tabs (equipment 15, material 23,
    /// items 17; shipyard cannons 18 / ammunition 20, provisions 24, ships, the port market's trade goods 21 ...), a 6x3
    /// grid with prices, and Buy / Sell / Repair / Back. Buy: click a shelf item (Select -> BuyInfo) and confirm the amount;
    /// Sell: press Sell, then click an item in the bag (or the cargo at the market). Ship hulls ask for a name (BuyShip).
    /// </summary>
    public sealed class ShopPanel : UiPanel, IUiInit
    {
        static readonly int[] KnownOrder = { 15, 23, 17, 18, 20, 19, 22, 24, 21, 25, 27, 28, 29 };
        static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            [15] = "Equipment", [23] = "Material", [17] = "Item", [18] = "Cannons", [20] = "Ammunition", [19] = "Ships",
            [22] = "Ships", [24] = "Provisions", [21] = "Goods", [25] = "Materials", [28] = "Parts",
        };
        // DlgBuyGoods has three tab buttons; the shipyard shelves need four (18 cannons, 17 parts, 20 ammunition, 22 ships:
        // DlgBuyShipGoods, audit 2 31a.11), so a fourth is cloned from btnTools
        static readonly string[] TabButtons = { "btnArms", "btnStuffs", "btnTools", "btnShips" };

        readonly List<int> _views = new List<int>();
        int _tab, _scrollRow;
        bool _sell, _buy, _repair;
        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        Text _status;
        Transform _shelfBar;
        RectTransform _cargo;
        readonly List<ItemSlot> _cargoCells = new List<ItemSlot>();
        readonly Dictionary<int, int> _goodsPrices = new Dictionary<int, int>();
        int _tax;
        float _pendingSince = -1;
        int _pendingView, _pendingIndex;

        public bool SellMode => IsOpen && _sell;

        /// <summary>Cells holding the player's own items: bag tabs, worn equipment, ship cargo.</summary>
        static bool IsOwnView(int view) => view == ViewId.BagEquip || view == ViewId.BagArticle || view == ViewId.BagItems || view == ViewId.Equipped || view == ViewId.Cargo;
        public int ShopView => _views.Count > 0 ? _views[Mathf.Clamp(_tab, 0, _views.Count - 1)] : 0;

        public void Init()
        {
            Ui.Items += OnItems;
            Ui.Script += OnScript;
            // a refusal ("not enough silver", "Purchasing Skill Level insufficient") answers the click instead of BuyInfo:
            // no local amount box then
            Ui.SystemMessage += _ => _pendingSince = -1;
        }

        static bool IsShopView(ItemView v)
        {
            if (v.Id <= 14 && v.Id != 0) return false;
            // 27 = the Compose window's product (ClientSession.Crafting RecipeView), 29 = mail parcels: never shop shelves
            if (v.Id == ComposePanel.RecipeView || v.Id == 29) return false;
            // the Docker's dock (19) and the shipyard's rebuild list (28) have their own 0.70 windows
            if (v.Id == DockPanel.View || v.Id == RebuildPanel.View) return false;
            // 33 = the booth finder's result rows (dlgFindBooth: ShowPrice + StallPlayerName), shown by FindBoothPanel
            if (v.Id == 33) return false;
            // 25 = the spoils of a kill (dlgCollect, LootPanel): its items carry a Cost too; spoils left by the autopilot's
            // Pick Up filters opened them as a "Materials" shelf
            if (v.Id == LootPanel.SpoilsView) return false;
            if (v.Id == ViewId.Booth || v.Id == ViewId.TradeMine || v.Id == ViewId.TradeTheirs || v.Id == ViewId.Warehouse || v.Id == ViewId.KeepingBox) return false;
            if (v.Id == ViewId.TradeGoods) return true;
            foreach (var item in v.Items.Values) return item.ContainsKey("Cost") || item.ContainsKey("ShowPrice");
            return Names.ContainsKey(v.Id);
        }

        void OnItems(ItemView v)
        {
            var c = Client;
            if (c == null) return;
            bool exists = c.World.Views.ContainsKey(v.Id);
            if (!exists)
            {
                if (_views.Remove(v.Id))
                {
                    if (_views.Count == 0) Hide();
                    else Refresh();
                }
                return;
            }
            if (!IsShopView(v)) { if (v.Id == ViewId.Cargo && IsOpen) Refresh(); return; }
            if (!_views.Contains(v.Id))
            {
                _npc = Ui.Panel<NpcDialogPanel>().NpcId;
                _views.Add(v.Id);
                _views.Sort((a, b) => Order(a).CompareTo(Order(b)));
                _tab = _views.IndexOf(v.Id);
                _scrollRow = 0;
                _sell = false;
                Show();
            }
            else if (IsOpen) Refresh();
        }

        int _npc;
        string _titleDraw;

        /// <summary>Walking away from the shopkeeper closes the shop (the views stay until the server drops them).</summary>
        bool TooFar()
        {
            var c = Client;
            if (c == null || _npc == 0) return false;
            var npc = c.World.Find(_npc);
            if (npc == null) return true;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            var (nx, nz) = npc.PositionAt(GameClient.Now);
            return (nx - x) * (nx - x) + (nz - z) * (nz - z) > 30f * 30f;
        }

        /// <summary>The shipyard window (DlgBuyShipGoods) orders its tabs 18 equipment, 17 item (ship parts), 20 ammunition,
        /// 22 ships (audit 2, 31a.11).</summary>
        static readonly int[] YardOrder = { 18, 20, 17, 22 };

        /// <summary>DlgBuyShipGoods tab captions in XML order: btnEquip CtrlT00000003 "Equipment", btnAmmo "Powder" (a literal
        /// caption), btnTools CtrlT00000002 "Item", btnShip CtrlT00000013 "Sail" (TextList.idres).</summary>
        static readonly Dictionary<int, string> YardNames = new Dictionary<int, string>
        {
            [18] = "Equipment", [20] = "Powder", [17] = "Item", [22] = "Sail",
        };

        bool IsShipyard => _views.Contains(18) || _views.Contains(22);

        int Order(int view)
        {
            if (IsShipyard)
            {
                int y = System.Array.IndexOf(YardOrder, view);
                if (y >= 0) return y;
            }
            int i = System.Array.IndexOf(KnownOrder, view);
            return i < 0 ? 100 + view : i;
        }

        void OnScript(ScriptCommand cmd, ScriptMessage m)
        {
            if (cmd.Verb == "BuyInfo")
            {
                int view = cmd.Int(0), index = cmd.Int(1), price = cmd.Int(2), max = cmd.Int(3);
                _pendingSince = -1;
                // a trade route's captain clicks the shelf to learn how many fit (it buys by itself): no amount box
                if (OpenVCO.Game.Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute) return;
                AskBuy(view, index, price, max);
            }
            else if (cmd.Verb == "GoodsInfo")
            {
                _goodsPrices.Clear();
                _tax = cmd.Int(0);
                for (int i = 1; i < cmd.Words.Length; i++) _goodsPrices[i] = cmd.Int(i);
                if (IsOpen) Refresh();
            }
        }

        protected override VcoWindow Build()
        {
            // beside the NPC menu (both default to 0,185 in the XML)
            // the shop replaces the NPC dialogue in the same left rectangle (x 2..348, y 185)
            // DlgBuyGoods.xml left 0 top 185 (the 1.21 audit frame starts at screen x 0)
            var w = OpenXml("dlgBuyGoods", 0, 185);
            if (w == null) w = UiKit.Panel("dlgBuyGoods", "Sell/Buy", 347, 269, 0, 185);
            // the three grids overlap; the first one's template scrollbar (Grid/GridItems: left 272 top 20) pages the shelf
            // when it holds more than 18 articles, the other two stay hidden
            foreach (string g in new[] { "gridItems_Arms", "gridItems_Stuffs", "gridItems_Tools" })
            {
                var grid = w.Find(g);
                if (grid == null) continue;
                var bar = grid.Find("scrollbar");
                if (bar == null) continue;
                bar.gameObject.SetActive(false);
                if (_shelfBar == null)
                {
                    _shelfBar = bar;
                    GridPager.Hook(bar, () => { _scrollRow = Mathf.Max(0, _scrollRow - 1); Refresh(); }, () => { _scrollRow++; Refresh(); });
                }
            }
            var toolsTab = w.Find("btnTools");
            var stuffsTab = w.Find("btnStuffs");
            if (toolsTab != null && w.Find("btnShips") == null)
            {
                var ships = Object.Instantiate(toolsTab.gameObject, toolsTab.parent, false);
                ships.name = "btnShips";
                var srt = (RectTransform)ships.transform;
                float step = stuffsTab != null ? toolsTab.anchoredPosition.x - stuffsTab.anchoredPosition.x : toolsTab.rect.width + 9;
                srt.anchoredPosition = toolsTab.anchoredPosition + new Vector2(step, 0);
                w.Add("btnShips", srt);
                var sb = ships.GetComponent<Button>();
                if (sb != null) { sb.onClick.RemoveAllListeners(); sb.onClick.AddListener(() => { _tab = 3; _scrollRow = 0; Refresh(); }); }
                ships.SetActive(false);
            }
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                w.On(TabButtons[i], () => { _tab = tab; _scrollRow = 0; Refresh(); });
            }
            // Buy and Sell are modes (the cursor turns into the buy / sell hand): Buy, then click a shelf item for the
            // amount dialog; Sell, then click an item in the bag. Pressing the button again leaves the mode.
            w.On("btnBuy", () => { _buy = !_buy; _sell = false; _repair = false; Refresh(); });
            w.On("btnSell", () => { _sell = !_sell; _buy = false; _repair = false; Refresh(); if (_sell) GameUi.ShowCharacter(Ui); });
            var buyRt = w.Find("btnBuy");
            if (buyRt != null) UiTooltip.Attach(buyRt, "<color=" + UiTooltip.Yellow + ">Buy</color>\nPress this button and move the cursor to the articles to be purchased; when click again, you can see the purchasing enquiry interface");
            var sellRt = w.Find("btnSell");
            if (sellRt != null) UiTooltip.Attach(sellRt, "<color=" + UiTooltip.Yellow + ">Sell</color>\nPress this button, then click the article in your bag that you want to sell");
            // Repair is a mode as well: the cursor turns into the anvil (MOUSE.INI 17, xl1-2) over your own items (audit 101)
            w.On("btnRepair", () =>
            {
                _repair = !_repair; _sell = false; _buy = false; Refresh();
                if (_repair) Ui.Panel<MessageBoxPanel>().Info("Repair your equipment with a repair tool from the Item tab, or your ship at the shipyard.");
            });
            w.On("btnBack", Hide);
            // Grid/GridItems at 35,41: viewrect 6,30-270,154, 6 x 3 cells of 44 x 41.33 px; the 36 px wells of the grid art
            // start 8 px in and at the top of each row (1.21 audit: rims at x 45 + 44c, y 256 / 297 / 339)
            var holder = UiKit.Node(w.transform, "cells", 35, 41, 302, 160);
            for (int r = 0; r < 3; r++)
                for (int col = 0; col < 6; col++)
                {
                    var cell = UiKit.Slot(holder, GridPager.ItemsX(col), GridPager.ItemsY(r), 36, false, "cell" + (r * 6 + col));
                    cell.LeftClick = Click;
                    cell.RightClick = Click;
                    cell.Draggable = false;
                    // an own item picked up (or dragged) and clicked onto the shelf is sold (the Sell mode request)
                    cell.Accepts = SellsHere;
                    cell.Dropped = (target, source) => { if (SellsHere(target, source)) SellFrom(source.View, source); };
                    _cells.Add(cell);
                }
            // no price labels under the cells and no status line: the original shows the price in the tooltip ("Unit Price")
            _status = UiKit.Label(w.transform, 14, 214, 320, 24, "", 11, UiStyle.Caption, TextAnchor.UpperCenter, "status", true);
            _status.gameObject.SetActive(false);
            _cargo = UiKit.Node(w.transform, "cargo", 0, 272, 347, 60);
            var cargoBg = UiKit.Paint(_cargo.gameObject, UiStyle.Frame, null, true);
            UiKit.Label(_cargo, 10, 6, 120, 14, "Your cargo", 12, UiStyle.Gold);
            for (int i = 0; i < ViewId.CargoSlots; i++)
            {
                var cell = UiKit.Slot(_cargo, 90 + i * 40, 12, 36, true, "cargo" + i);
                cell.LeftClick = s => SellFrom(ViewId.Cargo, s);
                cell.RightClick = s => SellFrom(ViewId.Cargo, s);
                cell.Draggable = false;
                _cargoCells.Add(cell);
            }
            BuildMarket(w.transform);
            return w;
        }

        // ---- port market (trade goods) layout -------------------------------------------------------------------------
        // Audited 2007 layout: "Sell/Buy" window (x 2..348, y 185..605) with "<City>Trader", a row of the six goods with
        // Name / Buy Price / Price rows and the Tax column, an empty picture box, then "<ship>'s ship Cabin" with six cargo
        // cells and Name / Buy Price / Cost rows, and Back. Click a goods icon to buy (amount dialog), a cabin cell to sell.

        RectTransform _market;
        Text _marketCaption, _cabinCaption, _taxText;
        readonly List<ItemSlot> _goodsCells = new List<ItemSlot>(), _cabinCells = new List<ItemSlot>();
        readonly List<Text> _goodsName = new List<Text>(), _goodsBuy = new List<Text>(), _goodsPrice = new List<Text>();
        readonly List<Text> _cabinName = new List<Text>(), _cabinBuy = new List<Text>(), _cabinCost = new List<Text>();

        bool MarketOnly => _views.Count > 0 && _views.TrueForAll(v => v == ViewId.TradeGoods);

        /// <summary>Goods column header (39 px): wraps at spaces only ("Oil / Painting"), a single word too wide is cut with
        /// ".." ("Glassw..") instead of the mid-word "Glasswa / re" wrap, the full name is on the cell's tooltip.</summary>
        static void SetHeader(Text t, string name)
        {
            name = name ?? "";
            t.fontSize = 10;
            float w = t.rectTransform.rect.width - 1;
            var words = name.Split(' ');
            float widest = 0;
            var settings = t.GetGenerationSettings(new Vector2(4000, 100));
            foreach (string word in words) widest = Mathf.Max(widest, t.cachedTextGeneratorForLayout.GetPreferredWidth(word, settings) / t.pixelsPerUnit);
            if (widest <= w) { t.text = name; return; }
            // a word is too wide for the column: one line, cut with ".."
            string cut = name;
            while (cut.Length > 1 && t.cachedTextGeneratorForLayout.GetPreferredWidth(cut + "..", settings) / t.pixelsPerUnit > w) cut = cut.Substring(0, cut.Length - 1).TrimEnd();
            t.text = cut + "..";
        }

        /// <summary>The trade-goods window is DlgBourse.xml (dlgBourse, 0,185, 349 x 425): the trader's six goods in gridNpc
        /// (Grid/Grid6 at 50,37, its caption "&lt;City&gt;Trader"), names npcname0-5 (40 x 28 at 50 + 40i, 100, 0xB2AD8A), buy0-5 /
        /// mark0-5 the buy and sell prices (66 + 40i, 125 / 144), cess the tax (290,129), imgBale / mlbBale the goods picked,
        /// then the cabin: gridRole (50,260, caption "&lt;ship&gt;'s ship Cabin"), usrname0-5 (320), sell0-5 (344) and cost0-5
        /// (362), Back at 127,397. Grid/Grid6 wells sit at grid + (4 + 39i, 17) (1.21 audit, trader-goods).</summary>
        void BuildMarket(Transform w)
        {
            var bw = VcoUi.Open("dlgBourse");
            if (bw == null) return;
            _bourse = bw;
            _market = (RectTransform)bw.transform;
            bw.On("btnBack", Hide);
            bw.On("btnQuit", Hide);
            bw.CloseRequested += Hide;
            Text Label(string name, Transform under = null)
            {
                var rt = under != null ? under.Find(name) as RectTransform : bw.Find(name);
                if (rt == null) return null;
                var t = rt.GetComponentInChildren<Text>(true);
                if (t == null)
                {
                    t = UiKit.Text(new GameObject("text", typeof(RectTransform)), "", 12, new Color32(178, 173, 138, 255), TextAnchor.UpperLeft, true);
                    var trt = t.rectTransform;
                    trt.SetParent(rt, false);
                    trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
                }
                return t;
            }
            var npcGrid = bw.Find("gridNpc");
            var roleGrid = bw.Find("gridRole");
            _marketCaption = Label("caption", npcGrid);
            _cabinCaption = Label("caption", roleGrid);
            _taxText = Label("cess");
            for (int i = 0; i < 6; i++)
            {
                if (npcGrid != null)
                {
                    var cell = UiKit.Slot(npcGrid, 4 + 39 * i, 17, 36, false, "goods" + i);
                    cell.Draggable = false;
                    cell.Accepts = SellsHere;
                    cell.Dropped = (target, source) => { if (SellsHere(target, source)) SellFrom(source.View, source); };
                    cell.LeftClick = s => { _buy = true; Click(s); _buy = false; };
                    cell.RightClick = cell.LeftClick;
                    _goodsCells.Add(cell);
                }
                if (roleGrid != null && i < ViewId.CargoSlots)
                {
                    var cell = UiKit.Slot(roleGrid, 4 + 39 * i, 17, 36, false, "cabin" + i);
                    cell.Draggable = false;
                    cell.LeftClick = s => SellFrom(ViewId.Cargo, s);
                    cell.RightClick = cell.LeftClick;
                    _cabinCells.Add(cell);
                }
                _goodsName.Add(Label("npcname" + i));
                _goodsBuy.Add(Label("buy" + i));
                _goodsPrice.Add(Label("mark" + i));
                _cabinName.Add(Label("usrname" + i));
                _cabinBuy.Add(Label("sell" + i));
                _cabinCost.Add(Label("cost" + i));
            }
            foreach (var t in _goodsName) if (t != null) { t.horizontalOverflow = HorizontalWrapMode.Wrap; t.color = new Color32(178, 173, 138, 255); }
            foreach (var t in _cabinName) if (t != null) { t.horizontalOverflow = HorizontalWrapMode.Wrap; t.color = new Color32(178, 173, 138, 255); }
            bw.gameObject.SetActive(false);
        }

        VcoWindow _bourse;

        static void SetText(Text t, string s) { if (t != null) t.text = s ?? ""; }

        void RefreshMarket()
        {
            var c = Client;
            var self = UiData.Self;
            string city = c != null && c.World.SceneProperties.TryGetValue("CityName", out object cn) && cn != null ? UiText.Get(cn.ToString()) : "";
            SetText(_marketCaption, city.Replace(" ", "") + "Trader");
            var items = UiData.Items(ViewId.TradeGoods);
            for (int i = 0; i < _goodsCells.Count; i++)
            {
                var cell = _goodsCells[i];
                if (i < items.Count)
                {
                    var item = items[i].Value;
                    int price = PriceOf(ViewId.TradeGoods, items[i].Key, item);
                    cell.View = ViewId.TradeGoods;
                    cell.Index = items[i].Key;
                    cell.Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item, true));
                    if (_goodsName[i] != null) SetHeader(_goodsName[i], UiText.ItemName(item));
                    SetText(_goodsBuy[i], price > 0 ? price.ToString() : "");
                    SetText(_goodsPrice[i], price > 0 ? price.ToString() : "");
                }
                else { cell.Clear(); SetText(_goodsName[i], ""); SetText(_goodsBuy[i], ""); SetText(_goodsPrice[i], ""); }
            }
            SetText(_taxText, _tax + "%");
            string ship = self != null ? self.Text("ShipName") : "";
            SetText(_cabinCaption, (ship.Length > 0 ? ship : "No." + (self != null ? self.Name : "")) + "'s ship Cabin");
            var cargo = UiData.Items(ViewId.Cargo);
            for (int i = 0; i < _cabinCells.Count; i++)
            {
                var cell = _cabinCells[i];
                var pair = cargo.Find(p => p.Key == i + 1);
                if (pair.Value != null)
                {
                    cell.View = ViewId.Cargo;
                    cell.Index = pair.Key;
                    cell.Set(UiData.ItemIcon(pair.Value), UiText.Int(pair.Value, "Amount", 1), pair.Value, UiText.ItemTooltip(pair.Value));
                    if (_cabinName[i] != null) SetHeader(_cabinName[i], UiText.ItemName(pair.Value));
                    int bought = UiText.Int(pair.Value, "BuyPrice", UiText.Int(pair.Value, "Cost"));
                    SetText(_cabinBuy[i], bought > 0 ? bought.ToString() : "");
                    int amount = UiText.Int(pair.Value, "Amount", 1);
                    SetText(_cabinCost[i], bought > 0 ? (bought * amount).ToString() : "");
                }
                else { cell.Clear(); SetText(_cabinName[i], ""); SetText(_cabinBuy[i], ""); SetText(_cabinCost[i], ""); }
            }
        }

        protected override void OnShow()
        {
            Ui.Panel<NpcDialogPanel>().Hide();
            // weapon / outfit shops open Character Property on the right as the player's side
            if (_views.Contains(15)) GameUi.ShowCharacter(Ui);
        }

        protected override void OnHide()
        {
            if (_market != null) _market.gameObject.SetActive(false);
            _sell = false;
            _buy = false;
            _repair = false;
            VcoCursor.Mode = null;
            VcoCursor.ModeApplies = null;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            bool marketOnly = MarketOnly;
            if (_market != null)
            {
                // the trade goods have their own window (dlgBourse) in the same place; the shelf window steps aside
                _market.gameObject.SetActive(marketOnly);
                if (marketOnly) { _market.SetAsLastSibling(); RefreshMarket(); }
                var group = Window.GetComponent<CanvasGroup>();
                if (group == null) group = Window.gameObject.AddComponent<CanvasGroup>();
                group.alpha = marketOnly ? 0f : 1f;
                group.blocksRaycasts = !marketOnly;
                group.interactable = !marketOnly;
            }
            for (int i = 0; i < TabButtons.Length; i++)
            {
                bool has = i < _views.Count;
                Window.SetVisible(TabButtons[i], has);
                if (has) Window.SetText(TabButtons[i], IsShipyard && YardNames.TryGetValue(_views[i], out var yn) ? yn : Names.TryGetValue(_views[i], out var n) ? n : "Shop " + _views[i]);
                var toggle = Window.Get<Button>(TabButtons[i]);
                var img = toggle != null ? toggle.GetComponent<Image>() : null;
                if (img != null) img.color = i == _tab ? Color.white : new Color(0.65f, 0.65f, 0.65f);
            }
            // title art: DlgBuyShipGoods imgCollect Other_00000251_Other_00000306 "Shipyard", DlgBuyGoods (blacksmith, tailor,
            // docker / tavern provisions) Other_00000251_Other_00000307 "Bargains"; both at 140,10
            var title = Window.Get<Image>("imgCollect");
            string titleDraw = IsShipyard ? "Other_00000251_Other_00000306" : "Other_00000251_Other_00000307";
            if (title != null && _titleDraw != titleDraw)
            {
                var s = VcoUi.Sprites.Draw(titleDraw);
                if (s != null)
                {
                    title.sprite = s;
                    title.rectTransform.sizeDelta = new Vector2(s.rect.width, s.rect.height);
                    _titleDraw = titleDraw;
                }
            }
            int view = ShopView;
            var items = UiData.Items(view);
            int maxRow = Mathf.Max(0, (items.Count - 1) / 6 - 2);
            _scrollRow = Mathf.Clamp(_scrollRow, 0, maxRow);
            for (int i = 0; i < _cells.Count; i++)
            {
                int k = _scrollRow * 6 + i;
                var cell = _cells[i];
                if (k < items.Count)
                {
                    var item = items[k].Value;
                    cell.View = view;
                    cell.Index = items[k].Key;
                    int price = PriceOf(view, items[k].Key, item);
                    cell.Set(UiData.ItemIcon(item), UiText.Int(item, "Amount", 1), item, UiText.ItemTooltip(item, true));
                }
                else cell.Clear();
            }
            if (_shelfBar != null) _shelfBar.gameObject.SetActive(items.Count > _cells.Count);
            // the original shows the mode cursor only over the cells the mode acts on (live 0.70, audit 101): Buy over the
            // shelf (empty cells too), Sell / Repair over your own items (bag, worn, cargo); elsewhere the quill
            VcoCursor.Mode = _buy ? 15 : _sell ? 16 : _repair ? 17 : (int?)null;
            VcoCursor.ModeApplies = _buy ? (System.Func<ItemSlot, bool>)(s => _cells.Contains(s)) : s => !_cells.Contains(s) && IsOwnView(s.View);
            Window.SetText("btnBuy", _buy ? "<color=#ffffff>Buy</color>" : "Buy");
            Window.SetText("btnSell", _sell ? "<color=#ffffff>Sell</color>" : "Sell");
            var self = UiData.Self;
            string money = self != null ? UiText.Money(self.Int("Money")) : "0";
            _status.text = (_sell ? "Sell: click an item in your bag" + (view == ViewId.TradeGoods ? " or cargo" : "") + "." : _buy ? "Buy: click an item on the shelf." : "Press Buy or Sell.")
                           + "   Silver: <color=#ffd66e>" + money + "</color>" + (_tax > 0 && view == ViewId.TradeGoods ? "   Tax " + _tax + "%" : "");
            bool market = view == ViewId.TradeGoods || _views.Contains(ViewId.TradeGoods);
            _cargo.gameObject.SetActive(market && !marketOnly);
            if (market)
            {
                var cargo = UiData.Items(ViewId.Cargo);
                for (int i = 0; i < _cargoCells.Count; i++)
                {
                    var cell = _cargoCells[i];
                    var pair = cargo.Find(p => p.Key == i + 1);
                    if (pair.Value != null)
                    {
                        cell.View = ViewId.Cargo;
                        cell.Index = pair.Key;
                        cell.Set(UiData.ItemIcon(pair.Value), UiText.Int(pair.Value, "Amount", 1), pair.Value, UiText.ItemTooltip(pair.Value));
                    }
                    else cell.Clear();
                }
            }
        }

        int PriceOf(int view, int index, IDictionary<string, object> item)
        {
            if (view == ViewId.TradeGoods && _goodsPrices.TryGetValue(index, out int p) && p > 0) return p;
            return UiText.Int(item, "ShowPrice", UiText.Int(item, "Cost"));
        }

        void Click(ItemSlot cell)
        {
            if (!cell.HasItem) return;
            var c = Client;
            if (c == null) return;
            if (_sell) { _sell = false; Refresh(); }
            // outside Buy mode a click only looks at the item (tooltip); the original sells nothing on a plain click
            if (!_buy) return;
            var item = cell.Payload as IDictionary<string, object>;
            if (item != null && (item.ContainsKey("ShipModel") || item.ContainsKey("S/MaxHP")))
            {
                int index = cell.Index;
                // dlgBuyShipAsk: buy? -> name -> flagship? (only with a ship already owned)
                bool owns = (UiData.Self?.Text("ShipName") ?? "").Length > 0;
                Ui.Panel<BuyShipAskPanel>().Ask(UiText.ItemName(item), PriceOf(cell.View, index, item), owns,
                    (name, flagship) => c.BuyShip(index, flagship, name));
                return;
            }
            _pendingSince = Time.unscaledTime;
            _pendingView = cell.View;
            _pendingIndex = cell.Index;
            c.ClickItem(cell.View, cell.Index);
        }

        int _shownMoney = -1;

        public override void Tick()
        {
            if (TooFar()) { _views.Clear(); Hide(); return; }
            // the status line shows the purse: refresh it when a purchase / sale changes the silver
            int purse = UiData.Self?.Int("Money") ?? 0;
            if (purse != _shownMoney) { _shownMoney = purse; Refresh(); }
            // the shop lies over the NPC's dialogue (which the server may re-send while the shop is open)
            // (hidden rather than layered: the shop's parchment is translucent and the menu text showed through)
            if (Ui.Panel<NpcDialogPanel>().IsOpen && Window != null) Ui.Panel<NpcDialogPanel>().Hide();
            // no BuyInfo answer (some shelves): ask locally with the listed price
            if (_pendingSince > 0 && Time.unscaledTime - _pendingSince > 0.6f)
            {
                _pendingSince = -1;
                var item = UiData.Item(_pendingView, _pendingIndex);
                if (item != null)
                {
                    int price = PriceOf(_pendingView, _pendingIndex, item);
                    int money = UiData.Self?.Int("Money") ?? 0;
                    // the server refuses a purchase the silver cannot cover ("not enough silver"): no amount box then
                    if (price > money) return;
                    AskBuy(_pendingView, _pendingIndex, price, price > 0 ? Mathf.Clamp(money / price, 1, 99) : 99);
                }
            }
        }

        void AskBuy(int view, int index, int price, int max)
        {
            var item = UiData.Item(view, index);
            string name = item != null ? UiText.ItemName(item) : "item";
            var c = Client;
            // 1.21 audit (15-buy-qty): "Please enter the amount 1-99 of the item Provision you want to buy."
            Ui.Panel<QuantityPanel>().Ask("Please enter the amount 1-" + Mathf.Max(1, max) + " of the item " + name + " you want to buy.", "", 1, Mathf.Max(1, max), price,
                n => c?.BuyItem(view, index, n));
        }

        /// <summary>An own item (bag tab or cargo, not worn) moved onto the shop's cells: sold as in Sell mode.</summary>
        static bool SellsHere(ItemSlot target, ItemSlot source) =>
            source.HasItem && source.View != ViewId.Equipped && IsOwnView(source.View) && source.Payload is IDictionary<string, object>;

        /// <summary>Sell mode: the inventory (or cargo) passes the clicked item here.</summary>
        public void SellFrom(int view, ItemSlot cell)
        {
            if (!cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            var c = Client;
            int shop = ShopView;
            int amount = UiText.Int(item, "Amount", 1);
            int index = cell.Index;
            string name = UiText.ItemName(item);
            if (amount <= 1)
                Ui.Panel<MessageBoxPanel>().Ask("Sell " + name + "?", () => c?.SellItem(shop, view, index, 1));
            else
                Ui.Panel<QuantityPanel>().Ask("How many " + name + " do you want to sell?", "You have " + amount + ".", 1, amount, 0, n => c?.SellItem(shop, view, index, n), "dlgSell");
        }
    }

    /// <summary>Geometry and paging of the original Grid/GridItems (ui/type/grid.xml): 6 x 3 cells over viewrect 6,30-270,154,
    /// a 44 x 41.33 px pitch, the 36 px wells 8 px in from the grid's left edge and 30 px down; its template scrollbar
    /// (btn_sub / btn_add) pages the rows.</summary>
    internal static class GridPager
    {
        public static float ItemsX(int col) => 8 + 44 * col;
        public static float ItemsY(int row) => 30 + Mathf.Round(124f / 3f * row);

        /// <summary>Wires the template scrollbar's arrow buttons (made by VcoUiBuilder) to page up / down.</summary>
        public static void Hook(Transform bar, System.Action up, System.Action down)
        {
            foreach (var b in bar.GetComponentsInChildren<Button>(true))
            {
                if (b.name == "btn_sub") b.onClick.AddListener(() => up());
                else if (b.name == "btn_add") b.onClick.AddListener(() => down());
            }
        }
    }
}

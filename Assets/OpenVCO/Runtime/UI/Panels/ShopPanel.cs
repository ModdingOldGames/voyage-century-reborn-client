using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace OpenVCO.UI
{
    /// <summary>
    /// Shops (DlgBuyGoods.xml "Sell/Buy"): the server's shop views as the three shelf tabs (equipment 15, material 23,
    /// items 17; shipyard cannons 18 / ammunition 20, provisions 24, ships, the port market's trade goods 21 ...), a 6x3
    /// grid with prices, and Buy / Sell / Repair / Back. Buy: click a shelf item (Select -> BuyInfo) and confirm the amount;
    /// Sell: press Sell, then click an item in the bag (or the cargo at the market). Ship hulls ask for a name (BuyShip).
    /// </summary>
    public sealed partial class ShopPanel : UiPanel, IUiInit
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
        GridPager _shelfBar;
        RectTransform _cargo;
        readonly List<ItemSlot> _cargoCells = new List<ItemSlot>();
        readonly Dictionary<int, int> _goodsPrices = new Dictionary<int, int>();
        int _tax;
        readonly ShopQuestion _asking = new ShopQuestion();
        BuyShipAskPanel _shipAsk;

        public bool SellMode => IsOpen && _sell;

        /// <summary>Repair mode: the next own article clicked, in the bag or worn, is offered for repair.</summary>
        public bool RepairMode => IsOpen && _repair;

        /// <summary>A click on an own article while a shop or a stall is in Repair mode: the server names the price and asks.
        /// True when the click was taken.</summary>
        public static bool RepairClick(GameUi ui, ItemSlot cell)
        {
            if (cell.HasItem && CommandPanel.Repairing) { CommandPanel.RepairOwn(cell); return true; }
            if (!cell.HasItem || !(ui.Panel<ShopPanel>().RepairMode || ui.Panel<BoothOtherPanel>().RepairMode)) return false;
            if (Net.NetSession.Instance != null) Net.NetSession.Instance.Client?.Command("AskRepair " + cell.View + " " + cell.Index);
            return true;
        }

        /// <summary>Repair mode begins: what to do, and the bag and the worn articles to do it with.</summary>
        internal static void RepairBegins(GameUi ui)
        {
            (ui.Screen as HudScreen)?.ShowPrompt("Click the article you want repaired, in your bag or on your character.");
            GameUi.ShowCharacter(ui);
        }

        /// <summary>The Trader's window has no Sell button: a click on trade goods in the bag (gathered, looted, quest goods)
        /// sells them, as a click on a cabin cell does.</summary>
        public bool TraderTakes(ItemSlot cell) => IsOpen && MarketOnly && cell.HasItem && cell.Payload is IDictionary<string, object> item
            && UiText.Int(item, "ItemType") == 14 && UiText.Int(item, "ShowPrice") > 0;

        /// <summary>Cells holding the player's own items: bag tabs, worn equipment, ship cargo.</summary>
        static bool IsOwnView(int view) => view == ViewId.BagEquip || view == ViewId.BagArticle || view == ViewId.BagItems || view == ViewId.Equipped || view == ViewId.Cargo;
        /// <summary>The Ship Property mine cell: mines sell straight from it.</summary>
        static bool IsMineCell(ItemSlot cell) => ShipCells.HoldsMines(cell);

        public int ShopView => _views.Count > 0 ? _views[Mathf.Clamp(_tab, 0, _views.Count - 1)] : 0;

        public void Init()
        {
            Ui.Items += OnItems;
            Ui.Script += OnScript;
            // a refusal ("not enough silver", "Purchasing Skill Level insufficient") answers the click instead of BuyInfo:
            // no local amount box then
            Ui.SystemMessage += _ => _asking.Refused();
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
                if (_views.Count == 0) _promised = v.Id;
                _views.Add(v.Id);
                _views.Sort((a, b) => Order(a).CompareTo(Order(b)));
                // the first tab of the sorted views (the shipyard's Equipment, YardOrder), not the view that arrived last
                _tab = 0;
                _picked = false;
                _scrollRow = 0;
                _sell = false;
                Show();
            }
            else if (IsOpen) Refresh();
        }

        /// <summary>The player chose the tab; until then the first shelf with goods is shown (the Docker's provisions lie under
        /// "Item", behind two empty shelves).</summary>
        bool _picked;

        /// <summary>The shelf that came first when the shop opened: the one its answer promised ("Buy potions"; server PromisedShelf).</summary>
        int _promised;

        int FirstFull()
        {
            return ShopRoom.Shelf(_views, IsShipyard ? 0 : _promised, view => UiData.Items(view).Count > 0);
        }

        int _npc;
        protected internal override int MenuNpc => _npc;
        string _titleDraw;

        bool TooFar() => _npc != 0 && !Ui.Panel<NpcDialogPanel>().InRange(_npc);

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
                if (!IsOpen || TooFar() || !_views.Contains(view)) return;
                // a trade route's captain clicks the shelf to learn how many fit (it buys by itself): no amount box
                if (OpenVCO.Game.Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute) return;
                // the answer names a place on the shelf only, and may come after the player went on to something else
                var box = Ui.Panel<QuantityPanel>();
                if (!_asking.Answers(view, index, UiText.Str(UiData.Item(view, index), "Name"), box.IsOpen, box.UntouchedFor(this))) return;
                AskBuy(view, index, price, max);
            }
            else if (cmd.Verb == "GoodsInfo")
            {
                _goodsPrices.Clear();
                _tax = cmd.Int(0);
                for (int i = 1; i < cmd.Words.Length; i++) _goodsPrices[i] = cmd.Int(i);
                if (IsOpen) Refresh();
            }
            else if (cmd.Verb == "GoodsDiscount")
            {
                // "GoodsDiscount d1 .. d6 / b1 .. b6": discount % per goods slot, sale bonus % per cabin slot (server)
                _goodsDiscount.Clear();
                _cabinBonus.Clear();
                int slot = 1;
                bool cabin = false;
                for (int i = 0; i < cmd.Words.Length; i++)
                {
                    if (cmd.Words[i] == "/") { cabin = true; slot = 1; continue; }
                    (cabin ? _cabinBonus : _goodsDiscount)[slot++] = cmd.Int(i);
                }
                if (IsOpen) Refresh();
            }
        }

        protected override VcoWindow Build()
        {
            // beside the NPC menu (both default to 0,185 in the XML)
            _woodShelf = false;
            if (NpcDialogPanel.New) return BuildTimberShelf();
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
                    _shelfBar = GridPager.Hook(w, bar, row => { _scrollRow = row; Refresh(); });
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
                if (sb != null) { sb.onClick.RemoveAllListeners(); sb.onClick.AddListener(() => { _tab = 3; _picked = true; _scrollRow = 0; Refresh(); }); }
                ships.SetActive(false);
            }
            for (int i = 0; i < 3; i++)
            {
                int tab = i;
                w.On(TabButtons[i], () => { _tab = tab; _picked = true; _scrollRow = 0; Refresh(); });
            }
            // Buy and Sell are modes (the cursor turns into the buy / sell hand): Buy, then click a shelf item for the
            // amount dialog; Sell, then click an item in the bag. Pressing the button again leaves the mode.
            w.On("btnBuy", () => { _buy = !_buy; _sell = false; _repair = false; Refresh(); });
            w.On("btnSell", () => { _sell = !_sell; _buy = false; _repair = false; Refresh(); if (_sell) GameUi.ShowCharacter(Ui); });
            var buyRt = w.Find("btnBuy");
            if (buyRt != null) UiTooltip.Attach(buyRt, "<color=" + UiTooltip.Yellow + ">Buy</color>\nPress this button, then click the articles you want. Click it again for the purchase window.");
            var sellRt = w.Find("btnSell");
            if (sellRt != null) UiTooltip.Attach(sellRt, "<color=" + UiTooltip.Yellow + ">Sell</color>\nPress this button, then click the article in your bag that you want to sell");
            // Repair is a mode as well: the cursor turns into the anvil (MOUSE.INI 17, xl1-2) over your own items (audit 101)
            w.On("btnRepair", () =>
            {
                _repair = !_repair; _sell = false; _buy = false; Refresh();
                if (_repair) RepairBegins(Ui);
            });
            w.On("btnBack", Dismiss);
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
        // Name / Buy Price / Price rows and the Tax column, the goods picture with its description, then "No.<ship> Cabin"
        // with six cargo cells and Name / Buy Price / Cost rows, and Back. Click a goods icon to buy (amount dialog), a cabin
        // cell to sell.

        RectTransform _market;
        Text _marketCaption, _cabinCaption, _taxText, _baleText;
        Image _balePicture;
        string _baleShown;
        readonly Dictionary<int, int> _goodsDiscount = new Dictionary<int, int>(), _cabinBonus = new Dictionary<int, int>();
        readonly List<Text> _goodsBadge = new List<Text>(), _cabinBadge = new List<Text>();
        static readonly Color32 MarkGreen = new Color32(0, 255, 0, 255), MarkRed = new Color32(255, 0, 0, 255), MarkText = new Color32(178, 173, 138, 255);
        readonly List<ItemSlot> _goodsCells = new List<ItemSlot>(), _cabinCells = new List<ItemSlot>();
        readonly List<Text> _goodsName = new List<Text>(), _goodsBuy = new List<Text>(), _goodsPrice = new List<Text>();
        readonly List<Text> _cabinName = new List<Text>(), _cabinBuy = new List<Text>(), _cabinCost = new List<Text>();

        internal RectTransform ShopFrame => MarketOnly && _market != null ? _market : (RectTransform)Window.transform;
        bool MarketOnly => _views.Count > 0 && _views.TrueForAll(v => v == ViewId.TradeGoods);

        /// <summary>Goods column header (39 px): wraps at spaces only ("Oil / Painting"), a single word too wide is cut with
        /// ".." ("Glassw..") instead of the mid-word "Glasswa / re" wrap, the full name is on the cell's tooltip.</summary>
        static void SetHeader(Text t, string name)
        {
            name = Core.Loc.Tr(name ?? "");   // measured as it is shown
            t.fontSize = 10;
            float w = t.rectTransform.rect.width - 1;
            var words = name.Split(' ');
            float widest = 0;
            var settings = t.GetGenerationSettings(new Vector2(4000, 100));
            foreach (string word in words) widest = Mathf.Max(widest, t.cachedTextGeneratorForLayout.GetPreferredWidth(word, settings) / t.pixelsPerUnit);
            if (widest <= w)
            {
                // the column is two lines high (28 px) with the prices right below: what does not fit there ends in ".."
                int lines = 1, used = 0;
                string line = "", shown = "";
                foreach (string word in words)
                {
                    string longer = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && t.cachedTextGeneratorForLayout.GetPreferredWidth(longer, settings) / t.pixelsPerUnit > w)
                    {
                        if (lines == 2) break;
                        lines++;
                        shown += line + "\n";
                        longer = word;
                    }
                    line = longer;
                    used++;
                }
                if (used < words.Length)
                    while (line.Length > 1 && t.cachedTextGeneratorForLayout.GetPreferredWidth(line + "..", settings) / t.pixelsPerUnit > w) line = line.Substring(0, line.Length - 1).TrimEnd();
                t.text = used < words.Length ? shown + line + ".." : name;
                return;
            }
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
            if (NpcDialogPanel.New) { BuildTimberMarket(); return; }
            var bw = VcoUi.Open("dlgBourse");
            if (bw == null) return;
            _bourse = bw;
            _market = (RectTransform)bw.transform;
            bw.On("btnBack", Dismiss);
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
                    cell.LeftClick = s => { ShowBale(s); _buy = true; Click(s); _buy = false; };
                    cell.RightClick = cell.LeftClick;
                    _goodsCells.Add(cell);
                    _goodsBadge.Add(Badge(cell.transform));
                }
                if (roleGrid != null && i < ViewId.CargoSlots)
                {
                    var cell = UiKit.Slot(roleGrid, 4 + 39 * i, 17, 36, false, "cabin" + i);
                    cell.Draggable = false;
                    cell.LeftClick = s => { ShowBale(s); SellFrom(ViewId.Cargo, s); };
                    cell.RightClick = cell.LeftClick;
                    _cabinCells.Add(cell);
                    _cabinBadge.Add(Badge(cell.transform));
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
            // imgBale (68 x 68 frame, 50,170): the goods picture, buyview.ini BaleIcon (64 x 64, BaleRect 0,0,64,64)
            var imgBale = bw.Find("imgBale");
            if (imgBale != null)
            {
                _balePicture = UiKit.Image(imgBale, "picture", 2, 2, 64, 64, null);
                _balePicture.preserveAspect = true;
                _balePicture.enabled = false;
            }
            // mlbBale (172 x 60 at 159,171): buyview.ini BaleIntro, wrapped at word boundaries inside the box
            var mlbBale = bw.Find("mlbBale");
            if (mlbBale != null)
            {
                var box = UiKit.Stretch(mlbBale, "intro", 2, 1, 2, 1);
                _baleText = UiKit.Text(box.gameObject, "", 12, Color.white, TextAnchor.UpperLeft, true);
                _baleText.verticalOverflow = VerticalWrapMode.Truncate;
                box.gameObject.AddComponent<RectMask2D>();
            }
            FixTitle(bw.transform);
            bw.gameObject.SetActive(false);
        }

        /// <summary>Short labels keep the mark inside the 36 px goods cell.</summary>
        static Text Badge(Transform cell)
        {
            var clip = UiKit.Node(cell, "mark", 1, 1, 34, 14);
            clip.gameObject.AddComponent<RectMask2D>();
            var t = UiKit.Text(clip.gameObject, "", 12, MarkGreen, TextAnchor.UpperLeft, false);
            t.gameObject.SetActive(true);
            return t;
        }

        /// <summary>
        /// The "Bargains" title art (draw.ini Other_00000251_Other_00000307, part1.tga 357,375-431,387) overlaps its
        /// neighbours on the sheet: its last row is the top of the "Shipyard" title below it (the stray marks under the
        /// word, also in the original and BBO) and its right edge takes in the sheet's brown border (a vertical stroke).
        /// The title is cut to the word itself (360,375-407,386 with the "d" of Shipyard cleared from the last row) and
        /// centred over the window.
        /// </summary>
        static Sprite _cleanBargains;

        internal static Sprite CleanBargainsTitle()
        {
            if (_cleanBargains != null) return _cleanBargains;
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find("TEXTURES/interface/part1.tga.tx");
                if (path == null) return null;
                var tx = OpenVCO.Formats.Textures.TxTexture.Load(path);
                byte[] rgba = tx.DecodeRgba32();
                // a standalone texture with clamped edges: nothing from the sheet can bleed in
                const int left = 360, top = 375, w = 47, h = 11, pad = 0;
                var tex = new Texture2D(w + 2 * pad, h + 2 * pad, TextureFormat.RGBA32, false)
                {
                    name = "Bargains (clean)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                var px = new Color32[tex.width * tex.height];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int sx = left + x, sy = top + y;
                        // row 385, x >= 404: the ascender of Shipyard's "d"
                        if (sy == 385 && sx >= 404) continue;
                        int o = (sy * tx.Width + sx) * 4;
                        px[(tex.height - 1 - (y + pad)) * tex.width + x + pad] = new Color32(rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _cleanBargains = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                _cleanBargains.name = "Other_00000251_Other_00000307 (clean)";
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] Bargains title: " + e.Message); }
            return _cleanBargains;
        }

        /// <summary>Puts the cleaned "Bargains" art on a window's title image (found by its draw) and centres it.</summary>
        internal static void FixTitle(Transform window, Image title = null)
        {
            if (title == null)
                foreach (var img in window.GetComponentsInChildren<Image>(true))
                    if (img.sprite != null && img.sprite.name == "Other_00000251_Other_00000307") { title = img; break; }
            // in another language the title is a repainted copy without the neighbours' marks: only centred
            bool painted = title != null && title.sprite != null && PaintedCaptions.Size(title.sprite) != title.sprite.rect.size;
            var clean = painted ? title.sprite : CleanBargainsTitle();
            if (title == null || clean == null) return;
            title.sprite = clean;
            var size = PaintedCaptions.Size(clean);
            var rt = title.rectTransform;
            float windowWidth = ((RectTransform)window).rect.width;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = size;
            // the word's top row stays where the original drew it (the art's rect starts on that row)
            rt.anchoredPosition = new Vector2(Mathf.Round((windowWidth - size.x) / 2f), rt.anchoredPosition.y);
        }

        /// <summary>
        /// The middle pane: imgBale / mlbBale show the goods under the mouse (goods or cabin cell), or the last one clicked;
        /// the picture and text are buyview.ini's [&lt;item key&gt;] BaleIcon and BaleIntro (0.70 dlgBourse.c reads the same).
        /// </summary>
        void ShowBale(ItemSlot cell)
        {
            if (cell == null || !cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            string key = UiText.Str(item, "Name");
            if (key == _baleShown) return;
            _baleShown = key;
            var section = UiText.IniOf("buyview.ini")?.GetSection(key);
            Sprite picture = null;
            string icon = section?.Get("BaleIcon")?.Trim();
            if (!string.IsNullOrEmpty(icon)) picture = VcoUi.Sprites.File("TEXTURES/" + icon.Replace("\\\\", "/").Replace('\\', '/'));
            if (picture == null) picture = UiData.ItemIcon(item);
            if (_balePicture != null) { _balePicture.sprite = picture; _balePicture.enabled = picture != null; }
            string intro = Core.Loc.Goods(key) ?? OpenVCO.Formats.I18n.TextFixes.Goods(key, section?.Get("BaleIntro"));
            if (_hint != null) _hint.enabled = false;
            if (_baleText != null) FitIntro(_baleText, intro, _timber != null ? 15 : 12);
        }

        /// <summary>BaleIntro in the 172 x 60 box: 12 px as the original's ST12; a longer text steps down a size rather than
        /// running out of the box.</summary>
        static void FitIntro(Text t, string text, int most = 12)
        {
            t.text = text;
            var rt = t.rectTransform;
            for (int size = most; size >= 10; size--)
            {
                t.fontSize = size;
                var settings = t.GetGenerationSettings(new Vector2(rt.rect.width, 0));
                if (t.cachedTextGeneratorForLayout.GetPreferredHeight(text, settings) / t.pixelsPerUnit <= rt.rect.height) return;
            }
        }

        static string _bonusText;

        static string DiscountMark(int percent) => percent + "%";

        static string BonusMark() => _bonusText ??= (UiText.IniOf("numtostring.ini")?.Get("DlgBuyBale", "8") ?? "Sell").Replace('\u0003', ' ').Trim();

        VcoWindow _bourse;

        static void SetText(Text t, string s) { if (t != null) t.text = s ?? ""; }

        void RefreshMarket()
        {
            if (_timber != null) { RefreshTimberMarket(); return; }
            var c = Client;
            var self = UiData.Self;
            string city = c != null && c.World.SceneProperties.TryGetValue("CityName", out object cn) && cn != null ? UiText.Get(cn.ToString()) : "";
            SetText(_marketCaption, Core.Loc.IsEnglish ? city.Replace(" ", "") + "Trader" : Core.Loc.Tr(city) + ": " + Core.Loc.Tr("Trader"));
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
                    // 0.70 dlgBourse.c: buy<i> = the shelf item's ShowPrice (what the trader asks, after the discount),
                    // mark<i> = the GoodsInfo mark (the goods' list price)
                    int mark = _goodsPrices.TryGetValue(items[i].Key, out int m) && m > 0 ? m : price;
                    SetText(_goodsBuy[i], price > 0 ? price.ToString() : "");
                    SetText(_goodsPrice[i], mark > 0 ? mark.ToString() : "");
                    int discount = _goodsDiscount.TryGetValue(items[i].Key, out int d) ? d : 0;
                    SetText(_goodsBadge[i], discount > 0 ? DiscountMark(discount) : "");
                }
                else { cell.Clear(); SetText(_goodsName[i], ""); SetText(_goodsBuy[i], ""); SetText(_goodsPrice[i], ""); SetText(_goodsBadge[i], ""); }
            }
            SetText(_taxText, _tax + "%");
            // the ship's name: S/Name (the server's "<name>'s ship" until the ship is named), else ShipName
            string ship = self != null ? self.Text("S/Name") : "";
            if (ship.Length == 0 && self != null) ship = self.Text("ShipName");
            // formatstring.ini [BuyBaleShipHold] "No.${0} Cabin" with the ship's name (the original client against this server:
            // "No.Auditor's ship Cabin")
            SetText(_cabinCaption, "No." + (ship.Length > 0 ? ship : (self != null ? self.Name : "") + "'s ship") + " Cabin");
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
                    // 0.70 dlgBourse.c: sell<i> ("Buy Price": what this trader pays) = ShowPrice, green above the cost, the
                    // window colour at cost, red below; cost<i> = Cost (what one crate cost you)
                    int offer = UiText.Int(pair.Value, "ShowPrice"), cost = UiText.Int(pair.Value, "Cost");
                    SetText(_cabinBuy[i], offer > 0 ? offer.ToString() : "");
                    if (_cabinBuy[i] != null) _cabinBuy[i].color = offer > cost ? MarkGreen : offer == cost ? MarkText : MarkRed;
                    SetText(_cabinCost[i], cost > 0 ? cost.ToString() : "");
                    int bonus = _cabinBonus.TryGetValue(pair.Key, out int b) ? b : 0;
                    SetText(_cabinBadge[i], bonus > 0 ? BonusMark() : "");
                }
                else { cell.Clear(); SetText(_cabinName[i], ""); SetText(_cabinBuy[i], ""); SetText(_cabinCost[i], ""); SetText(_cabinBadge[i], ""); }
            }
        }

        protected override void OnShow()
        {
            Ui.Panel<NpcDialogPanel>().Hide();
        }

        bool _sideShown, _broughtShip;

        /// <summary>The player's side of the shop, opened once when its goods are known: Character Property beside weapons and
        /// outfits, Ship Property beside provisions, which go aboard (Cod 2026-12-24 SHIP-13). The server sends a provisions
        /// shelf with an empty equipment tab, so the tab alone says nothing.</summary>
        void OpenOwnSide()
        {
            if (_sideShown || !IsOpen) return;
            if (_views.Contains(15) && UiData.Items(15).Count > 0)
            {
                _sideShown = true;
                GameUi.ShowCharacter(Ui);
                return;
            }
            foreach (int view in _views)
                foreach (var pair in UiData.Items(view))
                {
                    if (UiText.Str(pair.Value, "Name") != ProvisionKey) continue;
                    _sideShown = true;
                    var ship = Ui.Panel<FleetPanel>();
                    _broughtShip = !ship.IsOpen;
                    if (_broughtShip) ship.Show();
                    return;
                }
        }

        protected override void OnHide()
        {
            _sideShown = false;
            if (_broughtShip) Ui.Panel<FleetPanel>().Hide();
            _broughtShip = false;
            _asking.Forget();
            Ui.Panel<MessageBoxPanel>().CancelQuestions(this);
            Ui.Panel<QuantityPanel>().CancelFor(this);
            _shipAsk?.Hide();
            if (_market != null) _market.gameObject.SetActive(false);
            _baleShown = null;
            if (_balePicture != null) _balePicture.enabled = false;
            if (_baleText != null) _baleText.text = "";
            _sell = false;
            _buy = false;
            _repair = false;
            VcoCursor.Mode = null;
            VcoCursor.ModeApplies = null;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            OpenOwnSide();
            if (!_picked) _tab = FirstFull();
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
            if (_woodShelf) { if (!marketOnly) RefreshTimberShelf(); return; }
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
                    // the "Bargains" art carries the next title's top row and the sheet border: cleaned and centred
                    if (!IsShipyard) FixTitle(Window.transform, title);
                    else title.rectTransform.anchoredPosition = new Vector2(140, title.rectTransform.anchoredPosition.y);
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
            if (_shelfBar != null) _shelfBar.Sync(_scrollRow, maxRow);
            // the original shows the mode cursor only over the cells the mode acts on (live 0.70, audit 101): Buy over the
            // shelf (empty cells too), Sell / Repair over your own items (bag, worn, cargo); elsewhere the quill
            VcoCursor.Mode = _buy ? 15 : _sell ? 16 : _repair ? 17 : (int?)null;
            VcoCursor.ModeApplies = _buy ? (System.Func<ItemSlot, bool>)(s => _cells.Contains(s)) : s => !_cells.Contains(s) && (IsOwnView(s.View) || IsMineCell(s));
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
            // trade goods: the shelf's ShowPrice is what the trader asks (local market, amity, discount); the GoodsInfo mark
            // is the list price and only stands in when the shelf item has no price
            int shown = UiText.Int(item, "ShowPrice", UiText.Int(item, "Cost"));
            if (view == ViewId.TradeGoods && shown <= 0 && _goodsPrices.TryGetValue(index, out int p) && p > 0) return p;
            return shown;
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
            // a new choice: the question before it is off the screen, and so is its late answer
            _asking.Forget();
            Ui.Panel<QuantityPanel>().CancelFor(this);
            Ui.Panel<MessageBoxPanel>().CancelQuestions(this);
            if (item != null && (item.ContainsKey("ShipModel") || item.ContainsKey("S/MaxHP")))
            {
                int index = cell.Index;
                // dlgBuyShipAsk: buy? -> name -> flagship? (only with a ship already owned)
                bool owns = (UiData.Self?.Text("ShipName") ?? "").Length > 0;
                _shipAsk = Ui.Panel<BuyShipAskPanel>();
                _shipAsk.Ask(UiText.ItemName(item), PriceOf(cell.View, index, item), owns,
                    (name, flagship) => c.BuyShip(index, flagship, name));
                return;
            }
            _asking.Click(cell.View, cell.Index, UiText.Str(item, "Name"), Time.unscaledTime);
            c.ClickItem(cell.View, cell.Index);
        }

        int _shownMoney = -1;

        public override void Tick()
        {
            if (TooFar())
            {
                Hide();
                // Let the server delete the shelves too. A late price update must not reopen them.
                if (Ui.Panel<NpcDialogPanel>().NpcId == _npc) Client?.ChooseOption(_npc, DialogueAction.Bye);
                return;
            }
            // the status line shows the purse: refresh it when a purchase / sale changes the silver
            int purse = UiData.Self?.Int("Money") ?? 0;
            if (purse != _shownMoney) { _shownMoney = purse; Refresh(); }
            // the middle pane follows the goods / cabin cell under the mouse and keeps the last one
            var hovered = ItemSlot.Hovered;
            if (hovered != null && _market != null && _market.gameObject.activeInHierarchy && (_goodsCells.Contains(hovered) || _cabinCells.Contains(hovered)))
                ShowBale(hovered);
            // the shop lies over the NPC's dialogue (which the server may re-send while the shop is open)
            // (hidden rather than layered: the shop's parchment is translucent and the menu text showed through)
            if (Ui.Panel<NpcDialogPanel>().IsOpen && Window != null) Ui.Panel<NpcDialogPanel>().Hide();
            // no BuyInfo answer (some shelves): ask locally with the listed price
            var shelved = UiData.Item(_asking.View, _asking.Index);
            if (_asking.Overdue(Time.unscaledTime, UiText.Str(shelved, "Name")))
            {
                var item = shelved;
                if (item != null)
                {
                    int price = PriceOf(_asking.View, _asking.Index, item);
                    int money = UiData.Self?.Int("Money") ?? 0;
                    // the server refuses a purchase the silver cannot cover ("not enough silver"): no amount box then
                    if (price > money) return;
                    int most = UiText.Str(item, "Name") == ProvisionKey ? SuppliesAtOnce : 99;
                    AskBuy(_asking.View, _asking.Index, price, price > 0 ? Mathf.Clamp(money / price, 1, most) : most);
                }
            }
        }

        const string ProvisionKey = "IDName00004590";
        const int SuppliesAtOnce = 10000; // as the server's ClientSession.SuppliesAtOnce

        /// <summary>What ends the amount: the purse, the hold (provisions, trade goods) or the most for one purchase.</summary>
        static string Limit(IDictionary<string, object> item, int price, int max)
        {
            int money = UiData.Self?.Int("Money") ?? 0;
            string words = price > 0 && money / price <= max ? "Your silver is enough for {0}."
                : max == 99 || max == 1000 || max == SuppliesAtOnce ? "At most {0} in one purchase."
                : item != null && UiText.Str(item, "Name") == ProvisionKey ? "Your hold has room for {0}." : null;
            return words == null ? "" : string.Format(Core.Loc.Tr(words), UiText.Money(max));
        }

        /// <summary>The shipyard window's ammunition shelf (server SeaPackets.YardAmmunitionView).</summary>
        const int YardAmmunitionView = 20;

        void AskBuy(int view, int index, int price, int max)
        {
            var item = UiData.Item(view, index);
            string name = item != null ? UiText.ItemName(item) : "item", key = UiText.Str(item, "Name");
            var c = Client;
            // The shipyard's balls are sold by the lot ("10 × Quality Armor Piercing Ball", the server's AskShipyard /
            // ShipyardBuy): the number typed counts lots, so the box says so and shows the rounds while typing (Soldier96
            // 2026-12-26 typed 400 for rounds and got 4,000)
            int lot = view == YardAmmunitionView && item != null ? UiText.Int(item, "Amount", 1) : 1;
            if (lot > 1)
            {
                Ui.Panel<QuantityPanel>().Ask(string.Format(Core.Loc.Tr("How many lots of {0} rounds of {1} do you want to buy (1-{2})?"), lot, Core.Loc.Tr(name), Mathf.Max(1, max)), Limit(item, price, max), 1, Mathf.Max(1, max), price,
                    n => c?.Command(ShopQuestion.Named(TextCommands.Buy(view, index, n), key)), live: n => n < 1 || n > max ? string.Format(Core.Loc.Tr("At most {0} lots in one purchase."), UiText.Money(max))
                        : string.Format(Core.Loc.Tr("{0} × {1} = {2} rounds, {3} silver"), UiText.Money(n), lot, UiText.Money((long)n * lot), UiText.Money((long)n * price)), owner: this);
                return;
            }
            // 1.21 audit (15-buy-qty): "Please enter the amount 1-99 of the item Provision you want to buy."
            Ui.Panel<QuantityPanel>().Ask(string.Format(Core.Loc.Tr("Please enter the amount 1-{0} of the item {1} you want to buy."), Mathf.Max(1, max), Core.Loc.Tr(name)), Limit(item, price, max), 1, Mathf.Max(1, max), price,
                n => c?.Command(ShopQuestion.Named(TextCommands.Buy(view, index, n), key)), owner: this);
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
            string name = UiText.ItemName(item), key = UiText.Str(item, "Name");
            _asking.Forget();
            Ui.Panel<QuantityPanel>().CancelFor(this);
            void Sell(int n) => c?.Command(ShopQuestion.Named(TextCommands.Sell(shop, view, index, n), key));
            // 0.70 formatstring [SellInfoOnly] "Sell one X, you will obtain N Silver Coin." and, in dlgSell, [SellInfo]
            // "Please enter the quantity of X (1~n) to be sold." over server_text [sellmoney] "Sell n, you will obtain N
            // Silver Coin.": the price is the ShowPrice the server puts on own items while a shop is open (Cod rc8: selling
            // "felt off", the dialogs named no price). No ShowPrice (an older server, or nothing sent yet) asks as before.
            int unit = UiText.Int(item, "ShowPrice");
            // no shop pays for the starter clothes: the server says so, there is nothing to ask first
            if (StarterClothes.Is(UiText.Str(item, "Name"))) Sell(1);
            else if (amount <= 1)
                Ui.Panel<MessageBoxPanel>().Ask(unit > 0 ? string.Format(Core.Loc.Tr("Sell {0}: you receive {1} silver."), Core.Loc.Tr(name), UiText.Money(unit)) : "Sell " + name + "?",
                    () => Sell(1), owner: this);
            else
                Ui.Panel<QuantityPanel>().Ask(string.Format(Core.Loc.Tr("Please enter the quantity of {0} (1~{1}) to be sold."), Core.Loc.Tr(name), amount), "", 1, amount, 0, Sell, "dlgSell",
                    live: unit > 0 ? (System.Func<int, string>)(n => n >= 1 && n <= amount ? string.Format(Core.Loc.Tr("Sell {0}: you receive {1} silver."), n, UiText.Money((long)n * unit)) : "You have " + amount + ".") : null,
                    owner: this, emptyIsAll: true);
        }
    }

    /// <summary>Row scrolling for the original item grids and the docked ships list.</summary>
    internal sealed class GridPager : MonoBehaviour, IScrollHandler
    {
        public static float ItemsX(int col) => 8 + 44 * col;
        public static float ItemsY(int row) => 30 + Mathf.Round(124f / 3f * row);

        Transform _bar;
        RectTransform _thumb;
        float _top, _travel;
        int _row, _last;
        System.Action<int> _change;

        public static GridPager Hook(VcoWindow window, Transform bar, System.Action<int> change)
        {
            // Listen for the wheel on the window: the cells and the XML grid are siblings.
            var pager = window.gameObject.AddComponent<GridPager>();
            pager._bar = bar;
            pager._change = change;
            var up = bar.Find("btn_sub") as RectTransform;
            var down = bar.Find("btn_add") as RectTransform;
            var thumb = bar.Find("btn_track") as RectTransform;
            if (up != null) up.GetComponent<Button>()?.onClick.AddListener(() => pager.Move(pager._row - 1));
            if (down != null) down.GetComponent<Button>()?.onClick.AddListener(() => pager.Move(pager._row + 1));
            if (up != null && down != null && thumb != null)
            {
                float top = -up.anchoredPosition.y + up.rect.height;
                float height = -down.anchoredPosition.y - top;
                if (height > thumb.rect.height)
                {
                    pager._thumb = thumb;
                    pager._top = top;
                    pager._travel = height - thumb.rect.height;
                    // One hit area over both the diamond and the bare track. Keep the two
                    // arrow buttons outside it and keep drags away from VcoWindow.
                    var hit = UiKit.Node(bar, "scrollTrack", 0, top, ((RectTransform)bar).rect.width, height);
                    hit.gameObject.AddComponent<Image>().color = Color.clear;
                    hit.gameObject.AddComponent<GridTrack>().Pager = pager;
                }
            }
            return pager;
        }

        public void Sync(int row, int last)
        {
            _row = row;
            _last = last;
            _bar.gameObject.SetActive(last > 0);
            if (_thumb != null && last > 0)
                _thumb.anchoredPosition = new Vector2(_thumb.anchoredPosition.x, -_top - _travel * row / last);
        }

        void Move(int row)
        {
            row = Mathf.Clamp(row, 0, _last);
            if (row != _row) _change(row);
        }

        public void OnScroll(PointerEventData e)
        {
            if (_last == 0 || e.scrollDelta.y == 0) return;
            Move(_row + (e.scrollDelta.y > 0 ? -1 : 1));
            e.Use();
        }

        public float Grab(float y)
        {
            float offset = y - (-_thumb.anchoredPosition.y - _top);
            return offset >= 0 && offset <= _thumb.rect.height ? offset : _thumb.rect.height * 0.5f;
        }

        public void Seek(float y) => Move(Mathf.RoundToInt(Mathf.Clamp01(y / _travel) * _last));
    }

    internal sealed class GridTrack : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public GridPager Pager;
        float _grab;

        public void OnPointerDown(PointerEventData e) => Seek(e, true);
        public void OnDrag(PointerEventData e) => Seek(e, false);

        void Seek(PointerEventData e, bool pressed)
        {
            if (e.button != PointerEventData.InputButton.Left ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var local)) return;
            if (pressed) _grab = Pager.Grab(-local.y);
            Pager.Seek(-local.y - _grab);
        }
    }
}

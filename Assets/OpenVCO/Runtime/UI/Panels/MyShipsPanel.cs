using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>One ship of the captain's fleet as the server's scFleetList tells it (ClientSession.ShipSale.cs).</summary>
    public sealed class FleetShip
    {
        public int Index, Model, Photo, Tier, Hull, HullMax, Sail, SailMax, Load, LoadMax, Cannons, Move, Fight, Structure, Price, Colour, SailCloth, Company;
        public bool Active, Here;
        public string Refusal, Port, Type, Name;
        /// <summary>The mast and helm fitted to her (ShipPartText), from the head line of the list.</summary>
        public string Parts = "";
        /// <summary>What she carries in her cells, her cannons too, and the models of figurehead and armour (script "ShipGear").</summary>
        public ShipGearNote Gear;

        /// <summary>When the list came, for the time she is still under way (ClientSession.ShipVoyage.cs).</summary>
        public float Heard;
        public int LeftSeconds => Gear == null || Gear.Left <= 0 ? 0 : Mathf.Max(1, Gear.Left - (int)(Time.unscaledTime - Heard));
        public bool UnderWay => LeftSeconds > 0;
        public int LeftMinutes => Minutes(LeftSeconds);
        public static int Minutes(int seconds) => Mathf.Max(1, Mathf.CeilToInt(seconds / 60f));

        /// <summary>"index,model,photo,tier,active,here,hull,max,sail,max,load,max,cannons,three levels,price,refusal,port,type,colour,sail cloth,name";
        /// null when it is no such row. The name is last, as it may hold a comma.</summary>
        public static FleetShip Read(string row)
        {
            var c = row.Split(new[] { ',' }, 23);
            if (c.Length < 23) return null;
            int N(int i) => int.TryParse(c[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            return new FleetShip
            {
                Index = N(0), Model = N(1), Photo = N(2), Tier = N(3), Active = N(4) != 0, Here = N(5) != 0, Hull = N(6), HullMax = N(7), Sail = N(8), SailMax = N(9),
                Load = N(10), LoadMax = N(11), Cannons = N(12), Move = N(13), Fight = N(14), Structure = N(15), Price = N(16), Refusal = c[17], Port = c[18], Type = c[19], Colour = N(20), SailCloth = N(21), Name = c[22],
            };
        }

        /// <summary>The flagship, then what lies in this port, then the others port by port; the biggest first.</summary>
        public static int Compare(FleetShip a, FleetShip b)
        {
            int by = b.Active.CompareTo(a.Active);
            if (by == 0) by = b.Here.CompareTo(a.Here);
            if (by == 0) by = string.CompareOrdinal(a.Port, b.Port);
            if (by == 0) by = b.Tier.CompareTo(a.Tier);
            return by != 0 ? by : a.Index.CompareTo(b.Index);
        }
    }

    /// <summary>What one ship carries, as the server's "ShipGear" tells it before the list (ClientSession.ShipGear.cs).</summary>
    [Serializable]
    public sealed class ShipGearNote
    {
        [Serializable] public sealed class Property { public string K, S; public double N; }
        [Serializable] public sealed class Piece
        {
            public int Cell;
            public string Name;
            public Property[] Props;
            [NonSerialized] Dictionary<string, object> _item;

            public Dictionary<string, object> Item
            {
                get
                {
                    if (_item != null) return _item;
                    _item = new Dictionary<string, object>();
                    foreach (var p in Props ?? Array.Empty<Property>())
                        _item[p.K] = !string.IsNullOrEmpty(p.S) ? p.S : Math.Abs(p.N - Math.Round(p.N)) < 1e-6 && Math.Abs(p.N) < int.MaxValue ? (object)(int)Math.Round(p.N) : (float)p.N;
                    return _item;
                }
            }
        }
        [Serializable] public sealed class All { public int Serial; public ShipGearNote[] Ships; }

        public int Index, Figurehead, Armour;
        public Piece[] Pieces;
        /// <summary>What it costs and how many seconds it takes to have her brought to this port (0: not offered), and the seconds
        /// she is still under way as the list came.</summary>
        public int Fee, Trip, Left;
        /// <summary>"there" when she lies in a colony, "here" when the captain stands in one: nobody sails that way for him.</summary>
        public string Colony;

        public Piece At(int cell) => Pieces == null ? null : Array.Find(Pieces, p => p.Cell == cell);
    }

    /// <summary>
    /// All ships of the captain in one list, eight places, the free ones shown (ours: 0.70 has only the dock window of two rows).
    /// The same window serves three ways: to look at (Ship Property, "My ships"), the Docker's dock (Take out Ship) and the
    /// Shipyard Boss's "Sell a ship". Fed by the script scFleetList; worked with the mouse or the arrow keys and Enter. A double-click,
    /// a right-click or Enter on the chosen row shows the ship by herself, with all her values.
    /// </summary>
    public sealed class MyShipsPanel : UiPanel, IUiInit
    {
        // the last column of a row holds her cells, five over four
        const float GearCell = 20, GearW = 5 * (GearCell + 1) + 4;
        const float W = 600 + GearW, At = 21, Wide = W - 2 * At, RowH = 44;
        /// <summary>The cells of the ship's sheet (view 10) in the order shown, and what belongs there.</summary>
        static readonly (int Cell, string Words)[] GearCells =
        {
            (3, "Figurehead"), (1, "Ship Armour"), (4, "Larboard cannons"), (5, "Starboard cannons"), (2, "Ram"),
            (6, "Grappling hook"), (7, "Thrower"), (8, "Fishing net"), (9, "Mines"),
        };
        static readonly Color Ink = TimberYard.Ink, Cream = TimberYard.Cream, Gilt = TimberYard.Gilt,
            Pale = new Color32(200, 190, 165, 255), Good = new Color32(170, 230, 140, 255), Bad = new Color32(255, 140, 112, 255);

        readonly List<FleetShip> _ships = new List<FleetShip>();
        readonly BoardKeys _keys = new BoardKeys();
        RectTransform _body;
        string _mode = "own";
        int _serial, _places = 8, _selected, _shown;
        float _pickedAt;
        float _nextLook;
        int _minutesShown;
        ShipDoll _doll;
        float _dockAt = -100;
        readonly System.Text.StringBuilder _incoming = new System.Text.StringBuilder();
        ShipGearNote.All _gear;

        /// <summary>The server has just sent the dock as a list, so the small dock window stays shut (older servers send only its view).</summary>
        internal bool HasDock => Time.unscaledTime - _dockAt < 5f;

        protected internal override int MenuNpc => TiedTo;
        internal override bool HasArrows => true;
        internal override bool KeyIn(string key) => _keys.Press(key);
        internal override void Restyle() { if (Window != null) { Hide(); _body = null; Dispose(); } }

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb == "scFleetList") Take(cmd.Fields);
                else if (cmd.Verb == "ShipGear") TakeGear(cmd.Words);
            };
            Ui.Items += v =>
            {
                if (v.Id == DockPanel.View && IsOpen && _mode == "dock" && Client != null && !Client.World.Views.ContainsKey(DockPanel.View)) Hide();
            };
        }

        /// <summary>"ShipGear Ships offset length piece", in pieces as the pages of an NPC come.</summary>
        void TakeGear(string[] words)
        {
            if (words.Length != 4 || !int.TryParse(words[1], out int offset) || !int.TryParse(words[2], out int length)) return;
            if (offset == 0) { _incoming.Clear(); _gear = null; }
            if (offset != _incoming.Length || offset + words[3].Length > length) return;
            _incoming.Append(words[3]);
            if (_incoming.Length == length)
                _gear = JsonUtility.FromJson<ShipGearNote.All>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(_incoming.ToString())));
        }

        void Take(string[] parts)
        {
            var head = parts[0].Split(',');
            if (head.Length < 3) return;
            string mode = head[1];
            int.TryParse(head[0], out _serial);
            if (int.TryParse(head[2], out int places)) _places = places;
            _ships.Clear();
            string[] fitted = head.Length > 4 ? head[4].Split(';') : new string[0]; // the masts and helms of each ship, in the order of the rows
            string[] companies = head.Length > 5 ? head[5].Split(';') : new string[0]; // S/Company of each ship, in the same order
            for (int i = 1; i < parts.Length; i++)
                if (FleetShip.Read(parts[i]) is FleetShip ship)
                {
                    if (i <= fitted.Length) ship.Parts = fitted[i - 1];
                    if (i <= companies.Length) int.TryParse(companies[i - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ship.Company);
                    if (_gear != null && _gear.Serial == _serial && _gear.Ships != null) ship.Gear = Array.Find(_gear.Ships, g => g.Index == ship.Index);
                    ship.Heard = Time.unscaledTime;
                    _ships.Add(ship);
                }
            _ships.Sort(FleetShip.Compare);
            if (mode == "dock") _dockAt = Time.unscaledTime;
            bool other = mode != _mode;
            _mode = mode;
            _selected = _shown = 0;
            if (!IsOpen || other)
            {
                Ui.Panel<RebuildPanel>().Hide();
                if (mode == "own") TiedTo = 0;
                else TieToDialogueNpc();
                Show();
                Place();
            }
            else Refresh();
        }

        /// <summary>Beside the ship's sheet when it was opened from there, else where the NPC's page stood.</summary>
        void Place()
        {
            var w = (RectTransform)Window.transform;
            w.anchoredPosition = new Vector2(_mode == "own" ? 6 : ConversationView.X, -40);
            UiDragHandle.Clamp(w);
        }

        public override void Tick()
        {
            // the dock and the sale take the place of the NPC's page, as the shop does
            if (IsOpen && _mode != "own" && Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Hide();
            if (!IsOpen || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1;
            var sailing = _ships.Find(s => s.UnderWay);
            if (sailing == null) return;
            // the dock hears of her arrival from the server; the captain's own list asks again
            if (_mode == "own" && Time.unscaledTime - sailing.Heard > sailing.Gear.Left + 2) { sailing.Heard = Time.unscaledTime; Client?.Command("FleetList"); }
            else if (sailing.LeftMinutes != _minutesShown) Refresh();
        }

        protected override void OnWalkedAway() => ByeToTiedNpc();
        protected override void OnHide()
        {
            _shown = 0;
            if (_doll != null) _doll.Active = false;
            Ui.Panel<MessageBoxPanel>().CancelQuestions(this);
        }
        protected override VcoWindow Build() => Bare("dlgFleetList", W, 500, ConversationView.X, 40);

        FleetShip Selected => _ships.Find(s => s.Index == _selected);

        /// <summary>A click chooses her; a second one soon after it, or Enter on the ship already chosen, shows her.</summary>
        void Choose(FleetShip ship, bool again)
        {
            bool twice = _selected == ship.Index && (again || Time.unscaledTime - _pickedAt < 0.4f);
            _pickedAt = Time.unscaledTime;
            _selected = ship.Index;
            if (twice) Details(ship);
            else Refresh();
        }

        void Details(FleetShip ship)
        {
            _selected = _shown = ship.Index;
            if (_doll != null) _doll.ResetView();
            Refresh();
        }

        void ToList()
        {
            _shown = 0;
            Refresh();
        }

        static string TypeOf(FleetShip s) => Loc.Tr(UiText.Get(s.Type)) + ", " + string.Format(Loc.Tr("level {0}"), s.Tier);

        /// <summary>The Docker sends for a ship in another port: the price and the time first, then no way back.</summary>
        void HaveBrought()
        {
            if (!(Selected is FleetShip ship) || !MayCome(ship)) return;
            string order = "BringShip " + _serial.ToString(CultureInfo.InvariantCulture) + " " + ship.Index.ToString(CultureInfo.InvariantCulture) + " " + ship.Gear.Fee.ToString(CultureInfo.InvariantCulture);
            Ui.Panel<MessageBoxPanel>().Ask(string.Format(Loc.Tr("Have {0} brought here from {1}?"), ship.Name, Loc.Tr(ship.Port)) + "\n" + Journey(ship)
                + "\n" + Loc.Tr("You pay now. She cannot be called back, and there is no refund."), () => Client?.Command(order), owner: this, noFirst: true, yesWord: "Order", noWord: "Not now");
        }

        static string ColonyLine(FleetShip ship) => string.IsNullOrEmpty(ship?.Gear?.Colony) ? null
            : Loc.Tr(ship.Gear.Colony == "there" ? "Your ship lies in a colony. Nobody sails there for you; fetch her yourself." : "You are in a colony. Nobody brings a ship here for you.");
        bool MayCome(FleetShip ship) => _mode == "dock" && !ship.Active && !ship.Here && !ship.UnderWay && ship.Gear != null && ship.Gear.Fee > 0 && ship.Gear.Trip > 0 && !_ships.Exists(s => s.UnderWay);
        static string Journey(FleetShip ship) => string.Format(Loc.Tr("Price: {0} silver. Voyage: {1} min."), UiText.Money(ship.Gear.Fee), FleetShip.Minutes(ship.Gear.Trip));

        void TakeOut()
        {
            if (Selected is FleetShip ship) Client?.Command("ChangeShip " + ship.Index.ToString(CultureInfo.InvariantCulture));
        }

        void Sell()
        {
            if (!(Selected is FleetShip ship) || ship.Refusal.Length > 0) return;
            string text = (ship.Price > 0 ? string.Format(Loc.Tr("Sell {0} for {1} silver?"), ship.Name, UiText.Money(ship.Price))
                    : string.Format(Loc.Tr("Give up {0}? The yard pays nothing for her."), ship.Name)) + "\n" + TypeOf(ship)
                + "\n" + string.Format(Loc.Tr("Lost with her: Maneuverability {0}, Military Equipment {1}, Structure {2}."), ship.Move, ship.Fight, ship.Structure)
                + (ship.Cannons > 0 ? "\n" + string.Format(Loc.Tr("Her {0} cannons go onto your flagship's Equip page."), ship.Cannons) : "")
                + GearInQuestion(ship)
                + "\n" + Loc.Tr("This cannot be undone.");
            string order = "SellShip " + _serial.ToString(CultureInfo.InvariantCulture) + " " + ship.Index.ToString(CultureInfo.InvariantCulture);
            Ui.Panel<MessageBoxPanel>().Ask(text, () => Client?.Command(order), owner: this, noFirst: true, yesWord: "Sell", noWord: "Not now");
        }

        /// <summary>"Her equipment goes onto ...: Fire Swordfish, Light Ram" for the question before a sale; nothing for a bare ship.</summary>
        static string GearInQuestion(FleetShip ship)
        {
            var names = new List<string>();
            foreach (var piece in ship.Gear?.Pieces ?? Array.Empty<ShipGearNote.Piece>())
                if (piece.Cell != 4 && piece.Cell != 5)
                {
                    int amount = UiText.Int(piece.Item, "Amount", 1);
                    names.Add((amount > 1 ? amount + " \u00d7 " : "") + Loc.Tr(UiText.ItemName(piece.Item)));
                }
            return names.Count == 0 ? "" : "\n" + string.Format(Loc.Tr("Her equipment goes onto your flagship's Equip page, or into your warehouse when that is full: {0}."), string.Join(", ", names));
        }

        /// <summary>A piece of a docked ship can be brought to the flagship in the port where both lie.</summary>
        static bool Brings(FleetShip ship, int cell) => !ship.Active && ship.Here && cell != 4 && cell != 5 && !(UiData.AtSea);

        void Bring(FleetShip ship, ShipGearNote.Piece piece)
        {
            string order = "TakeShipGear " + _serial.ToString(CultureInfo.InvariantCulture) + " " + ship.Index.ToString(CultureInfo.InvariantCulture)
                + " " + piece.Cell.ToString(CultureInfo.InvariantCulture) + " " + piece.Name;
            Ui.Panel<MessageBoxPanel>().Ask(string.Format(Loc.Tr("Bring this from {0} to your flagship: {1}?"), ship.Name, Loc.Tr(UiText.ItemName(piece.Item))), () => Client?.Command(order), owner: this);
        }

        /// <summary>Her cells: a picture for each piece with the usual tooltip, a dark empty place for the others.</summary>
        void Cells(RectTransform on, FleetShip ship, float x, float y, float size, int across)
        {
            for (int i = 0; i < GearCells.Length; i++)
            {
                var (cell, words) = GearCells[i];
                var piece = ship.Gear?.At(cell);
                float left = x + i % across * (size + 1), top = y + i / across * (size + 1);
                var rim = UiKit.Image(on, "gear" + cell, left, top, size, size, UiStyle.White, piece != null ? new Color32(160, 116, 40, 255) : new Color32(84, 62, 36, 90), true);
                UiKit.Image(rim.transform, "well", 1, 1, size - 2, size - 2, UiStyle.White, piece != null ? new Color32(44, 30, 18, 255) : new Color32(24, 17, 11, 120));
                bool brings = piece != null && Brings(ship, cell);
                if (piece != null)
                {
                    var icon = UiData.ItemIcon(piece.Item);
                    if (icon != null) UiKit.Image(rim.transform, "icon", 1, 1, size - 2, size - 2, icon, Color.white);
                    int amount = UiText.Int(piece.Item, "Amount", 1);
                    if (amount > 1 && size > 26) Outlined(Write(rim.rectTransform, 1, size - 15, size - 3, 14, amount.ToString(CultureInfo.InvariantCulture), 11, Cream, TextAnchor.LowerRight, true));
                }
                UiTooltip.Attach(rim, () => piece == null ? Loc.Tr(words) + ": " + Loc.Tr("empty")
                    : UiText.ItemTooltip(piece.Item) + (brings ? TipText.Hint("Click: bring it to your flagship") : ""));
                var click = rim.gameObject.AddComponent<GearClick>();
                click.Left = () => { if (brings) Bring(ship, piece); else if (_shown == 0) Choose(ship, false); };
                click.Right = () => { if (_shown == 0) Details(ship); };
                Window.Know(rim);
            }
        }

        /// <summary>Why she cannot be sold, short enough for her row.</summary>
        static string Why(FleetShip s)
        {
            switch (s.Refusal)
            {
                case "active": return Loc.Tr("your flagship");
                case "last": return Loc.Tr("your last ship");
                case "port": return Loc.Tr("not in this port");
                case "way": return Loc.Tr("still under way");
                case "guns": return Loc.Tr("no room for her cannons");
                case "gear": return Loc.Tr("no room for her equipment");
                case "purse": return Loc.Tr("your purse is full");
                default: return Loc.Tr("only at a shipyard");
            }
        }

        string Tip(FleetShip s)
        {
            var tip = new System.Text.StringBuilder("<color=#ffd66e>").Append(s.Name).Append("</color>\n");
            if (CompanyShipPanel.Label(s.Company) is var company && company.Length > 0) tip.Append(company).Append('\n');
            tip.Append(TypeOf(s));
            void Line(string words, string value) => tip.Append('\n').Append(Loc.Tr(words)).Append(": ").Append(value);
            Line("Hull", s.Hull + " / " + s.HullMax);
            Line("Sail", s.Sail + " / " + s.SailMax);
            Line("Hold", s.Active ? s.Load + " / " + s.LoadMax : s.LoadMax.ToString(CultureInfo.InvariantCulture));
            Line("Cannons", s.Cannons.ToString(CultureInfo.InvariantCulture));
            Line("Maneuverability", s.Move.ToString(CultureInfo.InvariantCulture));
            Line("Military Equipment", s.Fight.ToString(CultureInfo.InvariantCulture));
            Line("Structure", s.Structure.ToString(CultureInfo.InvariantCulture));
            foreach (string line in ShipPartText.Lines(s.Parts)) tip.Append("\n<color=").Append(UiTooltip.Bright).Append('>').Append(line).Append("</color>");
            if (s.UnderWay) tip.Append("\n<color=#ffd27a>").Append(string.Format(Loc.Tr("Under way to {0}, {1} min left."), Loc.Tr(s.Port), s.LeftMinutes)).Append("</color>");
            else if (_mode == "dock" && !s.Here && s.Gear != null && s.Gear.Fee > 0 && s.Gear.Trip > 0) tip.Append("\n<color=#ffd27a>").Append(Loc.Tr("Have her brought here")).Append(". ").Append(Journey(s)).Append("</color>");
            else if (_mode == "dock" && ColonyLine(s) is string colony) tip.Append("\n<color=#ffd27a>").Append(colony).Append("</color>");
            if (_mode == "dock" && !s.Here && !s.UnderWay) tip.Append("\n<color=#ff8c70>").Append(string.Format(Loc.Tr("She lies in {0} and can only be taken out there."), Loc.Tr(s.Port))).Append("</color>");
            if (!s.Active) tip.Append('\n').Append(Loc.Tr("Crew and cargo travel with your flagship."));
            if (_mode == "sell") tip.Append('\n').Append(Loc.Tr("The yard pays a fifth of the silver spent on her. A gift brings nothing."));
            if (_mode == "sell" && s.Refusal.Length > 0) tip.Append("\n<color=#ff8c70>").Append(Why(s)).Append("</color>");
            return tip.ToString();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            int lit = _keys.At;
            var body = TimberYard.Clean(Window, ref _body, _keys);
            bool own = _mode == "own", sell = _mode == "sell";
            _minutesShown = _ships.Find(s => s.UnderWay)?.LeftMinutes ?? 0;
            var single = _shown != 0 ? _ships.Find(s => s.Index == _shown) : null;
            if (_doll != null) _doll.Active = single != null;
            if (single != null) { Single(body, single); return; }
            float y = Inner + (own ? 52 : Head + 3);
            string head = Loc.Tr(sell ? "Which ship do you want to sell?" : own ? "Crew and cargo travel with your flagship." : "Ships in the dock");
            var title = Write(body, At + 8, y, Wide - 130, 24, head, 17, Gilt, TextAnchor.MiddleLeft, true);
            Smaller(title, Wide - 130, 12);
            Outlined(title);
            var count = Write(body, At + Wide - 118, y, 110, 24, _ships.Count + " / " + _places, 15, Cream, TextAnchor.MiddleRight);
            Outlined(count);
            y += 27;

            int rows = Mathf.Max(_places, _ships.Count);
            for (int i = 0; i < rows; i++)
            {
                if (i < _ships.Count) Row(body, i, y + i * RowH, _ships[i], sell);
                else
                {
                    var free = Board(body, "free" + i, At, y + i * RowH, Wide, RowH - 2, "tall");
                    var words = Write(free.Words, 46, 0, Wide - 60, RowH - 2, Loc.Tr("Free place"), 14, Pale, TextAnchor.MiddleLeft);
                    free.Lay(words, null, null);
                    free.Answer.Off = true;
                }
            }
            y += rows * RowH + 4;

            var chosen = Selected;
            if (own) Foot(body, y, ("Close", Dismiss, false));
            else if (sell) Foot(body, y, ("Sell", Sell, chosen == null || chosen.Refusal.Length > 0), ("Back", Dismiss, false));
            else if (chosen != null && !chosen.Active && !chosen.Here && ColonyLine(chosen) is string colony) Foot(body, y, colony, ("Back", Dismiss, false));
            else if (chosen != null && !chosen.Active && !chosen.Here && !chosen.UnderWay) Foot(body, y, ("Have her brought here", HaveBrought, !MayCome(chosen)), ("Back", Dismiss, false));
            else Foot(body, y, ("Take out Ship", TakeOut, chosen == null || chosen.Active || !chosen.Here), ("Back", Dismiss, false));
            if (lit >= 0 && lit < _keys.Count) _keys.Light(lit);
        }

        /// <summary>One ship by herself: her model (left-drag turns it) and every value, on parchment.</summary>
        void Single(RectTransform body, FleetShip ship)
        {
            const float picture = 170, line = 21;
            float y = Inner + (_mode == "own" ? 52 : Head + 3);
            UiKit.Image(body, "rim", At + 3, y, Wide - 6, picture, UiStyle.White, new Color32(160, 116, 40, 255));
            UiKit.Image(body, "sea", At + 4, y + 1, Wide - 8, picture - 2, UiStyle.White, UiStyle.ShipGround);
            if (_doll == null) _doll = ShipDoll.Create(Wide - 10, picture - 4, new Vector3(12000, -2000, 0));
            _doll.Active = true;
            _doll.ModelOverride = ship.Model;
            _doll.Overrides["S/SailTex"] = ship.SailCloth;
            _doll.Overrides[Rendering.ShipFactory.ColorProperty] = ship.Colour;
            _doll.Overrides[ItemModels.CompanyShips.Property] = ship.Company;
            _doll.Overrides["S/ArmStatuary"] = ship.Gear?.Figurehead ?? 0;
            _doll.Overrides[Rendering.ShipFactory.ArmorProperty] = ship.Gear?.Armour ?? 0;
            var model = UiKit.Node(body, "shipModel", At + 5, y + 2, Wide - 10, picture - 4).gameObject.AddComponent<RawImage>();
            model.texture = _doll.Texture;
            PreviewDrag.Attach(model.gameObject, by => { if (_doll != null) _doll.Turn(by); });
            y += picture + 6;
            const float cells = 36;
            Cells(body, ship, (W - GearCells.Length * (cells + 1)) / 2, y, cells, GearCells.Length);
            y += cells + 6;

            var fitted = ShipPartText.Lines(ship.Parts);
            float high = 30 + (6 + fitted.Count) * line + 10;
            float wide = Wide - 8, half = wide / 2;
            var paper = UiKit.Node(body, "paper", At + 4, y, wide, high);
            var name = Write(paper, 14, 5, wide - 28, 25, ship.Name + " \u2013 " + (ship.Company > 0 ? CompanyShipPanel.Label(ship.Company) : TypeOf(ship)), 16, Ink, TextAnchor.MiddleLeft, true);
            Smaller(name, wide - 28, 11);
            void Line(int column, int i, string words, string value)
            {
                float x = 14 + column * half, w = half - 28;
                var label = Write(paper, x, 32 + i * line, w * 0.6f, line, Loc.Tr(words), 14, Ink, TextAnchor.MiddleLeft);
                Smaller(label, w * 0.6f, 10);
                var number = Write(paper, x + w * 0.6f, 32 + i * line, w * 0.4f, line, value, 14, Ink, TextAnchor.MiddleRight, true);
                Smaller(number, w * 0.4f, 10);
            }
            string N(int v) => v.ToString(CultureInfo.InvariantCulture);
            Line(0, 0, "Hull", ship.Hull + " / " + ship.HullMax);
            Line(0, 1, "Sail", ship.Sail + " / " + ship.SailMax);
            Line(0, 2, "Hold", ship.Active ? ship.Load + " / " + ship.LoadMax : N(ship.LoadMax));
            Line(0, 3, "Cannons", N(ship.Cannons));
            Line(1, 0, "Maneuverability", N(ship.Move));
            Line(1, 1, "Military Equipment", N(ship.Fight));
            Line(1, 2, "Structure", N(ship.Structure));
            Line(1, 3, "Port", Loc.Tr(ship.Port));
            string note = _mode == "sell" ? ship.Refusal.Length > 0 ? Why(ship) : Worth(ship) : ship.Active ? Loc.Tr("Flagship")
                : ship.UnderWay ? string.Format(Loc.Tr("Under way to {0}, {1} min left."), Loc.Tr(ship.Port), ship.LeftMinutes) : Loc.Tr("Crew and cargo travel with your flagship.");
            for (int i = 0; i < fitted.Count; i++) Smaller(Write(paper, 14, 32 + (4 + i) * line, wide - 28, line, fitted[i], 14, Ink, TextAnchor.MiddleLeft), wide - 28, 10);
            var last = Write(paper, 14, 34 + (4 + fitted.Count) * line, wide - 28, 2 * line, note, 14, Ink, TextAnchor.MiddleCenter);
            Smaller(last, wide - 28, 10);
            Sheet(paper, wide, high);
            y += high + 10;
            Foot(body, y, ("Back", ToList, false));
        }

        static string Worth(FleetShip s) => s.Price > 0 ? string.Format(Loc.Tr("{0} silver"), UiText.Money(s.Price)) : Loc.Tr("no value");

        /// <summary>Cuts a caption that is still too wide at its smallest and ends it in "..."; the tooltip has the whole words.</summary>
        static void Cut(Text t, string words, string after, float width)
        {
            t.text = words + after;
            for (int n = words.Length - 1; n > 0 && t.preferredWidth > width; n--) t.text = words.Substring(0, n).TrimEnd() + "..." + after;
        }

        void Row(RectTransform body, int i, float y, FleetShip ship, bool sell)
        {
            var row = Board(body, "ship" + i, At, y, Wide, RowH - 2, "tall");
            row.Answer.Chosen = ship.Index == _selected;
            var icon = VcoUi.Sprites.Icon(ship.Photo);
            if (icon != null) UiKit.Image(row.Words, "icon", 7, 4, 34, 34, icon, Color.white);

            Text Cell(float x, float top, float w, string words, int size, Color colour, TextAnchor side = TextAnchor.MiddleLeft, bool bold = false)
            {
                var t = Write(row.Words, x, top, w, 19, words, size, colour, side, bold);
                Smaller(t, w, 9);
                Outlined(t);
                return t;
            }
            const float a = 47, b = 228, c = 324, d = 456;
            float last = Wide - GearW - d - 12;
            Cells(row.Words, ship, Wide - GearW - 2, 0, GearCell, 5);
            var name = Cell(a, 2, b - a - 8, ship.Name, 15, Cream, bold: true);
            if (ship.Company > 0) Cell(a, 21, b - a - 8, CompanyShipPanel.Label(ship.Company), 12, Gilt);
            else Cut(Cell(a, 21, b - a - 8, "", 12, Pale), Loc.Tr(UiText.Get(ship.Type)), ", " + string.Format(Loc.Tr("level {0}"), ship.Tier), b - a - 8);
            Cell(b, 2, c - b - 8, Loc.Tr(ship.Port), 14, Gilt, bold: true);
            Cell(b, 21, c - b - 8, ship.UnderWay ? string.Format(Loc.Tr("under way, {0} min"), ship.LeftMinutes) : Loc.Tr(ship.Active ? "Flagship" : ship.Here ? "here" : "elsewhere"), 12, ship.Active || ship.UnderWay ? Gilt : ship.Here ? Good : Pale);
            Cell(c, 2, d - c - 8, Loc.Tr("Hull") + " " + ship.Hull + " / " + ship.HullMax, 12, ship.Hull < ship.HullMax ? Bad : Cream);
            Cell(c, 21, d - c - 8, Loc.Tr("Sail") + " " + ship.Sail + " / " + ship.SailMax, 12, ship.Sail < ship.SailMax ? Bad : Cream);
            if (sell)
            {
                bool can = ship.Refusal.Length == 0;
                if (can) Cell(d, 11, last, Worth(ship), ship.Price > 0 ? 14 : 12, ship.Price > 0 ? Gilt : Pale, TextAnchor.MiddleRight, ship.Price > 0);
                else
                {
                    var why = Write(row.Words, d, 2, last, 38, Why(ship), 12, Bad, TextAnchor.MiddleRight, pitch: 15); // two lines at most
                    Smaller(why, last * 1.7f, 9);
                    Outlined(why);
                }
            }
            else
            {
                Cell(d, 2, last, Loc.Tr("Hold") + " " + (ship.Active ? ship.Load + " / " : "") + ship.LoadMax, 12, Cream);
                Cell(d, 21, last, Loc.Tr("Cannons") + " " + ship.Cannons, 12, Cream);
            }
            row.Lay(name, null, () => Choose(ship, false));
            _keys.Add(row.Answer, () => Choose(ship, true));
            row.Face.gameObject.AddComponent<RightClick>().Go = () => Details(ship);
            Window.Know(row.Face);
            UiTooltip.Attach(row.Face, () => Tip(ship));
        }

        void Foot(RectTransform body, float y, params (string Words, Action Go, bool Off)[] acts) => Foot(body, y, null, acts);

        /// <summary>The buttons below the list; with a <paramref name="line"/> that says why there is no choice, that line and one button.</summary>
        void Foot(RectTransform body, float y, string line, params (string Words, Action Go, bool Off)[] acts)
        {
            float each = line != null ? 140 : acts.Length == 1 ? 180 : (Wide + 4) / acts.Length - 4;
            if (line != null)
            {
                float wide = Wide - each - 16;
                var words = Write(body, At + 6, y, wide, 32, line, 13, Cream, TextAnchor.MiddleLeft, pitch: 15); // two lines at most
                Smaller(words, wide * 1.7f, 9);
                Outlined(words);
            }
            for (int i = 0; i < acts.Length; i++)
            {
                var plank = Button(body, "btn" + i, line != null ? At + Wide - each : acts.Length == 1 ? (W - each) / 2 : At + i * (each + 4), y, each, 32, Loc.Tr(acts[i].Words), acts[i].Off ? null : acts[i].Go);
                plank.Answer.Off = acts[i].Off;
                _keys.Add(plank.Answer, acts[i].Off ? null : acts[i].Go);
                Window.Know(plank.Face);
                if (acts[i].Words == "Have her brought here")
                    UiTooltip.Attach(plank.Face, () => !(Selected is FleetShip one) ? null : MayCome(one) ? Journey(one)
                        : _ships.Exists(s => s.UnderWay) ? Loc.Tr("Only one ship can be brought at a time.") : Loc.Tr("She cannot be brought here."));
                if (acts[i].Words == "Take out Ship")
                    UiTooltip.Attach(plank.Face, () => Selected is FleetShip far && !far.Here && !far.UnderWay ? string.Format(Loc.Tr("She lies in {0} and can only be taken out there."), Loc.Tr(far.Port)) : null);
            }
            y += 32 + 4 + Inner;
            var world = Client?.World;
            if (_mode == "own") { Frame(body, W, y, null, null); Title(body, W, Loc.Tr("My ships")); }
            else Frame(body, W, y, world?.Find(TiedTo != 0 ? TiedTo : Ui.Panel<NpcDialogPanel>().NpcId), world != null ? Loc.Tr(UiData.SceneName(world.SceneId) ?? "") : "");
            Timber(body, W, y);
            TimberKit.Close(body, W, Dismiss, _mode == "own" ? "Close" : "Back");
            var w = (RectTransform)Window.transform;
            w.sizeDelta = new Vector2(W, y);
            UiDragHandle.Clamp(w);
        }
    }

    /// <summary>Both clicks on a small cell that lies on a board.</summary>
    public sealed class GearClick : MonoBehaviour, IPointerClickHandler
    {
        public Action Left, Right;
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging) return;
            if (e.button == PointerEventData.InputButton.Left) Left?.Invoke();
            else if (e.button == PointerEventData.InputButton.Right) Right?.Invoke();
        }
    }

    /// <summary>A right-click on a board, whose own click is the left one.</summary>
    public sealed class RightClick : MonoBehaviour, IPointerClickHandler
    {
        public Action Go;
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Right && !e.dragging) Go?.Invoke(); }
    }
}

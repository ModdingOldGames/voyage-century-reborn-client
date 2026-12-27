using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>BBO dlgPet / PetHelp layout over the 0.70 pet rules and artwork.
    /// scPetRoster carries the list. Only the selected pet needs the full scPetInfo snapshot.</summary>
    public sealed class PetPanel : UiPanel, IFeedPanel
    {
        public const int Head = 102; // shortcut payload = persistent pet id : portrait
        static readonly Color Gold = new Color32(245, 196, 93, 255), Pale = new Color32(248, 231, 184, 255);
        static readonly string[] Orders = { "Attack", "Defend", "Follow", "Stop", "Feed" };
        static readonly int[] GearX = { 169, 214, 261, 307, 169, 214 };
        static readonly string[] Gear = { "Collar", "Leash", "Nameplate", "Certificate", "Feet ring", "Reserved" };
        static readonly string[] Basic = { "HP", "Attack", "Defense", "Hitting", "Dodge" };
        static readonly string[] Extra = { "Critical", "Resistance", "Dmg bonus", "Reduction", "Parry" };
        static readonly string[] Care = { "HP", "Satiety", "Health", "Loyalty" };
        static readonly Color[] Colours = { new Color32(163, 46, 36, 255), new Color32(190, 113, 24, 255),
            new Color32(42, 127, 154, 255), new Color32(58, 135, 79, 255), new Color32(45, 99, 175, 255) };
        readonly ItemSlot[] _gear = new ItemSlot[6], _skills = new ItemSlot[8], _bag = new ItemSlot[36];
        readonly GameObject[] _skillLocks = new GameObject[8], _bagLocks = new GameObject[36];
        readonly Button[] _forget = new Button[8], _orders = new Button[5];
        readonly Text[] _stats = new Text[5], _fromGear = new Text[5], _growth = new Text[5], _extra = new Text[5], _meterText = new Text[5];
        readonly Image[] _meters = new Image[5];
        readonly InputField[] _threshold = new InputField[3];
        Text _name, _state, _load, _time, _hint;
        Button _land, _sea, _rename, _auto, _package, _return;
        RectTransform _rows, _recover, _pack, _help;
        ScrollRect _scroll;
        RawImage _portrait;
        PaperDoll _doll;
        string _selected, _active, _listRaw, _infoRaw;
        Vector2 _statAt;
        string[] _list = Array.Empty<string>(), _f = Array.Empty<string>();
        bool _water;
        float _poll;
        bool _expectRoster;

        public void OpenFromServer()
        {
            // OpenPetWnd already has a selection snapshot in flight. Requesting
            // another here would override a newly added pet with the active one.
            _expectRoster = true;
            try { Show(); }
            finally { _expectRoster = false; }
        }
        string Str(int i) => i < _f.Length ? _f[i] : "";
        static int Value(string s) => int.TryParse(s, out int n) ? n : 0;
        int Num(int i) => Value(Str(i));
        bool Called => _selected != "" && _selected == _active && Str(21) == "out";

        public static bool Whistle(IDictionary<string, object> item)
        {
            string key = UiText.Str(item, "Name");
            return key.StartsWith("IDName_call", StringComparison.OrdinalIgnoreCase) || key.StartsWith("Seawhistle", StringComparison.OrdinalIgnoreCase);
        }

        public static bool Register(ItemSlot source)
        {
            if (source.View != ViewId.BagItems || !(source.Payload is IDictionary<string, object> item) || !Whistle(item)) return false;
            Feeds.Send("PetRoster add " + source.Index + " " + UiText.Str(item, "Name"));
            return true;
        }

        public static string Id(ItemSlot slot) => (slot.Payload as string ?? "").Split(':')[0];
        public static void SetHead(ItemSlot slot, string payload, string tip = "Call or recall pet")
        {
            var bits = payload.Split(':');
            slot.Set(VcoUi.Sprites.PetPortrait(bits.Length > 1 ? Value(bits[1]) : 0), 0, payload, tip);
        }

        void Send(string action, string args = "")
        {
            if (!string.IsNullOrEmpty(_selected)) Feeds.Send("PetRoster " + action + " " + _selected + " " + args);
        }

        internal static Sprite SkillArt(string key)
        {
            var path = UiText.IniOf("shortcut/-1001.ini")?.Get(key, "image")?.Trim().Replace('\\', '/');
            return string.IsNullOrEmpty(path) ? UiData.SkillIcon(key) : VcoUi.Sprites.File("TEXTURES/" + path);
        }

        // Optional later-client symbols. The 0.70 layout still has every
        // caption and control when this sheet isn't installed.
        static Sprite Symbol(int x, int y, int size) => VcoUi.Sprites.BboSub("dlgPet", x, y, x + size, y + size);

        static void Emblem(Transform parent, int x, int y, int u, int v, int size = 26)
        {
            var art = Symbol(u, v, 30);
            if (art != null) UiKit.Image(parent, "Emblem", x, y, size, size, art);
        }

        static Text Label(Transform p, float x, float y, float w, string text, int size = 12, Color? colour = null, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = UiKit.Label(p, x, y, w, 20, text, size, colour ?? Gold, align);
            t.raycastTarget = false;
            t.supportRichText = false;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 9;
            t.resizeTextMaxSize = size;
            return t;
        }

        static RectTransform Box(Transform p, string name, float x, float y, float w, float h)
        {
            var rt = UiKit.Node(p, name, x, y, w, h);
            ScriptUi.Box(rt);
            return rt;
        }

        void Meter(Transform p, int i, int x, int y, int w)
        {
            var rt = Box(p, "Meter" + i, x, y, w, 19);
            var fill = UiKit.Image(rt, "fill", 2, 2, w - 4, 15, UiStyle.White, Colours[i]);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            _meters[i] = fill;
            _meterText[i] = Label(rt, 1, 0, w - 2, "", 12, Color.white, TextAnchor.MiddleCenter);
        }

        protected override VcoWindow Build()
        {
            var w = ScriptUi.Sheet("dlgPet", "Pet System Interface", 738, 592, y: 38);
            var p = w.transform;
            _land = ScriptUi.Tab(p, 20, 53, 78, "Land", () => Tab(false), "btnLand");
            _sea = ScriptUi.Tab(p, 99, 53, 78, "Sea", () => Tab(true), "btnSea");
            _rows = ScriptUi.List(p, 20, 77, 158, 474, out _scroll, "PetRoster");
            var preview = Box(p, "Preview", 182, 54, 199, 300);
            var backdrop = VcoUi.Sprites.BboSub("dlgPet", 168, 63, 342, 293);
            UiKit.Image(preview, "Backdrop", 3, 25, 193, 225, backdrop ?? UiStyle.White,
                backdrop == null ? new Color32(9, 28, 62, 255) : Color.white);
            UiKit.Node(preview, "PetRays", 3, 25, 193, 225).gameObject.AddComponent<PetBackdrop>();
            var raw = UiKit.Node(preview, "PetModel", 3, 25, 193, 225);
            _portrait = raw.gameObject.AddComponent<RawImage>();
            PreviewDrag.Attach(raw.gameObject, degrees => _doll?.Turn(degrees));
            _name = Label(preview, 4, 3, 191, "", 15, Pale, TextAnchor.MiddleCenter);
            _state = Label(preview, 4, 251, 191, "", 12, Gold, TextAnchor.MiddleCenter);
            Meter(preview, 4, 9, 274, 181);
            var equipment = Box(p, "Equipment", 182, 357, 199, 194);
            Label(equipment, 0, 4, 199, "Equipment", 15, Gold, TextAnchor.MiddleCenter);
            for (int i = 0; i < 6; i++)
            {
                int cell = i;
                var slot = _gear[i] = UiKit.Slot(equipment, 10 + i % 4 * 46, 32 + i / 4 * 48, 41, true, "PetEquip" + i);
                slot.Draggable = false;
                slot.RightClick = _ => { if (Called) Send("off", cell.ToString()); };
                UseDrop(slot);
            }
            _package = ScriptUi.Button(equipment, 103, 87, 84, "Pet bag", () => Popup(_pack), "btnPacket");
            _load = Label(equipment, 10, 126, 181, "", 12, Pale);
            _return = ScriptUi.Button(equipment, 9, 157, 181, "Return whistle", () => Send("take"), "PetToBag", "Recall first, then move this pet back to your backpack.");
            var stats = Box(p, "Attributes", 385, 54, 333, 200);
            Label(stats, 0, 5, 210, "Basic Value", 15, Gold, TextAnchor.MiddleCenter);
            Label(stats, 209, 5, 122, "Additional Value", 14, Gold, TextAnchor.MiddleCenter);
            for (int i = 0; i < 5; i++)
            {
                int y = 30 + i * 33;
                var row = Box(stats, "Stat" + i, 4, y, 325, 31);
                Emblem(row, 3, 2, 358, 72 + 35 * i);
                Emblem(row, 202, 2, 571, 72 + 35 * i);
                Label(row, 32, 5, 48, Basic[i], 11);
                _stats[i] = Label(row, 81, 5, 37, "", 12, Pale);
                _statAt = ((RectTransform)_stats[i].transform).anchoredPosition;
                _fromGear[i] = Label(row, 81, 16, 37, "", 10, ScriptUi.Running);
                Label(row, 121, 5, 42, "Growth", 11);
                _growth[i] = Label(row, 165, 5, 36, "", 12, ScriptUi.Running);
                Label(row, 231, 5, 66, Extra[i], 11);
                _extra[i] = Label(row, 300, 5, 24, "", 12, Pale);
            }
            var care = Box(p, "Condition", 385, 257, 333, 115);
            for (int i = 0; i < 4; i++)
            {
                int x = 10 + i % 2 * 163, y = 2 + i / 2 * 43;
                Emblem(care, x, y + 5, i % 2 == 0 ? 369 : 510, i < 2 ? 255 : 294, 31);
                Label(care, x + 36, y, 113, Care[i]);
                Meter(care, i, x + 36, y + 20, 113);
            }
            _time = Label(care, 7, 90, 319, "", 12, Gold, TextAnchor.MiddleCenter);
            var skills = Box(p, "Skills", 385, 375, 333, 176);
            for (int i = 0; i < 8; i++)
            {
                int x = 16 + i % 4 * 80, y = 9 + i / 4 * 66;
                var slot = _skills[i] = UiKit.Slot(skills, x, y, 46, true, "wndSkill" + i);
                slot.Draggable = false;
                _skillLocks[i] = InventoryPanel.LockedMark((RectTransform)slot.transform, 46);
                UseDrop(slot);
                slot.LeftClick = s => { if (Called && s.HasItem) Send("skill", (string)s.Payload); };
                slot.RightClick = s => { if (Called && s.HasItem) Feeds.Send("csAddAutoSkill " + s.Payload + " " + Ui.Panel<PetBarPanel>().FreeSlot()); };
                _forget[i] = ScriptUi.Button(skills, x + 47, y, 19, "x", () =>
                {
                    string id = _selected, skill = slot.Payload as string;
                    Ui.Panel<MessageBoxPanel>().Ask("Forget this pet skill?", () => Feeds.Send("PetRoster forget " + id + " " + skill));
                }, "btnForgetSkill" + i, "Forget skill", 19);
            }
            for (int i = 0; i < Orders.Length; i++)
            {
                string order = Orders[i];
                _orders[i] = ScriptUi.Button(skills, 7 + i * 64, 143, 62, order, () => Send("order", "Pet_" + order), "Pet_" + order);
            }
            _hint = Label(p, 23, 565, 475, "", 12, Pale);
            _rename = ScriptUi.Button(p, 505, 564, 97, "Change name", () =>
            {
                string id = _selected;
                Ui.Panel<PetNamePanel>().Ask("Please name your pet.", name => Feeds.Send("PetRoster rename " + id + " " + name));
            }, "ChangeName");
            _auto = ScriptUi.Button(p, 608, 564, 108, "Auto recovery", Recover, "AutoRecover");
            ScriptUi.Button(p, 667, 24, 24, "?", () => Popup(_help), "btHelp", "Pet help");
            BuildPopups(p);
            w.Gameobject().AddComponent<FeedTicker>().Panel = this;
            return w;
        }

        void UseDrop(ItemSlot slot)
        {
            slot.Accepts = (_, src) => src.View == ViewId.BagItems;
            slot.Dropped = (_, src) => { if (!Register(src)) Send("use", src.Index.ToString()); };
        }

        void BuildPopups(Transform p)
        {
            _help = ScriptUi.SubSheet(p, "PetHelp", 180, 127, 384, 312, out var helpTitle);
            helpTitle.text = "Caring for pets";
            ScriptUi.Paragraph(_help, 25, 60, 334, 234,
                Core.Loc.Page("Right-click a whistle or drag it to the roster. Call a pet once to reveal its growth. White marks your selection. Gold marks the pet at your side.\n\n" +
                "Drag its portrait to a shortcut to call or recall it. Return a resting pet to your backpack to trade it. Empty its bag before discarding it.\n\n" +
                "Drop food, gear or manuals on the portrait. Click a skill to use it or right-click for the pet bar. Drop a pet bag expansion on a resting pet.\n\n" +
                "Quality shows the species tier. What the gear gives stands in green below the pet's values, which contain it.\n\n" +
                "Pet Merchants sell extra places and sea whistles. Sea pets eat meat or canine food and gain experience while sailing. They cannot fight or wear land gear."), Pale);
            _recover = ScriptUi.SubSheet(p, "dlgPetRecover", 218, 148, 300, 240, out var title);
            title.text = "Auto recovery";
            for (int i = 0; i < 3; i++)
            {
                Label(_recover, 27, 60 + i * 32, 159, Care[i] + " below (%)");
                _threshold[i] = ScriptUi.Input(_recover, 189, 60 + i * 32, 67, "", 3, "recover" + i);
                _threshold[i].contentType = InputField.ContentType.IntegerNumber;
            }
            Label(_recover, 24, 156, 254, "Uses backpack supplies. Enter 0 to disable.", 12, Pale);
            ScriptUi.Button(_recover, 109, 186, 82, "Save", () =>
            {
                int V(int i) => Mathf.Clamp(Value(_threshold[i].text), 0, 100);
                Send("recover", V(1) + " " + V(2) + " " + V(0));
                Popup(null);
            }, "btnRecoverOk");
            _pack = ScriptUi.SubSheet(p, "PetPackage", 204, 100, 330, 370, out var packTitle);
            packTitle.text = "Pet bag";
            for (int i = 0; i < _bag.Length; i++)
            {
                int cell = i + 1;
                var slot = _bag[i] = UiKit.Slot(_pack, 24 + i % 6 * 47, 55 + i / 6 * 47, 42, true, "pbag" + i);
                slot.Draggable = false;
                _bagLocks[i] = InventoryPanel.LockedMark((RectTransform)slot.transform, 42);
                slot.RightClick = _ => { if (Called) Send("get", cell.ToString()); };
                slot.Accepts = (_, src) => Called && cell <= Num(22) && src.View == ViewId.BagItems;
                slot.Dropped = (_, src) => Send("put", src.Index.ToString());
            }
            Label(_pack, 18, 333, 294, "Drop an item here. Right-click to take it back.", 12, Pale);
            Popup(null);
        }

        void Popup(RectTransform panel)
        {
            foreach (var rt in new[] { _help, _recover, _pack }) rt.gameObject.SetActive(rt == panel);
            if (panel != null) panel.SetAsLastSibling();
        }

        void Recover()
        {
            _threshold[0].text = Str(25);
            _threshold[1].text = Str(23);
            _threshold[2].text = Str(24);
            Popup(_recover);
        }

        protected override void OnShow()
        {
            _selected = _active = _infoRaw = _listRaw = "";
            _list = _f = Array.Empty<string>();
            _water = UiData.AtSea;
            Popup(null);
            DrawList();
            DrawDetails();
            _poll = Time.unscaledTime + 3;
            if (!_expectRoster) Feeds.Send("PetRoster list");
        }

        protected override void OnHide()
        {
            if (_doll != null) _doll.Active = false;
        }

        public override void Refresh()
        {
            if (!IsOpen || Time.unscaledTime < _poll) return;
            _poll = Time.unscaledTime + 3;
            Feeds.Send("PetRoster list " + (!string.IsNullOrEmpty(_selected) ? _selected : _water ? "sea" : "land"));
        }

        void Tab(bool water)
        {
            if (water == _water) return;
            _water = water;
            string first = "";
            for (int i = 3; i < _list.Length; i++)
            {
                var fields = _list[i].Split(',');
                if (fields.Length >= 6 && (fields[1] == "1") == water) { first = fields[0]; break; }
            }
            Select(first);
            _scroll.verticalNormalizedPosition = 1;
        }

        void Select(string id)
        {
            _selected = id;
            _listRaw = "";
            _infoRaw = "";
            _f = Array.Empty<string>();
            Popup(null);
            DrawList();
            DrawDetails();
            _poll = 0;
            Refresh();
        }

        public void Apply(ScriptCommand cmd)
        {
            if (!IsOpen) return;
            if (cmd.Verb == "scPetRoster")
            {
                if (cmd.Fields.Length < 3 || _listRaw == cmd.Raw) return;
                _listRaw = cmd.Raw;
                _list = cmd.Fields;
                _active = _list[2];
                if (_selected != _list[1])
                {
                    _selected = _list[1];
                    _infoRaw = "";
                    _f = Array.Empty<string>();
                    Popup(null);
                }
                for (int i = 3; i < _list.Length; i++)
                {
                    var fields = _list[i].Split(',');
                    if (fields.Length >= 6 && fields[0] == _selected) _water = fields[1] == "1";
                }
                DrawList();
                DrawDetails();
                return;
            }
            if (cmd.Fields.Length < 37 || cmd.Fields[32] != _selected || _infoRaw == cmd.Raw) return;
            _infoRaw = cmd.Raw;
            _f = cmd.Fields;
            DrawDetails();
        }

        void DrawList()
        {
            ScriptUi.SelectTab(_land, !_water);
            ScriptUi.SelectTab(_sea, _water);
            UiKit.Clear(_rows);
            int count = 0, capacity = _list.Length > 0 ? Value(_list[0]) : 10;
            int total = Math.Max(0, _list.Length - 3);
            RectTransform Row()
            {
                var rt = UiKit.Node(_rows, "PetRow" + count++, 0, 0, 131, 93);
                rt.gameObject.AddComponent<LayoutElement>().preferredHeight = 93;
                return rt;
            }
            for (int i = 3; i < _list.Length; i++)
            {
                var a = _list[i].Split(new[] { ',' }, 6);
                if (a.Length != 6 || (a[1] == "1") != _water) continue;
                string id = a[0];
                bool selected = id == _selected, called = id == _active;
                var row = Row();
                var bg = ScriptUi.Box(row, selected ? new Color32(27, 37, 55, 255) : ScriptUi.BoxFill, true);
                if (selected) ScriptUi.Rim(row, Color.white);
                var choose = row.gameObject.AddComponent<Button>();
                choose.targetGraphic = bg;
                choose.onClick.AddListener(() => Select(id));
                Label(row, 6, 2, 118, a[5], 13, called ? Gold : Pale, TextAnchor.MiddleCenter);
                var head = UiKit.Slot(row, 7, 23, 40, true, "PetHead" + i);
                head.View = Head;
                head.ClickUses = true;
                SetHead(head, id + ":" + a[2], a[5] + "\nDrag to your shortcuts or backpack.");
                if (called) ScriptUi.Rim((RectTransform)head.transform, Gold);
                head.LeftClick = _ => Select(id);
                head.RightClick = _ => Feeds.Send("PetRoster call " + id);
                head.Accepts = (_, src) => src.View == ViewId.BagItems;
                head.Dropped = (_, src) => { if (!Register(src)) Feeds.Send("PetRoster use " + id + " " + src.Index); };
                Label(row, 52, 22, 75, "Level  " + a[3]);
                Label(row, 52, 42, 75, "Quality  " + (a[4] == "0" ? "?" : a[4]));
                ScriptUi.Button(row, 7, 66, 116, called ? "Recall" : "Call", () => Feeds.Send("PetRoster call " + id),
                    (called ? "btnHide" : "btnCall") + (count - 1));
            }
            for (int i = 0; i < Math.Max(1, capacity - total); i++)
            {
                var row = Row();
                ScriptUi.Box(row);
                var head = UiKit.Slot(row, 7, 24, 40, true, "WhistleDrop" + i);
                head.Accepts = (_, src) => src.View == ViewId.BagItems && src.Payload is IDictionary<string, object> item && Whistle(item);
                head.Dropped = (_, src) => Register(src);
                Label(row, 52, 22, 75, "Level   -", 12, ScriptUi.BoxRim);
                Label(row, 52, 43, 75, "Quality  -", 12, ScriptUi.BoxRim);
                Label(row, 3, 68, 123, total < capacity ? "Add whistle" : "Full", 11, ScriptUi.BoxRim, TextAnchor.MiddleCenter);
            }
            _hint.text = total + " / " + capacity + "    " + (total == 0 ? "Right-click a whistle to add a pet. Open ? for help." :
                _water ? "Sea pets travel with your ship and cannot fight." : "Drag a pet portrait to the shortcut bar or your backpack.");
        }

        /// <summary>What a piece of pet gear does (server property PetGear: cell, pet level, then HP, attack, defence, hit and
        /// dodge, joined by ":"): its cell, its bonus and the pet level it needs, else nothing.</summary>
        public static string GearText(string gear)
        {
            var a = gear.Split(':');
            if (a.Length != 7 || !int.TryParse(a[0], out int cell) || cell < 0 || cell >= Gear.Length) return "";
            string does = "";
            for (int i = 0; i < 5; i++)
                if (Value(a[2 + i]) > 0) does += (does.Length > 0 ? ", " : "") + Core.Loc.Tr(Basic[i]) + " +" + a[2 + i];
            return "<color=#b2ad8a>" + string.Format(Core.Loc.Tr("Pet gear: {0}"), Core.Loc.Tr(Gear[cell])) + "</color>"
                + (does.Length > 0 ? "\n<color=#8fe07a>" + does + "</color>" : "")
                + (Value(a[1]) > 1 ? "\n" + string.Format(Core.Loc.Tr("For pets from level {0}"), Value(a[1])) : "");
        }

        void DrawDetails()
        {
            bool has = _f.Length >= 37, known = Num(36) == 1, outNow = Called;
            bool trained = outNow && !_water;
            _name.text = has ? Str(0) : (_water ? "Sea pet" : "Land pet");
            _state.text = !has ? "No pet selected" : !known ? "Call once to reveal attributes" :
                Str(21).StartsWith("dead") ? "Recovering  " + Str(21).Substring(5) + " min" : Str(1) + (outNow ? "  •  Active" : "  •  Resting");
            _portrait.enabled = has;
            if (has && _water && !Str(21).StartsWith("dead"))
                _state.text = known ? (outNow ? "Following your ship" : "Resting") : "Call at sea to reveal attributes";
            if (has)
            {
                if (_doll == null) _doll = PaperDoll.Create(386, 450, true);
                _doll.PetModel = Num(33);
                _portrait.texture = _doll.Texture;
            }
            if (_doll != null) _doll.Active = has;
            _time.text = "Survival time   " + Num(11) / 60 + " h  " + Num(11) % 60 + " min";
            _load.text = "Weight  " + Num(10) + "      Bag slots  " + Num(22);
            _rename.interactable = _auto.interactable = has;
            _package.interactable = outNow;
            _return.interactable = has && !outNow;
            if (!outNow) _pack.gameObject.SetActive(false);
            for (int i = 0; i < 5; i++)
            {
                bool applies = known && (i == 0 || !_water);
                _stats[i].text = applies ? Str(i == 0 ? 6 : 11 + i) : "-";
                // the total holds what the gear gives: its part stands below in green (server fields 37 to 41)
                int gear = applies && _f.Length >= 43 ? Num(37 + i) : 0;
                _fromGear[i].text = gear > 0 ? "(+" + gear + ")" : "";
                ((RectTransform)_stats[i].transform).anchoredPosition = new Vector2(_statAt.x, _statAt.y + (gear > 0 ? 4 : 0));
                _growth[i].text = applies ? "+" + (i == 0 ? Str(16) : (Num(16 + i) / 10f).ToString("0.0", CultureInfo.InvariantCulture)) : "-";
                // These five modifiers have no source in the 0.70 rules.
                _extra[i].text = known && !_water ? "0" : "-";
                int value = Num(i == 4 ? 3 : i == 0 ? 5 : 6 + i), max = has ? (i == 4 ? Num(4) : i == 0 ? Num(6) : 100) : 0;
                _meters[i].fillAmount = max <= 0 ? 0 : Mathf.Clamp01(value / (float)max);
                _meterText[i].text = (i == 4 ? "EXP  " : "") + value + " / " + max;
                _orders[i].interactable = outNow && (!_water || i == 4);
            }
            for (int i = 0; i < _gear.Length; i++)
            {
                var art = Symbol(GearX[i], i < 4 ? 389 : 440, 35);
                _gear[i].Set(art, 0, null, Gear[i]);
                _gear[i].Key.text = art != null ? "" : i == 5 || _water ? "x" : (i + 1).ToString();
            }
            foreach (var s in Str(27).Split('|'))
            {
                var a = s.Split(':');
                if (a.Length != 3 || !int.TryParse(a[0], out int i) || i < 0 || i >= 6) continue;
                _gear[i].Key.text = "";
                string does = "";
                foreach (var g in Str(42).Split('|')) if (g.StartsWith(i + "=", StringComparison.Ordinal)) does = GearText(g.Substring(2));
                _gear[i].Set(VcoUi.Sprites.Icon(Value(a[2])), 0, a[1], UiText.Get(a[1]) + (does.Length > 0 ? "\n" + does : "") + Core.Loc.Tr("\nRight-click to take off."));
            }
            var skills = Str(26).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < 8; i++)
            {
                var slot = _skills[i];
                var parts = i < skills.Length ? skills[i].Split(':') : Array.Empty<string>();
                bool learned = parts.Length >= 2;
                _forget[i].gameObject.SetActive(learned && trained);
                if (learned) slot.Set(SkillArt(parts[0]), 0, parts[0], parts[1] + "\nClick to use or right-click for the pet bar.");
                else slot.Set(null, 0, null, _water ? "Land skills only" : "Teach your pet with a skill manual.");
                _skillLocks[i].SetActive(!learned && (_water || !has));
                slot.Key.text = learned || _water || !has ? "" : (i + 1).ToString();
            }
            for (int i = 0; i < 36; i++)
            {
                _bag[i].Clear();
                _bagLocks[i].SetActive(i >= Num(22));
            }
            foreach (var s in Str(28).Split('|'))
            {
                var a = s.Split(':');
                if (a.Length != 4 || !int.TryParse(a[0], out int i) || i < 1 || i > 36) continue;
                _bag[i - 1].Set(VcoUi.Sprites.Icon(Value(a[2])), Value(a[3]), a[1], UiText.Get(a[1]) + "\nRight-click to take out.");
            }
        }
    }

    /// <summary>A one-line name box: the pet's new name (ChangeName) and Sense's player name (scPetSense).</summary>
    public sealed class PetNamePanel : UiPanel
    {
        InputField _input;
        Text _prompt;
        Action<string> _ok;

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("dlgPetName", "", 260, 110);
            Feeds.Centre(w);
            _prompt = UiKit.Label(w.transform, 12, 26, 236, 18, "", 12);
            _input = UiKit.Input(w.transform, 12, 48, 236, 20, "", false, 16, "petName");
            UiKit.Button(w.transform, 98, 78, 64, 20, "OK", () =>
            {
                string text = (_input.text ?? "").Trim().Replace(' ', '\u0003');
                Hide();
                _ok?.Invoke(text);
            }, "btnOk");
            return w;
        }

        public void Ask(string prompt, Action<string> ok)
        {
            _ok = ok;
            Show();
            if (Window == null) return;
            _prompt.text = prompt;
            _input.text = "";
            _input.ActivateInputField();
        }
    }

    /// <summary>
    /// The capture bar of taming (scPetCatch seconds name / scPetCatchEnd): a bar that fills over the capture time while the
    /// player stands still. 0.70 has no dialog of its own for it (the original drew the cast bar of its action 315), so the
    /// bar is drawn in code under the screen centre.
    /// </summary>
    public sealed class PetCatchPanel : UiPanel
    {
        Image _fill;
        Text _label;
        float _start, _length;

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("dlgPetCatch", "", 260, 44, closable: false);
            var rt = (RectTransform)w.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.3f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            _fill = UiKit.Bar(w.transform, 10, 16, 240, 16, new Color(0.85f, 0.7f, 0.15f, 0.95f), out _label, "catch");
            w.Gameobject().AddComponent<FeedTicker>().Panel = this;
            return w;
        }

        public void Begin(int seconds, string name)
        {
            _start = Time.unscaledTime;
            _length = Mathf.Max(1, seconds);
            Show();
            if (_label != null) _label.text = "Taming " + name + " - don't move";
        }

        public override void Refresh()
        {
            if (_fill == null) return;
            float p = Mathf.Clamp01((Time.unscaledTime - _start) / _length);
            _fill.fillAmount = p;
            if (p >= 1f) Hide();
        }
    }

    /// <summary>
    /// The pet verbs of the hub: OpenPetWnd / scPetInfo (dlgPet), scUseTarget view index photo (the item's icon becomes the
    /// cursor and the next click on a creature sends "UseTo view index" with it as the 0x10 target - capture food on a
    /// tamable animal, food or medicine on the pet), scPetCatch / scPetCatchEnd and scPetSense.
    /// </summary>
    public static class PetFeeds
    {
        public static bool Route(GameUi ui, ScriptCommand cmd, ScriptMessage m)
        {
            switch (cmd.Verb)
            {
                case "OpenPetWnd": ui.Panel<PetPanel>().OpenFromServer(); return true;
                case "scPetRoster":
                case "scPetInfo": ui.Panel<PetPanel>().Apply(cmd); return true;
                case "scPetCatch": ui.Panel<PetCatchPanel>().Begin(cmd.Int(0, 60), cmd.Word(1)); return true;
                case "scPetCatchEnd": ui.Panel<PetCatchPanel>().Hide(); return true;
                case "scPetSense":
                    ui.Panel<PetNamePanel>().Ask("Sense: the name of the player to go to", name => { if (name.Length > 0) Feeds.Send("PetSkill 4*ganying " + name); });
                    return true;
                case "scUseTarget":
                {
                    int view = cmd.Int(0), index = cmd.Int(1), photo = cmd.Int(2);
                    Game.WorldController.BeginClickSwitch(VcoUi.Sprites.Icon(photo), e =>
                    {
                        if (e == null) return false;
                        UiData.Client?.Command("UseTo " + view + " " + index, e.Id);
                        return true;
                    });
                    return true;
                }
            }
            return false;
        }
    }
}

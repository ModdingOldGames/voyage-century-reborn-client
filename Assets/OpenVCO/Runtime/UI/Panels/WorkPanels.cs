using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Compose window (dlgCompose.xml, left column 2..345 x 185..605 as the second audit saw it): product icon and name,
    /// the product's details (left box) and the skill it needs (right box), the skill and article pickers, the material
    /// requirements ("Need n X (lack n)") from the server's MIRes answer to QMI, and "compound" (MakingItem). Opened from the
    /// Command Window's On Land compose icons, one per learned production skill.
    /// </summary>
    public sealed class ComposePanel : UiPanel, IUiInit
    {
        public const int RecipeView = 27;
        string _skill, _recipe;
        Text _skillCaption, _articleCaption, _craftTitle;
        // dlgCompose cbxAuto (UITEXT208 "Compound Automatically") and cbxRecover (UITEXT2081 "replace with high level materials"):
        // UILogic_Main sends "MakingItem %s 1" with the second ticked [RE]; the first composes again while the materials last.
        bool _auto, _recover, _autoNext;
        GameObject _autoMark, _recoverMark;
        RectTransform _popup;
        ItemSlot _icon;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (!IsOpen || Window == null) return;
                switch (cmd.Verb)
                {
                    case "MIRes":
                    {
                        var sb = new System.Text.StringBuilder();
                        for (int i = 0; i + 3 < cmd.Words.Length; i += 4)
                        {
                            string lack = cmd.Words[i + 3];
                            // formatstring.ini compose_condition1 "Need${2}Level${0}${1}(lack${3})": the level tells the
                            // family's rung apart (Timber, Cloth, metal)
                            string level = cmd.Words[i];
                            string material = Core.Loc.Tr(UiText.Material(cmd.Words[i + 2]));
                            sb.Append(level != "0" ? string.Format(Core.Loc.Tr("Need {0} Level {1} {2}"), cmd.Words[i + 1], level, material)
                                : string.Format(Core.Loc.Tr("Need {0} {1}"), cmd.Words[i + 1], material));
                            if (lack != "0") sb.Append(" <color=#ff8060>(").Append(string.Format(Core.Loc.Tr("{0} missing"), lack)).Append(")</color>");
                            sb.Append('\n');
                            string note = UiText.MaterialNote(cmd.Words[i + 2]);
                            if (note != "") sb.Append(note).Append('\n');
                        }
                        Window.SetText("mlboxMakeIntro", sb.ToString());
                        // Compound Automatically: the next one when nothing is lacking (and stop when something is)
                        if (_autoNext)
                        {
                            _autoNext = false;
                            bool lacking = false;
                            for (int i = 0; i + 3 < cmd.Words.Length; i += 4) lacking |= cmd.Words[i + 3] != "0";
                            if (_auto && !lacking && _recipe != null) Compose();
                        }
                        break;
                    }
                    case "MakingItemTimer":
                        if (cmd.Int(0) > 0) Window.SetText("mlboxMakeIntro", string.Format(Core.Loc.Tr("Composing {0}... {1} s"), UiText.Get(_recipe), (cmd.Int(0) / 1000f).ToString("0.0")));
                        // the skill's work sound while the timer runs (VcoAudio.CraftSoundOf)
                        if (cmd.Int(0) > 0) Audio.VcoAudio.Ensure().BeginCraft(_skill, cmd.Int(0));
                        else Audio.VcoAudio.Ensure().EndCraft();
                        break;
                    case "SlotUnlocks":
                        if (IsOpen) ShowProduct();
                        break;
                    case "MakingItemOK":
                    case "MakingItemFailed":
                        Audio.VcoAudio.Ensure().EndCraft();
                        _autoNext = _auto;
                        if (_recipe != null) Client?.Command("QMI " + _recipe);
                        break;
                }
            };
            Ui.Items += v => { if (IsOpen && v.Id == RecipeView) ShowProduct(); };
            // learning a production skill re-announces the MakingItem table (clear + create + rows): refresh the pickers
            Ui.Table += t => { if (IsOpen && (t.Name == "MakingItem" || t.Name == "Skill")) Refresh(); };
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgCompose", 2, 185);
            if (w == null) w = UiKit.Panel("dlgCompose", "", 346, 421, 2, 185);
            // the XML combo boxes are replaced by two simple pickers at the same places
            var skillBox = w.Find("cboxGoodsType");
            var goodsBox = w.Find("MakeGoods");
            Rect R(RectTransform rt, Rect fallback)
            {
                if (rt == null || rt.parent != w.transform) return fallback;
                return new Rect(rt.anchoredPosition.x, -rt.anchoredPosition.y, rt.rect.width, 20); // the combo's rect includes its drop list
            }
            // MakeGoods is the skill combo (left), cboxGoodsType the article combo (right)
            var rs = R(goodsBox, new Rect(30, 238, 84, 20));
            var rg = R(skillBox, new Rect(123, 238, 123, 20));
            if (skillBox != null) skillBox.gameObject.SetActive(false);
            if (goodsBox != null) goodsBox.gameObject.SetActive(false);
            _skillCaption = Picker(w, "pickSkill", rs, () => OpenPopup(w, rs, Skills(), k => { _skill = k; _recipe = null; Refresh(); }));
            _articleCaption = Picker(w, "pickArticle", rg, () => OpenPopup(w, rg, Recipes(_skill), k => Pick(k)));
            var icon = w.Find("GoodsIcon");
            _icon = UiKit.Slot(icon != null ? icon : (RectTransform)w.transform, 1, 1, SlotFit.Rim, false, "productIcon");
            _icon.Draggable = false;
            // 0.70 leaves the head empty until an article is chosen: the craft's name tells the six windows apart (UI-08)
            _craftTitle = UiKit.Label(w.transform, 0, 5, 346, 18, "", 14, CharacterPanel.TitleColor, TextAnchor.MiddleCenter, "craftTitle");
            w.On("btnOK", Compose);
            _autoMark = Tick(w, "cbxAuto", () => { _auto = !_auto; _autoMark.SetActive(_auto); });
            _recoverMark = Tick(w, "cbxRecover", () => { _recover = !_recover; _recoverMark.SetActive(_recover); });
            w.On("btnClose", Hide);
            w.On("btnQuit", Hide);
            TidyTextBoxes(w);
            return w;
        }

        /// <summary>
        /// The three text boxes (mlboxIntroL / R, mlboxMakeIntro) are lists that scroll, in place of the XML scroll bars, on a
        /// darker ground so the scenery does not run through the words. The two check box captions are cut to "Compou.."
        /// and "Do you want to replace.." at the original widths (50 / 120): short English captions, placed left of their
        /// boxes.
        /// </summary>
        static void TidyTextBoxes(VcoWindow w)
        {
            foreach (var (name, view) in new[] { ("mlboxIntroL", new Rect(4, 4, 142, 124)), ("mlboxIntroR", new Rect(4, 4, 142, 124)), ("mlboxMakeIntro", new Rect(4, 4, 300, 80)) })
            {
                var box = w.Find(name);
                if (box == null) continue;
                // the generic builder draws the XML scroll bar but nothing moves with it: the text past the tenth line was
                // lost. A list with the wheel and its own bar takes its place (UI-08).
                foreach (Transform child in box)
                    if (child.name == "scrollbar") child.gameObject.SetActive(false);
                if (box.GetComponentInChildren<Text>(true) != null) continue;
                var content = UiKit.ScrollList(box, view.x, view.y, view.width, view.height, out _, "scroll");
                if (content.parent.parent.GetComponent<Image>() is Image shade) shade.color = new Color(0.02f, 0.02f, 0.06f, 0.55f);
                var label = UiKit.Row(content, "", null, UiStyle.Text, 12);
                label.alignment = TextAnchor.UpperLeft;
                label.lineSpacing = 1.15f;
            }
            foreach (var t in w.GetComponentsInChildren<Text>(true))
            {
                if (t.transform.parent == null || t.transform.parent.parent != w.transform) continue;
                var fit = t.GetComponent<FitText>();
                string full = fit != null ? fit.Full : t.text;
                if (string.IsNullOrEmpty(full)) continue;
                var rt = (RectTransform)t.transform.parent;
                if (rt.GetComponent<Button>() != null || rt.GetComponent<InputField>() != null) continue;
                // found by their place beside the boxes: their words are already in the player's language here
                bool auto = Beside(w, "cbxAuto", rt), recover = !auto && Beside(w, "cbxRecover", rt);
                if (!auto && !recover) continue;
                if (fit != null) Object.Destroy(fit);
                t.text = Core.Loc.Tr(auto ? "Auto-compound" : "Use better materials");
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.alignment = TextAnchor.UpperRight;
                rt.anchoredPosition = new Vector2(auto ? 14 : 140, rt.anchoredPosition.y);
                rt.sizeDelta = new Vector2(auto ? 94 : 145, rt.sizeDelta.y);
                FitText.Apply(t, auto ? 100 : 150);
            }
            // "Zusammensetzen" and the like did not fit the 65 pixels
            foreach (var (name, x) in new[] { ("btnOK", 40f), ("btnClose", 206f) })
            {
                var rt = w.Find(name);
                if (rt == null) continue;
                rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
                rt.sizeDelta = new Vector2(112, rt.sizeDelta.y);
                var caption = rt.GetComponentInChildren<Text>(true);
                if (caption == null) continue;
                var cut = caption.GetComponent<FitText>();
                if (cut != null && !string.IsNullOrEmpty(cut.Full)) caption.text = cut.Full; // whole again before the wider fit
                FitText.Apply(caption, 104);
            }
        }

        /// <summary>The label just left of a check box, on its line.</summary>
        static bool Beside(VcoWindow w, string box, RectTransform label)
        {
            var b = w.Find(box);
            if (b == null) return false;
            float dx = b.anchoredPosition.x - label.anchoredPosition.x, dy = b.anchoredPosition.y - label.anchoredPosition.y;
            return dx > 0 && dx < 150 && Mathf.Abs(dy) < 10;
        }

        void Compose()
        {
            if (_recipe != null) Client?.Command("MakingItem " + _recipe + (_recover ? " 1" : ""));
        }

        /// <summary>The XML check button is built as a plain button: a mark inside it shows the state.</summary>
        static GameObject Tick(VcoWindow w, string name, System.Action click)
        {
            var box = w.Find(name);
            var mark = UiKit.Image(box != null ? box : (RectTransform)w.transform, name + "Mark", 3, 3, 8, 8, UiStyle.White, new Color(1f, 0.85f, 0.3f));
            mark.raycastTarget = false;
            mark.gameObject.SetActive(false);
            w.On(name, click);
            return mark.gameObject;
        }

        static Text Picker(VcoWindow w, string name, Rect r, System.Action click)
        {
            var b = UiKit.Button(w.transform, r.x, r.y, r.width, r.height, "", click, name);
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleLeft;
            t.fontSize = 11;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            FitText.Apply(t, r.width - 8); // "Select the article to be produced" ran past the picker
            return t;
        }

        void OpenPopup(VcoWindow w, Rect r, List<(string Key, string Label)> items, System.Action<string> pick)
        {
            if (_popup != null) { Object.Destroy(_popup.gameObject); _popup = null; return; }
            float h = Mathf.Min(160f, 4 + items.Count * 18f), width = r.width > 100 ? 250 : 150; // the article names on one line
            _popup = UiKit.Node(w.transform, "popup", Mathf.Min(r.x, 340 - width), r.y + r.height, width, h);
            UiKit.Paint(_popup.gameObject, UiStyle.White, new Color(0.05f, 0.05f, 0.1f, 1f), true);
            var list = UiKit.ScrollList(_popup, 2, 2, width - 4, h - 4, out _, "items");
            foreach (var (key, label) in items)
            {
                string k = key;
                UiKit.Row(list, label, () => { Object.Destroy(_popup.gameObject); _popup = null; pick(k); }, UiStyle.Text, 11, 16);
            }
        }

        public void Open(string skill)
        {
            _skill = skill;
            _recipe = null;
            Show();
        }

        static List<(string, string)> Skills()
        {
            var list = new List<(string, string)>();
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                {
                    string k = UiData.Cell(row, t, "Name");
                    // the six compose icons of fun.ini (commandtype 1): fun6-9 the four crafts, fun10 SKILL_MINING (smelting),
                    // fun11 SKILL_LUMBER (timber); a craft without a level has no icon and no place here either
                    if (UiData.CellInt(row, t, "Level") <= 0) continue;
                    if (k == "SKILL_SEWING" || k == "SKILL_FOUNDRY" || k == "SKILL_ALCHEMY" || k == "SKILL_SHIPBUILDING" || k == "SKILL_MINING" || k == "SKILL_LUMBER")
                        list.Add((k, UiText.Skill(k)));
                }
            return list;
        }

        static int SkillLevel(string skill)
        {
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                    if (UiData.Cell(row, t, "Name") == skill) return UiData.CellInt(row, t, "Level");
            return 0;
        }

        /// <summary>The skill level the article needs (MakingItem table, column Level); 0 = not told.</summary>
        static int NeededLevel(string recipe)
        {
            var t = UiData.Table("MakingItem");
            if (t != null)
                foreach (var row in t.Rows)
                    if (UiData.Cell(row, t, "Name") == recipe) return UiData.CellInt(row, t, "Level");
            return 0;
        }

        /// <summary>The right box: the skill and, as the 0.70 window ("Composition requires Sewing Skills Level 1"), its level.</summary>
        string Requirement()
        {
            if (_skill == null) return "";
            string text = Core.Loc.Tr("Composition requires " + UiText.Skill(_skill) + " skill");
            int need = _recipe != null ? NeededLevel(_recipe) : 0, have = SkillLevel(_skill);
            return need <= 0 ? text : text + "\n<color=" + (have < need ? "#ff8060" : "#8fe08f") + ">" + string.Format(Core.Loc.Tr("Skill level {0}, yours: {1}"), need, have) + "</color>";
        }

        static List<(string, string)> Recipes(string skill)
        {
            var list = new List<(string, string)>();
            var t = UiData.Table("MakingItem");
            if (t == null) return list;
            foreach (var row in t.Rows)
            {
                string kind = UiData.Cell(row, t, "Kind");
                if (skill != null && kind != skill) continue;
                string name = UiData.Cell(row, t, "Name");
                int level = UiData.CellInt(row, t, "Level"); // 0 = a server that does not say it
                string need = level <= 0 ? "" : "  <color=" + (level > SkillLevel(kind) ? "#ff8060" : "#a0a0a0") + ">" + Core.Loc.Tr("Lv") + " " + level + "</color>";
                list.Add((name, Core.Loc.Tr(UiText.Get(name)) + need));
            }
            return list;
        }

        void Pick(string recipe)
        {
            _recipe = recipe;
            // the skill shown follows the article (its MakingItem row's Kind)
            var t = UiData.Table("MakingItem");
            if (t != null)
                foreach (var row in t.Rows)
                    if (UiData.Cell(row, t, "Name") == recipe) { _skill = UiData.Cell(row, t, "Kind"); break; }
            Client?.Command("QMI " + recipe);
            Refresh();
        }

        Image _state;

        /// <summary>The check mark on the product's picture while this character can use the bag or chest (the cell itself draws the
        /// cross when not).</summary>
        void ShowState(IDictionary<string, object> item)
        {
            var unlock = SlotUnlocks.Of(item);
            if (_state == null)
            {
                if (unlock == null) return;
                _state = UiKit.Image(_icon.transform, "state", 18, 18, 14, 14, null, Color.white);
                _state.raycastTarget = false;
            }
            _state.enabled = unlock != null && unlock.State == "ok";
            _state.sprite = SlotUnlocks.Symbol(true);
        }

        void ShowProduct()
        {
            if (Window == null) return;
            var items = UiData.Items(RecipeView);
            if (items.Count == 0 || _recipe == null) { _icon.Clear(); ShowState(null); Window.SetText("mlboxIntroL", ""); Window.SetText("mlboxGoodsIntro", ""); return; }
            var item = items[0].Value;
            _icon.Set(UiData.ItemIcon(item), 0, item, UiText.ItemTooltip(item));
            string about = TipText.Localize(SlotUnlocks.Expand(UiText.ItemTooltip(item), icons: false));
            int first = about.IndexOf('\n'); // its first line is the name, which stands above the box already
            Window.SetText("mlboxIntroL", first > 0 ? about.Substring(first + 1) : about);
            ShowState(item);
            Window.SetText("mlboxGoodsIntro", UiText.ItemName(item));
        }

        protected override void OnHide()
        {
            if (_popup != null) { Object.Destroy(_popup.gameObject); _popup = null; }
        }

        public override void Refresh()
        {
            if (Window == null) return;
            _craftTitle.text = _skill != null ? Core.Loc.Tr(UiText.Skill(_skill)) : "";
            _skillCaption.text = " " + (_skill != null ? UiText.Skill(_skill) : Core.Loc.IsEnglish ? "skill" : Core.Loc.Tr("Skill"));
            _articleCaption.text = " " + (_recipe != null ? UiText.Get(_recipe) : "Select the article to be produced");
            Window.SetText("mlboxIntroR", Requirement());
            if (_recipe == null) { Window.SetText("mlboxMakeIntro", ""); Window.SetText("mlboxIntroL", ""); _icon.Clear(); }
            else ShowProduct();
        }
    }

    /// <summary>
    /// Another player's stall (DlgBoothOther.xml "Stall", the left column at 0,185): the server's booth view 16 opens it when
    /// a stall owner is clicked (ClientSession.OpenBooth) and closes it when the view goes. 6 x 3 articles with "n sold" over
    /// each (AmountStall; a red "Sold" when none is left, as the 0.70 client), the amount and the article tooltip with the
    /// unit price; Buy (default) / Sell / Repair modes as its radio buttons. Buy: a click on an article buys one (Select 16 0
    /// slot, as the original sends: live 0.70 check, AUDIT 104). Sell: a click on a bag article sells one to the stall's
    /// purchase list (Sell 16 view index 1). The repair label shows the owner's repair fee or "No repair function available".
    /// </summary>
    public sealed class BoothOtherPanel : UiPanel, IUiInit
    {
        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        readonly List<Text> _sold = new List<Text>();
        int _mode;

        /// <summary>Sell mode: a bag click sells to this stall (InventoryPanel).</summary>
        public bool SellMode => IsOpen && _mode == 1;

        /// <summary>Repair mode: a click on an own article asks this stall's owner for the repair (ShopPanel.RepairClick).</summary>
        public bool RepairMode => IsOpen && _mode == 2;

        /// <summary>The player walked away from this stall: its view is still there until the server's walk-away check
        /// deletes it (once a second), and an update meanwhile must not bring the window back.</summary>
        bool _walkedAway;

        public void Init() => Ui.Items += v =>
        {
            if (v.Id != OpenVCO.Protocol.ViewId.Booth) return;
            var c = Client;
            if (c == null || !c.World.Views.ContainsKey(OpenVCO.Protocol.ViewId.Booth)) { _walkedAway = false; TiedTo = 0; if (IsOpen) Hide(); return; }
            // the stall owner (the server's OwnerId; else the player just clicked): the window closes when the player walks
            // away from the stall, like an NPC's shop (Soldier96 rc6 UI-03: GretaOrtiz's stall stayed open across Athens)
            int owner = UiText.Int(UiData.View(OpenVCO.Protocol.ViewId.Booth)?.Properties, "OwnerId");
            if (_walkedAway) return;
            if (!IsOpen) { _mode = 0; TiedTo = owner != 0 ? owner : Ui.TargetId; Show(); }
            else { if (owner != 0) TiedTo = owner; Refresh(); }
        };

        protected override void OnWalkedAway() => _walkedAway = true;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgBoothOther", 0, 185);
            if (w == null) w = UiKit.Panel("dlgBoothOther", "Stall", 347, 269, 0, 185);
            var grid = w.Find("gridItems");
            var bar = grid != null ? grid.Find("scrollbar") : null;
            if (bar != null) bar.gameObject.SetActive(false);
            Transform parent = grid != null ? (Transform)grid : w.transform;
            // the grid stands at 35,40; its wells are painted into the window's picture
            float x0 = grid != null ? 0 : 35, y0 = grid != null ? 0 : 40;
            for (int i = 0; i < 18; i++)
            {
                var cell = UiKit.Slot(parent, x0 + GridPager.ItemsX(i % 6), y0 + GridPager.ItemsY(i / 6), 36, false, "stall" + i);
                cell.Index = i + 1;
                cell.View = OpenVCO.Protocol.ViewId.Booth;
                cell.Draggable = false;
                cell.LeftClick = Click;
                var sold = UiKit.Label(cell.transform, 1, -1, 40, 12, "", 10, new Color(0.45f, 0.95f, 0.45f), TextAnchor.UpperLeft, "sold");
                _cells.Add(cell);
                _sold.Add(sold);
            }
            w.On("btn0", () => SetMode(0));
            w.On("btn1", () => { SetMode(1); GameUi.ShowCharacter(Ui); });
            w.On("btn2", () => { SetMode(2); ShopPanel.RepairBegins(Ui); });
            return w;
        }

        void SetMode(int mode)
        {
            _mode = mode;
            Refresh();
        }

        void Click(ItemSlot cell)
        {
            if (!cell.HasItem || _mode != 0) return;
            // the article by name: the owner may have put another one there meanwhile, and there is no question before the purchase
            Client?.Command(ShopQuestion.Named(OpenVCO.Protocol.TextCommands.Buy(OpenVCO.Protocol.ViewId.Booth, cell.Index, 1), UiText.Str(cell.Payload as IDictionary<string, object>, "Name")));
        }

        /// <summary>Sell mode: one of the clicked bag article to the stall (its purchase list decides; the server answers).</summary>
        public void SellFrom(ItemSlot cell)
        {
            if (!cell.HasItem) return;
            Client?.Command(ShopQuestion.Named("Sell " + OpenVCO.Protocol.ViewId.Booth + " " + cell.View + " " + cell.Index + " 1", UiText.Str(cell.Payload as IDictionary<string, object>, "Name")));
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var view = UiData.View(OpenVCO.Protocol.ViewId.Booth);
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                if (view != null && view.Items.TryGetValue(cell.Index, out var item))
                {
                    int amount = UiText.Int(item, "Amount", 1), sold = UiText.Int(item, "AmountStall", 0);
                    cell.Set(UiData.ItemIcon(item), amount, item, UiText.ItemTooltip(item, true));
                    bool wanted = BoothPanel.Wanted(item);
                    _sold[i].text = wanted ? sold >= amount ? "Bought" : "Buying" : sold >= amount ? "Sold" : Core.Loc.Tr($"{sold} sold");
                    // a translated caption can be wider than its cell: it shrinks instead of running into the next one
                    _sold[i].rectTransform.localScale = Vector3.one * Mathf.Min(1f, _sold[i].rectTransform.rect.width / Mathf.Max(1f, _sold[i].preferredWidth));
                    _sold[i].color = sold >= amount ? new Color(0.95f, 0.25f, 0.2f) : wanted ? new Color(0.5f, 0.8f, 1f) : new Color(0.45f, 0.95f, 0.45f);
                }
                else
                {
                    cell.Clear();
                    _sold[i].text = "";
                }
            }
            int fee = 0;
            if (view != null && view.Properties.TryGetValue("RepairPrice", out object p)) int.TryParse(System.Convert.ToString(p, System.Globalization.CultureInfo.InvariantCulture), out fee);
            Window.SetText("lblRepairCost", fee > 0 ? "Repair fee: " + fee + " per article" : "No repair function available");
            for (int b = 0; b < 3; b++)
            {
                var toggle = Window.Get<Toggle>("btn" + b);
                if (toggle != null) toggle.SetIsOnWithoutNotify(b == _mode);
            }
        }
    }

    /// <summary>
    /// "Set up the Booth" (dlgBooth.xml in the right-hand column, the bag docked below it): Sell/Buy List of 2 x 6 slots
    /// (the server's stall view 14), store message, repair fee, Start / End a Booth. Left-click a bag item to put it on sale
    /// (amount and price asked), right-click a listed slot to take it off (CancelStallItem).
    /// </summary>
    public sealed class BoothPanel : UiPanel, IUiInit
    {
        public const int StallView = 14;
        readonly List<ItemSlot> _cells = new List<ItemSlot>();
        readonly List<Text> _marks = new List<Text>();
        GridPager _bar;
        int _row;
        RectTransform _takings;

        /// <summary>Places of a booth in all, for selling and buying together (the grid of 0.70: 6 x 3, two rows in sight).</summary>
        public const int Places = 18;

        internal static bool Wanted(IDictionary<string, object> item) => UiText.Int(item, "SelectState") == 255;

        public override bool RightSlot => true;
        protected override bool SharesSlotWith(UiPanel other) => other is InventoryPanel;

        public void Init()
        {
            Ui.Items += v => { if (IsOpen && v.Id == StallView) Refresh(); };
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb != "BoothPrice" || cmd.Int(0) != _askedView || cmd.Int(1) != _askedIndex) return;
                _most = Mathf.Max(0, cmd.Int(2));
                AskPrice();
            };
            // the booth stays behind in the place left (the window had stayed open over the next town)
            Ui.SceneEntered += _ => { _price = null; Hide(); };
        }

        // the highest price townspeople pay for the article asked about (-1: the server has not answered yet), and the price
        // box waiting for it: a moment at most, then it opens without the line
        int _askedView, _askedIndex, _most = -1;
        System.Action _price;
        float _priceBy;

        void AskPrice()
        {
            var open = _price;
            _price = null;
            open?.Invoke();
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgBooth");
            if (w == null) w = UiKit.Panel("dlgBooth", "Set up the Booth", 349, 511, 675, 115);
            w.SetVisible("wnd_BoothInfo", false);
            var grid = w.Find("grid_Booth");
            Transform parent = grid != null ? (Transform)grid : w.transform;
            float x0 = grid != null ? 3 : 42, y0 = grid != null ? 3 : 52;
            _row = 0;
            var bar = grid != null ? grid.Find("scrollbar") : null;
            if (bar != null)
            {
                // clear of the sixth column, whose amounts it covered
                ((RectTransform)bar).anchoredPosition += new Vector2(6, 0);
                _bar = GridPager.Hook(w, bar, row => { _row = row; Refresh(); });
            }
            for (int i = 0; i < 12; i++)
            {
                var cell = UiKit.Slot(parent, x0 + (i % 6) * 45, y0 + (i / 6) * 42, 36, false, "booth" + i);
                cell.Index = i + 1;
                cell.View = StallView;
                cell.Draggable = false;
                cell.RightClick = s => { if (s.HasItem) Client?.Command("CancelStallItem " + s.Index); };
                cell.LeftClick = Buy;
                // a picked-up (or dragged) bag article clicked onto the booth goes on sale, as the bag click does
                cell.Accepts = (target, source) => source.HasItem && source.View >= OpenVCO.Protocol.ViewId.BagEquip && source.View <= OpenVCO.Protocol.ViewId.BagItems;
                cell.Dropped = (target, source) => { if (target.Accepts(target, source)) Offer(source); };
                _cells.Add(cell);
                _marks.Add(UiKit.Label(cell.transform, 1, -1, 40, 12, "", 10, new Color(0.5f, 0.8f, 1f), TextAnchor.UpperLeft, "mark"));
            }
            if (w.Find("wnd_BoothInfo") is RectTransform running) _takings = UiKit.ScrollList(running, 48, 32, 264, 82, out _, "takings");
            // 0.70 cuts three painted captions off ("Item Directo"): the texture holds the whole words
            Whole(w, "imgBuyAndSell", 20, 257, 17, 340, 35);
            Whole(w, "imgCryInfo", 38, 257, 38, 360, 52);
            Whole(w, "imgSellInfo", 99, 257, 98, 358, 114);
            // and gives the three lines above the shout 130 px from x 80 ("Goods to be sold earn at le.."): the room left of them is free
            if (w.Find("wnd_SetBooth") is RectTransform setup)
                foreach (Transform child in setup)
                {
                    var line = (RectTransform)child;
                    if (Mathf.Abs(line.anchoredPosition.x - 80f) > 0.5f || !(line.GetComponentInChildren<Text>(true) is Text words)) continue;
                    line.anchoredPosition = new Vector2(20f, line.anchoredPosition.y);
                    line.sizeDelta = new Vector2(190f, line.sizeDelta.y);
                    FitText.Widen(words, 188f);
                }
            foreach (string side in new[] { "lblSellType", "lblBuyType" })
                if (w.Find(side) is RectTransform head) UiTooltip.Attach(head, () => Core.Loc.Tr("The booth has 18 places in all, for selling and buying together."));
            w.On("btnStart", () =>
            {
                int.TryParse(w.GetText("inputRepair"), out int fee);
                string msg = (w.GetText("editBuyInfo") ?? "").Trim().Replace('\n', ' ');
                Client?.Command("StartStall " + Mathf.Max(0, fee) + (msg.Length > 0 ? " " + msg : ""));
            });
            w.On("btnEnd", () => Client?.Command("StopStall"));
            // the booth's frame reaches down behind the bag: a click in the booth must not lay it over the bag's cells
            w.Raised = () => { if (Ui.Panel<InventoryPanel>().IsOpen) Ui.Panel<InventoryPanel>().BringToFront(); };
            w.On("btnRole", () => Ui.Panel<InventoryPanel>().Show());
            w.On("btnShip", () => Ui.Panel<FleetPanel>().Show());
            return w;
        }

        /// <summary>Shows a wider cut of part002 in place of the one draw.ini names (whose top is oldTop), on the same
        /// line as before and flush with the lines of text below, clear of the frame.</summary>
        static void Whole(VcoWindow w, string control, int oldTop, int left, int top, int right, int bottom)
        {
            var rt = w.Find(control);
            var image = rt != null ? rt.GetComponent<Image>() : null;
            var sprite = image != null ? VcoUi.Sprites.Sub("part002", left, top, right, bottom) : null;
            if (sprite == null) return;
            image.sprite = sprite;
            rt.anchoredPosition = new Vector2(19f, rt.anchoredPosition.y + oldTop - top);
            rt.sizeDelta = new Vector2(right - left, bottom - top);
        }

        protected override void OnShow() => BringBag(sheet: false);

        protected override void OnHide() => TakeBagAway();

        static bool Running => UiData.Self != null && UiData.Self.Text("StallInfo").Length > 0;
        bool _shownRunning;
        int _shownSell, _shownBuy;
        static int SellMost => UiData.Self?.Int("StallSellMax", 4) ?? 4;
        static int BuyMost => UiData.Self?.Int("StallBuyMax", 4) ?? 4;

        /// <summary>A click on a free place names an article to buy (0.70: "Left-click the empty column to activate the trading
        /// interface"); on an article wanted, it changes its price and amount. Selling starts in the bag.</summary>
        void Buy(ItemSlot cell)
        {
            var hud = Ui.Screen as HudScreen;
            if (Running) { hud?.ShowPrompt("Vending, unable to operate."); return; }
            if (cell.HasItem)
            {
                if (cell.Payload is IDictionary<string, object> old && Wanted(old)) Ui.Panel<BoothBuyPanel>().Open(cell.Index, old);
                return;
            }
            int buying = 0, all = 0;
            foreach (var pair in UiData.Items(StallView)) { all++; if (Wanted(pair.Value)) buying++; }
            if (all >= Places) hud?.ShowPrompt("The booth has 18 places in all, for selling and buying together, and every one is taken.");
            else if (buying >= BuyMost) hud?.ShowPrompt("Has reached the upper limit of purchased amount, cannot specify new articles to be purchased!");
            else Ui.Panel<BoothBuyPanel>().Open(cell.Index, null);
        }

        /// <summary>The booth opens and ends by a property of the player, which no item event tells: Start and End change places
        /// when it does (it had opened, and the window still offered to start it).</summary>
        public override void Tick()
        {
            if (IsOpen && Window != null && (Running != _shownRunning || SellMost != _shownSell || BuyMost != _shownBuy)) Refresh();
            if (_price != null && Time.unscaledTime >= _priceBy) AskPrice();
        }

        /// <summary>Bag click while the booth is open: put the article on sale.</summary>
        public void Offer(ItemSlot cell)
        {
            if (!cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            int view = cell.View, index = cell.Index, amount = UiText.Int(item, "Amount", 1);
            // the suggestion: what a merchant pays, where it is known, else no price at all (it used to be 1 silver)
            int worth = Mathf.Max(UiText.Int(item, "Price"), UiText.Int(item, "ShowPrice"));
            _askedView = view;
            _askedIndex = index;
            _most = -1;
            _price = null;
            Client?.Command("BoothPrice " + view + " " + index);
            void Price(int n)
            {
                _price = () => Box(n);
                _priceBy = Time.unscaledTime + 1f;
                if (_most >= 0) AskPrice();
            }
            void Box(int n) => Ui.Panel<MessageBoxPanel>().Prompt(Core.Loc.Tr("Selling price of " + UiText.ItemName(item) + " (each):")
                + (_most > 0 ? "\n" + string.Format(Core.Loc.Tr("People in town pay at most {0} silver, and buy sooner for less."), _most.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture)) : ""),
                // at the highest price itself hardly anybody buys: a fifth below it is what the article is worth to them
                worth > 0 && (_most <= 0 || worth <= _most) ? worth.ToString() : _most > 0 ? Mathf.Max(1, _most * 4 / 5).ToString() : "",
                p =>
                {
                    // "1 000", "1,000" and "1.000" are the same price; an empty or senseless one is asked again, not dropped
                    string digits = p.Replace(" ", "").Replace(",", "").Replace(".", "").Replace("'", "");
                    if (int.TryParse(digits, out int price) && price > 0) Client?.Command("StallSell " + view + " " + index + " " + n + " " + price);
                    else
                    {
                        (Ui.Screen as HudScreen)?.ShowPrompt("Enter the price as a whole number of silver, at least 1.");
                        Box(n);
                    }
                });
            if (amount <= 1) Price(1);
            else Ui.Panel<QuantityPanel>().Ask("How many do you sell?", UiText.ItemName(item), 1, amount, 0, Price, emptyIsAll: true);
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var view = UiData.View(StallView);
            int selling = 0, buying = 0, last = 0;
            long earn = 0, cost = 0;
            if (view != null)
                foreach (var pair in view.Items)
                {
                    long silver = (long)UiText.Int(pair.Value, "Amount", 1) * UiText.Int(pair.Value, "ShowPrice", UiText.Int(pair.Value, "Cost"));
                    if (Wanted(pair.Value)) { buying++; cost += silver; }
                    else { selling++; earn += silver; }
                    last = Mathf.Max(last, pair.Key);
                }
            // the third row is there when it is needed: articles in it, or none free above it
            int rows = last > 12 || selling + buying >= 12 ? 1 : 0;
            _row = Mathf.Clamp(_row, 0, rows);
            _bar?.Sync(_row, rows);
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                cell.Index = _row * 6 + i + 1;
                bool wanted = false;
                if (view != null && view.Items.TryGetValue(cell.Index, out var item))
                {
                    wanted = Wanted(item);
                    cell.Set(UiData.ItemIcon(item), UiText.Int(item, "Amount", 1), item, UiText.ItemTooltip(item, true)
                        + (wanted ? TipText.Hint("Click to change the price and the amount") : "") + TipText.Hint("Right-click Trading Column to cancel the Articles Setup"));
                }
                else cell.Clear();
                Mark(_marks[i], wanted ? "Buying" : "");
            }
            bool open = _shownRunning = Running;
            _shownSell = SellMost;
            _shownBuy = BuyMost;
            // column headers as the original fills them ("Sell: 0/4   Purchase: 0/4"); the XML captions ran off the window
            Window.SetText("lblSellType", Core.Loc.Tr("Sell") + ": " + selling + "/" + _shownSell);
            Window.SetText("lblBuyType", Core.Loc.Tr("Purchase") + ": " + buying + "/" + _shownBuy);
            Window.SetText("lblProfit", UiText.Money(earn));
            Window.SetText("lblCost", UiText.Money(cost));
            if (open) ShowTakings(view);
            // the XML holds two halves in the same place: setting up (btnStart) and running (btnEnd); a button alone would stay
            // hidden with its half
            Window.SetVisible("wnd_SetBooth", !open);
            Window.SetVisible("wnd_BoothInfo", open);
            Window.SetVisible("btnStart", !open);
            Window.SetVisible("btnEnd", open);
        }

        /// <summary>A small caption in a cell's corner; a translated one can be wider than its cell and shrinks.</summary>
        internal static void Mark(Text mark, string text)
        {
            mark.text = text;
            mark.rectTransform.localScale = Vector3.one * Mathf.Min(1f, mark.rectTransform.rect.width / Mathf.Max(1f, mark.preferredWidth));
        }

        /// <summary>What the open booth has sold and bought so far (mlboxBuyInfo of 0.70).</summary>
        void ShowTakings(OpenVCO.Client.World.ItemView view)
        {
            if (_takings == null) return;
            UiKit.Clear(_takings);
            if (view == null) return;
            foreach (var pair in new SortedDictionary<int, Dictionary<string, object>>(view.Items))
            {
                int amount = UiText.Int(pair.Value, "Amount", 1), done = UiText.Int(pair.Value, "AmountStall");
                bool wanted = Wanted(pair.Value);
                string price = UiText.Money(UiText.Int(pair.Value, "ShowPrice", UiText.Int(pair.Value, "Cost")));
                UiKit.Row(_takings, string.Format(Core.Loc.Tr(wanted ? "{0}: {1} of {2} bought, {3} silver each" : "{0}: {1} of {2} sold, {3} silver each"), Core.Loc.Tr(UiText.ItemName(pair.Value)), done, amount, price),
                    null, done >= amount ? UiStyle.Gold : UiStyle.Text, 11, 15);
            }
        }
    }
}

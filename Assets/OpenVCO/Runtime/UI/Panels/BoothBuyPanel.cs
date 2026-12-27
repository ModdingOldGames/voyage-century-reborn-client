using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// An article for the purchase list of the own booth, as dlgBoothBuy of 0.70 asks for it: its name, checked against the
    /// articles there are, the marked price and the amount. The names come from the server in the player's language
    /// ("BoothFind"); "CheckStallBuy" and "StallBuy" put the article on the list.
    /// </summary>
    public sealed class BoothBuyPanel : UiPanel, IUiInit
    {
        const float W = 420, H = 408;
        const int MostWanted = 9999;

        int _index;
        string _key = "", _listed = "", _asked = "";
        float _askAt = -1f;
        bool _wood, _choosing;
        InputField _name, _price, _amount;
        Text _note, _chosen;
        Image _icon;
        RectTransform _found;
        ScrollRect _foundScroll;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb == "TraderPays") OnTraderPays(m.Text);
                if (cmd.Verb == "BoothArticles") OnFound(m.Text);
            };
            Ui.SceneEntered += _ => Hide();
        }

        internal override void Restyle() { if (Window != null) { Hide(); Dispose(); } }

        /// <summary>Opens on a free place of the booth, or on an article already wanted there.</summary>
        public void Open(int index, IDictionary<string, object> old)
        {
            Show();
            if (_name == null) return;
            _index = index;
            if (old != null && UiText.Int(old, "CostIn") > 0) TraderPays[UiText.Str(old, "Name")] = (UiText.Int(old, "CostIn"), UiText.Int(old, "IsOk") == 2);
            _listed = old != null ? UiText.Str(old, "Name") : "";
            _asked = "";
            _askAt = -1f;
            _foundScroll.gameObject.SetActive(false);
            _price.text = old != null ? UiText.Int(old, "ShowPrice", UiText.Int(old, "Cost")).ToString(CultureInfo.InvariantCulture) : "";
            _amount.text = old != null ? UiText.Int(old, "Amount", 1).ToString(CultureInfo.InvariantCulture) : "";
            Choose(_listed, old != null ? UiText.Int(old, "Photo") : 0);
            (old != null ? _price : _name).ActivateInputField();
        }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            return _wood ? BuildTimber() : BuildClassic();
        }

        VcoWindow BuildTimber()
        {
            var w = TimberKit.Bare("dlgBoothBuy", W, H, 330, 150);
            w.Draggable = true;
            var body = UiKit.Stretch(w.transform, "body");
            Color cream = new Color32(246, 230, 187, 255), gold = new Color32(255, 220, 110, 255), ink = new Color32(43, 28, 14, 255);
            void Caption(float y, string words)
            {
                var t = TimberKit.Write(body, 25, y, 150, 30, Loc.Tr(words), 16, cream, TextAnchor.MiddleLeft);
                TimberKit.Smaller(t, 150, 11);
                TimberKit.Outlined(t);
            }
            Caption(74, "Article Name");
            _name = TimberKit.Entry(body, "input0", 180, 74, W - 205, false, 60);
            var paper = UiKit.Node(body, "paper", 25, 114, W - 50, 122);
            _icon = UiKit.Image(paper, "imgItem", 14, 42, 36, 36, null, new Color(0, 0, 0, 0));
            _chosen = TimberKit.Write(paper, 60, 6, W - 120, 110, "", 16, ink, TextAnchor.MiddleLeft, false, "lblChosen", pitch: 20);
            _chosen.horizontalOverflow = HorizontalWrapMode.Wrap;
            TimberKit.Sheet(paper, W - 50, 122);
            _found = UiKit.ScrollList(body, 25, 114, W - 50, 122, out _foundScroll, "found", true);
            Caption(246, "Marked Price");
            _price = TimberKit.Entry(body, "input1", 180, 246, W - 205, true, 10);
            Caption(284, "Purchasing Amount");
            _amount = TimberKit.Entry(body, "input5", 180, 284, W - 205, true, 4);
            _note = TimberKit.Write(body, 25, 318, W - 50, 36, "", 14, gold, TextAnchor.MiddleCenter, false, "lblNote");
            _note.horizontalOverflow = HorizontalWrapMode.Wrap;
            _note.resizeTextForBestFit = true;
            _note.resizeTextMinSize = 10;
            _note.resizeTextMaxSize = 14;
            TimberKit.Outlined(_note);
            w.Know(TimberKit.Button(body, "btnOk", 21, H - 52, 186, 32, Loc.Tr("Confirm"), Ok).Face);
            w.Know(TimberKit.Button(body, "btnCancel", W - 207, H - 52, 186, 32, Loc.Tr("Cancel"), Hide).Face);
            foreach (var box in new[] { _name, _price, _amount }) w.Know(box);
            TimberKit.Frame(body, W, H, null, null);
            TimberKit.Title(body, W, Loc.Tr("Buy at your booth"));
            TimberKit.Timber(body, W, H);
            TimberKit.Close(body, W, Hide, "Cancel");
            // the list drops over the sheet and stays in front of everything
            _foundScroll.transform.SetAsLastSibling();
            Listen();
            return w;
        }

        /// <summary>The original window (DlgBoothBuy.xml): name, price and amount in input0, input1 and input5.</summary>
        VcoWindow BuildClassic()
        {
            var w = OpenXml("dlgBoothBuy", 339, 173);
            if (w == null) w = UiKit.Panel("dlgBoothBuy", "Buy at your booth", 346, 421, 339, 173);
            foreach (string extra in new[] { "input2", "input3", "input4", "lblYi", "lblWan", "mlbGoodsInfo", "mlbIntor", "imgItem", "btnCheck" }) w.SetVisible(extra, false);
            InputField Box(string name, float y, bool number, int limit)
            {
                var box = w.Get<InputField>(name) ?? UiKit.Input(w.transform, 156, y, 140, 20, limit: limit, name: name);
                box.characterLimit = limit;
                if (number) box.contentType = InputField.ContentType.IntegerNumber;
                return box;
            }
            _name = Box("input0", 190, false, 60);
            _price = Box("input1", 234, true, 10);
            _amount = Box("input5", 278, true, 4);
            _icon = UiKit.Image(w.transform, "icon", 47, 85, 36, 36, null, new Color(0, 0, 0, 0));
            _chosen = UiKit.Text(UiKit.Node(w.transform, "lblChosen", 96, 61, 200, 120).gameObject, "", 12, UiStyle.Text, TextAnchor.MiddleLeft, true);
            _note = UiKit.Text(UiKit.Node(w.transform, "lblNote", 16, 314, 312, 60).gameObject, "", 12, UiStyle.Gold, TextAnchor.MiddleCenter, true);
            _found = UiKit.ScrollList(w.transform, 47, 212, 252, 122, out _foundScroll, "found", true);
            _foundScroll.transform.SetAsLastSibling();
            w.On("btnOk", Ok);
            w.On("btnCancel", Hide);
            Listen();
            return w;
        }

        void Listen()
        {
            // solid: the sheet and its words lie under the list
            if (_foundScroll.GetComponent<Image>() is Image back)
            {
                back.sprite = UiStyle.White;
                back.color = new Color32(26, 19, 13, 255);
            }
            _name.onValueChanged.AddListener(v =>
            {
                if (_choosing) return;
                _key = "";
                Picture(0);
                _asked = (v ?? "").Trim();
                _askAt = _asked.Length > 0 ? Time.unscaledTime + 0.35f : -1f;
                if (_asked.Length == 0) _foundScroll.gameObject.SetActive(false);
                Tell();
            });
            _price.onValueChanged.AddListener(_ => Tell());
            _amount.onValueChanged.AddListener(_ => Tell());
            TimberKit.OnEnter(_name, () => { if (_key.Length > 0) _price.ActivateInputField(); else First(); });
            TimberKit.OnEnter(_price, () => _amount.ActivateInputField());
            TimberKit.OnEnter(_amount, Ok);
        }

        public override void Tick()
        {
            if (Window == null || !IsOpen) return;
            if (_askAt > 0f && Time.unscaledTime >= _askAt)
            {
                _askAt = -1f;
                Client?.Command("BoothFind " + _asked);
            }
            var kb = VcoInput.Keys;
            if (kb == null || !kb.tabKey.wasPressedThisFrame) return;
            (_name.isFocused ? _price : _price.isFocused ? _amount : _name).ActivateInputField();
        }

        /// <summary>What a Trader pays for a found piece of these articles: "TraderPays key silver", ahead of the list; "gear" at the end: any shop does.</summary>
        static readonly Dictionary<string, (int Silver, bool Shop)> TraderPays = new Dictionary<string, (int Silver, bool Shop)>();

        static void OnTraderPays(string raw)
        {
            var words = raw.Split(' ');
            if (words.Length > 2 && int.TryParse(words[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int silver)) TraderPays[words[1]] = (silver, words.Length > 3 && words[3] == "gear");
        }

        void First()
        {
            if (_foundScroll.gameObject.activeSelf && _found.childCount > 0) _found.GetChild(_found.childCount - _rows).GetComponent<Button>()?.onClick.Invoke();
        }

        int _rows;

        void OnFound(string raw)
        {
            if (Window == null || !IsOpen || _asked.Length == 0 || _key.Length > 0) return;
            var words = raw.Split(' ');
            if (words.Length > 1 && words[1] == "-1") { _askAt = Time.unscaledTime + 0.5f; return; }   // the names are still being made
            UiKit.Clear(_found);
            _rows = 0;
            for (int i = 2; i + 2 < words.Length; i += 3)
            {
                string key = ScriptText.Untoken(words[i]), name = ScriptText.Untoken(words[i + 1]);
                int.TryParse(words[i + 2], out int photo);
                Line(UiKit.Row(_found, name, () => { Choose(key, photo); _price.ActivateInputField(); }, UiStyle.Text, _wood ? 15 : 12, 20));
                _rows++;
            }
            if (_rows == 0) Line(UiKit.Row(_found, "No article of that name.", null, UiStyle.TextDim, _wood ? 15 : 12, 20));
            _foundScroll.gameObject.SetActive(true);
        }

        /// <summary>The wooden window's lines are written in its own letters.</summary>
        void Line(Text row)
        {
            if (_wood) row.font = TimberKit.Face(false);
        }

        void Choose(string key, int photo)
        {
            _key = key;
            _asked = "";
            _askAt = -1f;
            _choosing = true;
            _name.text = key.Length > 0 ? UiText.Get(key) : "";
            _choosing = false;
            _foundScroll.gameObject.SetActive(false);
            Picture(photo);
            Tell();
        }

        void Picture(int photo)
        {
            var sprite = photo > 0 && _key.Length > 0 ? UiData.ItemIcon(new Dictionary<string, object> { ["Name"] = _key, ["Photo"] = photo }) : null;
            _icon.sprite = sprite;
            _icon.color = sprite != null ? Color.white : new Color(0, 0, 0, 0);
        }

        static int Number(InputField box) => int.TryParse(box.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

        /// <summary>What is still missing, else what the purchase comes to and whether the purse holds it.</summary>
        void Tell()
        {
            int price = Number(_price), amount = Number(_amount);
            long total = (long)price * amount;
            _chosen.text = _key.Length > 0 ? UiText.Get(_key) : Loc.Tr("Enter the name of the article.");
            if (_key.Length > 0 && TraderPays.TryGetValue(_key, out var pays)) _chosen.text += "\n" + string.Format(Loc.Tr(pays.Shop ? UiText.FoundGearPays : UiText.FoundPays), UiText.Money(pays.Silver));
            string note = price < 1 ? Loc.Tr("Enter the marked price of the article.") : amount < 1 ? Loc.Tr("Enter the amount of the purchased article.")
                : string.Format(Loc.Tr("Total: {0} silver"), UiText.Money(total));
            int purse = UiData.Self?.Int("Money") ?? 0;
            if (price > 0 && amount > 0 && total > purse) note += "\n" + string.Format(Loc.Tr("You carry {0} silver. A sale fails when it is not enough."), UiText.Money(purse));
            _note.text = note;
        }

        void Ok()
        {
            int price = Number(_price), amount = Mathf.Min(Number(_amount), MostWanted);
            if (_key.Length == 0) { _name.ActivateInputField(); return; }
            if (price < 1) { _price.ActivateInputField(); return; }
            if (amount < 1) { _amount.ActivateInputField(); return; }
            if (_key != _listed) Client?.Command("CheckStallBuy " + _index + " " + _key);
            Client?.Command("StallBuy " + _index + " " + amount + " " + price);
            Hide();
        }
    }
}

using OpenVCO.Client;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Bank (DlgBank.xml): cash and deposit, Deposit tab (withdraw / pay in amounts) and Transfer tab (payee, amount ->
    /// SendMoney). Opens with the banker's deposit/withdraw options or BankMoneyInfo.
    /// </summary>
    public sealed class BankPanel : UiPanel, IUiInit
    {
        int _tab;
        protected internal override int MenuNpc => TiedTo;

        public void Init()
        {
            Ui.Dialogue += m =>
            {
                foreach (var e in m.Entries)
                    if (e.Type == DialogueEntry.Option && (e.Number == (int)DialogueAction.Deposit || e.Number == (int)DialogueAction.Withdraw))
                    {
                        // the bank closes when the player walks away from the banker, as the menu does (UI-03)
                        TiedTo = m.ObjectId;
                        Show();
                        TiedTo = m.ObjectId;
                        return;
                    }
            };
            Ui.Script += (cmd, m) => { if (cmd.Verb == "BankMoneyInfo") { if (!IsOpen) TieToDialogueNpc(); Show(); } };
            Ui.Stats += s => { if (IsOpen && (s.ContainsKey("BankMoney") || s.ContainsKey("Money"))) Refresh(); };
        }

        // DlgBank opens where the banker's menu was (0,185) and replaces it, as the shop does (UI overlap, rc8 report)
        protected override void OnShow() => Ui.Panel<NpcDialogPanel>().Hide();

        // ---- the bank in ship's timber (with the new conversation window)

        const float W = 440;
        bool _wood;
        RectTransform _body;
        Text _cash, _saved;
        InputField _in, _out, _name, _send, _next;
        Text _note;
        readonly TimberKit.BoardKeys _keys = new TimberKit.BoardKeys();

        internal override void Restyle() { if (Window != null) { Hide(); Dispose(); _body = null; } }
        internal override bool HasArrows => _wood;
        internal override bool KeyIn(string key)
        {
            if (!_wood) return false;
            if (key == "left" || key == "right") { _tab = 1 - _tab; Lay(); Refresh(); return true; }
            return _keys.Press(key);
        }

        void Lay()
        {
            Color cream = new Color32(246, 230, 187, 255), gold = new Color32(255, 220, 110, 255), ink = new Color32(43, 28, 14, 255);
            string had = _body != null && _name != null ? _name.text : "";
            if (_body != null) { _body.gameObject.SetActive(false); Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _in = _out = _name = _send = _next = null;
            _body = UiKit.Stretch(Window.transform, "body");
            const float at = 21, wide = W - 2 * at;
            float y = TimberKit.Inner + TimberKit.Head + 3;
            for (int i = 0; i < 2; i++)
            {
                int tab = i;
                void Turn() { _tab = tab; Lay(); Refresh(); }
                var plank = TimberKit.Button(_body, i == 0 ? "btRSave" : "btRTansfer", at + i * (wide / 2 + 2), y, wide / 2 - 2, 30, Core.Loc.Tr(i == 0 ? "Deposit" : "Transfer"), Turn);
                plank.Answer.Chosen = i == _tab;
                Window.Know(plank.Face);
                _keys.Add(plank.Answer, Turn);
            }
            y += 38;
            var paper = UiKit.Node(_body, "paper", at + 4, y, wide - 8, 56);
            Text Line(float ly, string words)
            {
                TimberKit.Write(paper, 14, ly, 180, 24, Core.Loc.Tr(words), 16, ink, TextAnchor.MiddleLeft);
                return TimberKit.Write(paper, 190, ly, wide - 8 - 204, 24, "", 17, ink, TextAnchor.MiddleRight, true, words == "Cash" ? "lblhaveMoney" : "lblsaveMoney");
            }
            _cash = Line(3, "Cash");
            _saved = Line(28, "In the bank");
            TimberKit.Sheet(paper, wide - 8, 56);
            y += 66;
            if (_tab == 0)
            {
                _in = Money(y, "Pay in", "inputsavemoney", () => UiData.Self?.Int("Money") ?? 0, "You only have {0} silver with you.", n => Client?.DepositMoney(n));
                _out = Money(y + 38, "Take out", "inputencashmoney", () => UiData.Self?.Int("BankMoney") ?? 0, "You only have {0} silver in the bank.", n => Client?.WithdrawMoney(n));
            }
            else
            {
                TimberKit.Outlined(TimberKit.Write(_body, at + 8, y, 110, 30, Core.Loc.Tr("Recipient"), 16, cream, TextAnchor.MiddleLeft));
                _name = TimberKit.Entry(_body, "inputname", at + 120, y, wide - 120, false, 32);
                _name.text = had;
                TimberKit.OnEnter(_name, () => _next = _send);
                Window.Know(_name);
                _send = Money(y + 38, "Send", "inputtransfermoney", () => UiData.Self?.Int("Money") ?? 0, "You only have {0} silver with you.", n =>
                    AskSend(_name.text.Trim(), n));
            }
            y += 74;
            _note = TimberKit.Write(_body, at + 8, y, wide - 16, 24, "", 15, gold, TextAnchor.MiddleCenter, false, "note");
            TimberKit.Outlined(_note);
            y += 30;
            var back = TimberKit.Button(_body, "btnBack", W / 2 - 90, y, 180, 34, Core.Loc.Tr("Back"), Dismiss);
            _keys.Add(back.Answer, Dismiss);
            Window.Know(back.Face);
            y += 34 + 4 + TimberKit.Inner;
            TimberKit.Frame(_body, W, y, Client?.World.Find(TiedTo), Client != null ? Core.Loc.Tr(UiData.SceneName(Client.World.SceneId) ?? "") : "");
            TimberKit.Timber(_body, W, y);
            TimberKit.Close(_body, W, Dismiss, "Back");
            ((RectTransform)Window.transform).sizeDelta = new Vector2(W, y);
        }

        void AskSend(string to, int amount) =>
            Ui.Panel<MessageBoxPanel>().Ask(string.Format(Core.Loc.Tr("Send {0} silver to {1}?"), UiText.Money(amount), to), () => Client?.SendMoney(to, amount));

        /// <summary>Tab goes to the other box. A box that was answered with Enter gets the caret back a frame later, once it has
        /// let go of it.</summary>
        public override void Tick()
        {
            if (!_wood || !IsOpen || _body == null) return;
            if (_next != null) { _next.ActivateInputField(); _next = null; return; }
            var kb = Core.VcoInput.Keys;
            if (kb == null || !kb.tabKey.wasPressedThisFrame || Ui.Panel<MessageBoxPanel>().IsOpen) return;
            InputField first = _tab == 0 ? _in : _name, second = _tab == 0 ? _out : _send;
            _next = first.isFocused ? second : first;
        }

        static int Typed(InputField box) => box != null && int.TryParse(box.text, out int n) ? n : 0;

        /// <summary>One movement of silver: the amount, all of it, and the board that does it.</summary>
        InputField Money(float y, string words, string name, System.Func<int> all, string tooMuch, System.Action<int> go)
        {
            const float at = MoneyRow.Edge;
            var box = TimberKit.Entry(_body, name, at + MoneyRow.BoxX, y, MoneyRow.BoxW, true, 9);
            void All() => box.text = all().ToString(System.Globalization.CultureInfo.InvariantCulture);
            bool Try()
            {
                int n = Typed(box), most = all();
                bool nobody = _tab == 1 && _name.text.Trim().Length == 0;
                _note.text = n <= 0 ? Core.Loc.Tr("Type an amount first.") : n > most ? string.Format(Core.Loc.Tr(tooMuch), UiText.Money(most))
                    : nobody ? Core.Loc.Tr("Type the recipient's name first.") : "";
                if (_note.text.Length > 0) { _next = nobody && n > 0 && n <= most ? _name : box; return false; }
                go(n);
                box.text = "";
                return true;
            }
            void Go() => Try();
            var everything = TimberKit.Button(_body, name + "All", at + MoneyRow.AllX, y, MoneyRow.AllW, MoneyRow.High, Core.Loc.Tr("All of it"), All);
            var plank = TimberKit.Button(_body, name + "Go", at + MoneyRow.GoX, y, MoneyRow.GoWidth(W), MoneyRow.High, Core.Loc.Tr(words), Go);
            box.onValueChanged.AddListener(_ => { if (box.text.Length > 0) _note.text = ""; });
            TimberKit.OnEnter(box, () => { if (Try() && _tab == 0) _next = box; });
            _keys.Add(everything.Answer, All);
            _keys.Add(plank.Answer, Go);
            Window.Know(box);
            Window.Know(everything.Face);
            Window.Know(plank.Face);
            return box;
        }

        string _laid;

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            _laid = null;
            if (_wood) return TimberKit.Bare("dlgBank", W, 300, ConversationView.X, ConversationView.Y);
            // DlgBank.xml left 0 top 185, like the other NPC windows
            var w = OpenXml("dlgBank", 0, 185);
            if (w == null) w = UiKit.Panel("dlgBank", "Bank", 347, 270, 0, 185);
            w.On("btRSave", () => { _tab = 0; Refresh(); });
            w.On("btRTansfer", () => { _tab = 1; Refresh(); });
            w.On("btnOK", Execute);
            foreach (string box in new[] { "inputencashmoney", "inputsavemoney", "inputtransfermoney" })
            {
                var input = w.Get<InputField>(box);
                if (input == null) continue;
                input.contentType = InputField.ContentType.IntegerNumber;
                input.characterLimit = 9;
            }
            var combo = w.Find("combobox_transfername");
            if (combo != null)
            {
                var list = combo.Find("listbox");
                if (list != null) list.gameObject.SetActive(false);
                var button = combo.Find("wnd_combobox/button");
                if (button != null) button.gameObject.SetActive(false);
            }
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var self = UiData.Self;
            if (_wood)
            {
                string laid = TiedTo + Core.Loc.Language;
                if (laid != _laid || _body == null) { _laid = laid; Lay(); }
                _cash.text = UiText.Money(self?.Int("Money") ?? 0);
                _saved.text = UiText.Money(self?.Int("BankMoney") ?? 0);
                return;
            }
            Window.SetText("lblhaveMoney", UiText.Money(self?.Int("Money") ?? 0));
            Window.SetText("lblsaveMoney", UiText.Money(self?.Int("BankMoney") ?? 0));
            Window.SetVisible("TabBank0", _tab == 0);
            Window.SetVisible("TabBank1", _tab == 1);
        }

        void Execute()
        {
            var c = Client;
            if (c == null) return;
            if (_tab == 0)
            {
                int.TryParse(Window.GetText("inputencashmoney"), out int withdraw);
                int.TryParse(Window.GetText("inputsavemoney"), out int deposit);
                if (withdraw > 0) c.WithdrawMoney(withdraw);
                if (deposit > 0) c.DepositMoney(deposit);
                Window.SetText("inputencashmoney", "");
                Window.SetText("inputsavemoney", "");
            }
            else
            {
                var name = Window.Find("combobox_transfername")?.GetComponentInChildren<InputField>(true)?.text?.Trim();
                int.TryParse(Window.GetText("inputtransfermoney"), out int amount);
                if (!string.IsNullOrEmpty(name) && amount > 0)
                    AskSend(name, amount);
            }
        }
    }
}

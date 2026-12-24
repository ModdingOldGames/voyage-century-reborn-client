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

        public void Init()
        {
            Ui.Dialogue += m =>
            {
                foreach (var e in m.Entries)
                    if (e.Type == DialogueEntry.Option && (e.Number == (int)DialogueAction.Deposit || e.Number == (int)DialogueAction.Withdraw))
                    {
                        Show();
                        // the bank closes when the player walks away from the banker, as the menu does (UI-03)
                        TiedTo = m.ObjectId;
                        return;
                    }
            };
            Ui.Script += (cmd, m) => { if (cmd.Verb == "BankMoneyInfo") { if (!IsOpen) TieToDialogueNpc(); Show(); } };
            Ui.Stats += s => { if (IsOpen && (s.ContainsKey("BankMoney") || s.ContainsKey("Money"))) Refresh(); };
        }

        // DlgBank opens where the banker's menu was (0,185) and replaces it, as the shop does (UI overlap, rc8 report)
        protected override void OnShow() => Ui.Panel<NpcDialogPanel>().Hide();

        protected override VcoWindow Build()
        {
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
                    Ui.Panel<MessageBoxPanel>().Ask("Send " + UiText.Money(amount) + " silver to " + name + "?", () => c.SendMoney(name, amount));
            }
        }
    }
}

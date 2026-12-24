using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original amount boxes (dlgBuy: prompt, amount input, money info, Yes / Cancel; dlgSailorConscribe/Dismiss share
    /// the layout): buy and sell amounts, sailors to hire or dismiss, money amounts.
    /// </summary>
    public sealed class QuantityPanel : UiPanel
    {
        Action<int> _ok;
        UiPanel _owner;

        internal void CancelFor(UiPanel owner)
        {
            if (_owner != owner) return;
            _owner = null;
            _ok = null;
            Hide();
        }
        int _min, _max, _unit;
        InputField _input;
        Text _prompt, _money;
        string _window = "dlgBuy";

        protected override VcoWindow Build()
        {
            var w = OpenXml(_window, centre: true);
            if (w == null) w = UiKit.Panel(_window, "", 298, 151, closable: false);
            foreach (string n in new[] { "edPrompt", "edMoneyInfo", "sell_text", "server_text" }) w.SetVisible(n, false);
            // edPrompt (10,29 277x32) and edMoneyInfo (10,82 277x32), viewrect 2,2: left-aligned ST12 at a 14 px pitch
            _prompt = TEditText.Make(w.transform, 12, 31, 273, 30, "lblPrompt");
            _money = TEditText.Make(w.transform, 12, 84, 273, 30, "lblMoney");
            _input = w.Get<InputField>("inputNum") ?? w.Get<InputField>("input");
            if (_input == null) _input = UiKit.Input(w.transform, 85, 62, 120, 21);
            _input.contentType = InputField.ContentType.IntegerNumber;
            _input.onValueChanged.AddListener(_ => UpdateMoney());
            if (w.Find("btnOk") == null) UiKit.Button(w.transform, 62, 120, 65, 22, "Yes", Ok, "btnOk");
            if (w.Find("btnCancel") == null) UiKit.Button(w.transform, 158, 120, 65, 22, "Cancel", Hide, "btnCancel");
            w.On("btnOk", Ok);
            w.On("btnCancel", Hide);
            _input.onEndEdit.AddListener(_ =>
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Ok();
            });
            return w;
        }

        /// <summary>dlgSailorConscribe (UILogic_Main FUN_1004de60): edPrompt formatstring [AskSailor] "Recruiting one sailor
        /// costs P, how many do you need?", edMoneyInfo numtostring [DlgSailorConscribe] 1 "Please enter sailor amount";
        /// Yes sends BuySailor n when n is within the room left on the ship.</summary>
        public void AskHire(int price, int max, Action<int> ok) =>
            Ask("Recruiting one sailor costs " + price + ", how many do you need?", "Please enter sailor amount", 1, Math.Max(1, max), 0, ok, "dlgSailorConscribe");

        /// <summary>dlgSailorDismiss (UILogic_Main FUN_1004ec40 / FUN_1004e970): edPrompt [SailorDismiss3] "Please enter the
        /// number of sailors you want to dismiss: (1~N)"; while typing edMoneyInfo reads [SailorDismiss] "You are dismissing n
        /// sailors. Are you sure?" or [SailorDismiss2] "Sorry, you cannot dismiss n sailors." (Yes disabled).</summary>
        public void AskDismiss(int sailors, Action<int> ok) =>
            Ask("Please enter the number of sailors you want to dismiss: (1~" + sailors + ")", "", 1, Math.Max(1, sailors), 0, ok, "dlgSailorDismiss",
                n => n >= 1 && n <= sailors ? "You are dismissing " + n + " sailors. Are you sure?" : "Sorry, you cannot dismiss " + n + " sailors.");

        public void AskExplore(int sailors, Action<int> ok) =>
            Ask("Please enter the number of sailors for exploration", "", 1, sailors, 0, ok,
                live: n => n > sailors ? $"Only {sailors} healthy sailors are available." : n < 1 ? "Send at least one sailor." : "", initial: 1);

        Func<int, string> _live;

        /// <summary>Asks for an amount between min and max; unit price (0 = none) shows the total; live (optional) replaces the
        /// money box with its text for each typed amount, and an amount outside min..max is then refused instead of clamped.</summary>
        public void Ask(string prompt, string info, int min, int max, int unitPrice, Action<int> ok, string window = "dlgBuy", Func<int, string> live = null, int? initial = null, UiPanel owner = null)
        {
            _owner = owner;
            _live = live;
            if (window != _window && Window != null) Dispose();
            _window = window;
            _ok = ok;
            _min = min;
            _max = Math.Max(min, max);
            _unit = unitPrice;
            Show();
            _prompt.text = prompt;
            _info = info ?? "";
            // the original box opens empty with the caret in it (1.21 audit 15-buy-qty)
            _input.text = initial?.ToString(CultureInfo.InvariantCulture) ?? "";
            _input.ActivateInputField();
            UpdateMoney();
        }

        string _info = "";

        void UpdateMoney()
        {
            if (_money == null) return;
            bool typed = int.TryParse(_input.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n);
            if (_live != null) { _money.text = typed ? _live(n) : _info; return; }
            // edMoneyInfo stays empty until an amount is typed (the range is in the prompt)
            // (more than the most is bought as the most: Ok)
            string total = _unit > 0 && n > 0 ? "Total: " + UiText.Money((long)Math.Min(n, _max) * _unit) + " silver" : "";
            _money.text = _info + (total.Length > 0 && _info.Length > 0 ? "\n" : "") + total;
        }

        void Ok()
        {
            if (!int.TryParse(_input.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return;
            if (_live != null && (n < _min || n > _max)) return;
            n = Mathf.Clamp(n, _min, _max);
            var ok = _ok;
            _ok = null;
            Hide();
            ok?.Invoke(n);
        }
    }
    /// <summary>
    /// dlgBuyShipAsk (DlgBuyShipAsk.xml, 298 x 151 at 363,308 = the screen centre): four stacked pages on the
    /// Other_00000251_Other_00000252 box. dlg_ASK_BUY: lab_ASK_BUY at 10,36 (280 wide) with formatstring [BuyShip] "Do you
    /// want to buy X? P for each.", Yes / Cancel at 62,113 / 158,113; dlg_ASK_SETNAME: "Name to new" (UITEXT41) at 37,58 and
    /// inputForSetName at 130,51 (16 characters); dlg_ASK_CHANGESHIP: "Change the new ship to flagship?" (UITEXT42).
    /// </summary>
    public sealed class BuyShipAskPanel : UiPanel
    {
        static readonly string[] Pages = { "dlg_ASK_BUY", "dlg_ASK_SETNAME", "dlg_ASK_CHANGESHIP", "dlg_ASK_CHANGESHIPCANCEL" };
        Action<string, bool> _buy;
        string _name;
        bool _askFlagship;
        InputField _input;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgBuyShipAsk", centre: true);
            if (w == null) return null;
            w.Draggable = true;
            _input = w.Get<InputField>("inputForSetName");
            if (_input != null)
            {
                _input.characterLimit = 16;
                _input.onEndEdit.AddListener(_ =>
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Named();
                });
            }
            w.On("btnokForAskBuyShip", () => Page(1));
            w.On("btncancelForAskBuyShip", Hide);
            w.On("btnokForSetName", Named);
            w.On("btncancelForSetName", Hide);
            w.On("btnokForChangeShip", () => Done(true));
            w.On("btncancelForChangeShip", () => Done(false));
            w.On("btnokForChangeShipCancel", Hide);
            return w;
        }

        public void Ask(string shipName, int price, bool askFlagship, Action<string, bool> buy)
        {
            _buy = buy;
            _askFlagship = askFlagship;
            _name = "";
            Show();
            if (Window == null) return;
            Window.SetText("lab_ASK_BUY", "Do you want to buy " + shipName + "? " + price + " for each.");
            // the question (formatstring [BuyShip]) is wider than the label's 280 px: it wraps onto a second line
            var ask = Window.Get<Text>("lab_ASK_BUY");
            if (ask != null)
            {
                ask.horizontalOverflow = HorizontalWrapMode.Wrap;
                ask.verticalOverflow = VerticalWrapMode.Overflow;
                var fit = ask.GetComponent<FitText>();
                if (fit != null) fit.enabled = false;
                ask.rectTransform.sizeDelta = new Vector2(280, 32);
                ask.text = "Do you want to buy " + shipName + "? " + price + " for each.";
            }
            if (_input != null) _input.text = "";
            Page(0);
        }

        void Page(int page)
        {
            if (Window == null) return;
            for (int i = 0; i < Pages.Length; i++) Window.SetVisible(Pages[i], i == page);
            if (page == 1 && _input != null) _input.ActivateInputField();
        }

        void Named()
        {
            _name = _input != null ? _input.text.Trim() : "";
            if (_name.Length == 0) return;
            if (_askFlagship) Page(2);
            else Done(false);
        }

        void Done(bool flagship)
        {
            var buy = _buy;
            _buy = null;
            Hide();
            buy?.Invoke(_name, flagship);
        }
    }

    /// <summary>
    /// dlgRequestTeam (dlgRequestTeam.xml, tamode 3 = centred, dlgbuyBG_Old box): "Please enter the player name to the
    /// team." (UITEXT211) at 12,28, the name in combo_selname (ComboBox/LeaveWord at 67,53), Yes / Cancel at 42,120 / 181,120.
    /// </summary>
    public sealed class RequestTeamPanel : UiPanel
    {
        Action<string> _invite;
        InputField _input;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgRequestTeam", centre: true);
            if (w == null) return null;
            w.Draggable = true;
            var combo = w.Find("combo_selname");
            float cw = combo != null && combo.rect.width >= 40 ? combo.rect.width : 160, ch = combo != null && combo.rect.height >= 14 ? combo.rect.height : 20;
            // ComboBox/LeaveWord: wnd_combobox (inputbox + drop button at 128) and the drop-down listbox (10,36), closed
            w.SetVisible("listbox", false);
            _input = w.Get<InputField>("inputbox") ?? w.Get<InputField>("combo_selname");
            if (_input == null)
            {
                _input = UiKit.Input(w.transform, 67 + 4, 53 + 1, Mathf.Max(40, cw - 24), ch - 2);
                foreach (var img in _input.GetComponents<Image>()) img.color = new Color(0, 0, 0, 0);
            }
            _input.characterLimit = 16;
            _input.onEndEdit.AddListener(_ =>
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Ok();
            });
            w.On("btnOk", Ok);
            w.On("btnCancel", Hide);
            return w;
        }

        public void Ask(Action<string> invite)
        {
            _invite = invite;
            Show();
            if (_input == null) return;
            _input.text = "";
            _input.ActivateInputField();
        }

        void Ok()
        {
            string name = _input != null ? _input.text.Trim() : "";
            if (name.Length == 0) return;
            var invite = _invite;
            _invite = null;
            Hide();
            invite?.Invoke(name);
        }
    }
}

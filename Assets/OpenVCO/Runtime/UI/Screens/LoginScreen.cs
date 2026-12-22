using OpenVCO.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Login screen as Login.dll builds it: title art, the DLJM03 account box with ID / password / verification inputs and
    /// LOG IN / CANCEL, over a harbour picture. The soft-keyboard button opens the settings dialog.
    /// </summary>
    public sealed class LoginScreen : UiScreen
    {
        VcoWindow _w;
        InputField _account, _password;

        int _enteredFrame;

        public override void Enter()
        {
            _enteredFrame = Time.frameCount;
            _w = VcoUi.Open("login");
            if (_w == null) return;
            _w.Draggable = false;
            // the 3D login scene (ini/scenes/Login.ini): the ship sailing in over the low-sun sea
            World.LoginStage.Show(World.LoginStage.Shot.Sea);
            var cfg = ClientConfig.Current;
            _account = _w.Get<InputField>("Input_account");
            _password = _w.Get<InputField>("Input_password");
            if (_account != null) _account.text = cfg.Account;
            if (_password != null) { _password.text = cfg.Password; _password.contentType = InputField.ContentType.Password; }
            if (cfg.Is070) Layout070(cfg);
            var verify = _w.Get<InputField>("Input_verify");
            if (verify != null) { verify.text = "Reborn"; verify.interactable = false; }
            _w.SetVisible("image_verify", false);
            // 0.70: the account box follows the server list, so Cancel goes back to it (beta: Cancel quits)
            System.Action cancel = () => { if (Flow.ServerFirst) Flow.BackToServerSelect(); else Flow.Quit(); };
            _w.On("btnLogin", () => { if (_swapButtons) cancel(); else Login(); });
            _w.On("btnCancel", () => { if (_swapButtons) Login(); else cancel(); });
            _w.On("btn_softkey", () => Ui.Panel<SettingsPanel>().Show());
            var box = _w.Find("wndAccount");
            if (box != null)
            {
                UiKit.Button(box, 72, 318, 80, 22, "Settings", () => Ui.Panel<SettingsPanel>().Show(), "btnSettings");
                var mode = UiKit.Label(box, 0, 346, 225, 30, "", 11, UiStyle.Text, TextAnchor.UpperCenter, "lblMode", true);
                _w.Add("lblMode", mode.rectTransform);
            }
            var footer = UiKit.Label(_w.transform, 0, 744, 1024, 18, Branding.ProductTitle + " - original interface rebuilt from your client install.   Ctrl+Shift+F12: debug screens", 11, new Color(1, 1, 1, 0.65f), TextAnchor.MiddleCenter, "footer");
            footer.rectTransform.anchorMin = new Vector2(0, 0);
            footer.rectTransform.anchorMax = new Vector2(1, 0);
            footer.rectTransform.pivot = new Vector2(0.5f, 0);
            footer.rectTransform.anchoredPosition = new Vector2(0, 6);
            footer.rectTransform.sizeDelta = new Vector2(0, 18);
            // the version in the bottom-right corner ("Reborn 0.1.0-rc10", dev builds "Reborn dev <commit>"); Core/BuildInfo.cs
            var version = UiKit.Label(_w.transform, 0, 744, 260, 18, BuildInfo.Short, 11, new Color(1, 1, 1, 0.65f), TextAnchor.MiddleRight, "lblVersion");
            version.raycastTarget = false;
            version.rectTransform.anchorMin = version.rectTransform.anchorMax = version.rectTransform.pivot = new Vector2(1, 0);
            version.rectTransform.anchoredPosition = new Vector2(-10, 6);
            version.rectTransform.sizeDelta = new Vector2(260, 18);
            if (_account != null) _account.ActivateInputField();
        }

        public override void Tick()
        {
            if (_w == null) return;
            var cfg = ClientConfig.Current;
            _w.SetText("lblMode", cfg.OfflineMode ? OfflineStatus(cfg) : $"Online: {cfg.ServerHost}:{cfg.ListPort}");
            var kb = Keyboard.current;
            // (not in the frame the server list's Enter opened this box)
            if (kb != null && Time.frameCount > _enteredFrame && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && !Ui.Panel<SettingsPanel>().IsOpen
                && !Ui.Panel<MessageBoxPanel>().IsOpen) Login();
            if (kb != null && kb.tabKey.wasPressedThisFrame && _account != null && _account.isFocused) _password?.ActivateInputField();
        }

        /// <summary>
        /// 0.70 login (capture audit/screenshots/91-v070-visual/01-front/02-login): the DLJM04 account box docks on the right
        /// screen edge, vertically centred (at 1024x768 x 778..1024, y 228..539), with no title art (that shows from the server
        /// list on). The 0.70 art paints the "Account:" / "Password:" fields, "Save Account" and the tabs, so the controls go
        /// where the capture shows them (box pixels): account field 108,99 / password 108,141 (112x16), the Save Account box
        /// 88,201, the "Login" art centred at 92,260, "Cancel" at 181,260, the soft keyboard at 201,287. control.ini [Login]
        /// x/y (80,62 / 80,103) are the beta box's; neither 0.70 .ow patch (control_En113, Na115_control) matches the capture.
        /// The 0.70 button art is the other way round from the beta names: Other_00000638 ("btnCancel") reads "Login".
        /// The box stays on the screen's right edge at any aspect (the 3D harbour fills the width), so it never drifts
        /// over the ship or off its art.
        /// </summary>
        void Layout070(ClientConfig cfg)
        {
            var holder = (RectTransform)_w.transform;
            holder.anchorMin = Vector2.zero;
            holder.anchorMax = Vector2.one;
            holder.pivot = new Vector2(0.5f, 0.5f);
            holder.offsetMin = holder.offsetMax = Vector2.zero;
            _w.SetVisible("imgTitle", false);
            var box = _w.Find("wndAccount");
            if (box == null) return;
            box.anchorMin = box.anchorMax = new Vector2(1f, 0.5f);
            box.pivot = new Vector2(1f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            void Put(string name, float cx, float cy)
            {
                var rt = _w.Find(name);
                if (rt == null) return;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(cx, -cy);
            }
            Put("Input_account", 108 + 56, 99 + 8);
            Put("Input_password", 108 + 56, 141 + 8);
            Put("btnCancel", 92, 260);   // art "Login"
            Put("btnLogin", 181, 260);   // art "Cancel"
            Put("btn_softkey", 201, 287);
            _w.SetVisible("Input_verify", false);
            _swapButtons = true;
            // Save Account: the painted label's black box
            var frame = UiKit.Image(box, "chkSaveAccountFrame", 87, 200, 19, 19, null, new Color32(140, 120, 70, 255));
            var check = UiKit.Image(box, "chkSaveAccount", 88, 201, 17, 17, null, Color.black, true);
            var mark = UiKit.Image(check.transform, "mark", 4, 4, 9, 9, null, new Color32(230, 200, 90, 255));
            mark.gameObject.SetActive(cfg.SaveAccount);
            var toggle = check.gameObject.AddComponent<Button>();
            toggle.onClick.AddListener(() => { cfg.SaveAccount = !cfg.SaveAccount; mark.gameObject.SetActive(cfg.SaveAccount); });
            _w.Add("chkSaveAccount", (RectTransform)check.transform);
            if (!cfg.SaveAccount && _account != null) _account.text = "";
        }

        bool _swapButtons;

        /// <summary>Offline status under the account box: is the local server (Start-Server.cmd) listening?</summary>
        static string OfflineStatus(ClientConfig cfg)
        {
            var net = Net.NetSession.Ensure();
            net.PollLocalServer(cfg);
            string where = "local server 127.0.0.1:" + cfg.ListPort;
            switch (net.LocalServerSeen)
            {
                case true: return "Offline: " + where + ": running";
                case false:
                    return cfg.AutoStartLocalServer || Net.NetSession.AutoStartArgument
                        ? "Offline: " + where + " (starts on Log in)"
                        : "Offline: " + where + ": NOT running\n(start Start-Server.cmd)";
                default: return "Offline: " + where + " ...";
            }
        }

        void Login()
        {
            var cfg = ClientConfig.Current;
            string account = _account != null ? _account.text.Trim() : cfg.Account;
            if (account.Length == 0) { Ui.Panel<MessageBoxPanel>().Info("Please enter your account ID."); return; }
            if (!cfg.ClientLooksValid(out string why)) { Ui.Panel<MessageBoxPanel>().Info(why); return; }
            cfg.Account = account;
            if (_password != null) cfg.Password = _password.text;
            Flow.Login();
        }

        public override void Exit() => VcoUi.Close("login");
    }
}

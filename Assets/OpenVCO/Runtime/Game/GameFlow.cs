using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Net;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenVCO.Game
{
    /// <summary>Setup = the first screen (beta: account login; 0.70: the server list, <see cref="GameFlow.ServerFirst"/>);
    /// Account = the 0.70 account login box after a server was chosen.</summary>
    public enum FlowState { Setup, Busy, ServerSelect, CharacterSelect, CharacterCreate, InWorld, Error, Account }

    /// <summary>
    /// Front-end flow: beta 1.21 login -> server select -> character select / create -> world; 0.70 (as the original, live
    /// check scratch-verify070/shots 00-start .. 02c, 61-relogin) server select -> account login -> character select, with
    /// Previous / Cancel / a lost connection going back to the server list. Logout and errors. The original 2007
    /// screens (OpenVCO.UI.GameUi) drive it through the public methods; the old development IMGUI is kept behind F12
    /// (<see cref="DevGui"/>) for debugging.
    /// </summary>
    public sealed class GameFlow : MonoBehaviour
    {
        public static GameFlow Instance { get; private set; }

        public FlowState State = FlowState.Setup;
        /// <summary>State before the current Busy step (the screen keeps showing it under the wait box).</summary>
        public FlowState Previous { get; private set; } = FlowState.Setup;
        /// <summary>F12: show the development IMGUI (setup/login/char select/chat) over the original UI.</summary>
        public static bool DevGui;

        string _error = "", _newName = "";
        CharacterListMessage _characters;
        ClientConfig _cfg;
        Vector2 _chatScroll;
        string _chatInput = "";
        int _selected = -1;
        ServerEntry _server;

        public event Action EnteredWorld;

        public ClientConfig Config => _cfg;
        public CharacterListMessage Characters => _characters;
        public IReadOnlyList<ServerEntry> Servers { get; private set; } = Array.Empty<ServerEntry>();
        public CreateInfoMessage CreateInfo => NetSession.Instance?.Client?.CreateInfo;
        public string LastError => _error;
        public string BusyText { get; private set; } = "";
        public string Status => NetSession.Instance != null ? NetSession.Instance.Status : "";

        void Awake()
        {
            Instance = this;
            _cfg = ClientConfig.Current;
            NetSession.Ensure();
        }

        async void Run(string busy, Func<Task> step)
        {
            if (State != FlowState.Busy) Previous = State;
            BusyText = busy;
            State = FlowState.Busy;
            RetryStep = null;
            try { await step(); }
            catch (Exception e)
            {
                Debug.LogWarning("[OpenVCO] " + busy + " failed: " + e.Message);
                _error = Describe(e);
                // the local server is not up yet, or a save file was locked: the error box offers Retry (same step)
                if (IsServerNotRunning(e)) { var previous = Previous; RetryStep = () => { State = previous; Run(busy, step); }; }
                State = FlowState.Error;
            }
        }

        /// <summary>Set while the current error can be retried (local server not running): runs the failed step again.</summary>
        public Action RetryStep { get; private set; }

        static bool IsServerNotRunning(Exception e)
            => e is LocalServerNotRunningException || e.InnerException is OpenVCO.Client.Hosting.SaveFileStartException { Damaged: false } || (e is AggregateException ae && ae.InnerException is LocalServerNotRunningException);

        static string Describe(Exception e)
        {
            if (e is LoginFailedException lf) return lf.Message;
            if (e is AggregateException ae && ae.InnerException != null) return Describe(ae.InnerException);
            return e.Message;
        }

        void Update()
        {
            var kb = Keyboard.current;
            // the original UI handles F12 (screenshot); the development IMGUI is Ctrl+Shift+F12 before the HUD exists
            if (kb != null && kb.f12Key.wasPressedThisFrame && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                && !(OpenVCO.UI.GameUi.Instance != null && OpenVCO.UI.GameUi.Instance.Screen is OpenVCO.UI.HudScreen)) DevGui = !DevGui;
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (State == FlowState.InWorld && (c == null || c.State == ClientState.Disconnected))
            {
                _error = "The connection to the server was lost.";
                State = FlowState.Error;
            }
        }

        // ---- flow steps (called by the UI) ------------------------------------------------------------------------

        /// <summary>
        /// The character AutoPlay creates for an empty account: the first role, or with "-female" on the command line (or a Quick Start preset's Female) the first
        /// woman-rig role (wire word low byte 1) with its first head (QA of female characters).
        /// </summary>
        static CharacterCreation AutoCreation(string name, CreateInfoMessage info)
        {
            var creation = new CharacterCreation { Name = name };
            bool female = Array.IndexOf(OpenVCO.Core.ClientArgs.All, "-female") >= 0 || QuickStart.Active is { Female: true };
            if (!female || info == null) return creation;
            for (int r = 0; r < info.Roles.Count; r++)
            {
                if ((info.Roles[r].Sex & 0xff) != 1) continue;
                creation.RoleIndex = r;
                for (int f = 0; f < info.Faces.Count; f++)
                    if (info.Faces[f].Sex == info.Roles[r].Sex) { creation.FaceIndex = f; break; }
                break;
            }
            return creation;
        }

        /// <summary>Automation/test entry: log in with the saved config, create a character if none, enter the first slot.</summary>
        public void AutoPlay() => Run("Entering the world...", async () =>
        {
            _characters = await NetSession.Instance.ConnectAndLoginAsync(_cfg);
            var c = NetSession.Instance.Client;
            if (_characters.Slots.All(s => s == null))
            {
                var info = await c.RequestCreateInfoAsync();
                _characters = await c.CreateCharacterAsync(AutoCreation(_cfg.Account, info));
            }
            int slot = 0;
            while (slot < _characters.Slots.Count && _characters.Slots[slot] == null) slot++;
            World.CharacterPreview.Hide();
            await c.EnterWorldAsync(slot);
            SendCharacterModel(slot);
            State = FlowState.InWorld;
            EnteredWorld?.Invoke();
        });

        /// <summary>0.70 order: the server list comes first (the original shows it before the account box).</summary>
        public bool ServerFirst => _cfg != null && _cfg.Is070;

        /// <summary>The servers the first screen offers before any login (0.70): one per configured list server (offline the
        /// local server as "Localhost", else the configured host). The list server's real entries are read by
        /// <see cref="Login"/>, which maps the choice onto them (same name, else the same position, else the first).</summary>
        public IReadOnlyList<ServerEntry> ConfiguredServers =>
            new[] { new ServerEntry(_cfg.OfflineMode ? "Localhost" : _cfg.ServerHost, 0, _cfg.OfflineMode ? "127.0.0.1" : _cfg.ServerHost, _cfg.ListPort) };

        ServerEntry _preChosen;
        int _preIndex;

        /// <summary>0.70 server list Enter: remember the choice and show the account login box.</summary>
        public void ChooseConfiguredServer(int index)
        {
            var list = ConfiguredServers;
            _preIndex = Mathf.Clamp(index, 0, list.Count - 1);
            _preChosen = list[_preIndex];
            State = FlowState.Account;
        }

        /// <summary>0.70 account box Cancel / character select Previous: back to the server list.</summary>
        public void BackToServerSelect() => BackToLogin();

        /// <summary>Login button: save the account, (start the local server,) read the server list. Beta: the list is shown
        /// next; 0.70: the server chosen on the first screen is entered at once (character select).</summary>
        public void Login() => Run("Connecting...", async () =>
        {
            _cfg.Save();
            Servers = await NetSession.Instance.GetServersAsync(_cfg);
            if (Servers.Count == 0) throw new InvalidOperationException("The list server announced no game server.");
            if (!ServerFirst) { State = FlowState.ServerSelect; return; }
            _server = MapChoice(Servers, _preChosen, _preIndex);
            _characters = await NetSession.Instance.ConnectAndLoginAsync(_cfg, _server);
            State = FlowState.CharacterSelect;
        });

        /// <summary>The list server's entry for a server chosen before login: same name, else the same position, else the first.</summary>
        public static ServerEntry MapChoice(IReadOnlyList<ServerEntry> servers, ServerEntry chosen, int index)
        {
            if (servers == null || servers.Count == 0) return null;
            if (chosen != null)
                foreach (var s in servers)
                    if (string.Equals(s.Name, chosen.Name, StringComparison.OrdinalIgnoreCase)) return s;
            return index >= 0 && index < servers.Count ? servers[index] : servers[0];
        }

        public void ChooseServer(int index) => Run("Logging in...", async () =>
        {
            _server = index >= 0 && index < Servers.Count ? Servers[index] : null;
            _characters = await NetSession.Instance.ConnectAndLoginAsync(_cfg, _server);
            State = FlowState.CharacterSelect;
        });

        public void BackToLogin()
        {
            World.CharacterPreview.Hide();
            NetSession.Instance?.Disconnect();
            State = FlowState.Setup;
        }

        public void BeginCreate() => Run("Loading...", async () =>
        {
            await NetSession.Instance.Client.RequestCreateInfoAsync();
            State = FlowState.CharacterCreate;
        });

        public void CancelCreate() => State = FlowState.CharacterSelect;

        public void Create(CharacterCreation creation) => Run("Creating the character...", async () =>
        {
            _characters = await NetSession.Instance.Client.CreateCharacterAsync(creation);
            State = FlowState.CharacterSelect;
        });

        public void Delete(string name) => Run("Deleting...", async () =>
        {
            _characters = await NetSession.Instance.Client.DeleteCharacterAsync(name);
            State = FlowState.CharacterSelect;
        });

        public void Enter(int slot) => Run("Entering the world...", async () =>
        {
            World.CharacterPreview.Hide();
            await NetSession.Instance.Client.EnterWorldAsync(slot);
            SendCharacterModel(slot);
            State = FlowState.InWorld;
            EnteredWorld?.Invoke();
        });

        /// <summary>The character pack chosen at creation for this character (ClientConfig.CharacterModels) goes to the server,
        /// which keeps it on the character and shows it to everyone (property CharModel).</summary>
        void SendCharacterModel(int slot)
        {
            var c = NetSession.Instance.Client;
            string name = _characters != null && slot >= 0 && slot < _characters.Slots.Count ? _characters.Slots[slot]?.Name : null;
            string pack = _cfg?.CharacterModelOf(name);
            if (c != null && pack != null) c.Say("/charmodel " + pack);
        }

        /// <summary>After LogoutOK (or from the system menu): reconnect to the same server and show the character list.</summary>
        public void ReturnToCharacterSelect() => Run("Returning to character selection...", async () =>
        {
            NetSession.Instance.Disconnect();
            _characters = await NetSession.Instance.ConnectAndLoginAsync(_cfg, _server);
            State = FlowState.CharacterSelect;
        });

        /// <summary>Acknowledge an error: back to the screen that makes sense (login unless still connected).</summary>
        public void AcknowledgeError()
        {
            var c = NetSession.Instance?.Client;
            bool connected = c != null && c.State == ClientState.LoggedIn;
            if (connected && (Previous == FlowState.CharacterSelect || Previous == FlowState.CharacterCreate)) State = Previous;
            else if (Previous == FlowState.ServerSelect && Servers.Count > 0) State = FlowState.ServerSelect;
            // 0.70: a failed login (wrong password, no server) stays on the account box; a lost connection ("You're off
            // line. Please click to login again" -> Yes) and everything else go back to the server list (BackToLogin = the
            // first screen)
            else if (Previous == FlowState.Account && ServerFirst) { NetSession.Instance?.Disconnect(); State = FlowState.Account; }
            else BackToLogin();
        }

        /// <summary>The game is closing and waits for its local server to save (NetSession.SaveBeforeQuit).</summary>
        public void ShowSaving()
        {
            if (State != FlowState.Busy) Previous = State;
            BusyText = "Saving the world...";
            RetryStep = null;
            Saving = true;
            State = FlowState.Busy;
        }

        public bool Saving { get; private set; }

        public void Quit()
        {
#if UNITY_EDITOR
            Debug.Log("[OpenVCO] quit requested (ignored in the editor)");
#else
            QuitReason.Mark("the game's Quit (exit question, login Cancel, server select Back/Exit, first-run Quit)");
            Application.Quit();
#endif
        }

        // ---- development IMGUI (F12) ----------------------------------------------------------------------------------

        void OnGUI()
        {
            if (!DevGui) return;
            GUI.Label(new Rect(Screen.width - 220, 4, 216, 20), "[F12] dev IMGUI - state " + State);
            var area = new Rect(Screen.width / 2f - 220, Screen.height / 2f - 170, 440, 340);
            switch (State)
            {
                case FlowState.Setup:
                    GUILayout.BeginArea(area, "OpenVCO 2007 (dev)", GUI.skin.window);
                    GUILayout.Label("Original client folder (contains resource/):");
                    _cfg.ClientPath = GUILayout.TextField(_cfg.ClientPath);
                    bool ok = _cfg.ClientLooksValid(out var why);
                    if (!ok) GUILayout.Label("<color=red>" + why + "</color>");
                    _cfg.OfflineMode = GUILayout.Toggle(_cfg.OfflineMode, " Offline (local server + bots)");
                    if (_cfg.OfflineMode)
                    {
                        GUILayout.Label("Server exe:");
                        _cfg.ServerExecutable = GUILayout.TextField(_cfg.ServerExecutable);
                        GUILayout.BeginHorizontal(); GUILayout.Label("Bots", GUILayout.Width(60));
                        int.TryParse(GUILayout.TextField(_cfg.BotCount.ToString(), GUILayout.Width(40)), out _cfg.BotCount);
                        GUILayout.EndHorizontal();
                    }
                    else
                    {
                        GUILayout.BeginHorizontal();
                        _cfg.ServerHost = GUILayout.TextField(_cfg.ServerHost);
                        int.TryParse(GUILayout.TextField(_cfg.ListPort.ToString(), GUILayout.Width(60)), out _cfg.ListPort);
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.BeginHorizontal(); GUILayout.Label("Account", GUILayout.Width(70)); _cfg.Account = GUILayout.TextField(_cfg.Account); GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal(); GUILayout.Label("Password", GUILayout.Width(70)); _cfg.Password = GUILayout.PasswordField(_cfg.Password, '*'); GUILayout.EndHorizontal();
                    GUI.enabled = ok;
                    if (GUILayout.Button("Log in (auto: first server, first character)")) AutoPlay();
                    GUI.enabled = true;
                    GUILayout.EndArea();
                    break;
                case FlowState.Busy:
                    GUILayout.BeginArea(area, "Please wait", GUI.skin.window);
                    GUILayout.Label(BusyText + "\n" + Status);
                    GUILayout.EndArea();
                    break;
                case FlowState.CharacterSelect:
                    GUILayout.BeginArea(new Rect(40, area.y, area.width, area.height), "Characters (dev)", GUI.skin.window);
                    var slots = _characters?.Slots;
                    if (slots != null && (_selected < 0 || _selected >= slots.Count || slots[_selected] == null))
                    {
                        _selected = -1;
                        for (int k = 0; k < slots.Count && _selected < 0; k++) if (slots[k] != null) _selected = k;
                    }
                    for (int i = 0; slots != null && i < slots.Count; i++)
                    {
                        var s = slots[i];
                        if (s == null) continue;
                        if (GUILayout.Toggle(_selected == i, $"{s.Name}  (role {s.Role})", GUI.skin.button)) _selected = i;
                    }
                    GUI.enabled = _selected >= 0;
                    if (GUILayout.Button("Enter world")) Enter(_selected);
                    GUI.enabled = true;
                    GUILayout.Space(10);
                    GUILayout.BeginHorizontal();
                    _newName = GUILayout.TextField(_newName);
                    if (GUILayout.Button("Create", GUILayout.Width(80)))
                        Run("Creating...", async () =>
                        {
                            var c = NetSession.Instance.Client;
                            await c.RequestCreateInfoAsync();
                            _characters = await c.CreateCharacterAsync(new CharacterCreation { Name = string.IsNullOrWhiteSpace(_newName) ? _cfg.Account : _newName.Trim() });
                            State = FlowState.CharacterSelect;
                        });
                    GUILayout.EndHorizontal();
                    GUILayout.EndArea();
                    break;
                case FlowState.Error:
                    GUILayout.BeginArea(area, "Error", GUI.skin.window);
                    GUILayout.Label(_error);
                    if (GUILayout.Button("Back")) AcknowledgeError();
                    GUILayout.EndArea();
                    break;
                case FlowState.InWorld:
                    DrawChat();
                    break;
            }
        }

        void DrawChat()
        {
            var client = NetSession.Instance?.Client;
            if (client == null) return;
            var r = new Rect(8, Screen.height / 2f - 110, 420, 220);
            GUILayout.BeginArea(r, GUI.skin.box);
            _chatScroll = GUILayout.BeginScrollView(_chatScroll);
            foreach (var line in client.World.Chat.Skip(Math.Max(0, client.World.Chat.Count - 50)))
                GUILayout.Label(string.IsNullOrEmpty(line.Speaker) ? line.Text : $"{line.Speaker}: {line.Text}");
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("chat");
            _chatInput = GUILayout.TextField(_chatInput);
            bool send = GUILayout.Button("Say", GUILayout.Width(50)) ||
                        (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return && GUI.GetNameOfFocusedControl() == "chat");
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            GUI.Label(new Rect(r.x, r.yMax, 900, 20), WorldController.Instance != null ? WorldController.Instance.DevStatus() : "");
            if (send && !string.IsNullOrWhiteSpace(_chatInput)) { client.Say(_chatInput); _chatInput = ""; _chatScroll.y = float.MaxValue; }
        }
    }
}

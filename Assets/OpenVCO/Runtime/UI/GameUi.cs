using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.Net;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original 2007 front-end: picks the screen for the flow state (login, server select, character select/create,
    /// loading picture, in-game HUD), owns the game windows, routes the headless client's events (scripts, dialogue, item
    /// views, tables, chat) to them on the main thread, and handles the window hotkeys.
    /// </summary>
    public sealed class GameUi : MonoBehaviour
    {
        public static GameUi Instance { get; private set; }
        public GameFlow Flow { get; private set; }

        UiScreen _screen;
        readonly Dictionary<Type, UiPanel> _panels = new Dictionary<Type, UiPanel>();
        readonly List<UiPanel> _order = new List<UiPanel>();
        GameClient _hooked;
        bool _available, _checked;

        // ---- client events, re-raised on the main thread for the windows --------------------------------------------
        public event Action<ScriptCommand, ScriptMessage> Script;
        public event Action<NpcDialogueMessage> Dialogue;
        public event Action<ItemView> Items;
        public event Action<ClientTable> Table;
        /// <summary>A wn_3dwnd text table changed (table id, owner object id).</summary>
        public event Action<int, int> TextTable;
        public event Action<IReadOnlyDictionary<string, object>> Stats;
        public event Action<SystemTextMessage> SystemMessage;
        public event Action<ChatLine> Chat;

        /// <summary>A system line as it arrived: the chat line it came after (null: none yet) and whether a HUD showed it.</summary>
        public sealed class SystemLine
        {
            public SystemTextMessage Message;
            public ChatLine After;
            public bool Shown;
        }

        /// <summary>The last system lines (as many as the chat history keeps). The HUD is rebuilt for every scene, and while
        /// the loading picture is up no HUD listens: a line sent with the scene change (a battlefield's "Here is a beachhead
        /// of [Crete Pirates]...") reached the log but never the chat window. The new HUD replays these with the chat history,
        /// in arrival order, and shows the missed ones in full (sound, announcement, notice box).</summary>
        public readonly List<SystemLine> SystemLines = new List<SystemLine>();
        public event Action<int> SceneEntered;
        public event Action<Entity> EntityGone;

        /// <summary>Entity selected by the last click (target frame), 0 = none.</summary>
        public int TargetId { get; set; }

        public sealed class PartyMember
        {
            public int Id, Health, MaxHealth, Resource, MaxResource;
            public string Role;
            public bool Here;
        }

        public readonly Dictionary<int, PartyMember> Party = new Dictionary<int, PartyMember>();
        public int LootMode { get; private set; }
        public int LootRecipient { get; private set; }
        public int SailingMode { get; private set; }
        string _pendingAid;
        float _pendingUntil;

        public static int TeamId(object[] row, ClientTable table)
        {
            var key = UiData.Cell(row, table, "Id");
            return int.TryParse(key?.Split('.')[0], out int id) ? id : 0;
        }

        void ReadParty(ScriptCommand cmd)
        {
            LootMode = cmd.Int(0);
            LootRecipient = cmd.Int(1);
            SailingMode = cmd.Int(2);
            Party.Clear();
            for (int i = 3; i < 8; i++)
            {
                string[] f = (cmd.Word(i) ?? "").Split(',');
                if (f.Length != 7 || !int.TryParse(f[0], out int id) || !int.TryParse(f[1], out int hp)
                    || !int.TryParse(f[2], out int max) || !int.TryParse(f[3], out int resource)
                    || !int.TryParse(f[4], out int limit)) continue;
                Party[id] = new PartyMember { Id = id, Health = hp, MaxHealth = max, Resource = resource,
                    MaxResource = limit, Role = f[5], Here = f[6] == "1" };
            }
            if (Party.Count == 0) _pendingAid = null;
            if (Panel<PartyPanel>().IsOpen) Panel<PartyPanel>().Refresh();
        }

        public void PickTeammate(int id)
        {
            if (Client == null || !Party.TryGetValue(id, out var mate) || !mate.Here)
            {
                (Screen as HudScreen)?.ShowPrompt("That teammate is in another area.");
                return;
            }
            TargetId = id;
            Client.Command("TeamTarget " + id);
            if (_pendingAid != null && Time.unscaledTime < _pendingUntil)
            {
                var t = UiData.Table("UniqueSkill");
                int index = t?.Rows.FindIndex(row => UiData.Cell(row, t, "Name") == _pendingAid) ?? -1;
                if (index >= 0) Client.UseSkill(index);
            }
            _pendingAid = null;
        }

        /// <summary>A crew portrait of the own side on the boarding deck (HudScreen.TickCrew): an own sailor, or the player
        /// himself, becomes the patient of the next heal or buff (TeamTarget, as a team frame: the server selects the sailor,
        /// or clears the selection for the captain himself). A support skill chosen before (with a team: "Choose a teammate
        /// portrait") goes to him at once.</summary>
        public void PickDeckAlly(int id, bool self)
        {
            if (Client == null) return;
            TargetId = self ? 0 : id;
            Client.Command("TeamTarget " + id);
            if (_pendingAid != null && Time.unscaledTime < _pendingUntil)
            {
                var t = UiData.Table("UniqueSkill");
                int index = t?.Rows.FindIndex(row => UiData.Cell(row, t, "Name") == _pendingAid) ?? -1;
                if (index >= 0) Client.UseSkill(index);
            }
            _pendingAid = null;
        }

        public void CastSkill(int row)
        {
            var t = UiData.Table("UniqueSkill");
            if (Client == null || t == null || row < 0 || row >= t.Rows.Count) return;
            string key = UiData.Cell(t.Rows[row], t, "Name");
            bool directed = key is "WORK_USKILL_JIJIU" or "WORK_USKILL_KSZL" or "WORK_USKILL_HL"
                or "WORK_USKILL_FH" or "WORK_USKILL_SP" or "WORK_USKILL_MH" or "WORK_USKILL_ZHG"
                or "WORK_USKILL_ZY" or "WORK_USKILL_QX" or "WORK_USKILL_SSQH" or "WORK_USKILL_FQH"
                or "WORK_USKILL_CTQH" or "WORK_USKILL_QMQH";
            if (directed && UiData.Table("Team")?.Rows.Count > 1)
            {
                if (Party.TryGetValue(TargetId, out var member) && member.Here)
                    Client.Command("TeamTarget " + TargetId);
                // on the boarding deck an own sailor picked on the deck or in the crew panel is the patient
                else if (BoardingCrew.IsOwnSailor(TargetId))
                    Client.Command("TeamTarget " + TargetId);
                else if (_pendingAid != key || Time.unscaledTime >= _pendingUntil)
                {
                    _pendingAid = key;
                    _pendingUntil = Time.unscaledTime + 8;
                    (Screen as HudScreen)?.ShowPrompt("Choose a teammate portrait or use the skill again for yourself.");
                    return;
                }
                else
                {
                    var team = UiData.Table("Team");
                    var self = team.Rows.Find(r => UiData.Cell(r, team, "Name") == Client.World.Self.Name);
                    if (self == null) return;
                    Client.Command("TeamTarget " + TeamId(self, team));
                }
            }
            _pendingAid = null;
            Client.UseSkill(row);
        }
        /// <summary>The scene state's Name when the current scene was entered (stale until the new scene sends its own).</summary>
        public UiScreen Screen => _screen;
        public GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;

        public static GameUi Ensure(GameFlow flow)
        {
            if (Instance != null) return Instance;
            var ui = flow.gameObject.AddComponent<GameUi>();
            ui.Flow = flow;
            return ui;
        }

        void Awake()
        {
            Instance = this;
            if (Flow == null) Flow = GetComponent<GameFlow>();
        }

        /// <summary>The window of a type (created on first use; windows build lazily on first Show).</summary>
        public T Panel<T>() where T : UiPanel, new()
        {
            if (_panels.TryGetValue(typeof(T), out var p)) return (T)p;
            var panel = new T { Ui = this };
            _panels[typeof(T)] = panel;
            _order.Add(panel);
            if (panel is IUiInit init) init.Init();
            return panel;
        }

        public IEnumerable<UiPanel> Panels => _order;

        /// <summary>Closes the most recently raised open window; false when none was open.</summary>
        public bool CloseTopmost()
        {
            UiPanel top = null;
            int best = -1;
            foreach (var p in _order)
            {
                if (!p.IsOpen || p is HudPart || p is WorldMapPanel || p is SceneMapPanel || p is ShopPanel && !NpcDialogPanel.New || p is InformationPopup) continue;
                // the system message history stands open but draws nothing while it is empty: Esc closes what the player sees
                if (p is SysHistoryPanel history && !history.Drawn) continue;
                // The docked bag is a child of the character window. Its sibling index
                // is relative to the sheet controls, not to the other open windows.
                if (p is InventoryPanel && !p.Window.enabled) continue;
                int index = p.Window.transform.GetSiblingIndex();
                if (index > best) { best = index; top = p; }
            }
            if (top == null) return false;
            top.Dismiss();
            return true;
        }

        public void HideWorldPanels()
        {
            // a copy: a window that closes may ask for one that was never built yet, which joins the list
            foreach (var p in _order.ToArray()) if (!(p is MessageBoxPanel)) p.Hide();
        }

        void Update()
        {
            if (!_checked)
            {
                _checked = true;
                _available = VcoUi.Available;
                if (!_available)
                {
                    // first run (or a moved install): ask for the client folder, then load the original UI from it
                    Debug.LogWarning("[OpenVCO.UI] the configured client install has no UI definitions; showing the first-run setup");
                    FirstRunSetup.Completed -= OnSetupDone;
                    FirstRunSetup.Completed += OnSetupDone;
                    FirstRunSetup.Show(gameObject);
                }
                else GameWindows.Register(this);
            }
            if (!_available) return;
            Hook();
            UpdateScreen();
            try { _screen?.Tick(); }
            catch (Exception e) { Debug.LogException(e); }
            foreach (var p in _order)
            {
                if (!p.IsOpen) continue;
                try { if (p.CloseIfOutOfReach()) continue; }
                catch (Exception e) { Debug.LogException(e); }
                try { p.Tick(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            Hotkeys();
            AutoLogin();
        }

        // Layout after OnShow, including nested calls that dock the bag under Character Property.
        // Leave manually dragged windows alone between opens, closes and resolution changes.
        internal bool LayoutPending;
        /// <summary>The layout moved this window aside, not the player.</summary>
        internal bool SetAside(RectTransform frame) => _placed.Exists(p => p.Frame == frame && Mathf.Abs(p.Placed.x - frame.anchoredPosition.x) < 0.1f);
        Vector2 _layoutSize;
        readonly List<(RectTransform Frame, Vector2 Original, Vector3 Scale, Vector2 Placed)> _placed = new();

        void LateUpdate()
        {
            if (!LayoutPending && _placed.Count == 0) return;
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            var bounds = canvas.rect;
            if (!LayoutPending && bounds.size == _layoutSize) return;
            LayoutPending = false;
            _layoutSize = bounds.size;
            foreach (var (rt, original, scale, placed) in _placed)
            {
                if (rt == null) continue;
                rt.localScale = scale;
                if (Mathf.Abs(rt.anchoredPosition.x - placed.x) < 0.1f)
                    rt.anchoredPosition = new Vector2(original.x, rt.anchoredPosition.y);
            }
            _placed.Clear();
            if (!Client070Dialogs.Available) return;

            RectTransform sheet = null, tool = null, vendor = null, bag = null, shopFrame = null;
            bool booth = false;
            foreach (var panel in _order)
            {
                if (!panel.IsOpen) continue;
                var frame = (RectTransform)panel.Window.transform;
                if (panel is CharacterPanel) sheet = frame;
                else if (panel is ShopPanel shop) vendor = shopFrame = shop.ShopFrame;
                else if (panel is NpcDialogPanel && vendor == null) vendor = frame;
                else if (panel is InventoryPanel) { if (panel.Window.enabled) bag = frame; } // docked: part of the sheet
                else if (panel.RightSlot) { tool = frame; booth = panel is BoothPanel; }
            }
            // the bag alone stands beside a tool window as the sheet does; it covered the lower half of the Command window
            // (UI-08 "overlapped"). The booth has the bag below itself, as drawn.
            if (sheet == null && !booth) sheet = bag;
            if (sheet != null && tool == null && shopFrame != null)
            {
                // at 1024 x 768 the sheet lay over the prices of the shop ("200" read as "20"); both fit side by side
                float shopWidth = shopFrame.rect.width * shopFrame.localScale.x, sheetSpan = sheet.rect.width * sheet.localScale.x;
                float shopLeft = shopFrame.localPosition.x - shopFrame.pivot.x * shopWidth;
                float moved = ShopRoom.Left(shopLeft, shopWidth, sheet.localPosition.x - sheet.pivot.x * sheetSpan, sheetSpan, bounds.xMin + 1);
                if (moved < shopLeft)
                {
                    var original = shopFrame.anchoredPosition;
                    shopFrame.anchoredPosition = original + Vector2.right * (moved - shopLeft);
                    _placed.Add((shopFrame, original, shopFrame.localScale, shopFrame.anchoredPosition));
                }
            }
            if (sheet == null || tool == null) return;

            const float gap = 6f;
            // BBO places Ship's Attributes (and the other right-column tools) flush against Stats: the two rects touch and the
            // sheet's own left margin (the mast's end knob, ~9 px) is the visible gap (BBO ScreenShot_0042: 675 | 675)
            const float pair = 0f;
            float Width(RectTransform rt) => rt.rect.width * rt.localScale.x;
            float width = Width(sheet) + Width(tool) + (vendor != null ? Width(vendor) : 0);
            float fit = Mathf.Min(1f, (bounds.width - (vendor != null ? gap : 0) - pair - 2) / width);
            float sheetWidth = Width(sheet) * fit, toolWidth = Width(tool) * fit;
            float left = bounds.xMin + 1;
            if (vendor != null)
            {
                Place(vendor, left);
                left += Width(vendor) + gap;
            }
            // Prefer the side with space next to the player's current inventory position.
            float x = sheet.localPosition.x - sheet.pivot.x * sheetWidth;
            if (x < left + toolWidth + pair && x + sheetWidth + pair + toolWidth <= bounds.xMax - 1)
            {
                x = Mathf.Max(left, x);
                Place(tool, x + sheetWidth + pair);
            }
            else
            {
                x = Mathf.Clamp(x, left + toolWidth + pair, bounds.xMax - sheetWidth - 1);
                Place(tool, x - pair - toolWidth);
            }
            Place(sheet, x);

            void Place(RectTransform rt, float start)
            {
                var original = rt.anchoredPosition;
                var scale = rt.localScale;
                rt.localScale = scale * fit;
                // Only change horizontal placement. The canvas can briefly have the old
                // scale during a resolution change, so preserve the original vertical anchors.
                float dx = start + rt.pivot.x * Width(rt) - rt.localPosition.x;
                rt.anchoredPosition = original + Vector2.right * dx;
                _placed.Add((rt, original, scale, rt.anchoredPosition));
            }
        }

        void OnSetupDone()
        {
            FirstRunSetup.Completed -= OnSetupDone;
            OpenVCO.Rendering.VcoAssets.Reset();
            OpenVCO.Audio.SoundBank.Reset();
            _checked = false;
        }

        // ---- automation: "-autologin" on the command line presses the same buttons a player would ------------------
        static readonly bool AutoLoginArg = Array.IndexOf(ClientArgs.All, "-autologin") >= 0 || Array.IndexOf(ClientArgs.All, "-autologin-select") >= 0;
        /// <summary>"-autologin" or a Quick Start preset drives the login screens (they create a missing character themselves).</summary>
        public static bool Automating => AutoLoginArg || Game.QuickStart.Active != null;
        /// <summary>"-autologin-select": stop at character select (QA of the select and creation screens).</summary>
        static readonly bool StopAtSelect = Array.IndexOf(ClientArgs.All, "-autologin-select") >= 0;
        FlowState _autoDone = FlowState.Busy;
        float _autoAt;

        void AutoLogin()
        {
            if (!(AutoLoginArg || Game.QuickStart.Active != null) || Flow.State == FlowState.Busy || Flow.State == _autoDone || Time.unscaledTime < _autoAt) return;
            _autoAt = Time.unscaledTime + 2f;
            switch (Flow.State)
            {
                // 0.70: the server list is the first screen, the account box follows
                case FlowState.Setup: _autoDone = FlowState.Setup; if (Flow.ServerFirst) Flow.ChooseConfiguredServer(0); else Flow.Login(); break;
                case FlowState.Account: _autoDone = FlowState.Account; Flow.Login(); break;
                case FlowState.ServerSelect: _autoDone = FlowState.ServerSelect; Flow.ChooseServer(0); break;
                case FlowState.CharacterSelect:
                {
                    _autoDone = FlowState.CharacterSelect;
                    if (StopAtSelect) break;
                    var slots = Flow.Characters?.Slots;
                    int slot = -1;
                    for (int i = 0; slots != null && i < slots.Count && slot < 0; i++) if (slots[i] != null) slot = i;
                    if (slot >= 0) Flow.Enter(slot);
                    else Flow.AutoPlay();
                    break;
                }
            }
        }

        // ---- screens ----------------------------------------------------------------------------------------------

        Type WantedScreen()
        {
            var state = Flow.State;
            if (state == FlowState.Busy || state == FlowState.Error)
            {
                if (state == FlowState.Busy && Flow.BusyText.StartsWith("Entering", StringComparison.Ordinal)) return typeof(LoadingScreen);
                state = Flow.Previous;
            }
            switch (state)
            {
                // 0.70: the first screen is the server list (Setup), the account box comes after it (Account)
                case FlowState.Setup when Flow.ServerFirst: return typeof(ServerSelectScreen);
                case FlowState.Account: return typeof(LoginScreen);
                case FlowState.ServerSelect: return typeof(ServerSelectScreen);
                case FlowState.CharacterSelect: return typeof(CharSelectScreen);
                case FlowState.CharacterCreate: return typeof(CharCreateScreen);
                case FlowState.InWorld:
                {
                    // the same test the automatic drivers and the NPC menu wait on (Game/SceneGate)
                    return SceneGate.Shown(Client) ? typeof(HudScreen) : typeof(LoadingScreen);
                }
                default: return typeof(LoginScreen);
            }
        }

        void UpdateScreen()
        {
            // the game is closing: the picture stays as it is, whatever the dying connection does to the flow
            if (Flow.Saving && _screen != null)
            {
                Panel<MessageBoxPanel>().ShowBusy(Flow.BusyText, null);
                return;
            }
            var want = WantedScreen();
            if (_screen == null || _screen.GetType() != want)
            {
                bool leavingWorld = _screen is HudScreen && want != typeof(LoadingScreen);
                if (_screen != null)
                {
                    try { _screen.Exit(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                if (leavingWorld || want == typeof(LoginScreen) || want == typeof(CharSelectScreen)) HideWorldPanels();
                if (want == typeof(LoadingScreen) || want == typeof(HudScreen)) World.LoginStage.Hide();
                _screen = (UiScreen)Activator.CreateInstance(want);
                _screen.Ui = this;
                try { _screen.Enter(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            var box = Panel<MessageBoxPanel>();
            if (Flow.State == FlowState.Busy && !(_screen is LoadingScreen)) box.ShowBusy(Flow.BusyText, Flow.Status);
            else box.EndBusy();
            if (Flow.State == FlowState.Error)
            {
                var retry = Flow.RetryStep;
                if (retry != null) box.ShowError(Flow.LastError, Flow.AcknowledgeError, retry);
                else box.ShowError(Flow.LastError, Flow.AcknowledgeError);
            }
        }

        // ---- client events ------------------------------------------------------------------------------------------

        void Hook()
        {
            var c = Client;
            if (c == _hooked) return;
            _hooked = c;
            Party.Clear();
            _pendingAid = null;
            TargetId = 0;
            if (c == null) return;
            c.ScriptReceived += m =>
            {
                var cmd = ScriptCommand.Parse(m.Text);
                if (cmd.Verb == "PartyStatus") ReadParty(cmd);
                SlotUnlocks.Read(cmd);
                // CloseMenu: the server closes the NPC menu and every window opened from it (shop, warehouse, bank, tutor)
                if (cmd.Verb == "CloseMenu")
                {
                    Panel<NpcDialogPanel>().Hide();
                    Panel<ShopPanel>().Hide();
                    Panel<WarehousePanel>().Hide();
                    Panel<BankPanel>().Hide();
                    Panel<SkillTutorPanel>().Hide();
                }
                try { Script?.Invoke(cmd, m); }
                catch (Exception e) { Debug.LogException(e); }
            };
            c.DialogueOpened += m => Raise(Dialogue, m);
            c.ItemsChanged += v => Raise(Items, v);
            c.TableChanged += t => Raise(Table, t);
            c.TextTableChanged += (t, o) =>
            {
                if (TextTable == null) return;
                try { TextTable(t, o); }
                catch (Exception e) { Debug.LogException(e); }
            };
            Panel<Feeds070Hub>();
            c.StatsChanged += s => Raise(Stats, s);
            c.SystemMessageReceived += m =>
            {
                var chat = c.World.Chat;
                SystemLines.Add(new SystemLine { Message = m, After = chat.Count > 0 ? chat[chat.Count - 1] : null, Shown = _screen is HudScreen });
                if (SystemLines.Count > 42) SystemLines.RemoveRange(0, SystemLines.Count - 42);
                Raise(SystemMessage, m);
            };
            c.ChatReceived += l => Raise(Chat, l);
            c.SceneEntered += id =>
            {
                TargetId = 0;
                _pendingAid = null;
                ItemSlot.CancelHeld();
                // the scene state outlives the scene: forget the old Name (the open ocean sends none, minimap ribbon). It is
                // dropped, not compared: a second storm or sea battle rightly brings the same name again
                c.World.SceneProperties.Remove("Name");
                Raise(SceneEntered, id);
            };
            c.EntityDespawned += e =>
            {
                if (e.Id == TargetId) TargetId = 0;
                Raise(EntityGone, e);
            };
        }

        static void Raise<T>(Action<T> handler, T value)
        {
            if (handler == null) return;
            try { handler(value); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ---- hotkeys ------------------------------------------------------------------------------------------------

        /// <summary>The original keys (hotkey.ini: Ctrl+X/C/Z/F/A/Q/G, M with Ctrl as the tooltips say, Alt+X exit, Enter
        /// chat, Esc; F1..F12 shortcut bar, PageUp/PageDown pages, Ctrl+2..5 chat modes, F12 / PrintScreen screenshot).
        /// Only while the game window has focus (the original polled the keyboard globally).</summary>
        void Hotkeys()
        {
            var kb = VcoInput.Keys;
            if (kb == null || !(_screen is HudScreen hud)) return;
            if (kb.f12Key.wasPressedThisFrame && VcoInput.Ctrl(kb) && VcoInput.Shift(kb)) { GameFlow.DevGui = !GameFlow.DevGui; return; }
            if (kb.printScreenKey.wasPressedThisFrame || (kb.f12Key.wasPressedThisFrame && !VcoInput.Ctrl(kb))) StartCoroutine(Screenshot());
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (VcoUi.Typing) return;
                // Escape first puts a picked-up item back (sticky item move), then closes windows
                if (ItemSlot.CancelHeld()) return;
                CloseTopmost();
                return;
            }
            if (VcoInput.Ctrl(kb) && (!VcoUi.Typing || hud.ChatTyping))
            {
                int mode = kb.digit1Key.wasPressedThisFrame ? 1 : kb.digit2Key.wasPressedThisFrame ? 2 : kb.digit3Key.wasPressedThisFrame ? 3
                    : kb.digit4Key.wasPressedThisFrame ? 4 : kb.digit5Key.wasPressedThisFrame ? 5 : 0;
                if (mode > 0) { hud.ChatMode(mode); return; }
            }
            if (VcoUi.Typing || TimberKit.Entered) return;
            // the warehouse stands under a talk: it takes the keys that belong to its cells, the talk the others
            if (!VcoInput.Ctrl(kb) && !VcoInput.Alt(kb) && !Panel<QuantityPanel>().IsOpen)
            {
                if (Panel<MessageBoxPanel>().IsOpen) { if (Panel<MessageBoxPanel>().TakeKeys(kb)) return; }
                else foreach (var p in Panels) if (p.TakeKeys(kb)) return;
            }
            if (!VcoInput.Ctrl(kb) && !VcoInput.Alt(kb) && Panel<NpcDialogPanel>().Keys(kb)) return;
            bool ctrl = VcoInput.Ctrl(kb), alt = VcoInput.Alt(kb);
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { hud.FocusChat(); return; }
            if (alt && kb.xKey.wasPressedThisFrame) { Panel<ExitPanel>().Show(); return; }
            if (ctrl)
            {
                if (kb.cKey.wasPressedThisFrame) ToggleCharacter(this);
                if (kb.aKey.wasPressedThisFrame) Panel<CommandPanel>().Toggle();
                if (kb.qKey.wasPressedThisFrame) Panel<ControlPanel>().Toggle();
                if (kb.mKey.wasPressedThisFrame) SceneMapPanel.Toggle(this);
                if (kb.xKey.wasPressedThisFrame) Panel<PartyPanel>().Toggle();
                if (kb.fKey.wasPressedThisFrame) Panel<QuestLogPanel>().Toggle();
                if (kb.gKey.wasPressedThisFrame) Panel<CodexPanel>().Toggle();
                if (kb.zKey.wasPressedThisFrame) Panel<FleetPanel>().Toggle();
                // 0.70 hotkey.ini: HOTKEY_EBOOK Ctrl+E, HOTKEY_TASKNAVIGATION Ctrl+T, HOTKEY_SKILL Ctrl+S
                if (Client070Dialogs.Available)
                {
                    if (kb.eKey.wasPressedThisFrame) Panel<EbookPanel>().Toggle();
                    if (kb.tKey.wasPressedThisFrame) Panel<TaskNavigationPanel>().Toggle();
                    if (kb.sKey.wasPressedThisFrame) ToggleProfession();
                }
                // OpenVCO: Auto Navigate (N is free in hotkey.ini): picker on the high seas, cancel while sailing, resume after a stop
                if (kb.nKey.wasPressedThisFrame) AutoNavigator.Instance.Primary();
                // OpenVCO: Find NPC (J is free in hotkey.ini): picker on land, cancel while walking, resume after a stop
                if (kb.jKey.wasPressedThisFrame) NpcFinderController.Instance.Primary();
                // OpenVCO: Autopilot settings (P) and trade routes (R), both free in hotkey.ini
                if (kb.pKey.wasPressedThisFrame) Panel<AutopilotPanel>().Toggle();
                if (kb.rKey.wasPressedThisFrame) Panel<TradeRoutesPanel>().Toggle();
                // OpenVCO: Swift Stride (D is free in hotkey.ini; ours, Game/SwiftStride.cs)
                if (kb.dKey.wasPressedThisFrame) OpenVCO.Game.SwiftStride.Toggle();
                return;
            }
            if (alt) return;
            // 0.70: TAB chooses the target; in these windows it goes from field to field
            if (kb.tabKey.wasPressedThisFrame && !Panel<BankPanel>().IsOpen && !Panel<BoothBuyPanel>().IsOpen && !Panel<WorkshopPanel>().IsOpen) { hud.CycleTarget(); return; }
            // OpenVCO: weapons put away or in hand (Z alone is free in hotkey.ini; ours, World/WeaponsAway.cs)
            if (kb.zKey.wasPressedThisFrame) OpenVCO.World.WeaponsAway.Toggle();
            if (kb.pageUpKey.wasPressedThisFrame) hud.PageKey(-1);
            if (kb.pageDownKey.wasPressedThisFrame) hud.PageKey(+1);
            hud.HotbarKeys(kb);
        }

        /// <summary>
        /// 0.70 HOTKEY_SKILL (Ctrl+S) opens the profession interface (dlgSkillInterfaceMan RE: "PopSelectWorkWnd"): the
        /// profession choice (dlgSelectWork) while none is chosen, else that profession's route window. The server answers
        /// "SelectWork" with PopSelectWorkWnd after refreshing WorkType and the free points; a second Ctrl+S closes it.
        /// The quest "The Birth of New Hero" asks for exactly this. The skill book stays on the wheel's Skills button.
        /// </summary>
        public void ToggleProfession()
        {
            UiPanel[] windows = { Panel<SelectWorkPanel>(), Panel<RegiusRoutePanel>(), Panel<CrossRoutePanel>(), Panel<SeaRoverRoutePanel>(),
                Panel<HunterRoutePanel>(), Panel<WeaponDealerRoutePanel>() };
            bool closed = false;
            foreach (var p in windows) if (p.IsOpen) { p.Hide(); closed = true; }
            if (!closed) Feeds.Send("SelectWork");
        }

        /// <summary>Runs a window hotkey by name ("ctrl+c", "ctrl+m", "alt+x"...) for automation without keyboard focus.</summary>
        /// <summary>QA: a chat line through the HUD's chat input (shortcuts, channel mode), as typed and sent with Enter.</summary>
        public bool QaChat(string text)
        {
            if (!(_screen is HudScreen hud)) return false;
            hud.QaChat(text);
            return true;
        }

        public bool Hotkey(string key)
        {
            if (!(_screen is HudScreen hud)) return false;
            switch (key.ToLowerInvariant())
            {
                case "ctrl+1": case "ctrl+2": case "ctrl+3": case "ctrl+4": case "ctrl+5": hud.ChatMode(key[key.Length - 1] - '0'); return true;
                case "tab": hud.CycleTarget(); return true;
                case "ctrl+c": ToggleCharacter(this); return true;
                case "ctrl+a": Panel<CommandPanel>().Toggle(); return true;
                case "ctrl+q": Panel<ControlPanel>().Toggle(); return true;
                case "ctrl+m": SceneMapPanel.Toggle(this); return true;
                case "ctrl+x": Panel<PartyPanel>().Toggle(); return true;
                case "ctrl+f": Panel<QuestLogPanel>().Toggle(); return true;
                case "ctrl+g": Panel<CodexPanel>().Toggle(); return true;
                case "ctrl+z": Panel<FleetPanel>().Toggle(); return true;
                case "ctrl+e": Panel<EbookPanel>().Toggle(); return true;
                case "ctrl+t": Panel<TaskNavigationPanel>().Toggle(); return true;
                case "ctrl+n": AutoNavigator.Instance.Primary(); return true;
                case "ctrl+j": NpcFinderController.Instance.Primary(); return true;
                case "ctrl+p": Panel<AutopilotPanel>().Toggle(); return true;
                case "ctrl+r": Panel<TradeRoutesPanel>().Toggle(); return true;
                case "ctrl+s": if (Client070Dialogs.Available) ToggleProfession(); else Panel<SkillPanel>().Toggle(); return true;
                case "alt+x": Panel<ExitPanel>().Show(); return true;
                case "esc": CloseTopmost(); return true;
                case "enter": hud.FocusChat(); return true;
                default: return false;
            }
        }

        /// <summary>Character Property: the sheet with the bag below it (the original's one window).</summary>
        public static void ToggleCharacter(GameUi ui)
        {
            var c = ui.Panel<CharacterPanel>();
            var b = ui.Panel<InventoryPanel>();
            if (c.IsOpen) { c.Hide(); b.Hide(); }
            else { b.Show(); c.Show(); }
        }

        public static void ShowCharacter(GameUi ui)
        {
            ui.Panel<InventoryPanel>().Show();
            ui.Panel<CharacterPanel>().Show();
        }

        int _shotIndex = -1;

        /// <summary>F12 / PrintScreen: ScreenShot_NNNN.jpg like the original (MakeScreenShotDir ..\ScreenShot\), kept
        /// next to the client's settings rather than in the original install.</summary>
        System.Collections.IEnumerator Screenshot()
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "ScreenShot");
                System.IO.Directory.CreateDirectory(dir);
                if (_shotIndex < 0) _shotIndex = System.IO.Directory.GetFiles(dir, "ScreenShot_*.jpg").Length;
                string path;
                do path = System.IO.Path.Combine(dir, "ScreenShot_" + (_shotIndex++).ToString("0000") + ".jpg"); while (System.IO.File.Exists(path));
                System.IO.File.WriteAllBytes(path, tex.EncodeToJPG(90));
                (_screen as HudScreen)?.AddLine("<color=#ffff00>[System]Screenshot saved: " + System.IO.Path.GetFileName(path) + "</color>");
            }
            finally { Destroy(tex); }
        }
    }

    /// <summary>Windows that subscribe to <see cref="GameUi"/> events when created (before their window is built).</summary>
    public interface IUiInit
    {
        void Init();
    }

    /// <summary>Marker for HUD pieces managed as panels (not closed by Esc).</summary>
    public abstract class HudPart : UiPanel { }
}

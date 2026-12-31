using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Formats.Ini;
using OpenVCO.Game;
using OpenVCO.Net;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Client-side helpers of the 0.70 map-frame buttons: auto path (dlgAutoPath: route-seek to an NPC or a typed spot) and
    /// the booth finder (dlgFindBooth). The auto play (dlgAutoPlay) and the auto-track window are replaced by the HUD's
    /// Scripts list: the Autopilot settings (UI/Panels/AutopilotPanel.cs, server docs/autoplay-070.md), Find NPC and Auto
    /// navigate, whose "Move" boxes seek a typed spot through <see cref="SeekTo"/>. In the original
    /// these run in UILogic_Main without server help (dlgAutoPath::getLocalNpc reads the client's own NPC lists; the booth
    /// finder sends FindSellItem / FindBuyItem and autotracks to StallPlayerPosX/Z). OpenVCO routes with the playerbot
    /// Navigator (OpenVCO.Bots): A* over the scene's walk grid (client PATH data = land collision) inside a scene and the
    /// server's scene links (WorldAtlas from the server data folder) between scenes.
    /// </summary>
    public sealed class AutoPilot : MonoBehaviour
    {
        static AutoPilot _instance;
        public static AutoPilot Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("OpenVCO AutoPilot");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<AutoPilot>();
                return _instance;
            }
        }

        // ---- route seeking ------------------------------------------------------------------------------------------
        WorldAtlas _atlas;
        GameClient _navClient;
        BotPerception _see;
        Navigator _nav;
        float _startTime;
        int _talkTo;
        string _talkName;
        public string PathStatus { get; private set; } = "";
        public bool Seeking { get; private set; }
        public static event Action<string> Status;

        public WorldAtlas Atlas
        {
            get
            {
                if (_atlas != null) return _atlas;
                try
                {
                    var cfg = ClientConfig.Current;
                    string exe = cfg.ResolveServerExecutable(out _);
                    string data = exe != null ? Path.Combine(Path.GetDirectoryName(exe) ?? "", "data", "game") : null;
                    _atlas = data != null && Directory.Exists(data) ? WorldAtlas.Load(data, cfg.Is070 ? "generated" : "generated-121") : WorldAtlas.Empty();
                    // routes, people and doors come from this folder: one older than the server's knows no way into the newer houses
                    if (data == null || !Directory.Exists(Path.Combine(data, "rooms")))
                        Debug.LogWarning("[OpenVCO] world data for routes is missing or older than this client (" + (data ?? "no server folder") + "): no ways into the companies' houses");
                    else Debug.Log("[OpenVCO] world data for routes: " + data);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] auto path atlas: " + e.Message); _atlas = WorldAtlas.Empty(); }
                return _atlas;
            }
        }

        bool EnsureNav()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null) return false;
            if (_nav != null && _navClient == c) return true;
            _navClient = c;
            _see = new BotPerception(c, Atlas, () => GameClient.Now);
            _nav = new Navigator(c, _see, ClientConfig.Current.ClientPath, line => Debug.Log("[OpenVCO] auto path: " + line));
            return true;
        }

        internal static bool IsDialogueNpc(Entity e) => e != null && e.Kind == ObjectKind.Npc && e.Int("SelectState") == 23;

        // A world click works even if the optional Find NPC panel is disabled.
        internal void ApproachNpc(Entity npc)
        {
            if (!EnsureNav() || !SceneGate.Shown(_navClient)) return;
            if (_see.DistanceTo(npc) <= NpcFinder.TalkDistance)
            {
                _nav.Stop();
                _navClient.Interact(npc);
                return;
            }
            var (x, z) = npc.PositionAt(GameClient.Now);
            _approachX = x;
            _approachZ = z;
            SeekTo(x, z, npc.Id);
        }

        // where the walk up to a clicked NPC heads: a walking one (a guard patrol) is followed when he moves on
        float _approachX, _approachZ;

        void OnEnable() => WorldController.PlayerOrder += OnPlayerOrder;
        void OnDisable() => WorldController.PlayerOrder -= OnPlayerOrder;
        void OnPlayerOrder() => StopSeek("Auto path cancelled");

        /// <summary>Walks (or sails) to a spot of the current scene along the walk grid.</summary>
        public bool SeekTo(float x, float z, int talkTo = 0)
        {
            if (!EnsureNav()) return false;
            if (!SceneGate.Shown(_navClient)) { Say(SceneGate.WaitText); return false; }
            _seekScene = _see.SceneId;
            _nav.Stop();
            _nav.GoTo(x, z, talkTo != 0 ? NpcFinder.TalkDistance : 1.2f);
            Begin("Auto path to (" + x.ToString("0", CultureInfo.InvariantCulture) + ", " + z.ToString("0", CultureInfo.InvariantCulture) + ")", talkTo);
            return true;
        }

        /// <summary>Travels to another scene (walk-in exits, sailing off and coming ashore) and then to the spot.</summary>
        /// <summary>Travels to an NPC of another scene and talks to it there (found by name on arrival).</summary>
        public bool TravelToNpc(int scene, float x, float z, string name)
        {
            bool ok = TravelTo(scene, x, z);
            if (ok) _talkName = name;
            return ok;
        }

        int _seekScene;

        public bool TravelTo(int scene, float? x, float? z, int talkTo = 0)
        {
            _talkName = null;
            if (!EnsureNav()) return false;
            if (!SceneGate.Shown(_navClient)) { Say(SceneGate.WaitText); return false; }
            _seekScene = 0;
            if (scene == _see.SceneId && x != null && z != null) return SeekTo(x.Value, z.Value, talkTo);
            if (Atlas.Route(_see.SceneId, scene) == null) { Say("No route to " + UiData.SceneName(scene) + " is known."); return false; }
            _nav.Stop();
            _nav.TravelTo(scene, x, z);
            Begin("Auto path to " + UiData.SceneName(scene), talkTo);
            return true;
        }

        void Begin(string what, int talkTo)
        {
            Seeking = true;
            _pendingTalk = 0;
            _talkName = null;
            _talkTo = talkTo;
            _startTime = Time.unscaledTime;
            SetStatus(what);
        }

        public void StopSeek(string why = null)
        {
            _pendingTalk = 0;
            if (!Seeking) return;
            Seeking = false;
            _nav?.Stop();
            SetStatus(why ?? "Auto path stopped");
        }

        void SetStatus(string s)
        {
            PathStatus = s;
            Status?.Invoke(s);
        }

        static void Say(string text) => GameUi.Instance?.Panel<MessageBoxPanel>().Info(text);

        int _pendingTalk, _pendingScene;
        float _talkAt;

        void UpdateSeek()
        {
            if (_pendingTalk != 0 && Time.unscaledTime >= _talkAt)
            {
                // a click on the NPC once the walk has stopped (an Interact sent while still moving was not answered)
                var contact = _navClient?.World.Find(_pendingTalk);
                _pendingTalk = 0;
                // only the NPC of the scene the walk ended in (an id from the scene before is somebody else's, or nobody's)
                if (NetSession.Instance != null && NetSession.Instance.Client == _navClient && IsDialogueNpc(contact) && _see.SceneId == _pendingScene)
                    ApproachNpc(contact);
            }
            if (!Seeking || _nav == null) return;
            if (NetSession.Instance == null || NetSession.Instance.Client != _navClient) { Seeking = false; return; }
            // For a clicked NPC, cancel on a real world or map order (OnPlayerOrder).
            // A mouse press alone might just be the start of a camera orbit.
            bool approaching = _seekScene != 0 && _talkTo != 0;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (!approaching && mouse != null && Time.unscaledTime - _startTime > 0.3f && (mouse.rightButton.wasPressedThisFrame || mouse.leftButton.wasPressedThisFrame) && !VcoUi.PointerOverUi)
            {
                StopSeek("Auto path cancelled");
                return;
            }
            // under fire at sea: the guns answer first, the voyage goes on when the attacker is gone
            if (SeaDefending) return;
            // an in-scene goal ends when the scene changes under it (knocked out and home, a GM move, a door)
            if (_seekScene != 0 && _see.SceneId != _seekScene) { StopSeek("Auto path stopped: you left the scene"); return; }
            // The navigator can snap a blocked destination to a different cell. Only
            // the distance to the live NPC counts, never arrival at that cell alone.
            if (approaching)
            {
                var speaker = _navClient.World.Find(_talkTo);
                if (!IsDialogueNpc(speaker) || !speaker.Visible || speaker.Int("Dead") != 0 || _navClient.World.Self.Int("Dead") != 0)
                { StopSeek("NPC unavailable"); return; }
                if (_see.DistanceTo(speaker) <= NpcFinder.TalkDistance)
                {
                    StopSeek("Arrived");
                    _navClient.Interact(speaker);
                    return;
                }
                // a walking NPC (guard patrol): follow him while he is near, give up when he gets away
                if (_see.DistanceTo(speaker) > 30f) { StopSeek("NPC walked away"); return; }
                var (sx, sz) = speaker.PositionAt(GameClient.Now);
                if ((sx - _approachX) * (sx - _approachX) + (sz - _approachZ) * (sz - _approachZ) > 2.5f * 2.5f)
                {
                    _approachX = sx;
                    _approachZ = sz;
                    _nav.GoTo(sx, sz, NpcFinder.TalkDistance);
                }
            }
            NavStatus st;
            try { st = _nav.Update(); }
            catch (Exception e) { Debug.LogException(e); StopSeek("Auto path failed"); return; }
            var travel = _nav.TravelStatus;
            bool travelling = _nav.Travelling;
            if (!travelling && travel == NavStatus.Failed) { StopSeek("Auto path failed: " + _nav.LastFailure); return; }
            if (travelling) return;
            if (st == NavStatus.Arrived || travel == NavStatus.Arrived)
            {
                if (approaching)
                {
                    StopSeek("NPC out of reach");
                    (GameUi.Instance?.Screen as HudScreen)?.ShowPrompt("You cannot get close enough to talk.");
                    return;
                }
                // a journey to a scene without a spot ends on entering it: drop the in-scene goal left from the scene
                // before (it kept the ship sailing towards the old scene's link coordinates on the high seas)
                if (st != NavStatus.Arrived && st != NavStatus.Idle) _nav.Stop();
                Seeking = false;
                SetStatus("Arrived");
                if (_talkTo == 0 && !string.IsNullOrEmpty(_talkName))
                    foreach (var e in _navClient.World.Npcs) if (string.Equals(e.Name, _talkName, StringComparison.Ordinal)) { _talkTo = e.Id; break; }
                if (_talkTo != 0) { _pendingTalk = _talkTo; _pendingScene = _see.SceneId; _talkAt = Time.unscaledTime + 0.7f; }
                _talkName = null;
                return;
            }
            if (st == NavStatus.Failed) StopSeek("Auto path failed: " + _nav.LastFailure);
        }

        // ---- defence at sea (auto path voyages, auto play's defence) ------------------------------------------------------
        /// <summary>True while the ship fires back at an NPC ship that hit it (the auto path waits meanwhile).</summary>
        public bool SeaDefending { get; private set; }
        int _seaHull = -1, _seaFoe;
        float _seaHitAt = -99f, _nextSeaThink;

        /// <summary>A hull hit at sea while auto path sails: "Turn on fire automatically" at the
        /// nearest hostile ship (the auto fire turns broadside on and fires when a battery bears); when it has sunk or
        /// nothing has hit the ship for 12 s the fire stops and the auto path resumes its route.</summary>
        void UpdateSeaDefence()
        {
            if (Time.unscaledTime < _nextSeaThink) return;
            _nextSeaThink = Time.unscaledTime + 0.5f;
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            var self = c?.World.Self;
            bool atSea = self != null && (self.Kind == ObjectKind.SeaSelf || self.Kind == ObjectKind.OceanSelf);
            if (!atSea || !Seeking)
            {
                if (SeaDefending) EndSeaDefence(c);
                _seaHull = -1;
                return;
            }
            int hull = self.Int("RatioShipHP", 100);
            if (_seaHull >= 0 && hull < _seaHull) _seaHitAt = Time.unscaledTime;
            _seaHull = hull;
            var foe = _seaFoe != 0 ? c.World.Find(_seaFoe) : null;
            bool foeAlive = foe != null && foe.Visible && foe.Int("Dead") == 0 && foe.Int("RatioHP", 100) > 0;
            if (SeaDefending)
            {
                if (!foeAlive || Time.unscaledTime - _seaHitAt > 12f) EndSeaDefence(c);
                return;
            }
            if (Time.unscaledTime - _seaHitAt > 2f) return;
            var p = self.PositionAt(GameClient.Now);
            Entity best = null;
            float bd = 260f * 260f;
            foreach (var e in c.World.Entities.Values)
            {
                if ((e.Kind != ObjectKind.SeaNpc && e.Kind != ObjectKind.OceanNpc) || OpenVCO.World.StormCloud.Is(e) || !e.Visible || e.Int("Dead") != 0 || e.Int("RatioHP", 100) <= 0) continue;
                var q = e.PositionAt(GameClient.Now);
                float d = (q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z);
                if (d < bd) { bd = d; best = e; }
            }
            if (best == null) return;
            _seaFoe = best.Id;
            SeaDefending = true;
            WorldController.Instance?.SetAutoFire(true, best.Id);
            SetStatus("Under fire: firing back at " + (string.IsNullOrEmpty(best.Name) ? "the attacker" : best.Name));
        }

        void EndSeaDefence(GameClient c)
        {
            SeaDefending = false;
            _seaFoe = 0;
            if (WorldController.AutoFire) WorldController.Instance?.SetAutoFire(false, 0);
            if (Seeking)
            {
                SetStatus("Back on course");
                _nav?.Resume();
            }
        }

        void Update()
        {
            // a scene change: the auto path (and the NPC talk at its end) waits under the loading picture and goes on only
            // once the new scene is shown, planned on that scene; the pending talk's 0.7 s run from then
            if (!SceneGate.Shown())
            {
                if (_pendingTalk != 0) _talkAt = Time.unscaledTime + 0.7f;
                return;
            }
            UpdateSeaDefence();
            UpdateSeek();
        }
    }

    /// <summary>dlgFindBooth: FindSellItem / FindBuyItem &lt;goods&gt; with paging (FindSellItemPrev/Next ...), the server's
    /// result items (StallPlayerName, AmountStall, ShowPrice, StallPlayerPosX/Z) in the seven rows; a click on a row
    /// autotracks to the stall (CTEXT_002 "Click on an item to autotrack a stall").
    /// [RE: UILogic_Main 0.70] btnSellFind / btnBuyFind send the word with whatever the name box holds (no empty check; the
    /// server lists every open stall for an empty name); Find, Previous and Next share a 3 s interval (0x188 = 3000 ms,
    /// refused with the chat-interval text); a row shows Amount - AmountStall (what is still for sale / still wanted), the
    /// price and the owner; a click seeks to StallPlayerPosX/Z in this scene (event 0x463 to DSceneMan). OpenVCO also
    /// travels to a stall in another scene of the city (StallPlayerScene [server]).</summary>
    public sealed class FindBoothPanel : UiPanel, IFeedPanel
    {
        const float SearchInterval = 3f;
        int _mode; // 1 sale enquiry, 2 purchase enquiry
        float _lastSearch = -100f;
        readonly List<Dictionary<string, object>> _rows = new List<Dictionary<string, object>>();
        readonly Image[] _icons = new Image[7], _cannotUse = new Image[7];

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgFindBooth");
            if (w == null) return null;
            w.On("btnQuit", () => w.RequestClose());
            w.On("btnSellFind", () => Find(w, 1));
            w.On("btnBuyFind", () => Find(w, 2));
            w.On("btnPrevious", () => { if (_mode != 0 && Throttle()) Feeds.Send(_mode == 1 ? "FindSellItemPrev" : "FindBuyItemPrev"); });
            w.On("btnNext", () => { if (_mode != 0 && Throttle()) Feeds.Send(_mode == 1 ? "FindSellItemNext" : "FindBuyItemNext"); });
            for (int i = 0; i < 7; i++)
            {
                int row = i;
                var price = w.Find("lblPrice" + (i + 1));
                float y = price != null ? -price.anchoredPosition.y : 130 + 45 * i;
                var hit = UiKit.Node(w.transform, "row" + i, 40, y - 12, 380, 40);
                var img = UiKit.Paint(hit.gameObject, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
                var b = hit.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                b.onClick.AddListener(() => Track(row));
                _icons[i] = UiKit.Image(hit, "icon", 4, -2, 34, 34, UiStyle.White, Color.white);
                _icons[i].raycastTarget = false;
                _icons[i].enabled = false;
            }
            Ui.Items += v => { if (IsOpen && IsResultView(v)) Refresh(); };
            return w;
        }

        void Find(VcoWindow w, int mode)
        {
            string name = Feeds.Input(w, "inGoodsName").Trim();
            if (!Throttle()) return;
            _mode = mode;
            Feeds.Send((mode == 1 ? "FindSellItem " : "FindBuyItem ") + name.Replace(' ', '\u0003'));
        }

        /// <summary>The original's 3 s interval between searches / pages (dlgFindBooth 0x188 = 3000 ms).</summary>
        bool Throttle()
        {
            float now = Time.unscaledTime;
            float left = SearchInterval - (now - _lastSearch);
            if (left > 0f)
            {
                Say("Searches can be sent at intervals of " + SearchInterval.ToString("0", CultureInfo.InvariantCulture) + " seconds. You should wait for "
                    + Mathf.CeilToInt(left).ToString(CultureInfo.InvariantCulture) + " seconds.");
                return false;
            }
            _lastSearch = now;
            return true;
        }

        void Say(string s) => (Ui.Screen as HudScreen)?.AddLine("<color=#ffff00>[Prompt]" + s.Replace('<', '(').Replace('>', ')') + "</color>");

        static bool IsResultView(ItemView v)
        {
            // view 33 (the window's gridGoods binding): an empty answer clears the rows too
            if (v.Id == 33) return true;
            foreach (var kv in v.Items) return kv.Value.ContainsKey("StallPlayerName");
            return v.Properties.ContainsKey("FindBooth");
        }

        public override void Refresh()
        {
            var w = Window;
            var c = Client;
            if (w == null || c == null) return;
            _rows.Clear();
            foreach (var v in c.World.Views.Values)
            {
                bool result = false;
                foreach (var kv in v.Items) { result = kv.Value.ContainsKey("StallPlayerName"); break; }
                if (!result) continue;
                var keys = new List<int>(v.Items.Keys);
                keys.Sort();
                foreach (int k in keys) _rows.Add(v.Items[k]);
            }
            for (int i = 0; i < 7; i++)
            {
                var it = i < _rows.Count ? _rows[i] : null;
                w.SetText("lblPrice" + (i + 1), it == null ? "" : UiText.Money(UiText.Int(it, "ShowPrice")));
                w.SetText("lblAmount" + (i + 1), it == null ? "" : Math.Max(0, UiText.Int(it, "Amount") - UiText.Int(it, "AmountStall")).ToString(CultureInfo.InvariantCulture));
                w.SetText("lblName" + (i + 1), it == null ? "" : Feeds.Text(UiText.Str(it, "StallPlayerName")));
                if (_icons[i] != null)
                {
                    var s = it != null ? UiData.ItemIcon(it) : null;
                    _icons[i].sprite = s;
                    _icons[i].enabled = s != null;
                    SlotUnlocks.Badge(_icons[i].transform, ref _cannotUse[i], it);
                    if (it != null) UiTooltip.AttachIfNone(_icons[i].transform.parent as RectTransform, () => i < _rows.Count ? (SlotUnlocks.Of(_rows[i]) != null ? UiText.ItemTooltip(_rows[i]) : UiText.ItemName(_rows[i])) : "");
                }
            }
        }

        /// <summary>The server sends the stall position as U32 (negative coordinates wrap).</summary>
        static int Signed(Dictionary<string, object> it, string key)
        {
            if (!it.TryGetValue(key, out var v) || v == null) return 0;
            try { return unchecked((int)Convert.ToInt64(v, CultureInfo.InvariantCulture)); }
            catch (Exception) { return 0; }
        }

        void Track(int row)
        {
            if (row >= _rows.Count) return;
            var it = _rows[row];
            float x = Signed(it, "StallPlayerPosX"), z = Signed(it, "StallPlayerPosZ");
            int scene = UiText.Int(it, "StallPlayerScene");
            var c = Client;
            if (c == null) return;
            string owner = Feeds.Text(UiText.Str(it, "StallPlayerName"));
            Say("Autotrack: walking to " + owner + "'s stall" + (scene != 0 && scene != c.World.SceneId ? " (" + UiData.SceneName(scene) + ")" : "") + ".");
            if (scene != 0 && scene != c.World.SceneId) AutoPilot.Instance.TravelTo(scene, x, z);
            else AutoPilot.Instance.SeekTo(x, z);
        }
    }
}

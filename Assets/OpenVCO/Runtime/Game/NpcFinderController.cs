using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Net;
using OpenVCO.Protocol;
using OpenVCO.UI;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// "Find NPC" (OpenVCO feature, not in the original): on land the player picks any NPC of the current city group (the
    /// city, its port, suburbs and interiors; the server's NPC data, no discovery needed) and walks there over the playerbot
    /// route-finder (OpenVCO.Bots NpcFinder: walk grid inside a scene, walk-in exits and doors between scenes); next to him
    /// the dialogue opens by itself (option: only walk). Any hit or monster swing, a world click of the player's own, a
    /// failed scene change, death or going to sea stops it at once and it stays stopped until the player presses Resume
    /// (or Cancel). Control Panel GAME FUNCTIONS "Find NPC" (openvco.json FindNpc, default on) hides it.
    /// HUD: <see cref="HudScreen"/> button + status line; picker: <see cref="FindNpcPanel"/>; hotkey Ctrl+J; the scene
    /// map (Ctrl+M) starts it from a click on an NPC mark.
    /// </summary>
    public sealed class NpcFinderController : MonoBehaviour
    {
        static NpcFinderController _instance;
        public static NpcFinderController Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("OpenVCO NpcFinder");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<NpcFinderController>();
                return _instance;
            }
        }

        public const int RecentMax = 6;

        GameClient _client;
        BotPerception _see;
        Navigator _nav;
        NpcFinder _finder;
        float _arrivedUntil;
        string _lastNote = "";

        public NpcFinder Finder => EnsureFinder() ? _finder : null;
        public static event Action Changed;

        static ClientConfig Cfg => ClientConfig.Current;
        public static bool OptionOn => Cfg.FindNpc;
        static WorldAtlas Atlas => AutoPilot.Instance.Atlas;

        /// <summary>On foot in a land scene (city, port, suburb, interior, island; not at sea, not knocked out).</summary>
        public static bool OnLand(GameClient c)
        {
            if (c == null || !c.World.InScene || c.World.SceneId == 0) return false;
            var self = c.World.Self;
            if (self.Kind == ObjectKind.SeaSelf || self.Kind == ObjectKind.OceanSelf || self.Int("Dead") != 0) return false;
            return Atlas.Scenes.Count == 0 || NpcDirectory.IsLandScene(Atlas, c.World.SceneId);
        }

        bool EnsureFinder()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null) return false;
            if (_finder != null && _client == c) return true;
            if (_finder != null) { _finder.Changed -= OnFinderChanged; _finder.Dispose(); }
            _client = c;
            _see = new BotPerception(c, Atlas, () => GameClient.Now);
            _nav = new Navigator(c, _see, Cfg.ClientPath, line => Debug.Log("[OpenVCO] find npc: " + line));
            _finder = new NpcFinder(c, _see, _nav, line => Debug.Log("[OpenVCO] find npc: " + line));
            _finder.Changed += OnFinderChanged;
            return true;
        }

        // ---- the city group's NPCs -------------------------------------------------------------------------------------

        static HashSet<int> TableIds(GameClient c, string table)
        {
            var ids = new HashSet<int>();
            var t = c?.World.Table(table);
            if (t == null) return ids;
            foreach (var row in t.Rows)
            {
                if (row == null || row.Length == 0) continue;
                try { ids.Add(Convert.ToInt32(row[0], CultureInfo.InvariantCulture)); }
                catch (Exception) { }
            }
            return ids;
        }

        /// <summary>Every NPC of the current city group, grouped by service (atlas); without server data, the NPCs in sight.</summary>
        public List<NpcListing> Listings()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            var list = new List<NpcListing>();
            if (c == null || !c.World.InScene) return list;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            int scene = c.World.SceneId;
            if (Atlas.Npcs.Count > 0)
                list = NpcDirectory.Build(Atlas, scene, x, z, TableIds(c, "Task_Accepted"), TableIds(c, "Task_Completed"));
            if (list.Count == 0)
            {
                // no server data folder (remote server): the NPCs of this scene the client sees
                foreach (var e in c.World.Npcs)
                {
                    if (!e.Visible || string.IsNullOrEmpty(e.Name)) continue;
                    var (ex, ez) = e.PositionAt(GameClient.Now);
                    var npc = new AtlasNpc { Id = e.Id, Scene = scene, Name = e.Name, X = ex, Z = ez };
                    var (group, service) = NpcDirectory.Classify(npc);
                    list.Add(new NpcListing
                    {
                        Npc = npc, Group = group, Service = service, SceneName = UiData.SceneName(scene),
                        Distance = Mathf.Sqrt((ex - x) * (ex - x) + (ez - z) * (ez - z)),
                    });
                }
                list.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group) : a.Distance.CompareTo(b.Distance));
            }
            foreach (var n in list) n.SceneName = UiData.SceneName(n.Scene);
            return list;
        }

        /// <summary>Walk distance from the player now (atlas route; straight line in the same scene).</summary>
        public float DistanceTo(NpcListing n)
        {
            var c = _client ?? (NetSession.Instance != null ? NetSession.Instance.Client : null);
            if (c == null || n == null) return -1f;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            if (c.World.SceneId == n.Scene)
            {
                foreach (var e in c.World.Npcs)
                    if (e.Id == n.Id) { var (ex, ez) = e.PositionAt(GameClient.Now); return Mathf.Sqrt((ex - x) * (ex - x) + (ez - z) * (ez - z)); }
            }
            return NpcDirectory.WalkDistance(Atlas, c.World.SceneId, x, z, n.Scene, n.X, n.Z);
        }

        public NpcListing ByName(string text, List<NpcListing> from = null)
        {
            from ??= Listings();
            foreach (var n in from) if (string.Equals(n.Name, text, StringComparison.OrdinalIgnoreCase)) return n;
            foreach (var n in from) if (n.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || n.Service.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return n;
            return null;
        }

        public NpcListing ById(int id, List<NpcListing> from = null)
        {
            from ??= Listings();
            foreach (var n in from) if (n.Id == id) return n;
            return null;
        }

        /// <summary>Recent picks of this city group (openvco.json FindNpcRecent: NPC ids, newest first).</summary>
        public List<NpcListing> Recent(List<NpcListing> from)
        {
            var list = new List<NpcListing>();
            foreach (int id in Cfg.FindNpcRecent ?? new int[0])
            {
                var n = ById(id, from);
                if (n != null && !list.Contains(n)) list.Add(n);
            }
            return list;
        }

        void Remember(NpcListing n)
        {
            var list = new List<int> { n.Id };
            foreach (int d in Cfg.FindNpcRecent ?? new int[0]) if (d != n.Id && list.Count < RecentMax * 4) list.Add(d);
            Cfg.FindNpcRecent = list.ToArray();
            Cfg.Save();
        }

        // ---- actions ---------------------------------------------------------------------------------------------------

        /// <summary>Starts a walk to the NPC (named so Unity does not take it for the Start message).</summary>
        public bool Walk(NpcListing n, bool? talk = null)
        {
            if (n == null || !EnsureFinder()) return false;
            if (!OptionOn) return false;
            if (!OnLand(_client)) { Note("Find NPC works only on land."); return false; }
            AutoPilot.Instance.StopSeek();
            bool open = talk ?? Cfg.FindNpcTalk;
            if (!_finder.Start(n, open)) { Note(_finder.Reason); return false; }
            Remember(n);
            Note(_finder.Reason);
            return true;
        }

        /// <summary>The scene map: a click on an NPC mark (an entity of this scene).</summary>
        public bool StartForEntity(Entity e)
        {
            if (e == null || !OptionOn) return false;
            var list = Listings();
            var n = ById(e.Id, list);
            if (n == null)
            {
                var (ex, ez) = e.PositionAt(GameClient.Now);
                var npc = new AtlasNpc { Id = e.Id, Scene = _client?.World.SceneId ?? 0, Name = e.Name ?? "", X = ex, Z = ez };
                var (group, service) = NpcDirectory.Classify(npc);
                n = new NpcListing { Npc = npc, Group = group, Service = service, SceneName = UiData.SceneName(npc.Scene), Distance = 0f };
            }
            return Walk(n);
        }

        public bool Resume()
        {
            if (!EnsureFinder() || !_finder.CanResume) return false;
            AutoPilot.Instance.StopSeek();
            if (!_finder.Resume()) { Note(_finder.Reason); return false; }
            return true;
        }

        public void Cancel()
        {
            if (_finder != null && (_finder.Busy || _finder.State == FindNpcState.Stopped)) _finder.Cancel();
        }

        /// <summary>The script banner's Pause: the walk stops and waits for Resume (Play), as after the player's own move.</summary>
        public void Pause()
        {
            if (_finder != null && _finder.Busy) _finder.Interrupt(FindNpcStop.Manual, "Find NPC paused.");
        }

        /// <summary>The HUD button / Ctrl+J: picker on land, Cancel while walking, Resume after a stop.</summary>
        public void Primary()
        {
            if (!OptionOn || !EnsureFinder()) return;
            if (_finder.Busy) { Cancel(); return; }
            if (_finder.CanResume && OnLand(_client)) { Resume(); return; }
            if (OnLand(_client)) GameUi.Instance?.Panel<FindNpcPanel>().Toggle();
        }

        /// <summary>A move / select order of the player's own (WorldController): the player takes over.</summary>
        void OnPlayerOrder()
        {
            if (_finder != null && _finder.Busy) _finder.Interrupt(FindNpcStop.Manual, "You moved: Find NPC paused.");
        }

        void OnEnable() => WorldController.PlayerOrder += OnPlayerOrder;
        void OnDisable() => WorldController.PlayerOrder -= OnPlayerOrder;

        // ---- status ----------------------------------------------------------------------------------------------------

        public bool Walking => _finder != null && _finder.Busy;
        public bool Stopped => _finder != null && _finder.CanResume;

        /// <summary>The HUD status line (empty when there is nothing to say).</summary>
        public string StatusLine
        {
            get
            {
                if (_finder == null) return "";
                switch (_finder.State)
                {
                    case FindNpcState.Walking:
                    {
                        var t = _finder.Target;
                        float d = DistanceTo(t);
                        bool here = _client != null && _client.World.SceneId == t.Scene;
                        return "Find NPC: " + t.Name + (here ? "" : " (" + t.SceneName + ")") + (d >= 0 ? "  " + NpcDirectory.Metres(d) : "") + "  - click to cancel";
                    }
                    case FindNpcState.Talking:
                        return _finder.Reason;
                    case FindNpcState.Stopped:
                        return _finder.Reason + "  (Resume / Cancel)";
                    case FindNpcState.Arrived:
                        return Time.unscaledTime < _arrivedUntil ? _finder.Reason : "";
                    default:
                        return "";
                }
            }
        }

        void OnFinderChanged(NpcFinder f)
        {
            switch (f.State)
            {
                case FindNpcState.Stopped:
                    Note(f.Reason);
                    break;
                case FindNpcState.Arrived:
                    _arrivedUntil = Time.unscaledTime + 8f;
                    Note(f.Reason);
                    break;
                case FindNpcState.Idle when f.StopKind == FindNpcStop.Cancelled:
                    Note(f.Reason);
                    break;
            }
            Changed?.Invoke();
        }

        void Note(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _lastNote = text;
            var hud = GameUi.Instance != null ? GameUi.Instance.Screen as HudScreen : null;
            if (hud == null) return;
            hud.ShowPrompt(text, 4f);
            hud.AddLine("<color=#ffff00>[Find NPC] " + text.Replace('<', '(').Replace('>', ')') + "</color>");
        }

        public string LastNote => _lastNote;

        void Update()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null)
            {
                if (_finder != null) { _finder.Changed -= OnFinderChanged; _finder.Dispose(); _finder = null; _client = null; }
                return;
            }
            if (_finder == null && !c.World.InScene) return;
            if (!EnsureFinder()) return;
            if (!OptionOn && (_finder.Busy || _finder.State == FindNpcState.Stopped)) _finder.Cancel("Find NPC switched off.");
            // knocked out and woken in the home port, sailed off, a GM move: a stopped walk to another city's NPC ends
            if (_finder.State == FindNpcState.Stopped && _finder.Target != null && c.World.InScene && c.World.SceneId != 0
                && WorldAtlas.PortOf(c.World.SceneId) != WorldAtlas.PortOf(_finder.Target.Scene) && OnLand(c))
                _finder.Cancel("Find NPC ended: you are no longer in " + PlaceOf(_finder.Target.Scene) + ".");
            try { _finder.Update(); }
            catch (Exception e) { Debug.LogException(e); _finder.Interrupt(FindNpcStop.Failed, "Find NPC failed: " + e.Message); }
        }

        static string PlaceOf(int scene) => Atlas.Scenes.TryGetValue(scene, out var s) && s.Place.Length > 0 ? s.Place : UiData.SceneName(scene);

        /// <summary>QA (AgentBridge "findnpc"): one line of state.</summary>
        public string Describe()
        {
            if (!EnsureFinder()) return "no client";
            var f = _finder;
            var t = f.Target;
            return "state " + f.State + " stop " + f.StopKind + " canResume " + f.CanResume + " talk " + f.Talk + " dialogue " + f.DialogueOpened
                + " target " + (t != null ? t.Name + " #" + t.Id + " " + t.Scene : "-") + " scene " + _client.World.SceneId + " onLand " + OnLand(_client)
                + " option " + OptionOn + " moves " + _nav.MovesIssued + " links " + _nav.LinksTaken
                + "\nreason '" + f.Reason + "'\nstatus '" + StatusLine + "'";
        }
    }
}

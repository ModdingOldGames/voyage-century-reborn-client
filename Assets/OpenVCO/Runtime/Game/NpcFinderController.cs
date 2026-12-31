using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        Navigator _journey;
        int _contactId, _contactScene;
        float _destinationX, _destinationZ;
        public bool JourneyPaused { get; private set; }
        public string JourneyTarget { get; private set; }

        [Serializable]
        public sealed class SpawnPoint { public int Id, Scene; public string Name; public float X, Z; public bool Encounter; }

        SpawnPoint _site;
        bool _approachingSite;

        SpawnPoint[] _hunt;
        SpawnPoint _home;
        int _plannedFrom;

        // Compare positions in their own scene's coordinate system. Once we
        // enter the destination, score the final leg again from the real landing
        // point using the same walk grid the navigator will follow.
        SpawnPoint NearestSpawn(SpawnPoint[] homes)
        {
            var (sx, sz) = _see.Position;
            int scene = _see.SceneId;
            SpawnPoint nearest = null;
            float best = float.PositiveInfinity;
            float Distance(float x, float z, float tx, float tz) => Mathf.Sqrt((tx-x)*(tx-x) + (tz-z)*(tz-z));
            var local = homes.Where(h => h.Scene == scene).OrderBy(h => Distance(sx, sz, h.X, h.Z));
            foreach (var h in local)
            {
                var grid = _nav.Grid;
                if (grid == null) return h;
                var point = grid.NearestWalkable(h.X, h.Z);
                if (!point.HasValue) continue;
                var (tx, tz) = point.Value;
                if (Distance(sx, sz, tx, tz) >= best) continue;
                var path = grid.FindPath(sx, sz, tx, tz);
                if (path == null) continue;
                float length = 0, x = sx, z = sz;
                foreach (var step in path)
                {
                    length += Distance(x, z, step.X, step.Z);
                    x = step.X; z = step.Z;
                }
                if (length >= best) continue;
                best = length;
                nearest = new SpawnPoint { Id = h.Id, Name = h.Name, Scene = scene, X = tx, Z = tz, Encounter = h.Encounter };
            }
            if (nearest != null) return nearest;
            foreach (var group in homes.Where(h => h.Scene != scene).GroupBy(h => h.Scene))
            {
                var route = Atlas.Route(scene, group.Key);
                if (route == null) continue;
                float legs = 0, x = sx, z = sz;
                foreach (var step in route)
                {
                    var exit = step.Link;
                    if (exit == null) continue;
                    legs += Distance(x, z, exit.X, exit.Z);
                    x = exit.TargetX; z = exit.TargetZ;
                }
                foreach (var h in group)
                {
                    float distance = legs + Distance(x, z, h.X, h.Z);
                    if (distance < best) { nearest = h; best = distance; }
                }
            }
            return nearest;
        }

        public bool TravelToHunt(string name, SpawnPoint[] homes)
        {
            if (!EnsureFinder() || !_client.World.InScene || _client.World.Self.Int("Dead") != 0) return false;
            if (homes == null || homes.Length == 0) { Note(Say("No known spawn for {0} is available.", name)); return false; }
            var target = NearestSpawn(homes);
            if (target == null) { Note(Say("No accessible spawn for {0} from here.", name)); return false; }
            if (!TravelToContact(0, name, target.Scene, target.X, target.Z)) return false;
            _hunt = homes;
            _home = target;
            _plannedFrom = _see.SceneId;
            return true;
        }

        public bool TravelToAuthenticator(SpawnPoint[] agents)
        {
            if (!EnsureFinder() || !_client.World.InScene || _client.World.Self.Int("Dead") != 0) return false;
            var target = agents == null ? null : NearestSpawn(agents);
            if (target == null) { Note("No reachable findings authenticator from here."); return false; }
            return TravelToContact(target.Id, target.Name, target.Scene, target.X, target.Z);
        }

        public bool TravelToDiscovery(SpawnPoint site)
        {
            if (site.Scene == 0) { Note(Say("No navigable water near {0}.", site.Name)); return false; }
            if (!BeginJourney(0, site.Name, site.Scene)) return false;
            _site = site;
            _approachingSite = false;
            // Navigate the scene links first. The ordinary travel endpoint is
            // pushed clear of exits, which can move a coastal glint well inland.
            _journey.TravelTo(site.Scene);
            return true;
        }

        // A log link can cross ports. Use the same walk, Docker dialogue, sea lane
        // and explicit entrance interactions as the active playerbot.
        public bool TravelToContact(int id, string name, int scene, float x, float z)
        {
            if (!BeginJourney(id, name, scene)) return false;
            _destinationX = x;
            _destinationZ = z;
            _journey.TravelTo(scene, x, z);
            return true;
        }

        bool BeginJourney(int id, string name, int scene)
        {
            if (!EnsureFinder() || !_client.World.InScene || _client.World.Self.Int("Dead") != 0) return false;
            if (!SceneGate.Shown(_client)) { Note(SceneGate.WaitText); return false; }
            if (Atlas.Route(_client.World.SceneId, scene) == null && _client.World.SceneId != scene)
            {
                Note(Say("No route to {0} from here.", name));
                return false;
            }
            Cancel();
            AutoNavigator.Instance.Cancel();
            AutoPilot.Instance.StopSeek();
            if (Captain.Instance.Running) Captain.Instance.Stop("Following a task.");
            WorldController.Instance?.HideMoveMarker();
            _hunt = null;
            _contactId = id;
            _contactScene = scene;
            JourneyTarget = name;
            _journey = new Navigator(_client, _see, Cfg.ClientPath, line => Debug.Log("[Voyage Log] " + line));
            Note(Say("Travelling to {0} in {1}.", name, UiData.SceneName(scene)));
            return true;
        }

        public void ToggleJourneyPause()
        {
            if (_journey == null || !_client.World.InScene) return;
            JourneyPaused = !JourneyPaused;
            if (JourneyPaused) _journey.Stop();
            else if (_site != null)
            {
                _approachingSite = false;
                _journey.TravelTo(_site.Scene);
            }
            else _journey.TravelTo(_contactScene, _destinationX, _destinationZ);
        }

        public void StopJourney()
        {
            JourneyPaused = false;
            _hunt = null;
            _site = null;
            _journey?.Stop();
            _journey = null;
            JourneyTarget = null;
        }

        void TickJourney()
        {
            if (_journey == null || !_client.World.InScene) return;
            if (_client.World.Self.Int("Dead") != 0 || Captain.Instance.Running || AutoNavigator.Instance.Sailing) { StopJourney(); return; }
            if (JourneyPaused) return;
            // a fight on the high seas is fought on the open sea, a scene of its own (19xxxxx): nothing to travel on from
            if (_see.SceneId / 100000 == 19 && _contactScene / 100000 != 19)
            {
                Note(Say("A sea battle has begun. The route to {0} stops here.", JourneyTarget));
                StopJourney();
                return;
            }
            if (_hunt != null && _plannedFrom != _contactScene && _see.SceneId == _contactScene)
            {
                _plannedFrom = _contactScene;
                var local = NearestSpawn(_hunt.Where(h => h.Scene == _contactScene).ToArray());
                if (local == null) { Note(Say("No accessible spawn for {0} here.", JourneyTarget)); StopJourney(); return; }
                _home = local;
                _destinationX = local.X;
                _destinationZ = local.Z;
                _journey.TravelTo(local.Scene, local.X, local.Z);
            }
            var move = _journey.Update();
            var status = _site != null && _approachingSite ? move : _journey.TravelStatus;
            if (status == NavStatus.Failed)
            {
                Note(Say("Route interrupted. {0}", _journey.LastFailure));
                StopJourney();
            }
            else if (status == NavStatus.Arrived)
            {
                if (_site != null)
                {
                    if (_see.SceneId != _site.Scene) { StopJourney(); return; }
                    if (!_approachingSite)
                    {
                        _approachingSite = true;
                        _journey.GoTo(_site.X, _site.Z, 2f);
                        return;
                    }
                    Note(Say("Reached {0}. Use Exploration to send sailors ashore.", _site.Name));
                    StopJourney();
                    return;
                }
                if (_hunt != null)
                {
                    Note(Say(_home.Encounter ? "Search these waters for {0}. Encounters are random." : "Reached this place: {0}.", JourneyTarget));
                    StopJourney();
                    return;
                }
                string reached = JourneyTarget;
                var npc = _contactScene == _client.World.SceneId ? ContactHere(reached) : null;
                StopJourney();
                // someone beside a gate: the way ends a few steps short of him, clear of the exit
                if (npc != null && _see.DistanceTo(npc) <= 12) AutoPilot.Instance.ApproachNpc(npc);
                // a place (Codex "Go there" to a port, suburb or battlefield entrance) has no contact to greet
                else if (_contactId == 0) Note(Say("Reached this place: {0}.", reached));
                else Note("The contact is unavailable at this location.");
            }
        }
        /// <summary>The journey's contact among the NPCs the server shows in this scene (the entity list is the loaded
        /// scene's: EnterScene clears it): his id when that NPC carries his name, else the nearest NPC of that name (an id
        /// from older content data can belong to somebody else), else the id as before.</summary>
        Entity ContactHere(string name)
        {
            bool Same(Entity e) => string.IsNullOrEmpty(name) || string.IsNullOrEmpty(e.Name)
                || string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
            _client.World.Entities.TryGetValue(_contactId, out var byId);
            if (_contactId == 0 || byId != null && !AutoPilot.IsDialogueNpc(byId)) byId = null;
            if (byId != null && byId.Visible && Same(byId)) return byId;
            Entity byName = null;
            if (!string.IsNullOrEmpty(name))
                foreach (var e in _client.World.Npcs)
                    if (AutoPilot.IsDialogueNpc(e) && e.Visible && Same(e) && (byName == null || _see.DistanceTo(e) < _see.DistanceTo(byName))) byName = e;
            return byName ?? byId;
        }

        float _arrivedUntil;
        string _lastNote = "";
        float _notedAt = float.NegativeInfinity;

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
            _journey = null;
            JourneyTarget = null;
            JourneyPaused = false;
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
            // where the server shows the group's NPCs (Npc_Places): the client's data folder may be older than the server's
            var places = NpcPlaces.From(c);
            if (Atlas.Npcs.Count > 0 || places != null)
                // the quest marks are the server's (Quest_Offers: what the dialogue offers now, what is ready to hand in)
                list = NpcDirectory.Build(Atlas, scene, x, z, TableIds(c, "Task_Accepted"), QuestMarks.From(c), places);
            if (list.Count == 0)
            {
                // no server data folder (remote server): the NPCs of this scene the client sees
                foreach (var e in c.World.Npcs)
                {
                    if (!e.Visible || string.IsNullOrEmpty(e.Name)) continue;
                    var (ex, ez) = e.PositionAt(GameClient.Now);
                    var npc = new AtlasNpc { Id = e.Id, Scene = scene, Name = e.Name, PersonalName = e.PersonalName, Title = e.NpcTitle, X = ex, Z = ez };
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

        /// <summary>Changes when the server's quest marks change (a task taken, handed in, a level gained ...).</summary>
        public static int QuestMarksVersion(GameClient c) => c == null ? 0 : QuestMarks.Signature(c.World.Table(QuestMarks.Table));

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
            // his personal name ("Nico") or "Nico, Skill Tutor" (docs/npc-names.md)
            foreach (var n in from) if (!string.IsNullOrEmpty(n.Npc.PersonalName) && (string.Equals(n.Shown, text, StringComparison.OrdinalIgnoreCase) || string.Equals(n.Label, text, StringComparison.OrdinalIgnoreCase))) return n;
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
            if (!SceneGate.Shown(_client)) { Note(SceneGate.WaitText); return false; }
            if (!OnLand(_client)) { Note("Find NPC works only on land."); return false; }
            AutoPilot.Instance.StopSeek();
            StopJourney();
            bool open = talk ?? Cfg.FindNpcTalk;
            if (!_finder.Start(n, open)) { Note(_finder.Reason); return false; }
            WorldController.Instance?.HideMoveMarker();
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
                var npc = new AtlasNpc { Id = e.Id, Scene = _client?.World.SceneId ?? 0, Name = e.Name ?? "", PersonalName = e.PersonalName, Title = e.NpcTitle, X = ex, Z = ez };
                var (group, service) = NpcDirectory.Classify(npc);
                n = new NpcListing { Npc = npc, Group = group, Service = service, SceneName = UiData.SceneName(npc.Scene), Distance = 0f };
            }
            return Walk(n);
        }

        public bool Resume()
        {
            if (!EnsureFinder() || !_finder.CanResume) return false;
            if (!SceneGate.Shown(_client)) { Note(SceneGate.WaitText); return false; }
            AutoPilot.Instance.StopSeek();
            StopJourney();
            if (!_finder.Resume()) { Note(_finder.Reason); return false; }
            WorldController.Instance?.HideMoveMarker();
            return true;
        }

        public void Cancel()
        {
            StopJourney();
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
            StopJourney();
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
                        return Say("Find NPC: {0}  - click to cancel", Core.Loc.Tr(t.Name) + (here ? "" : " (" + Core.Loc.Tr(t.SceneName) + ")") + (d >= 0 ? "  " + NpcDirectory.Metres(d) : ""));
                    }
                    case FindNpcState.Talking:
                        return _finder.Reason;
                    case FindNpcState.Stopped:
                        return Say("{0}  (Resume / Cancel)", _finder.Reason);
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

        /// <summary>A whole sentence in the player's language (Auto Navigate uses it too); what goes into it (a place, a creature, a contact) is translated by itself.</summary>
        internal static string Say(string sentence, params string[] of) => string.Format(Core.Loc.Tr(sentence), Array.ConvertAll(of, name => (object)Core.Loc.Tr(name ?? "")));

        void Note(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            // the same link clicked again and again: the prompt says it each time, the chat once a minute
            bool again = text == _lastNote && Time.unscaledTime - _notedAt < 60f;
            _lastNote = text;
            // the chat line carries its own mark in front, with which no table knows the sentence: translated before it is put together
            text = Core.Loc.Tr(text);
            var hud = GameUi.Instance != null ? GameUi.Instance.Screen as HudScreen : null;
            if (hud == null) return;
            hud.ShowPrompt(text, 4f);
            if (again) return;
            _notedAt = Time.unscaledTime;
            hud.AddLine("<color=#ffff00>[" + Core.Loc.Tr("Find NPC") + "] " + text.Replace('<', '(').Replace('>', ')') + "</color>");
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
            // a scene change: the walk (and the dialogue at its end) waits under the loading picture and goes on only once
            // the new scene is shown, planned on that scene (the server switched GameClient.World to it long before)
            if (!SceneGate.Shown(c)) return;
            try { _finder.Update(); TickJourney(); }
            catch (Exception e) { StopJourney(); Debug.LogException(e); _finder.Interrupt(FindNpcStop.Failed, "Find NPC failed: " + e.Message); }
        }

        static string PlaceOf(int scene) => Atlas.Scenes.TryGetValue(scene, out var s) && s.Place.Length > 0 ? s.Place : UiData.SceneName(scene);

        /// <summary>QA (AgentBridge "findnpc"): one line of state.</summary>
        public string Describe()
        {
            if (!EnsureFinder()) return "no client";
            var f = _finder;
            var t = f.Target;
            if (_journey != null) return (JourneyPaused ? "paused en route to " : "travelling to ") + JourneyTarget + (_site != null ? FormattableString.Invariant($" at {_site.Scene} {_site.X},{_site.Z}") : _hunt != null ? FormattableString.Invariant($" at {_home.Scene} {_home.X},{_home.Z}") : " #" + _contactId) + " scene " + _client.World.SceneId + " links " + _journey.LinksTaken;
            return "state " + f.State + " stop " + f.StopKind + " canResume " + f.CanResume + " talk " + f.Talk + " dialogue " + f.DialogueOpened
                + " target " + (t != null ? t.Name + " #" + t.Id + " " + t.Scene : "-") + " scene " + _client.World.SceneId + " onLand " + OnLand(_client)
                + " option " + OptionOn + " moves " + _nav.MovesIssued + " links " + _nav.LinksTaken
                + "\nreason '" + f.Reason + "'\nstatus '" + StatusLine + "'";
        }
    }
}

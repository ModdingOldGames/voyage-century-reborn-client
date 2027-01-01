using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// "Auto Navigate" (OpenVCO feature, not in the original): on the high seas the player picks a port and the ship sails
    /// there over the playerbot route-finder (OpenVCO.Bots VoyagePilot: sea mask + scene links + landing) and stops beside
    /// the port's docker. Any ambush / attack / bribe box / hull hit, a world click of the player's own, running low on
    /// provisions, heavy damage or a failed scene change stops it at once and it stays stopped until the player presses
    /// Resume (or Cancel). Control Panel GAME FUNCTIONS "Auto Navigate" (openvco.json AutoNavigate, default on) hides it.
    /// HUD: the <see cref="HudScreen"/> Scripts dropdown at sea (row + running banner); picker: <see cref="AutoNavigatePanel"/>;
    /// hotkey Ctrl+N. Setting a course stops a running autopilot script (one hand on the wheel).
    /// </summary>
    public sealed class AutoNavigator : MonoBehaviour
    {
        static AutoNavigator _instance;
        public static AutoNavigator Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("OpenVCO AutoNavigator");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<AutoNavigator>();
                return _instance;
            }
        }

        public const int RecentMax = 6;

        GameClient _client;
        BotPerception _see;
        Navigator _nav;
        VoyagePilot _pilot;
        List<PortDestination> _ports;
        float _seaSpeed, _oceanSpeed;
        float _arrivedUntil;
        string _lastNote = "";

        public VoyagePilot Pilot => EnsurePilot() ? _pilot : null;
        public static event Action Changed;

        static ClientConfig Cfg => ClientConfig.Current;
        public static bool OptionOn => Cfg.AutoNavigate;

        /// <summary>The high-seas charts 1000001-1000003 (the server's open ocean; offshore scenes and ports are not).</summary>
        public static bool OnHighSeas(GameClient c)
        {
            if (c == null || c.World.SceneId == 0) return false;
            var self = c.World.Self;
            return PortDirectory.IsHighSeas(c.World.SceneId) && self.Kind == ObjectKind.OceanSelf && self.Int("Dead") == 0;
        }

        public static bool AtSea(GameClient c)
        {
            var self = c?.World.Self;
            return self != null && (self.Kind == ObjectKind.SeaSelf || self.Kind == ObjectKind.OceanSelf) && self.Int("Dead") == 0;
        }

        bool EnsurePilot()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null) return false;
            if (_pilot != null && _client == c) return true;
            if (_pilot != null) { _pilot.Changed -= OnPilotChanged; _pilot.Dispose(); }
            _client = c;
            var atlas = AutoPilot.Instance.Atlas;
            _see = new BotPerception(c, atlas, () => GameClient.Now);
            _nav = new Navigator(c, _see, Cfg.ClientPath, line => Debug.Log("[OpenVCO] auto navigate: " + line));
            _pilot = new VoyagePilot(c, _see, _nav, line => Debug.Log("[OpenVCO] auto navigate: " + line));
            _pilot.Changed += OnPilotChanged;
            return true;
        }

        // ---- ports ----------------------------------------------------------------------------------------------------

        /// <summary>The chart ports (atlas ocean links) named as the chart marks of ini/window/map/10000nn.ini name them.</summary>
        public List<PortDestination> Ports
        {
            get
            {
                if (_ports != null) return _ports;
                _ports = PortDirectory.Build(AutoPilot.Instance.Atlas);
                foreach (int map in new[] { 1000001, 1000002, 1000003 })
                {
                    var ini = UiText.IniOf("map/" + map + ".ini");
                    if (ini == null) continue;
                    var g = ini.Global;
                    int count = g.GetInt("mark_count", 0);
                    for (int i = 0; i < count; i++)
                    {
                        float mx = g.GetFloat("mark" + i + ".x", float.NaN), mz = g.GetFloat("mark" + i + ".y", float.NaN);
                        string key = g.Get("mark" + i + ".name");
                        if (float.IsNaN(mx) || float.IsNaN(mz) || string.IsNullOrEmpty(key)) continue;
                        string name = UiText.Get(key);
                        if (string.IsNullOrWhiteSpace(name) || name == key) continue;
                        foreach (var p in _ports)
                            if (p.OceanScene == map && Mathf.Abs(p.X - mx) < 10f && Mathf.Abs(p.Z - mz) < 10f) p.Name = name.Trim();
                    }
                }
                _ports.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                return _ports;
            }
        }

        public PortDestination PortByName(string name)
        {
            foreach (var p in Ports) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            foreach (var p in Ports) if (p.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return p;
            return null;
        }

        public PortDestination PortByDock(int dock)
        {
            foreach (var p in Ports) if (p.DockScene == dock) return p;
            return null;
        }

        /// <summary>Recent destinations (openvco.json AutoNavigateRecent: berth scene ids, newest first).</summary>
        public List<PortDestination> Recent
        {
            get
            {
                var list = new List<PortDestination>();
                foreach (int dock in Cfg.AutoNavigateRecent ?? new int[0])
                {
                    var p = PortByDock(dock);
                    if (p != null && !list.Contains(p)) list.Add(p);
                }
                return list;
            }
        }

        /// <summary>Sails to any point of a chart, discovered or not: nothing is said about what lies there.</summary>
        public bool SetPoint(int chart, float x, float z)
        {
            if (!OptionOn) { Note("Auto Navigate is switched off in the Control Panel."); return false; }
            var point = SeaChart.PointAt(AutoPilot.Instance.Atlas, Cfg.ClientPath, chart, x, z);
            return point != null && SetCourse(point);
        }

        // ---- the way on the chart -------------------------------------------------------------------------------------

        List<(int Scene, List<(float X, float Z)> Line)> _way;
        PortDestination _wayTo;
        int _wayFrom;

        /// <summary>The mark of the voyage on a chart and the way still to go there; false when none lies on it.</summary>
        public bool WayOn(int chart, List<Vector2> line, out Vector2 mark, out bool marked)
        {
            line.Clear();
            mark = default;
            marked = false;
            var to = _pilot != null && (_pilot.State == VoyageState.Sailing || _pilot.State == VoyageState.Stopped) ? _pilot.Destination : null;
            if (to == null || _client == null || _client.World.SceneId == 0) { _way = null; return false; }
            marked = to.OceanScene == chart;
            mark = new Vector2(to.X, to.Z);
            int scene = _client.World.SceneId;
            var (x, z) = _client.World.Self.PositionAt(GameClient.Now);
            if (_way == null || _wayTo != to || _wayFrom != scene)
            {
                _wayTo = to;
                _wayFrom = scene;
                _way = SeaChart.Way(AutoPilot.Instance.Atlas, Cfg.ClientPath, scene, x, z, to);
            }
            foreach (var part in _way)
            {
                if (part.Scene != chart) continue;
                int from = 0;
                if (chart == scene)
                {
                    // what lies behind her is not drawn: on from the stretch she is on
                    float near = float.MaxValue;
                    for (int i = 1; i < part.Line.Count; i++)
                    {
                        var a = new Vector2(part.Line[i - 1].X, part.Line[i - 1].Z);
                        var b = new Vector2(part.Line[i].X, part.Line[i].Z);
                        var p = new Vector2(x, z);
                        float k = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / Mathf.Max(0.01f, (b - a).sqrMagnitude));
                        float d = (a + (b - a) * k - p).sqrMagnitude;
                        if (d < near) { near = d; from = i; }
                    }
                    line.Add(new Vector2(x, z));
                }
                for (int i = from; i < part.Line.Count; i++) line.Add(new Vector2(part.Line[i].X, part.Line[i].Z));
            }
            return marked || line.Count > 1;
        }

        void Remember(PortDestination port)
        {
            if (port.IsPoint) return;
            var list = new List<int> { port.DockScene };
            foreach (int d in Cfg.AutoNavigateRecent ?? new int[0]) if (d != port.DockScene && list.Count < RecentMax) list.Add(d);
            Cfg.AutoNavigateRecent = list.ToArray();
            Cfg.Save();
        }

        /// <summary>Rough distance (high-seas part, rest) and ETA in seconds from the ship to the port's berth; distance &lt; 0
        /// when no route is known.</summary>
        public float Estimate(PortDestination port, out float seconds)
        {
            seconds = -1f;
            var c = _client ?? (NetSession.Instance != null ? NetSession.Instance.Client : null);
            if (c == null || port == null) return -1f;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            float total = PortDirectory.SailingDistance(AutoPilot.Instance.Atlas, c.World.SceneId, x, z, port, out float ocean);
            if (total < 0f) return total;
            float sea = _seaSpeed > 0.1f ? _seaSpeed : 6f;
            // Use the observed server speed once the ship has sailed. The fallback uses the local server default.
            float oceanSpeed = _oceanSpeed > 0.05f ? _oceanSpeed
                : WorldMapSpeed.ToCoordinateSpeed(sea * WorldMapSpeed.DefaultCruisePercent / 100f);
            seconds = ocean / oceanSpeed + (total - ocean) / sea;
            return total;
        }

        // ---- actions --------------------------------------------------------------------------------------------------

        /// <summary>Sets the course (named so Unity does not take it for the Start message).</summary>
        public bool SetCourse(PortDestination port)
        {
            if (port == null || !EnsurePilot()) return false;
            if (!SceneGate.Shown(_client)) { Note(SceneGate.WaitText); return false; }
            if (!OnHighSeas(_client)) { Note("Auto Navigate can be set only on the high seas."); return false; }
            AutoPilot.Instance.StopSeek();
            if (Captain.Instance.Running) Captain.Instance.Stop("Autopilot stopped: Auto Navigate has the wheel");
            if (!_pilot.Start(port)) { Note(_pilot.Reason); return false; }
            Remember(port);
            if (_pilot.Warning.Length > 0) Note(_pilot.Warning);
            return true;
        }

        public bool Resume()
        {
            if (!EnsurePilot() || !_pilot.CanResume) return false;
            if (!SceneGate.Shown(_client)) { Note(SceneGate.WaitText); return false; }
            AutoPilot.Instance.StopSeek();
            if (!_pilot.Resume()) { Note(_pilot.Reason); return false; }
            return true;
        }

        public void Cancel()
        {
            if (_pilot != null && (_pilot.State == VoyageState.Sailing || _pilot.State == VoyageState.Stopped)) _pilot.Cancel();
        }

        /// <summary>The script banner's Pause: the ship stops and the voyage waits for Resume (Play), as after the player's own order.</summary>
        public void Pause()
        {
            if (_pilot != null && _pilot.State == VoyageState.Sailing) _pilot.Interrupt(VoyageStop.Manual, "Auto Navigate paused.");
        }

        /// <summary>The HUD button / Ctrl+N: picker on the high seas, Cancel while sailing, Resume after a stop.</summary>
        public void Primary()
        {
            if (!OptionOn || !EnsurePilot()) return;
            switch (_pilot.State)
            {
                case VoyageState.Sailing: Cancel(); break;
                case VoyageState.Stopped when _pilot.CanResume: Resume(); break;
                default:
                    if (OnHighSeas(_client)) GameUi.Instance?.Panel<AutoNavigatePanel>().Toggle();
                    break;
            }
        }

        /// <summary>A move / select order of the player's own (WorldController): the wheel goes back to the player.</summary>
        void OnPlayerOrder()
        {
            if (_pilot != null && _pilot.State == VoyageState.Sailing) _pilot.Interrupt(VoyageStop.Manual, "You took the helm: Auto Navigate paused.");
        }

        void OnEnable() => WorldController.PlayerOrder += OnPlayerOrder;
        void OnDisable() => WorldController.PlayerOrder -= OnPlayerOrder;

        // ---- status ---------------------------------------------------------------------------------------------------

        public bool Sailing => _pilot != null && _pilot.State == VoyageState.Sailing;
        public bool Stopped => _pilot != null && _pilot.State == VoyageState.Stopped && _pilot.CanResume;

        /// <summary>The HUD status line (empty when there is nothing to say).</summary>
        public string StatusLine
        {
            get
            {
                if (_pilot == null) return "";
                switch (_pilot.State)
                {
                    case VoyageState.Sailing:
                    {
                        var d = _pilot.Destination;
                        Estimate(d, out float eta);
                        if (d.IsPoint) return NpcFinderController.Say(eta >= 0 ? "Auto Navigate to the marked point, about {0} left  - click to cancel" : "Auto Navigate to the marked point  - click to cancel", VoyagePilot.Eta(eta));
                        return eta >= 0 ? NpcFinderController.Say("Auto Navigate to {0}, about {1} left  - click to cancel", d.Name, VoyagePilot.Eta(eta))
                            : NpcFinderController.Say("Auto Navigate to {0}  - click to cancel", d.Name);
                    }
                    case VoyageState.Stopped:
                        return _pilot.CanResume ? NpcFinderController.Say("{0}  (Resume / Cancel)", _pilot.Reason) : _pilot.Reason;
                    case VoyageState.Arrived:
                        return Time.unscaledTime < _arrivedUntil ? _pilot.Reason : "";
                    default:
                        return "";
                }
            }
        }

        void OnPilotChanged(VoyagePilot p)
        {
            switch (p.State)
            {
                case VoyageState.Stopped:
                    Note(p.Reason);
                    // low provisions / heavy damage are warnings worth a box (never over the pirates' bribe box)
                    if (p.StopKind == VoyageStop.Provisions || p.StopKind == VoyageStop.Damage)
                        GameUi.Instance?.Panel<MessageBoxPanel>().Info(p.Reason);
                    break;
                case VoyageState.Arrived:
                    _arrivedUntil = Time.unscaledTime + 10f;
                    Note(p.Reason);
                    break;
                case VoyageState.Idle when p.StopKind == VoyageStop.Cancelled:
                    Note(p.Reason);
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
            hud.ShowPrompt(text, 5f);
            hud.AddLine("<color=#ffff00>[" + Core.Loc.Tr("Auto Navigate") + "] " + Core.Loc.Tr(text).Replace('<', '(').Replace('>', ')') + "</color>");
        }

        public string LastNote => _lastNote;

        void Update()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null)
            {
                if (_pilot != null) { _pilot.Changed -= OnPilotChanged; _pilot.Dispose(); _pilot = null; _client = null; }
                return;
            }
            if (_pilot == null && !c.World.InScene) return;
            if (!EnsurePilot()) return;
            if (!OptionOn && (_pilot.State == VoyageState.Sailing || _pilot.State == VoyageState.Stopped)) _pilot.Cancel("Auto Navigate switched off.");
            // a scene change (high seas / offshore / berth): the voyage waits under the loading picture and sails on only
            // once the new scene is shown, planned on that scene
            if (!SceneGate.Shown(c)) return;
            // ship speeds for the ETA (units per second, high seas and other sea scenes apart)
            var self = c.World.Self;
            if (AtSea(c) && self.IsMoving(GameClient.Now) && self.Speed > 0.05f)
            {
                if (self.Kind == ObjectKind.OceanSelf) _oceanSpeed = Mathf.Lerp(_oceanSpeed > 0 ? _oceanSpeed : self.Speed, self.Speed, 0.2f);
                else _seaSpeed = Mathf.Lerp(_seaSpeed > 0 ? _seaSpeed : self.Speed, self.Speed, 0.2f);
            }
            try { _pilot.Update(); }
            catch (Exception e) { Debug.LogException(e); _pilot.Interrupt(VoyageStop.Failed, "Auto Navigate failed: " + e.Message); }
        }

        /// <summary>QA (AgentBridge "autonav"): one line of state.</summary>
        public string Describe()
        {
            if (!EnsurePilot()) return "no client";
            var p = _pilot;
            return "state " + p.State + " stop " + p.StopKind + " canResume " + p.CanResume + " dest " + (p.Destination != null ? p.Destination.Name + " " + p.Destination.DockScene : "-")
                + " scene " + _client.World.SceneId + " highSeas " + OnHighSeas(_client) + " option " + OptionOn + " moves " + _nav.MovesIssued
                + " seaSpeed " + _seaSpeed.ToString("0.00", CultureInfo.InvariantCulture) + " oceanSpeed " + _oceanSpeed.ToString("0.00", CultureInfo.InvariantCulture)
                + "\nreason '" + p.Reason + "'\nstatus '" + StatusLine + "'";
        }
    }
}

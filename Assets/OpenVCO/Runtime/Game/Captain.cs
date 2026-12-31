using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Formats.Ini;
using OpenVCO.Net;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.UI;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// The player's autopilot (OpenVCO feature, logic in OpenVCO.Bots.Autopilot): land auto farm, sea auto battle and
    /// trade routes run on the live client. One per session; settings and routes are kept per character in
    /// persistentDataPath/autopilot/&lt;character&gt;.json. Starting a mode stops the 0.70 auto play / auto path, Auto Navigate
    /// and the automatic fire; a world click of the player's own pauses the farm, the harvest and the sea battle (a route
    /// keeps going: it has its own Pause); Resume goes on where the script was. UI: <see cref="AutopilotPanel"/>, <see cref="TradeRoutesPanel"/>, HUD status line.
    /// </summary>
    public sealed class Captain : MonoBehaviour
    {
        static Captain _instance;
        public static Captain Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("OpenVCO Captain");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<Captain>();
                return _instance;
            }
        }

        GameClient _client;
        PlayerAutopilot _pilot;
        string _owner = "";
        float _nextSave;
        bool _dirty;

        public static event Action Changed;

        public PlayerAutopilot Pilot => Ensure() ? _pilot : null;
        public AutopilotProfile Profile => Pilot?.Profile;
        public AutopilotMode Mode => _pilot?.Mode ?? AutopilotMode.Off;
        public bool Running => Mode != AutopilotMode.Off;
        /// <summary>The running script is paused (the player took the wheel, or Pause): it keeps its state, Resume goes on.</summary>
        public bool Paused => Running && _pilot.Paused;
        public string Status => _pilot == null ? "" : _pilot.Mode != AutopilotMode.Off ? _pilot.Status : _pilot.LastEnd;
        /// <summary>The route that runs (or ran last), for the routes window.</summary>
        public TradeRoute ActiveRoute { get; private set; }

        void Awake()
        {
            WorldController.PlayerOrder += OnPlayerOrder;
        }

        void OnDestroy()
        {
            WorldController.PlayerOrder -= OnPlayerOrder;
            Save();
            _pilot?.Dispose();
        }

        bool Ensure()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null) return false;
            if (_pilot != null && _client == c) return true;
            Save();
            _pilot?.Dispose();
            _client = c;
            var cfg = ClientConfig.Current;
            _pilot = new PlayerAutopilot(c, AutoPilot.Instance.Atlas, cfg.ClientPath, line => Debug.Log("[OpenVCO] " + line));
            _pilot.Changed += () => Changed?.Invoke();
            _pilot.Helpers.Allows = () => (ClientConfig.Current.AllowTeam, ClientConfig.Current.AllowTrade);
            _owner = "";
            return true;
        }

        /// <summary>Loads the character's profile once the character is known (the self entity has a name).</summary>
        void EnsureProfile()
        {
            string name = _client?.World.Self?.Name ?? "";
            if (name.Length == 0 || name == _owner) return;
            Save();
            _owner = name;
            var profile = new AutopilotProfile();
            try
            {
                if (File.Exists(ProfilePath(name))) SettingsJson.Populate(profile, File.ReadAllText(ProfilePath(name)));
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] autopilot profile: " + e.Message); }
            FillDrugs(profile);
            _pilot.UseProfile(profile);
            Changed?.Invoke();
        }

        static string ProfilePath(string character)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) character = character.Replace(ch, '_');
            return Path.Combine(Application.persistentDataPath, "autopilot", character + ".json");
        }

        /// <summary>Marks the profile for saving (settings edited in a window).</summary>
        public void Touch() { _dirty = true; Changed?.Invoke(); }

        public void Save()
        {
            if (_pilot == null || _owner.Length == 0) return;
            try
            {
                string path = ProfilePath(_owner);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, SettingsJson.Write(_pilot.Profile));
                _dirty = false;
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] autopilot save: " + e.Message); }
        }

        /// <summary>The items of the Recovery rows from window/Drug.ini when a row has none, one section per row as the 0.70
        /// auto play reads it (HP1, HP2 first aid, MP1, MP2, BUFF special state, BUFF2 other, SHIP, SAILOR); a new row's
        /// Medicine Selection starts at the install's window/AutoRecover.ini selectdrug.</summary>
        static void FillDrugs(AutopilotProfile profile)
        {
            IniFile drugs = null, chosen = null;
            try
            {
                string d = VcoAssets.Instance.Locator.Find("ini/window/Drug.ini");
                if (d != null) drugs = IniFile.Load(d);
                string a = VcoAssets.Instance.Locator.Find("ini/window/AutoRecover.ini");
                if (a != null) chosen = IniFile.Load(a);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] Drug.ini: " + e.Message); }
            if (drugs == null) return;
            void Fill(SupplyKind kind, string section)
            {
                var rule = profile.Rule(kind);
                if (rule.Items.Count > 0) return;
                var sec = drugs.GetSection(section);
                if (sec == null) return;
                foreach (string v in sec.GetAll("drug")) if (!string.IsNullOrWhiteSpace(v) && !rule.Items.Contains(v.Trim())) rule.Items.Add(v.Trim());
                string pick = chosen?.GetSection(section)?.Get("selectdrug")?.Trim();
                if (string.IsNullOrEmpty(rule.Selected) && !string.IsNullOrEmpty(pick) && rule.Items.Contains(pick)) rule.Selected = pick;
            }
            Fill(SupplyKind.Hp, "HP1");
            Fill(SupplyKind.HpFirstAid, "HP2");
            Fill(SupplyKind.Sp, "MP1");
            Fill(SupplyKind.SpFirstAid, "MP2");
            Fill(SupplyKind.Special, "BUFF");
            Fill(SupplyKind.Other, "BUFF2");
            Fill(SupplyKind.Hull, "SHIP");
            Fill(SupplyKind.Sailors, "SAILOR");
        }

        /// <summary>Count of a supply rule's items in the bag.</summary>
        public int InBag(SupplyRule rule)
        {
            if (_pilot == null || rule == null) return 0;
            int n = 0;
            foreach (var slot in _pilot.Context.See.Bag)
                if (rule.Items.Contains(slot.Name) || slot.Name == rule.Selected) n += slot.Amount;
            return n;
        }

        void StopOthers()
        {
            var ap = AutoPilot.Instance;
            ap.StopSeek("Auto path stopped: the autopilot has the wheel");
            if (AutoNavigator.Instance.Sailing || AutoNavigator.Instance.Stopped) AutoNavigator.Instance.Cancel();
            if (WorldController.AutoFire) WorldController.Instance?.SetAutoFire(false, 0);
        }

        public bool StartFarm()
        {
            if (Pilot == null || !Loaded()) return false;
            EnsureProfile();
            StopOthers();
            // Auto-Attack lock: the kind of the monster selected now (else the farm takes the first one it attacks)
            var picked = _pilot.Profile.Farm.AttackLock && WorldController.LastSelected != 0 ? _client.World.Find(WorldController.LastSelected) : null;
            if (picked != null && picked.IsFoe) _pilot.Farm.LockTo(picked.Model, picked.Name);
            bool ok = _pilot.StartFarm();
            if (!ok) Say(_pilot.LastEnd.Length > 0 ? _pilot.LastEnd : "Auto farm cannot start here.");
            Touch();
            return ok;
        }

        public bool StartSeaBattle()
        {
            if (Pilot == null || !Loaded()) return false;
            EnsureProfile();
            if (!AutoNavigator.AtSea(_client)) { Say("Sea auto battle works at sea only."); return false; }
            StopOthers();
            bool ok = _pilot.StartSeaBattle();
            if (!ok) Say(_pilot.LastEnd);
            Touch();
            return ok;
        }

        public bool StartRoute(TradeRoute route, int stop = 0, bool goOn = false)
        {
            if (Pilot == null || route == null || !Loaded()) return false;
            EnsureProfile();
            StopOthers();
            ActiveRoute = route;
            bool ok = _pilot.StartRoute(route, stop, goOn);
            if (!ok) Say(_pilot.LastEnd);
            Touch();
            return ok;
        }

        /// <summary>Harvests a district / fishing ground (resources.json id) until stopped (HarvestPanel).</summary>
        public bool StartHarvest(string node)
        {
            if (Pilot == null || string.IsNullOrEmpty(node) || !Loaded()) return false;
            EnsureProfile();
            StopOthers();
            PlantingBehaviour.ItemName = key => UiText.Get(key); // a field is farmed (PlantingBehaviour)
            bool ok = _pilot.StartHarvest(node);
            if (!ok) Say(_pilot.LastEnd.Length > 0 ? _pilot.LastEnd : "Harvest cannot start here.");
            Touch();
            return ok;
        }

        /// <summary>
        /// Farms with one seed (namelist key) at the agricultural district <paramref name="node"/> ("" = the nearest where it
        /// grows): fetches seeds from the bag, the storage or the ship's cabin, sows, tends and harvests (HarvestPanel).
        /// </summary>
        public bool StartPlanting(string seed, string node)
        {
            if (Pilot == null || string.IsNullOrEmpty(seed) || !Loaded()) return false;
            EnsureProfile();
            StopOthers();
            PlantingBehaviour.ItemName = key => UiText.Get(key);
            bool ok = _pilot.StartPlanting(seed, node ?? "");
            if (!ok) Say(_pilot.LastEnd.Length > 0 ? _pilot.LastEnd : "Farming cannot start here.");
            Touch();
            return ok;
        }

        /// <summary>Goes on with the stopped route at the stop where it was, with the rounds it has done.</summary>
        public bool ResumeRoute()
        {
            if (ActiveRoute == null || _pilot == null) return false;
            return StartRoute(ActiveRoute, _pilot.Route.StopIndex, true);
        }

        /// <summary>Pauses the running script (the banner's Pause, or the player taking the wheel); its state stays.</summary>
        public bool Pause(string why = "Paused")
        {
            if (_pilot == null || !_pilot.Pause(why)) return false;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Carries on with the paused script where it was (the banner's Play): the other automatic drivers let go of the wheel,
        /// and the script re-plans from here (back to the farming spot, the resource, the route's stop).
        /// </summary>
        public bool Resume()
        {
            if (_pilot == null || !_pilot.Paused || !Loaded()) return false;
            EnsureProfile();
            StopOthers();
            bool ok = _pilot.Resume();
            if (!ok) Say("The script cannot go on here yet.");
            Touch();
            return ok;
        }

        /// <summary>Pause / Play of the banner and of the Scripts dropdown row.</summary>
        public void TogglePause()
        {
            if (Paused) Resume();
            else if (Running) Pause("Paused");
        }

        public void Stop(string why = "Autopilot stopped")
        {
            _pilot?.Stop(why);
            Changed?.Invoke();
        }

        /// <summary>A world click of the player's own takes the wheel from the farm / sea battle / harvest: the script pauses
        /// (it keeps its spot and progress; the banner's Play goes on). A route keeps going: it has its own Pause.</summary>
        void OnPlayerOrder()
        {
            if (_pilot == null || _pilot.Paused) return;
            if (_pilot.Mode == AutopilotMode.Farm || _pilot.Mode == AutopilotMode.SeaBattle || _pilot.Mode == AutopilotMode.Harvest) Pause("you took the wheel");
        }

        /// <summary>A script starts or goes on only in a scene that is shown (not under the loading picture).</summary>
        bool Loaded()
        {
            if (SceneGate.Shown(_client)) return true;
            Say(SceneGate.WaitText);
            return false;
        }

        static void Say(string text)
        {
            if (!string.IsNullOrEmpty(text)) GameUi.Instance?.Panel<MessageBoxPanel>().Info(text);
        }

        void Update()
        {
            if (!Ensure()) return;
            if (_client.World.InScene) EnsureProfile();
            // a scene change: the script (farm, harvest, trade route, sea battle) waits under the loading picture and goes on
            // only once the new scene is shown (no walk, click or NPC talk planned on the scene the server just left)
            if (SceneGate.Shown(_client))
            {
                try { _pilot.Tick(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (_pilot.Mode == AutopilotMode.TradeRoute || Time.unscaledTime >= _nextSave)
            {
                // prices learned at markets and route progress are worth keeping; at most every 20 s
                if (Time.unscaledTime >= _nextSave)
                {
                    _nextSave = Time.unscaledTime + 20f;
                    if (_dirty || _pilot.Mode == AutopilotMode.TradeRoute) Save();
                }
            }
        }

        void OnApplicationQuit() => Save();

        /// <summary>QA (AgentBridge): one line of state.</summary>
        public string Describe()
        {
            if (_pilot == null) return "no session";
            string extra = _pilot.Mode switch
            {
                AutopilotMode.Farm => $" kills {_pilot.Farm.Kills} target {_pilot.Farm.Target}",
                AutopilotMode.SeaBattle => $" broadsides {_pilot.SeaBattle.Broadsides} sunk {_pilot.SeaBattle.Sinkings} target {_pilot.SeaBattle.Target}",
                AutopilotMode.Harvest => $" node {_pilot.Profile.Harvest.Node} gathered {_pilot.Harvest.Gathered} stored {_pilot.Harvest.Stored}",
                AutopilotMode.TradeRoute => $" stop {_pilot.Route.StopIndex + 1} rounds {_pilot.Route.RoundsDone} profit {_pilot.Route.Profit} waiting {_pilot.Route.Waiting}",
                _ => "",
            };
            var p = _pilot.Profile;
            string autoPlay = $" autoRecover {p.AutoRecover} autoloot {p.PickUp.Always} passive {p.PassiveAttack} taken {_pilot.Helpers.Looting.Taken + _pilot.Farm.Looting.Taken}"
                + $" left {_pilot.Helpers.Looting.Left + _pilot.Farm.Looting.Left} counterAttack {_client.World.Self.Int("EnableRetort")} lock '{_pilot.Farm.LockedName}'";
            return $"mode {_pilot.Mode}{(_pilot.Paused ? " paused '" + _pilot.PauseReason + "'" : "")}{extra} status '{Status}' supplies {_pilot.Supplies.Used} ({_pilot.Supplies.LastUsed}) owner '{_owner}' routes {_pilot.Profile.Routes.Count}{autoPlay}";
        }
    }
}

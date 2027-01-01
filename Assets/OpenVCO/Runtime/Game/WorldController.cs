using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.CameraRig;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Client.World;
using OpenVCO.Formats.Scenes;
using OpenVCO.Net;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenVCO.Game
{
    /// <summary>Connects the headless client's world model to Unity: loads scenes (baked COL set by the server hour),
    /// weather/sky/ocean, mirrors entities (ships at sea), click-to-move on the walk surface or click-to-sail on the sea
    /// plane, click an NPC/monster/ship to interact/attack, and routes server actions and combat scripts to the views.
    /// Dev keys: F5 sail off / come ashore ("/sail"), F6 attack the nearest NPC ship, F7 cycle a local hour override.</summary>
    public sealed class WorldController : MonoBehaviour
    {
        public static WorldController Instance { get; private set; }

        GameObject _sceneRoot;
        int _loadedScene;
        (int Id, float X, float Z, float ExpiresAt)? _pendingDiscoveryGlint;
        GameObject _discoveryGlint;
        int _discoveryGlintId;
        const float DiscoveryGlintViewSeconds = 12f;
        DiscoveryExpeditionView _expedition;
        public bool Exploring => _expedition != null;
        // bumped by every scene entry: a build that finishes after a newer entry started is dropped, not kept
        int _sceneLoadSeq;
        readonly Dictionary<int, EntityView> _views = new Dictionary<int, EntityView>();
        EntityView _self;
        /// <summary>The player's own character (or ship) in the world; null while a scene loads.</summary>
        public Transform SelfTransform => _self ? _self.transform : null;
        OrbitCamera _cam;
        GameClient _hooked;
        SceneDefinition _scene;
        public int LoadedScene => _loadedScene;
        public SceneDefinition Scene => _scene;
        public bool Loading { get; private set; }
        /// <summary>Scene entry progress 0..1 for the loading picture's bar: scene build, then the actors in view.</summary>
        public float LoadProgress { get; private set; }
        /// <summary>Actors this close to the own ship / character at entry are loaded before the loading picture goes.</summary>
        const float LandRevealRadius = 120f, SeaRevealRadius = 600f;
        public IReadOnlyDictionary<int, EntityView> Views => _views;

        void Awake() => Instance = this;

        void Start()
        {
            _cam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() ?? Camera.main.gameObject.AddComponent<OrbitCamera>() : null;
            if (GetComponent<ShipKeys>() == null) gameObject.AddComponent<ShipKeys>();
        }

        /// <summary>The player takes the helm by key: Auto Navigate, the scripts and the automatic turning broadside on give it up,
        /// but a ship under way keeps her way and the automatic fire stays on: he steers to bring the guns to bear.</summary>
        public void TakeHelm()
        {
            OpenVCO.Bots.Navigation.Navigator.KeepWay = true;
            try { PlayerOrder?.Invoke(); }
            finally { OpenVCO.Bots.Navigation.Navigator.KeepWay = false; }
            _fireSteers = false;
            HideMoveMarker();
        }

        void Hook(GameClient c)
        {
            if (_hooked == c) return;
            if (_hooked != null)
            {
                // A new session (re-login): drop everything mirrored from the old client.
                foreach (var v in _views.Values) if (v) Destroy(v.gameObject);
                _views.Clear();
                Leave(_sceneRoot);
                _pendingDiscoveryGlint = null;
                _discoveryGlint = null;
                StopDiscoveryExpedition();
                PackAnimals.Ensure().Clear();
                _loadedScene = 0;
                _self = null;
            }
            _hooked = c;
            c.SceneEntered += OnSceneEntered;
            c.EntitySpawned += e => View(e);
            // before the scene is built: the server names the animals of a place right after its entry
            var pack = PackAnimals.Ensure();
            c.SceneEntered += _ => pack.Clear();
            c.ScriptReceived += pack.OnScript;
            c.EntityDespawned += e => pack.OwnerGone(e.Id);
            c.EntityDespawned += e =>
            {
                if (!_views.TryGetValue(e.Id, out var v)) return;
                _views.Remove(e.Id);
                if (v && !v.Despawn()) Destroy(v.gameObject);
            };
            c.ActionPlayed += a =>
            {
                var v = ViewOf(a.ObjectId);
                bool attack = a.Kind == ServerMsg.AttackAction || a.Kind == ServerMsg.TimedAttackAction;
                if (v) v.PlayAction(a.Action, attack);
            };
            c.ScriptReceived += m =>
            {
                if (_hooked != c) return;
                // battle music flag (see VcoAudio.ServerBattle): "BattleMusic 1" / "BattleMusic 0"
                if (m.Command == "BattleMusic") _scriptBattle = m.Text.Trim().EndsWith("1");
                else if (m.Command == "3DCO") OnCombatTarget(c, m);
                else if (m.Command == "3DCT") OnCombatOver();
                else if (m.Command == "DiscoveryGlint" || m.Command == "DiscoveryGlintClear") OnDiscoveryGlint(m);
                else if (m.Command == "DiscoveryExpedition") OnDiscoveryExpedition(m);
                else if (m.Command == "DiscoveryExpeditionEnd") StopDiscoveryExpedition();
            };
            c.EntityDespawned += e =>
            {
                // DSceneMan: the object named by the last 3DCO left the scene -> 3DCS ("combat target gone")
                if (e.Id != AttackTarget) return;
                AttackTarget = 0;
                c.Command("3DCS");
            };
            var fx = CombatFx.Ensure();
            fx.Resolve = ViewOf;
            c.ScriptReceived += fx.OnScript;
            SeaBattleFx.Ensure().Hook(c);
            if (c.World.InScene) OnSceneEntered(c.World.SceneId);
        }

        void OnDiscoveryGlint(ScriptMessage message)
        {
            var words = message.Text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            if (message.Command == "DiscoveryGlintClear")
            {
                if (words.Length != 2 || !int.TryParse(words[1], out int clearId)) return;
                if (_pendingDiscoveryGlint?.Id == clearId) _pendingDiscoveryGlint = null;
                if (_discoveryGlintId == clearId && _discoveryGlint) Destroy(_discoveryGlint);
                return;
            }

            if (words.Length != 5 || !int.TryParse(words[1], out int scene) || scene != _loadedScene || scene / 1000 != 1000
                || !int.TryParse(words[2], out int id)
                || !float.TryParse(words[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(words[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)
                || !float.IsFinite(x) || !float.IsFinite(z)) return;
            _pendingDiscoveryGlint = (id, x, z, Time.unscaledTime + DiscoveryGlintViewSeconds);
        }

        void ShowDiscoveryGlint()
        {
            if (Loading || !_sceneRoot || _pendingDiscoveryGlint is not { } glint) return;
            if (Time.unscaledTime > glint.ExpiresAt)
            {
                _pendingDiscoveryGlint = null;
                return;
            }
            var camera = Camera.main;
            if (!camera) return;
            var position = new Vector3(glint.X, OceanWaves.SeaLevel + 0.22f, glint.Z);
            // Hold the brief flash while the player is still sailing or turning the camera toward it.
            Vector3 view = camera.WorldToViewportPoint(position);
            if (view.z <= 0f || view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f) return;
            _pendingDiscoveryGlint = null;
            if (_discoveryGlint) Destroy(_discoveryGlint);
            _discoveryGlint = ParticleFx.DiscoveryGlint(position, _sceneRoot.transform);
            _discoveryGlintId = glint.Id;
            Audio.VcoAudio.Effect(223, position);
        }

        void OnDiscoveryExpedition(ScriptMessage message)
        {
            var words = message.Text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 7 || !int.TryParse(words[1], out int scene) || scene != _loadedScene
                || !int.TryParse(words[6], out int seconds) || seconds <= 0) return;
            StopDiscoveryExpedition();
            _pendingDiscoveryGlint = null;
            if (_discoveryGlint) Destroy(_discoveryGlint);
            var root = new GameObject("Discovery expedition");
            root.transform.SetParent(_sceneRoot ? _sceneRoot.transform : transform, false);
            _expedition = root.AddComponent<DiscoveryExpeditionView>();
            _expedition.Begin(() => _self);
        }

        void StopDiscoveryExpedition()
        {
            if (_expedition) Destroy(_expedition.gameObject);
            _expedition = null;
        }

        // ---- baked light follows the hour: COL set per Core.INI [colmap] phase, cross-faded ------------------------------
        int _loadedCol = -1;
        bool _colSwitching;
        float _colFadeStart = -100f;
        const float ColFadeSeconds = 6f;

        void BakedLightTick()
        {
            var room = Rooms.RoomView.Current; // a room of ours lights itself
            if (room && room.TakeFade()) _colFadeStart = Time.time;
            float f = Mathf.Clamp01((Time.time - _colFadeStart) / (room ? 1.2f : ColFadeSeconds));
            Shader.SetGlobalFloat("_VcoColFrom", 1f - f);
            var env = SceneEnvironment.Instance;
            if (Loading || _colSwitching || _sceneRoot == null || env == null || env.Profile == null || _loadedCol < 0) return;
            if (room || Rooms.TrailView.Current) return; // one hour rules on a trail of ours
            int want = env.Profile.ColIndex;
            if (want != _loadedCol) SwitchCol(env, want);
        }

        async void SwitchCol(SceneEnvironment env, int want)
        {
            _colSwitching = true;
            var root = _sceneRoot;
            try
            {
                int n = await SceneBuilder.SwitchColAsync(root, want);
                if (root != _sceneRoot) return;
                _loadedCol = want;
                BakedPropLight.HourChanged();
                if (n > 0) Lantern.Measure(_loadedScene, _scene, root);
                _colFadeStart = Time.time;
                Shader.SetGlobalFloat("_VcoColFrom", 1f);
                env.RebaseBakedLight();
                UpdateActorLight(root, want);
                Debug.Log("[OpenVCO] baked light COL " + want + " (" + n + " models) for hour " + env.Hour);
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] COL switch: " + e.Message); _loadedCol = want; }
            finally { _colSwitching = false; }
        }

        Color? _noonMean;

        /// <summary>Actors and ships (unbaked) take the scene's light as its baked COL set says: the ratio of the current set's
        /// mean colour to the noon set's (SceneEnvironment.SetActorLight).</summary>
        async void UpdateActorLight(GameObject root, int phase)
        {
            try
            {
                if (root && root.TryGetComponent<Rooms.RoomView>(out var room)) { SceneEnvironment.Instance?.SetActorLight(room.People); return; }
                if (root && root.TryGetComponent<Rooms.TrailView>(out var trail)) { SceneEnvironment.Instance?.SetActorLight(trail.People); return; }
                if (_noonMean == null) _noonMean = await SceneBuilder.MeanColAsync(root, WeatherProfile.ColIndexForHour(12));
                var cur = await SceneBuilder.MeanColAsync(root, phase);
                if (root != _sceneRoot || SceneEnvironment.Instance == null) return;
                if (_noonMean is Color noon && cur is Color now && noon.r > 0.02f && noon.g > 0.02f && noon.b > 0.02f)
                    SceneEnvironment.Instance.SetActorLight(new Vector3(now.r / noon.r, now.g / noon.g, now.b / noon.b));
                else SceneEnvironment.Instance.SetActorLight(null);
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] actor light: " + e.Message); }
        }

        public EntityView ViewOf(int id) => _views.TryGetValue(id, out var v) && v ? v : null;

        async void OnSceneEntered(int sceneId)
        {
            HideMoveMarker();
            // AUDIO-02: a new scene starts on its peace track; the server sends "BattleMusic 1" again if the battle goes on
            _scriptBattle = false;
            if (sceneId == _loadedScene && _sceneRoot != null) return;
            int seq = ++_sceneLoadSeq;
            Loading = true;
            LoadProgress = 0f;
            foreach (var v in _views.Values) if (v) Destroy(v.gameObject);
            _views.Clear();
            Leave(_sceneRoot);
            Lantern.Clear();
            ItemModels.ItemModelLibrary.SceneEntered();
            _pendingDiscoveryGlint = null;
            _discoveryGlint = null;
            StopDiscoveryExpedition();
            _loadedScene = sceneId;
            // The scene state (Hour, WeatherType, WindLevel) follows EnterScene in the same burst; give it a moment.
            var c = NetSession.Instance.Client;
            for (int i = 0; i < 20 && c != null && !c.World.SceneProperties.ContainsKey("Hour"); i++) await Task.Delay(25);
            if (seq != _sceneLoadSeq) return;
            string iniPath = VcoAssets.Instance.Locator.FindScene(sceneId);
            _scene = RoomFile.IsRoom(sceneId) ? Rooms.RoomLibrary.Scene(sceneId) : iniPath != null ? SceneDefinition.Load(iniPath) : null;
            var env = SceneEnvironment.Ensure();
            env.SetScene(sceneId, _scene);
            int hour = env.HourOverride ?? SceneEnvironment.SceneInt(c?.World.SceneProperties, "Hour", 12);
            int col = WeatherProfile.ColIndexForHour(hour);
            float entered = Time.unscaledTime, asked = 0f;
            var building = SceneBuilder.BuildAsync(sceneId, col);
            while (!building.IsCompleted)
            {
                if (seq == _sceneLoadSeq && Time.unscaledTime >= asked) { asked = Time.unscaledTime + 0.25f; ReadPacksNear(seq, env.SeaScene); }
                if (seq == _sceneLoadSeq) LoadProgress = 0.05f + 0.7f * SceneBuilder.BuildProgress;
                await Awaitable.NextFrameAsync();
            }
            var root = await building;
            // Superseded by a newer entry (also of the same scene: a "/devstate" or re-sent EnterScene while this one was
            // still building). Comparing scene ids alone kept both builds of the same scene and lost the first root, which
            // then stayed drawn in every later scene (Athens Suburb's hills over Athens Port, seen from below).
            if (seq != _sceneLoadSeq) { Debug.Log($"[OpenVCO] scene {sceneId}: build superseded by a newer scene entry, dropped"); Destroy(root); return; }
            if (_sceneRoot != root) Leave(_sceneRoot);
            _sceneRoot = root;
            _loadedCol = col;
            BakedPropLight.SceneBuilt(root);
            Lantern.Measure(sceneId, _scene, root);
            // the player's own ship at anchor in the harbour (ports with a berth; before the reveal)
            OpenVCO.World.Town.PortShip.SceneBuilt(sceneId, root);
            // enhanced water: the shore field of this scene (beaches, quays, coasts seen from the sea; not the world map)
            if (env.SeaScene && sceneId / 1000 != 1000) ShoreField.Build(sceneId, root, OceanWaves.SeaLevel);
            else if (sceneId / 1000 == 1000)
            {
                // world map: a window round the ship, at the sheet's level (wave.gm lies at y 0.05)
                var c0 = NetSession.Instance.Client;
                var me = c0 != null ? c0.World.Self.PositionAt(GameClient.Now) : default;
                float px = me.X, pz = me.Z;
                ShoreField.Build(sceneId, root, 0.05f, new Rect(px - ShoreField.WindowHalf, pz - ShoreField.WindowHalf, ShoreField.WindowHalf * 2f, ShoreField.WindowHalf * 2f));
            }
            else ShoreField.Clear();
            _colFadeStart = -100f;
            _noonMean = null;
            UpdateActorLight(root, col);
            Audio.SceneAmbience.Bind(sceneId, _scene);
            c = NetSession.Instance.Client;
            if (c == null) { Loading = false; return; }
            _self = View(c.World.Self);
            foreach (var e in c.World.Entities.Values) View(e);
            ConfigureCamera();
            FaceDeckMiddle(sceneId);
            // No pop-in: the loading picture stays up until the own ship / character, the actors around it and the shore
            // water are loaded, the camera has drawn the scene under it, and then the world fades in at once.
            await WaitForActors(seq, env.SeaScene, Time.unscaledTime - entered);
            if (seq != _sceneLoadSeq) return;
            ItemModels.ItemModelLibrary.SceneReady();
            LoadProgress = 1f;
            Loading = false;
            SceneReveal.FadeIn();
        }

        /// <summary>The packs of the people near the player are read while the place is still being built.</summary>
        void ReadPacksNear(int seq, bool sea)
        {
            var c = NetSession.Instance.Client;
            if (c == null || sea) return;
            float Far(OpenVCO.Client.World.Entity e)
            {
                if (seq != _sceneLoadSeq || e != c.World.Self && !c.World.Entities.ContainsKey(e.Id)) return float.PositiveInfinity;
                var (x, z) = e.PositionAt(GameClient.Now);
                var (mx, mz) = c.World.Self.PositionAt(GameClient.Now);
                return Mathf.Sqrt((x - mx) * (x - mx) + (z - mz) * (z - mz));
            }
            if (PackAvatar.PackIdOf(c.World.Self.Properties) is string own) _ = CharacterPacks.LoadAsync(own);
            foreach (var e in c.World.Entities.Values)
                if (PackAvatar.PackIdOf(e.Properties) is string id && CharacterPacks.Loaded(id) == null && Far(e) <= LandRevealRadius)
                    _ = CharacterPacks.LoadAsync(id, () => Far(e));
        }

        /// <summary>Waits (up to SceneReveal.Timeout) until the own view and every view within the reveal radius have their
        /// model, and the shore field of the enhanced water is built; logs what was still missing on a timeout. Whoever only
        /// waits for a character pack, or came after the build, gets a moment and then appears by himself (EntryWait).</summary>
        async Task WaitForActors(int seq, bool sea, float built)
        {
            float start = Time.unscaledTime, radius = sea ? SeaRevealRadius : LandRevealRadius;
            var wait = new EntryWait();
            var first = new HashSet<EntityView>(_views.Values);
            while (seq == _sceneLoadSeq)
            {
                int total = 0, done = 0, later = 0;
                var near = new List<string>();
                Vector3 me = _self != null ? _self.transform.position : Vector3.zero;
                foreach (var v in _views.Values)
                {
                    if (!v) continue;
                    if (v != _self && (_self == null || (v.transform.position - me).sqrMagnitude > radius * radius)) continue;
                    total++;
                    if (v.Loaded) done++;
                    else if (v != _self && (v.AwaitsPack || !first.Contains(v))) later++;
                    else if (near.Count < 8) near.Add((v.Entity != null ? v.Entity.Name + " #" + v.Entity.Id : v.name));
                }
                bool shore = ShoreField.Building;
                LoadProgress = 0.75f + 0.23f * (total > 0 ? (float)done / total : 1f);
                if (wait.Over(Time.unscaledTime, total - done - later + (shore ? 1 : 0), later))
                {
                    Debug.Log($"[OpenVCO] scene {_loadedScene}: {done} actors in view loaded {Time.unscaledTime - start:0.00} s after the build, revealed"
                        + $" (build {built:0.00} s, {later} more follow)");
                    return;
                }
                if (Time.unscaledTime - start > SceneReveal.Timeout)
                {
                    Debug.LogWarning($"[OpenVCO] scene {_loadedScene}: shown after {SceneReveal.Timeout:0} s with {total - done} of {total} actors still loading"
                        + (near.Count > 0 ? " (" + string.Join(", ", near) + ")" : "") + (shore ? ", shore field still building" : ""));
                    return;
                }
                await Awaitable.NextFrameAsync();
            }
        }

        /// <summary>The own hull of ours the camera was set up for by its real size; 0 = none, or it is still being read.</summary>
        int _sizedFor;

        void ConfigureCamera()
        {
            if (_cam == null || _self == null) return;
            {
                // leaving a camera context (land / sea / world map): remember its view before this one is set up
                bool nowShip = _self.IsShip;
                int nowModel = nowShip ? (EntityView.OceanModel(_self.Entity) is int nm && nm != 0 ? nm : EntityView.ModelOf(_self.Entity)) : 0;
                string next = nowShip && nowModel / 1000 == 6011 ? "map" : nowShip ? "sea" : "land";
                if (next != _camContext) SaveCameraContext();
            }
            _cam.Target = _self.transform;
            _cam.InteriorView = false;
            bool ship = _self.IsShip;
            int camModel = ship ? (EntityView.OceanModel(_self.Entity) is int om && om != 0 ? om : EntityView.ModelOf(_self.Entity)) : 0;
            // a hull of our own has no section in 0.70's file: the one of the hull it stands in for, and never nearer than its own
            // size asks for (ours; 0.70's ships stand about 1.3 and 2 hull lengths away)
            bool ownHull = ship && ItemModels.ItemModelIds.IsOurs(camModel);
            var s = Vidicon.For(ship ? null : _scene?.Camera, ownHull ? ItemModels.ItemModelLibrary.Fallback(camModel) : camModel);
            _sizedFor = 0;
            if (ownHull && _self.Ship != null && _self.Ship.Model is Rendering.ShipModel body && body.Ours)
            {
                _sizedFor = camModel;
                s.MinDistance = Mathf.Max(s.MinDistance, body.Length * 1.1f);
                s.DefaultDistance = Mathf.Max(s.DefaultDistance, body.Length * 1.7f);
                s.Height = Mathf.Max(s.Height, body.Height * 0.25f);
            }
            _cam.MinPitch = s.MinPitch > 0 ? s.MinPitch : 28.6f;
            _cam.MaxPitch = s.MaxPitch > _cam.MinPitch ? s.MaxPitch : 68.8f;
            _cam.PitchNear = _cam.PitchFar = float.NaN;
            // the player's own angle on the world map lasts through a new set-up of the same view
            bool keepOwn = _camContext == "map" && _cam.OwnAngle && ClientConfig.Current.FreeCamera;
            float ownPitch = _cam.Pitch, ownDistance = _cam.Distance;
            _cam.OwnAngle = _cam.AllowOwnAngle = false;
            if (ship && camModel / 1000 == 6011)
            {
                // world map: vidicon [60110nn] (MinDistance 10, DefaultDistance 20) inside the scene class [test] (MaxDistance
                // 20, angle 500 mrad). The original looks almost straight down on the toy ship (audit 3, 183-ocean-sailing):
                // the angle is read from the vertical here (61 deg elevation)
                var wm = Vidicon.For(_scene?.Camera, camModel);
                _cam.MinDistance = Mathf.Max(4f, wm.MinDistance);
                _cam.MaxDistance = Mathf.Max(_cam.MinDistance + 1f, wm.MaxDistance > 0 ? wm.MaxDistance : 20f);
                _cam.ZoomStep = (_cam.MaxDistance - _cam.MinDistance) / 4f;
                _cam.Distance = Mathf.Clamp(wm.DefaultDistance > 0 ? wm.DefaultDistance : 20f, _cam.MinDistance, _cam.MaxDistance);
                float elev = 90f - (wm.DefaultPitch > 0 ? wm.DefaultPitch : 28.6f);
                _cam.MinPitch = elev - 26f; _cam.MaxPitch = Mathf.Min(85f, elev + 12f);
                _cam.Pitch = elev;
                _cam.PitchFar = elev; _cam.PitchNear = elev - 25.4f;
                _cam.HeightOffset = 0.5f;
                _cam.CloserAtLowPitch = false;
                _cam.DefaultDistance = _cam.Distance;
                if (ClientConfig.Current.FreeCamera)
                {
                    // free camera: the view stays the original's until the player tilts it, then he has it from the horizon to
                    // almost straight down (OrbitCamera.OwnAngle); Home goes back
                    _cam.AllowOwnAngle = true;
                    _cam.MinPitch = MapMinPitch; _cam.MaxPitch = FreeMaxPitch;
                    if (keepOwn) { _cam.OwnAngle = true; _cam.Pitch = ownPitch; _cam.Distance = ownDistance; }
                }
            }
            else if (ship)
            {
                // per-ship section; the far limit is the [huge] class (the audit saw no practical clamp at sea)
                _cam.MinDistance = Mathf.Max(5f, s.MinDistance);
                _cam.MaxDistance = Mathf.Max(_cam.MinDistance * 4f, s.MaxDistance);
                _cam.ZoomStep = (_cam.MaxDistance - _cam.MinDistance) / 12f;
                _cam.Distance = s.DefaultDistance > 0 ? s.DefaultDistance : _cam.MinDistance * 1.6f;
                _cam.Pitch = Mathf.Clamp(s.DefaultPitch > 0 ? s.DefaultPitch : 40f, _cam.MinPitch, _cam.MaxPitch);
                _cam.HeightOffset = s.Height > 0 ? s.Height : 5f;
                _cam.CloserAtLowPitch = false;
            }
            else
            {
                // [main] + scene class: ~2x measured range, notch = camtransstep
                _cam.MaxDistance = Mathf.Max(3f, s.MaxDistance);
                _cam.MinDistance = Mathf.Max(s.MinDistance, _cam.MaxDistance * 0.5f);
                _cam.ZoomStep = Mathf.Max(0.5f, (_cam.MaxDistance - _cam.MinDistance) / 6f);
                if (!_camConfigured) { _cam.Distance = s.DefaultDistance > 0 ? s.DefaultDistance : _cam.MaxDistance; _cam.Pitch = s.DefaultPitch > 0 ? s.DefaultPitch : 39f; }
                _cam.Pitch = Mathf.Clamp(_cam.Pitch, _cam.MinPitch, _cam.MaxPitch);
                _cam.HeightOffset = s.Height > 0 ? s.Height * 0.8f : 1.6f;
                _cam.CloserAtLowPitch = true;
                // interiors (church, tavern, bank ...): the 0.70 church capture frames the character from ~3-4 m, looking
                // down at the angle itself (no feet-orbit flattening), the wall behind still stopping the camera
                // (95-v070-final/church-arrival, audit 81); the outdoor zoom comes back on leaving
                bool interior = SceneBuilder.Interior;
                if (interior && !_camInterior) { _outdoorDistance = _cam.Distance; _outdoorPitch = _cam.Pitch; _cam.Pitch = InteriorPitch; }
                if (!interior && _camInterior && _outdoorDistance > 0f) { _cam.Distance = _outdoorDistance; _cam.Pitch = _outdoorPitch; }
                _camInterior = interior;
                _cam.InteriorView = interior;
                if (interior)
                {
                    _cam.MaxDistance = InteriorDistance;
                    _cam.MinDistance = Mathf.Max(1.5f, InteriorDistance * 0.5f);
                    _cam.ZoomStep = Mathf.Max(0.5f, (_cam.MaxDistance - _cam.MinDistance) / 6f);
                    _cam.Distance = _cam.MaxDistance;
                    _cam.CloserAtLowPitch = false;
                }
            }
            bool worldMap = ship && camModel / 1000 == 6011;
            var cfg = ClientConfig.Current;
            // OPERATION "Free camera" (default): pitch from just below the horizon (the ground / sea floor keeps the camera
            // above the surface: looking up at buildings and masts) to almost straight down, zoom from over the shoulder to
            // ~3x the original far limit (2.5x at sea, which is already far), continuous zoom; the world map has its own rule (above)
            _cam.ProportionalZoom = false;
            _cam.FeetOrbitNear = 0f;
            if (cfg.FreeCamera && !worldMap)
            {
                float origMin = _cam.MinDistance, origMax = _cam.MaxDistance;
                _cam.MinPitch = ship ? FreeSeaMinPitch : FreeMinPitch;
                _cam.MaxPitch = FreeMaxPitch;
                _cam.ProportionalZoom = true;
                _cam.CloserAtLowPitch = false;
                if (ship) { _cam.MinDistance = Mathf.Max(3f, origMin * 0.4f); _cam.MaxDistance = Mathf.Min(origMax * 2.5f, 500f); }
                else if (_cam.InteriorView) { _cam.MinDistance = 1.2f; _cam.MaxDistance = Mathf.Max(origMax * 2f, 7f); }
                else { _cam.MinDistance = FreeMinDistance; _cam.MaxDistance = origMax * 3f; _cam.FeetOrbitNear = origMin; }
            }
            OrbitCamera.FollowBehind = cfg.CameraFollowBehind;
            CameraPatches.Refresh();
            // the last view per context (land / sea / world map) comes back when the context does
            string context = worldMap ? "map" : ship ? "sea" : "land";
            if (context != _camContext)
            {
                var saved = context == "map" ? cfg.CameraMap : context == "sea" ? cfg.CameraSea : cfg.CameraLand;
                if (saved != null && saved.Length >= 3 && !_cam.InteriorView)
                {
                    _cam.Yaw = saved[0];
                    if (float.IsNaN(_cam.PitchNear)) _cam.Pitch = saved[1];
                    else if (_cam.AllowOwnAngle && saved.Length > 3 && saved[3] > 0f) { _cam.OwnAngle = true; _cam.Pitch = saved[1]; }
                    _cam.Distance = saved[2];
                }
                _camContext = context;
            }
            _cam.Pitch = Mathf.Clamp(_cam.Pitch, _cam.MinPitch, _cam.MaxPitch);
            _cam.Distance = Mathf.Clamp(_cam.Distance, _cam.MinDistance, _cam.MaxDistance);
            _cam.Snap();
            _camConfigured = true;
        }

        /// <summary>Free camera limits (OPERATION "Free camera").</summary>
        public static float FreeMinPitch = -10f, FreeSeaMinPitch = -5f, FreeMaxPitch = 85f, FreeMinDistance = 1.5f, MapMinPitch = 3f;
        string _camContext;

        /// <summary>Remembers the view of the current camera context in openvco.json (scene changes, quit).</summary>
        void SaveCameraContext()
        {
            if (_cam == null || _camContext == null) return;
            var cfg = ClientConfig.Current;
            float dist = _camInterior && _outdoorDistance > 0f ? _outdoorDistance : _cam.Distance;
            float pitch = _camInterior && _outdoorDistance > 0f ? _outdoorPitch : _cam.Pitch;
            var v = new[] { Mathf.Repeat(_cam.Yaw, 360f), pitch, dist };
            if (_camContext == "map") cfg.CameraMap = new[] { v[0], v[1], v[2], _cam.OwnAngle ? 1f : 0f }; else if (_camContext == "sea") cfg.CameraSea = v; else cfg.CameraLand = v;
            cfg.Save();
        }

        void OnApplicationQuit() => SaveCameraContext();

        /// <summary>
        /// The boarding deck (map type 6, scene 1016014): the camera turns from the captain's start towards the middle of the
        /// two decks (the map's centre), where the crews fight (vco-server-emulator BoardingRules Front), instead of keeping
        /// the last land view, which could leave it facing the open sea with the fight behind the captain (boarding audit 01).
        /// </summary>
        void FaceDeckMiddle(int sceneId)
        {
            if (_cam == null || _self == null) return;
            var g = OpenVCO.UI.UiText.IniOf("map/" + sceneId + ".ini")?.Global;
            if (g == null || g.GetInt("maptype", 0) != DeckMapType) return;
            float mx = g.GetFloat("centerx", 0) + g.GetFloat("width", 0) / 2f, mz = g.GetFloat("centerz", 0) + g.GetFloat("height", 0) / 2f;
            Vector3 d = new Vector3(mx, 0f, mz) - _self.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 1f) return;
            _cam.Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            _cam.Snap();
        }

        /// <summary>Map type of the boarding deck (map/1016014.ini maptype 6).</summary>
        const int DeckMapType = 6;

        /// <summary>Control Panel OPERATION camera options changed: limits, collision set and follow mode apply at once.</summary>
        public void ApplyCameraOptions()
        {
            OrbitCamera.FollowBehind = ClientConfig.Current.CameraFollowBehind;
            CameraPatches.Refresh();
            if (_cam != null && _self != null) ConfigureCamera();
        }

        bool _camConfigured, _camInterior;
        float _outdoorDistance, _outdoorPitch;
        /// <summary>Follow distance and view angle in interiors [fit: 95-v070-final/church-arrival vs 94-unity-final/church-*].</summary>
        public static float InteriorDistance = 3.4f, InteriorPitch = 30f;

        /// <summary>QA (AgentBridge "review id"): drops an entity's view at once and builds it again from the mirrored entity,
        /// as when the entity comes into view (a player arriving after a kill sees the corpse already lying).</summary>
        public bool RecreateView(int id)
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null || !c.World.Entities.TryGetValue(id, out var e)) return false;
            if (_views.TryGetValue(id, out var old) && old) Destroy(old.gameObject);
            _views.Remove(id);
            return View(e) != null;
        }

        /// <summary>Takes a scene down at once. Destroy alone keeps its colliders until the end of the frame, and the objects of
        /// the next scene, which arrive in the same burst as the scene change, were set on its ground: one that has no walk
        /// patch of its own under it stayed at that height (the ring of the Quanzhou Port tavern hung 1.8 m up its door after
        /// a trip from another city, owner report 2026-12-23).</summary>
        static void Leave(GameObject scene)
        {
            if (!scene) return;
            scene.SetActive(false);
            Destroy(scene);
        }

        EntityView View(Entity e)
        {
            if (e == null) return null;
            if (_views.TryGetValue(e.Id, out var v) && v)
            {
                if (v.Entity == e || v.IsSelf) return v;
                // the same scene entered again brings new entities under the old ids: the old figure stood still for good
                Destroy(v.gameObject);
            }
            v = EntityView.Create(e);
            _views[e.Id] = v;
            // zone exits: the door / gate geometry beside the marker picks as the door too (ExitDoors)
            if (e.Kind == ObjectKind.Door) ExitDoorPick.Attach(v);
            return v;
        }

        void Update()
        {
            var c = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (c == null || c.State != ClientState.InWorld) return;
            Hook(c);
            SceneEnvironment.Instance?.Tick(c.World.SceneProperties, c.World.Weather, c.World.WeatherReadAt);
            BakedLightTick();
            if (_self != null && _cam != null && (_cam.Target != _self.transform || _sizedFor == 0 && _self.IsShip && _self.Ship != null && _self.Ship.Model != null && _self.Ship.Model.Ours
                && EntityView.OceanModel(_self.Entity) == 0)) ConfigureCamera();
            ShowDiscoveryGlint();

            var kb = VcoInput.Keys;
            if (kb != null && !UI.VcoUi.Typing && VcoInput.Ctrl(kb) && VcoInput.Shift(kb))
            {
                // development keys (the original F5..F7 belong to the shortcut bar)
                if (kb.f5Key.wasPressedThisFrame) DevSail();
                if (kb.f6Key.wasPressedThisFrame) DevAttackNearestShip();
                if (kb.f7Key.wasPressedThisFrame) DevSetHour(((SceneEnvironment.Instance?.Hour ?? 12) + 3) % 24);
            }
            WorldMouse(c);
            Audio.VcoAudio.ServerBattle = _scriptBattle || c.World.Self.Int("BattleState") != 0;
            CombatTick(c);
        }

        // ---- combat: land auto-attack is the server's (3DCO / 3DCT / 3DCS), sea fire (Force Attack, auto fire) -----------

        bool _scriptBattle;
        float _nextFire, _nextSteer, _nextMark;
        /// <summary>The automatic fire also turns the ship broadside on; not once the player steers by key.</summary>
        bool _fireSteers;

        /// <summary>Land target of the server-side auto-attack (0 = none). One click on a monster sends one Interact; the
        /// server walks the character into reach and keeps swinging (audit 2, 31a.9), names the target with 3DCO and ends
        /// with 3DCT. The client only mirrors it: target frame, a ring under the target, and 3DCS when the target leaves.</summary>
        public static int AttackTarget { get; private set; }
        /// <summary>Command Window "Turn on fire automatically": fire at the selected ship whenever a battery bears,
        /// turning the ship broadside on, and pick the next hostile ship when the target sinks.</summary>
        public static bool AutoFire { get; private set; }
        /// <summary>Ship the auto fire aims at (the selection when it was switched on).</summary>
        public static int FireTarget { get; private set; }

        /// <summary>Distance (m) at which the auto fire closes in (NPC cannon ranges are 150..195 in the data).</summary>
        public float FireRange = 120f;
        /// <summary>Whole firing arc of the fitted guns in degrees, centred on the beam (server SeaEvent Arc: 90 standard / rapid,
        /// 60 howitzer, 160 buckshot; the server accepts half the arc + its slack). 90 until the server says otherwise.</summary>
        public static float FireArc = 90f;

        /// <summary>SeaEvent Arc &lt;fireAngle&gt; &lt;range&gt; &lt;slack&gt; (sent on entering a sea scene and when the guns change).</summary>
        public void SetFireArc(float arc, float range)
        {
            if (arc > 0f && arc <= 180f) FireArc = arc;
            if (range > 0f) FireRange = range;
        }

        /// <summary>Land: attack (the server walks up and keeps attacking). Kept for automation and the Command Window.</summary>
        public void StartAttack(int id)
        {
            var c = NetSession.Instance?.Client;
            if (c == null || id == 0) return;
            c.Interact(id);
        }

        /// <summary>Stops the server's auto-attack (3DCS), e.g. before the player walks elsewhere.</summary>
        public void StopAttack()
        {
            if (AttackTarget == 0) return;
            AttackTarget = 0;
            NetSession.Instance?.Client?.Command("3DCS");
        }

        /// <summary>3DCO (object 1 = the own player, second object = target): the client's selection event. A monster
        /// becomes the auto-attack target; any object (a clicked player too) becomes the selection (target frame,
        /// Command Window Exchange / Make Team / Make Friends).</summary>
        void OnCombatTarget(GameClient c, ScriptMessage m)
        {
            int id = m.SecondObjectId;
            if (id == 0)
            {
                var parts = m.Text.Trim().Split(' ');
                if (parts.Length > 1) int.TryParse(parts[1], out id);
            }
            if (id == 0) return;
            SetSelectionFunctions(id, ParseSelectionFunctions(m.Text, m.SecondObjectId != 0));
            var e = c.World.Find(id);
            // players: the server's player auto-attack (arena / duel / guild war / PK) names its target with the same 3DCO
            // as a plain selection; mark it as the attack target where an attack is what the click meant
            bool pvp = e != null && e.Category == EntityCategory.Player
                && (InArena(c) || c.World.Self.Int("PKEnable") != 0);
            // an own boarding-deck sailor (SelectState 28, the friendly arrow) is selected for a heal or buff, not attacked
            bool friendly = e != null && e.Int("SelectState", 1) == FriendlySelectState;
            // a monster by the server's sign, and a city guard that fights the player
            AttackTarget = e != null && !friendly && (World.Foes.Fights(e) || pvp) ? id : 0;
            Selected?.Invoke(id);
        }

        void OnCombatOver() => AttackTarget = 0;

        // ---- selection function list (3DCO "f f f", docs/protocol.md in the server repo) ------------------------------
        /// <summary>Function id of Force Attack in the 3DCO list (7 exchange, 8 make friends, 9 make team).</summary>
        public const int FunctionForceAttack = 6;
        /// <summary>SelectState of a friendly monster (an own boarding-deck sailor, vco-server-emulator
        /// BoardingDirectory.FriendlySelectState): MOUSE.INI state 28, the plain arrow.</summary>
        public const int FriendlySelectState = 28;
        static readonly HashSet<int> _functions = new HashSet<int>();
        /// <summary>The object the last function list belongs to.</summary>
        public static int FunctionTarget { get; private set; }

        /// <summary>The numbers after the verb (after the object id when the id is in the text, the older form).</summary>
        public static List<int> ParseSelectionFunctions(string text, bool idInSecondObject)
        {
            var list = new List<int>();
            var parts = (text ?? "").Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = idInSecondObject ? 1 : 2; i < parts.Length; i++)
                if (int.TryParse(parts[i], out int f)) list.Add(f);
            return list;
        }

        public static void SetSelectionFunctions(int id, IEnumerable<int> functions)
        {
            FunctionTarget = id;
            _functions.Clear();
            foreach (int f in functions) _functions.Add(f);
            SelectionFunctionsChanged?.Invoke();
        }

        /// <summary>True when the server enabled the function for this selection (UILogic_Main function states: a new pick
        /// clears them until the server's 3DCO arrives).</summary>
        public static bool HasFunction(int id, int function) => id != 0 && id == FunctionTarget && _functions.Contains(function);

        public static event System.Action SelectionFunctionsChanged;

        /// <summary>The own object is a ship (sea role).</summary>
        public static bool SelfAtSea => Instance != null && Instance._self != null && Instance._self.IsShip;

        /// <summary>The 0.70 Land / Sea Battle Arena scenes (a match copy: penalty-free PvP).</summary>
        public static bool InArena(GameClient c) => c != null && (c.World.SceneId == 1602401 || c.World.SceneId == 1602400);

        /// <summary>Force Attack (Command Window): attack the selected object at once (land: the server keeps attacking).</summary>
        public void ForceAttack(int id)
        {
            var c = NetSession.Instance?.Client;
            if (c == null || id == 0) return;
            if (_self != null && _self.IsShip) { c.Interact(id); FireTarget = id; }
            else c.Send(OpenVCO.Protocol.ClientPackets.Interact(id, ForceAttackOption));
        }

        /// <summary>The Interact's option byte (0x1e) of a land force attack (Ctrl+click, the Command Window): the server attacks
        /// what a plain click would talk to, e.g. a city guard to an honest captain (who turns pink for it).</summary>
        public const byte ForceAttackOption = 1;

        /// <summary>Raised when a sail click switches the automatic fire off (the Command Window prints it).</summary>
        public static event System.Action AutoFireCancelled;
        /// <summary>A move / sail order or a select click on the world by the player (mouse or AgentBridge worldclick), raised
        /// before the order is sent: Auto Navigate gives the wheel back (Game/AutoNavigator.cs).</summary>
        public static event System.Action PlayerOrder;

        public void SetAutoFire(bool on, int target)
        {
            AutoFire = on;
            _fireSteers = on;
            if (on && target != 0) FireTarget = target;
            _nextFire = 0f;
        }

        static bool Alive(Entity e) => e != null && e.Int("Dead") == 0 && e.Int("RatioHP", 100) > 0;

        void CombatTick(GameClient c)
        {
            if (_self == null) return;
            if (_self.IsShip) { AttackTarget = 0; SeaFire(c); return; }
            AutoFire = false;
            if (AttackTarget == 0) return;
            // the ground marker (DIndicator) under the auto-attack target until 3DCT
            var tv = ViewOf(AttackTarget);
            if (tv != null && Time.time >= _nextMark) { Ring(tv.transform.position); _nextMark = Time.time + 1.2f; }
        }

        void SeaFire(GameClient c)
        {
            if (!AutoFire || Time.time < _nextFire) return;
            _nextFire = Time.time + 1.2f;
            var t = FireTarget != 0 ? c.World.Find(FireTarget) : null;
            if (!Alive(t))
            {
                // "attack near pirate ships while attacking": the next hostile ship in range
                t = NearestHostileShip(c, FireRange * 1.6f);
                FireTarget = t != null ? t.Id : 0;
                if (t == null) return;
                Selected?.Invoke(t.Id);
            }
            var tv = ViewOf(t.Id);
            if (tv == null) return;
            var to = tv.transform.position - _self.transform.position;
            to.y = 0;
            float d = to.magnitude;
            var fwd = _self.transform.forward; fwd.y = 0;
            float angle = Vector3.Angle(fwd, to);
            bool right = Vector3.Cross(fwd, to).y > 0f;
            // only a battery that has guns counts (a starter ship can be armed on one side only)
            var me = c.World.Self;
            bool armedL = me.Int("S/NumCannonL", 1) > 0, armedR = me.Int("S/NumCannonR", 1) > 0;
            // the battery bears when the target is inside half the fitted arc either side of the beam (no slack: the
            // server's own slack then covers turning between this check and the shot)
            float half = Mathf.Clamp(FireArc * 0.5f, 5f, 90f);
            bool bears = Mathf.Abs(angle - 90f) <= half && (right ? armedR : armedL);
            // strictly within range, as the server (ClientSession.FireBroadside) and the 0.70/BBO dlgAutoPlay check
            if (d < FireRange && bears) { c.Interact(t.Id); return; }
            if (!_fireSteers || Time.time < _nextSteer) return;
            _nextSteer = Time.time + 3f;
            Vector3 goal;
            if (d > FireRange) goal = tv.transform.position - to.normalized * FireRange * 0.6f; // close in
            else
            {
                // turn broadside on: sail at right angles to the line of sight, on the side nearest the current heading
                var across = Vector3.Cross(Vector3.up, to).normalized;
                if (Vector3.Dot(across, fwd) < 0) across = -across;
                // keep the target on an armed side: sailing along "across", the target is to starboard when Cross > 0
                bool wantRight = armedR && (!armedL || Vector3.Cross(across, to).y > 0f);
                if ((Vector3.Cross(across, to).y > 0f) != wantRight) across = -across;
                goal = _self.transform.position + across * 60f;
            }
            HideMoveMarker(); // auto fire steers the ship now
            c.MoveTo(goal.x, goal.z);
        }

        Entity NearestHostileShip(GameClient c, float within)
        {
            if (_self == null) return null;
            Entity best = null;
            float bd = within * within;
            foreach (var e in c.World.Entities.Values)
            {
                // never an ally, a drifter or a peaceful merchant of the world map
                if (StormCloud.Is(e) || !World.Foes.GunsMayChoose(e)) continue;
                var v = ViewOf(e.Id);
                if (v == null) continue;
                float d = (v.transform.position - _self.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        // ---- mouse: OPERATION mapping (select / camera / move), focus-gated ---------------------------------------------

        int _pressButton = -1;
        Vector2 _pressPos;
        bool _dragging;
        DestinationRing _ring;
        DestinationAnchor _anchor;

        /// <summary>Entity under the cursor (cursor shape), null when none / over a window.</summary>
        public static EntityView Hovered { get; private set; }
        /// <summary>The camera button is held and the mouse moved: the cursor shows the drag ring.</summary>
        public static bool CameraDragging { get; private set; }
        static bool _uiOrbit;

        /// <summary>A window passes a camera drag through to the 3D view (windows are not draggable by default).</summary>
        public static void SetCameraDragging(bool on) { _uiOrbit = on; CameraDragging = on; }
        /// <summary>The cursor is over ground the character cannot walk on (the quill gets a red circle).</summary>
        public static bool OverBlocked { get; private set; }
        /// <summary>When set, a select click on the world is offered to this handler first (shop Buy/Sell modes cancel).</summary>
        public static System.Func<bool> WorldClickOverride;

        /// <summary>Command Window click-switch (0.70 fun.ini SetClickSwitch: Force Attack, search): after the button the cursor
        /// is the function's icon and the next select click goes to this handler (entity or null for the ground); true ends the
        /// mode. A right-button press cancels it (wn_3dwnd WM_RBUTTONDOWN, live 0.70 audit 101).</summary>
        public static System.Func<Entity, bool> ClickSwitch { get; private set; }

        public static void BeginClickSwitch(Sprite icon, System.Func<Entity, bool> handler)
        {
            ClickSwitch = handler;
            UI.VcoCursor.ClickSwitchIcon = handler != null ? icon : null;
        }

        public static void EndClickSwitch()
        {
            ClickSwitch = null;
            UI.VcoCursor.ClickSwitchIcon = null;
        }

        bool _orbitLocked;
        /// <summary>The move order of the current press went out on the button-down (MOVE-01).</summary>
        bool _movedOnPress;

        /// <summary>0.70: the cursor disappears while the camera turns and comes back where the button went down (live: the
        /// pointer stays pinned at the press point). Locking gives the orbit raw deltas; the release warps back.</summary>
        void LockOrbitCursor()
        {
            if (_orbitLocked || !UI.VcoCursor.HideWhileOrbiting) return;
            _orbitLocked = true;
            Cursor.lockState = CursorLockMode.Locked;
        }

        void UnlockOrbitCursor(Mouse mouse)
        {
            if (!_orbitLocked) return;
            _orbitLocked = false;
            Cursor.lockState = CursorLockMode.None;
            if (mouse != null) mouse.WarpCursorPosition(_pressPos);
        }

        void WorldMouse(GameClient c)
        {
            var mouse = VcoInput.MouseDevice;
            var cam = Camera.main;
            if (mouse == null || cam == null) { UnlockOrbitCursor(Mouse.current); Hovered = null; CameraDragging = false; _pressButton = -1; return; }
            Vector2 pos = mouse.position.ReadValue();
            bool overUi = PointerBlocked(pos);
            int sel = VcoInput.SelectButton, camBtn = VcoInput.CameraButton, mov = VcoInput.MoveButton;

            // hover (cursor shape)
            var ray = cam.ScreenPointToRay(pos);
            Pick(ray, c, out var hoverEntity, out var hoverGround, out bool blocked);
            Hovered = overUi ? null : hoverEntity;
            OverBlocked = !overUi && hoverEntity == null && blocked && _self != null && !_self.IsShip;

            // Home: the world map's default view again
            var homeKeys = VcoInput.Keys;
            if (homeKeys != null && !UI.VcoUi.Typing && _cam != null && homeKeys.homeKey.wasPressedThisFrame) _cam.ResetView();
            // the first time a player tilts the world map's view: one line on how to get the usual one back
            if (_camContext == "map" && _cam != null && _cam.OwnAngle && !ClientConfig.Current.MapViewHintSeen
                && UI.GameUi.Instance?.Screen is UI.HudScreen mapHud)
            {
                ClientConfig.Current.MapViewHintSeen = true;
                mapHud.ShowPrompt("Your own view of the sea: it stays when you zoom. Home brings the usual view back.", 6f);
            }

            // wheel zoom
            float wheel = mouse.scroll.ReadValue().y;
            if (!overUi && Mathf.Abs(wheel) > 0.01f && _cam != null)
            {
                // free camera: Shift + wheel tilts (wheel + drag still zooms while orbiting)
                var keys = VcoInput.Keys;
                if (ClientConfig.Current.FreeCamera && keys != null && VcoInput.Shift(keys)) _cam.Tilt(Mathf.Sign(wheel) * 5f);
                else _cam.Zoom(Mathf.Sign(wheel) * Mathf.Max(1f, Mathf.Abs(wheel) / 120f));
            }

            // press
            for (int b = 0; b < 3 && _pressButton < 0; b++)
            {
                var btn = VcoInput.Button(mouse, b);
                if (btn == null || !btn.wasPressedThisFrame) continue;
                if (b == 2 && ClickSwitch != null) EndClickSwitch();
                if (overUi) continue;
                // a picked-up item (sticky item move): a left press on the world is its "dropped outside" action (discard
                // asked first, unequip, remove the shortcut), a right press cancels (ItemSlot.TickHeld); neither reaches
                // the world
                if (UI.ItemSlot.Held != null)
                {
                    if (UI.ItemPickup.WorldPress(true, b == 0, b == 2) == UI.PickupAction.Outside) UI.ItemSlot.DropHeldOutside();
                    continue;
                }
                if (b != sel && b != camBtn && b != mov) continue;
                _pressButton = b; _pressPos = pos; _dragging = false; _movedOnPress = false;
                // Soldier96 rc8 MOVE-01: a walk order goes out when the move button goes down, not when it comes up again, which
                // added the whole click (~100-200 ms) to every move [inference: the 0.70 feel; not measured on the original].
                // Only when the button cannot start a camera drag and nothing is under the cursor to select.
                if (b == mov && mov != camBtn && hoverEntity == null && RoomUse == null && ClickSwitch == null && WorldClickOverride == null)
                {
                    _movedOnPress = true;
                    _nextHeldCourse = Time.unscaledTime + 0.5f;
                    _heldCoursePos = pos;
                    if (_self != null && _self.IsShip) SailClick(c, ray);
                    else if (hoverGround.HasValue) OrderMove(c, hoverGround.Value);
                }
            }
            if (_pressButton < 0) { CameraDragging = _uiOrbit; return; }
            var held = VcoInput.Button(mouse, _pressButton);
            if (held != null && held.isPressed)
            {
                // no camera turn while an icon is on the cursor (Soldier96 rc6 SKILL-01: dragging icons rotated the camera)
                if (_pressButton == camBtn && _cam != null && UI.ItemSlot.Dragging == null)
                {
                    if (!_dragging && (pos - _pressPos).sqrMagnitude > 16f) { _dragging = true; LockOrbitCursor(); }
                    if (_dragging) _cam.Orbit(mouse.delta.ReadValue());
                }
                CameraDragging = _dragging;
                // the move button held down at sea: the bow follows the cursor (SEA-13)
                if (_movedOnPress && !overUi && _self != null && _self.IsShip && Time.unscaledTime >= _nextHeldCourse
                    && (pos - _heldCoursePos).sqrMagnitude > 64f)
                {
                    _nextHeldCourse = Time.unscaledTime + 0.4f;
                    _heldCoursePos = pos;
                    SailClick(c, ray);
                }
                return;
            }
            // release
            int button = _pressButton;
            _pressButton = -1;
            CameraDragging = false;
            UnlockOrbitCursor(mouse);
            if (_dragging) { _dragging = false; return; }
            if (overUi) return;
            if (button == sel)
            {
                if (ClickSwitch != null)
                {
                    if (ClickSwitch(hoverEntity != null ? hoverEntity.Entity : null)) EndClickSwitch();
                    return;
                }
                if (WorldClickOverride != null && WorldClickOverride()) return;
                if (RoomUse != null)
                {
                    // the server walks him there and decides whether anything happens
                    PlayerOrder?.Invoke();
                    StopAttack();
                    HideMoveMarker();
                    c.Say("/room use " + _roomUse);
                    return;
                }
                if (hoverEntity != null)
                {
                    SelectClick(c, hoverEntity);
                    return;
                }
                if (button != mov) return;
            }
            if (button == mov)
            {
                if (_movedOnPress) { _movedOnPress = false; return; }
                if (hoverEntity != null && button == sel) return;
                if (_self != null && _self.IsShip) SailClick(c, ray);
                else if (hoverGround.HasValue) OrderMove(c, hoverGround.Value);
            }
        }

        /// <summary>A select click on an entity: selection, then (land) one Interact - a monster or a player the rules let
        /// you fight is attacked (the server walks up and keeps swinging), an NPC talks, a gathering object is worked.</summary>
        void SelectClick(GameClient c, EntityView hoverEntity)
        {
            var e = hoverEntity.Entity;
            PlayerOrder?.Invoke();
            // a click on a person / monster / object on land is a new order (walk up, talk, attack): the old target goes;
            // at sea a ship click only selects and the course holds
            if (_self == null || !_self.IsShip) HideMoveMarker();
            if (e.Kind != ObjectKind.Goods) Selected?.Invoke(e.Id); // an article has no portrait to show
            // a low view on the world map shows ships and ports far beyond the default view: a click there marks the ship, or
            // sets the course towards the port; it starts no chase or voyage across half the map
            if (TooFarOnMap(hoverEntity))
            {
                var eye = Camera.main;
                if (!hoverEntity.IsShip && eye != null) SailClick(c, new Ray(eye.transform.position, hoverEntity.transform.position - eye.transform.position));
                return;
            }
            // at sea a left click on a ship only selects it (Force Attack / auto fire attack it, second audit 18)
            // on the world map a click on an NPC ship engages it: the server moves the fight offshore (SeaWorld.Ocean)
            // at sea too the original 0.70 client sends one Interact for a ship click (live 2026-12-06): the server answers
            // with 3DCO and the selection's function list (Force Attack 6 for an NPC ship or an attackable player), and on
            // an NPC ship it opens fire; on the world map the fight moves offshore (SeaWorld.Ocean)
            if (_self != null && _self.IsShip && hoverEntity.IsShip)
            {
                c.Interact(e);
                return;
            }
            // Ctrl+click on land is the force attack: one Interact with the option byte set, no walk-up talk (a guard is
            // attacked; the server walks up and keeps swinging)
            if (_self != null && !_self.IsShip && VcoInput.Ctrl(VcoInput.Keys) && e.Id != _self.Entity.Id)
            {
                if (!Alive(c.World.Self) || !Alive(e)) return;
                UI.GameUi.Instance?.Panel<UI.NpcDialogPanel>().Hide();
                c.Send(OpenVCO.Protocol.ClientPackets.Interact(e.Id, ForceAttackOption));
                return;
            }
            // Talk only on arrival. The same NPC object kind also covers resource nodes,
            // so use the dialogue cursor (SelectState 23), not the kind alone.
            if (_self != null && !_self.IsShip && UI.AutoPilot.IsDialogueNpc(e))
            {
                if (!Alive(c.World.Self) || !Alive(e)) return;
                StopAttack();
                UI.GameUi.Instance?.Panel<UI.NpcDialogPanel>().Hide();
                UI.AutoPilot.Instance.ApproachNpc(e);
                return;
            }
            // one Interact: on a monster the server walks up and keeps attacking (3DCO .. 3DCT); on a gathering
            // object (SelectState 8/9/12) it walks over and gathers until the player moves
            c.Interact(e);
        }

        /// <summary>QA (AgentBridge "worldclick x y"): a select click at a screen point (top-left origin) through the same
        /// picking and click handling as the mouse; returns what was hit.</summary>
        public string ClickAtScreen(float x, float y)
        {
            var c = NetSession.Instance?.Client;
            var cam = Camera.main;
            if (c == null || cam == null) return "no client";
            var pos = new Vector2(x, Screen.height - y);
            Pick(cam.ScreenPointToRay(pos), c, out var hoverEntity, out var hoverGround, out _);
            if (ClickSwitch != null)
            {
                // as the mouse: a click-switch (Force Attack, an item used on a target) takes the click first
                var target = hoverEntity != null ? hoverEntity.Entity : null;
                if (ClickSwitch(target)) EndClickSwitch();
                return "switch " + (target != null ? target.Id + " " + target.Name : "ground");
            }
            if (hoverEntity != null) { SelectClick(c, hoverEntity); return "entity " + hoverEntity.Entity.Id + " " + hoverEntity.Entity.Name; }
            if (hoverGround != null) return "ground " + hoverGround.Value.x.ToString("0.0") + " " + hoverGround.Value.z.ToString("0.0");
            return "nothing";
        }

        /// <summary>QA (AgentBridge "pickat x y"): what the cursor would hover at a screen point (top-left origin): the entity,
        /// its SelectState (5: the door cursor) and whether a zone exit was picked by its door / gate (ExitDoors); no click.</summary>
        public string PickAtScreen(float x, float y)
        {
            var c = NetSession.Instance?.Client;
            var cam = Camera.main;
            if (c == null || cam == null) return "no client";
            var ray = cam.ScreenPointToRay(new Vector2(x, Screen.height - y));
            Pick(ray, c, out var e, out var g, out bool blocked);
            if (e == null) return g != null ? "ground " + g.Value.x.ToString("0.0") + " " + g.Value.z.ToString("0.0") + (blocked ? " blocked" : "") : "nothing";
            string how = "";
            if (e.Entity.Kind == ObjectKind.Door)
            {
                var pick = e.GetComponentInChildren<ExitDoorPick>();
                bool onMarker = false, onBox = false;
                foreach (var h in Physics.RaycastAll(ray, 4000f))
                {
                    if (h.collider.GetComponentInParent<EntityView>() != e) continue;
                    if (h.collider.GetComponent<ExitDoorPick>() != null) onBox = true; else onMarker = true;
                }
                how = onMarker ? " via marker" : onBox ? (pick != null && pick.FromGeometry ? " via door geometry box" : " via marker-area box") : " via door wall";
            }
            return "entity " + e.Entity.Id + " " + e.Entity.Name + " kind " + e.Entity.Kind + " select " + e.Entity.Int("SelectState", 1) + how;
        }

        // Area maps share the manual movement path. The server resolves obstacles and
        // sends successive legs, so keep the marker on the requested goal, not the next leg.
        public void MoveFromAreaMap(Vector2 point)
        {
            var c = NetSession.Instance?.Client;
            if (Loading || _self == null || c == null || !c.World.InScene || c.World.SceneId != _loadedScene
                || _loadedScene / 1000 == 1000 || !Alive(c.World.Self)) return;
            var ray = new Ray(new Vector3(point.x, 2000f, point.y), Vector3.down);
            if (_self.IsShip)
            {
                SailClick(c, ray);
                return;
            }
            // Project onto the walk patch, including under NPCs and building roofs.
            Pick(ray, c, out _, out var ground, out _);
            if (ground.HasValue) OrderMove(c, ground.Value);
            else (UI.GameUi.Instance?.Screen as UI.HudScreen)?.ShowPrompt("You cannot walk there.");
        }

        void OrderMove(GameClient c, Vector3 goal)
        {
            PlayerOrder?.Invoke();
            if (_self != null && _self.IsShip)
            {
                // A manual course takes the helm back from automatic broadside steering.
                if (AutoFire) { SetAutoFire(false, 0); AutoFireCancelled?.Invoke(); }
                LastSailTarget = goal;
            }
            else { StopAttack(); _nextMark = 0f; }
            c.MoveTo(goal.x, goal.z);
            MoveMarker(goal);
        }

        /// <summary>Move button held at sea: when the next course may be given, and where the cursor was at the last one.</summary>
        float _nextHeldCourse;
        Vector2 _heldCoursePos;

        /// <summary>A sail order at the sea point under the ray (mouse move click at sea).</summary>
        void SailClick(GameClient c, Ray ray)
        {
            var plane = new Plane(Vector3.up, new Vector3(0, OceanWaves.SeaLevel, 0));
            if (!plane.Raycast(ray, out float d)) return;
            var p = ray.GetPoint(d);
            // a low view on the world map reaches to the horizon, where a pixel is miles: the click gives the course, and the
            // ship goes no farther than a click in the default view could send it
            if (_self != null && _loadedScene / 1000 == 1000)
            {
                var off = p - _self.transform.position;
                off.y = 0f;
                if (off.magnitude > MapClickReach)
                {
                    p = _self.transform.position + off.normalized * MapClickReach;
                    p.y = OceanWaves.SeaLevel;
                    ray = new Ray(p + Vector3.up * 0.5f, Vector3.down);
                    d = 0.5f;
                }
            }
            // never steer onto land: a click on an island sails to the last open water on the way there
            if (SailTarget(ray, d, ref p)) OrderMove(c, p);
        }

        bool TooFarOnMap(EntityView view)
        {
            if (_loadedScene / 1000 != 1000 || _self == null || !_self.IsShip || _cam == null || !_cam.OwnAngle) return false;
            var off = view.transform.position - _self.transform.position;
            off.y = 0f;
            return off.magnitude > MapPickReach;
        }

        /// <summary>World map at the player's own angle: farther ships are only marked, not chased (world units) [estimate: the
        /// far corners of the default view lie about 45 away].</summary>
        public static float MapPickReach = 60f;

        /// <summary>World map: farthest a click sends the ship (world units) [estimate: about the top corner of the default view].</summary>
        public static float MapClickReach = 40f;

        /// <summary>QA (AgentBridge "sailclick x y"): a move click at sea at a screen point (top-left origin), as the mouse.</summary>
        public string SailClickAtScreen(float x, float y)
        {
            var c = NetSession.Instance?.Client;
            var cam = Camera.main;
            if (c == null || cam == null || _self == null || !_self.IsShip) return "not at sea";
            SailClick(c, cam.ScreenPointToRay(new Vector2(x, Screen.height - y)));
            return "sail " + LastSailTarget.x.ToString("0.0") + " " + LastSailTarget.z.ToString("0.0");
        }

        public Vector3? MoveDestination => MoveMarkerShown ? _anchor.transform.position : (Vector3?)null;

        /// <summary>QA: the move-order anchor is on screen.</summary>
        public bool MoveMarkerShown => _anchor != null && _anchor.gameObject.activeSelf;

        static readonly RaycastHit[] LandHits = new RaycastHit[16];

        /// <summary>Where the last sail click sent the ship (after the land check; automation).</summary>
        public static Vector3 LastSailTarget { get; private set; }

        /// <summary>Land (island geometry above the sea) at this sea position?</summary>
        static bool LandAt(float x, float z)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(x, 500f, z), Vector3.down, LandHits, 1000f);
            for (int i = 0; i < n; i++)
                if (LandHits[i].point.y > OceanWaves.SeaLevel + 0.05f && LandHits[i].collider.GetComponent<LandSurface>() != null) return true;
            return false;
        }

        /// <summary>Click-to-sail target: the sea point under the cursor, or, when the cursor is on land (an island in front of
        /// the sea plane, or the sea point lies under land), the last water point on the line from the ship. False when none.</summary>
        bool SailTarget(Ray ray, float seaDistance, ref Vector3 p)
        {
            bool land = LandAt(p.x, p.z);
            if (!land && Physics.Raycast(ray, out var hit, seaDistance) && hit.collider.GetComponent<LandSurface>() != null && hit.point.y > OceanWaves.SeaLevel + 0.05f)
            {
                land = true;
                p = new Vector3(hit.point.x, OceanWaves.SeaLevel, hit.point.z);
            }
            if (!land) return true;
            if (_self == null) return false;
            var from = _self.transform.position;
            for (int i = 1; i <= 40; i++)
            {
                var q = Vector3.Lerp(p, from, i / 40f);
                if (!LandAt(q.x, q.z))
                {
                    if ((q - from).sqrMagnitude < 1f) break;
                    p = new Vector3(q.x, OceanWaves.SeaLevel, q.z);
                    return true;
                }
            }
            (UI.GameUi.Instance?.Screen as UI.HudScreen)?.ShowPrompt("You cannot sail onto land.");
            return false;
        }

        void Ring(Vector3 p)
        {
            if (_ring == null) _ring = DestinationRing.Create();
            _ring.Show(p);
        }

        /// <summary>The original's move-order indicator (goto.GM, the turning anchor) at a walk / sail target, land and sea;
        /// it replaces the previous one and goes when the player arrives, stops or gives another order.</summary>
        void MoveMarker(Vector3 p)
        {
            if (_anchor == null) _anchor = DestinationAnchor.Create();
            _anchor.Show(p, _self != null ? _self.transform : null, _self != null && _self.IsShip, _self != null && EntityView.OceanModel(_self.Entity) != 0);
        }

        internal void HideMoveMarker()
        {
            if (_anchor != null) _anchor.Hide();
        }

        /// <summary>What a click under the pointer uses in a room of our own (RoomClick), or null.</summary>
        public static OpenVCO.Formats.Scenes.RoomTrigger RoomUse { get; private set; }

        static string _roomUse = "";

        static readonly RaycastHit[] PickHits = new RaycastHit[32];

        void Pick(Ray ray, GameClient c, out EntityView target, out Vector3? ground, out bool blocked)
        {
            target = null; ground = null; blocked = false;
            int n = Physics.RaycastNonAlloc(ray, PickHits, 4000f);
            float best = float.MaxValue, bestGround = float.MaxValue, bestAny = float.MaxValue;
            Vector3 anyPoint = default;
            bool anyScenery = false;
            EntityView doorBox = null, lying = null;
            float bestLying = float.MaxValue, lyingOff = float.MaxValue;
            ExitDoorPick doorPick = null;
            float doorBoxDistance = float.MaxValue, bestUse = float.MaxValue;
            Rooms.RoomClick use = null;
            for (int i = 0; i < n; i++)
            {
                var h = PickHits[i];
                if (h.collider.TryGetComponent<Rooms.RoomClick>(out var click))
                {
                    if (h.distance < bestUse && click.Now != null) { bestUse = h.distance; use = click; }
                    continue;
                }
                var ev = h.collider.GetComponentInParent<EntityView>();
                // a zone exit's invisible pick box (ExitDoors, e26fb09) is decided after the loop: it reaches over the floor,
                // benches and townsfolk in front of the exit and must not turn those clicks into "walk through the door"
                var boxPick = ev != null ? h.collider.GetComponent<ExitDoorPick>() : null;
                if (boxPick != null)
                {
                    if (h.distance < doorBoxDistance) { doorBoxDistance = h.distance; doorBox = ev; doorPick = boxPick; }
                    continue;
                }
                if (ev != null)
                {
                    // Player ships inherit SelectState 0 from their captains, but share the
                    // Ship category with NPCs and flotsam. Only allow zero for the player kinds.
                    var entity = ev.Entity;
                    int sel = entity.Int("SelectState", 1);
                    bool playerShip = entity.Kind == ObjectKind.SeaPlayer || entity.Kind == ObjectKind.OceanPlayer;
                    if ((sel < 1 || sel > 32) && entity.Category != EntityCategory.Player
                        && !(playerShip && sel == 0 && entity.Int("Dead") == 0)) continue;
                    // a corpse (Dead, lying) is not picked: no attack cursor or name plate, the click walks to the ground
                    if (ev.IsCorpse) continue;
                    // an article on the ground never takes the click from anybody standing over or behind it
                    if (entity.Kind == ObjectKind.Goods)
                    {
                        // the one nearest to the pointer: a crate's round pick volume reaches over what lies behind it
                        float off = Vector3.Cross(ray.direction, h.collider.bounds.center - ray.origin).magnitude;
                        if (off < lyingOff) { lyingOff = off; bestLying = h.distance; lying = ev; }
                        continue;
                    }
                    if (ev.Entity.Id != c.World.Self.Id && h.distance < best) { best = h.distance; target = ev; }
                    continue;
                }
                if (h.distance < bestAny)
                {
                    bestAny = h.distance;
                    anyPoint = h.point;
                    anyScenery = h.collider.GetComponent<WalkSurface>() == null && !h.collider.isTrigger;
                }
                if (h.collider.GetComponent<WalkSurface>() != null && h.distance < bestGround) { bestGround = h.distance; ground = h.point; }
            }
            // it does win over a door marker, whose wide pick volume would swallow what lies in the doorway
            if (lying != null && bestLying < bestAny + 1f && (target == null || target.Entity.Category == EntityCategory.Door)) { target = lying; best = bestLying; }
            blocked = ground == null || bestAny + 0.5f < bestGround;
            // a lever or chest of a room of ours, unless somebody stands before it
            RoomUse = use != null && (use.Above ? target == null : bestUse < best) && bestUse < bestGround + 0.5f ? use.Now : null;
            _roomUse = RoomUse != null ? use.Name : "";
            if (RoomUse != null) { target = null; blocked = false; return; }
            // the door box counts only where the ray finds no floor, or meets the floor inside the box's own footprint
            // (the doorway itself); a floor point in front of or beside the exit stays a walk
            if (target == null && doorBox != null)
            {
                var box = doorPick.WorldBox;
                bool inDoorway = ground is Vector3 g && g.x >= box.min.x - 0.3f && g.x <= box.max.x + 0.3f
                                 && g.z >= box.min.z - 0.3f && g.z <= box.max.z + 0.3f;
                if (ground == null || inDoorway)
                {
                    target = doorBox;
                    blocked = false;
                }
            }
            // the first thing the ray meets is a wall, gate or house front beside a zone exit: that is the door (ExitDoors)
            if (target == null && anyScenery && (ground == null || bestAny + 0.05f < bestGround))
            {
                var door = ExitDoors.DoorAt(anyPoint);
                if (door != null) { target = door; blocked = false; }
            }
        }

        /// <summary>Raised with the entity id when the player clicks an entity (the UI's target frame).</summary>
        public static event System.Action<int> Selected;
        /// <summary>Chooses a target without a word to the server (TAB): what is done to it goes with the order.</summary>
        public static void Choose(int id) => Selected?.Invoke(id);

        /// <summary>The last entity the player selected (auto play's "Auto-Attack" lock keeps to its kind).</summary>
        public static int LastSelected { get; private set; }

        static WorldController() => Selected += id => LastSelected = id;

        /// <summary>Set by the UI: true when the pointer is over a window (world clicks are ignored).</summary>
        public static System.Func<bool> PointerOverUi;

        static bool PointerBlocked(Vector2 p) => PointerOverUi != null ? PointerOverUi() : GameFlow.DevGui && p.x < 440 && p.y < 240;

        // ---- dev / automation entry points (also used from script eval) -------------------------------------------------

        /// <summary>Leave port for the scene's sea, or come ashore from a sea scene (server "/sail").</summary>
        public void DevSail() => NetSession.Instance?.Client?.Say("/sail");

        /// <summary>Sail to a sea position (same as clicking the sea there).</summary>
        public void DevSailTo(float x, float z) => NetSession.Instance?.Client?.MoveTo(x, z);

        /// <summary>Attack (click) the nearest NPC ship; returns its id or 0.</summary>
        public int DevAttackNearestShip()
        {
            var c = NetSession.Instance?.Client;
            if (c == null) return 0;
            var self = c.World.Self.PositionAt(GameClient.Now);
            Entity best = null; float bd = float.MaxValue;
            foreach (var e in c.World.Entities.Values)
            {
                if (e.Kind != ObjectKind.SeaNpc && e.Kind != ObjectKind.OceanNpc || StormCloud.Is(e)) continue;
                if (e.Int("Dead") != 0) continue;
                var p = e.PositionAt(GameClient.Now);
                float d = (p.X - self.X) * (p.X - self.X) + (p.Z - self.Z) * (p.Z - self.Z);
                if (d < bd) { bd = d; best = e; }
            }
            if (best == null) return 0;
            c.Interact(best);
            return best.Id;
        }

        /// <summary>Local preview of another hour (sky, fog, tint, sea; the baked COL set changes on the next scene load).</summary>
        public void DevSetHour(int hour)
        {
            var env = SceneEnvironment.Ensure();
            env.HourOverride = ((hour % 24) + 24) % 24;
        }

        /// <summary>Local sky preview: 3 sunny, 4 cloudy, 5 heavy cloud, without the city's weather; null back to the server's.</summary>
        public void DevSetWeather(int? weather)
        {
            SceneEnvironment.Ensure().WeatherOverride = weather;
        }

        public string DevStatus()
        {
            var c = NetSession.Instance?.Client;
            if (c == null) return "no client";
            var p = c.World.Self.PositionAt(GameClient.Now);
            var ships = c.World.Entities.Values.Where(e => e.Kind == ObjectKind.SeaNpc).Select(e => $"{e.Id}:{e.Name}@{e.X:0},{e.Z:0} dead={e.Int("Dead")} hp={e.Int("RatioShipHP")}");
            return $"scene {c.World.SceneId} loaded {_loadedScene} self kind {c.World.Self.Kind} model {c.World.Self.Model} at {p.X:0.0},{p.Z:0.0} hour {SceneEnvironment.Instance?.Hour} views {_views.Count} ships [{string.Join("; ", ships)}] fx {CombatFx.Instance?.Broadsides}/{CombatFx.Instance?.Volleys}";
        }
    }
}

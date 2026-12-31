using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Formats.Navigation;
using OpenVCO.Game;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Ambient townsfolk in city, dock and tavern scenes (OpenVCO addition: 0.70 had walkers only on the login harbour,
    /// 1001000.ini [NPCn]; docs/city-life.md). A client-side cosmetic crowd like that harbour's: every client draws its own,
    /// the server knows nothing of them and carries no load. What the server gives: the lines they say ("TownLife Gossip":
    /// gossip about real bots and players, market news, culture lines), the scene's seats ("TownLife Seats") and sitting on
    /// one ("TownLife Sit n").
    ///
    /// People: 0.70 NPC models of the port's culture (<see cref="TownCultures"/>), in roles - walkers and couples, gentry,
    /// children by day, guards on patrol, dock porters carrying between the Docker and the warehouses, shipwrights at the
    /// Shipyard Boss, stall keepers by the shop NPCs; in taverns drinkers at the tables, patrons at the bar, a barmaid, a
    /// singer and dancers. They walk on the scene's land grid (never through walls or water) along smoothed, jittered routes
    /// with their own lane and pace, avoid one another, bots and players (predictive side-stepping, yielding, separation),
    /// stop to look around, meet in pairs or threes to talk facing each other, and sit on free seats. Fewer at night. A
    /// click on one turns them to the player with a short speech bubble; a click on a free seat walks the player there and
    /// sits him down. Seated players and bots are lifted onto their seat.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed partial class TownLife : MonoBehaviour
    {
        public static TownLife Instance { get; private set; }

        // ---- tuning knobs (docs/city-life.md "Tuning") --------------------------------------------------------------------
        /// <summary>Off: no townsfolk at all.</summary>
        public static bool Enabled = true;
        /// <summary>Townsfolk per place at the busiest hour; TownDay says how many of them the hour leaves (taverns fill in the evening).</summary>
        public static int CityCount = 20, DockCount = 16, TavernCount = 12, TavernCornerCount = 5;
        /// <summary>Never more than this many in a scene (the performance budget).</summary>
        public static int HardCap = 26;
        /// <summary>New townsfolk appear this far from the player (m), out of view where possible; beyond DespawnRange they go.</summary>
        public static float SpawnMin = 12f, SpawnMax = 45f, DespawnRange = 75f, ShowRange = 65f;
        /// <summary>Pace (m/s) range of a walker; children run.</summary>
        public static float MinPace = 1.0f, MaxPace = 1.45f;
        /// <summary>The natural speed of walking0 / running0 (the clip is sped up or slowed to the pace).</summary>
        public static float WalkClipSpeed = 1.4f, RunClipSpeed = 3.2f;
        /// <summary>Body radius (m) for avoidance and separation.</summary>
        public static float BodyRadius = 0.32f;
        /// <summary>How far the model origin goes below the seat surface when seated (sitting0 is drawn from the hips).</summary>
        public static float SeatDrop = 0.0f;
        /// <summary>Where the hips (bone 0, Bip01) go on a seat, per seat kind: x = forward of the seat point along the sitter's facing,
        /// y = above the seat surface (m). The model is placed so its sitting0 hips land there, whatever the rig draws the hips at.</summary>
        public static readonly Dictionary<string, Vector2> SeatFit = new Dictionary<string, Vector2>
        {
            { "bench", new Vector2(-0.04f, 0.10f) }, { "chair", new Vector2(-0.04f, 0.10f) }, { "stool", new Vector2(0f, 0.10f) }, { "floor", new Vector2(0.04f, 0.08f) },
        };
        /// <summary>The sitting clips. On the floor the 0.70 sitting0 of AskSit (legs out, one knee up). On benches, chairs and stools
        /// the 0.70 seated clip sitting7 of the same man.an / woman.an rigs (ActionSet 7 of mainman.ani / mainwoman.ani and the
        /// NPC .ani files is seated throughout: thighs level, knees bent, feet on the floor, back upright, a slow idle), for
        /// townsfolk as their clip and for players and bots laid over their own sitting clip (ActorAnimator.Overlay).</summary>
        public static string FloorSitClip = "sitting0", ChairSitClip = "sitting7";
        /// <summary>Seconds to blend into and out of the chair pose (sitting down, standing up).</summary>
        public static float SitBlendTime = .92f;
        /// <summary>Props from the 0.70 objects folder: the wine bottle 4000219 ("酒瓶") in a drinker's right hand (label s_weapon),
        /// the goods crate 4000299 ("货物", drawn tumbling in the sea in 0.70) squared up and carried in front with both hands.
        /// 0.70 has no carry clip (man.ani / woman.ani: no load or carry set; the login harbour's NPCs carry nothing), so the
        /// porter's arms are posed after the animation: see Carry().</summary>
        public const int BottleModel = 4000219, CrateModel = 4000299;
        public static float CrateSize = 0.38f;
        /// <summary>A front carry, as a dock hand holds a bale or crate: the load against the belly, below the chest, the hands
        /// on its lower sides with the fingers under it, the elbows bent and the upper arms close to the body, the back leaning
        /// a little back against the weight, and shorter, slower steps. CarryAt: the load's centre from the shoulders' bone
        /// (the clavicles' parent) in the bearer's frame (right, up, forward), m. CarryGrip: the palm's gap to the load's side;
        /// CarryWrist: the wrist behind and CarryLow below the load's centre; CarryElbow: where the elbows point (right / out,
        /// up, forward); CarryLean: the back's lean (degrees) over the spine bones; CarryPace: the walking pace factor.</summary>
        public static Vector3 CarryAt = new Vector3(0f, -0.38f, 0.29f), CarryElbow = new Vector3(0.6f, -1f, -0.5f);
        /// <summary>The hands: CarryFinger, where the fingers point (right / out, up, forward); CarryPalm, the hand bone's local
        /// axis out of the palm; CarryPalmTo, where the palm faces (right / out, up, forward).</summary>
        public static Vector3 CarryFinger = new Vector3(0f, -0.35f, 1f), CarryPalm = new Vector3(0f, 0f, -1f), CarryPalmTo = new Vector3(-1f, 0f, 0f);
        public static bool CarryPalmOverride;
        /// <summary>How far the skin of the hands stays off the load (m): resting on it, not in it.</summary>
        public static float CarryContact = 0.002f;
        public static float CarryGrip = 0.003f, CarryWrist = 0.06f, CarryLow = 0.07f, CarryLean = 6f, CarryPace = 0.8f, CarryTilt = 0f;
        public static bool CarryArms = true;
        public static Vector3 BottleEuler = Vector3.zero, BottleOffset = Vector3.zero;
        /// <summary>A townsperson says at most one line in this many seconds to the player.</summary>
        public static float TalkCooldown = 6f;

        enum Role { Walker, Gentry, Child, Guard, Porter, Angler, Shipwright, Merchant, Drinker, BarPatron, Barmaid, Dancer, Singer, Drunk, Monk }
        enum State { Idle, Walk, Chat, Work, Sit, Talk }

        sealed partial class Seat
        {
            public int Index; public Vector3 Pos; public float Yaw; public string Kind; public Vector2 Stand; public bool Held;
            public Folk By; public GameObject Plate;
            public float FootReach = .47f;
            /// <summary>The piece of furniture it belongs to (TownFurniture), -1 for the seats of the scene itself.</summary>
            public int Prop = -1;
        }

        /// <summary>The bones a porter carries with, found once from the hand labels (s_weapon / s_weapon2, or the woman's
        /// s_rhand / s_lhand) up the bone parents: hand, forearm, upper arm; the shoulders' bone; the spine down to the hips.</summary>
        sealed class CarryRig
        {
            public readonly Vector3[] GripLocal = new Vector3[2];
            public Vector3? MouthLocal;
            public Transform Shoulders; public readonly List<Transform> Spine = new List<Transform>();
            public Transform[] Upper = new Transform[2], Fore = new Transform[2], Hand = new Transform[2], Finger = new Transform[2];
            public int[] UpperB = new int[2], ForeB = new int[2], HandB = new int[2];
            /// <summary>Per hand: how far the palm's skin is from the hand bone along CarryPalm (world m), from the skinned mesh.</summary>
            public float[] Palm = { 0.03f, 0.03f }; public string Log = ""; public int Fitted;
            /// <summary>Per hand: the hand bone's local axis out of the palm (rigs differ: found from the standing pose, where the
            /// palms face the thighs).</summary>
            public Vector3[] PalmAxis = { new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -1f) };
            public bool Ok;
        }

        sealed partial class Folk
        {
            public int Id; public Role Role; public int Model; public bool Woman;
            public GameObject Root; public ActorAnimator A; public bool Loaded, Failed;
            public Vector2 P, Vel; public float Y, GroundY, Yaw, Face, NextGround = -1f, SitUntil;
            public float Pace, Lane, Stride; public bool Runs;
            public State State; public float Until, BlockedFor; public string[] LoopNames; public bool Moving;
            public readonly List<Vector2> Route = new List<Vector2>(); public int RouteAt; public Vector2 Goal;
            public Action<Folk> Arrive;
            public Folk Leader; public Vector2? Look; public bool Speaker;
            public int CompanionSide; public float SingleFileUntil, Trail;
            public Seat Seat; public float NextSit;
            public ActorFactory.ActorData Data; public GameObject Bottle, Crate; public bool Carry, Staged; public CarryRig Rig;
            public Vector3 CrateHalf = Vector3.one * (0.38f * 0.5f);
            public int Step;
            /// <summary>A porter: Inbound brings goods from the city to a pile; Lift +1 lifts the load (pickup0), -1 sets it down;
            /// LiftAt / LiftRot: the load on the ground; Gone: walked into the city gate.</summary>
            public bool Inbound, Gone; public int Lift; public Vector3 LiftAt; public Quaternion LiftRot = Quaternion.identity;
            public float TalkedAt = -100f, LineAt = -100f, CheckAt, CheckD; public int Stuck;
            /// <summary>Avoidance: Side the committed passing side (+1 right, -1 left) kept until SideUntil; Halted: stopped to
            /// give way (standing clip, no sliding); TurnSign / Reversals: QA wiggle measure.</summary>
            public int Side; public float SideUntil; public bool Halted; public int TurnSign; public float LastYaw, TurnAt; public int Rev; public Vector2 Dodge; public float Slow = 1f, Swing; public int Chain; public string Trace = ""; public float Real; public bool GateBound;
            public float Height => Role == Role.Child ? 1.4f : 2.0f;
            public bool Busy => State == State.Talk || State == State.Sit || State == State.Work || Leader != null;
        }

        // scene
        int _scene;
        float _sceneAt;
        string _place, _culture = "";
        // the scene's monster zones (server "TownLife Zones": x, z, radius): townsfolk neither stand nor walk there (owner decision
        // 2026-12-21, server docs/city-life.md "Settled ground"); a scene the server calls "wild" gets no townsfolk at all
        readonly List<Vector3> _wild = new List<Vector3>();
        bool _zonesSeen;
        bool _gossipSeen;
        Task<NavGrid> _gridTask;
        NavGrid _grid;
        TownCultures.Pool _pool;
        int _watch; // the watch's model: the city's own soldier (server "TownWatch"), 0 = the culture's
        readonly List<Folk> _folk = new List<Folk>();
        readonly List<Seat> _seats = new List<Seat>();
        readonly List<(string Kind, string Text)> _lines = new List<(string, string)>();
        readonly HashSet<string> _said = new HashSet<string>();
        float _linesAt = -100f, _seatsAt = -100f, _poiAt = -100f, _spawnAt, _chatterAt, _songAt, _logAt;
        int _nextId;
        Transform _holder;
        GameClient _hooked;
        Action<ScriptMessage> _onScript;

        // points of interest (NPC entities of the scene)
        Vector2? _keeper, _docker, _shipyard, _market;
        /// <summary>A pile of goods on the quay: crates, barrels and sacks of the scene's own models, found by their textures.</summary>
        sealed class Pile { public Bounds Box; public readonly List<Vector2> Stands = new List<Vector2>(); }
        readonly List<Pile> _piles = new List<Pile>();
        bool _pilesDone; float _pilesRetry;
        /// <summary>The port's way into the city: the exit whose name says City (the porters' far end).</summary>
        Vector2? _gate;
        int _gateRank;
        /// <summary>Every way into town of the port with its GateRank (the porters take the best one they can reach).</summary>
        readonly List<(Vector2 P, int Rank)> _gates = new List<(Vector2 P, int Rank)>();
        static int GateRank(string name)
        {
            bool has(string w) => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            if (has("City") || has("Town")) return 3;
            if (has("Inland") || has("Suburb")) return 2;
            if (has("Tavern")) return 1;
            return 0;
        }
        /// <summary>Scene textures of goods (crate, box, barrel, sack): words in the texture name, lower case.</summary>
        /// 018s.bmp is the 0.70 crate and barrel sheet (barrel heads, crate boards) most ports share (scene/011, 024, 035, 038 ...);
        /// the others draw goods with their own sheets: Istanbul n03W012 (barrel heads), ngw004 / ngw005 (crates); London
        /// sd055 (crates and sacks), ld028 (barrels and crates); Venice zawu (market goods); Algiers br009 / br012 (barrels,
        /// crates), ssa0001.bmp (crates under canvas); Alexandria mahs009 (barrels); Las Palmas MAHSTHONIE (barrels); 1053002
        /// 119003w (crates), tj015 (bolts of cloth). A port without any (Barcelona) gets a stack of the goods model by the Docker.
        public static string[] CargoWords = { "018s.bmp", "n03w012.bmp", "ngw004.bmp", "ngw005.bmp", "sd055.bmp", "ld028.bmp", "zawu.bmp", "br009.bmp", "br012.bmp", "ssa0001.bmp", "mahs009.bmp", "mahsthonie", "119003w.bmp", "tj015.bmp" };
        /// <summary>Scene texture words that are never goods (a word above inside a longer name).</summary>
        public static string[] CargoNot = { };
        readonly List<Vector2> _shops = new List<Vector2>();
        Vector2? _danceFloor, _stage;

        // player interaction
        Folk _hoverFolk; Seat _hoverSeat;
        Folk _pressFolk; Seat _pressSeat;
        bool _cursorSet, _overrideSet;
        Vector2 _seatEntry;
        Seat _walkingToSeat; float _walkingToSeatAt, _walkingStillSince = -1f;
        static readonly Func<bool> Consume = () => true;

        // own-entity positions for avoidance (players, bots, NPCs), refreshed per frame
        readonly List<(Vector2 P, Vector2 V, bool Still)> _others = new List<(Vector2, Vector2, bool)>();

        // QA
        public static int Count => Instance != null ? Instance._folk.Count : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO TownLife]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<TownLife>();
        }

        internal static float Hour => QaHour >= 0f ? QaHour : CityWeather.HourF;
        internal static bool Night { get { float h = Hour; return h >= 21f || h < 5f; } }

        GameClient Client => GameUi.Instance != null ? GameUi.Instance.Client : null;

        // ---- scene lifecycle ------------------------------------------------------------------------------------------------

        void Update()
        {
            QaPoll(); // first: "enable 1" must still get through while the townsfolk are off
            var wc = WorldController.Instance;
            var c = Client;
            if (!Enabled || wc == null || c == null || c.World.Self == null)
            {
                if (_scene != 0) Clear();
                return;
            }
            Hook(c);
            if (wc.Loading || wc.LoadedScene == 0)
            {
                if (_scene != 0) Clear();
                return;
            }
            if (wc.LoadedScene != _scene)
            {
                Clear();
                Enter(c, wc.LoadedScene);
            }
            if (_place == null) return;
            if (_grid == null)
            {
                if (_gridTask == null || !_gridTask.IsCompleted) return;
                if (_gridTask.Status != TaskStatus.RanToCompletion || _gridTask.Result == null) { _place = null; return; }
                _grid = _gridTask.Result;
            }
            if ((!_gossipSeen || !_zonesSeen) && Time.time - _sceneAt < 4f) return;
            if (_pool == null) _pool = TownCultures.Of(_culture);
            FurnishGrid();
            if (_furnitureOnGrid || Time.time - _sceneAt > 3f) DevoutGrid();
            if (_seats.Count > 0 && !_tablesDone) FitFurniture();
            if (Time.time - _poiAt > 4f) FindPoints(wc);
            if (!_pilesDone && HasTrade && Time.time - _sceneAt > 2f && Time.time >= _pilesRetry) FindPiles();
            if ((_place == "tavern" || _keeper.HasValue || _furniture.Count > 0) && Time.time - _seatsAt > 20f) { _seatsAt = Time.time; c.Command("TownLife Seats"); }
            if (Time.time - _linesAt > 180f) { _linesAt = Time.time; c.Command("TownLife Gossip"); }

            Vector2 me = SelfPos(c);
            var selfView = wc.ViewOf(c.World.Self.Id);
            if (selfView != null) _meY = selfView.transform.position.y;
            GatherOthers(wc, c);
            GatherStrays();
            GatherDevout();
            if (HasTrade && _pilesDone) HarbourTick();
            Populate(me);
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            RhythmTick(me, dt);
            for (int i = 0; i < _folk.Count; i++) Tick(_folk[i], me, dt);
            if (!Naive && !OldWalk) Unoverlap();
            TickStrays(me, dt);
            TickCarpets(me, dt);
            TickDevout(me, dt);
            TickBirds(me, dt);
            Overheard(me);
            TickVoices(me);
            Pointer(c, me);
            SeatWalk(c, me);
            FolkWalk(c, me);
            StrayWalk(c, me);
            if (Time.time - _logAt > 60f)
            {
                _logAt = Time.time;
                Debug.Log("[OpenVCO] town life: scene " + _scene + " " + _place + " " + _culture + " folk " + _folk.Count + " seats " + _seats.Count + " lines " + _lines.Count);
            }
        }

        void Enter(GameClient c, int scene)
        {
            _scene = scene;
            _sceneAt = Time.time;
            _poiAt = Time.time - 5f;
            _spawnAt = 0f;
            _gossipSeen = false;
            _zonesSeen = false;
            _wild.Clear();
            _culture = "";
            _pool = null;
            _watch = 0;
            switch (scene % 1000)
            {
                case 1: _place = "city"; break;
                case 2: _place = "dock"; break;
                case 3 when scene == 1603003: _place = "dock"; break; // Salinas shares the Pacific scene group
                default: _place = scene >= 1000000 && scene < 2000000 && scene % 1000 > 3 ? "interior" : null; break;
            }
            if (_place == null) return;
            _holder = new GameObject("townsfolk " + scene).transform;
            _holder.SetParent(transform, false);
            string path = ClientConfig.Current.ClientPath;
            _gridTask = Task.Run(() => SceneNavigation.ForLand(path, scene));
            _linesAt = Time.time;
            _seatsAt = Time.time;
            c.Command("TownLife Devout"); // before the gossip: a church with people at prayer is kept
            c.Command("TownLife Gossip");
            c.Command("TownLife Zones");
            c.Command("TownLife Seats");
            c.Command("TownLife Props");
            AskVoices(c);
        }

        void Clear()
        {
            foreach (var f in _folk) if (f.Root != null) Destroy(f.Root);
            _folk.Clear();
            ClearSeating(); ClearActivities(); ClearFurniture(); ClearStrays(); ClearRhythm(); ClearDevout(); ClearSmoking(); _headroom = null;
            _seats.Clear();
            _lines.Clear();
            _said.Clear();
            _shops.Clear();
            _usedDoors.Clear(); _thresholds.Clear(); _doors.Clear();
            _keeper = _docker = _shipyard = _market = _danceFloor = _stage = null;
            _wild.Clear(); _zonesSeen = false;
            _walkingToFolk = null;
            _piles.Clear(); _pilesDone = false; _gate = null; _gateRank = 0;
            ResetDocks();
            _pause.Clear(); _talkOf.Clear(); _talks.Clear();
            if (_holder != null) Destroy(_holder.gameObject);
            _holder = null;
            _grid = null;
            _gridTask = null;
            _scene = 0;
            _place = null;
            _walkingToSeat = null;
            ReleasePointer();
            TownBubbles.Clear();
        }

        void Hook(GameClient c)
        {
            if (_hooked == c) return;
            if (_hooked != null && _onScript != null) _hooked.ScriptReceived -= _onScript;
            _hooked = c;
            _onScript = OnScript;
            c.ScriptReceived += _onScript;
        }

        void OnDestroy()
        {
            if (_hooked != null && _onScript != null) _hooked.ScriptReceived -= _onScript;
        }

        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        void OnScript(ScriptMessage m)
        {
            if (m == null || m.Text == null) return;
            try
            {
                if (m.Command == "TownWatch")
                {
                    var w = m.Text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (int.Parse(w[1], CultureInfo.InvariantCulture) == _scene) _watch = int.Parse(w[2], CultureInfo.InvariantCulture);
                }
                else if (m.Command == "TownGossip") OnGossip(m.Text);
                else if (m.Command == "TownSeats") OnSeats(m.Text);
                else if (m.Command == "TownZones") OnZones(m.Text);
                else if (m.Command == "TownProps") OnProps(m.Text);
                else if (m.Command == "TownDevout") OnDevout(m.Text);
                else if (m.Command == "TownVoicePlaces") OnVoicePlaces(m.Text);
                else if (m.Command == "TownVoices") OnVoices(m.Text);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] town life: " + m.Command + ": " + e.Message); }
        }

        void OnGossip(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 4) return;
            _culture = ScriptText.Untoken(w[1]);
            if (_culture == "-") _culture = "";
            string place = w[2];
            if (_scene != 0)
            {
                if (place == "tavern" || place == "city" || place == "dock") { if (_place != null) _place = place; }
                else if (place == "wild" || place == "suburb" || place == "sea")
                {
                    // no settled town (a wild island such as Lemnos): whoever was drawn before the answer goes
                    foreach (var f in _folk.ToArray()) Remove(f);
                    _place = null;
                }
                else if (_place == "interior" && _keeper.HasValue) _place = "tavern";
                else if (_place != null && _folk.Count == 0 && _devout.Count == 0) _place = null;
            }
            _lines.Clear();
            for (int i = 4; i + 1 < w.Length; i += 2) _lines.Add((w[i], ScriptText.Untoken(w[i + 1])));
            _gossipSeen = true;
            if (_pool == null || _folk.Count == 0) _pool = null;
        }

        void OnSeats(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3 || int.Parse(w[1], CultureInfo.InvariantCulture) != _scene) return;
            int count = int.Parse(w[2], CultureInfo.InvariantCulture);
            bool fresh = _seats.Count != count;
            if (fresh)
            {
                foreach (var s in _seats)
                {
                    if (s.By != null) StandUp(s.By);
                    if (s.Plate) Destroy(s.Plate);
                }
                _seats.Clear(); _tablesDone = false;
            }
            for (int i = 0, k = 3; i < count && k + 7 < w.Length; i++, k += 8)
            {
                if (fresh)
                    _seats.Add(new Seat
                    {
                        Index = i, Pos = new Vector3(F(w[k]), F(w[k + 1]), F(w[k + 2])), Yaw = int.Parse(w[k + 3], CultureInfo.InvariantCulture) / 10f,
                        Kind = w[k + 4], Stand = new Vector2(F(w[k + 5]), F(w[k + 6])),
                    });
                var seat = _seats[i];
                seat.Held = w[k + 7] == "1";
                if (seat.Held && seat.By != null) StandUp(seat.By);
            }
            if (fresh) LinkSeats();
        }

        // ---- the world around ----------------------------------------------------------------------------------------------

        static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);

        Vector2 SelfPos(GameClient c)
        {
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            return new Vector2(x, z);
        }

        void FindPoints(WorldController wc)
        {
            _poiAt = Time.time;
            _shops.Clear();
            _doors.Clear(); _thresholds.Clear(); _gates.Clear(); _tavernDoors.Clear();
            foreach (var kv in wc.Views)
            {
                var v = kv.Value;
                if (v != null && v.Entity != null && v.Entity.Category == EntityCategory.Door)
                {
                    _doors.Add(XZ(v.transform.position));
                    RegisterDoor(XZ(v.transform.position), v.Entity.Name);
                    if (_place == "dock" || _place == "city")
                    {
                        // the way into town: the city exit, else (port towns without a city scene) the inland road, else
                        // the tavern's door; never the quay's "Set sail", a dungeon or a palace
                        string dn = v.Entity.Name ?? "";
                        int rank = _place == "city" && (dn.IndexOf("Port", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            dn.IndexOf("Dock", StringComparison.OrdinalIgnoreCase) >= 0) ? 4 : GateRank(dn);
                        if (rank > 0 && rank >= _gateRank) { _gateRank = rank; _gate = XZ(v.transform.position); }
                        if (rank > 0) _gates.Add((XZ(v.transform.position), rank));
                    }
                }
                if (v == null || v.Entity == null || v.Entity.Category != EntityCategory.Npc) continue;
                string name = v.Entity.Name ?? "";
                var p = XZ(v.transform.position);
                if (name == "Warehouse Manager" || !_market.HasValue && name == "Trader") _market = p;
                if (name.Equals("Tavern Keeper", StringComparison.OrdinalIgnoreCase)) _keeper = p;
                else if (name.Equals("Docker", StringComparison.OrdinalIgnoreCase)) _docker = p;
                else if (name.Equals("Shipyard Boss", StringComparison.OrdinalIgnoreCase)) _shipyard = p;
                else if (_shops.Count < 12 && !name.EndsWith(" Board", StringComparison.Ordinal)) _shops.Add(p); // nobody keeps shop at a notice board
            }
            if (_place == "tavern" && _grid != null && !_danceFloor.HasValue)
            {
                // the dance floor: the open cell nearest the middle of the room; the singer stands by the keeper's wall
                Vector2 mid = Vector2.zero; int n = 0;
                for (int cz = 0; cz < _grid.Height; cz++)
                    for (int cx = 0; cx < _grid.Width; cx++)
                        if (_grid.IsOpen(cx, cz)) { var (x, z) = _grid.Center(cx, cz); mid += new Vector2(x, z); n++; }
                if (n > 0) mid /= n;
                _danceFloor = OpenSpot(mid, 1.6f, 8f) ?? Near(mid, 0f, 3f);
                Vector2 from = _keeper ?? mid;
                _stage = Near(from, 3f, 7f) ?? Near(from, 1, 6);
                _danceFloor ??= Near(from, 2, 6);
                _keeper ??= _stage; // service route in a room without a marked keeper
            }
        }

        /// <summary>Reads "TownZones scene count (x z radius)...": the monster zones the townsfolk keep out of.</summary>
        void OnZones(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3 || !int.TryParse(w[1], out int scene) || scene != _scene) return;
            _wild.Clear();
            for (int i = 3; i + 2 < w.Length; i += 3) _wild.Add(new Vector3(F(w[i]), F(w[i + 1]), F(w[i + 2])));
            _zonesSeen = true;
            foreach (var f in _folk.ToArray()) if (!f.Staged && InWild(f.P)) Remove(f);
        }

        /// <summary>Inside a monster zone of the scene.</summary>
        bool InWild(Vector2 p)
        {
            foreach (var z in _wild)
                if ((new Vector2(z.x, z.y) - p).sqrMagnitude < z.z * z.z) return true;
            return false;
        }

        /// <summary>Whether a walk from p along the path enters a monster zone (sampled every metre).</summary>
        bool CrossesWild(Vector2 p, List<(float X, float Z)> path)
        {
            if (_wild.Count == 0) return false;
            var from = p;
            foreach (var q in path)
            {
                var to = new Vector2(q.X, q.Z);
                int steps = Mathf.Max(1, Mathf.CeilToInt((to - from).magnitude));
                for (int k = 1; k <= steps; k++) if (InWild(Vector2.Lerp(from, to, (float)k / steps))) return true;
                from = to;
            }
            return false;
        }

        /// <summary>A walkable point near p with every point within clear m of it walkable too, searching out to range.</summary>
        Vector2? OpenSpot(Vector2 p, float clear, float range)
        {
            for (float r = 0; r <= range; r += 0.5f)
                for (int a = 0; a < 12; a++)
                {
                    float ang = a * Mathf.PI / 6f;
                    var q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                    if (!_grid.IsWalkable(q.x, q.y) || InWild(q)) continue;
                    bool ok = true;
                    for (int b = 0; b < 8 && ok; b++)
                    {
                        float bb = b * Mathf.PI / 4f;
                        ok = _grid.IsWalkable(q.x + Mathf.Cos(bb) * clear, q.y + Mathf.Sin(bb) * clear);
                    }
                    if (ok) return q;
                    if (r == 0) break;
                }
            return null;
        }

        /// <summary>A random walkable point between min and max m from p (null when none found in a few tries).</summary>
        Vector2? Near(Vector2 p, float min, float max, int tries = 14)
        {
            Vector2? fallback = null;
            for (int i = 0; i < tries; i++)
            {
                float ang = Random.value * Mathf.PI * 2f, r = Mathf.Lerp(min, max, Mathf.Sqrt(Random.value));
                var q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                var w = _grid.NearestWalkable(q.x, q.y, 3);
                if (!w.HasValue) continue;
                var s = new Vector2(w.Value.X, w.Value.Z);
                if (InWild(s)) continue;
                float d = (s - p).magnitude;
                if (d < min * 0.8f || d > max * 1.2f) continue;
                // open ground only: no dead-end alcove, doorway of a shut building, stair top or gap between stalls
                if (Naive || OldWalk || Roomy(s, Clearance) && !NearDoor(s, DoorKeepOff)) return s;
                fallback ??= s;
            }
            // tight rooms (taverns) may have no open spot at that range: take one, but never in a doorway
            return fallback.HasValue && (OldWalk || _place == "tavern" || _place == "interior") ? fallback : null;
        }

        /// <summary>Open ground (m) all round a destination: 7 of 8 directions walkable and in sight at this distance.</summary>
        public static float Clearance = 1.1f;
        /// <summary>Destinations keep this far (m) from scene doors.</summary>
        public static float DoorKeepOff = 3f;
        /// <summary>QA: how often a walker made no headway for StuckTime seconds (stepped aside or gave up its errand).</summary>
        public static int StuckEvents;
        /// <summary>QA "before": the walking of the first city-life commit (no clearance filter, giving way, unsticking or unoverlap).</summary>
        public static bool OldWalk;
        /// <summary>A walker that gets less than StuckProgress (m) closer to its goal in StuckTime (s) is stuck.</summary>
        public static float StuckTime = 2f, StuckProgress = 0.4f;
        readonly List<Vector2> _doors = new List<Vector2>();

        bool Roomy(Vector2 s, float r)
        {
            int open = 0;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                float x = s.x + Mathf.Cos(a) * r, z = s.y + Mathf.Sin(a) * r;
                if (_grid.IsWalkable(x, z) && _grid.LineOfSight(s.x, s.y, x, z)) open++;
            }
            return open >= 7;
        }

        bool NearDoor(Vector2 s, float r)
        {
            foreach (var d in _doors) if ((d - s).sqrMagnitude < r * r) return true;
            return false;
        }

        void GatherOthers(WorldController wc, GameClient c)
        {
            _others.Clear();
            double now = GameClient.Now;
            foreach (var kv in wc.Views)
            {
                var v = kv.Value;
                if (v == null || v.Entity == null || v.IsShip) continue;
                var e = v.Entity;
                if (e.Category == EntityCategory.Monster || e.Category == EntityCategory.Door) continue;
                var p = XZ(v.transform.position);
                Vector2 vel = Vector2.zero;
                bool moving = e.IsMoving(now);
                if (moving)
                {
                    var d = new Vector2(e.DestX, e.DestZ) - p;
                    if (d.sqrMagnitude > 1e-4f) vel = d.normalized * Mathf.Max(1f, e.Speed);
                }
                _others.Add((p, vel, !moving));
            }
        }

        // ---- population -----------------------------------------------------------------------------------------------------

        int Wanted()
        {
            int n;
            switch (_place)
            {
                case "city": n = OutNow(_scene == 1024001 ? Mathf.Min(CityCount, 10) : CityCount) + (_keeper.HasValue ? CornerCount : 0); break;
                case "dock": n = OutNow(DockCount); break;
                case "tavern": n = GuestsNow(TavernCount); break;
                default: return 0;
            }
            return Mathf.Min(n, HardCap);
        }

        void Populate(Vector2 me)
        {
            // gone: far away and out of view, or too many (night falls)
            int wanted = Wanted();
            for (int i = _folk.Count - 1; i >= 0; i--)
            {
                var f = _folk[i];
                if (f.Staged) continue;
                float d = (f.P - me).magnitude;
                bool far = _place != "tavern" && d > DespawnRange && !InView(f.P, f.Y);
                bool surplus = (_folk.Count > wanted || f.GoHome) && d > 30f && !InView(f.P, f.Y) && f.Role != Role.Guard;
                if (f.Failed || f.Gone || (far || surplus) && !OnDuty(f)) Remove(f);
            }
            // Reserve room while the quay geometry and shared props load.
            if (HasTrade && !_laidOut && _folk.Count >= 2 && Time.time - _sceneAt < 13f) return;
            if (HasTrade && !_laidOut && _folk.Count >= wanted - PorterLimit && Time.time - _sceneAt < 30f) return;
            if (HasTrade && _laidOut && Time.time < _nextHaul && _folk.Count >= wanted - PorterLimit && Time.time >= _spawnAt)
            {
                int vacancies = PorterLimit;
                foreach (var g in _folk) if (g.Role == Role.Porter) vacancies--;
                if (_folk.Count >= wanted - vacancies && HaulAvailable()) { _spawnAt = _nextHaul; return; }
            }
            if (_folk.Count >= wanted || Time.time < _spawnAt) return;
            _spawnAt = Time.time + (_folk.Count < wanted / 2 && Time.time - _sceneAt < 15f ? 0.05f : 0.6f);
            Spawn(me, Time.time - _sceneAt < 15f);
        }

        void Remove(Folk f)
        {
            if (f.Seat != null) { f.Seat.By = null; f.Seat = null; }
            Unpair(f);
            ForgetDevout(f);
            if (f.Shelter is Vector2 roof) ReleaseShelter(roof);
            ReleaseJob(f);
            if (f.Root != null) Destroy(f.Root);
            _folk.Remove(f);
        }

        bool InView(Vector2 p, float y)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            var vp = cam.WorldToViewportPoint(new Vector3(p.x, y + 1f, p.y));
            return vp.z > 0 && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f && vp.z < ShowRange;
        }

        Role PickRole()
        {
            int count(Role r) { int n = 0; foreach (var f in _folk) if (f.Role == r) n++; return n; }
            bool day = !Night;
            if (_place == "tavern")
            {
                if (count(Role.Barmaid) == 0 && _keeper.HasValue) return Role.Barmaid;
                if (count(Role.Singer) == 0 && _stage.HasValue) return Role.Singer;
                if (count(Role.Dancer) < (Night ? 2 : 1) && _danceFloor.HasValue) return Role.Dancer;
                if (count(Role.BarPatron) < 3 && _keeper.HasValue) return Role.BarPatron;
                return FreeSeats() > 0 ? Role.Drinker : Role.BarPatron;
            }
            if (_keeper.HasValue && count(Role.Drinker) + count(Role.BarPatron) < CornerCount)
                return FreeSeats() > 0 && Random.value < 0.6f ? Role.Drinker : Role.BarPatron;
            if (HasTrade)
            {
                if (day && count(Role.Angler) == 0 && CanFish()) return Role.Angler;
                if (Time.time >= _nextHaul && count(Role.Porter) < PorterLimit && HaulAvailable()) return Role.Porter;
                if (count(Role.Shipwright) < (day ? 2 : 1) && FreeStation() != null) return Role.Shipwright;
            }
            if (MonkDue()) return Role.Monk;
            if (_place == "dock")
            {
                if (count(Role.Guard) < 1) return Role.Guard;
                if (count(Role.Drunk) < DrunksWanted) return Role.Drunk;
                if (count(Role.Child) < 2 && PlacesForChildren && _pool.Children.Length > 0 && ChildWanted(count(Role.Child)) && Random.value < .3f) return Role.Child;
            }
            else
            {
                if (count(Role.Guard) < 2) return Role.Guard;
                if (count(Role.Drunk) < DrunksWanted) return Role.Drunk;
                if (_shops.Count > 0 && day && count(Role.Merchant) < 3) return Role.Merchant;
                if (_pool.Children.Length > 0 && ChildWanted(count(Role.Child)) && Random.value < 0.3f) return Role.Child;
                if (count(Role.Gentry) < 3 && Random.value < 0.3f) return Role.Gentry;
            }
            return Role.Walker;
        }

        int FreeSeats() { int n = 0; foreach (var s in _seats) if (!s.Held && s.By == null) n++; return n; }

        int PickModel(Role role, out bool woman)
        {
            var p = _pool;
            int[] list;
            woman = false;
            if (role == Role.Monk) return _nextMonk.Model;
            if (role == Role.Walker && LadyWanted() is int lady && lady > 0) { woman = true; return lady; }
            switch (role)
            {
                case Role.Child: list = p.Children; break;
                case Role.Guard: if (_watch > 0) return _watch; list = p.Guards; break;
                case Role.Angler: case Role.Porter: case Role.Shipwright: list = p.Workers; break;
                case Role.Gentry: case Role.Merchant: list = Random.value < 0.7f ? p.Gentry : p.Men; break;
                case Role.Drunk: list = DrunkModels(); break;
                case Role.Dancer: list = p.Dancers; woman = true; break;
                case Role.Barmaid: list = p.Women; woman = true; break;
                case Role.Singer: list = p.Men; break;
                default:
                    woman = Random.value < 0.4f;
                    list = woman ? p.Women : (Random.value < 0.3f ? p.Workers : p.Men);
                    break;
            }
            if (list == null || list.Length == 0) list = p.Men;
            return list[Random.Range(0, list.Length)];
        }

        void Spawn(Vector2 me, bool anywhere)
        {
            var role = PickRole();
            Vector2? at = null;
            bool inbound = false;
            Vector2? origin = null;
            if ((role == Role.Walker || role == Role.Gentry || role == Role.Guard || role == Role.Child || role == Role.Monk) && (!anywhere || Random.value < 0.6f))
                at = origin = FromDoor(me);
            switch (role)
            {
                case Role.Angler:
                    if (_relay) at = Near(_city.Value, 2f, 6f);
                    else at = origin = _city;
                    break;
                case Role.Porter:
                    inbound = TryOutbound(out at);
                    if (inbound) origin = at;
                    else
                    {
                        at = Near(_unload, 2f, 6f);
                        // When someone is watching the pile, relief workers
                        // enter through the gate instead of appearing beside it.
                        if (!_relay && !anywhere && at.HasValue && InView(at.Value, GroundAt(at.Value, _meY, true)))
                            at = origin = DoorFree(_city.Value) ? _city : null;
                    }
                    if (!at.HasValue) return;
                    break;
                case Role.Shipwright:
                    at = FreeStation().Stand;
                    // the bench is watched: its man comes when nobody looks, somebody else walks in meanwhile
                    if (!anywhere && InView(at.Value, GroundAt(at.Value, _meY, true))) { role = Role.Walker; at = origin = FromDoor(me); }
                    break;
                case Role.Drunk:
                    if (anywhere) at = Near(TavernSpot.Value, 3f, 11f);
                    else if (_tavernDoors.Count > 0 && DoorFree(_tavernDoors[0])) at = origin = _tavernDoors[0];
                    else if (Near(TavernSpot.Value, 3f, 14f) is Vector2 reel && !InView(reel, _meY)) at = reel;
                    if (!at.HasValue) return;
                    break;
                case Role.Merchant: at = Near(_shops[Random.Range(0, _shops.Count)], 2f, 4f); break;
                case Role.BarPatron: case Role.Barmaid: at = _keeper.HasValue ? Near(_keeper.Value, 1.5f, 4f) : null; break;
                case Role.Dancer: at = DanceSpot(); break;
                case Role.Singer: at = _stage; break;
                case Role.Drinker:
                {
                    var seat = FreeSeat(_keeper.HasValue && _place != "tavern" ? _keeper : null, 18f);
                    if (seat != null) at = seat.Stand;
                    else { role = Role.BarPatron; at = _keeper.HasValue ? Near(_keeper.Value, 1.5f, 4f) : null; }
                    break;
                }
            }
            if (_place == "tavern" && !anywhere && (role == Role.BarPatron || role == Role.Drinker) && _thresholds.Count > 0)
            {
                at = origin = FromDoor(me);
                if (!at.HasValue) return;
            }
            // merchants, and guests of a tavern in the open, walk in from a door when their place is in view
            if (_place != "tavern" && !anywhere && !origin.HasValue && role != Role.Porter && at.HasValue && InView(at.Value, GroundAt(at.Value, _meY, true)))
            {
                at = origin = FromDoor(me);
                if (!at.HasValue) return;
            }
            if (!at.HasValue && _place == "tavern") at = Near(me, 1f, 12f);
            if (!at.HasValue)
            {
                for (int i = 0; i < 8 && !at.HasValue; i++)
                {
                    var q = Near(me, anywhere ? 4f : SpawnMin, SpawnMax, 3);
                    if (q.HasValue && (anywhere || !InView(q.Value, GroundAt(q.Value, _meY, true)))) at = q; // never in view, however far
                }
            }
            if (!at.HasValue || InWild(at.Value)) return;
            var f = new Folk
            {
                Id = ++_nextId, Role = role, P = at.Value, Pace = Random.Range(MinPace, MaxPace), Lane = Random.Range(-0.6f, 0.6f),
                Stride = Random.Range(2.5f, 4.5f), Yaw = Random.Range(0f, 360f),
            };
            f.Face = f.Yaw;
            if (origin.HasValue)
            {
                _usedDoors[origin.Value] = Time.time + 4f;
                f.Origin = origin;
            }
            if (inbound) { f.Carry = f.Inbound = true; f.Face = f.Yaw = Random.Range(0f, 360f); }
            bool wanted = role == Role.Walker && LadyWanted() > 0;
            f.Model = role == Role.Child ? PickChild(f) : PickModel(role, out f.Woman);
            MaybeParasol(f, wanted);
            if (role == Role.Monk) MakeMonk(f);
            if (role == Role.Guard) f.Pace = Random.Range(0.85f, 1.05f);
            if (role == Role.Drunk) f.Pace = Random.Range(.6f, .78f);
            if (role == Role.Child) { f.Pace = Random.Range(1.8f, 2.6f); f.Runs = true; }
            if (role == Role.Gentry) f.Pace = Random.Range(0.9f, 1.15f);
            f.Y = f.GroundY = GroundAt(f.P, _meY, true);
            f.Root = new GameObject("folk " + f.Id + " " + role + " " + f.Model);
            f.Root.transform.SetParent(_holder, false);
            f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0, f.Yaw, 0));
            if (role == Role.Porter)
            {
                _nextHaul = Time.time + Random.Range(2.4f, 4.2f);
                if (inbound) TakeCityLoad(f);
            }
            if (role == Role.Shipwright) AssignStation(f);
            if (f.Station?.Hull == true) f.Y = f.GroundY = 4.81f;
            if (role == Role.Angler) EquipRod(f);
            _folk.Add(f);
            _ = Load(f);
            Begin(f, true);
            if (f.Origin.HasValue && f.Role == Role.Porter && f.State == State.Walk && f.Route.Count > 0)
            {
                var heading = f.Route[0] - f.P;
                f.Face = f.Yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
            }
            // a couple out walking: a second one at the same spot follows
            if (!f.Origin.HasValue && (role == Role.Walker || role == Role.Gentry) && _place != "tavern" && Random.value < 0.22f && _folk.Count < Wanted())
            {
                var g = new Folk
                {
                    Id = ++_nextId, Role = Role.Walker, P = f.P + new Vector2(0.8f, 0f), Pace = f.Pace, Lane = f.Lane, Stride = f.Stride, Yaw = f.Yaw,
                };
                g.Model = PickModel(Role.Walker, out g.Woman);
                MaybeParasol(g, false);
                if (!_grid.IsWalkable(g.P.x, g.P.y)) g.P = f.P;
                g.Y = g.GroundY = f.Y; g.Face = g.Yaw;
                g.Root = new GameObject("folk " + g.Id + " companion " + g.Model);
                g.Root.transform.SetParent(_holder, false);
                g.Root.transform.SetPositionAndRotation(new Vector3(g.P.x, g.Y, g.P.y), Quaternion.Euler(0, g.Yaw, 0));
                g.Leader = f;
                g.State = State.Walk;
                _folk.Add(g);
                _ = Load(g);
            }
        }

        async Task Load(Folk f)
        {
            ActorFactory.ActorData data = null;
            try { data = await ActorFactory.Instance.GetAsync(f.Model, new Dictionary<string, int>()); }
            catch (Exception) { }
            if (f.Root == null) return;
            if (data == null || !data.Drawable) { f.Failed = true; return; }
            var go = ActorFactory.Instance.Instantiate(data, f.Root.transform);
            go.name = "model " + f.Model;
            BareHands(go, data, f.Model);
            f.A = go.GetComponent<ActorAnimator>();
            f.Data = data;
            f.Loaded = true;
            if (f.Role == Role.Child) Dress(f);
            Animate(f);
            if (f.Monk != null) DressMonk(f);
            Appear(f);
            _ = AttachProps(f);
            if (f.Parasol != null) _ = OpenParasol(f);
        }

        // ---- seats: where the hips go -----------------------------------------------------------------------------------------

        static string SitClip(Seat s) => s != null && s.Ledge ? "standing0" : s != null && s.Kind == "floor" ? FloorSitClip : ChairSitClip;

        /// <summary>Whether a townsperson's rig has the clip for the seat (the man / woman rigs have both; others take neither).</summary>
        /// <summary>Hooped skirts: sitting, they stand up before the wearer like a tub. These women stay on their feet.</summary>
        static readonly HashSet<int> Hoops = new HashSet<int> { 3201004, 3201066, 3201075, 3201076 };

        static bool PoseFits(Folk f, Seat s) => !Hoops.Contains(f.Model) && (f.A == null || !f.Loaded || f.A.HasClip(SitClip(s)));

        static int HipsKey(Folk f) => f.Model * 2 + (f.Seat != null && f.Seat.Kind == "floor" ? 1 : 0);

        static Vector2 Fit(string kind) => kind != null && SeatFit.TryGetValue(kind, out var v) ? v : new Vector2(0f, 0.10f);

        /// <summary>Model root for a sitter whose hips are at local hips (model space of the unmirrored root, facing +Z).</summary>
        static Vector3 SeatRoot(Seat s, Vector3? hips)
        {
            if (!hips.HasValue) return s.Pos + Vector3.up * Drop;
            var fit = Fit(s.Kind);
            var rot = Quaternion.Euler(0f, s.Yaw, 0f);
            return s.Pos + rot * new Vector3(0f, fit.y, fit.x) - rot * hips.Value;
        }

        /// <summary>Measured sitting0 hips per townsfolk model (root space), taken once it has sat a moment.</summary>
        static readonly Dictionary<int, Vector3> SitHips = new Dictionary<int, Vector3>();

        // ---- props ----------------------------------------------------------------------------------------------------------

        static Task<ActorFactory.ActorData> _bottleData, _crateData;

        async Task AttachProps(Folk f)
        {
            bool drinker = f.Role == Role.Drinker || f.Role == Role.BarPatron;
            bool porter = f.Role == Role.Porter && f.Staged;
            if (!drinker && !porter) return;
            ActorFactory.ActorData data = null;
            try
            {
                if (drinker) data = await (_bottleData ??= ActorFactory.Instance.GetAsync(BottleModel, new Dictionary<string, int>()));
                else data = await (_crateData ??= ActorFactory.Instance.GetAsync(CrateModel, new Dictionary<string, int>()));
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] town prop: " + e.Message); }
            if (data == null || !data.Drawable || f.Root == null || f.A == null) return;
            if (drinker)
            {
                var mount = new GameObject("Wine");
                mount.transform.SetParent(f.Root.transform, false);
                var go = ActorFactory.Instance.Instantiate(data, mount.transform);
                FitBottle(go);
                mount.SetActive(false);
                f.Bottle = mount; f.Parts = null;
            }
            else
            {
                var holder = new GameObject("crate");
                holder.transform.SetParent(f.Root.transform, false);
                var go = ActorFactory.Instance.Instantiate(data, holder.transform);
                SquareUp(go, CrateSize);
                f.CrateHalf = HalfSize(holder.transform);
                holder.SetActive(f.Carry);
                f.Crate = holder; f.Parts = null;
            }
        }

        /// <summary>The 0.70 goods crate is modelled tumbling: turn its faces to the axes, centre it and scale it to size.</summary>
        static void SquareUp(GameObject model, float size)
        {
            var mf = model.GetComponentInChildren<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : model.GetComponentInChildren<SkinnedMeshRenderer>()?.sharedMesh;
            if (mesh == null) return;
            var v = mesh.vertices; var t = mesh.triangles;
            Vector3 a1 = Vector3.zero, a2 = Vector3.zero; float best1 = 0f, best2 = 0f;
            var normals = new List<(Vector3 N, float A)>();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                float area = c.magnitude;
                if (area < 1e-6f) continue;
                normals.Add((c / area, area));
                if (area > best1) { best1 = area; a1 = c / area; }
            }
            foreach (var (n, area) in normals) if (Mathf.Abs(Vector3.Dot(n, a1)) < 0.3f && area > best2) { best2 = area; a2 = n; }
            if (best2 <= 0f) return;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(a1, a2));
            var b = mesh.bounds;
            float extent = 0f;
            foreach (var p in v) extent = Mathf.Max(extent, Mathf.Abs(Vector3.Dot(p - b.center, a1)));
            float k = extent > 1e-3f ? size / (2f * extent) : 1f;
            // the mesh part may sit under the model root with its own transform: turn and scale the root about the mesh centre
            var c0 = mf != null ? mf.transform.TransformPoint(b.center) : b.center;
            var local = model.transform.InverseTransformPoint(c0);
            model.transform.localRotation = turn;
            model.transform.localScale = Vector3.one * k;
            model.transform.localPosition = -(turn * (local * k));
        }

        /// <summary>World position of a model label of a townsperson (bone matrix x bindpose x label position).</summary>
        static bool Label(Folk f, string name, out Vector3 world)
        {
            world = default;
            var bind = f.Data?.Skeleton?.Bindposes;
            var bones = f.A?.Bones;
            if (bind == null || bones == null) return false;
            foreach (var p in f.Data.Points)
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) || p.Bone < 0 || p.Bone >= bones.Count || p.Bone >= bind.Length) continue;
                world = (bones[p.Bone].localToWorldMatrix * bind[p.Bone]).MultiplyPoint3x4(p.Position);
                return true;
            }
            return false;
        }

        // ---- behaviour ------------------------------------------------------------------------------------------------------

        sealed class Talk
        {
            public readonly List<Folk> Members = new List<Folk>();
            public Vector2 Center; public float Ends, NextTurn, GiveUp; public int Speaker; public bool Started;
        }
        readonly List<Talk> _talks = new List<Talk>();
        readonly Dictionary<Folk, Talk> _talkOf = new Dictionary<Folk, Talk>();
        readonly Dictionary<Folk, float> _pause = new Dictionary<Folk, float>();

        static readonly string[] TalkClips = { "talking0", "talking0_1", "talking0_2", "talking0_3", "talking0_4", "talking0_5", "talking0_6" };
        static readonly string[] Reactions = { "nod0", "shrug0", "hehe0", "think0", "shakehead0", "nod0" };
        void Begin(Folk f, bool first)
        {
            if (f.Origin.HasValue && f.Role != Role.Porter && f.Role != Role.Angler)
            {
                if (_place == "tavern")
                {
                    if (!GoSit(f, FreeSeat(null, 18f, f)) && _keeper.HasValue) Go(f, Near(_keeper.Value, 1.5f, 3.8f), null);
                }
                else Errand(f);
                if (f.State != State.Walk) { f.Gone = true; return; }
                Vector2 heading = f.Route[Mathf.Min(1, f.Route.Count - 1)] - f.P;
                f.Face = f.Yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
                return;
            }
            if (f.Role == Role.Drinker && first)
            {
                var seat = SeatAt(f.P);
                if (seat != null && seat.By == null && !seat.Held)
                {
                    seat.By = f; f.Seat = seat; SitOn(f);
                    // At room load these guests are already at dinner.
                    if (f.Sitting != null) f.Sitting.Since -= SitBlendTime + 1;
                    return;
                }
            }
            if (first && SitsAlready(f)) return;
            if (first && (f.Role == Role.Walker || f.Role == Role.Gentry) && Random.value < 0.3f && TryChat(f)) return;
            Decide(f);
        }

        Seat SeatAt(Vector2 stand)
        {
            foreach (var s in _seats) if ((s.Stand - stand).sqrMagnitude < 0.01f) return s;
            return null;
        }

        void Decide(Folk f)
        {
            f.State = State.Idle;
            f.Speaker = false;
            f.Look = null;
            if (LeavesEdge(f) || Rhythm(f)) return;
            float r = Random.value;
            if (_place == "tavern" && Time.time >= f.LeaveAt && (f.Role == Role.Drinker || f.Role == Role.BarPatron))
            {
                foreach (var door in _thresholds)
                    if ((f.P - door).sqrMagnitude > 16f && ToDoor(f, door)) return;
                f.LeaveAt = Time.time + 22f;
            }
            switch (f.Role)
            {
                case Role.Child:
                case Role.Guard:
                    Errand(f);
                    return;
                case Role.Porter:
                {
                        Haul(f);
                    return;
                }
                case Role.Angler: Fish(f); return;
                case Role.Shipwright:
                    Shift(f);
                    return;
                case Role.Merchant:
                    if (r < 0.6f) { Pause(f, Random.Range(5f, 12f), "akimbo0", "standing0"); return; }
                    if (r < 0.9f) { Work(f, 1f, "comeon", "indicate0_f", "wave0", "talking0_1"); return; }
                    if (_shops.Count > 0) f.Look = _shops[Random.Range(0, _shops.Count)];
                    Pause(f, 4f, "standing0");
                    return;
                case Role.BarPatron:
                    if (_keeper.HasValue) f.Look = _keeper.Value;
                    if (r < 0.15f && TryChat(f)) return;
                    if (r < 0.25f && FreeSeats() > 0 && GoSit(f, FreeSeat(_place == "tavern" ? null : _keeper, 18f, f))) return;
                    if (r < 0.5f) { Pause(f, Random.Range(7f, 12f), "standing0"); return; }
                    if (r < 0.7f) { Pause(f, Random.Range(3f, 6f), TalkClips[Random.Range(0, TalkClips.Length)], "talking0"); return; }
                    if (r < 0.8f) { Work(f, 1f, "hehe0", "nod0"); return; }
                    if (r < 0.88f && _keeper.HasValue && Go(f, Near(_keeper.Value, 1.5f, 4f), null)) return;
                    Pause(f, Random.Range(3f, 7f), "standing0");
                    return;
                case Role.Barmaid:
                {
                    f.Step++;
                    if (f.Step % 2 == 1 && _keeper.HasValue)
                    {
                        if (Go(f, Near(_keeper.Value, 1f, 2.5f), g => { g.Look = _keeper.Value; Work(g, Random.Range(1f, 3f), "pickup0", "wipe0"); })) return;
                    }
                    else
                    {
                        Seat target = null;
                        foreach (var s in _seats) if ((s.By != null || s.Held) && Random.value < 0.5f) { target = s; break; }
                        if (target == null && _seats.Count > 0) target = _seats[Random.Range(0, _seats.Count)];
                        Vector2? to = target != null ? Near(target.Stand, 0.4f, 1.2f) : Near(f.P, 4f, 10f);
                        if (Go(f, to, g => { if (target != null) g.Look = XZ(target.Pos); Work(g, Random.Range(1.5f, 3f), "clean0_1", "wipe0", "pickup0"); })) return;
                    }
                    Pause(f, 3f, "standing0");
                    return;
                }
                case Role.Dancer:
                    StartDance(f);
                    return;
                case Role.Singer:
                    if (_danceFloor.HasValue) f.Look = _danceFloor.Value;
                    if (r < 0.6f) Pause(f, Random.Range(3f, 6f), TalkClips[Random.Range(1, TalkClips.Length)], "talking0");
                    else Work(f, 1f, "comeon", "wave0", "hehe0", "salute0");
                    return;
                case Role.Monk: MonkDecides(f); return;
                case Role.Drinker:
                    if (GoSit(f, FreeSeat(_place == "tavern" ? null : _keeper, 18f, f))) return;
                    f.Role = Role.BarPatron;
                    Pause(f, 2f, "standing0");
                    return;
                default:
                {
                    if (f.Leader != null) return;
                        if (r < 0.22f && f.Stops < f.Legs && TryChat(f)) return;
                    if (r < 0.35f) { Pause(f, Random.Range(2.5f, 6f), "lookaround0", "standing0"); return; }
                        if (f.Stops < f.Legs && SitOutside(f)) return;
                        if (_furniture.Count == 0 && r < 0.42f && f.Stops < f.Legs && !HasFollower(f) && _seats.Count > 0 && GoSit(f, FreeSeat(f.P, 25f))) return;
                        Errand(f);
                    return;
                }
            }
        }

        bool HasFollower(Folk f) { foreach (var g in _folk) if (g.Leader == f) return true; return false; }

        void Pause(Folk f, float seconds, params string[] clips)
        {
            f.State = State.Idle;
            f.Until = Time.time + seconds;
            Loop(f, clips);
        }

        /// <summary>Play one take and wait for both the clip and the minimum work interval.</summary>
        void Work(Folk f, float seconds, params string[] clips)
        {
            f.State = State.Work;
            float len = Once(f, clips);
            f.Until = Time.time + Mathf.Max(seconds, len);
            f.LoopNames = clips;
        }

        bool Go(Folk f, Vector2? to, Action<Folk> arrive)
        {
            if (!to.HasValue || !Plan(f, to.Value)) return false;
            f.State = State.Walk;
            f.Arrive = arrive;
            f.BlockedFor = 0;
            f.CheckAt = 0f;
            f.GateBound = false; f.Halted = false; f.Stuck = 0; f.Dodge = Vector2.zero; f.SideUntil = 0;
            WalkClip(f);
            return true;
        }

        Seat FreeSeat(Vector2? near, float range, Folk who = null)
        {
            var free = new List<Seat>();
            foreach (var s in _seats)
            {
                if (s.Held || s.By != null || !Usable(s) || RealNear(XZ(s.Pos), 0.5f)) continue;
                if (who != null && !PoseFits(who, s)) continue;
                if (near.HasValue && (XZ(s.Pos) - near.Value).sqrMagnitude > range * range) continue;
                free.Add(s);
            }
            if (_place == "tavern" && free.Count > 0 && Random.value < .8f)
            {
                var served = free.FindAll(s => s.Plate);
                if (served.Count > 0) return served[Random.Range(0, served.Count)];
            }
            return free.Count > 0 ? free[Random.Range(0, free.Count)] : null;
        }

        bool RealNear(Vector2 p, float r)
        {
            foreach (var o in _others) if ((o.P - p).sqrMagnitude < r * r) return true;
            return false;
        }

        bool GoSit(Folk f, Seat seat)
        {
            if (seat == null || seat.By != null || seat.Held || !PoseFits(f, seat)) return false;
            seat.By = f;
            f.Seat = seat;
            if (Go(f, Entry(seat, f.P), SitOn)) return true;
            seat.By = null;
            f.Seat = null;
            return false;
        }

        void SitOn(Folk f)
        {
            var seat = f.Seat;
            if (seat == null || seat.Held || RealNear(XZ(seat.Pos), 0.45f) || !PoseFits(f, seat)) { if (seat != null) seat.By = null; f.Seat = null; Decide(f); return; }
            f.State = State.Sit;
            if (f.Role != Role.Drinker && f.Role != Role.BarPatron) { f.Stops++; Remember(f); }
            if (seat.Kind != "floor")
            {
                f.Vel = Vector2.zero;
                f.Look = null;
                f.Sitting = Approach(seat, f.Root.transform);
                f.Step = 1;
                PrepareLedge(f.Sitting, f);
                f.SitUntil = Time.time + (seat.Outside ? Random.Range(SitSeconds.x, SitSeconds.y) : f.Role == Role.Drinker ? Random.Range(55f, 150f) : Random.Range(30f, 75f));
                Loop(f, "standing0");
                return;
            }
            var root = SeatRoot(seat, SitHips.TryGetValue(HipsKey(f), out var hips) ? hips : (Vector3?)null);
            f.P = XZ(root);
            f.Y = root.y;
            f.Yaw = seat.Yaw;
            f.Vel = Vector2.zero;
            string clip = SitClip(seat);
            float len = Once(f, "sitdown0");
            f.LoopNames = new[] { clip, "standing0" };
            f.Step = 0;
            f.Until = Time.time + Mathf.Max(0.4f, len);
            f.SitUntil = Time.time + (f.Role == Role.Drinker ? Random.Range(45f, 160f) : Random.Range(20f, 60f));
            Place(f, true);
        }

        void StandUp(Folk f)
        {
            var seat = f.Seat;
            if (seat != null) seat.By = null;
            if (f.State != State.Sit)
            {
                // A player claimed it before we sat. Cancel the reservation
                // without pulling the walker across the room to stand up.
                f.Seat = null; f.Arrive = null; f.Vel = Vector2.zero;
                Pause(f, 2, "standing0");
                return;
            }
            EndGesture(f);
            if (seat != null) f.P = seat.Stand;
            f.NextSit = Time.time + 90f;
            if (f.Sitting != null)
            {
                f.OffEdge = seat != null && seat.Ledge ? seat : null;
                Rise(f.Sitting);
                f.Seat = null;
                f.State = State.Work;
                f.Until = Time.time + ExitTime(f.Sitting);
                f.Look = null;
                f.Y = f.GroundY = f.Sitting.Floor.y;
                Loop(f, "standing0");
                if (f.Role == Role.Drinker && Random.value < .5f) f.Role = Role.BarPatron;
                return;
            }
            bool floor = seat != null && seat.Kind == "floor";
            f.Seat = null;
            f.Y = GroundAt(f.P, f.Y, true);
            f.State = State.Work;
            f.LoopNames = new[] { "standing0" };
            if (floor) f.Until = Time.time + Mathf.Max(0.5f, Once(f, "standup0"));
            else { Loop(f, "standing0"); f.Until = Time.time + SitBlendTime; }
            if (f.Role == Role.Drinker && Random.value < 0.5f) f.Role = Role.BarPatron;
            Place(f, true);
        }

        static float Drop
        {
            get
            {
                float g = Shader.GetGlobalFloat("_OpenVcoSeatDrop");
                return Mathf.Abs(g) > 1e-4f ? g : SeatDrop;
            }
        }

        // ---- conversation circles -------------------------------------------------------------------------------------------

        bool TryChat(Folk f)
        {
            if (_talkOf.ContainsKey(f)) return false;
            var mates = new List<Folk>();
            foreach (var g in _folk)
            {
                if (g == f || g.Busy || g.Gesture != null || g.Seat != null || g.GateBound || g.Shelter.HasValue || g.GoHome || g.Carry || _talkOf.ContainsKey(g) || g.State == State.Walk && g.Role != Role.Walker) continue;
                if (g.Role != Role.Walker && g.Role != Role.Gentry && g.Role != Role.BarPatron) continue;
                if ((g.P - f.P).sqrMagnitude > 12f * 12f) continue;
                mates.Add(g);
                if (mates.Count >= (Random.value < 0.35f ? 2 : 1)) break;
            }
            if (mates.Count == 0) return false;
            var t = new Talk();
            t.Members.Add(f);
            t.Members.AddRange(mates);
            foreach (var g in new List<Folk>(_folk)) if (g.Leader != null && t.Members.Contains(g.Leader) && !t.Members.Contains(g)) t.Members.Add(g);
            Vector2 mid = Vector2.zero;
            foreach (var m in t.Members) mid += m.P;
            mid /= t.Members.Count;
            bool wide = t.Members.Exists(m => m.Parasol != null); // room for the canopy between the heads
            var spot = OpenSpot(mid, wide ? 1.2f : 0.9f, 6f) ?? Near(mid, 0f, 3f);
            if (!spot.HasValue) return false;
            t.Center = spot.Value;
            t.GiveUp = Time.time + 25f;
            t.Ends = float.MaxValue;
            float r = (t.Members.Count == 2 ? 0.62f : 0.75f) + (wide ? 0.25f : 0f), a0 = Random.value * 360f;
            _talks.Add(t);
            for (int i = 0; i < t.Members.Count; i++)
            {
                var m = t.Members[i];
                _talkOf[m] = t;
                m.Leader = null;
                float ang = (a0 + 360f * i / t.Members.Count) * Mathf.Deg2Rad;
                var place = t.Center + new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * r;
                if (!_grid.IsWalkable(place.x, place.y)) place = t.Center + (m.P - t.Center).normalized * r;
                m.Look = t.Center;
                if (!Go(m, place, g => { if (!_talkOf.ContainsKey(g)) { Decide(g); return; } g.State = State.Chat; g.Until = float.MaxValue; g.Look = t.Center; Loop(g, "standing0"); }))
                {
                    m.State = State.Chat; m.Until = float.MaxValue; Loop(m, "standing0");
                }
            }
            return true;
        }

        void TickTalk(Talk t)
        {
            bool all = true;
            foreach (var m in t.Members) if (m.State != State.Chat && m.State != State.Talk) all = false;
            if (!t.Started)
            {
                if (all) { t.Started = true; t.Ends = Time.time + Random.Range(12f, 32f); t.NextTurn = 0; t.Speaker = Random.Range(0, t.Members.Count); }
                else if (Time.time > t.GiveUp) { EndTalk(t); return; }
                else return;
            }
            if (Time.time > t.Ends || t.Members.Count < 2) { EndTalk(t); return; }
            if (Time.time < t.NextTurn) return;
            t.NextTurn = Time.time + Random.Range(2.5f, 5f);
            t.Speaker = (t.Speaker + 1 + (t.Members.Count > 2 && Random.value < 0.4f ? 1 : 0)) % t.Members.Count;
            for (int i = 0; i < t.Members.Count; i++)
            {
                var m = t.Members[i];
                if (m.State == State.Talk) continue;
                // the speaker faces the others' middle; listeners face the speaker
                m.Look = i == t.Speaker ? t.Center : t.Members[t.Speaker].P;
                m.Speaker = i == t.Speaker;
                if (m.Speaker) Loop(m, TalkClips[Random.Range(0, TalkClips.Length)], "talking0", "standing0");
                else if (Random.value < 0.35f) { Once(m, Reactions[Random.Range(0, Reactions.Length)]); m.LoopNames = new[] { "standing0" }; m.Until = Time.time + 1.6f; }
                else Loop(m, "standing0");
            }
        }

        void EndTalk(Talk t)
        {
            _talks.Remove(t);
            foreach (var m in t.Members)
            {
                _talkOf.Remove(m);
                if (m.State == State.Chat) { m.State = State.Idle; m.Until = Time.time + Random.Range(0.2f, 1.5f); Loop(m, "standing0"); }
            }
        }

        void Unpair(Folk f)
        {
            if (_talkOf.TryGetValue(f, out var t)) { t.Members.Remove(f); _talkOf.Remove(f); if (t.Members.Count < 2) EndTalk(t); }
            foreach (var g in _folk) if (g.Leader == f) g.Leader = null;
            f.Leader = null;
            _pause.Remove(f);
        }

        // ---- motion ---------------------------------------------------------------------------------------------------------

        /// <summary>QA: straight grid paths without smoothing, lanes or avoidance (the "before" of docs/city-life.md).</summary>
        public static bool Naive;
        static readonly string[] WalkNames = { "walking0", "walk0", "running0", "standing0" };
        static readonly string[] RunNames = { "running0", "walking0", "standing0" };
        float _meY;

        void Tick(Folk f, Vector2 me, float dt)
        {
            if (f.Root == null) return;
            float dist = (f.P - me).magnitude;
            float range = OnDuty(f) ? Mathf.Max(105f, ShowRange) : ShowRange;
            bool show = f.Loaded && dist < range;
            f.RangeFade = Mathf.Clamp01((range - dist) / 6f);
            if (f.Root.activeSelf != show)
            {
                f.Root.SetActive(show);
                if (show) { Animate(f); f.Parts = null; }
            }
            if (!f.Loaded) return;
            Visibility(f, dt);
            if (f.Staged) return;
            if (f.Sitting != null && f.Sitting.Left >= 0f && Time.time >= f.Until) f.Sitting = null;
            if (CrossDoor(f, dt)) { Place(f, dt); Visibility(f, 0); return; }
            if (f.Leader != null)
            {
                Follow(f, dt);
                Place(f, dt);
                return;
            }
            switch (f.State)
            {
                case State.Walk:
                {
                    if (_pause.TryGetValue(f, out float until))
                    {
                        if (Time.time < until) break;
                        _pause.Remove(f);
                        WalkClip(f);
                    }
                        if (!Naive && !f.GateBound && !NearDoor(f.P, 3f) && (f.Role == Role.Walker || f.Role == Role.Gentry) && !_talkOf.ContainsKey(f) && Random.value < dt * 0.02f)
                    {
                        _pause[f] = Time.time + Random.Range(1.2f, 3f);
                        f.Vel = Vector2.zero;
                        Loop(f, "lookaround0", "standing0");
                        f.LoopNames = WalkNames;
                        break;
                    }
                    if (FollowRoute(f, dt))
                    {
                        var a = f.Arrive;
                        f.Arrive = null;
                        f.State = State.Idle;
                        f.Vel = Vector2.zero;
                        f.Until = Time.time + Random.Range(0.3f, 1.2f);
                        Loop(f, "standing0");
                        a?.Invoke(f);
                    }
                    break;
                }
                case State.Sit:
                    if (f.Step == 0 && Time.time >= f.Until) { f.Step = 1; Loop(f, SitClip(f.Seat), "standing0"); }
                    else if (f.Step == 1 && Time.time >= f.Until + 0.6f && f.A != null && f.A.CurrentClip == SitClip(f.Seat) && f.A.Bones.Count > 0 && !SitHips.ContainsKey(HipsKey(f)))
                        SitHips[HipsKey(f)] = f.Root.transform.InverseTransformPoint(f.A.Bones[0].position);
                    if (f.Seat != null && f.Seat.Edge && !EdgeWeather && f.SitUntil > Time.time + 14f) f.SitUntil = Time.time + Random.Range(1f, 14f);
                    if (f.Seat != null && f.Seat.Prop >= 0 && Raining && f.SitUntil > Time.time + 25f) f.SitUntil = Time.time + Random.Range(4f, 25f);
                    if (Time.time >= f.SitUntil || f.Seat != null && !PoseFits(f, f.Seat)) StandUp(f);
                    break;
                case State.Chat:
                    if (!_talkOf.ContainsKey(f)) { Decide(f); break; }
                    Separate(f, dt, 0.5f);
                    break;
                case State.Talk:
                    if (Time.time < f.Until) break;
                    if (_talkOf.ContainsKey(f)) { f.State = State.Chat; f.Until = float.MaxValue; Loop(f, "standing0"); }
                    else Decide(f);
                    break;
                case State.Work:
                    if (Time.time >= f.Until) Decide(f);
                    break;
                default:
                    if (!Planted(f)) Separate(f, dt, 1f);
                    if (Time.time >= f.Until) Decide(f);
                    break;
            }
            Place(f, dt);
        }

        bool AbortRoute(Folk f)
        {
            f.Arrive = null;
            f.GateBound = false;
            if (f.Seat != null) { f.Seat.By = null; f.Seat = null; }
            if (_talkOf.TryGetValue(f, out var talk)) EndTalk(talk);
            return true;
        }

        bool FollowRoute(Folk f, float dt)
        {
            if (f.Route.Count == 0) return AbortRoute(f);
            // Aim along the lane, not back at an exact half-metre sample
            // bypassed while overtaking someone. Advance monotonically and
            // only cut a bend if the whole chord is walkable.
            int lastCandidate = Mathf.Min(f.Route.Count - 1, f.RouteAt + 8);
            float horizon = Mathf.Clamp(f.Pace * 1.65f, 1.65f, 2.65f);
            for (int i = lastCandidate; i > f.RouteAt; --i)
            {
                var sample = f.Route[i];
                if ((sample - f.P).sqrMagnitude > horizon * horizon ||
                    !_grid.LineOfSight(f.P.x, f.P.y, sample.x, sample.y)) continue;
                f.RouteAt = i;
                break;
            }
            var to = f.Route[f.RouteAt] - f.P;
            float d = to.magnitude;
            bool last = f.RouteAt == f.Route.Count - 1;
            if (last && d < .95f && f.Slot != null && _grid.LineOfSight(f.P.x, f.P.y, f.Goal.x, f.Goal.y))
            {
                if (d < .035f) return true;
                f.Vel = to.normalized * Mathf.Min(f.Pace, Mathf.Max(.22f, d * 2f));
                f.P = Vector2.MoveTowards(f.P, f.Goal, f.Vel.magnitude * dt);
                f.Real = f.Vel.magnitude;
                Gait(f, dt);
                return false;
            }
            if (last && d < 0.2f) return true;
            // near the end but pushed off it (someone stands there, the goods are in the way) or past it: arrived, no circling
            if (Committed && last && d < 0.8f && (Vector2.Dot(f.Vel, to) < 0f || f.BlockedFor > 0.4f)) return true;
            float speed = f.Pace * (last ? Mathf.Clamp(d / 0.8f, 0.35f, 1f) : 1f) * (Carrying(f) ? CarryPace : 1f);
            var desired = to / Mathf.Max(d, 1e-3f) * speed;
            float moved = Steer(f, desired, dt, null);
            f.BlockedFor = moved < speed * 0.25f * dt ? f.BlockedFor + dt : Mathf.Max(0f, f.BlockedFor - dt);
            if (!Naive && Unstick(f)) return AbortRoute(f);
            if (f.BlockedFor > 3f)
            {
                f.BlockedFor = 0f;
                if (!Plan(f, f.Goal)) return AbortRoute(f);
            }
            Gait(f, dt);
            return false;
        }

        /// <summary>The walk clip follows the real speed; a walker that has (nearly) stopped stands instead of sliding or
        /// moonwalking, and walks on once it moves again.</summary>
        void Gait(Folk f, float dt)
        {
            if (f.A == null || !f.Loaded) return;
            float v = Committed ? f.Real : f.Vel.magnitude, clip = f.Runs ? RunClipSpeed : WalkClipSpeed;
            WalkTime += dt;
            if (Committed)
            {
                if (!f.Halted && v < HaltSpeed) { f.Halted = true; f.A.Speed = 1f; if (f.A.Play(true, "standing0") == null) f.A.Speed = 0f; }
                else if (f.Halted && v > ResumeAbove) { f.Halted = false; WalkClip(f); }
                if (!f.Halted) f.A.Speed = Mathf.Clamp(v / clip, 0.45f, 1.6f);
                else if (v > 0.05f) SlideTime += dt;
            }
            else
            {
                f.A.Speed = Mathf.Clamp(v / clip, 0.45f, 1.6f);
                if (v < clip * 0.45f * 0.6f) SlideTime += dt; // the clip plays faster than the feet move
            }
        }

        /// <summary>Nobody stands inside anybody: of two overlapping townsfolk the later one steps out (seated ones stay).</summary>
        void Unoverlap()
        {
            float floor = BodyRadius * 2f;
            for (int i = 0; i < _folk.Count; i++)
            {
                var a = _folk[i];
                if (a.Departing || a.State == State.Sit || a.Root == null) continue;
                for (int j = i + 1; j < _folk.Count; j++)
                {
                    var b = _folk[j];
                    if (b.Departing || b.State == State.Sit || b.Root == null) continue;
                    var rel = b.P - a.P;
                    float d = rel.magnitude;
                    if (d >= floor) continue;
                    var dir = d > 1e-3f ? rel / d : new Vector2(1f, 0f);
                    var np = a.P + dir * floor;
                    if (!Planted(b) && _grid.IsWalkable(np.x, np.y)) b.P = np;
                    else { np = b.P - dir * floor; if (!Planted(a) && _grid.IsWalkable(np.x, np.y)) a.P = np; }
                }
            }
        }

        /// <summary>Replan twice on a stall, then drop the errand without reporting an arrival.</summary>
        bool Unstick(Folk f)
        {
            // Measure progress along the route, not distance as the crow flies. Steps up a
            // switchback can take someone farther from the destination for several seconds.
            if (Time.time < f.CheckAt) return false;
            float remaining = (f.P - f.Route[f.RouteAt]).magnitude;
            for (int i = f.RouteAt + 1; i < f.Route.Count; ++i) remaining += (f.Route[i] - f.Route[i - 1]).magnitude;
            if (f.CheckAt <= 0f) { f.CheckAt = Time.time + StuckTime; f.CheckD = remaining; return false; }
            bool stuck = f.CheckD - remaining < StuckProgress;
            f.CheckAt = Time.time + StuckTime;
            f.CheckD = remaining;
            if (!stuck) { f.Stuck = 0; return false; }
            StuckEvents++;
            if (OldWalk) return false;
            f.BlockedFor = 0f;
            f.CheckAt = 0f;
            // Keep the destination and never fire its arrival callback on a failed path.
            if (++f.Stuck <= 2 && Plan(f, f.Goal)) return false;
            f.Stuck = 0;
            return true;
        }

        void Follow(Folk f, float dt)
        {
            var l = f.Leader;
            var gap = l.P - f.P;
            if (!_folk.Contains(l) || l.State == State.Sit || l.GateBound || gap.sqrMagnitude > 25f || f.BlockedFor > 2.5f)
            {
                // A separated pair continue independently instead of trying
                // to reach through walls or doubling back to find each other.
                f.Leader = null;
                f.Vel = Vector2.zero;
                Pause(f, Random.Range(4f, 9f), "standing0");
                return;
            }
            if (_talkOf.ContainsKey(f)) { f.Leader = null; return; }
            float yaw = l.Yaw * Mathf.Deg2Rad;
            var fwd = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            var right = new Vector2(fwd.y, -fwd.x);
            bool walking = l.State == State.Walk && !_pause.ContainsKey(l) && !l.Halted;
            if (f.CompanionSide == 0) f.CompanionSide = Vector2.Dot(gap, right) > 0f ? -1 : 1;
            // Ease into single file through a narrow point and stay there
            // until both people clear it. A flickering sight line at a corner
            // should not switch the target from one side to the other.
            var beside = l.P + right * (.91f * f.CompanionSide) - fwd * .14f;
            if (!_grid.LineOfSight(f.P.x, f.P.y, beside.x, beside.y) ||
                !_grid.LineOfSight(l.P.x, l.P.y, beside.x, beside.y))
                f.SingleFileUntil = Time.time + 1.15f;
            f.Trail = Mathf.MoveTowards(f.Trail, Time.time < f.SingleFileUntil ? 1f : 0f, dt * 1.65f);
            var target = Vector2.Lerp(beside, l.P - fwd * .94f, Mathf.SmoothStep(0f, 1f, f.Trail));

            // Match velocity between steps. Chasing a moving point at full
            // pace creates a cycle of overshooting, turning and catching up.
            // At rest either side of the leader is a good place to stand.
            var velocity = walking ? l.Vel + (target - f.P) * 1.65f : gap * 1.1f;
            float radius = f.Moving ? 1.18f : 1.58f;
            if ((!walking && gap.sqrMagnitude < radius * radius) || velocity.sqrMagnitude < .0729f)
            {
                f.Vel = f.Dodge = Vector2.zero;
                f.Real = f.BlockedFor = 0;
                f.CompanionSide = 0;
                f.Look = l.Look ?? l.P + fwd * 3f;
                if (f.Moving || f.LoopNames == null)
                {
                    f.Moving = false;
                    Loop(f, "standing0");
                }
                return;
            }
            if (!f.Moving) { f.Moving = true; f.Halted = false; WalkClip(f); }
            float moved = Steer(f, Vector2.ClampMagnitude(velocity, l.Pace * 1.35f), dt, l);
            f.BlockedFor = moved < .16f * dt ? f.BlockedFor + dt : 0f;
            Gait(f, dt);
        }

        /// <summary>Avoidance QA: Committed off = the old steering (for before / after); MaxTurn degrees a second; a walker whose
        /// way is blocked below HaltBelow of its pace stops; it walks again above ResumeAbove (m/s), stands below HaltSpeed.</summary>
        public static bool Committed = true;
        public static float DodgeEase = 2f, FaceTurn = 150f, MaxTurn = 120f, HaltBelow = 0.3f, HaltSpeed = 0.18f, ResumeAbove = 0.35f;
        public static bool WiggleLog, TrackOn;
        public static readonly List<string> Track = new List<string>();
        float _trackAt;
        public static int Reversals; public static float WalkTime, SlideTime;
        public static readonly Dictionary<string, int> RevWhy = new Dictionary<string, int>();

        float Steer(Folk f, Vector2 desired, float dt, Folk mate)
        {
            Vector2 want = desired;
            if (!Naive)
            {
                float pace = desired.magnitude;
                var fwd = pace > 1e-3f ? desired / pace : Vector2.up;
                var right = new Vector2(fwd.y, -fwd.x);
                Vector2 sep = Vector2.zero, side = Vector2.zero;
                float slow = 1f, min = BodyRadius * 2f + 0.1f;
                float own = min + f.Wide;
                void Consider(Vector2 op, Vector2 ov, bool still)
                {
                    var rel = op - f.P;
                    float d = rel.magnitude;
                    if (d > 4.5f || d < 1e-3f) return;
                    if (d < min + 0.3f) sep -= rel / d * (min + 0.3f - d) * 3f;
                    var rv = desired - ov;
                    float rv2 = rv.sqrMagnitude;
                    if (rv2 < 1e-3f) return;
                    float t = Vector2.Dot(rel, rv) / rv2;
                    if (t <= 0f || t > 2.5f) return;
                    var closest = rel - rv * t;
                    float miss = closest.magnitude;
                    // hysteresis: a walker already dodging keeps clear by a wider margin before it lets go
                    float clear = Committed && f.Side != 0 && Time.time < f.SideUntil ? min + 0.7f : min + 0.3f;
                    if (miss > clear) return;
                    float urgency = (1f - t / 2.5f) * (1f - miss / clear);
                    // pass on the right (both step the same way, head-on walkers miss each other); left when the other is there
                    float s = Vector2.Dot(closest, right) > 0.08f ? -1f : 1f;
                    if (Committed)
                    {
                        // pick a side once and keep it while the conflict lasts (and a moment after): no flip-flopping
                        if (f.Side != 0 && Time.time < f.SideUntil) s = f.Side; else f.Side = (int)s;
                        f.SideUntil = Time.time + 1.2f;
                    }
                    // A continuous response at the edge of the personal
                    // space avoids a new half-speed impulse every time a
                    // distant neighbour crosses the prediction boundary.
                    float push = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(urgency * 2.15f));
                    side += right * (s * push * 1.12f);
                    if (d < 1.5f && Vector2.Dot(rel / d, fwd) > 0.75f) slow = Mathf.Min(slow, still ? 0.55f : 0.3f);
                }
                foreach (var g in _folk)
                {
                    if (g == f || g.State == State.Sit) continue;
                    if (g == mate || g.Leader == f || f.Leader == g)
                    {
                        // a companion walks at one's side: no dodging, but bodies never overlap
                        var rel = g.P - f.P;
                        float dm = rel.magnitude;
                        if (dm < min + 0.05f && dm > 1e-3f) sep -= rel / dm * (min + 0.05f - dm) * 4f;
                        continue;
                    }
                    if ((g.P - f.P).sqrMagnitude > 20f) continue;
                    // two walkers meeting in a narrow place: the later one (higher id) gives way, stopping and stepping to its right
                    if (!OldWalk && g.State == State.Walk && f.Id > g.Id && pace > 1e-3f)
                    {
                        var rel = g.P - f.P;
                        float dd = rel.magnitude;
                        if (dd < 1.2f && dd > 1e-3f && Vector2.Dot(rel / dd, fwd) > 0.5f && Vector2.Dot(g.Vel, fwd) < 0.2f * pace)
                        {
                            slow = Mathf.Min(slow, 0.1f);
                            side += right * 0.9f;
                        }
                    }
                    min = own + g.Wide;
                    Consider(g.P, g.State == State.Walk || g.Leader != null ? g.Vel : Vector2.zero, g.State != State.Walk && g.Leader == null);
                }
                min = own;
                foreach (var o in _others) if ((o.P - f.P).sqrMagnitude < 20f) Consider(o.P, o.V, o.Still);
                foreach (var o in _furniturePoints) if ((o.P - f.P).sqrMagnitude < 12f && (f.Seat == null || f.Seat.Prop != o.Prop)) Consider(o.P, Vector2.zero, true);
                if (Committed)
                {
                    // the dodge and the slow-down ease in and out (about a third of a second): no frame-to-frame twitching
                    float k = 1f - Mathf.Exp(-DodgeEase * dt);
                    side = Vector2.ClampMagnitude(side, 1.15f);
                    f.Dodge = Vector2.Lerp(f.Dodge, side * pace + sep, k);
                    f.Slow = Mathf.Lerp(f.Slow, slow, slow < f.Slow ? 1f - Mathf.Exp(-8f * dt) : k);
                    // Keep the side step tangent to the new heading, even at
                    // a corner. An old dodge cannot drag someone backwards.
                    float forward = Mathf.Clamp(Vector2.Dot(f.Dodge, fwd), -pace * f.Slow, .2f * pace);
                    float lateral = Mathf.Clamp(Vector2.Dot(f.Dodge, right), -pace, pace);
                    want = fwd * (pace * f.Slow + forward) + right * lateral;
                }
                else want = desired * slow + side * pace + sep;
                float max = Mathf.Max(pace, 0.3f) * 1.25f;
                if (want.magnitude > max) want = want.normalized * max;
            }
            if (Committed && !Naive)
            {
                // a walker turns at a limited rate and, when it must nearly stop, stops (and waits) instead of creeping
                float pace0 = desired.magnitude;
                if (pace0 > 1e-3f && want.magnitude < pace0 * HaltBelow) want = Vector2.zero;
                float wantMag = want.magnitude;
                if (wantMag > 1e-3f && f.Vel.sqrMagnitude > 0.01f)
                {
                    // a sharp turn: slow down into it (people turn on the spot, they don't orbit their goal)
                    float cos = Vector2.Dot(f.Vel.normalized, want / wantMag);
                    wantMag *= Mathf.Lerp(0.2f, 1f, Mathf.Clamp01((cos + 0.2f) / 1.1f));
                }
                float mag = Mathf.Lerp(f.Vel.magnitude, wantMag, 1f - Mathf.Exp(-6f * dt));
                Vector2 dir;
                if (want.sqrMagnitude < 1e-6f) dir = f.Vel.sqrMagnitude > 1e-6f ? f.Vel.normalized : Vector2.zero;
                else if (f.Vel.sqrMagnitude < 0.01f) dir = want.normalized;
                else
                {
                    float from = Mathf.Atan2(f.Vel.x, f.Vel.y) * Mathf.Rad2Deg, to = Mathf.Atan2(want.x, want.y) * Mathf.Rad2Deg;
                    float turn = MaxTurn * Mathf.Lerp(3f, 1f, Mathf.Clamp01(f.Vel.magnitude / Mathf.Max(pace0, 0.5f)));
                    float a = Mathf.MoveTowardsAngle(from, to, turn * dt) * Mathf.Deg2Rad;
                    dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                }
                f.Vel = dir * mag;
            }
            else f.Vel = Vector2.Lerp(f.Vel, want, 1f - Mathf.Exp(-6f * dt));
            var np = f.P + f.Vel * dt;
            if (!_grid.IsWalkable(np.x, np.y))
            {
                var nx = new Vector2(np.x, f.P.y);
                var nz = new Vector2(f.P.x, np.y);
                if (_grid.IsWalkable(nx.x, nx.y)) np = nx;
                else if (_grid.IsWalkable(nz.x, nz.y)) np = nz;
                else { np = f.P; f.Vel *= 0.3f; }
            }
            if (!Naive)
                foreach (var g in _folk)
                {
                    if (g == f || g.State == State.Sit) continue;
                    var rel = np - g.P;
                    float d = rel.magnitude, floor = BodyRadius * 2f;
                    if (d < floor && d > 1e-3f)
                    {
                        var pushed = g.P + rel / d * floor;
                        if (_grid.IsWalkable(pushed.x, pushed.y)) np = pushed;
                    }
                }
            float moved = (np - f.P).magnitude;
            f.P = np;
            // the real speed (what the feet do): the gait follows this, not the wish, so a blocked walker never walks in place
            if (dt > 0f) f.Real = Mathf.Lerp(f.Real, moved / dt, 1f - Mathf.Exp(-10f * dt));
            return moved;
        }

        /// <summary>A standing townsperson steps aside from someone walking into them.</summary>
        void Separate(Folk f, float dt, float strength)
        {
            if (Naive) return;
            Vector2 push = Vector2.zero;
            float min = BodyRadius * 2f + 0.15f;
            foreach (var g in _folk)
            {
                if (g == f || g.State == State.Sit) continue;
                var rel = f.P - g.P;
                float d = rel.magnitude;
                if (d < min && d > 1e-3f) push += rel / d * (min - d);
            }
            foreach (var o in _others)
            {
                var rel = f.P - o.P;
                float d = rel.magnitude;
                if (d < min + 0.1f && d > 1e-3f) push += rel / d * (min + 0.1f - d);
            }
            if (push.sqrMagnitude < 1e-4f) return;
            var step = Vector2.ClampMagnitude(push * 4f * strength, 0.9f) * dt;
            var np = f.P + step;
            if (_grid.IsWalkable(np.x, np.y)) f.P = np;
        }

        bool Plan(Folk f, Vector2 goal)
        {
            List<(float X, float Z)> path;
            try { path = _grid.FindPath(f.P.x, f.P.y, goal.x, goal.y, 12000, 4); }
            catch (Exception) { path = null; }
            // the shortest way can cut through a monster zone; a porter on duty then takes the gate flood's, which goes round
            if (path != null && CrossesWild(f.P, path)) path = null;
            if (path == null && _access != null && OnDuty(f)) path = _access.Path(f.P, goal);
            if (path == null || path.Count == 0) return false;
            if (CrossesWild(f.P, path)) return false;
            var end = path[path.Count - 1];
            goal = new Vector2(end.X, end.Z);
            f.Goal = goal;
            f.Route.Clear();
            f.RouteAt = 0;
            if (Naive)
            {
                foreach (var p in path) f.Route.Add(new Vector2(p.X, p.Z));
                return true;
            }
            // control points every few metres along the grid path, pushed sideways by the walker's lane and a random
            // wobble (only where the ground is walkable and the straight line to it is clear), then a Catmull-Rom curve
            var ctrl = new List<Vector2> { f.P };
            float acc = 0f;
            var prev = f.P;
            for (int i = 0; i < path.Count; i++)
            {
                var p = new Vector2(path[i].X, path[i].Z);
                acc += (p - prev).magnitude;
                prev = p;
                bool lastPoint = i == path.Count - 1;
                if (lastPoint) break;
                var next = new Vector2(path[i + 1].X, path[i + 1].Z);
                var from = ctrl[ctrl.Count - 1];
                bool blocked = !_grid.LineOfSight(from.x, from.y, next.x, next.y);
                if (acc < f.Stride && !blocked) continue;
                acc = 0f;
                var dir = (next - from).normalized;
                var right = new Vector2(dir.y, -dir.x);
                var q = p + right * (f.Lane + Random.Range(-0.45f, 0.45f));
                if (_grid.IsWalkable(q.x, q.y) && _grid.LineOfSight(from.x, from.y, q.x, q.y) && _grid.LineOfSight(q.x, q.y, next.x, next.y)) ctrl.Add(q);
                else ctrl.Add(p);
            }
            ctrl.Add(goal);
            for (int i = 0; i < ctrl.Count - 1; i++)
            {
                Vector2 p0 = ctrl[Mathf.Max(i - 1, 0)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(i + 2, ctrl.Count - 1)];
                int steps = Mathf.Max(1, Mathf.CeilToInt((p2 - p1).magnitude / 0.5f));
                for (int s = 1; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    var q = CatmullRom(p0, p1, p2, p3, t);
                    if (!_grid.IsWalkable(q.x, q.y)) q = Vector2.Lerp(p1, p2, t);
                    f.Route.Add(q);
                }
            }
            return true;
        }

        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        static readonly RaycastHit[] Hits = new RaycastHit[32];

        static float GroundAt(Vector2 p, float refY, bool wide)
        {
            float best = float.MaxValue, y = refY;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, refY + 4f, p.y), Vector3.down, Hits, wide ? 60f : 12f);
            for (int i = 0; i < n; i++)
                if (Hits[i].distance < best && Hits[i].collider.GetComponent<WalkSurface>() != null) { best = Hits[i].distance; y = Hits[i].point.y; }
            if (best < float.MaxValue || !wide) return y;
            n = Physics.RaycastNonAlloc(new Vector3(p.x, 2000f, p.y), Vector3.down, Hits, 4000f);
            for (int i = 0; i < n; i++)
                if (Hits[i].distance < best && Hits[i].collider.GetComponent<WalkSurface>() != null) { best = Hits[i].distance; y = Hits[i].point.y; }
            return y;
        }

        void Place(Folk f, float dt)
        {
            if (f.Sitting != null) return;
            if (f.State != State.Sit && f.Station?.Hull != true && Time.time >= f.NextGround)
            {
                f.NextGround = Time.time + 0.2f;
                f.GroundY = GroundAt(f.P, f.Y, false);
            }
            if (f.State != State.Sit) f.Y = dt <= 0f ? f.GroundY : Mathf.Lerp(f.Y, f.GroundY, 1f - Mathf.Exp(-12f * dt));
            else if (f.Seat != null)
            {
                var root = SeatRoot(f.Seat, SitHips.TryGetValue(HipsKey(f), out var hips) ? hips : (Vector3?)null);
                f.P = XZ(root);
                f.Y = root.y;
            }
            float target = f.Face;
            if (f.State == State.Sit && f.Seat != null) target = f.Seat.Yaw;
            else if (f.Vel.sqrMagnitude > 0.04f) target = f.Face = Mathf.Atan2(f.Vel.x, f.Vel.y) * Mathf.Rad2Deg;
            else if (f.Look.HasValue && (f.Look.Value - f.P).sqrMagnitude > 0.01f && (f.State != State.Walk || f.Leader != null && !f.Moving))
                target = Mathf.Atan2(f.Look.Value.x - f.P.x, f.Look.Value.y - f.P.y) * Mathf.Rad2Deg;
            // The body follows a turn over several steps. A single frame's
            // fluctuating avoidance vector should never whip the torso around.
            if (Committed && f.State == State.Walk && dt > 0f)
                f.Yaw = Mathf.SmoothDampAngle(f.Yaw, target, ref f.TurnVelocity, .18f, FaceTurn * 1.45f, dt);
            else
            {
                f.TurnVelocity = 0f;
                f.Yaw = dt <= 0f ? target : Mathf.MoveTowardsAngle(f.Yaw, target, 300f * dt);
            }
            if (dt > 0f && f.State == State.Walk)
            {
                float step = Mathf.DeltaAngle(f.LastYaw, f.Yaw), rate = step / dt;
                int sign = rate > 25f ? 1 : rate < -25f ? -1 : 0;
                if (sign == f.TurnSign) f.Swing += Mathf.Abs(step);
                if (sign != 0 && sign != f.TurnSign)
                {
                    float prevSwing = f.Swing; f.Swing = Mathf.Abs(step);
                    // a wiggle: a visible turn (6 degrees or more) flips the other way within 0.6 s (slow meandering bends and tiny
                    // corrections don't count)
                    bool fast = prevSwing >= 6f && f.TurnSign != 0 && Time.time - f.TurnAt < 0.6f;
                    f.Chain = fast ? f.Chain + 1 : 0;
                    // a wiggle: three or more visible swings back and forth in a row (one dodge out and back is not one)
                    if (fast && f.Chain == 2)
                    {
                        Reversals++; f.Rev++;
                        if (WiggleLog) Debug.Log("[OpenVCO] wiggle " + f.Id + " " + f.Role + " " + f.Trace);
                        string why = f.Leader != null ? "follow" : f.Halted ? "halted" : Time.time < f.SideUntil ? "avoid" : f.Vel.magnitude < 0.45f ? "slow" : "free";
                        RevWhy[why] = (RevWhy.TryGetValue(why, out var k) ? k : 0) + 1;
                    }
                    f.TurnSign = sign; f.TurnAt = Time.time;
                }
            }
            if (WiggleLog && f.State == State.Walk && dt > 0f)
            {
                f.Trace += string.Format(CultureInfo.InvariantCulture, " | y{0:F0} v{1:F2} d({2:F2},{3:F2}) s{4:F2} side{5} h{6} pos({7:F1},{8:F1})", f.Yaw, f.Vel.magnitude, f.Dodge.x, f.Dodge.y, f.Slow, Time.time < f.SideUntil ? f.Side : 0, f.Halted ? 1 : 0, f.P.x, f.P.y);
                if (f.Trace.Length > 2400) f.Trace = f.Trace.Substring(f.Trace.Length - 2000);
            }
            f.LastYaw = f.Yaw;
            f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0f, f.Yaw, 0f));
        }

        void Place(Folk f, bool snap) => Place(f, snap ? 0f : Time.deltaTime);

        // ---- clips ----------------------------------------------------------------------------------------------------------

        void Loop(Folk f, params string[] names)
        {
            f.LoopNames = names;
            if (!f.Loaded || f.A == null) return;
            f.A.Speed = 1f;
            if (f.A.Play(true, names) == null) f.A.Play(true, "standing0");
        }

        float Once(Folk f, params string[] names)
        {
            if (!f.Loaded || f.A == null) return 1.5f;
            f.A.Speed = 1f;
            var (n, len) = f.A.PlayOnce(names);
            if (n == null) { f.A.Play(true, "standing0"); return 1.5f; }
            return Mathf.Max(0.6f, len);
        }

        void WalkClip(Folk f)
        {
            f.LoopNames = f.Runs ? RunNames : WalkNames;
            if (!f.Loaded || f.A == null) return;
            f.A.Play(true, f.LoopNames);
        }

        void Animate(Folk f)
        {
            if (f.Leader != null ? f.Moving : f.State == State.Walk && !_pause.ContainsKey(f)) WalkClip(f);
            else if (f.State == State.Sit && f.Sitting == null) Loop(f, SitClip(f.Seat), "standing0");
            else Loop(f, f.LoopNames ?? new[] { "standing0" });
        }

        // ---- the player ---------------------------------------------------------------------------------------------------

        void Pointer(GameClient c, Vector2 me)
        {
            var mouse = Mouse.current;
            var cam = Camera.main;
            _hoverFolk = null;
            _hoverSeat = null;
            _hoverStray = null;
            if (mouse == null || cam == null) { ReleasePointer(); return; }
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            Vector2 mp = mouse.position.ReadValue();
            // a seat wins over a scene door whose wide hit area covers it (Istanbul tavern: the benches by the exit)
            var hoveredView = WorldController.Hovered;
            bool overDoor = hoveredView != null && hoveredView.Entity != null && hoveredView.Entity.Category == EntityCategory.Door;
            if (!overUi && (WorldController.Hovered == null || overDoor) && !WorldController.CameraDragging)
            {
                float best = float.MaxValue;
                foreach (var f in _folk)
                {
                    if (overDoor || !f.Loaded || f.Root == null || !f.Root.activeSelf) continue;
                    var pos = f.Root.transform.position;
                    var foot = cam.WorldToScreenPoint(pos);
                    if (foot.z < 0.5f || foot.z > 40f) continue;
                    var head = cam.WorldToScreenPoint(pos + Vector3.up * (f.State == State.Sit ? f.Height * 0.7f : f.Height));
                    float h = head.y - foot.y;
                    if (h < 8f) continue;
                    float w = Mathf.Max(10f, h * 0.32f);
                    if (mp.x > foot.x - w / 2 && mp.x < foot.x + w / 2 && mp.y > foot.y && mp.y < head.y && foot.z < best) { best = foot.z; _hoverFolk = f; }
                }
                if (!overDoor) HoverDevout(cam, mp, ref best);
                if (!overDoor) HoverStray(cam, mp, ref best);
                if (_hoverStray != null) _hoverFolk = null;
                if (_hoverFolk == null && _hoverStray == null && MaySit(c))
                    foreach (var s in _seats)
                    {
                        if (s.Held || !Usable(s) || (XZ(s.Pos) - me).sqrMagnitude > 20f * 20f || RealNear(XZ(s.Pos), 0.45f)) continue;
                        var sp = cam.WorldToScreenPoint(s.Pos + Vector3.up * 0.15f);
                        if (sp.z < 0.5f) continue;
                        float r = Mathf.Clamp(600f / sp.z, 10f, 40f);
                        if (((Vector2)sp - mp).sqrMagnitude < r * r && sp.z < best) { best = sp.z; _hoverSeat = s; }
                    }
            }
            bool hover = _hoverFolk != null || _hoverSeat != null || _hoverStray != null;
            if (hover && (VcoCursor.Mode == null || _cursorSet)) { VcoCursor.Mode = _hoverSeat == null ? VcoCursor.StateForSelect(23) : VcoCursor.Use; _cursorSet = true; } // as an NPC's SelectState / the hand
            else if (!hover && _cursorSet) { VcoCursor.Mode = null; _cursorSet = false; }

            var btn = VcoInput.Button(mouse, VcoInput.SelectButton);
            if (btn == null) return;
            if (btn.wasPressedThisFrame && !hover && !overUi && _walkingToSeat != null) { _walkingToSeat.Held = false; _walkingToSeat = null; }
            // a click elsewhere calls off the walk up to a townsman
            if (btn.wasPressedThisFrame && !overUi && _walkingToFolk != null && _hoverFolk != _walkingToFolk) _walkingToFolk = null;
            if (btn.wasPressedThisFrame && !overUi && _hoverStray != _walkingToStray) _walkingToStray = null;
            if (btn.wasPressedThisFrame && hover && !overUi && WorldController.WorldClickOverride == null && WorldController.ClickSwitch == null && ItemSlot.Held == null)
            {
                _pressFolk = _hoverFolk;
                _pressSeat = _hoverSeat;
                _pressStray = _hoverStray;
                WorldController.WorldClickOverride = Consume;
                _overrideSet = true;
            }
            else if (btn.wasReleasedThisFrame && (_pressFolk != null || _pressSeat != null || _pressStray != null))
            {
                if (_pressFolk != null && _pressFolk == _hoverFolk) TalkTo(c, _pressFolk, me);
                else if (_pressSeat != null && _pressSeat == _hoverSeat) ClickSeat(c, _pressSeat, me);
                else if (_pressStray != null && _pressStray == _hoverStray) CallStray(c, _pressStray, me);
                _pressStray = null;
                _pressFolk = null;
                _pressSeat = null;
                _releaseOverride = true;
            }
        }

        /// <summary>Whether the server lets the player sit down now (ClientSession.SitOnSeat): alive and without an open stall.</summary>
        static bool MaySit(GameClient c)
        {
            var self = c.World.Self;
            return self != null && self.Int("HP", 1) > 0 && self.Int("SelectState") != 21;
        }

        bool _releaseOverride;

        void ReleasePointer()
        {
            if (_cursorSet) { VcoCursor.Mode = null; _cursorSet = false; }
            if (_overrideSet && WorldController.WorldClickOverride == Consume) WorldController.WorldClickOverride = null;
            _overrideSet = false;
            _pressFolk = null;
            _pressSeat = null;
            _pressStray = null;
        }

        void Interact(Folk f, Vector2 me)
        {
            if (AnswerDevout(f)) return;
            if (f.Departing || Time.time - f.TalkedAt < TalkCooldown) return;
            f.TalkedAt = Time.time;
            TownBubbles.Say(f.Root.transform, SayHeight(f, f.State == State.Sit ? f.Height * 0.75f : f.Height + 0.1f), LineFor(f, false), 5.5f);
            AnswerVoice(f);
            if (f.Seat != null && f.State == State.Walk) { f.Seat.By = null; f.Seat = null; }
            if (f.State == State.Sit || f.Sitting != null || f.GateBound || OnDuty(f) || f.Gesture != null) return;
            _pause.Remove(f);
            f.State = State.Talk;
            f.Vel = Vector2.zero;
            f.Look = me;
            f.Until = Time.time + 4.5f;
            if (f.Leader != null) { var l = f.Leader; f.Leader = null; if (l.State == State.Walk) { l.State = State.Idle; l.Until = Time.time + 4.5f; l.Look = f.P; Loop(l, "standing0"); } }
            Loop(f, TalkClips[Random.Range(0, TalkClips.Length)], "talking0", "standing0");
        }

        /// <summary>Talk distance (m) to a townsman: the same as to any NPC (the click on an NPC walks up to it first).</summary>
        public static float TalkDistance = OpenVCO.Bots.Navigation.NpcFinder.TalkDistance;
        Folk _walkingToFolk;
        Vector2 _walkFolkGoal;
        float _walkFolkSince;

        /// <summary>A click on a townsman: within talk distance he answers; farther the player walks up first (FolkWalk), as to an NPC.</summary>
        void TalkTo(GameClient c, Folk f, Vector2 me)
        {
            if ((f.P - me).magnitude <= TalkDistance)
            {
                _walkingToFolk = null;
                Interact(f, me);
                return;
            }
            _walkingToFolk = f;
            _walkFolkGoal = f.P;
            _walkFolkSince = Time.time;
            c.MoveTo(f.P.x, f.P.y);
        }

        /// <summary>The walk up to a clicked townsman: talks on arrival within talk distance; follows him if he walks on; gives up
        /// when he is gone, gets 30 m away, or after 20 s (another click calls it off in Pointer).</summary>
        void FolkWalk(GameClient c, Vector2 me)
        {
            var f = _walkingToFolk;
            if (f == null) return;
            float d = (f.P - me).magnitude;
            if (!_folk.Contains(f) && !OnGround(f) || f.Departing || f.Root == null || d > 30f || Time.time - _walkFolkSince > 20f) { _walkingToFolk = null; return; }
            if (d <= TalkDistance)
            {
                _walkingToFolk = null;
                if (c.World.Self.IsMoving(GameClient.Now)) c.Stop();
                Interact(f, me);
                return;
            }
            if ((f.P - _walkFolkGoal).magnitude > 2f)
            {
                _walkFolkGoal = f.P;
                c.MoveTo(f.P.x, f.P.y);
            }
        }

        void ClickSeat(GameClient c, Seat s, Vector2 me)
        {
            if (s.Held) return;
            if (s.By != null) StandUp(s.By);
            s.Held = true;
            _seatEntry = Entry(s, me);
            if ((me - _seatEntry).magnitude < (s.Kind == "bench" ? .23f : s.Ledge ? .5f : 1.0f))
            {
                c.Command("TownLife Sit " + s.Index.ToString(CultureInfo.InvariantCulture));
                return;
            }
            c.MoveTo(_seatEntry.x, _seatEntry.y);
            _walkingToSeat = s;
            _walkingToSeatAt = Time.time;
            _walkingStillSince = -1f;
        }

        void SeatWalk(GameClient c, Vector2 me)
        {
            var s = _walkingToSeat;
            if (s == null) return;
            // The server walks the player there leg by leg around corners (DestX / DestZ is only the current leg), so wait for him
            // to stop near the seat; another click on the ground (Pointer) calls it off. The server lets a sitter reach 3.5 m.
            bool moving = c.World.Self.IsMoving(GameClient.Now);
            float d = (me - _seatEntry).magnitude;
            float since = Time.time - _walkingToSeatAt;
            if (!moving && since > 0.3f && d < (s.Kind == "bench" ? .55f : s.Ledge ? 1.1f : 2.2f))
            {
                c.Command("TownLife Sit " + s.Index.ToString(CultureInfo.InvariantCulture));
                _walkingToSeat = null;
                return;
            }
            if (moving) _walkingStillSince = -1f;
            else if (_walkingStillSince < 0f) _walkingStillSince = Time.time;
            // stopped short (blocked) for 2 s, or never got there
            if (!moving && since > 1.5f && Time.time - _walkingStillSince > 2f || since > 25f) { s.Held = false; _walkingToSeat = null; }
        }

        string PickLine(bool overheard)
        {
            var byKind = new Dictionary<string, List<string>>();
            foreach (var (k, t) in _lines)
            {
                if (!byKind.TryGetValue(k, out var l)) byKind[k] = l = new List<string>();
                l.Add(t);
            }
            string here = _place == "tavern" || _keeper.HasValue && _place == "city" && Random.value < 0.3f ? "tavern" : _place == "dock" ? "dock" : "-";
            var weights = new List<(string Kind, float W)>
            {
                ("gossip", 0.30f), ("market", 0.12f), ("culture", 0.18f), (here, 0.14f), ("common", 0.12f),
            };
            if (!overheard) weights.Add(("you", 0.10f));
            if (Night) weights.Add(("night", 0.14f));
            float sum = 0f;
            foreach (var (k, w) in weights) if (byKind.ContainsKey(k)) sum += w;
            if (sum <= 0f) return TownCultures.Fallback[Random.Range(0, TownCultures.Fallback.Length)];
            float r = Random.value * sum;
            string kind = null;
            foreach (var (k, w) in weights)
            {
                if (!byKind.ContainsKey(k)) continue;
                r -= w;
                if (r <= 0f) { kind = k; break; }
            }
            if (kind == null) foreach (var (k, _) in weights) if (byKind.ContainsKey(k)) { kind = k; break; }
            var list = byKind[kind];
            var fresh = list.FindAll(t => !_said.Contains(t));
            if (fresh.Count == 0) { foreach (var t in list) _said.Remove(t); fresh = list; }
            string line = fresh[Random.Range(0, fresh.Count)];
            _said.Add(line);
            return line;
        }

        /// <summary>Now and then a townsperson in a conversation near the player is heard; the tavern singer sings.</summary>
        void Overheard(Vector2 me)
        {
            for (int i = _talks.Count - 1; i >= 0; i--) TickTalk(_talks[i]);
            if (Time.time > _chatterAt)
            {
                _chatterAt = Time.time + Random.Range(14f, 26f);
                foreach (var t in _talks)
                {
                    if (!t.Started) continue;
                    var s = t.Members[t.Speaker];
                    if ((s.P - me).magnitude > 20f || !InView(s.P, s.Y) || s.Root == null) continue;
                    TownBubbles.Say(s.Root.transform, SayHeight(s, s.Height + 0.1f), LineFor(s, true), 4.5f);
                    break;
                }
            }
            if (Time.time > _songAt)
            {
                _songAt = Time.time + Random.Range(16f, 26f);
                foreach (var f in _folk)
                    if (f.Role == Role.Singer && f.Root != null && (f.P - me).magnitude < 20f)
                        TownBubbles.Say(f.Root.transform, f.Height + 0.1f, TownCultures.Songs[Random.Range(0, TownCultures.Songs.Length)], 6f);
            }
        }

        void LateUpdate()
        {
            if (_releaseOverride)
            {
                _releaseOverride = false;
                if (WorldController.WorldClickOverride == Consume) WorldController.WorldClickOverride = null;
                _overrideSet = false;
            }
            if (_late == null) { _late = gameObject.AddComponent<TownLifeLate>(); _late.Owner = this; }
        }

        TownLifeLate _late;

        /// <summary>After every ActorAnimator has posed its bones this frame (TownLifeLate, execution order 100).</summary>
        internal void AfterAnimation()
        {
            if (_scene == 0) return;
            foreach (var f in _folk)
            {
                if (!f.Loaded || !f.Root || !f.Root.activeSelf || !f.A) continue;
                if (f.Sitting != null) SeatFolk(f);
                if (Carrying(f)) Carry(f);
                else if (f.Tool) PoseTrade(f);
                else if (f.Role == Role.Dancer && f.State == State.Work) PoseDance(f);
                else AnimateIdle(f);
                if (f.Parasol != null) CarryParasol(f);
                if (f.Monk != null) PoseMonk(f);
                PoseRhythm(f);
            }
            PoseDevout();
            PoseCarpets();
            if (TrackOn && Time.time >= _trackAt && Track.Count < 200000)
            {
                _trackAt = Time.time + 0.05f;
                foreach (var f in _folk) if (f.State == State.Walk)
                    Track.Add(string.Format(CultureInfo.InvariantCulture, "{0:F2} {1} {2:F2} {3:F2} {4:F0} {5}", Time.time, f.Id, f.P.x, f.P.y, f.Yaw, f.Halted ? 1 : 0));
            }
            SeatViews();
            ServiceIdles();
        }


        // ---- porters' goods: piles, the city gate, lifting and setting down ---------------------------------------------------

        /// <summary>Seconds of pickup0 before the hands reach the ground (lift) and after which a set-down load is let go,
        /// as parts of the clip (0.70 pickup0: squats, the hands at the ground from about 0.35 to 0.5, up again by 0.75).</summary>
        public static float LiftFrom = 0.42f, LiftTo = 0.78f, SetFrom = 0.12f, SetTo = 0.45f;
        /// <summary>The load on the ground this far in front of the porter's feet (m).</summary>
        public static float LiftReach = 0.5f;

        static bool IsCargo(Material m)
        {
            if (m == null) return false;
            string n = ((m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null ? m.GetTexture("_BaseMap").name : "") + " " + m.name).ToLowerInvariant();
            foreach (var w in CargoNot) if (n.Contains(w)) return false;
            foreach (var w in CargoWords) if (n.Contains(w)) return true;
            return false;
        }

        /// <summary>The goods piles of a port: connected pieces of the scene models drawn with a goods texture, crate to
        /// stack sized, gathered within 2 m, each with the open quay beside it where a porter stands to lift or set down.</summary>
        void FindPiles()
        {
            var root = GameObject.Find("Scene " + _scene);
            if (root == null) return;
            _pilesDone = true;
            _piles.Clear();
            _frontages.Clear();
            var boxes = new List<Bounds>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mr = mf.GetComponent<MeshRenderer>();
                var mesh = mf.sharedMesh;
                var tod = mf.GetComponent<TimeOfDayModel>();
                if (mr == null || mesh == null || (tod != null && tod.Night) || !mesh.isReadable) continue;
                ReadFrontages(_frontages, mf, mesh);
                var mats = mr.sharedMaterials;
                Vector3[] verts = null;
                int[] parent = null;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    if (!IsCargo(mats[s])) continue;
                    verts ??= mesh.vertices;
                    var tris = mesh.GetTriangles(s);
                    parent = new int[verts.Length];
                    for (int i = 0; i < parent.Length; i++) parent[i] = -1;
                    int find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
                    foreach (var t in tris) if (parent[t] < 0) parent[t] = t;
                    for (int i = 0; i + 2 < tris.Length; i += 3) { int a = find(tris[i]), b = find(tris[i + 1]), c = find(tris[i + 2]); parent[a] = b; parent[find(b)] = find(c); }
                    var part = new Dictionary<int, Bounds>();
                    for (int i = 0; i < parent.Length; i++)
                    {
                        if (parent[i] < 0) continue;
                        int r = find(i);
                        var p = mf.transform.TransformPoint(verts[i]);
                        if (part.TryGetValue(r, out var bb)) { bb.Encapsulate(p); part[r] = bb; } else part[r] = new Bounds(p, Vector3.zero);
                    }
                    foreach (var bb in part.Values)
                    {
                        // a face or a whole crate / barrel (the sheet's faces are often separate quads): two sides of crate size
                        int big = (bb.size.x >= 0.2f ? 1 : 0) + (bb.size.y >= 0.2f ? 1 : 0) + (bb.size.z >= 0.2f ? 1 : 0);
                        if (big >= 2 && bb.size.x <= 3f && bb.size.z <= 3f && bb.size.y <= 3f) boxes.Add(bb);
                    }
                }
            }
            // gather into piles
            foreach (var b in boxes)
            {
                Pile into = null;
                foreach (var p in _piles)
                {
                    var grown = p.Box; grown.Expand(new Vector3(1.2f, 1f, 1.2f));
                    if (grown.Intersects(b)) { into = p; break; }
                }
                if (into == null) _piles.Add(new Pile { Box = b }); else into.Box.Encapsulate(b);
            }
            // a pile is a stack of goods: at least knee high, not a lone board
            _piles.RemoveAll(p => p.Box.size.y < 0.4f || Mathf.Max(p.Box.size.x, p.Box.size.z) < 0.5f);
            // where to stand: open, walkable quay just off the pile's edge, in sight of its middle
            for (int i = _piles.Count - 1; i >= 0; i--)
            {
                var p = _piles[i];
                float rad = Mathf.Max(p.Box.extents.x, p.Box.extents.z);
                var c = XZ(p.Box.center);
                for (int a = 0; a < 16; a++)
                {
                    float ang = a * Mathf.PI / 8f;
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    // from the middle out to the box's edge in this direction, then a step off it
                    float edge = Mathf.Abs(dir.x) * p.Box.extents.x + Mathf.Abs(dir.y) * p.Box.extents.z;
                    var s = c + dir * (Mathf.Min(edge, rad) + 0.5f + LiftReach);
                    if (_grid.IsWalkable(s.x, s.y) && Roomy(s, 0.7f) && Mathf.Abs(GroundAt(s, p.Box.min.y, true) - p.Box.min.y) < 0.6f) p.Stands.Add(s);
                }
                if (p.Stands.Count == 0) _piles.RemoveAt(i);
            }
            if (_place == "dock" && _piles.Count == 0 && !_docker.HasValue && Time.time - _sceneAt < 30f) { _pilesDone = false; _pilesRetry = Time.time + 2f; return; }
            Debug.Log("[OpenVCO] town life: " + _scene + " goods piles " + _piles.Count + " from " + boxes.Count + " pieces, city gate " + (_gate.HasValue ? _gate.Value.ToString("F1") : "none"));
        }

        /// <summary>The walkable stands of every way into town, best rank first and the nearest to the quay first within a rank,
        /// then the other walking exits.</summary>
        List<Vector2> GateStands(Vector2 quay)
        {
            var list = new List<(Vector2 P, int Rank)>(_gates);
            foreach (var t in _thresholds) list.Add((t, 0));
            list.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : (a.P - quay).sqrMagnitude.CompareTo((b.P - quay).sqrMagnitude));
            var stands = new List<Vector2>();
            foreach (var g in list)
            {
                var w = _grid.NearestWalkable(g.P.x, g.P.y, 6);
                if (!w.HasValue) continue;
                var s = new Vector2(w.Value.X, w.Value.Z);
                if (!stands.Contains(s)) stands.Add(s);
            }
            return stands;
        }

        static bool Carrying(Folk f) => f.Crate != null && f.Crate.activeSelf && f.Root != null && f.Loaded && f.A != null;

        static int IndexOf(IReadOnlyList<Transform> bones, Transform t)
        {
            for (int i = 0; i < bones.Count; i++) if (bones[i] == t) return i;
            return -1;
        }

        static CarryRig RigOf(Folk f)
        {
            if (f.Rig != null) return f.Rig;
            var rig = f.Rig = new CarryRig();
            var bones = f.A.Bones;
            if (bones == null || bones.Count == 0 || f.Data == null) return rig;
            int hand(string a, string b)
            {
                foreach (var p in f.Data.Points)
                    if ((string.Equals(p.Name, a, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Name, b, StringComparison.OrdinalIgnoreCase)) && p.Bone >= 0 && p.Bone < bones.Count)
                        return p.Bone;
                return -1;
            }
            int[] hands = { hand("s_weapon", "s_rhand"), hand("s_weapon2", "s_lhand") };
            if (hands[0] < 0 || hands[1] < 0 || hands[0] == hands[1])
            {
                // Some civilian dancers (e.g. 3207107) have the standard arm chains but no weapon sockets.
                // Require both articulated hands before driving them without attachment metadata.
                bool Arm(int h) => bones[h + 1].parent == bones[h] && bones[h].parent == bones[h - 1]
                    && bones[h - 1].parent == bones[h - 2];
                if (f.Role != Role.Dancer && f.Role != Role.Monk || bones.Count != 26 || !Arm(19) || !Arm(24)) return rig;
                hands[0] = 19;
                hands[1] = 24;
            }
            for (int i = 0; i < 2; i++)
            {
                var h = bones[hands[i]];
                var fore = h.parent;
                var upper = fore != null ? fore.parent : null;
                if (upper == null || upper.parent == null) return rig;
                rig.Hand[i] = h; rig.Fore[i] = fore; rig.Upper[i] = upper;
                rig.HandB[i] = hands[i]; rig.ForeB[i] = IndexOf(bones, fore); rig.UpperB[i] = IndexOf(bones, upper);
                foreach (Transform c in h) if (IndexOf(bones, c) >= 0) { rig.Finger[i] = c; break; }
            }
            // the shoulders' bone: the clavicles' common parent (the neck or the top of the spine)
            var c1 = rig.Upper[1].parent;
            for (var t = rig.Upper[0].parent; t != null && rig.Shoulders == null; t = t.parent) if (c1 == t || c1.IsChildOf(t)) rig.Shoulders = t;
            if (rig.Shoulders == null || !rig.Shoulders.IsChildOf(bones[0])) return rig;
            // the spine bones below it, down to the hips' bone (the child of bone 0), which stays as the walk has it
            // (only bones whose one bone child leads up here: the Biped's Spine also carries the thighs and stays)
            var above = rig.Shoulders;
            for (var t = rig.Shoulders.parent; t != null && t != bones[0]; above = t, t = t.parent)
            {
                bool only = true;
                foreach (Transform c in t) if (c != above && IndexOf(bones, c) >= 0) only = false;
                if (!only) break;
                rig.Spine.Add(t);
            }
            var right = Vector3.Cross(Vector3.up, f.Root.transform.forward);
            for (int i = 0; i < 2; i++)
            {
                if (rig.Finger[i] == null) continue;
                Quaternion u0 = rig.Upper[i].localRotation, f0 = rig.Fore[i].localRotation, h0 = rig.Hand[i].localRotation;
                if (f.A.ClipRotation("standing0", 0f, rig.UpperB[i], out var qu)) rig.Upper[i].localRotation = qu;
                if (f.A.ClipRotation("standing0", 0f, rig.ForeB[i], out var qf)) rig.Fore[i].localRotation = qf;
                if (f.A.ClipRotation("standing0", 0f, rig.HandB[i], out var qh)) rig.Hand[i].localRotation = qh;
                float side = Vector3.Dot(rig.Upper[i].position - rig.Shoulders.position, right) >= 0f ? 1f : -1f;
                var inward = -side * right;
                var along = rig.Hand[i].InverseTransformVector(rig.Finger[i].position - rig.Hand[i].position).normalized;
                float best = -2f;
                foreach (var c in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
                {
                    if (Mathf.Abs(Vector3.Dot(c, along)) > 0.7f) continue;
                    float d = Vector3.Dot(rig.Hand[i].TransformVector(c).normalized, inward);
                    if (d > best) { best = d; rig.PalmAxis[i] = c; }
                }
                // On several models the entire skinned fist is offset from
                // the wrist joint. The weapon socket includes that offset.
                Vector3 grip = rig.Finger[i].localPosition + rig.PalmAxis[i] * .04f;
                foreach (var pt in f.Data.Points)
                    if (pt.Bone == rig.HandB[i] && pt.Bone < f.Data.Skeleton.Bindposes.Length && (pt.Name == "s_weapon" || pt.Name == "s_weapon2" ||
                        pt.Name == "s_rhand" || pt.Name == "s_lhand"))
                    {
                        grip = f.Data.Skeleton.Bindposes[pt.Bone].MultiplyPoint3x4(pt.Position);
                        break;
                    }
                rig.GripLocal[i] = grip;
                rig.Upper[i].localRotation = u0; rig.Fore[i].localRotation = f0; rig.Hand[i].localRotation = h0;
            }
            FitGrips(f, rig);
            if (f.Role == Role.Porter) for (int i = 0; i < 2; i++) { rig.Palm[i] = PalmDepth(f, rig.Hand[i], rig.Finger[i], rig.PalmAxis[i]); rig.Log += rig.PalmAxis[i] + " "; rig.Log += PalmLog + " scale " + rig.Hand[i].TransformVector(CarryPalm.normalized).magnitude.ToString("F3") + "; "; }
            rig.Ok = true;
            return rig;
        }

        /// <summary>Half the load's size on its own axes (holder space), from its meshes as squared up.</summary>
        static Vector3 HalfSize(Transform holder)
        {
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
            foreach (var mf in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var p = holder.InverseTransformPoint(mf.transform.TransformPoint(v));
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
            }
            if (lo.x > hi.x) return Vector3.one * (CrateSize * 0.5f);
            return Vector3.Max(-lo, hi);
        }

        /// <summary>How far the palm's skin is from the hand bone (world m): the furthest skinned vertex of the hand and its
        /// fingers along CarryPalm, so the palm rests on the load rather than in it (hands differ: men's, women's).</summary>
        /// <summary>Per hand: the skinned hand's (and fingers') nearest point to the load's box, m; negative inside it.</summary>
        static float[] HandGaps(Folk f, CarryRig rig)
        {
            var near = new[] { float.MaxValue, float.MaxValue };
            if (!rig.Ok || f.Crate == null) return near;
            var holder = f.Crate.transform; var half = f.CrateHalf;
            foreach (var smr in f.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var shared = smr.sharedMesh; var sbones = smr.bones;
                if (shared == null || sbones == null) continue;
                var bw = shared.boneWeights;
                bool any = false;
                for (int k = 0; k < bw.Length && !any; k++) { int b = bw[k].boneIndex0; any = b >= 0 && b < sbones.Length && (sbones[b] == rig.Hand[0] || sbones[b] == rig.Hand[1] || sbones[b] == rig.Finger[0] || sbones[b] == rig.Finger[1]); }
                if (!any) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var v = baked.vertices;
                for (int k = 0; k < v.Length && k < bw.Length; k++)
                {
                    int b = bw[k].boneIndex0;
                    if (b < 0 || b >= sbones.Length) continue;
                    for (int i = 0; i < 2; i++)
                    {
                        if (sbones[b] != rig.Hand[i] && sbones[b] != rig.Finger[i]) continue;
                        var p = holder.InverseTransformPoint(smr.transform.TransformPoint(v[k]));
                        var q = new Vector3(Mathf.Abs(p.x) - half.x, Mathf.Abs(p.y) - half.y, Mathf.Abs(p.z) - half.z);
                        near[i] = Mathf.Min(near[i], Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f));
                    }
                }
                Destroy(baked);
            }
            return near;
        }

        static string PalmLog = "";
        static float PalmDepth(Folk f, Transform hand, Transform finger, Vector3 palmAxis)
        {
            var depths = new List<float>();
            var axis = palmAxis.normalized;
            foreach (var smr in f.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh; var sb = smr.bones;
                if (mesh == null || sb == null) continue;
                var bp = mesh.bindposes; var bw = mesh.boneWeights; var v = mesh.vertices;
                if (bw.Length != v.Length) continue;
                for (int k = 0; k < v.Length; k++)
                {
                    int b = bw[k].boneIndex0;
                    if (b < 0 || b >= sb.Length || b >= bp.Length || bw[k].weight0 < 0.5f || (sb[b] != hand && sb[b] != finger)) continue;
                    var local = bp[b].MultiplyPoint3x4(v[k]);
                    if (sb[b] == finger) local = hand.InverseTransformPoint(finger.TransformPoint(local));
                    depths.Add(Vector3.Dot(local, axis));
                }
            }
            if (depths.Count < 4) return 0.03f;
            // the palm's surface, not a stray cuff or ring vertex: the 95th percentile
            depths.Sort();
            float best = depths[Mathf.Min(depths.Count - 1, (int)(depths.Count * 0.95f))];
            PalmLog = depths[(int)(depths.Count * 0.1f)].ToString("F3") + "/" + best.ToString("F3") + " n" + depths.Count;
            if (best <= 0f) return 0.03f;
            return Mathf.Clamp(hand.TransformVector(axis * best).magnitude, 0.012f, 0.1f);
        }

        /// <summary>Turns a bone so that a world vector from it becomes another. Done in the parent's local space, so it holds
        /// under the mirrored actor root (ActorFactory: localScale -1 on x), where world rotation setters do not.</summary>
        static void Aim(Transform bone, Vector3 from, Vector3 to)
        {
            var p = bone.parent;
            if (p == null || from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return;
            bone.localRotation = Quaternion.FromToRotation(p.InverseTransformVector(from), p.InverseTransformVector(to)) * bone.localRotation;
        }

        /// <summary>Two-bone reach: the wrist to the target, the elbow bent towards the pole.</summary>
        static void Reach(Transform upper, Transform fore, Transform hand, Vector3 target, Vector3 pole)
        {
            Vector3 s = upper.position;
            float a = (fore.position - s).magnitude, b = (hand.position - fore.position).magnitude;
            if (a < 1e-4f || b < 1e-4f) return;
            var to = target - s;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            var dir = to.normalized;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            var bend = Vector3.ProjectOnPlane(pole, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            var elbow = s + dir * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));
            Aim(upper, fore.position - s, elbow - s);
            Aim(fore, hand.position - fore.position, s + dir * d - fore.position);
        }

        /// <summary>A porter's front carry, after the walk has posed the bones: the back leans, the load hangs from the shoulders
        /// (so it bobs and sways with each step), and both wrists reach its lower sides from the standing pose's arms.</summary>
        void Carry(Folk f)
        {
            var root = f.Root.transform;
            Vector3 up = Vector3.up, fwd = root.forward, right = Vector3.Cross(up, fwd);
            var rig = RigOf(f);
            if (!rig.Ok)
            {
                // A regional skeleton without the hand chain still carries
                // the freight on the correct side throughout the lift.
                float progress = Mathf.SmoothStep(0f, 1f, LiftPhase(f));
                float amount = f.Lift < 0 ? 1f - progress : progress;
                bool cask = f.Load?.Barrel == true;
                var rest = root.position + up * (f.Height * (cask ? .68f : .55f)) + fwd * (cask ? -.33f : CarryAt.z + .05f);
                float arc = cask ? .49f * Mathf.Sin(amount * Mathf.PI) : 0f;
                f.Crate.transform.SetPositionAndRotation(Vector3.Lerp(f.LiftAt, rest, amount) + right * arc,
                    Quaternion.Slerp(f.LiftRot, root.rotation, amount));
                return;
            }
            if (f.Load?.Barrel == true) { CarryBarrel(f, rig); return; }
            if (CarryLean != 0f && rig.Spine.Count > 0 && f.Lift == 0)
            {
                var turn = Quaternion.AngleAxis(-CarryLean / rig.Spine.Count, right);
                foreach (var b in rig.Spine)
                {
                    var axis = rig.Shoulders.position - b.position;
                    Aim(b, axis, turn * axis);
                }
            }
            var rot = Quaternion.AngleAxis(CarryTilt, right) * Quaternion.LookRotation(fwd, up);
            var centre = rig.Shoulders.position + right * CarryAt.x + up * CarryAt.y + fwd * CarryAt.z;
            if (f.Lift != 0)
            {
                // lifting or setting down (pickup0): the load moves between the ground and the arms while the hands hold it
                float t = LiftPhase(f);
                float held = f.Lift > 0 ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LiftFrom, LiftTo, t)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SetFrom, SetTo, t));
                centre = Vector3.Lerp(f.LiftAt, centre, held);
                rot = Quaternion.Slerp(f.LiftRot, rot, held);
            }
            f.Crate.transform.SetPositionAndRotation(centre, rot);
            if (!CarryArms) return;
            for (int i = 0; i < 2; i++)
            {
                if (f.A.ClipRotation("standing0", 0f, rig.UpperB[i], out var qu)) rig.Upper[i].localRotation = qu;
                if (f.A.ClipRotation("standing0", 0f, rig.ForeB[i], out var qf)) rig.Fore[i].localRotation = qf;
                if (f.A.ClipRotation("standing0", 0f, rig.HandB[i], out var qh)) rig.Hand[i].localRotation = qh;
                float side = Vector3.Dot(rig.Upper[i].position - rig.Shoulders.position, right) >= 0f ? 1f : -1f;
                // the palm's skin on the load's side: the wrist out by the load's half width and the palm's depth
                var target = centre + rot * new Vector3(side * (f.CrateHalf.x + rig.Palm[i] + CarryGrip), -CarryLow, -CarryWrist);
                var pole = rot * new Vector3(side * CarryElbow.x, CarryElbow.y, CarryElbow.z);
                Reach(rig.Upper[i], rig.Fore[i], rig.Hand[i], target, pole);
                var hand = rig.Hand[i];
                if (rig.Finger[i] != null)
                {
                    var fingers = rot * new Vector3(side * CarryFinger.x, CarryFinger.y, CarryFinger.z);
                    Aim(hand, rig.Finger[i].position - hand.position, fingers);
                    // then turn about the fingers until the palm faces the load
                    var along = (rig.Finger[i].position - hand.position).normalized;
                    var palm = Vector3.ProjectOnPlane(hand.TransformVector(CarryPalmOverride ? CarryPalm : rig.PalmAxis[i]), along);
                    var palmTo = Vector3.ProjectOnPlane(rot * new Vector3(side * CarryPalmTo.x, CarryPalmTo.y, CarryPalmTo.z), along);
                    Aim(hand, palm, palmTo);
                }
            }
            // the first carried frames: measure the posed, skinned hands against the load and move each palm onto its surface
            // (the mesh estimate is off for rigs whose hand bone is not at the hand's centre)
            if (rig.Fitted < 3)
            {
                rig.Fitted++;
                var gaps = HandGaps(f, rig);
                for (int i = 0; i < 2; i++) if (gaps[i] < 1f) rig.Palm[i] = Mathf.Clamp(rig.Palm[i] + (CarryContact - gaps[i]), 0f, 0.12f);
            }
        }

        // ---- QA (editor play mode): Temp/openvco-agent/town.txt -> town-reply.txt --------------------------------------------

        float _qaAt;
        System.Text.StringBuilder _trace;
        float _traceUntil, _traceNext;

        void TraceTick()
        {
            if (_trace == null || Time.unscaledTime < _traceNext) return;
            _traceNext = Time.unscaledTime + 0.25f;
            foreach (var f in _folk)
                _trace.Append(f.Id).Append(' ').Append(Time.unscaledTime.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(f.P.x.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ').Append(f.P.y.ToString("0.00", CultureInfo.InvariantCulture))
                    .Append(' ').Append(f.State).Append('\n');
            if (Time.unscaledTime < _traceUntil) return;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent");
            try { File.WriteAllText(Path.Combine(dir, "town-trace.txt"), _trace.ToString()); } catch (IOException) { }
            _trace = null;
        }

        void QaPoll()
        {
            if (!Application.isEditor) return;
            TraceTick();
            if (Time.unscaledTime < _qaAt) return;
            _qaAt = Time.unscaledTime + 0.5f;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent");
            string cmd = Path.Combine(dir, "town.txt");
            if (!File.Exists(cmd)) return;
            string line;
            try { line = File.ReadAllText(cmd).Trim(); File.Delete(cmd); }
            catch (IOException) { return; }
            string reply;
            try { reply = Qa(line); }
            catch (Exception e) { reply = "error " + e.Message; }
            try { File.WriteAllText(Path.Combine(dir, "town-reply.txt"), reply); } catch (IOException) { }
        }

        async Task PoseScan()
        {
            var sb = new StringBuilder();
            foreach (int id in TownCultures.AllModels())
            {
                ActorFactory.ActorData d = null;
                try { d = await ActorFactory.Instance.GetAsync(id, new Dictionary<string, int>()); } catch (Exception) { }
                var clips = d?.Skeleton?.Clips;
                sb.Append(id).Append(" bones ").Append(d?.Skeleton?.Skeleton != null ? d.Skeleton.Skeleton.BoneCount : 0)
                    .Append(" sitting0 ").Append(clips?.Find(FloorSitClip) != null).Append(" sitting7 ").Append(clips?.Find(ChairSitClip) != null).Append('\n');
            }
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent");
            try { File.WriteAllText(Path.Combine(dir, "town-posescan.txt"), sb.ToString()); } catch (IOException) { }
        }

        internal string Qa(string line)
        {
            var w = line.Split(' ');
            var c = Client;
            Vector2 me = c != null && c.World.Self != null ? SelfPos(c) : Vector2.zero;
            switch (w[0])
            {
                case "naive": Naive = w.Length > 1 && w[1] == "1"; return "naive " + Naive;
                case "rhythm": return RhythmQa(w);
                case "stuckreset": StuckEvents = 0; return "stuck 0";
                case "oldwalk": OldWalk = w.Length > 1 && w[1] == "1"; return "oldwalk " + OldWalk;
                case "steer": DodgeEase = F(w[1]); MaxTurn = F(w[2]); FaceTurn = F(w[3]); return "steer ease " + DodgeEase + " turn " + MaxTurn + " face " + FaceTurn;
                case "track":
                    if (w.Length > 1 && w[1] == "dump") { var sb = new StringBuilder(); foreach (var t in Track) sb.Append(t).Append('\n'); Track.Clear(); TrackOn = false; return sb.ToString(); }
                    TrackOn = w.Length > 1 && w[1] == "1"; Track.Clear(); return "track " + TrackOn;
                case "put":
                case "walk":
                {
                    Folk who = null; int wid = int.Parse(w[1]);
                    foreach (var f in _folk) if (f.Id == wid) who = f;
                    if (who == null) return "no folk " + wid;
                    var at = new Vector2(F(w[2]), F(w[3]));
                    if (w[0] == "put") { who.P = at; who.Vel = Vector2.zero; who.Route.Clear(); who.State = State.Idle; who.Until = Time.time + (w.Length > 4 ? F(w[4]) : 30f); Loop(who, "standing0"); Place(who, true); return "put " + wid + " " + at; }
                    who.Staged = false;
                    return Go(who, at, g => Pause(g, 30f, "standing0")) ? "walk " + wid + " to " + at : "no path";
                }
                case "harbour": return HarbourReport();
                case "wigglelog": WiggleLog = w.Length > 1 && w[1] == "1"; return "wigglelog " + WiggleLog;
                case "committed": Committed = w.Length > 1 && w[1] == "1"; return "committed " + Committed;
                case "wiggle":
                {
                    string s = "wiggle reversals " + Reversals + " walk-seconds " + WalkTime.ToString("F0", CultureInfo.InvariantCulture)
                        + " per-walker-minute " + (WalkTime > 0 ? Reversals * 60f / WalkTime : 0).ToString("F2", CultureInfo.InvariantCulture)
                        + " slide-seconds " + SlideTime.ToString("F1", CultureInfo.InvariantCulture) + " committed " + Committed;
                    foreach (var kv in RevWhy) s += " " + kv.Key + ":" + kv.Value;
                    foreach (var f in _folk) if (f.Rev > 0) s += "\n" + f.Id + " " + f.Role + " " + f.State + " rev " + f.Rev + (f.Leader != null ? " follows " + f.Leader.Id : "");
                    if (w.Length > 1 && w[1] == "reset") { Reversals = 0; WalkTime = 0; SlideTime = 0; RevWhy.Clear(); foreach (var f in _folk) f.Rev = 0; }
                    return s;
                }
                case "stats":
                {
                    // renderers the townsfolk add (each is at least one draw call; skinned, so not batched)
                    int shown = 0, renderers = 0, tris = 0;
                    foreach (var f in _folk)
                    {
                        if (f.Root == null || !f.Root.activeInHierarchy) continue;
                        shown++;
                        foreach (var r in f.Root.GetComponentsInChildren<SkinnedMeshRenderer>())
                        {
                            if (!r.enabled || !r.isVisible) continue;
                            renderers++;
                            if (r.sharedMesh != null) tris += r.sharedMesh.triangles.Length / 3;
                        }
                    }
                    return "stuck " + StuckEvents + " folk " + _folk.Count + " shown " + shown + " visible skinned renderers " + renderers + " tris " + tris + " enabled " + Enabled;
                }
                case "trace":
                {
                    // trace <seconds>: positions of every townsperson 4x a second into town-trace.txt (id t x z state)
                    _trace = new System.Text.StringBuilder();
                    _traceUntil = Time.unscaledTime + F(w[1]);
                    _traceNext = 0f;
                    return "tracing";
                }
                case "drop": Shader.SetGlobalFloat("_OpenVcoSeatDrop", F(w[1])); return "drop " + Drop;
                case "fit": SeatFit[w[1]] = new Vector2(F(w[2]), F(w[3])); return "fit " + w[1] + " " + SeatFit[w[1]];
                case "bottle":
                {
                    BottleEuler = new Vector3(F(w[1]), F(w[2]), F(w[3]));
                    if (w.Length > 6) BottleOffset = new Vector3(F(w[4]), F(w[5]), F(w[6]));
                    foreach (var f in _folk) if (f.Bottle != null) { Destroy(f.Bottle); f.Bottle = null; _ = AttachProps(f); }
                    return "bottle " + BottleEuler + " " + BottleOffset;
                }
                case "crate": CrateSize = F(w[1]); foreach (var f in _folk) if (f.Staged && f.Crate != null) { Destroy(f.Crate); f.Crate = null; _ = AttachProps(f); } return "crate " + CrateSize;
                case "carry": foreach (var f in _folk) if (f.Staged && f.Role == Role.Porter) { f.Carry = true; if (f.Crate != null) f.Crate.SetActive(true); } return "carry";
                case "carryhand":
                    // carryhand fx fy fz px py pz tx ty tz: finger direction, palm's local axis, palm direction
                    CarryFinger = new Vector3(F(w[1]), F(w[2]), F(w[3]));
                    if (w.Length > 6) { CarryPalm = new Vector3(F(w[4]), F(w[5]), F(w[6])); CarryPalmOverride = CarryPalm != Vector3.zero; }
                    if (w.Length > 9) CarryPalmTo = new Vector3(F(w[7]), F(w[8]), F(w[9]));
                    return "carryhand " + CarryFinger + " " + CarryPalm + " " + CarryPalmTo;
                case "carryat": CarryAt = new Vector3(F(w[1]), F(w[2]), F(w[3])); if (w.Length > 6) CarryElbow = new Vector3(F(w[4]), F(w[5]), F(w[6])); return "carryat " + CarryAt + " elbow " + CarryElbow;
                case "carryk":
                    // carryk grip wrist low lean pace [tilt [arms]]
                    CarryGrip = F(w[1]); CarryWrist = F(w[2]); CarryLow = F(w[3]); CarryLean = F(w[4]); CarryPace = F(w[5]);
                    if (w.Length > 6) CarryTilt = F(w[6]);
                    if (w.Length > 7) CarryArms = w[7] != "0";
                    return "carryk " + CarryGrip + " " + CarryWrist + " " + CarryLow + " " + CarryLean + " " + CarryPace + " " + CarryTilt + " " + CarryArms;
                case "stage":
                {
                    // stage <model> <x> <z> <yaw> [clip] [w]: a porter with a load that stays at a spot (QA stills); unstage removes them
                    var f = new Folk
                    {
                        Id = ++_nextId, Role = Role.Porter, Model = int.Parse(w[1]), P = new Vector2(F(w[2]), F(w[3])), Yaw = F(w[4]), Pace = 1.2f,
                        Staged = true, Carry = true, Woman = w.Length > 6 && w[6] == "w", State = State.Work, Until = float.MaxValue,
                        LoopNames = new[] { w.Length > 5 ? w[5] : "walking0" },
                    };
                    f.Face = f.Yaw;
                    f.Y = f.GroundY = GroundAt(f.P, _meY, true);
                    f.Root = new GameObject("folk " + f.Id + " staged " + f.Model);
                    f.Root.transform.SetParent(_holder, false);
                    f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0, f.Yaw, 0));
                    _folk.Add(f);
                    _ = Load(f);
                    return "staged " + f.Id + " y " + f.Y.ToString("F2");
                }
                case "lady":
                {
                    // lady <model> <x> <z> <yaw> [clip]: a woman with her parasol that stays at a spot (QA stills); unstage removes her
                    var f = new Folk
                    {
                        Id = ++_nextId, Role = Role.Walker, Model = int.Parse(w[1]), P = new Vector2(F(w[2]), F(w[3])), Yaw = F(w[4]), Pace = 1f,
                        Staged = true, Woman = true, State = State.Work, Until = float.MaxValue, LoopNames = new[] { w.Length > 5 ? w[5] : "standing0" },
                    };
                    f.Face = f.Yaw;
                    MaybeParasol(f, true);
                    f.Y = f.GroundY = GroundAt(f.P, _meY, true);
                    f.Root = new GameObject("folk " + f.Id + " staged " + f.Model);
                    f.Root.transform.SetParent(_holder, false);
                    f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0, f.Yaw, 0));
                    _folk.Add(f);
                    _ = Load(f);
                    return f.Id.ToString();
                }
                case "parasol":
                    if (w.Length > 5) { ParasolHold = new Vector3(F(w[1]), F(w[2]), F(w[3])); ParasolBack = F(w[4]); ParasolOut = F(w[5]); }
                    return "parasol hold " + ParasolHold.ToString("F2") + " / " + ParasolBack + " / " + ParasolOut + " folk " + string.Join(",", _folk.FindAll(x => x.Parasol != null).ConvertAll(x => x.Id + (x.Parasol.Up ? "" : " folded")));
                case "seatfolk":
                {
                    // seatfolk <folk> <seat>: sends him there; "rise <folk>" ends his rest
                    var f = _folk.Find(x => x.Id == int.Parse(w[1]));
                    if (f == null) return "no folk";
                    if (f.Seat != null) StandUp(f);
                    return GoSit(f, _seats[int.Parse(w[2])]) ? "goes" : "no way";
                }
                case "sitmodel":
                {
                    // sitmodel <model> <seat> [w]: somebody already sitting there (QA of the pose); unstage removes them
                    var seat = _seats[int.Parse(w[2])];
                    if (seat.By != null) return "taken";
                    var f = new Folk
                    {
                        Id = ++_nextId, Role = Role.Walker, Model = int.Parse(w[1]), P = seat.Stand, Yaw = seat.Yaw, Face = seat.Yaw, Pace = 1f,
                        Staged = true, Woman = w.Length > 3, State = State.Idle, Until = float.MaxValue, LoopNames = new[] { "standing0" }, Seat = seat,
                    };
                    seat.By = f;
                    f.Y = f.GroundY = GroundAt(f.P, seat.Pos.y, true);
                    f.Root = new GameObject("folk " + f.Id + " staged " + f.Model);
                    f.Root.transform.SetParent(_holder, false);
                    f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0, f.Yaw, 0));
                    _folk.Add(f);
                    _ = Load(f);
                    SitOn(f);
                    if (f.Sitting != null) f.Sitting.Since -= 10f;
                    f.SitUntil = float.MaxValue;
                    return f.Id.ToString();
                }
                case "child":
                {
                    // child <model> <x> <z>: a child of the town at a spot, for "seatfolk"
                    var f = new Folk
                    {
                        Id = ++_nextId, Role = Role.Child, Model = int.Parse(w[1]), P = new Vector2(F(w[2]), F(w[3])), Pace = Random.Range(1.8f, 2.6f), Runs = true,
                        State = State.Idle, Until = Time.time + 60f, LoopNames = new[] { "standing0" },
                    };
                    f.Y = f.GroundY = GroundAt(f.P, _meY, true);
                    f.Root = new GameObject("folk " + f.Id + " child " + f.Model);
                    f.Root.transform.SetParent(_holder, false);
                    f.Root.transform.position = new Vector3(f.P.x, f.Y, f.P.y);
                    _folk.Add(f);
                    _ = Load(f);
                    return f.Id.ToString();
                }
                case "rise": { var f = _folk.Find(x => x.Id == int.Parse(w[1])); if (f == null) return "no folk"; f.SitUntil = 0f; return "rises"; }
                case "unstage": foreach (var f in _folk.ToArray()) if (f.Staged) Remove(f); return "unstaged";
                case "phase":
                {
                    // phase <id|all> <0..1|-1>: freeze the clip at a position (Speed 0), -1 lets it run
                    float p = F(w[2]);
                    foreach (var f in _folk)
                    {
                        if (w[1] != "all" && f.Id.ToString() != w[1] || f.A == null) continue;
                        if (p < 0f) f.A.Speed = 1f; else { f.A.Speed = 0f; f.A.Phase = p; }
                    }
                    return "phase " + p;
                }
                case "hold":
                {
                    // hold <id> <0|1>: the load shown or not
                    var f = _folk.Find(x => x.Id.ToString() == w[1]);
                    if (f == null) return "no folk";
                    f.Carry = w[2] != "0"; if (f.Crate != null) f.Crate.SetActive(f.Carry);
                    return "hold " + f.Carry;
                }
                case "lift":
                {
                    // lift <id> <1|-1>: a staged porter lifts (or sets down) a load in front of it (phase steps pickup0)
                    var f = _folk.Find(x => x.Id.ToString() == w[1]);
                    if (f == null || f.A == null) return "no folk";
                        StartLift(f, int.Parse(w[2]));
                    if (f.Crate != null) f.Crate.SetActive(true);
                    return "lift " + f.Lift + " at " + f.LiftAt.ToString("F2");
                }
                case "cargo":
                {
                    // cargo [rescan|tex|words w1,w2,..]: the goods piles and the city gate; tex: the scene's texture names
                    if (w.Length > 1 && w[1] == "words") { CargoWords = w[2].Split(','); _pilesDone = false; return "words " + w[2]; }
                    if (w.Length > 1 && w[1] == "rescan") { _pilesDone = false; return "rescan"; }
                    var sb = new StringBuilder();
                    if (w.Length > 1 && w[1] == "pieces")
                    {
                        // per texture: small separate pieces (crate to cask sized), their count, vertex counts and where
                        var root = GameObject.Find("Scene " + _scene);
                        if (root == null) return "no scene";
                        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                        {
                            var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                            if (mr == null || mesh == null || !mesh.isReadable) continue;
                            var mats = mr.sharedMaterials; var verts = mesh.vertices;
                            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                            {
                                var tris = mesh.GetTriangles(s);
                                var parent = new int[verts.Length];
                                for (int i = 0; i < parent.Length; i++) parent[i] = -1;
                                int find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
                                foreach (var t in tris) if (parent[t] < 0) parent[t] = t;
                                for (int i = 0; i + 2 < tris.Length; i += 3) { int a = find(tris[i]), b = find(tris[i + 1]), c3 = find(tris[i + 2]); parent[a] = b; parent[find(b)] = find(c3); }
                                var part = new Dictionary<int, Bounds>(); var cnt = new Dictionary<int, int>();
                                for (int i = 0; i < parent.Length; i++)
                                {
                                    if (parent[i] < 0) continue;
                                    int r = find(i); var p = mf.transform.TransformPoint(verts[i]);
                                    if (part.TryGetValue(r, out var bb)) { bb.Encapsulate(p); part[r] = bb; cnt[r]++; } else { part[r] = new Bounds(p, Vector3.zero); cnt[r] = 1; }
                                }
                                int n = 0; var where = new StringBuilder();
                                foreach (var kv in part)
                                {
                                    var bb = kv.Value;
                                    if (bb.size.x < 0.3f || bb.size.z < 0.3f || bb.size.y < 0.25f || bb.size.x > 2.5f || bb.size.z > 2.5f || bb.size.y > 2.5f) continue;
                                    n++;
                                    if (n <= 4) where.Append(' ').Append(bb.center.ToString("F0")).Append(bb.size.ToString("F1")).Append('v').Append(cnt[kv.Key]);
                                }
                                if (n > 0) sb.Append(mats[s] != null ? mats[s].name : "-").Append(" pieces ").Append(n).Append(where).Append('\n');
                            }
                        }
                        return sb.ToString();
                    }
                    if (w.Length > 1 && w[1] == "tex")
                    {
                        var root = GameObject.Find("Scene " + _scene);
                        var seen = new HashSet<string>();
                            if (root != null) foreach (var mr in root.GetComponentsInChildren<MeshRenderer>()) foreach (var m in mr.sharedMaterials) if (m != null) seen.Add((m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null ? m.GetTexture("_BaseMap").name : "-") + "|" + m.name);
                        foreach (var s in seen) sb.Append(s).Append('\n');
                        return sb.ToString();
                    }
                    sb.Append("gate ").Append(_gate.HasValue ? _gate.Value.ToString("F1") : "none").Append(" piles ").Append(_piles.Count).Append('\n');
                    foreach (var p in _piles) sb.Append("pile ").Append(p.Box.center.ToString("F1")).Append(" size ").Append(p.Box.size.ToString("F1")).Append(" stands ").Append(p.Stands.Count).Append(' ').Append(p.Stands.Count > 0 ? p.Stands[0].ToString("F1") : "").Append('\n');
                    foreach (var f in _folk) if (f.Role == Role.Porter) sb.Append("porter ").Append(f.Id).Append(' ').Append(f.State).Append(f.Carry ? " carry" : "").Append(f.Inbound ? " inbound" : "").Append(f.Lift != 0 ? " lift" + f.Lift : "").Append(" at ").Append(f.P.ToString("F1")).Append('\n');
                    return sb.ToString();
                }
                case "gap":
                {
                    // gap <id>: per hand, the skinned hand's nearest point to the load (m; negative = inside the load)
                    var f = _folk.Find(x => x.Id.ToString() == w[1]);
                    if (f == null || f.A == null || f.Crate == null) return "no folk";
                    var g = HandGaps(f, RigOf(f));
                    return "hand0 " + g[0].ToString("F3") + " hand1 " + g[1].ToString("F3") + " palm " + f.Rig.Palm[0].ToString("F3") + " " + f.Rig.Palm[1].ToString("F3");
                }
                case "bones":
                {
                    var f = _folk.Find(x => x.Id.ToString() == w[1]);
                    if (f == null || f.A == null) return "no folk";
                    var bones = f.A.Bones; var root = f.Root.transform; var sb = new StringBuilder();
                    for (int i = 0; i < bones.Count; i++)
                        sb.Append(i).Append(' ').Append(bones[i].name).Append(" parent ").Append(IndexOf(bones, bones[i].parent)).Append(' ')
                            .Append(root.InverseTransformPoint(bones[i].position).ToString("F3")).Append('\n');
                    foreach (var p in f.Data.Points) sb.Append("label ").Append(p.Name).Append(' ').Append(p.Bone).Append('\n');
                    var rig = RigOf(f);
                    sb.Append("rig ").Append(rig.Ok).Append(" shoulders ").Append(IndexOf(bones, rig.Shoulders)).Append(" spine");
                    foreach (var t in rig.Spine) sb.Append(' ').Append(IndexOf(bones, t));
                    for (int i = 0; i < 2; i++) sb.Append(" arm ").Append(rig.UpperB[i]).Append('/').Append(rig.ForeB[i]).Append('/').Append(rig.HandB[i]);
                    sb.Append("\npalm ").Append(rig.Palm[0].ToString("F3")).Append(' ').Append(rig.Palm[1].ToString("F3")).Append(" half ").Append(f.CrateHalf.ToString("F3")).Append(' ').Append(rig.Log);
                    if (f.Crate != null) sb.Append("\ncrate ").Append(root.InverseTransformPoint(f.Crate.transform.position).ToString("F3"));
                    for (int i = 0; i < 2; i++) if (rig.Hand[i] != null) sb.Append("\nhand").Append(i).Append(' ').Append(root.InverseTransformPoint(rig.Hand[i].position).ToString("F3"));
                    return sb.ToString();
                }
                case "pose":
                {
                    var sb = new StringBuilder();
                    foreach (var kv in SitHips) sb.Append("hips ").Append(kv.Key).Append(' ').Append(kv.Value.ToString("F2")).Append('\n');
                    foreach (var f in _folk) sb.Append(f.Id).Append(' ').Append(f.Model).Append(' ').Append(f.Role).Append(" sit7 ").Append(f.A != null && f.A.HasClip(ChairSitClip))
                        .Append(" bones ").Append(f.A != null ? f.A.Bones.Count : 0).Append(f.Bottle != null ? " bottle" : "").Append(f.Crate != null ? " crate" + (f.Crate.activeSelf ? "+" : "-") : "")
                        .Append(f.Seat != null ? " seat " + f.Seat.Index + " " + f.Seat.Kind : "").Append('\n');
                    var wc = WorldController.Instance;
                    if (wc != null && c != null && c.World.Self != null)
                    {
                        var sv = wc.ViewOf(c.World.Self.Id);
                        if (sv != null && sv.Animator != null && sv.Animator.Bones.Count > 0)
                            sb.Append("self bones ").Append(sv.Animator.Bones.Count).Append(" clip ").Append(sv.Animator.CurrentClip).Append(" state ").Append(sv.State)
                                .Append(" hips ").Append(sv.transform.InverseTransformPoint(sv.Animator.Bones[0].position).ToString("F2")).Append(" at ").Append(sv.transform.position.ToString("F2")).Append('\n');
                    }
                    return sb.ToString();
                }
                case "posescan":
                {
                    _ = PoseScan();
                    return "scanning to town-posescan.txt";
                }
                case "mouse":
                {
                    // mouse x y [down|up]: a real pointer event (screen pixels, origin top left) through the Input System
                    var m = Mouse.current;
                    if (m == null) return "no mouse";
                    var state = new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(F(w[1]), Screen.height - F(w[2])) };
                    bool down = w.Length > 3 && w[3] == "down";
                    if (down) state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true);
                    InputSystem.QueueStateEvent(m, state);
                    return "mouse " + state.position + (down ? " down" : " up");
                }
                case "enable": Enabled = w.Length < 2 || w[1] != "0"; return "enabled " + Enabled;
                case "devout": return DevoutQa(w, me);
                case "voices": return VoicesQa(w, me);
                case "smoke": return SmokeQa(w);
                case "strays": if (w.Length > 1) { StrayCount = int.Parse(w[1]); foreach (var s in _strays) Destroy(s.Root); ClearStrays(); return "strays " + w[1]; } return StrayReport(me);
                case "strayrow": StrayRow(new Vector2(F(w[1]), F(w[2])), w.Length > 3 ? F(w[3]) : 90f, w.Length > 4 && w[4] == "cats"); return "row " + _strays.Count;
                case "gait": StrayGait = F(w[1]); return "gait";
                case "call": CallStray(c, _strays[int.Parse(w[1])], me); return "called";
                case "counts": CityCount = int.Parse(w[1]); DockCount = int.Parse(w[2]); TavernCount = int.Parse(w[3]); return "counts";
                case "talk":
                {
                    var f = _folk.Find(x => x.Id == int.Parse(w[1]));
                    if (f == null) return "no folk";
                    f.TalkedAt = -100f;
                    Interact(f, me);
                    return "talked " + f.Id;
                }
                case "sit":
                {
                    int i = int.Parse(w[1]);
                    if (i < 0 || i >= _seats.Count || c == null) return "no seat";
                    ClickSeat(c, _seats[i], me);
                    return "seat " + i + " stand " + _seats[i].Stand;
                }
                case "seats":
                {
                    var sb = new StringBuilder("furniture " + _furniture.Count + ", folk " + _folk.Count + ", sitting outside " + SittingOut() + ", share " + SitShare.ToString("F2", CultureInfo.InvariantCulture) + "\n");
                    for (int i = 0; i < _seats.Count; i++)
                    {
                        var s = _seats[i];
                        string scr = "-";
                        if (Camera.main != null) { var sp = Camera.main.WorldToScreenPoint(s.Pos + Vector3.up * 0.15f); if (sp.z > 0) scr = Mathf.RoundToInt(sp.x) + "," + Mathf.RoundToInt(Screen.height - sp.y); }
                        sb.Append(i).Append(' ').Append(s.Kind).Append(' ').Append(s.Prop >= 0 ? _furniture[s.Prop].Prop.Id + " " : "").Append(s.Pos.ToString("F2")).Append(" yaw ").Append(s.Yaw.ToString("F0")).Append(" screen ").Append(scr)
                            .Append(" stand ").Append(s.Stand.ToString("F2"))
                            .Append(" d ").Append((XZ(s.Pos) - me).magnitude.ToString("F1")).Append(s.Held ? " held" : "").Append(s.By != null ? " folk" + s.By.Id : "").Append('\n');
                    }
                    return sb.ToString();
                }
                default:
                {
                    var cam = Camera.main;
                    var sb = new StringBuilder();
                    sb.Append("scene ").Append(_scene).Append(' ').Append(_place).Append(" culture ").Append(_culture).Append(" grid ").Append(_grid != null)
                        .Append(" folk ").Append(_folk.Count).Append(" wanted ").Append(Wanted()).Append(" seats ").Append(_seats.Count).Append(" lines ").Append(_lines.Count)
                        .Append(" talks ").Append(_talks.Count).Append(" hour ").Append(Hour.ToString("F1")).Append(" naive ").Append(Naive)
                        .Append(" keeper ").Append(_keeper.HasValue).Append(" docker ").Append(_docker.HasValue).Append(" shipyard ").Append(_shipyard.HasValue).Append('\n');
                    foreach (var f in _folk)
                    {
                        string scr = "-";
                        if (cam != null && f.Root != null)
                        {
                            var sp = cam.WorldToScreenPoint(f.Root.transform.position + Vector3.up * f.Height * 0.6f);
                            if (sp.z > 0) scr = Mathf.RoundToInt(sp.x) + "," + Mathf.RoundToInt(Screen.height - sp.y);
                        }
                        sb.Append(f.Id).Append(' ').Append(f.Role).Append(' ').Append(f.State).Append(' ').Append(f.Model).Append(f.Loaded ? "" : " (loading)")
                            .Append(" at ").Append(f.P.x.ToString("F1")).Append(',').Append(f.P.y.ToString("F1")).Append(" y ").Append(f.Y.ToString("F2"))
                            .Append(" d ").Append((f.P - me).magnitude.ToString("F1")).Append(" screen ").Append(scr)
                            .Append(" clip ").Append(f.A != null ? f.A.CurrentClip : "-").Append(f.Leader != null ? " follows " + f.Leader.Id : "").Append('\n');
                    }
                    return sb.ToString();
                }
            }
        }
    }

    /// <summary>Runs TownLife's after-animation pass (seated players' hips and borrowed pose, porters' crates) once every
    /// ActorAnimator has posed its bones this frame.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class TownLifeLate : MonoBehaviour
    {
        internal TownLife Owner;

        void LateUpdate()
        {
            if (Owner != null) Owner.AfterAnimation();
        }
    }
}

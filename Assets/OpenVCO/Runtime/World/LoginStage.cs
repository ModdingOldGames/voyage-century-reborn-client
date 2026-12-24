using System.Collections.Generic;
using OpenVCO.CameraRig;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The 3D front-end scene of resource/ini/scenes/Login.ini: open sea (WEATHERDIR weather/login, SEAWAVE 2, WINDLEVEL 3)
    /// with the [TraceShip] (2011999, three masts, sails, flags) sailing towards the camera and the [MainShip] (2011000)
    /// whose deck is the character select / creation stage. Login and server select look over the water at the sailing
    /// ship in the low sun (weather hour 00:00, warm amber); character select stands on the deck at sunset (02:00).
    /// The camera frames (CAMFRAMES 4) are labels of the login main ship model (camerapath1..4, rolepos0/1); character
    /// select and creation stand and look where those labels say (see the Login.dll frames section below).
    /// </summary>
    public sealed class LoginStage : MonoBehaviour
    {
        public static LoginStage Instance { get; private set; }
        public enum Shot { Sea, Deck }

        SceneDefinition _def;
        GameObject _main, _trace;
        Vector3 _traceStart, _deck;
        float _speed = 6f, _started;
        Shot _shot;
        int _hour = -1;
        OrbitCamera _orbit;
        readonly Dictionary<string, object> _props = new Dictionary<string, object>();
        public bool Built { get; private set; }
        // the 0.70 harbour (scene 1001000 and its NPCs) is still loading
        bool _dockLoading;
        /// <summary>Everything the front end shows at first is loaded (the harbour scene and its NPCs in 0.70 dock mode).</summary>
        public bool Settled => Built && !_dockLoading;
        string Pending => !Built ? "login stage" : _dockRoot == null ? "harbour scene 1001000" : "harbour NPCs";

        /// <summary>World position of the deck stage (character select stands here).</summary>
        public Vector3 Deck => _deck;
        int _builtFrame;
        /// <summary>Yaw of the deck stage: the characters face inboard, the camera looks outboard at them.</summary>
        public float DeckYaw { get; private set; } = 90f;
        public Transform MainShip => _main != null ? _main.transform : null;

        public static LoginStage Show(Shot shot)
        {
            if (Instance == null)
            {
                var go = new GameObject("[OpenVCO LoginStage]");
                Instance = go.AddComponent<LoginStage>();
                Instance.Build();
                // no pop-in: a loading picture covers the screen (login UI included) until the harbour, its ships, NPCs
                // and their textures are all in, then the login screen and its stage fade in at once
                SceneReveal.Cover("login stage", () => Instance == null || Instance.Settled, () => Instance != null ? Instance.Pending : null, picture: true);
            }
            Instance._shot = shot;
            Instance.gameObject.SetActive(true);
            return Instance;
        }

        public static void Hide()
        {
            if (Instance == null) return;
            var cam = Camera.main;
            var orbit = cam != null ? cam.GetComponent<OrbitCamera>() : null;
            if (orbit) orbit.enabled = true;
            Destroy(Instance.gameObject);
            Instance = null;
            // the world scene may already have taken the ocean over (fast logins: SetScene ran before the loading screen)
            bool worldSea = SceneEnvironment.Instance != null && SceneEnvironment.Instance.SeaScene;
            if (Ocean.Instance != null && !worldSea) Destroy(Ocean.Instance.gameObject);
        }

        void Build()
        {
            transform.position = new Vector3(0, 0, 0);
            string path = VcoAssets.Instance.Locator.Find("ini/scenes/Login.ini");
            if (path == null) return;
            _def = SceneDefinition.Load(path);
            var ini = IniFile.Load(path);
            _main = Ship(ini.GetSection("MainShip"), "main ship");
            var traceModel = Ship(ini.GetSection("TraceShip"), "trace ship");
            if (traceModel != null)
            {
                // ride the waves like a world ship (heave / pitch / roll, wake)
                _trace = new GameObject("trace ship root");
                _trace.transform.SetParent(transform, false);
                ShipView.Attach(_trace.transform, traceModel);
            }
            var ms = ini.GetSection("MainShip");
            _speed = Mathf.Clamp(VcoIni.F(ms, "MaxSpeed", 6f), 1f, 20f);
            var ts = ini.GetSection("TraceShip");
            // [TraceShip] PosX/PosZ (-30.21, -313.28), mirrored so the ship comes in with the low sun (azimuth 1.45, +Z) behind it
            _traceStart = new Vector3(Mathf.Abs(VcoIni.F(ts, "PosX", -30f)), 0, Mathf.Abs(VcoIni.F(ts, "PosZ", -313f)));
            if (_main != null) _main.transform.position = Vector3.zero;
            if (_trace != null)
            {
                _trace.transform.position = _traceStart;
                _trace.transform.rotation = Quaternion.LookRotation(new Vector3(-_traceStart.x, 0, -_traceStart.z).normalized * -1f);
            }
            _loginIni = ini;
            LoadMarks();
            if (DockMode)
            {
                // 0.70 (Login.dll FUN_10063960): the front end is the harbour scene 1001000 with the main ship moored
                // (MinSpeed/MaxSpeed 0); select stands on the quay past the bow (rolepos0), creation on the stern deck
                if (_trace != null) _trace.SetActive(false);
                _dockLoading = true;
                BuildDock();
            }
            _deck = W(TryMark("rolepos0/pos00", out var rp) ? rp.Pos : new Vector3(0, 10f, 0));
            _started = Time.time;
            var env = SceneEnvironment.Ensure();
            env.SetScene(-1, _def);
            Built = true;
            _builtFrame = Time.frameCount;
        }

        // ---- 0.70 harbour front end -------------------------------------------------------------------------------------

        /// <summary>0.70 installs (resource/animation_new + ini/scenes/1001000.ini) show the login in harbour scene 1001000.</summary>
        public static bool DockMode
        {
            get
            {
                try { var loc = VcoAssets.Instance.Locator; return loc.HasNewActionSet && loc.Find("ini/scenes/1001000.ini") != null; }
                catch (System.Exception) { return false; }
            }
        }

        /// <summary>Set by the select screen: an account without characters shows the end of camera path 1 (the deck).</summary>
        public bool EmptyAccount { get; set; }

        bool _dock;
        int _dockHour = 9;
        SceneDefinition _dockDef;
        GameObject _dockRoot;
        readonly List<(Transform T, ActorAnimator A, List<Vector3> Path, int Next)> _walkers = new List<(Transform, ActorAnimator, List<Vector3>, int)>();

        async void BuildDock()
        {
            try { await BuildDockAsync(); }
            finally { _dockLoading = false; }
        }

        async System.Threading.Tasks.Task BuildDockAsync()
        {
            _dock = true;
            // FUN_1006a520: the hour is one of 4 / 9 / 16 / 21 (1/6, 1/3, 1/3, 1/6)
            float r = Random.value;
            _dockHour = r < 1f / 6f ? 4 : r < 0.5f ? 9 : r < 5f / 6f ? 16 : 21;
            string path = VcoAssets.Instance.Locator.Find("ini/scenes/1001000.ini");
            _dockDef = SceneDefinition.Load(path);
            GameObject root = null;
            try { root = await SceneBuilder.BuildAsync(1001000); }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] login harbour: " + e.Message); }
            if (this == null) { if (root) Destroy(root); return; }
            if (root == null) return;
            _dockRoot = root;
            root.transform.SetParent(transform, true);
            SceneEnvironment.Ensure().SetScene(1001000, _dockDef);
            _hour = -1;
            // the ship's height: rolepos0/pos00 lands on the quay (agent RE: the waypoint gives no height; quay y ~ 3)
            float shipY = -1.73f;
            if (TryMark("rolepos0/pos00", out var quay))
            {
                var hits = Physics.RaycastAll(new Vector3(quay.Pos.x, 200f, quay.Pos.z), Vector3.down, 400f);
                float best = float.MaxValue;
                foreach (var h in hits)
                    if (h.collider.GetComponent<WalkSurface>() != null && h.distance < best) { best = h.distance; shipY = h.point.y - quay.Pos.y; }
            }
            if (_main != null) _main.transform.SetPositionAndRotation(new Vector3(0, shipY, 0), Quaternion.identity);
            _deck = W(TryMark("rolepos0/pos00", out var rp) ? rp.Pos : new Vector3(0, 10f, 0));
            if (_dockHour >= 4 && _dockHour <= 20) await SpawnDockNpcs();
        }

        static Vector3 ParseVec(string s)
        {
            var p = (s ?? "").Split(',');
            float F(int i) => i < p.Length && float.TryParse(p[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;
            return new Vector3(F(0), F(1), F(2));
        }

        /// <summary>1001000.ini [NPC0..]: MODELID, LOC, YANG (radians), ACTIONS (";" list), WALKPATH (";" points) - DLoginLandNPC.</summary>
        async System.Threading.Tasks.Task SpawnDockNpcs()
        {
            var ini = _dockDef?.Ini;
            if (ini == null) return;
            var holder = new GameObject("harbour npcs").transform;
            holder.SetParent(transform, false);
            for (int i = 0; i < 64; i++)
            {
                var s = ini.GetSection("NPC" + i);
                if (s == null) break;
                int model = VcoIni.I(s, "MODELID", 0);
                if (model <= 0) continue;
                ActorFactory.ActorData data = null;
                try { data = await ActorFactory.Instance.GetAsync(model, new Dictionary<string, int>()); }
                catch (System.Exception) { }
                if (this == null) return;
                if (data == null || !data.Drawable) continue;
                var go = ActorFactory.Instance.Instantiate(data, holder);
                go.name = "npc" + i + " " + model;
                go.transform.position = ParseVec(s.Get("LOC"));
                go.transform.rotation = Quaternion.Euler(0, VcoIni.F(s, "YANG", 0) * Mathf.Rad2Deg, 0);
                var anim = go.GetComponent<ActorAnimator>();
                var walk = new List<Vector3>();
                foreach (string p in (s.Get("WALKPATH") ?? "").Split(';')) if (p.Trim().Length > 0) walk.Add(ParseVec(p));
                var actions = (s.Get("ACTIONS") ?? "standing0").Split(';');
                if (walk.Count > 1) { anim?.Play(true, "walking0", "walk0"); _walkers.Add((go.transform, anim, walk, 1)); }
                else anim?.Play(true, actions[Random.Range(0, actions.Length)].Trim(), "standing0");
            }
        }

        void TickWalkers()
        {
            for (int i = 0; i < _walkers.Count; i++)
            {
                var w = _walkers[i];
                if (w.T == null) continue;
                var target = w.Path[w.Next];
                var d = target - w.T.position;
                d.y = 0;
                float step = 1.4f * Time.deltaTime;
                if (d.magnitude <= step) { w.T.position = new Vector3(target.x, target.y, target.z); w.Next = (w.Next + 1) % w.Path.Count; _walkers[i] = w; continue; }
                w.T.position += d.normalized * step;
                w.T.rotation = Quaternion.Slerp(w.T.rotation, Quaternion.LookRotation(d.normalized), 1f - Mathf.Exp(-6f * Time.deltaTime));
            }
        }

        GameObject Ship(IniSection s, string name)
        {
            if (s == null) return null;
            int id = VcoIni.I(s, "ID", 0);
            int? Prop(string p)
            {
                switch (p)
                {
                    case "S/MastFront": { int v = VcoIni.I(s, "Mast1", -1); return v > 0 ? v : (int?)0; }
                    case "S/MastMiddle": { int v = VcoIni.I(s, "Mast2", -1); return v > 0 ? v : (int?)0; }
                    case "S/MastBack": { int v = VcoIni.I(s, "Mast3", -1); return v > 0 ? v : (int?)0; }
                    // the sail texture item itself (TEXTURES/object/sails/2910001.tga; "% 100" looked up "1" and fell back
                    // to the plain 2900000 sails)
                    case "S/SailTex": return VcoIni.I(s, "Sail", 0);
                    case "S/Flag0": return VcoIni.I(s, "Flag0", 0);
                    case "S/Flag1": return VcoIni.I(s, "Flag1", 0);
                    case "S/Flag2": return VcoIni.I(s, "Flag2", 0);
                    case "S/Level": return 1;
                    case "RatioSailHP": return 100;
                    default: return null;
                }
            }
            var go = id != 0 ? ShipFactory.Instantiate(id, Prop, transform) : null;
            if (go == null) { Debug.Log("[OpenVCO] login stage: ship " + id + " unresolved"); return null; }
            go.name = name;
            return go;
        }

        // ---- Login.dll camera frames (CAMFRAMES = 4) and role places, read from the main ship model ----------------------
        // object/ship/login/2011000.GM carries labels: camerapath1..4 (fromNN camera positions, toNN look-at points),
        // rolepos0 (pos00/pos01: the two character-select places on the stern deck) and rolepos1 (pos00..03 + campos00..03:
        // the four creation archetypes on the main deck and the points the camera turns to). Path 1 sweeps around the ship,
        // 2 goes from the sea to character select, 3 from select to creation, 4 back.

        public enum DeckView { None, Select, Create }

        struct Mark { public Vector3 Pos, Forward; }
        readonly Dictionary<string, Mark> _marks = new Dictionary<string, Mark>(System.StringComparer.OrdinalIgnoreCase);
        DeckView _view = DeckView.None;
        int _focus;
        int _path;
        float _pathStart, _pathTime;
        public bool HasFrames => _marks.Count > 0;
        public int PlayingPath => _path;

        void LoadMarks()
        {
            string gm = VcoAssets.Instance.Locator.Find("MODELS/object/ship/login/2011000.GM");
            if (gm == null) return;
            try
            {
                foreach (var l in OpenVCO.Formats.Models.GmModel.Load(gm).Labels)
                {
                    var m = l.Matrix;
                    var fwd = new Vector3(m.M31, m.M32, m.M33);
                    _marks[l.NodeName + "/" + l.Name] = new Mark { Pos = new Vector3(m.M41, m.M42, m.M43), Forward = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward };
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] login camera frames: " + e.Message); }
        }

        Vector3 W(Vector3 shipLocal) => _main != null ? _main.transform.TransformPoint(shipLocal) : shipLocal;

        bool TryMark(string key, out Mark m) => _marks.TryGetValue(key, out m);

        List<Vector3> Track(int path, string kind)
        {
            var list = new List<Vector3>();
            for (int i = 1; i < 100; i++)
            {
                if (!_marks.TryGetValue($"camerapath{path}/{kind}{i:00}", out var m)) break;
                list.Add(m.Pos);
            }
            return list;
        }

        static Vector3 Sample(List<Vector3> pts, float t)
        {
            if (pts.Count == 0) return Vector3.zero;
            if (pts.Count == 1) return pts[0];
            float f = Mathf.Clamp01(t) * (pts.Count - 1);
            int i = Mathf.Min((int)f, pts.Count - 2);
            return Vector3.Lerp(pts[i], pts[i + 1], f - i);
        }

        /// <summary>Character select or creation on the deck; plays the camera path between them (2 from the sea, 3 to
        /// creation, 4 back to select). focus = creation archetype place 0..3.</summary>
        public void SetView(DeckView view, int focus = 0, float shift = 0f)
        {
            _shift = shift;
            _focus = Mathf.Clamp(focus, -1, 3);
            if (view == _view) return;
            int path = view == DeckView.Select ? (_view == DeckView.Create ? 4 : 2) : view == DeckView.Create ? (_view == DeckView.Select ? 3 : 0) : 0;
            _view = view;
            if (path != 0 && Track(path, "from").Count > 0) { _path = path; _pathStart = Time.time; _pathTime = path == 2 ? 4f : 2.2f; }
            else _path = 0;
        }

        /// <summary>World place and facing of a character-select slot (0 = screen left) or a creation archetype.</summary>
        public bool RolePlace(bool select, int index, out Vector3 pos, out Quaternion rot)
        {
            // seen from the select camera (looking -Z), pos01 is on the left of the screen and pos00 on the right
            string key = select ? (index == 0 ? "rolepos0/pos01" : "rolepos0/pos00") : $"rolepos1/pos{Mathf.Clamp(index, 0, 3):00}";
            if (!TryMark(key, out var m)) { pos = _deck; rot = Quaternion.Euler(0, DeckYaw, 0); return false; }
            pos = W(m.Pos);
            var f = _main != null ? _main.transform.TransformDirection(m.Forward) : m.Forward;
            if (_dock && select)
            {
                // 0.70 pier slots carry an identity matrix; the captures show the character facing the select camera
                var cams = Track(2, "from");
                if (cams.Count > 0) f = W(cams[cams.Count - 1]) - pos;
            }
            else if (!select)
            {
                // the rolepos1 marks' own turns do not face the creation camera: pos00 is turned to it (-60 deg, the
                // camera at -64), pos01/pos02 carry no turn (camera at -52 / -37) and pos03, on the poop deck at the right,
                // is turned the mirrored way (+50 deg, camera at -45), so it stood in profile. Every archetype faces the
                // overview at the end of camera path 3, which the chosen one's camera dollies from (within ~6 deg of it).
                var cams = Track(3, "from");
                if (cams.Count > 0) f = W(cams[cams.Count - 1]) - pos;
            }
            f.y = 0;
            rot = Quaternion.LookRotation(f.sqrMagnitude > 1e-4f ? f : Vector3.forward);
            return true;
        }

        /// <summary>Where the character-select camera comes to rest (the end of camera path 2) and what it looks at, in world
        /// space; false without the Login.dll frames.</summary>
        public bool SelectCamera(out Vector3 pos, out Vector3 look)
        {
            var from = Track(2, "from");
            var to = Track(2, "to");
            pos = W(from.Count > 0 ? from[from.Count - 1] : new Vector3(-2.08f, 12.54f, -23.72f));
            look = W(to.Count > 0 ? to[to.Count - 1] : new Vector3(-0.56f, 13.05f, -26.59f));
            return from.Count > 0 && to.Count > 0;
        }

        /// <summary>Login.ini [Role0..3] index of a creation preview (LANDMODEL + BodyType), for its deck place.</summary>
        public int CreatePlaceFor(int landModel, int body)
        {
            if (_loginIni == null) return 0;
            int fallback = -1;
            for (int i = 0; i < 4; i++)
            {
                var s = _loginIni.GetSection("Role" + i);
                if (s == null) continue;
                if (VcoIni.I(s, "LANDMODEL", 0) != landModel) continue;
                if (VcoIni.I(s, "BodyType", 0) == body) return i;
                if (fallback < 0) fallback = i;
            }
            return Mathf.Max(0, fallback);
        }

        // ---- character creation on the stern deck, as the 2007 client stages it ----------------------------------------
        // The reference recording (BBO client, 2026-10-26) uses this very deck: the barrel and crates by rolepos1/pos00 and
        // pos01, the stairs to the poop deck, the carved stern cabinet behind pos02 and the poop deck rail at pos03. The
        // four archetypes stand at those places in everyday poses (turned the way the marks' own matrices turn them), and
        // the chosen one walks up to a spot in front of the camera and turns to it; choosing another sends it back. The
        // homes, routes and the spot are ship-local, fitted on a height probe of 2011000.GM (deck 10.05, poop deck 12.25,
        // stairs x 2.6..3.9 from z -25.1 up to -27.1 with a handrail at x 2.5, the hatch coaming to z -22.5).

        /// <summary>The showcase spot: 3.75 m in front of the creation camera, just past the hatch coaming.</summary>
        static readonly Vector3 ShowcaseLocal = new Vector3(1.2f, 10.04f, -22.8f);
        /// <summary>Offsets of the homes from the rolepos1 marks: pos01 stands at the near side of the crates it works at,
        /// pos02 a step off the stern cabinet it leans on.</summary>
        static readonly Vector3[] HomeShift = { Vector3.zero, new Vector3(-0.28f, 0f, 0.12f), new Vector3(0f, 0f, 0.2f), Vector3.zero };
        /// <summary>Facing at home (degrees, ship-local); NaN = the mark's own turn. pos01 faces the crates.</summary>
        static readonly float[] HomeYaw = { float.NaN, 30f, float.NaN, float.NaN };
        /// <summary>Lean back (degrees) at home: pos02 rests against the stern cabinet.</summary>
        static readonly float[] HomeLean = { 0f, 0f, 6f, 0f };
        /// <summary>Waypoints between home and the showcase spot (ship-local): round the crates (pos01), off the cabinet
        /// (pos02), and for pos03 behind the handrail's end to the top of the starboard stairs and down them.</summary>
        static readonly Vector3[][] RouteVia =
        {
            new Vector3[0],
            new[] { new Vector3(2.9f, 10.06f, -24.75f) },
            new[] { new Vector3(2.4f, 10.07f, -25.3f) },
            new[] { new Vector3(2.4f, 12.27f, -27.3f), new Vector3(2.9f, 12.26f, -27.15f), new Vector3(2.9f, 10.06f, -25.0f) },
        };

        /// <summary>The creation camera (ship-local); false without the Login.dll frames.</summary>
        public bool CreateCamera(out Vector3 pos, out Vector3 look)
        {
            var from = Track(3, "from");
            var to = Track(3, "to");
            pos = look = Vector3.zero;
            if (from.Count == 0 || to.Count == 0) return false;
            var p = from[from.Count - 1];
            var l = to[to.Count - 1];
            var f = l - p; f.y = 0f;
            f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            pos = p + f * CreateCamForward + Vector3.down * CreateCamDown;
            look = new Vector3(l.x, pos.y + CreateLookUp, l.z) + f * CreateCamForward;
            return true;
        }

        /// <summary>Where creation archetype place 0..3 idles (ship-local), its facing and lean.</summary>
        public bool CreateHome(int place, out Vector3 pos, out float yaw, out float lean)
        {
            place = Mathf.Clamp(place, 0, 3);
            lean = HomeLean[place];
            if (!TryMark($"rolepos1/pos{place:00}", out var m)) { pos = ShowcaseLocal; yaw = 0f; return false; }
            pos = m.Pos + HomeShift[place];
            yaw = float.IsNaN(HomeYaw[place]) ? Mathf.Atan2(m.Forward.x, m.Forward.z) * Mathf.Rad2Deg : HomeYaw[place];
            return true;
        }

        /// <summary>The walk from a creation place to the showcase spot (ship-local, home first, the spot last).</summary>
        public List<Vector3> CreateRoute(int place)
        {
            var route = new List<Vector3>();
            if (CreateHome(place, out var home, out _, out _)) route.Add(home);
            route.AddRange(RouteVia[Mathf.Clamp(place, 0, 3)]);
            route.Add(ShowcaseLocal);
            return route;
        }

        /// <summary>The showcase spot (ship-local) and the facing (degrees) that turns a character there to the camera.</summary>
        public Vector3 Showcase(out float yawToCamera)
        {
            yawToCamera = 0f;
            if (CreateCamera(out var cp, out _))
            {
                var d = cp - ShowcaseLocal;
                yawToCamera = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            }
            return ShowcaseLocal;
        }

        /// <summary>Ship-local to world (the creation places move with the main ship).</summary>
        public Vector3 ShipPoint(Vector3 local) => W(local);
        public Quaternion ShipRotation => _main != null ? _main.transform.rotation : Quaternion.identity;

        IniFile _loginIni;
        float _shift;

        /// <summary>Character creation zoom: -1 = the original framing of the chosen archetype, 0 = the OpenVCO default (closer),
        /// 1 = a close view of the face.</summary>
        public static float CreateZoom;

        /// <summary>Character creation camera (ship-local, fitted on the reference recording in a glTF preview of the same
        /// deck): the end of camera path 3 moved CreateCamForward (m) along its view and CreateCamDown (m) lower, looking
        /// level (CreateLookUp m above the eye) at a vertical field of view of CreateFov degrees. The figures by the barrel,
        /// the crates and the stern cabinet then sit where the recording has them. CreateNear: distance (m) of the full face
        /// zoom; CreateBack: how far (m) the wheel pulls back. AgentBridge "createcam" sets them live.</summary>
        public static float CreateCamForward = 0.3f, CreateCamDown = 0.4f, CreateLookUp = 0.05f, CreateFov = 38f;
        public static float CreateNear = 0.6f, CreateBack = 1.2f;
        /// <summary>Height (m) of the face above the showcase spot, the target of the zoom.</summary>
        public static float CreateFace = 1.75f;
        /// <summary>The zoom character creation opens at: 0 = the whole figure at the showcase spot, as the recording.</summary>
        public static float CreateRest = 0f;

        /// <summary>
        /// Character select only: share of the way from the end of camera path 2 towards its look-at point the camera rests
        /// at (negative = behind it), and the vertical field of view there (NaN = the camera's own). Fitted live on the 0.70
        /// captures (AUDIT 104): the path-2 end at Unity's 60 degree view showed the pier and its bales at 0.75 of the
        /// original's size while the character was 0.93; half the path-2 distance farther back at 39 degrees matches both
        /// (bales 107 x 165 px vs 105 x 175, character 213 px vs 212). AgentBridge "selectcam" sets them live.
        /// </summary>
        public static float SelectDolly = -0.5f;
        public static float SelectFov = 39f;
        float _normalFov = float.NaN, _pathFrom = -1f;

        void DeckCamera(Camera cam)
        {
            if (!HasFrames) return;
            Vector3 pos, look;
            List<Vector3> from, to;
            bool selecting = false, creating = false;
            float pathBlend = -1f;
            if (float.IsNaN(_normalFov)) _normalFov = cam.fieldOfView;
            if (_path != 0)
            {
                from = Track(_path, "from"); to = Track(_path, "to");
                if (_pathFrom < 0f) { _pathFrom = cam.fieldOfView; _pathPos0 = cam.transform.position; _pathRot0 = cam.transform.rotation; }
                float t = Mathf.Clamp01((Time.time - _pathStart) / _pathTime);
                // the flight starts from where the camera is (the rest views sit off the paths' ends)
                pathBlend = Mathf.SmoothStep(0f, 1f, t / 0.25f);
                float e = t * t * (3f - 2f * t);
                pos = Sample(from, e); look = Sample(to, e);
                // the field of view follows the flight to the one of the view it lands in
                float landFov = _view == DeckView.Create ? CreateFov : !float.IsNaN(SelectFov) ? SelectFov : _normalFov;
                cam.fieldOfView = Mathf.Lerp(_pathFrom, landFov, e);
                if (t >= 1f) _path = 0;
            }
            else if (_view == DeckView.Create && CreateCamera(out pos, out look))
            {
                // creation (BBO 2007 flow, reference recording 2026-10-26): one camera for the whole screen, a little past
                // and below the end of path 3; the archetypes stay at their places and the chosen one walks up to the
                // showcase spot in front of it. The wheel zooms in on the showcase face (CreateZoom 0..1) or back (-1..0).
                creating = true;
                if (_focus >= 0)
                {
                    float z = Mathf.Clamp(CreateZoom, -1f, 1f);
                    var face = ShowcaseLocal + Vector3.up * CreateFace;
                    if (z > 0f)
                    {
                        var back = pos - face; back.y = 0f;
                        back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
                        var near = face + back * CreateNear + Vector3.up * 0.03f;
                        pos = Vector3.Lerp(pos, near, z);
                        look = Vector3.Lerp(look, face, z);
                    }
                    else if (z < 0f)
                    {
                        var away = pos - look; away.y = 0f;
                        pos += (away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.back) * (-z * CreateBack);
                    }
                }
                // birthplace step: the chart covers the left half, so the showcase moves to the right of the screen
                if (_shift < 0f) look -= Vector3.Cross(Vector3.up, (look - pos).normalized) * 1.1f;
            }
            else if (_dock && EmptyAccount && CreateCamera(out pos, out look))
            {
                // 0.70, no characters: on the stern deck by the stairs, as the 0.70 capture "Please select a character" shows
                // (RE suggested the end of path 1, a view of the moored ship from the water; the capture is on deck: the
                // end of path 3, the creation overview, matches it); the creation camera, so creation opens without a jump
                creating = true;
            }
            else
            {
                // character select: the end of path 2, a little low on the stern deck looking up at the two places
                from = Track(2, "from"); to = Track(2, "to");
                pos = from.Count > 0 ? from[from.Count - 1] : new Vector3(-2.08f, 12.54f, -23.72f);
                look = to.Count > 0 ? to[to.Count - 1] : new Vector3(-0.56f, 13.05f, -26.59f);
                selecting = true;
                pos += (look - pos) * Mathf.Clamp(SelectDolly, -2f, 0.95f);
            }
            var wp = W(pos);
            var wl = W(look);
            float k = _path != 0 ? 1f : 1f - Mathf.Exp(-4f * Time.deltaTime);
            if (_path == 0)
            {
                _pathFrom = -1f;
                float fov = creating ? CreateFov : selecting && !float.IsNaN(SelectFov) ? SelectFov : _normalFov;
                if (!Mathf.Approximately(cam.fieldOfView, fov)) cam.fieldOfView = Mathf.Abs(cam.fieldOfView - fov) < 0.05f ? fov : Mathf.Lerp(cam.fieldOfView, fov, k);
            }
            if (pathBlend >= 0f)
            {
                cam.transform.position = Vector3.Lerp(_pathPos0, wp, pathBlend);
                cam.transform.rotation = Quaternion.Slerp(_pathRot0, Quaternion.LookRotation(wl - wp), pathBlend);
                return;
            }
            cam.transform.position = Vector3.Lerp(cam.transform.position, wp, k);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(wl - wp), k);
        }

        Vector3 _pathPos0;
        Quaternion _pathRot0 = Quaternion.identity;

        void Update()
        {
            if (!Built) return;
            OceanWaves.Tick();
            if (_dock)
            {
                _props["Hour"] = _dockHour;
                _props["WeatherType"] = 3;
                _props["WindLevel"] = 3;   // 0-12 scale: a breeze, 1 on the visual scale
                var denv = SceneEnvironment.Ensure();
                if (_hour != _dockHour) { _hour = _dockHour; denv.HourOverride = null; }
                denv.Tick(_props);
                if (_main != null && !_main.activeSelf) _main.SetActive(true);
                TickWalkers();
                return;
            }
            int hour = _shot == Shot.Sea ? 0 : 2;
            _props["Hour"] = hour;
            _props["WeatherType"] = 3;
            _props["WindLevel"] = 9;   // 0-12 scale (SceneEnvironment.VisualWind): 3 on the visual scale, as before
            var env = SceneEnvironment.Ensure();
            if (_hour != hour) { _hour = hour; env.HourOverride = null; }
            env.Tick(_props);
            if (_trace != null)
            {
                // sails towards the camera and on past the deck, then starts over
                float d = (Time.time - _started) * _speed;
                var aim = new Vector3(28f, 0, -80f);
                var dir = (aim - _traceStart).normalized;
                var p = _traceStart + dir * d;
                if (d > (aim - _traceStart).magnitude) { _started = Time.time; p = _traceStart; }
                p.y = OceanWaves.SeaLevel;
                _trace.transform.position = p;
                _trace.transform.rotation = Quaternion.LookRotation(dir);
            }
            if (_main != null && _main.activeSelf != (_shot == Shot.Deck)) { _main.SetActive(_shot == Shot.Deck); _builtFrame = Time.frameCount; }
            if (_main != null)
            {
                var mp = _main.transform.position;
                mp.y = OceanWaves.Height(0, 0) * 0.5f;
                _main.transform.position = mp;
                _main.transform.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.6f) * 0.8f, 0, Mathf.Sin(Time.time * 0.45f) * 1.2f);
            }
        }

        void LateUpdate()
        {
            if (!Built) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (_orbit == null) _orbit = cam.GetComponent<OrbitCamera>();
            if (_orbit) _orbit.enabled = false;
            if (_shot == Shot.Deck)
            {
                if (_main != null) _deck = RolePlace(true, 0, out var dp, out _) ? dp : _deck;
                DeckCamera(cam);
                return;
            }
            _view = DeckView.None;
            if (!float.IsNaN(_normalFov) && !Mathf.Approximately(cam.fieldOfView, _normalFov)) cam.fieldOfView = _normalFov;
            if (_dock && HasFrames)
            {
                // 0.70 login / server select: the END of camera path 1, ahead of the bow on the port side looking aft along
                // the moored ship (capture 91-v070-visual/01-front/02-login: figurehead left of centre, the hull running
                // away to the right, the fore yards overhead; the start of the path, off the starboard bow, showed the ship
                // the other way round). Path 2 (to character select) starts at this very point. A slow drift of 6 % of
                // the path keeps the shot alive.
                var f1 = Track(1, "from"); var t1 = Track(1, "to");
                if (f1.Count > 0 && t1.Count > 0)
                {
                    float k = 1f - Mathf.PingPong((Time.time - _started) * 0.004f, 0.06f);
                    var p1 = W(Sample(f1, k)); var l1 = W(Sample(t1, k));
                    cam.transform.SetPositionAndRotation(p1, Quaternion.LookRotation(l1 - p1));
                    return;
                }
            }
            // low over the water beside the main ship, watching the trace ship come in with the sun ahead
            float t = (Time.time - _started) * 0.02f;
            var target = _trace != null ? _trace.transform.position + Vector3.up * 14f : new Vector3(0, 10, 100);
            var pos = new Vector3(Mathf.Sin(t) * 3f, 4.5f, -10f);
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(target - pos), 1f - Mathf.Exp(-2f * Time.deltaTime));
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}

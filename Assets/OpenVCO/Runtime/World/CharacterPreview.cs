using System.Collections.Generic;
using OpenVCO.CameraRig;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>Character-select / creation preview: up to two characters assembled from their appearance (role, face,
    /// body, hair, hair colour, worn hat), standing left and right of the screen centre away from any scene, idling and
    /// facing the camera (the arrow buttons turn them; 0.70 stands them still on the deck), framed by the main camera. <see cref="Show(CharacterSlotInfo)"/> shows one, centred.</summary>
    public sealed class CharacterPreview : MonoBehaviour
    {
        static CharacterPreview _current;
        /// <summary>The deck of the Login.ini main ship when the 3D front-end stage is up, else a void far below.</summary>
        static Vector3 Origin => LoginStage.Instance != null && LoginStage.Instance.Built ? LoginStage.Instance.Deck : new Vector3(0, -500, 0);
        static bool OnDeck => LoginStage.Instance != null && LoginStage.Instance.Built;
        // 2 character-select places, or the 4 creation archetypes (0.70 "Please select a character", Login.ini Role0-3)
        const int Stands = 4;
        readonly GameObject[] _models = new GameObject[Stands];
        readonly Transform[] _stands = new Transform[Stands];
        readonly string[] _keys = new string[Stands];
        readonly int[] _versions = new int[Stands];
        readonly float[] _yaw = { 180f, 180f, 180f, 180f };
        bool _candidates;
        int _place = -1;
        OrbitCamera _orbit;
        Camera _cam;
        CameraClearFlags _savedFlags;
        Color _savedColor;
        bool _pair;
        bool _single;
        float _cameraShift;
        CharacterSlotInfo _slot0;
        public static bool Ready => _current != null && (_current._models[0] != null || _current._models[1] != null);
        // a model is being loaded for the stand (shown when it is complete; the old one stays until then)
        readonly bool[] _loading = new bool[Stands];
        /// <summary>No character model is still loading (the front end's reveal waits for this).</summary>
        public static bool Settled
        {
            get
            {
                if (_current == null) return true;
                for (int i = 0; i < Stands; i++) if (_current._loading[i]) return false;
                return true;
            }
        }
        /// <summary>A stand that shows nothing yet is still loading: all stands stay hidden until then, so the characters
        /// (the two select slots, the four creation archetypes) come in together rather than one after the other.</summary>
        bool FirstLoad
        {
            get
            {
                for (int i = 0; i < Stands; i++) if (_loading[i] && _models[i] == null) return true;
                return false;
            }
        }
        /// <summary>Turn speed in degrees per second (0 = only the arrow buttons turn them).</summary>
        public static float Spin = 0f;

        static CharacterPreview Ensure()
        {
            if (_current != null) return _current;
            var go = new GameObject("Character preview");
            go.transform.position = Origin;
            _current = go.AddComponent<CharacterPreview>();
            for (int i = 0; i < Stands; i++)
            {
                _current._stands[i] = new GameObject("stand" + i).transform;
                _current._stands[i].SetParent(go.transform, false);
            }
            return _current;
        }

        /// <summary>One character in the middle (character creation, single slot).</summary>
        /// <param name="pack">Character pack to show (creation); null = the own character's remembered pack, if any.</param>
        /// <param name="place">Creation archetype place on the deck (Login.ini Role index), -1 = from the role and body.</param>
        public static void Show(CharacterSlotInfo slot, float cameraShift = 0f, string pack = null, int place = -1)
        {
            if (slot == null) { Hide(); return; }
            var p = Ensure();
            p._pair = false;
            p._single = false;
            p._candidates = false;
            p._place = place;
            p._cameraShift = cameraShift;
            p._slot0 = slot;
            p.ResetDeck();
            p.Build(0, slot, pack);
            for (int i = 1; i < Stands; i++) p.Build(i, null);
        }

        /// <summary>Creation step 1 ("Please select a character"): the archetypes at their Login.ini places on the deck
        /// (rolepos1 pos00..03) in everyday poses, seen from the creation camera; the player clicks one
        /// (<see cref="CandidateAt"/>). One that stood at the showcase spot walks back to its place.</summary>
        public static void ShowCandidates(IReadOnlyList<CharacterSlotInfo> roles)
        {
            var p = Ensure();
            p._pair = false;
            p._single = false;
            p._candidates = true;
            p._cameraShift = 0f;
            p._slot0 = null;
            p.SendBack(-1);
            for (int i = 0; i < Stands; i++)
            {
                if (roles != null && i < roles.Count && p._models[i] == null) p._yaw[i] = 180f;
                p.Build(i, roles != null && i < roles.Count ? roles[i] : null);
            }
        }

        /// <summary>Creation step 2 on the deck: the archetype of place 0..3 in the chosen look walks up to the showcase
        /// spot in front of the camera and turns to it (the one there before walks back); the others stay at their places.
        /// A new look replaces the model where it stands once it is loaded.</summary>
        public static void Feature(int place, CharacterSlotInfo slot, string pack = null, float cameraShift = 0f)
        {
            var p = Ensure();
            p._pair = false;
            p._single = false;
            p._candidates = true;
            p._cameraShift = cameraShift;
            p._slot0 = slot;
            place = Mathf.Clamp(place, 0, Stands - 1);
            p.SendBack(place);
            p.SendOut(place);
            p.Build(place, slot, pack);
        }

        /// <summary>The featured archetype stands at the showcase spot (not walking).</summary>
        public static bool FeaturedArrived => _current != null && _current._featured >= 0 && _current._walk[_current._featured] == Walk.Shown;

        /// <summary>The creation archetype under a screen ray (index into ShowCandidates), or -1.</summary>
        public static int CandidateAt(Ray ray, int except = -1)
        {
            if (_current == null || !_current._candidates) return -1;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Stands; i++)
            {
                var m = _current._models[i];
                if (m == null || i == except) continue;
                var rs = m.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                Bounds b = default;
                bool any = false;
                foreach (var r in rs) { if (!r.enabled) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                if (any && b.IntersectRay(ray, out float d) && d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>World point above a creation archetype's head (selection marker), or null.</summary>
        public static Vector3? CandidateTop(int index)
        {
            if (_current == null || index < 0 || index >= Stands || _current._models[index] == null) return null;
            var rs = _current._models[index].GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return null;
            var b = rs[0].bounds;
            foreach (var r in rs) if (r.enabled) b.Encapsulate(r.bounds);
            return new Vector3(b.center.x, b.max.y + 0.15f, b.center.z);
        }

        /// <summary>0.70 character select: one character at a time, standing in the middle of the quay (between the two
        /// rolepos0 places), the account's others reached with Previous / Next.</summary>
        public static void ShowSelected(CharacterSlotInfo slot)
        {
            if (LoginStage.Instance != null) LoginStage.Instance.EmptyAccount = slot == null;
            var p = Ensure();
            p._pair = true;
            p._single = true;
            p._candidates = false;
            p._cameraShift = 0f;
            p.ResetDeck();
            p.Build(0, slot);
            for (int i = 1; i < Stands; i++) p.Build(i, null);
        }

        /// <summary>The two character-select slots (null = empty).</summary>
        public static void ShowPair(CharacterSlotInfo left, CharacterSlotInfo right)
        {
            if (LoginStage.Instance != null) LoginStage.Instance.EmptyAccount = left == null && right == null;
            var p = Ensure();
            p._pair = true;
            p._single = false;
            p._candidates = false;
            p._cameraShift = 0f;
            p.ResetDeck();
            p.Build(0, left);
            p.Build(1, right);
            for (int i = 2; i < Stands; i++) p.Build(i, null);
        }

        /// <summary>Turn one of the characters (arrow buttons).</summary>
        public static void Turn(int index, float degrees)
        {
            if (_current == null) return;
            index = Mathf.Clamp(index, 0, Stands - 1);
            _current._yaw[index] += degrees;
        }

        /// <summary>All characters face the camera again (a new creation archetype).</summary>
        public static void ResetTurn()
        {
            if (_current == null) return;
            for (int i = 0; i < Stands; i++) _current._yaw[i] = 180f;
        }

        public static void Hide()
        {
            if (_current == null) return;
            if (_current._orbit) _current._orbit.enabled = true;
            if (_current._cam != null && !OnDeck) { _current._cam.clearFlags = _current._savedFlags; _current._cam.backgroundColor = _current._savedColor; }
            Destroy(_current.gameObject);
            _current = null;
        }

        public static Dictionary<string, int> Appearance(CharacterSlotInfo s) => new Dictionary<string, int>
        {
            ["Face"] = s.Face, ["BodyType"] = s.Body, ["Hair"] = s.Hair, ["HairColor"] = s.HairColor,
            ["TexColor"] = s.TexColor, ["Hat"] = s.Hat, ["CapColor"] = s.CapColor,
        };

        static string Key(CharacterSlotInfo s, string pack) => s == null ? "" : $"{s.Role}|{s.Face}|{s.Body}|{s.Hair}|{s.HairColor}|{s.TexColor}|{s.Hat}|{s.CapColor}|{pack}";

        async void Build(int index, CharacterSlotInfo slot, string pack = null)
        {
            pack ??= slot != null ? Core.ClientConfig.Current.CharacterModelOf(slot.Name) : null;
            if (pack != null && CharacterPacks.Find(pack) == null) pack = null;
            string key = Key(slot, pack);
            if (key == _keys[index] && (_models[index] != null || slot == null)) return;
            _keys[index] = key;
            int version = ++_versions[index];
            _loading[index] = slot != null;
            if (slot == null)
            {
                if (_models[index]) Destroy(_models[index]);
                _models[index] = null;
                return;
            }
            ActorFactory.ActorData data = null;
            CharacterPack loaded = null;
            var look = Appearance(slot);
            try
            {
                data = await ActorFactory.Instance.GetAsync(slot.Role, look);
                if (pack != null) loaded = await CharacterPacks.LoadAsync(pack);
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] preview: " + e.Message); }
            if (this == null || version != _versions[index]) return;
            _loading[index] = false;
            if (_models[index]) Destroy(_models[index]);
            if (data == null || !data.Drawable) { Debug.Log($"[OpenVCO] preview: role {slot.Role} unresolved"); return; }
            _models[index] = ActorFactory.Instance.Instantiate(data, _stands[index]);
            if (loaded != null) PackAvatar.Attach(_models[index], data, loaded, look);
            _models[index].GetComponent<ActorAnimator>()?.Play(true, "standing0", "wait0");
        }

        // ---- character creation on the deck ----------------------------------------------------------------------------
        // The 2007 client (reference recording 2026-10-26) keeps the creation camera still: the four archetypes idle at
        // their places, the chosen one walks to the showcase spot in front of the camera (1.6 s from the barrel as in the
        // recording; 3.7 s round the handrail and down the stairs from the poop deck, the recording's woman needs 2.8 s),
        // turns to the camera and stands; Previous or another choice sends it
        // back along the same way, where it turns to its place's facing and takes up its pose again. Homes and routes
        // are LoginStage's (ship-local); the poses are 0.70 clips of mainman.ani / mainwoman.ani.

        enum Walk { Home, Out, Shown, Back }
        readonly Walk[] _walk = new Walk[Stands];
        readonly int[] _leg = new int[Stands];
        readonly bool[] _placed = new bool[Stands];
        readonly Vector3[] _at = new Vector3[Stands];       // ship-local feet
        readonly float[] _heading = new float[Stands];      // ship-local yaw, degrees
        readonly float[] _leaning = new float[Stands];      // 0..1 of the home's lean
        readonly List<Vector3>[] _routes = new List<Vector3>[Stands];
        int _featured = -1;

        /// <summary>Walking pace on the deck (m/s; the recording's ~1.8) and on the stairs (horizontal m/s), the turn rate
        /// (degrees/s) and the walk clip's own pace (TownLife.WalkClipSpeed: walking0 at speed 1).</summary>
        public static float DeckWalk = 1.8f, StairWalk = 1.6f, DeckTurn = 540f;
        const float WalkClipPace = 1.4f;

        /// <summary>The everyday pose of each place (Login.ini Role0..3): the man by the barrel thinking, hand on chin
        /// (think0), the woman at the crates working (clean0_1), the man at the stern cabinet leaning back on it with his
        /// hands on his hips (wait0, plus HomeLean), the woman on the poop deck looking out over the rail (overlook0_1).
        /// Gestures are held: the clip plays in to Lo, then sways slowly between Lo and Hi, and from time to time plays
        /// out to its end for a short rest in standing0. Work clips loop.</summary>
        static readonly (string Clip, float Lo, float Hi, bool Work)[] Idle =
        {
            ("think0", 0.3f, 0.7f, false), ("clean0_1", 0f, 1f, true), ("wait0", 0.3f, 0.7f, false), ("overlook0_1", 0.3f, 0.7f, false),
        };
        /// <summary>The held part of a gesture plays this many times slower.</summary>
        public static float HoldSlow = 3f;

        enum Pose { None, Rest, Enter, Hold, Exit, Work }
        struct Routine { public Pose Pose; public float Since, Until; public ActorAnimator For; }
        readonly Routine[] _routine = new Routine[Stands];

        void ResetDeck()
        {
            _featured = -1;
            for (int i = 0; i < Stands; i++) { _placed[i] = false; _walk[i] = Walk.Home; _routine[i] = default; _leaning[i] = 0f; }
        }

        /// <summary>The featured archetype (unless it is keep) walks back to its place.</summary>
        void SendBack(int keep)
        {
            if (_featured >= 0 && _featured != keep) Turnabout(_featured, Walk.Back);
            if (keep < 0) _featured = -1;
        }

        void SendOut(int place)
        {
            _featured = place;
            Turnabout(place, Walk.Out);
        }

        /// <summary>Starts (or reverses) a walk along the place's route: Out towards the showcase spot, Back home.</summary>
        void Turnabout(int i, Walk to)
        {
            var w = _walk[i];
            if (w == to || (to == Walk.Out && w == Walk.Shown) || (to == Walk.Back && w == Walk.Home)) return;
            var stage = LoginStage.Instance;
            if (stage == null) return;
            _routes[i] = stage.CreateRoute(i);
            int last = _routes[i].Count - 1;
            if (!_placed[i]) { _walk[i] = to == Walk.Out ? Walk.Home : Walk.Shown; w = _walk[i]; }
            // between two waypoints the walk turns round to the one it came from
            if (w == Walk.Home) _leg[i] = 1;
            else if (w == Walk.Shown) _leg[i] = last - 1;
            else _leg[i] = Mathf.Clamp(_leg[i] + (to == Walk.Out ? 1 : -1), 0, last);
            _walk[i] = to;
            _routine[i].Pose = Pose.None;
        }

        void TickDeck(LoginStage stage, int i, float dt)
        {
            if (!stage.CreateHome(i, out var home, out float homeYaw, out float lean)) return;
            if (!_placed[i])
            {
                _placed[i] = true;
                if (_walk[i] == Walk.Out || _walk[i] == Walk.Shown)
                {
                    // the first frame of a direct pick: already walking from home
                    _at[i] = home; _heading[i] = homeYaw; _walk[i] = Walk.Home; Turnabout(i, Walk.Out);
                }
                else { _at[i] = home; _heading[i] = homeYaw; _walk[i] = Walk.Home; }
            }
            var a = _models[i] != null ? _models[i].GetComponent<ActorAnimator>() : null;
            var route = _routes[i];
            float faceYaw = homeYaw;
            bool moving = false;
            float pace = DeckWalk;
            if ((_walk[i] == Walk.Out || _walk[i] == Walk.Back) && route != null && route.Count > 1)
            {
                int dir = _walk[i] == Walk.Out ? 1 : -1;
                int leg = Mathf.Clamp(_leg[i], 0, route.Count - 1);
                var target = route[leg];
                var d = target - _at[i];
                var flat = new Vector3(d.x, 0f, d.z);
                float dist = flat.magnitude;
                // the leg's slope picks the pace: the stairs are taken slower
                var from = route[Mathf.Clamp(leg - dir, 0, route.Count - 1)];
                var span = target - from;
                float run = new Vector2(span.x, span.z).magnitude;
                pace = Mathf.Abs(span.y) > 0.3f * Mathf.Max(0.01f, run) ? StairWalk : DeckWalk;
                if (dist > 1e-3f) faceYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                _heading[i] = Mathf.MoveTowardsAngle(_heading[i], faceYaw, DeckTurn * dt);
                // turn on the spot first when the way lies behind (the recording turns, then walks)
                if (Mathf.Abs(Mathf.DeltaAngle(_heading[i], faceYaw)) < 70f)
                {
                    float step = pace * dt;
                    moving = true;
                    if (dist <= step)
                    {
                        _at[i] = target;
                        _leg[i] = leg + dir;
                        if (_leg[i] >= route.Count) { _walk[i] = Walk.Shown; _leg[i] = route.Count - 1; }
                        else if (_leg[i] < 0) { _walk[i] = Walk.Home; _leg[i] = 0; _routine[i].Pose = Pose.None; }
                    }
                    else _at[i] += d * (step / dist);
                }
            }
            if (_walk[i] == Walk.Shown)
            {
                stage.Showcase(out faceYaw);
                faceYaw += _yaw[i] - 180f;   // dragging turns the shown character (180 = facing the camera)
                _heading[i] = Mathf.MoveTowardsAngle(_heading[i], faceYaw, DeckTurn * 0.6f * dt);
            }
            else if (_walk[i] == Walk.Home)
            {
                _at[i] = Vector3.MoveTowards(_at[i], home, 2f * dt);
                _heading[i] = Mathf.MoveTowardsAngle(_heading[i], homeYaw, DeckTurn * 0.6f * dt);
            }
            bool settledHome = _walk[i] == Walk.Home && Mathf.Abs(Mathf.DeltaAngle(_heading[i], homeYaw)) < 2f;
            _leaning[i] = Mathf.MoveTowards(_leaning[i], settledHome ? 1f : 0f, dt / 0.6f);
            _stands[i].SetPositionAndRotation(stage.ShipPoint(_at[i]),
                stage.ShipRotation * Quaternion.Euler(0f, _heading[i], 0f) * Quaternion.Euler(-lean * _leaning[i], 0f, 0f));
            if (a == null) return;
            if (moving)
            {
                a.Speed = Mathf.Clamp(pace / WalkClipPace, 0.7f, 1.4f);
                a.Play(true, "walking0", "walk0");
                _routine[i].Pose = Pose.None;
            }
            else if (_walk[i] == Walk.Home && settledHome) Everyday(i, a, dt);
            else
            {
                a.Speed = 1f;
                a.Play(true, "standing0", "wait0");
                _routine[i].Pose = Pose.None;
            }
        }

        /// <summary>The place's everyday pose (Idle), held, swaying and resting by turns.</summary>
        void Everyday(int i, ActorAnimator a, float dt)
        {
            var idle = Idle[Mathf.Clamp(i, 0, Idle.Length - 1)];
            ref var r = ref _routine[i];
            if (r.For != a || r.Pose == Pose.None)
            {
                // a new model or just back home: straight into the held pose when the screen opens, else from its start
                bool first = r.For == null;
                r.For = a;
                Next(i, a, idle, idle.Work ? Pose.Work : first ? Pose.Hold : Pose.Enter);
                if (first) r.Since = Random.Range(0f, 4f);   // the four do not sway in step
            }
            r.Since += dt;
            float len = Mathf.Max(0.1f, a.Length(idle.Clip));
            switch (r.Pose)
            {
                case Pose.Rest:
                    a.Speed = 1f;
                    if (r.Since >= r.Until) Next(i, a, idle, idle.Work ? Pose.Work : Pose.Enter);
                    break;
                case Pose.Work:
                    a.Speed = 0.85f;
                    if (r.Since >= r.Until) Next(i, a, idle, Pose.Rest);
                    break;
                case Pose.Enter:
                    a.Speed = 1f;
                    if (a.CurrentClip != idle.Clip) { Next(i, a, idle, Pose.Rest); break; }
                    if (a.Phase >= idle.Lo) { r.Pose = Pose.Hold; r.Since = 0f; }
                    break;
                case Pose.Hold:
                {
                    if (a.CurrentClip != idle.Clip) { Next(i, a, idle, Pose.Rest); break; }
                    a.Speed = 0f;
                    float period = Mathf.Max(0.5f, 2f * (idle.Hi - idle.Lo) * len * HoldSlow);
                    float t = r.Since % period;
                    a.Phase = idle.Lo + (idle.Hi - idle.Lo) * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * t / period));
                    // leave at the far end of a sway, so the clip plays out from there
                    if (r.Since >= r.Until && t >= period * 0.5f) { a.Phase = idle.Hi; r.Pose = Pose.Exit; r.Since = 0f; a.Speed = 1f; }
                    break;
                }
                case Pose.Exit:
                    a.Speed = 1f;
                    if (a.CurrentStopped || a.CurrentClip != idle.Clip) Next(i, a, idle, Pose.Rest);
                    break;
            }
        }

        void Next(int i, ActorAnimator a, (string Clip, float Lo, float Hi, bool Work) idle, Pose pose)
        {
            ref var r = ref _routine[i];
            r.Pose = pose;
            r.Since = 0f;
            switch (pose)
            {
                case Pose.Rest:
                    r.Until = Random.Range(2.5f, 4.5f);
                    a.Play(true, "standing0", "wait0");
                    break;
                case Pose.Work:
                    r.Until = Random.Range(10f, 16f);
                    if (a.Play(true, idle.Clip) == null) a.Play(true, "standing0");
                    break;
                default:
                    r.Until = Random.Range(9f, 15f);
                    if (a.PlayOnce(idle.Clip).Name == null) { r.Pose = Pose.Rest; a.Play(true, "standing0"); }
                    break;
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            float distance = _pair ? 4.6f : 3.6f;
            // character-select name plates sit +-235 px (of the 768 px high 4:3 layout) from the screen centre
            float worldPerPixel = cam != null ? 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 768f : 0.006f;
            float spread = _pair ? 235f * worldPerPixel : 0f;
            bool hideAll = FirstLoad;
            for (int i = 0; i < Stands; i++)
            {
                if (!OnDeck) _yaw[i] += Spin * Time.deltaTime;
                _stands[i].localPosition = new Vector3(i == 0 ? -spread : spread, 0, 0);
                _stands[i].localRotation = Quaternion.Euler(0, _yaw[i], 0); // 180 = facing the camera (models face +Z)
                _stands[i].localScale = hideAll ? Vector3.zero : Vector3.one;
            }
            if (cam == null) return;
            if (_cam != cam)
            {
                _cam = cam;
                _savedFlags = cam.clearFlags;
                _savedColor = cam.backgroundColor;
            }
            if (_orbit == null) _orbit = cam.GetComponent<OrbitCamera>();
            if (_orbit) _orbit.enabled = false;
            transform.position = Origin;
            if (OnDeck && LoginStage.Instance.HasFrames)
            {
                // the Login.dll places: select = rolepos0 on the stern deck, creation = rolepos1 per archetype; the stage
                // drives the camera along its paths
                var stage = LoginStage.Instance;
                transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (_candidates)
                {
                    // creation: one camera; the archetypes at their places, the chosen one walking to the showcase spot
                    stage.SetView(LoginStage.DeckView.Create, _featured, _cameraShift);
                    for (int i = 0; i < Stands; i++) TickDeck(stage, i, Time.deltaTime);
                    return;
                }
                int place = 0;
                if (!_pair && _slot0 != null) place = _place >= 0 ? _place : stage.CreatePlaceFor(_slot0.Role, _slot0.Body);
                stage.SetView(_pair ? LoginStage.DeckView.Select : LoginStage.DeckView.Create, place, _cameraShift);
                for (int i = 0; i < 2; i++)
                {
                    stage.RolePlace(_pair, _pair ? i : place, out var p, out var r);
                    if (_single && i == 0 && stage.RolePlace(true, 1, out var p1, out _))
                    {
                        p = (p + p1) * 0.5f;
                        // 0.70 one-character select: the character stands right above its name ribbon, centred at
                        // x 428 of the 1024-wide layout (captures 90-v070/01-front 03/04); the midpoint of the two 1.21
                        // slots put it ~60 px off, so the place is moved across the select camera's line of sight
                        if (stage.SelectCamera(out var camPos, out var camLook))
                        {
                            var fwd = camLook - camPos; fwd.y = 0f;
                            if (fwd.sqrMagnitude > 1e-4f)
                            {
                                fwd.Normalize();
                                var right = Vector3.Cross(Vector3.up, fwd);
                                float depth = Mathf.Max(0.5f, Vector3.Dot(p - camPos, fwd));
                                float tanHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
                                const float ribbonX = 428f / 1024f;
                                float lateral = (ribbonX * 2f - 1f) * depth * tanHalf;
                                p += right * (lateral - Vector3.Dot(p - camPos, right));
                            }
                            // rolepos0/pos01 faces the camera from its own place: turn the moved character to the camera
                            var toCam = camPos + (camLook - camPos) * Mathf.Clamp(LoginStage.SelectDolly, -2f, 0.95f) - p; toCam.y = 0f;
                            if (toCam.sqrMagnitude > 1e-4f) r = Quaternion.LookRotation(toCam);
                        }
                    }
                    _stands[i].SetPositionAndRotation(p, r * Quaternion.Euler(0, _yaw[i] - 180f, 0));
                }
                return;
            }
            if (OnDeck)
            {
                // on the ship's deck at sunset: the characters stand at the starboard rail facing inboard, the camera a little
                // low on the deck looking up at them with the sea and the sky behind
                var rot = Quaternion.Euler(0, LoginStage.Instance.DeckYaw, 0);
                transform.rotation = rot;
                cam.transform.position = Origin + rot * new Vector3(_cameraShift, 0.75f, -distance);
                cam.transform.LookAt(Origin + rot * new Vector3(_cameraShift, 1.2f, 0));
                return;
            }
            transform.rotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.11f, 0.17f);
            cam.transform.position = Origin + new Vector3(_cameraShift, 1.05f, -distance);
            cam.transform.LookAt(Origin + new Vector3(_cameraShift, 0.72f, 0));
        }
    }
}

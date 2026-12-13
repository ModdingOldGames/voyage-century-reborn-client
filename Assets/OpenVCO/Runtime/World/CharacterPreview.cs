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
            p.Build(0, slot, pack);
            for (int i = 1; i < Stands; i++) p.Build(i, null);
        }

        /// <summary>0.70 creation step 1: the archetypes standing on the main deck at their Login.ini places (rolepos1
        /// pos00..03), seen from the creation overview; the player clicks one (<see cref="CandidateAt"/>).</summary>
        public static void ShowCandidates(IReadOnlyList<CharacterSlotInfo> roles)
        {
            var p = Ensure();
            p._pair = false;
            p._single = false;
            p._candidates = true;
            p._cameraShift = 0f;
            p._slot0 = null;
            for (int i = 0; i < Stands; i++)
            {
                if (roles != null && i < roles.Count && p._models[i] == null) p._yaw[i] = 180f;
                p.Build(i, roles != null && i < roles.Count ? roles[i] : null);
            }
        }

        /// <summary>The creation archetype under a screen ray (index into ShowCandidates), or -1.</summary>
        public static int CandidateAt(Ray ray)
        {
            if (_current == null || !_current._candidates) return -1;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Stands; i++)
            {
                var m = _current._models[i];
                if (m == null) continue;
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
                    // creation step 1: the overview (end of camera path 3) of the four archetypes
                    stage.SetView(LoginStage.DeckView.Create, -1, 0f);
                    for (int i = 0; i < Stands; i++)
                    {
                        stage.RolePlace(false, i, out var cp, out var cr);
                        _stands[i].SetPositionAndRotation(cp, cr * Quaternion.Euler(0, _yaw[i] - 180f, 0));
                    }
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

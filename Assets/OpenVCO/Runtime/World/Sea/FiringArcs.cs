using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// OpenVCO addition (not in 0.70): faint broadside sectors on the water around the own ship, Control Panel GAME
    /// FUNCTIONS "Show firing arcs (OpenVCO)" (openvco.json ShowFiringArcs, default No). The 0.70 client draws its arcs
    /// only on the minimap (UILogic_Main dlgMap "broadside arcs", server docs/ui-formats.md "0.70 minimap"; HudScreen
    /// TickMinimap): dlgSystem.cpp reads no such [game] key from system_set.ini, so the 3D sectors are ours.
    ///
    /// One sector per armed side (S/NumCannonL port, S/NumCannonR starboard; a side with 0 guns is skipped), centred on
    /// the beam, as wide as the guns' FireAngle and as long as their range - the server rule (CombatRules.InFiringArc: a
    /// target bears within FireAngle / 2 of the beam; ClientSession.CannonRange / CannonFireAngle). Range and arc come
    /// from the server's SeaEvent Arc (the fitted cannon with Trajectory Research / Cannon Frame Improvement) when it sent
    /// one in this scene, else from the gun in ship equipment slot 4 / 5 like the 0.70 minimap (Flight + AddCannonFlight,
    /// FireAngle + AddFireAngle), else WorldController.FireRange / FireArc. A sector turns orange-red while the fire target
    /// (WorldController.FireTarget, else the last selected ship) lies inside it. Hidden ashore, on the world map
    /// (EntityView.OceanModel != 0), while a scene loads and while the HUD is hidden for screenshots (VcoUi.HudHidden).
    /// The fill is drawn in the scene's light (SceneEnvironment _VcoUnbakedTint, as SceneUnlit's unbaked models): a constant
    /// white / orange overlay on a 200 m+ sector turned the dusk sea into pale and red slabs, the uncovered water round the
    /// hull and between the sides reading as dark patches. Self-installing: no other file creates it.
    /// </summary>
    public sealed class FiringArcs : MonoBehaviour
    {
        public static FiringArcs Instance { get; private set; }

        /// <summary>Height over OceanWaves.SeaLevel. The ocean draws in Transparent-10 without depth writes, so the sectors
        /// (queue 3010) lie on top of the waves and only the hulls (opaque) hide them.</summary>
        const float Lift = 0.2f;
        const float InnerRadius = 0.06f, RimStart = 0.955f;
        static readonly Color Idle = new Color(1f, 1f, 1f, 0.16f);
        static readonly Color OnTarget = new Color(1f, 0.42f, 0.12f, 0.36f);

        Sector _port, _starboard;
        GameClient _hooked;
        Action<ScriptMessage> _onScript;
        Action<int> _onLeft;
        float _serverArc, _serverRange; // SeaEvent Arc of the current scene, 0 = none yet

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO FiringArcs]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<FiringArcs>();
        }

        void Awake()
        {
            var shader = Shader.Find("OpenVCO/Particle");
            if (shader == null) { Debug.LogWarning("[OpenVCO] firing arcs: shader OpenVCO/Particle missing"); enabled = false; return; }
            _port = new Sector(transform, "port arc", shader);
            _starboard = new Sector(transform, "starboard arc", shader);
        }

        void OnDestroy()
        {
            Unhook();
            if (Instance == this) Instance = null;
        }

        // ---- server arc (server docs/protocol.md "Sea events": SeaEvent Arc <fireAngle> <range> <slack>) -----------------

        void Hook(GameClient c)
        {
            if (c == _hooked) return;
            Unhook();
            _hooked = c;
            _serverArc = _serverRange = 0f;
            if (c == null) return;
            _onScript = m => { try { OnScript(m); } catch (Exception e) { Debug.LogWarning("[OpenVCO] firing arcs: " + e.Message); } };
            _onLeft = _ => { _serverArc = _serverRange = 0f; };
            c.ScriptReceived += _onScript;
            c.SceneLeft += _onLeft;
        }

        void Unhook()
        {
            if (_hooked == null) return;
            if (_onScript != null) _hooked.ScriptReceived -= _onScript;
            if (_onLeft != null) _hooked.SceneLeft -= _onLeft;
            _hooked = null;
            _onScript = null;
            _onLeft = null;
        }

        void OnScript(ScriptMessage m)
        {
            if (m == null || m.Command != "SeaEvent") return;
            var words = (m.Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 4 || ScriptText.Untoken(words[1]) != "Arc") return;
            float arc = Parse(words[2]), range = Parse(words[3]);
            if (arc > 0f) _serverArc = arc;
            if (range > 0f) _serverRange = range;
        }

        static float Parse(string s) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        static float Num(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return 0f;
            try { return Convert.ToSingle(v, CultureInfo.InvariantCulture); } catch (Exception) { return 0f; }
        }

        static int Guns(Entity self, string key)
        {
            try { return self.Int(key, -1); } catch (Exception) { return -1; }
        }

        // ---- per frame ------------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            Hook(c);
            var wc = OpenVCO.Game.WorldController.Instance;
            EntityView me = null;
            bool show = ClientConfig.Current.ShowFiringArcs && c != null && wc != null && !wc.Loading && !OpenVCO.UI.VcoUi.HudHidden;
            if (show)
            {
                me = wc.ViewOf(c.World.Self.Id);
                show = me != null && me.Entity != null && me.IsShip && EntityView.OceanModel(me.Entity) == 0;
            }
            if (!show) { _port.Hide(); _starboard.Hide(); return; }

            var self = c.World.Self;
            float yaw = me.transform.eulerAngles.y;
            var at = me.transform.position;
            at.y = OceanWaves.SeaLevel + Lift;
            var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var target = TargetView(wc, me);
            float light = SceneLight();
            _port.Light = _starboard.Light = light;
            Side(_port, self, me, 4, "S/NumCannonL", false, at, yaw, fwd, target, wc);
            Side(_starboard, self, me, 5, "S/NumCannonR", true, at, yaw, fwd, target, wc);
        }

        /// <summary>The scene's brightness for unlit overlays: the strongest channel of _VcoUnbakedTint (SceneEnvironment's
        /// sun / moon tint for models without baked light, about 1 at noon, low at dusk and night), 1 before it is set.</summary>
        static float SceneLight()
        {
            if (Shader.GetGlobalFloat("_VcoTintSet") < 0.5f) return 1f;
            var t = Shader.GetGlobalColor("_VcoUnbakedTint");
            return Mathf.Clamp(Mathf.Max(t.r, Mathf.Max(t.g, t.b)), 0.2f, 1f);
        }

        /// <summary>The fire target (auto fire / Force Attack), else the last selected ship; never the own ship.</summary>
        static EntityView TargetView(OpenVCO.Game.WorldController wc, EntityView me)
        {
            int id = OpenVCO.Game.WorldController.FireTarget;
            if (id == 0) id = OpenVCO.Game.WorldController.LastSelected;
            if (id == 0) return null;
            var v = wc.ViewOf(id);
            return v != null && v != me && v.Entity != null && v.IsShip ? v : null;
        }

        void Side(Sector s, Entity self, EntityView me, int slot, string gunsKey, bool starboard, Vector3 at, float yaw,
            Vector3 fwd, EntityView target, OpenVCO.Game.WorldController wc)
        {
            // guns on this side: S/NumCannonL / R (server ClientSession.SeaCombat); unknown = a fitted gun in the slot
            var gun = OpenVCO.UI.UiData.Item(10, slot);
            int guns = Guns(self, gunsKey);
            if (guns == 0 || (guns < 0 && gun == null && _serverRange <= 0f)) { s.Hide(); return; }

            float range = _serverRange, arc = _serverArc;
            if (range <= 0f && gun != null && Num(gun, "Flight") > 0f) range = Num(gun, "Flight") + Num(self.Properties, "AddCannonFlight");
            if (range <= 0f) range = wc.FireRange;
            if (arc <= 0f && gun != null && Num(gun, "FireAngle") > 0f) arc = Num(gun, "FireAngle") + Num(self.Properties, "AddFireAngle");
            if (arc <= 0f) arc = OpenVCO.Game.WorldController.FireArc;
            arc = Mathf.Clamp(arc, 1f, 180f);
            if (range <= 0f) { s.Hide(); return; }

            // the same bearing test as WorldController.SeaFire / CombatRules.InFiringArc (without the server's slack)
            bool hot = false;
            if (target != null)
            {
                var to = target.transform.position - me.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-4f && to.magnitude <= range)
                {
                    bool right = Vector3.Cross(fwd, to).y > 0f;
                    hot = right == starboard && Mathf.Abs(Vector3.Angle(fwd, to) - 90f) <= arc * 0.5f;
                }
            }
            // the mesh is centred on +X (starboard); the port sector is the same fan turned half round
            s.Show(at, Quaternion.Euler(0f, starboard ? yaw : yaw + 180f, 0f), range, arc, hot);
        }

        // ---- one flat fan ---------------------------------------------------------------------------------------------

        sealed class Sector
        {
            readonly GameObject _go;
            readonly MeshFilter _filter;
            readonly Material _mat;
            readonly Mesh _mesh;
            float _arc = -1f;
            Color _tint = Idle;
            /// <summary>Scene brightness (0.2..1) the colour is scaled by.</summary>
            public float Light = 1f;

            public Sector(Transform parent, string name, Shader shader)
            {
                _go = new GameObject(name);
                _go.transform.SetParent(parent, false);
                _filter = _go.AddComponent<MeshFilter>();
                _mesh = new Mesh { name = name };
                _mesh.MarkDynamic();
                _filter.sharedMesh = _mesh;
                var r = _go.AddComponent<MeshRenderer>();
                _mat = new Material(shader) { name = name, renderQueue = 3010 };
                _mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _mat.SetColor("_BaseColor", Idle);
                r.sharedMaterial = _mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _go.SetActive(false);
            }

            public void Hide()
            {
                if (_go.activeSelf) _go.SetActive(false);
            }

            public void Show(Vector3 at, Quaternion rotation, float range, float arc, bool hot)
            {
                if (!Mathf.Approximately(arc, _arc)) { Build(arc); _arc = arc; }
                var t = _go.transform;
                t.SetPositionAndRotation(at, rotation);
                t.localScale = new Vector3(range, 1f, range);
                // eased tint change (about a quarter second)
                _tint = Color.Lerp(_tint, hot ? OnTarget : Idle, 1f - Mathf.Exp(-Time.deltaTime * 10f));
                _mat.SetColor("_BaseColor", new Color(_tint.r * Light, _tint.g * Light, _tint.b * Light, _tint.a));
                if (!_go.activeSelf) _go.SetActive(true);
            }

            /// <summary>Unit-radius fan in the XZ plane, centred on +X, arc degrees wide: a soft fill (fading in from nothing
            /// at the hull, so there is no hard-edged hole round the ship) and a brighter rim at the end of the range.</summary>
            void Build(float arc)
            {
                int n = Mathf.Clamp(Mathf.CeilToInt(arc / 3f), 4, 64);
                var v = new Vector3[(n + 1) * 3];
                var c = new Color[v.Length];
                var uv = new Vector2[v.Length];
                var tris = new int[n * 12];
                float half = arc * 0.5f * Mathf.Deg2Rad;
                for (int i = 0; i <= n; i++)
                {
                    float a = -half + 2f * half * i / n;
                    // +X is the beam; positive a turns towards +Z (the bow) for the starboard fan
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v[i * 3] = d * InnerRadius;
                    v[i * 3 + 1] = d * RimStart;
                    v[i * 3 + 2] = d;
                    c[i * 3] = new Color(1f, 1f, 1f, 0f);
                    c[i * 3 + 1] = new Color(1f, 1f, 1f, 0.4f);
                    c[i * 3 + 2] = new Color(1f, 1f, 1f, 1f);
                    uv[i * 3] = uv[i * 3 + 1] = uv[i * 3 + 2] = new Vector2(0.5f, 0.5f);
                }
                for (int i = 0; i < n; i++)
                {
                    int a0 = i * 3, b0 = (i + 1) * 3, k = i * 12;
                    // fill: inner -> rim start
                    tris[k] = a0; tris[k + 1] = b0; tris[k + 2] = a0 + 1;
                    tris[k + 3] = b0; tris[k + 4] = b0 + 1; tris[k + 5] = a0 + 1;
                    // rim band
                    tris[k + 6] = a0 + 1; tris[k + 7] = b0 + 1; tris[k + 8] = a0 + 2;
                    tris[k + 9] = b0 + 1; tris[k + 10] = b0 + 2; tris[k + 11] = a0 + 2;
                }
                _mesh.Clear();
                _mesh.vertices = v;
                _mesh.colors = c;
                _mesh.uv = uv;
                _mesh.triangles = tris;
                _mesh.RecalculateBounds();
            }
        }
    }
}

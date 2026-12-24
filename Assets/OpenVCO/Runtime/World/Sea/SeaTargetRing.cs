using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The pale double ring the 0.70 client draws on the water round the selected ship (reference video 2008-03-19,
    /// youtube onNmdhKudlI, the 0.70-era English client; server docs/research/bbo-wiki-crossref-sea.md "Selection ring on
    /// water"). No 0.70 file names it: the TEXTURES / MODELS / effect folders, the .gm / .drm / .sha / ini files and the DLL
    /// strings were searched (quan1.tga is an orange gauge ring of DefenceCondition.gm, GreenCircle.tga and effect/Bo.tga
    /// belong to the BaoZha / heal100 effects, tagbig.gm = goto.GM is the move anchor); GameProj.dll DSeaRole::SelectObj
    /// draws it in code, and the AI technique ship_baba (DLL/Techniques/AI/baba.sha: untextured, vertex colour and alpha,
    /// alpha blended) is the likely pen. So it is drawn here procedurally (no asset), sized and timed from the video:
    ///
    /// - inner ring: two thin pale lines close together, steady, diameter about 1.5 x the ship's length (104 px round a
    ///   64 px hull at 960x720; the hull is seen a little end-on, so 1.5 rather than 1.6) [video fit];
    /// - outer ring: a softer double line that leaves the inner ring and widens to about 1.38 x its diameter, fading and
    ///   turning faintly pink at the ends, then starts again: about 0.75 s still, 0.6 s widening, period 1.35 s [video fit,
    ///   30 fps frame count];
    /// - colour: pale blue-white, added to the water (peak about +95/+90/+80 RGB over the night sea in the video) [video fit];
    /// - flat on the water (a circle: its aspect follows the camera; hull and sails hide the far side), centred on the ship
    ///   and following it, not turning;
    /// - shown while the ship is the selection (the target frame) and while it is the auto-fire target (the client's auto
    ///   fire, or the server's Auto fire toggle firing at it: the own 3Dfd broadsides name it); gone on deselection, when
    ///   the ship sinks (the video's sunk target keeps the name frame but loses the ring), on the world map, while the HUD is hidden
    ///   for screenshots (VcoUi.HudHidden) and while a scene
    ///   loads. The video shows hostile ships only: friendly ships get the same ring [estimate].
    /// Self-installing like FiringArcs: no other file creates it.
    /// </summary>
    public sealed class SeaTargetRing : MonoBehaviour
    {
        public static SeaTargetRing Instance { get; private set; }

        /// <summary>Inner ring diameter over the ship's length [video fit].</summary>
        public const float DiameterPerLength = 1.5f;
        /// <summary>Smallest inner radius (m), for boats and models without a length.</summary>
        public const float MinRadius = 4f;
        /// <summary>Second line of each double ring, as a fraction of its radius [video fit].</summary>
        public const float SecondLine = 0.955f;
        /// <summary>Pulse: period, the still part of it, and how far the outer ring widens [video fit].</summary>
        public const float Period = 1.35f, Still = 0.75f, OuterMax = 1.38f;
        /// <summary>Seconds an auto-fire target keeps its ring after the own ship's last broadside at it (one reload plus
        /// slack; the starter gun reloads in 5 s).</summary>
        public const float AutoFireHold = 8f;
        const float Lift = 0.22f;
        const int Segments = 96;

        static readonly Color InnerColor = new Color(0.82f, 0.9f, 1f, 0.62f);
        static readonly Color OuterColor = new Color(0.86f, 0.93f, 1f, 0.5f);
        static readonly Color OuterEndColor = new Color(1f, 0.78f, 0.86f, 0.5f);

        /// <summary>Outer ring at time t: its radius as a fraction of the inner ring (1 while still) and its alpha (0..1).</summary>
        public static (float scale, float alpha) Pulse(float t)
        {
            float p = Mathf.Repeat(t, Period);
            if (p < Still) return (1f, 0f);
            float k = (p - Still) / (Period - Still);
            float eased = 1f - (1f - k) * (1f - k);
            return (Mathf.Lerp(1.04f, OuterMax, eased), Mathf.Clamp01(1f - k * k) * Mathf.Clamp01(k * 6f));
        }

        /// <summary>Inner ring radius (m) for a ship of this length.</summary>
        public static float RadiusFor(float shipLength) => Mathf.Max(MinRadius, shipLength * DiameterPerLength * 0.5f);

        sealed class Ring
        {
            public GameObject Go;
            public Material Inner, Outer;
            public Transform OuterT;
            public int Id;
        }

        readonly List<Ring> _rings = new List<Ring>();
        static Mesh _mesh;
        Shader _shader;
        GameClient _hooked;
        Action<ScriptMessage> _onScript;
        readonly Dictionary<int, float> _fired = new Dictionary<int, float>();
        readonly List<int> _want = new List<int>();

        /// <summary>QA (AgentBridge): ids that have a ring now.</summary>
        public IEnumerable<int> Shown { get { foreach (var r in _rings) if (r.Go.activeSelf) yield return r.Id; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO SeaTargetRing]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SeaTargetRing>();
        }

        void Awake()
        {
            _shader = Shader.Find("OpenVCO/Particle");
            if (_shader == null) { Debug.LogWarning("[OpenVCO] sea target ring: shader OpenVCO/Particle missing"); enabled = false; }
        }

        void OnDestroy()
        {
            Unhook();
            if (Instance == this) Instance = null;
        }

        // ---- auto-fire targets: the own ship's broadsides (3Dfd: object = shooter, second object = target) -----------

        void Hook(GameClient c)
        {
            if (c == _hooked) return;
            Unhook();
            _hooked = c;
            _fired.Clear();
            if (c == null) return;
            _onScript = m =>
            {
                try
                {
                    if (m != null && m.Command == "3Dfd" && m.SecondObjectId != 0 && _hooked != null && m.ObjectId == _hooked.World.Self.Id)
                        _fired[m.SecondObjectId] = Time.time;
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] sea target ring: " + e.Message); }
            };
            c.ScriptReceived += _onScript;
        }

        void Unhook()
        {
            if (_hooked != null && _onScript != null) _hooked.ScriptReceived -= _onScript;
            _hooked = null;
            _onScript = null;
        }

        // ---- per frame ------------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            Hook(c);
            var wc = OpenVCO.Game.WorldController.Instance;
            _want.Clear();
            if (c != null && wc != null && !wc.Loading && !OpenVCO.UI.VcoUi.HudHidden)
            {
                var me = wc.ViewOf(c.World.Self.Id);
                if (me != null && me.IsShip && EntityView.OceanModel(me.Entity) == 0)
                {
                    var ui = OpenVCO.UI.GameUi.Instance;
                    Want(wc, me, ui != null ? ui.TargetId : 0);
                    bool autoFire = OpenVCO.Game.WorldController.AutoFire || OpenVCO.UI.CommandPanel.FunctionToggled("AutoCannon");
                    if (OpenVCO.Game.WorldController.AutoFire) Want(wc, me, OpenVCO.Game.WorldController.FireTarget);
                    if (autoFire)
                        foreach (var kv in _fired)
                            if (Time.time - kv.Value <= AutoFireHold) Want(wc, me, kv.Key);
                }
            }
            if (_fired.Count > 16) PruneFired();

            int used = 0;
            float now = Time.time;
            var (scale, alpha) = Pulse(now);
            foreach (int id in _want)
            {
                var v = wc.ViewOf(id);
                var ring = RingAt(used++);
                ring.Id = id;
                var sv = v.GetComponent<ShipView>();
                float length = sv != null && sv.Model != null ? sv.Model.Length : 10f;
                float r = RadiusFor(length);
                var p = v.transform.position;
                p.y = OceanWaves.SeaLevel + Lift;
                ring.Go.transform.SetPositionAndRotation(p, Quaternion.identity);
                ring.Go.transform.localScale = new Vector3(r, 1f, r);
                ring.OuterT.localScale = new Vector3(scale, 1f, scale);
                ring.Outer.SetColor("_BaseColor", Color.Lerp(OuterColor, OuterEndColor, Mathf.InverseLerp(1.04f, OuterMax, scale)) * new Color(1f, 1f, 1f, alpha));
                ring.OuterT.gameObject.SetActive(alpha > 0.01f);
                if (!ring.Go.activeSelf) ring.Go.SetActive(true);
            }
            for (int i = used; i < _rings.Count; i++)
                if (_rings[i].Go.activeSelf) _rings[i].Go.SetActive(false);
        }

        void Want(OpenVCO.Game.WorldController wc, EntityView me, int id)
        {
            if (id == 0 || id == me.Entity.Id || _want.Contains(id)) return;
            var v = wc.ViewOf(id);
            if (!Ringed(v)) return;
            _want.Add(id);
        }

        /// <summary>A live ship (not sunk or sinking, not a corpse).</summary>
        static bool Ringed(EntityView v)
        {
            if (v == null || v.Entity == null || !v.IsShip || v.IsCorpse) return false;
            if (v.Entity.Int("Dead") != 0) return false;
            var sv = v.GetComponent<ShipView>();
            return sv == null || !sv.Sinking;
        }

        void PruneFired()
        {
            var old = new List<int>();
            foreach (var kv in _fired) if (Time.time - kv.Value > AutoFireHold) old.Add(kv.Key);
            foreach (int id in old) _fired.Remove(id);
        }

        Ring RingAt(int i)
        {
            while (_rings.Count <= i) _rings.Add(MakeRing());
            return _rings[i];
        }

        Ring MakeRing()
        {
            var ring = new Ring { Go = new GameObject("sea target ring") };
            ring.Go.transform.SetParent(transform, false);
            ring.Inner = Material(InnerColor);
            Part(ring.Go.transform, "inner", ring.Inner);
            ring.Outer = Material(OuterColor);
            ring.OuterT = Part(ring.Go.transform, "outer", ring.Outer, 1.6f);
            ring.Go.SetActive(false);
            return ring;
        }

        Material Material(Color c)
        {
            var m = new Material(_shader) { name = "sea target ring", renderQueue = 3011 };
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetColor("_BaseColor", c);
            return m;
        }

        static Transform Part(Transform parent, string name, Material m, float width = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = width == 1f ? (_mesh ??= DoubleRing(1f)) : DoubleRing(width);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Unit-radius double ring in the XZ plane: two thin lines (radius 1 and SecondLine), each a band whose
        /// colour alpha peaks on the line and falls to 0 at its edges. width scales the lines (the outer ring is softer).</summary>
        public static Mesh DoubleRing(float width)
        {
            float half = 0.011f * width;
            float[] centres = { 1f, SecondLine };
            var v = new List<Vector3>();
            var col = new List<Color>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            foreach (float rc in centres)
            {
                int start = v.Count;
                float[] radii = { rc - half, rc, rc + half };
                float[] alphas = { 0f, 1f, 0f };
                for (int i = 0; i <= Segments; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    for (int k = 0; k < 3; k++)
                    {
                        v.Add(d * radii[k]);
                        col.Add(new Color(1f, 1f, 1f, alphas[k]));
                        uv.Add(new Vector2(0.5f, 0.5f));
                    }
                }
                for (int i = 0; i < Segments; i++)
                    for (int k = 0; k < 2; k++)
                    {
                        int a0 = start + i * 3 + k, b0 = start + (i + 1) * 3 + k;
                        tris.Add(a0); tris.Add(a0 + 1); tris.Add(b0);
                        tris.Add(b0); tris.Add(a0 + 1); tris.Add(b0 + 1);
                    }
            }
            var mesh = new Mesh { name = "sea target ring" };
            mesh.SetVertices(v);
            mesh.SetColors(col);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

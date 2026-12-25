// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/location/src/lights.cpp
// (Lights::Execute flicker, coronas), GPL-3.0
using System.Collections.Generic;
using OpenVCO.Formats.Effects;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Storm's location lights (lights.cpp) for VCO scenes: every label of a scene model in a group named after a
    /// resource/ini/lights.ini type ("group_lamp" -> [lamp]; 0.70 ships only [lamp], so chandelier / candle / heater
    /// groups stay dark as in the original) is a lamp. Each lamp flickers (OpenVCO.Formats LampFlicker: a fast offset
    /// re-drawn every 1/freq s plus a slow drift, brightness 1 + offset) and draws a corona (jmcorona.tga): alpha ramps
    /// in / out at the lamp's CoronaFadePerMillisecond while the camera sees it (ray against the camera solids), scales with
    /// the distance share of coronaRange (LampType.CoronaAlpha) and its size jitters with the flicker
    /// (LampType.CoronaHalfSize). Additive camera-facing quads, all lamps of one model in one mesh; they show as the
    /// scene darkens (the lamp models are mostly the night sets).
    /// </summary>
    public sealed class SceneLights : MonoBehaviour
    {
        sealed class Lamp { public Vector3 Local; public LampType Type; public LampFlicker Flicker; public float Fade; public System.Func<bool> On; }

        static LightsIni _ini;
        static bool _loaded;
        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        readonly List<Lamp> _lamps = new List<Lamp>();
        Mesh _mesh;
        Material _mat;
        // dynamic lighting (DisplayOptions.Lighting): one URP point light per lamp, flickering with it
        Light[] _lights;
        Vector3[] _v; Color[] _c;

        public int Count => _lamps.Count;

        static LightsIni Ini()
        {
            if (_loaded) return _ini;
            _loaded = true;
            string path = VcoAssets.Instance.Locator.Find("ini/lights.ini");
            try { _ini = path != null ? LightsIni.Load(path) : null; } catch (System.Exception e) { Debug.LogWarning("[OpenVCO] lights.ini: " + e.Message); }
            return _ini;
        }

        /// <summary>Adds the lamps of a scene model to its GameObject; false when it has none.</summary>
        public static bool Attach(GameObject go, GmModel model)
        {
            var ini = Ini();
            if (ini == null || model?.Labels == null) return false;
            SceneLights sl = null;
            int seed = 1;
            foreach (var l in model.Labels)
            {
                string g = l.NodeName ?? "";
                if (!g.StartsWith("group_", System.StringComparison.OrdinalIgnoreCase)) continue;
                var type = ini.Find(g.Substring(6));
                if (type == null) continue;
                if (sl == null) sl = go.AddComponent<SceneLights>();
                sl._lamps.Add(new Lamp { Local = new Vector3(l.Position.X, l.Position.Y, l.Position.Z), Type = type, Flicker = new LampFlicker(type, seed++ * 7919 + model.Labels.Length) });
            }
            return sl != null;
        }

        /// <summary>The flames of a room of our own: they burn by day too, and each only while its state says so. The light they
        /// give is in the room's colours, so the graphics card adds little.</summary>
        internal static void Attach(GameObject go, IEnumerable<(Vector3 At, LampType Type, System.Func<bool> On)> flames, bool room = true)
        {
            string corona = Ini()?.Find("lamp")?.Corona;
            SceneLights sl = null;
            foreach (var (at, type, on) in flames)
            {
                if (sl == null) { sl = go.AddComponent<SceneLights>(); sl._room = room; sl._own = true; }
                type.Corona = corona;
                sl._lamps.Add(new Lamp { Local = at, Type = type, On = on, Flicker = new LampFlicker(type, sl._lamps.Count * 7919 + 1) });
            }
        }

        bool _room;
        /// <summary>A flame of our own rooms and camps: walls, gates and tents of ours hide its glow (the scene's ray test does not know them).</summary>
        bool _own;

        void Start()
        {
            if (_lamps.Count == 0) { enabled = false; return; }
            var t = _lamps[0].Type;
            if (!t.HasCorona) return;
            string key = _own ? t.Corona + " own" : t.Corona;
            if (!Materials.TryGetValue(key, out _mat))
            {
                string tex = VcoAssets.Instance.Locator.FindTexture(t.Corona, new[] { "particles", "effect", "weather" });
                if (tex != null)
                {
                    // additive, colour = texture x lamp colour x alpha (the lamp's 3 / 1.5 / 1 brightens the dim corona
                    // texture); depth is handled by the camera-ray fade, as Storm's coronas
                    _mat = new Material(Shader.Find(_own ? "OpenVCO/Particle" : "OpenVCO/SunGlow")) { name = "corona " + key };
                    if (_own) { _mat.SetFloat("_SrcBlend", 1f); _mat.SetFloat("_DstBlend", 1f); }
                    _mat.SetTexture("_BaseMap", VcoAssets.Instance.Texture(tex));
                }
                Materials[key] = _mat;
            }
            int n = _lamps.Count;
            _mesh = new Mesh { name = "coronas" };
            _mesh.MarkDynamic();
            _v = new Vector3[n * 4]; _c = new Color[n * 4];
            var uv = new Vector2[n * 4]; var tri = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int b = i * 4;
                uv[b] = new Vector2(0, 1); uv[b + 1] = new Vector2(0, 0); uv[b + 2] = new Vector2(1, 0); uv[b + 3] = new Vector2(1, 1);
                int k = i * 6; tri[k] = b; tri[k + 1] = b + 1; tri[k + 2] = b + 2; tri[k + 3] = b; tri[k + 4] = b + 2; tri[k + 5] = b + 3;
            }
            _mesh.vertices = _v; _mesh.uv = uv; _mesh.triangles = tri;
        }

        /// <summary>QA: lamps and the first lamp's brightness.</summary>
        Vector3 _dbgPos; float _dbgAlpha;
        public string Describe() => "dbg " + _dbgPos + " a " + _dbgAlpha.ToString("0.00") + " | " + _lamps.Count + " lamps, seen " + _lamps.FindAll(x => x.Fade > 0f).Count + " night " + (SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : -1f).ToString("0.00") + " mat " + (_mat != null) + ", first brightness " + (_lamps.Count > 0 ? _lamps[0].Flicker.Brightness.ToString("0.00") : "-") + " fade " + (_lamps.Count > 0 ? _lamps[0].Fade.ToString("0.00") : "-");

        void UpdateLights(float night)
        {
            bool on = DisplayOptions.Lighting;
            if (!on && _lights == null) return;
            if (_lights == null)
            {
                _lights = new Light[_lamps.Count];
                for (int i = 0; i < _lamps.Count; i++)
                {
                    var go = new GameObject("lamp light");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = _lamps[i].Local;
                    var lt = go.AddComponent<Light>();
                    lt.type = LightType.Point;
                    lt.shadows = LightShadows.None;
                    // lights.ini range is the D3D light's reach; URP's smooth falloff needs a little more to look the same
                    lt.range = Mathf.Max(4f, _lamps[i].Type.Range * 1.3f);
                    _lights[i] = lt;
                }
            }
            // lamps burn day and night; by day the sun drowns them, so they count for less
            float gain = _room ? 0.45f : Mathf.Lerp(0.35f, 1f, night) * 1.6f;
            for (int i = 0; i < _lights.Length; i++)
            {
                var lt = _lights[i];
                if (lt == null) continue;
                bool burns = on && (_lamps[i].On == null || _lamps[i].On());
                lt.enabled = burns;
                if (!burns) continue;
                var c = _lamps[i].Flicker.Color;
                float m = Mathf.Max(c.X, Mathf.Max(c.Y, c.Z));
                lt.color = m > 0.001f ? new Color(c.X / m, c.Y / m, c.Z / m, 1f) : Color.black;
                lt.intensity = m * gain;
            }
        }

        void LateUpdate()
        {
            float dtMs = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            foreach (var l in _lamps) l.Flicker.Step(dtMs);
            UpdateLights(SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 1f);
            var cam = Camera.main;
            if (cam == null || _mesh == null || _mat == null || !DisplayOptions.Glows) return;
            float night = SceneEnvironment.Instance != null && !_room ? SceneEnvironment.Instance.Darkness : 1f;
            Vector3 cp = cam.transform.position, right = cam.transform.right, up = cam.transform.up;
            var m = transform.localToWorldMatrix;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < _lamps.Count; i++)
            {
                var l = _lamps[i];
                Vector3 p = m.MultiplyPoint3x4(l.Local);
                Vector3 to = p - cp;
                float d = to.magnitude;
                bool seen = (l.On == null || l.On()) && d < l.Type.CoronaRange && Vector3.Dot(to, cam.transform.forward) > 0f
                            && !CameraRig.CameraPatches.Blocks(cp, to / Mathf.Max(d, 1e-3f), Mathf.Max(0f, d - 1.0f)); // lamps sit in their fittings
                l.Fade = Mathf.Clamp01(l.Fade + (seen ? 1f : -1f) * dtMs * LampType.CoronaFadePerMillisecond);
                float a = l.Type.CoronaAlpha(d, l.Fade, l.Flicker.Offset) / 255f * night;
                float h = l.Type.CoronaHalfSize(l.Flicker.Offset);
                if (a > _dbgAlpha || i == 0) { _dbgAlpha = a; _dbgPos = p; }
                if (_own) p -= to * Mathf.Min(.5f, .25f / Mathf.Max(d, .01f)); // in front of its own wick and logs
                int b = i * 4;
                _v[b] = p - right * h + up * h; _v[b + 1] = p - right * h - up * h; _v[b + 2] = p + right * h - up * h; _v[b + 3] = p + right * h + up * h;
                var lc = l.Flicker.Color; // lamp colour x flicker brightness
                var col = new Color(lc.X * a, lc.Y * a, lc.Z * a, 1f);
                _c[b] = _c[b + 1] = _c[b + 2] = _c[b + 3] = col;
                min = Vector3.Min(min, p - Vector3.one * h); max = Vector3.Max(max, p + Vector3.one * h);
            }
            if (night <= 0.01f) return;
            _mesh.vertices = _v; _mesh.colors = _c;
            _mesh.bounds = new Bounds((min + max) * 0.5f, max - min);
            Graphics.DrawMesh(_mesh, Matrix4x4.identity, _mat, gameObject.layer, null, 0, null, false, false, false);
        }

        void OnDestroy() { if (_mesh != null) Destroy(_mesh); }
    }
}

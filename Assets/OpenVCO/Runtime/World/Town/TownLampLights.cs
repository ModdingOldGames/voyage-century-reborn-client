using System.Collections.Generic;
using OpenVCO.Formats.Scenes;
using UnityEngine;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Lights the lamps of a town at night (OpenVCO addition; which lamps: OpenVCO.Formats TownLamps, when: LampClock). Every lit lamp
    /// has a glowing glass and a soft halo, all in one mesh whose shader (OpenVCO/LampGlow) asks the depth buffer whether the lamp is
    /// hidden. Only the nearest ones also cast real light on ground, walls and people: a fixed handful of point lights that fade
    /// out before they are given to another lamp. "Dynamic light effects" in the options switches both off.
    /// </summary>
    public sealed class TownLampLights : MonoBehaviour
    {
        const int Lights = 10;
        const float LightReach = 55f, PairRange = 2.6f;

        struct Look { public Color Color; public float Halo, Core, Light, Range, Flicker; }

        static Look Of(LampKind kind)
        {
            switch (kind)
            {
                case LampKind.RedPaper: return new Look { Color = new Color(1f, .34f, .12f), Halo = 1.5f, Core = .34f, Light = 5.5f, Range = 11f, Flicker = .03f };
                case LampKind.PalePaper: return new Look { Color = new Color(1f, .78f, .48f), Halo = 1.3f, Core = .3f, Light = 5f, Range = 11f, Flicker = .03f };
                case LampKind.Fire: return new Look { Color = new Color(1f, .48f, .16f), Halo = 1.7f, Core = .3f, Light = 6f, Range = 11f, Flicker = .2f };
                case LampKind.Candle: return new Look { Color = new Color(1f, .6f, .26f), Halo = .55f, Core = .09f, Light = .9f, Range = 4.5f, Flicker = .1f };
                default: return new Look { Color = new Color(1f, .64f, .3f), Halo = 1.4f, Core = .24f, Light = 6.5f, Range = 12f, Flicker = .05f };
            }
        }

        sealed class Lamp { public Vector3 At; public Look Look; public Group Group; }

        /// <summary>Lamps on one post or beside one door: they are lit together and share one light.</summary>
        sealed class Group { public Vector3 At; public Look Look; public int Count; public float Place, Lit, Strength, Seed; public bool Placed; public Vector3 LightAt; public Light Light; }

        readonly List<Lamp> _lamps = new List<Lamp>();
        readonly List<Group> _groups = new List<Group>();
        readonly List<Group> _near = new List<Group>();
        readonly Light[] _lights = new Light[Lights];
        Mesh _mesh; MeshRenderer _renderer; Material _material;
        Color[] _colors;
        float _storm, _cut = LightReach, _next;
        bool _fresh = true, _drawn;

        /// <summary>QA: -1 as the clock says, 0 all out, 1 all lit (town.txt "lamps").</summary>
        public static int Force = -1;
        public static TownLampLights Instance { get; private set; }

        public static void Attach(GameObject scene, List<TownLamp> lamps)
        {
            if (lamps.Count == 0) return;
            var go = new GameObject("town lamps");
            go.transform.SetParent(scene.transform, false);
            go.AddComponent<TownLampLights>().Build(lamps);
        }

        void Build(List<TownLamp> lamps)
        {
            Instance = this;
            foreach (var l in lamps)
            {
                var lamp = new Lamp { At = new Vector3(l.Position.X, l.Position.Y, l.Position.Z), Look = Of(l.Kind) };
                foreach (var g in _groups)
                    if ((g.At - lamp.At).sqrMagnitude < PairRange * PairRange) { lamp.Group = g; break; }
                if (lamp.Group == null)
                {
                    lamp.Group = new Group { At = lamp.At, Look = lamp.Look, Place = LampClock.Place(lamp.At.x, lamp.At.z), Seed = Random.Range(0f, 100f) };
                    // 0.70 has baked the light of most labelled lamps on ground and walls already
                    if (l.Labelled) lamp.Group.Look.Light *= .55f;
                    _groups.Add(lamp.Group);
                }
                else lamp.Group.At = (lamp.Group.At * lamp.Group.Count + lamp.At) / (lamp.Group.Count + 1);
                lamp.Group.Count++;
                _lamps.Add(lamp);
            }

            // spread evenly over dusk and dawn: a town of twenty lamps must not light half of them at once by chance
            var row = new List<Group>(_groups);
            row.Sort((a, b) => a.Place.CompareTo(b.Place));
            for (int i = 0; i < row.Count; i++) row[i].Place = (i + .5f) / row.Count;

            int n = _lamps.Count;
            var at = new Vector3[n * 4]; var corner = new Vector2[n * 4]; var size = new Vector4[n * 4]; var tri = new int[n * 6];
            _colors = new Color[n * 4];
            var bounds = new Bounds(_lamps[0].At, Vector3.one);
            for (int i = 0; i < n; i++)
            {
                var l = _lamps[i];
                for (int k = 0; k < 4; k++)
                {
                    at[i * 4 + k] = l.At;
                    corner[i * 4 + k] = new Vector2(k == 0 || k == 3 ? -1f : 1f, k < 2 ? -1f : 1f);
                    size[i * 4 + k] = new Vector4(l.Look.Halo, l.Look.Core, l.Look.Flicker, l.Group.Seed);
                }
                int t = i * 6, b = i * 4;
                tri[t] = b; tri[t + 1] = b + 2; tri[t + 2] = b + 1; tri[t + 3] = b; tri[t + 4] = b + 3; tri[t + 5] = b + 2;
                bounds.Encapsulate(new Bounds(l.At, Vector3.one * l.Look.Halo * 3f));
            }
            _mesh = new Mesh { name = "lamp glows" };
            _mesh.MarkDynamic();
            _mesh.vertices = at; _mesh.uv = corner; _mesh.SetUVs(1, size); _mesh.colors = _colors; _mesh.triangles = tri; _mesh.bounds = bounds;
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            var shader = Shader.Find("OpenVCO/LampGlow");
            if (shader != null) _renderer.sharedMaterial = _material = new Material(shader) { name = "lamp glow" };
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            for (int i = 0; i < Lights; i++)
            {
                var go = new GameObject("lamp light");
                go.transform.SetParent(transform, false);
                var light = _lights[i] = go.AddComponent<Light>();
                light.type = LightType.Point; light.shadows = LightShadows.None; light.enabled = false;
            }
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            _storm = Mathf.MoveTowards(_storm, CityWeather.Thunder ? 1f : 0f, dt / LampClock.StormSeconds);
            var env = SceneEnvironment.Instance;
            float hour = env != null ? env.HourF : 12f;
            bool changed = _fresh, any = false;
            foreach (var g in _groups)
            {
                bool on = Force >= 0 ? Force == 1 : LampClock.Lit(g.Place, hour, _storm);
                // a wick takes a moment to burn up; when the scene opens the lamps burn already
                float lit = _fresh ? on ? 1f : 0f : Mathf.MoveTowards(g.Lit, on ? 1f : 0f, dt / (on ? 1.6f : .7f));
                changed |= lit != g.Lit;
                g.Lit = lit;
                any |= lit > 0f;
            }
            _fresh = false;
            bool glows = DisplayOptions.Glows && _material != null;
            if (_drawn != (any && glows)) _renderer.enabled = _drawn = any && glows;
            if (changed && any)
            {
                for (int i = 0; i < _lamps.Count; i++)
                {
                    var c = _lamps[i].Look.Color; c.a = _lamps[i].Group.Lit;
                    _colors[i * 4] = _colors[i * 4 + 1] = _colors[i * 4 + 2] = _colors[i * 4 + 3] = c;
                }
                _mesh.colors = _colors;
            }
            float dark = env != null ? env.Darkness : 0f;
            // rain and mist scatter the light: a wider, softer halo and a weaker heart. By day (thunderstorm) the glow is weaker
            float haze = Mathf.Clamp01(CityWeather.RainAmount * .6f + CityWeather.Mist);
            if (_drawn) _material.SetVector("_Weather", new Vector4(haze, Mathf.Lerp(.55f, 1f, dark), 0f, 0f));
            Shine(dt, any && DisplayOptions.Lighting, Mathf.Lerp(.5f, 1f, dark));
        }

        void Shine(float dt, bool on, float gain)
        {
            var cam = Camera.main;
            if (cam == null) on = false;
            if (on && Time.time >= _next)
            {
                _next = Time.time + .25f;
                Vector3 eye = cam.transform.position;
                _near.Clear();
                foreach (var g in _groups)
                    if (g.Lit > 0f && (g.At - eye).sqrMagnitude < LightReach * LightReach) _near.Add(g);
                _near.Sort((a, b) => (a.At - eye).sqrMagnitude.CompareTo((b.At - eye).sqrMagnitude));
                // the light of the first lamp that gets none has faded to nothing where it would begin
                _cut = _near.Count > Lights ? (_near[Lights].At - eye).magnitude : LightReach;
                if (_near.Count > Lights) _near.RemoveRange(Lights, _near.Count - Lights);
                foreach (var g in _near)
                {
                    if (g.Light != null) continue;
                    foreach (var l in _lights)
                    {
                        if (l.enabled) continue;
                        g.Light = l; g.Strength = 0f;
                        l.transform.position = LightPoint(g); l.color = g.Look.Color; l.range = g.Look.Range; l.enabled = true;
                        break;
                    }
                }
            }
            foreach (var g in _groups)
            {
                if (g.Light == null) continue;
                float want = on && _near.Contains(g) ? g.Lit * Mathf.Clamp01((_cut - (g.At - cam.transform.position).magnitude) / 8f) : 0f;
                g.Strength = Mathf.MoveTowards(g.Strength, want, dt * 2f);
                if (g.Strength <= 0f && want <= 0f) { g.Light.enabled = false; g.Light = null; continue; }
                float flame = 1f + (Mathf.PerlinNoise(Time.time * 6f, g.Seed) - .5f) * 2f * g.Look.Flicker;
                g.Light.intensity = g.Look.Light * g.Strength * gain * flame;
            }
        }

        /// <summary>Where the light of a lamp stands: a little below it and away from the wall it hangs on, so that it reaches the
        /// street instead of burning a white spot into the wall.</summary>
        static Vector3 LightPoint(Group g)
        {
            if (g.Placed) return g.LightAt;
            var off = Vector3.zero;
            for (int k = 0; k < 8; k++)
            {
                var way = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                if (CameraRig.CameraPatches.Blocks(g.At, way, 1.3f)) off -= way;
            }
            if (off.sqrMagnitude > .5f) off = off.normalized * .9f; else off = Vector3.zero;
            if (off != Vector3.zero && CameraRig.CameraPatches.Blocks(g.At, off.normalized, 1.1f)) off = Vector3.zero;
            g.Placed = true;
            return g.LightAt = g.At + off * (g.Look.Range > 6f ? 1f : .4f) + Vector3.down * (g.Look.Range > 6f ? .5f : .1f);
        }

        public string Describe()
        {
            int lit = 0, lights = 0;
            foreach (var g in _groups) if (g.Lit > 0f) lit += g.Count;
            foreach (var l in _lights) if (l.enabled) lights++;
            return _lamps.Count + " lamps in " + _groups.Count + " places, " + lit + " lit, " + lights + " real lights, storm " + _storm.ToString("0.00") + " glow " + _drawn + " shader " + (_material != null);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}

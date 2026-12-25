using System.Collections.Generic;
using OpenVCO.Audio;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.World
{
    /// <summary>
    /// What the city weather (CityWeather) draws: falling rain, splashes, wet ground and lightning. The drops are one mesh placed
    /// by Shaders/VcoRain.shader; wet ground, puddles and rings are part of the scene and water shaders (VcoRain.hlsl). A height
    /// map of the scene's roofs (RoofMap) keeps all of it off covered places. The sky and the light are SceneEnvironment's, the
    /// sound CityWeatherSound's; the storms of the world map stay with WeatherFx and WorldMapStorm.
    /// </summary>
    public sealed class CityWeatherFx : MonoBehaviour
    {
        const int Drops = 5200, SimpleDrops = 1500, Splashes = 1100;

        public static CityWeatherFx Instance { get; private set; }
        /// <summary>Light of the last lightning over the town, 0..1 (SceneEnvironment brightens sky and scene by it).</summary>
        public static float Flash { get; private set; }

        Mesh _drops, _splashes;
        Material _dropMaterial, _splashMaterial;
        Texture2D _roofs, _noise;
        OpenVCO.Formats.Navigation.RoofMap _roofsOf;
        Vector3 _fallen;
        readonly List<(float At, float Power)> _pulses = new List<(float, float)>();
        readonly Queue<int> _seen = new Queue<int>();
        double _strokesTo;
        public int Strokes { get; private set; }
        public int DrawnDrops { get; private set; }

        public static CityWeatherFx Ensure(GameObject on)
        {
            if (Instance == null) Instance = on.AddComponent<CityWeatherFx>();
            CityWeatherSound.Ensure();
            return Instance;
        }

        /// <summary>SET DISPLAY "Weather effects": 2 detailed, 1 simple (fewer drops, no splashes, puddles or rings), 0 off.</summary>
        static int Level => Mathf.Clamp(ClientConfig.Current.WeatherEffects, 0, 2);

        void LateUpdate()
        {
            Lightning();
            var now = CityWeather.Now;
            bool outside = !CityWeather.Indoors && CityWeather.RoofsKnown && Level > 0;
            float rain = outside ? now.Rain : 0f, wet = outside ? now.Wet : 0f;
            Shader.SetGlobalVector("_VcoRainState", new Vector4(rain, wet, Level > 1 ? 1f : 0f, Mathf.Repeat(Time.time, 600f)));
            if (wet <= 0.001f && rain <= 0.001f) { DrawnDrops = 0; return; }
            Roofs();
            Noise();
            if (rain > 0.004f) Rain(rain, now.Wind);
            else DrawnDrops = 0;
        }

        // ---- rain ---------------------------------------------------------------------------------------------------------

        void Rain(float rain, float wind)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (_dropMaterial == null)
            {
                var shader = Shader.Find("OpenVCO/Rain");
                if (shader == null) return;
                _dropMaterial = new Material(shader) { name = "rain" };
                _splashMaterial = new Material(shader) { name = "rain splashes" };
                _splashMaterial.SetFloat("_Splash", 1f);
                _drops = Quads("rain", Drops);
                _splashes = Quads("rain splashes", Splashes);
            }
            float down = Mathf.Lerp(7.5f, 13f, Mathf.Sqrt(rain));
            var drift = ParticleFx.WindDirection * (0.5f + 5f * wind);
            var speed = new Vector3(drift.x, -down, drift.z);
            _fallen += speed * Time.deltaTime;
            for (int i = 0; i < 3; i++) if (Mathf.Abs(_fallen[i]) > 3000f) _fallen[i] = 0f;
            float share = Mathf.Lerp(0.12f, 1f, rain) * Mathf.Lerp(0.35f, 1f, DisplayOptions.Particles);
            if (Level == 1) share *= SimpleDrops / (float)Drops;
            DrawnDrops = Mathf.RoundToInt(share * Drops);
            float dark = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 0f;
            // pale streaks as the 0.70 rain colour (0x3F3F3F laid over the picture); at night only as light as the street
            var colour = Color.Lerp(new Color(0.74f, 0.78f, 0.83f), new Color(0.36f, 0.42f, 0.52f), dark) * SceneEnvironment.Brightness;
            colour = Color.Lerp(colour, Color.white, Flash * 0.6f);
            colour.a = Mathf.Lerp(0.26f, 0.44f, rain) * Mathf.Lerp(1f, 0.8f, dark);
            Shader.SetGlobalColor("_VcoRainColor", colour);
            Shader.SetGlobalVector("_VcoRainFall", _fallen);
            Shader.SetGlobalVector("_VcoRainSpeed", new Vector4(speed.x, speed.y, speed.z, share));
            bool sea = SceneEnvironment.Instance != null && SceneEnvironment.Instance.SeaScene;
            Shader.SetGlobalVector("_VcoRainSea", new Vector4(OceanWaves.SeaLevel, sea ? 1f : 0f, 0f, 0f));
            Graphics.DrawMesh(_drops, Matrix4x4.identity, _dropMaterial, 0, cam, 0, null, ShadowCastingMode.Off, false);
            if (Level > 1) Graphics.DrawMesh(_splashes, Matrix4x4.identity, _splashMaterial, 0, cam, 0, null, ShadowCastingMode.Off, false);
        }

        internal static Mesh Quads(string name, int count)
        {
            var v = new Vector3[count * 4];
            var r = new Vector4[count * 4];
            var t = new int[count * 6];
            var random = new System.Random(20070);
            float N() => (float)random.NextDouble();
            for (int i = 0; i < count; i++)
            {
                var own = new Vector4(N(), N(), N(), N());
                float number = i / (float)count;
                int b = i * 4, k = i * 6;
                v[b] = new Vector3(-1, 0, number); v[b + 1] = new Vector3(-1, 1, number); v[b + 2] = new Vector3(1, 1, number); v[b + 3] = new Vector3(1, 0, number);
                r[b] = r[b + 1] = r[b + 2] = r[b + 3] = own;
                t[k] = b; t[k + 1] = b + 1; t[k + 2] = b + 2; t[k + 3] = b; t[k + 4] = b + 2; t[k + 5] = b + 3;
            }
            var m = new Mesh { name = name, vertices = v, triangles = t };
            m.SetUVs(0, r);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f); // the shader places it round the camera
            m.UploadMeshData(true);
            return m;
        }

        // ---- roofs and puddles --------------------------------------------------------------------------------------------

        void Roofs()
        {
            var map = CityWeather.Roofs;
            if (ReferenceEquals(map, _roofsOf) && (map == null || _roofs != null)) return;
            _roofsOf = map;
            if (_roofs != null) { Destroy(_roofs); _roofs = null; }
            if (map == null) { Shader.SetGlobalVector("_VcoRoofRect", Vector4.zero); return; }
            _roofs = new Texture2D(map.Width, map.Height, TextureFormat.RFloat, false, true) { name = "roofs", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var to = _roofs.GetRawTextureData<float>();
            var tops = map.Tops;
            for (int i = 0; i < tops.Length; i++) to[i] = float.IsNaN(tops[i]) ? -1000f : tops[i];
            _roofs.Apply(false, true);
            Shader.SetGlobalTexture("_VcoRoofs", _roofs);
            Shader.SetGlobalVector("_VcoRoofRect", new Vector4(map.MinX, map.MinZ, map.Width, map.Height));
        }

        /// <summary>A tiling cloud noise (our own, computed): red broad, green fine; puddles stand where it is high.</summary>
        void Noise()
        {
            if (_noise != null) return;
            const int size = 256;
            _noise = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "puddles", wrapMode = TextureWrapMode.Repeat };
            var c = new Color32[size * size];
            float At(int x, int y, int cells, int seed)
            {
                float fx = x * cells / (float)size, fy = y * cells / (float)size;
                int x0 = (int)fx, y0 = (int)fy;
                float u = Mathf.SmoothStep(0, 1, fx - x0), v = Mathf.SmoothStep(0, 1, fy - y0);
                float H(int a, int b) => (float)WeatherSpells.Unit(WeatherSpells.Hash((ulong)(a % cells), (ulong)(b % cells), (ulong)(seed * 100 + cells)));
                return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), u), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), u), v);
            }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float broad = At(x, y, 6, 1) * 0.55f + At(x, y, 13, 2) * 0.3f + At(x, y, 29, 3) * 0.15f;
                    float fine = At(x, y, 16, 4) * 0.5f + At(x, y, 37, 5) * 0.3f + At(x, y, 83, 6) * 0.2f;
                    // spread to about the full range, so the share of puddles follows the threshold
                    c[y * size + x] = new Color32((byte)(Mathf.Clamp01((broad - 0.5f) * 1.7f + 0.5f) * 255), (byte)(Mathf.Clamp01((fine - 0.5f) * 1.7f + 0.5f) * 255), 0, 255);
                }
            _noise.SetPixels32(c);
            _noise.Apply(true, true);
            Shader.SetGlobalTexture("_VcoWetNoise", _noise);
        }

        // ---- lightning ----------------------------------------------------------------------------------------------------

        void Lightning()
        {
            double now = GameClock.Seconds;
            if (!CityWeather.Active || CityWeather.Now.Thunder <= 0f || now - _strokesTo > 3.0) _strokesTo = System.Math.Max(_strokesTo, now - 0.05);
            if (CityWeather.Active && now > _strokesTo)
            {
                foreach (var stroke in WeatherSpells.Strokes(CityWeather.Spells, _strokesTo - CityWeather.ReadAt, now - CityWeather.ReadAt))
                {
                    // the spells arrive again every game hour, their times rounded: no stroke twice
                    if (_seen.Contains(stroke.Seed)) continue;
                    _seen.Enqueue(stroke.Seed);
                    if (_seen.Count > 12) _seen.Dequeue();
                    Strike(stroke);
                }
                _strokesTo = now;
            }
            float flash = 0f;
            for (int i = _pulses.Count - 1; i >= 0; i--)
            {
                float t = Time.time - _pulses[i].At;
                if (t > 1.2f) { _pulses.RemoveAt(i); continue; }
                if (t < 0f) continue;
                flash = Mathf.Max(flash, _pulses[i].Power * (t < 0.05f ? t / 0.05f : Mathf.Exp((0.05f - t) / 0.17f)));
            }
            Flash = ClientConfig.Current.LightningFlashes ? flash : 0f;
        }

        /// <summary>One stroke of the storm: the flash (two soft pulses, never more than two a second), the bolt when it is
        /// near, and the thunder after the time the sound needs. AgentBridge "weather strike &lt;metres&gt;" calls it too.</summary>
        public void Strike(LightningStroke stroke)
        {
            Strokes++;
            float power = Mathf.Clamp(1.1f - stroke.Metres / 6500f, 0.15f, 1f);
            _pulses.Add((Time.time, power));
            _pulses.Add((Time.time + 0.5f, power * 0.45f));
            if (ClientConfig.Current.LightningFlashes && !CityWeather.Indoors && stroke.Metres < 4500f)
            {
                var fx = GetComponent<WeatherFx>();
                if (fx != null) fx.CityBolt(stroke.Bearing, stroke.Metres);
            }
            CityWeatherSound.Ensure().Thunder(stroke);
        }

        public string Describe() => $"drops {DrawnDrops} level {Level} strokes {Strokes} flash {Flash:0.00} roof texture {(_roofs != null ? _roofs.width + "x" + _roofs.height : "-")} shader {(_dropMaterial != null ? _dropMaterial.shader.isSupported.ToString() : "-")}";

        void OnDisable() => Shader.SetGlobalVector("_VcoRainState", Vector4.zero);

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var o in new Object[] { _drops, _splashes, _dropMaterial, _splashMaterial, _roofs, _noise }) if (o != null) Destroy(o);
        }
    }
}

using System.Collections.Generic;
using OpenVCO.Formats.Textures;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Wave state shared by the ocean shader (globals _VcoWaves/_VcoOceanTime) and CPU code (ship bobbing, splashes).
    /// Gerstner sum of the weather harmonics; the CPU height ignores the small horizontal displacement.
    /// </summary>
    public static class OceanWaves
    {
        /// <summary>Height of the sea surface: 0 in every scene (walk patches and ships), except where SceneEnvironment fits a
        /// port's waterline to the original (see SeaLevelFor).</summary>
        public static float SeaLevel { get; set; }
        static readonly Vector4[] Packed = new Vector4[8];
        static int _count;
        public static float Time => UnityEngine.Time.timeSinceLevelLoad;
        public static bool Active { get; private set; }

        public static void Set(IReadOnlyList<WaveHarmonic> waves, float amplitudeScale, float lengthScale = 1f)
        {
            Enhanced = false;
            WaveHeight = 0f;
            _count = Mathf.Min(8, waves.Count);
            for (int i = 0; i < 8; i++)
            {
                if (i >= _count) { Packed[i] = Vector4.zero; continue; }
                var w = waves[i];
                float k = 2 * Mathf.PI / Mathf.Max(0.05f, w.Length * lengthScale);
                Packed[i] = new Vector4(Mathf.Cos(w.Angle), Mathf.Sin(w.Angle), k, w.Amplitude * amplitudeScale);
            }
            Shader.SetGlobalVectorArray("_VcoWaves", Packed);
            Shader.SetGlobalFloat("_VcoWaveCount", _count);
            Shader.SetGlobalFloat("_VcoWaveFadeDistance", 900f);
            Active = true;
        }

        public static void Disable() { Active = false; Enhanced = false; _count = 0; _countE = 0; Shader.SetGlobalFloat("_VcoWaveCount", 0); Shader.SetGlobalFloat("_VcoWaveCountE", 0); }

        // ---- enhanced water (WaterQuality >= Enhanced): a wind-driven Gerstner spectrum with true horizontal displacement ----
        static readonly Vector4[] PackedE = new Vector4[16];
        static int _countE;
        /// <summary>The enhanced spectrum drives the surface (and ship heights); false = the weather file's harmonics.</summary>
        public static bool Enhanced { get; private set; }
        /// <summary>Gerstner steepness share (sum of q k a over the waves).</summary>
        public static float Steepness = 0.7f;
        /// <summary>Dispersion gravity scale: 1 at port scale; the world map's toy sea runs slower.</summary>
        public static float GravityScale = 1f;
        public static int EnhancedCount => _countE;
        /// <summary>Significant wave height (m) of the enhanced sea (0 with the faithful water): bow splash scale.</summary>
        public static float WaveHeight { get; private set; }

        /// <summary>
        /// Builds the enhanced wave set: significant height and peak length from the server's WindLevel (0..4) and the weather
        /// (cloudy x1.3, heavy cloud / storm x2.2), harbours sheltered; wave lengths spread geometrically below the peak,
        /// directions fanned round the weather file's main harmonic (the wind), amplitudes so that sum(a^2)/2 = (Hs/4)^2 and
        /// k a stays below 0.3 for every wave.
        /// </summary>
        public static void SetEnhanced(float wind, int weatherType, bool storm, bool harbour, float windAngle, int count, float lengthScale = 1f, float ampScale = 1f, float gravityScale = 1f)
        {
            wind = Mathf.Clamp(wind, 0f, 4f);
            float hs = harbour ? 0.22f + 0.1f * wind : 0.45f + 0.4f * wind;
            float lp = harbour ? 10f + 3f * wind : 22f + 12f * wind;
            if (weatherType == 4) { hs *= 1.3f; lp *= 1.1f; }
            if (storm || weatherType == 5) { hs *= harbour ? 1.6f : 2.2f; lp *= 1.35f; }
            count = Mathf.Clamp(count, 4, 16);
            var rnd = new System.Random(1007 + count);
            var amps = new float[count]; var lens = new float[count]; var dirs = new float[count];
            double sum = 0;
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0f : i / (float)(count - 1);
                lens[i] = lp * 1.5f * Mathf.Pow(0.06f, t);
                float spread = Mathf.Lerp(0.25f, 1.3f, t);
                dirs[i] = windAngle + ((float)rnd.NextDouble() * 2f - 1f) * spread;
                // a JONSWAP-like fall-off below the peak: weight ~ L^1.2
                amps[i] = Mathf.Pow(lens[i] / lp, 1.2f) * (0.7f + 0.6f * (float)rnd.NextDouble());
                sum += amps[i] * amps[i];
            }
            float norm = (float)System.Math.Sqrt(hs * hs / 8.0 / System.Math.Max(1e-9, sum));
            _countE = count;
            for (int i = 0; i < 16; i++)
            {
                if (i >= count) { PackedE[i] = Vector4.zero; continue; }
                float L = Mathf.Max(0.05f, lens[i] * lengthScale);
                float k = 2 * Mathf.PI / L;
                float a = Mathf.Min(amps[i] * norm, 0.3f / (2 * Mathf.PI / lens[i])) * lengthScale * ampScale;
                PackedE[i] = new Vector4(Mathf.Cos(dirs[i]), Mathf.Sin(dirs[i]), k, a);
            }
            GravityScale = gravityScale;
            WaveHeight = hs * lengthScale * ampScale;
            Shader.SetGlobalVectorArray("_VcoWavesE", PackedE);
            Shader.SetGlobalFloat("_VcoWaveCountE", _countE);
            Shader.SetGlobalFloat("_VcoSteep", Steepness);
            Shader.SetGlobalFloat("_VcoGravity", 9.81f * gravityScale);
            Shader.SetGlobalVector("_VcoWindDir", new Vector4(Mathf.Cos(windAngle), Mathf.Sin(windAngle), wind / 4f, hs));
            Enhanced = true;
            Active = true;
        }

        /// <summary>Gerstner displacement of the undisplaced point (x, z), as the enhanced shader computes it.</summary>
        static Vector3 Displace(float x, float z, float t, float shore)
        {
            Vector3 o = Vector3.zero;
            int n = _countE;
            float g = 9.81f * GravityScale;
            for (int i = 0; i < n; i++)
            {
                var w = PackedE[i];
                float a0 = w.w, a = a0 * shore;
                float omega = Mathf.Sqrt(g * w.z);
                float ph = w.z * (w.x * x + w.y * z) - omega * t;
                float q = Mathf.Min(Steepness / Mathf.Max(w.z * a0 * n, 1e-4f), 1f);
                float c = Mathf.Cos(ph);
                o.x += q * a * w.x * c;
                o.z += q * a * w.y * c;
                o.y += a * Mathf.Sin(ph);
            }
            return o;
        }

        public static void Tick()
        {
            Shader.SetGlobalFloat("_VcoOceanTime", Time);
            Shader.SetGlobalFloat("_VcoSeaLevel", SeaLevel);
        }

        public static float Height(float x, float z)
        {
            if (!Active) return SeaLevel;
            if (Enhanced)
            {
                // invert the horizontal displacement (fixed point): find the grid point that lands on (x, z)
                float te = Time, px = x, pz = z;
                Vector3 d = Vector3.zero;
                for (int it = 0; it < 4; it++)
                {
                    d = Displace(px, pz, te, ShoreField.WaveScale(px, pz));
                    px = x - d.x; pz = z - d.z;
                }
                d = Displace(px, pz, te, ShoreField.WaveScale(px, pz));
                return SeaLevel + d.y;
            }
            float t = Time, y = 0;
            for (int i = 0; i < _count; i++)
            {
                var w = Packed[i];
                float omega = Mathf.Sqrt(9.81f * w.z);
                y += w.w * Mathf.Sin(w.z * (w.x * x + w.y * z) - omega * t);
            }
            return SeaLevel + y;
        }
    }

    /// <summary>The sea surface: a camera-following radial grid at sea level with the OpenVCO/Ocean material.</summary>
    public sealed class Ocean : MonoBehaviour
    {
        const int Cells = 180;
        const float Radius = 6000f;
        const float Snap = 16f;

        Material _mat;
        static Texture2DArray _bumps;
        static Vector4 _bumpMean;
        static Texture2D _foam;

        public static Ocean Instance { get; private set; }

        public static Ocean Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO Ocean]");
            Instance = go.AddComponent<Ocean>();
            Instance.Build();
            return Instance;
        }

        /// <summary>Sea colour fit (see the shader): reflection share, deep colour scale, bump strength.</summary>
        // fitted on audit 2 sea-w3-wind12 (Athens Offshore 330,340 at 12:00): near water (35,72,110) / far (67,110,143)
        // measured (41,69,113) / (82,104,136) with 0.4 / 0.5 / 0.5; 1 / 1 / 1 gave (95,123,160), the bump normals
        // mottled the sky colour into cloud-like patches
        public static float SeaFres = 0.25f, SeaDeep = 0.35f, SeaBump = 0.5f;
        /// <summary>Share of the reflected sky box (the hour's sky_side / sky_up, as Sea.dll reflects its sky cube) and the
        /// shallow-water clarity: alpha at the shore and the depth (m) at which the water turns opaque.</summary>
        public static float SeaSky = 0.5f, SeaShallow = 0.75f, SeaClear = 1.5f, SeaSkyPow = 6f, SeaNearRefl = 1f;
        /// <summary>Sky share in harbours (WeatherProfile.PortWater), fitted by grazing angle on 93-v070-partB/40-weather-3-h12.</summary>
        public static float PortSky = 0.8f;
        float _nextLog;

        Material _matEnhanced;
        Mesh _gridOriginal, _gridEnhanced;
        int _builtLevel = -1, _builtVersion = -1;
        /// <summary>Last weather applied (the enhanced material is re-fed after a quality switch).</summary>
        WeatherHour _lastHour;
        float _lastWind;

        void Build()
        {
            Shader.SetGlobalFloat("_VcoSeaFres", SeaFres);
            Shader.SetGlobalFloat("_VcoSeaDeep", SeaDeep);
            Shader.SetGlobalFloat("_VcoSeaBump", SeaBump);
            Shader.SetGlobalFloat("_VcoSeaSky", SeaSky);
            Shader.SetGlobalFloat("_VcoSeaShallow", SeaShallow);
            Shader.SetGlobalFloat("_VcoSeaClear", SeaClear);
            Shader.SetGlobalFloat("_VcoSeaSkyPow", SeaSkyPow);
            Shader.SetGlobalFloat("_VcoSeaNearRefl", SeaNearRefl);
            gameObject.layer = WaterQuality.WaterLayer;
            var shader = Shader.Find("OpenVCO/Ocean");
            if (shader == null) { Debug.LogError("[OpenVCO] shader OpenVCO/Ocean not found"); return; }
            _mat = new Material(shader) { name = "ocean" };
            LoadTextures();
            if (_bumps != null) { _mat.SetTexture("_BumpArray", _bumps); _mat.SetVector("_BumpMean", _bumpMean); _mat.SetFloat("_BumpFrames", _bumps.depth); }
            if (_foam != null) _mat.SetTexture("_Foam", _foam);
            gameObject.AddComponent<MeshFilter>();
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Configure();
        }

        /// <summary>Picks the faithful (Sea.dll) or the enhanced surface for the current Water quality option.</summary>
        /// <summary>Enhanced water fit (shader globals, tunable with AgentBridge "global"): fresnel share, deep colour, absorption.</summary>
        public static float EnhFres = 0.6f, EnhDeep = 0.85f, EnhAbsorb = 1f;
        /// <summary>How strongly the dusk sun colours the water body (x the glow share).</summary>
        public static float DuskWaterTint = 1.2f;
        /// <summary>Extra share of the (orange) sky reflection at dusk, x the glow share.</summary>
        public static float DuskReflection = 2f;
        /// <summary>Brightness of the dusk water body relative to the noon water's luminance.</summary>
        public static float DuskWaterGain = 1.8f;

        void Configure()
        {
            int level = WaterQuality.Level;
            if (level == _builtLevel && WaterQuality.Version == _builtVersion) return;
            Shader.SetGlobalFloat("_VcoEnhFres", EnhFres);
            Shader.SetGlobalFloat("_VcoEnhDeep", EnhDeep);
            Shader.SetGlobalFloat("_VcoEnhAbsorb", EnhAbsorb);
            _builtLevel = level; _builtVersion = WaterQuality.Version;
            WaterQuality.Publish();
            var mf = GetComponent<MeshFilter>();
            var mr = GetComponent<MeshRenderer>();
            if (level == WaterQuality.Original || Shader.Find("OpenVCO/OceanEnhanced") == null)
            {
                if (_gridOriginal == null) _gridOriginal = BuildGrid(Cells, 0.15f, 2f);
                mf.sharedMesh = _gridOriginal;
                mr.sharedMaterial = _mat;
                ShoreField.Clear();
                Debug.Log("[OpenVCO] water quality Original");
                return;
            }
            if (_matEnhanced == null)
            {
                _matEnhanced = new Material(Shader.Find("OpenVCO/OceanEnhanced")) { name = "ocean (enhanced)" };
                if (_foam != null) _matEnhanced.SetTexture("_Foam", _foam);
                if (_bumps != null) { _matEnhanced.SetTexture("_BumpArray", _bumps); _matEnhanced.SetVector("_BumpMean", _bumpMean); _matEnhanced.SetFloat("_BumpFrames", _bumps.depth); }
            }
            WaterTextures.Publish();
            PlanarReflection.Ensure();
            ShoreField.EnsureBuilt();
            // a denser grid near the camera for the short waves (cubic spacing: ~1.2 m at the centre, 6000 m reach)
            int cells = level == WaterQuality.High ? 320 : 240;
            if (_gridEnhanced == null || _gridEnhanced.name != "ocean grid " + cells) _gridEnhanced = BuildGrid(cells, 0.025f, 3f);
            mf.sharedMesh = _gridEnhanced;
            mr.sharedMaterial = _matEnhanced;
            _matEnhanced.SetFloat("_High", level == WaterQuality.High ? 1f : 0f);
            Debug.Log("[OpenVCO] water quality " + WaterQuality.Name + " (" + cells + " cells)");
            if (_lastHour != null) Apply(_lastHour, _lastWind);
        }

        static void LoadTextures()
        {
            if (_bumps != null) return;
            var loc = VcoAssets.Instance.Locator;
            var frames = new List<Color32[]>();
            int size = 0;
            for (int i = 0; i < 64; i++)
            {
                string p = loc.Find($"TEXTURES/WEATHER/SEA/BUMP_G2MX/seabump{i:0000}.tga.tx");
                if (p == null) break;
                try
                {
                    var tx = TxTexture.Load(p);
                    var rgba = tx.DecodeRgba32();
                    if (size == 0) size = tx.Width;
                    if (tx.Width != size || tx.Height != size) continue;
                    var px = new Color32[size * size];
                    for (int k = 0; k < px.Length; k++) px[k] = new Color32(rgba[k * 4], rgba[k * 4 + 1], rgba[k * 4 + 2], 255);
                    frames.Add(px);
                }
                catch (System.Exception e) { Debug.LogWarning("[OpenVCO] sea bump " + i + ": " + e.Message); }
            }
            if (frames.Count > 0)
            {
                _bumps = new Texture2DArray(size, size, frames.Count, TextureFormat.RGBA32, true) { name = "seabump", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                double r = 0, g = 0, b = 0; long n = 0;
                for (int f = 0; f < frames.Count; f++)
                {
                    _bumps.SetPixels32(frames[f], f, 0);
                    foreach (var c in frames[f]) { r += c.r; g += c.g; b += c.b; n++; }
                }
                _bumps.Apply(true, true);
                _bumpMean = new Vector4((float)(r / n / 255), (float)(g / n / 255), (float)(b / n / 255), 0);
            }
            string pena = loc.Find("TEXTURES/WEATHER/SEA/PENA/pena.tga.tx");
            _foam = pena != null ? VcoAssets.Instance.Texture(pena) : null;
        }

        static Mesh BuildGrid(int cells, float linear, float power)
        {
            int n = cells + 1;
            var v = new Vector3[n * n];
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)cells * 2 - 1, w = z / (float)cells * 2 - 1;
                // Dense near the centre (camera), sparse towards the horizon.
                float fx = Mathf.Sign(u) * (Mathf.Abs(u) * linear + Mathf.Pow(Mathf.Abs(u), power) * (1 - linear)) * Radius;
                float fz = Mathf.Sign(w) * (Mathf.Abs(w) * linear + Mathf.Pow(Mathf.Abs(w), power) * (1 - linear)) * Radius;
                v[z * n + x] = new Vector3(fx, 0, fz);
            }
            var t = new int[cells * cells * 6];
            int i = 0;
            for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                int a = z * n + x;
                t[i++] = a; t[i++] = a + n; t[i++] = a + 1;
                t[i++] = a + 1; t[i++] = a + n; t[i++] = a + n + 1;
            }
            var m = new Mesh { name = "ocean grid " + cells, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.vertices = v;
            m.triangles = t;
            m.bounds = new Bounds(Vector3.zero, new Vector3(Radius * 2, 40, Radius * 2));
            return m;
        }

        /// <summary>The world map (open ocean 1000xxx): the original draws no Sea.dll surface there, the water is the scene's
        /// seabed + sea_map ripple sheet (SeaMap). The ocean only keeps the (1/22 scale) wave state for ship motion.</summary>
        public bool WorldMap;

        /// <summary>0..1 share of the sun's (or moon's) glint in the sun streak on the water (shader global _VcoSunStreak; the
        /// foam, caustics and dusk tint keep the full sun colour): SceneEnvironment fades it out while the key light hands
        /// over between sun and moon at dusk and dawn, so the streak never jumps across the sea.</summary>
        public static float SunStreak = 1f;

        public void Apply(WeatherHour w, float windLevel)
        {
            if (_mat == null) return;
            // dusk / dawn: the water body is lit by the low sun (the 0.70 port captures at 18:00 show no blue left near the
            // shore: (88,66,59) under an orange horizon), as much as the horizon glow (SceneEnvironment.Glow)
            float glow = SceneEnvironment.Glow;
            if (glow > 0.001f)
            {
                float m = Mathf.Max(0.05f, Mathf.Max(w.SunColor.r, Mathf.Max(w.SunColor.g, w.SunColor.b)));
                var sunN = new Color(w.SunColor.r / m, w.SunColor.g / m, w.SunColor.b / m, 1f);
                w = WeatherHour.Lerp(w, w, 0f);
                // luminance kept, hue taken from the sun (a blue body x an orange light would turn green)
                float lum = 0.3f * w.WaterColor.r + 0.59f * w.WaterColor.g + 0.11f * w.WaterColor.b;
                w.WaterColor = Color.Lerp(w.WaterColor, sunN * lum * DuskWaterGain, Mathf.Clamp01(glow * DuskWaterTint));
                w.WaterColor.a = 1f;
            }
            _lastHour = w; _lastWind = windLevel;
            Configure();
            var mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = !WorldMap;
            if (_matEnhanced != null && WaterQuality.IsEnhanced)
            {
                var e = _matEnhanced;
                e.SetColor("_WaterColor", w.WaterColor);
                e.SetColor("_SkyColor", w.SkyColor);
                e.SetColor("_SunColor", w.SunColor);
                e.SetColor("_PenaColor", w.PenaColor);
                e.SetVector("_SunDir", w.SunDirection);
                e.SetFloat("_Reflection", Mathf.Max(0.35f, w.WaterReflection) * Mathf.Max(0.2f, DisplayOptions.Reflection));
                e.SetFloat("_Clarity", Mathf.Clamp(w.WaterTransparency, 0.2f, 1f));
                e.SetFloat("_Detail", DisplayOptions.Bump ? 1f : 0.45f);
            }
            _mat.SetColor("_WaterColor", w.WaterColor);
            if (Time.time >= _nextLog) { _nextLog = Time.time + 30f; Debug.Log($"[OpenVCO] ocean water {w.WaterColor} sky {w.SkyColor} reflection {w.WaterReflection:0.00} fresnel {w.Fresnel:0.00}"); }
            _mat.SetColor("_SkyColor", w.SkyColor);
            _mat.SetColor("_SunColor", w.SunColor);
            Shader.SetGlobalFloat("_VcoSunStreak", SunStreak);
            _mat.SetColor("_PenaColor", w.PenaColor);
            _mat.SetVector("_SunDir", w.SunDirection);
            _mat.SetFloat("_BumpTile", Mathf.Clamp(w.BumpTile, 0.01f, 0.2f));
            _mat.SetFloat("_BumpAnimSpeed", w.BumpAnimSpeed);
            _mat.SetFloat("_Fresnel", w.Fresnel);
            _mat.SetFloat("_Reflection", w.WaterReflection * DisplayOptions.Reflection * (1f + DuskReflection * glow));
            _mat.SetFloat("_BumpScale", (0.5f + 0.15f * Mathf.Clamp(windLevel, 0, 4)) * (DisplayOptions.Bump ? 1f : 0.35f));
        }

        void LateUpdate()
        {
            Configure();
            OceanWaves.Tick();
            var cam = Camera.main;
            ShipWakes.Publish(cam);
            FoamField.Tick(cam);
            if (cam == null) return;
            if (WorldMap) ShoreField.FollowWindow(cam.transform.position);
            var p = cam.transform.position;
            transform.position = new Vector3(Mathf.Round(p.x / Snap) * Snap, OceanWaves.SeaLevel, Mathf.Round(p.z / Snap) * Snap);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            OceanWaves.Disable();
            FoamField.Release();
        }
    }
}

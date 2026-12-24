// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/weather/src/sun_glow.cpp (SUNGLOW::Execute / Realize / AttributeChanged), GPL-3.0
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Weather.dll sun glow, lens flares and overflow (Storm's SUNGLOW) from the scene WEATHERINI's [WeatherType] section
    /// (dockweather.ini / cityweather.ini ...: SunGlowEnable, SunGlowDist 3500, SunGlowSize, SunGlowTexture, SunGlowDecayTime,
    /// SunGlowColor; SunOverflow, SunOverflowTexture/Color/Size/Start; SunFlareEnable, SunFlareTexture (2 x 2 atlas),
    /// SunFlareDist, SunFlareScale, f1..fN = "dist, size, sub texture, 0xRRGGBB"), else weather/SunFlares.ini [Main].
    /// Glow: a camera-facing quad SunGlowDist out along the sun direction, rotated by the dot of the sun's and the view's
    /// ground directions, fading in or out at DecayTime/1000 per ms as the sun is seen or hidden (camera ray against islands
    /// and town walls; ships = the sails trace, which keeps 0.2). Overflow: a SunOverflowSize quad at the sun whose alpha
    /// follows (dot(view, sun) - Start) / (1 - Start) at 0.008 per ms. Flares: on the line from the sun through the point
    /// SunFlareDist/2 ahead of the camera, flare i at sun + delta x (1 - dist_i), while the sun is inside the view frustum,
    /// alpha 0.008 per ms. All additive without depth test (OpenVCO/SunGlow).
    /// </summary>
    public sealed class SunGlow : MonoBehaviour
    {
        struct Flare { public float Dist, Size; public int Sub; public Color Color; }

        bool _glow, _flare, _overflow, _sectionGlow, _hourGlow = true;
        string _sectionGlowTex, _hourTex;
        float _sectionGlowSize;
        float _glowDist = 3500, _glowSize = 1250, _decay = 8, _rotate = 1;
        Color _glowColor = Color.white, _overflowColor = new Color(100 / 255f, 100 / 255f, 100 / 255f);
        float _overflowSize = 1000, _overflowStart = 0.7f, _flareDist = 3500, _flareScale = 1;
        int _texX = 2, _texY = 2;
        readonly List<Flare> _flares = new List<Flare>();
        Material _glowMat, _overflowMat, _flareMat;
        Mesh _glowMesh, _overflowMesh, _flareMesh;

        float _alpha, _alphaFlare, _alphaOverflow, _minAlpha, _maxOverflow;
        bool _visible, _visibleFlare;

        /// <summary>Unit vector towards the sun (Unity world space).</summary>
        public Vector3 ToSun = new Vector3(0.3f, 0.6f, 0.3f).normalized;
        /// <summary>0 day .. 1 night: the glow is a sun effect only.</summary>
        public float Night;
        public bool Enabled = true;
        /// <summary>1 clear sky .. 0 the clouds of the city weather hide the sun.</summary>
        public float Clear = 1f;

        /// <summary>QA: alphas and flags.</summary>
        Vector3 _viewport;
        public string Describe() => $"viewport {_viewport.x:0.00},{_viewport.y:0.00},{_viewport.z:0} hourGlow {_hourGlow} sectionGlow {_sectionGlow} size {_glowSize:0} glow {_glow} a {_alpha:0.00} visible {_visible} flare {_flare} {_flares.Count} a {_alphaFlare:0.00} inView {_visibleFlare} overflow {_overflow} a {_alphaOverflow:0.00} max {_maxOverflow:0.00}";

        /// <summary>The hour's own glow keys (iSunGlowEnable, fSunGlowSize, SunGlowColor, sSunGlowTexName under
        /// weather\\sun\\glow): they switch the glow by hour and override the section's size, colour and texture.</summary>
        public void ApplyHour(WeatherHour w)
        {
            _hourGlow = w.SunGlowEnable;
            if (w.SunGlowSize > 0f) _glowSize = w.SunGlowSize; else _glowSize = _sectionGlowSize;
            _glowColor = w.SunGlowColor;
            if (!string.IsNullOrEmpty(w.SunGlowTexture) && w.SunGlowTexture != _hourTex)
            {
                _hourTex = w.SunGlowTexture;
                var m = Mat(_glowMat, "weather\\sun\\glow\\" + _hourTex);
                if (m != null) _glowMat = m;
            }
        }

        public void Load(string weatherIni, int weatherType)
        {
            _glow = _flare = _overflow = false;
            _flares.Clear();
            // the scene's WEATHERINI (ports, towns), else resource/ini/weather.ini (open sea); the [WeatherType] section when
            // it sets the sun keys, else the clear preset [0]
            var ini = (string.IsNullOrWhiteSpace(weatherIni) ? null : VcoIni.Load(weatherIni)) ?? VcoIni.Load("ini/weather.ini");
            var s = ini?.GetSection(weatherType.ToString(CultureInfo.InvariantCulture));
            if (s == null || s.Get("SunGlowDist") == null) s = ini?.GetSection("0");
            if (s == null) return;
            _sectionGlow = VcoIni.I(s, "SunGlowEnable", 0) != 0;
            _glow = true;
            _flare = VcoIni.I(s, "SunFlareEnable", 0) != 0;
            _overflow = VcoIni.I(s, "SunOverflow", 0) != 0;
            _glowDist = VcoIni.F(s, "SunGlowDist", _glowDist);
            _glowSize = VcoIni.F(s, "SunGlowSize", _glowSize);
            _rotate = VcoIni.F(s, "SunGlowRotateSpeed", _rotate);
            _decay = VcoIni.F(s, "SunGlowDecayTime", _decay);
            _glowColor = Dword(VcoIni.I(s, "SunGlowColor", 0xFFFFFF));
            _overflowColor = Dword(VcoIni.I(s, "SunOverflowColor", 0x646464));
            _overflowSize = VcoIni.F(s, "SunOverflowSize", _overflowSize);
            _overflowStart = VcoIni.F(s, "SunOverflowStart", _overflowStart);
            _flareDist = VcoIni.F(s, "SunFlareDist", _flareDist);
            _flareScale = VcoIni.F(s, "SunFlareScale", _flareScale);
            _texX = Mathf.Max(1, VcoIni.I(s, "SunFlareTexSizeX", 2));
            _texY = Mathf.Max(1, VcoIni.I(s, "SunFlareTexSizeY", 2));
            int n = VcoIni.I(s, "SunFlareNum", 0);
            for (int i = 1; i <= Mathf.Max(n, 16); i++) { string f = s.Get("f" + i); if (f == null) { if (i > n) break; continue; } AddFlare(f); }
            string flareTex = s.Get("SunFlareTexture");
            if (_flare && _flares.Count == 0)
            {
                // the generic set: weather/SunFlares.ini [Main] sFileName, FlareN
                var main = VcoIni.Load("ini/weather/SunFlares.ini")?.GetSection("Main");
                if (main != null)
                {
                    int m = VcoIni.I(main, "iNumFlares", 0);
                    for (int i = 0; i < m; i++) { string f = main.Get("Flare" + i); if (f != null) AddFlare(f); }
                    if (flareTex == null && main.Get("sFileName") != null) flareTex = "weather\\sun\\flare\\" + main.Get("sFileName").Trim();
                }
            }
            _sectionGlowTex = s.Get("SunGlowTexture");
            _sectionGlowSize = _glowSize;
            _glowMat = Mat(_glowMat, _sectionGlowTex);
            _overflowMat = Mat(_overflowMat, s.Get("SunOverflowTexture"));
            _flareMat = Mat(_flareMat, flareTex);
            if (_glowMat == null) _glow = false;
            if (_overflowMat == null) _overflow = false;
            if (_flareMat == null) _flare = false;
        }

        void AddFlare(string line)
        {
            // sscanf "%f,%f,%d,%x"
            var p = line.Split(',');
            if (p.Length < 4) return;
            float.TryParse(p[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float dist);
            float.TryParse(p[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float size);
            int.TryParse(p[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sub);
            string hex = p[3].Trim();
            if (hex.StartsWith("0x") || hex.StartsWith("0X")) hex = hex.Substring(2);
            int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int col);
            _flares.Add(new Flare { Dist = dist, Size = size, Sub = sub, Color = Dword(col) });
        }

        static Color Dword(int c) => new Color(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, 1f);

        static Material Mat(Material old, string texture)
        {
            if (string.IsNullOrWhiteSpace(texture)) return null;
            string t = texture.Trim().Replace('/', '\\');
            string path = VcoAssets.Instance.Locator.FindTexture(t) ?? VcoAssets.Instance.Locator.FindTexture(System.IO.Path.GetFileName(t), new[] { "weather", "particles" });
            if (path == null) return null;
            var m = old != null ? old : new Material(Shader.Find("OpenVCO/SunGlow")) { name = "sun " + System.IO.Path.GetFileName(t) };
            m.SetTexture("_BaseMap", VcoAssets.Instance.Texture(path));
            return m;
        }

        void Execute(float dtMs)
        {
            if (_glow)
            {
                _alpha += (_visible ? 1f : -1f) * dtMs * _decay * 0.001f;
                _alpha = Mathf.Clamp01(_alpha);
                if (_alpha < _minAlpha) _alpha = _minAlpha;
            }
            if (_flare)
            {
                _alphaFlare += (_visibleFlare ? 1f : -1f) * dtMs * 0.008f;
                _alphaFlare = Mathf.Clamp01(_alphaFlare);
            }
            if (_overflow)
            {
                _alphaOverflow += (_visible ? 1f : -1f) * dtMs * 0.008f;
                _alphaOverflow = Mathf.Clamp01(_alphaOverflow);
                if (_alphaOverflow < _maxOverflow * _minAlpha) _alphaOverflow = _maxOverflow * _minAlpha;
                if (_alphaOverflow > _maxOverflow) _alphaOverflow = _maxOverflow;
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || !Enabled || (!_glow && !_flare && !_overflow)) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            Vector3 camPos = cam.transform.position, fwd = cam.transform.forward;
            Vector3 sunDir = ToSun.normalized;
            // keep the angular sizes when the camera's far plane is nearer than Storm's 3500 m
            float k = Mathf.Min(1f, cam.farClipPlane * 0.9f / Mathf.Max(1f, _glowDist));
            float dist = _glowDist * k;
            Vector3 sun = camPos + sunDir * dist;

            // flares only while the sun direction is inside the four side planes of the frustum
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            bool inView = true;
            for (int i = 0; i < 4; i++) if (Vector3.Dot(planes[i].normal, sunDir) < 0f) { inView = false; break; }
            _visibleFlare = inView;

            _visible = true;
            _minAlpha = 0f;
            bool land = CameraRig.CameraPatches.Blocks(camPos, sunDir, 3000f);
            if (!land && Physics.Raycast(camPos, sunDir, out var hit, 3000f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<EntityView>() != null) { _visible = false; _minAlpha = 0.2f; } // sails_trace
                else land = true;
            }
            if (land) { _visible = false; _minAlpha = 0f; }
            // night: no sun
            float day = (1f - Mathf.Clamp01(Night * 1.5f)) * Clear;
            // the sky's fade near the horizon (Storm SKY::CalculateAlphaForSun): gone below the horizon
            float fadeout = Mathf.Clamp01((sunDir.y * dist + _glowSize * k * 0.5f) / Mathf.Max(1f, _glowSize * k)) * day;

            Execute(dt);
            _viewport = cam.WorldToViewportPoint(camPos + sunDir * 100f);

            if (_glow && _hourGlow && _glowMat != null && fadeout > 0f)
            {
                float glowFade = Mathf.Max(0f, fadeout - (1f - fadeout) * 1.5f);
                var sd = new Vector3(sunDir.x, 0, sunDir.z).normalized;
                var cd = new Vector3(fwd.x, 0, fwd.z).normalized;
                float angle = Vector3.Dot(sd, cd) * _rotate;
                Quad(ref _glowMesh, cam, sun, _glowSize * k, angle, _alpha * glowFade * _glowColor, 0, 1, 1);
                Graphics.DrawMesh(_glowMesh, Matrix4x4.identity, _glowMat, 0, cam, 0, null, false, false, false);
            }
            float dot = Vector3.Dot(fwd, sunDir);
            _maxOverflow = dot > _overflowStart ? (dot - _overflowStart) / (1f - _overflowStart) : 0f;
            if (_overflow && _overflowMat != null && fadeout > 0f && _alphaOverflow > 0f)
            {
                Quad(ref _overflowMesh, cam, sun, _overflowSize * k, 0f, fadeout * _alphaOverflow * _overflowColor, 0, 1, 1);
                Graphics.DrawMesh(_overflowMesh, Matrix4x4.identity, _overflowMat, 0, cam, 0, null, false, false, false);
            }
            if (_flare && _flareMat != null && _flares.Count > 0 && fadeout > 0f && _alpha * _alphaFlare > 0f)
            {
                float fd = _flareDist * k;
                Vector3 cen = camPos + fwd * fd * 0.5f;
                Vector3 sunF = camPos + sunDir * fd;
                Vector3 delta = fd * (cen - sunF).normalized;
                if (_flareMesh == null) { _flareMesh = new Mesh { name = "sun flares" }; _flareMesh.MarkDynamic(); }
                var v = new Vector3[_flares.Count * 4]; var c = new Color[_flares.Count * 4]; var uv = new Vector2[_flares.Count * 4]; var tri = new int[_flares.Count * 6];
                Vector3 right = cam.transform.right, up = cam.transform.up;
                for (int i = 0; i < _flares.Count; i++)
                {
                    var f = _flares[i];
                    Vector3 p = sunF + delta * (1f - f.Dist);
                    float h = f.Size * _flareScale * k;
                    Color col = fadeout * _alpha * _alphaFlare * f.Color;
                    int b = i * 4;
                    v[b] = p - right * h + up * h; v[b + 1] = p - right * h - up * h; v[b + 2] = p + right * h - up * h; v[b + 3] = p + right * h + up * h;
                    c[b] = c[b + 1] = c[b + 2] = c[b + 3] = col;
                    int sx = f.Sub % _texX, sy = f.Sub / _texX;
                    float u0 = (float)sx / _texX, u1 = (float)(sx + 1) / _texX, v0 = 1f - (float)sy / _texY, v1 = 1f - (float)(sy + 1) / _texY;
                    uv[b] = new Vector2(u0, v0); uv[b + 1] = new Vector2(u0, v1); uv[b + 2] = new Vector2(u1, v1); uv[b + 3] = new Vector2(u1, v0);
                    int t = i * 6; tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2; tri[t + 3] = b; tri[t + 4] = b + 2; tri[t + 5] = b + 3;
                }
                _flareMesh.Clear();
                _flareMesh.vertices = v; _flareMesh.colors = c; _flareMesh.uv = uv; _flareMesh.triangles = tri;
                _flareMesh.bounds = new Bounds(camPos, Vector3.one * fd * 4f);
                Graphics.DrawMesh(_flareMesh, Matrix4x4.identity, _flareMat, 0, cam, 0, null, false, false, false);
            }
        }

        /// <summary>Storm SUNGLOW::DrawRect: a quad of half size s facing the camera, rotated by angle about the view axis.</summary>
        static void Quad(ref Mesh mesh, Camera cam, Vector3 pos, float s, float angle, Color col, int sub, int tx, int ty)
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = "sun quad" };
                mesh.MarkDynamic();
                mesh.vertices = new Vector3[4];
                mesh.uv = new[] { new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            }
            float sn = Mathf.Sin(angle), cs = Mathf.Cos(angle);
            Vector3 right = cam.transform.right, up = cam.transform.up;
            Vector3 vx = (right * cs + up * sn) * s, vy = (up * cs - right * sn) * s;
            mesh.vertices = new[] { pos - vx + vy, pos - vx - vy, pos + vx - vy, pos + vx + vy };
            mesh.colors = new[] { col, col, col, col };
            mesh.bounds = new Bounds(pos, Vector3.one * s * 4f);
        }

        void OnDestroy()
        {
            if (_glowMesh != null) Destroy(_glowMesh);
            if (_overflowMesh != null) Destroy(_overflowMesh);
            if (_flareMesh != null) Destroy(_flareMesh);
        }
    }
}

// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/weather/src/lightning.cpp,
// rain.cpp (wind tilt), GPL-3.0
using OpenVCO.Audio;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.World
{
    /// <summary>
    /// The storms at sea and on the world map (the weather of the cities is CityWeather / CityWeatherFx): rain streaks around the camera (Weather.dll rain.cpp keys RainNumDrops / RainDropLength /
    /// RainColor), lightning flashes with thunder in storms (lightning.cpp; WeatherSound.ini Thunder = se2008..se2012),
    /// and the WeatherSound.ini [sea] rain / wind loops (RainLevel1-4 se2003, 5-8 se2004, 9-12 se2005; WindLevel7-9 se2006,
    /// 10-12 se2007). The 2007 Weather.dll has no snow (its sources are rain, lightning, sky, sunglow, waterflare and the
    /// rainbow texture), so there is none here either.
    /// </summary>
    public sealed class WeatherFx : MonoBehaviour
    {
        ParticleSystem _rain;
        Material _rainMat;
        Image _flash;
        GameObject _flashRoot;
        AudioSource _rainLoop, _windLoop;
        string _rainId, _windId;
        WeatherProfile _profile;
        float _wind;
        float _nextBolt = float.MaxValue;
        /// <summary>The world map's high camera: bolts strike the sea inside the view, not on the horizon.</summary>
        public bool MapView;
        public bool Raining => _rain != null && _rain.isPlaying;
        public int Bolts { get; private set; }

        public void Apply(WeatherProfile p, float windLevel)
        {
            _profile = p;
            _wind = windLevel;
            // the world map's high camera sees the camera-box drops as a few huge bars: WorldMapStorm draws its rain there
            if (p.Rain && !MapView) StartRain(p); else if (_rain != null) _rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            _nextBolt = p.Storm ? Time.time + Random.Range(6f, 15f) : float.MaxValue;
            UpdateSounds();
        }

        void StartRain(WeatherProfile p)
        {
            if (_rain == null)
            {
                var go = new GameObject("Rain");
                go.transform.SetParent(transform, false);
                _rain = go.AddComponent<ParticleSystem>();
                _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _rain.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = 1.1f;
                main.startSpeed = 0f;
                main.startSize = 0.035f;
                main.maxParticles = 6000;
                main.playOnAwake = false;
                var shape = _rain.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(36f, 1f, 36f);
                var vel = _rain.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
                vel.y = new ParticleSystem.MinMaxCurve(-24f, -20f);
                vel.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.02f;
                r.lengthScale = 2f;
                _rainMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "rain" };
                _rainMat.SetTexture("_BaseMap", Texture2D.whiteTexture);
                r.sharedMaterial = _rainMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var m = _rain.main;
            // RainColor is the D3D vertex colour of additive-ish streaks (0x3F3F3F): show it as a pale translucent grey
            var c = Color.Lerp(p.RainColor, new Color(0.8f, 0.84f, 0.9f), 0.6f);
            c.a = p.Storm ? 0.55f : 0.4f;
            m.startColor = c;
            var em = _rain.emission;
            // NumDrops is the live drop count of the client's camera box: emit enough per second to keep that many alive
            float particles = Mathf.Clamp(p.RainDrops * 2f, 500, 5000) * Mathf.Clamp01(Core.ClientConfig.Current.FxParticles / 100f + 0.25f);
            em.rateOverTime = particles / m.startLifetime.constant;
            var r2 = _rain.GetComponent<ParticleSystemRenderer>();
            r2.lengthScale = 1.2f + p.RainLength * 2.5f;
            if (!_rain.isPlaying) _rain.Play();
        }

        /// <summary>Storm rain.cpp: drops lean with the wind (power = wind speed / 18) along the wind direction.</summary>
        void TiltRain()
        {
            if (_rain == null || !_rain.isPlaying) return;
            float speed = Mathf.Clamp(_wind, 0f, 4f) * 3f; // WindLevel 0..4 -> 0..12 m/s (WeatherSound scale)
            if (_profile != null && _profile.Storm) speed = Mathf.Max(speed, 12f);
            float power = speed / 18f;
            var d = ParticleFx.WindDirection * (22f * power);
            var vel = _rain.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(d.x - 1.5f, d.x + 1.5f);
            vel.z = new ParticleSystem.MinMaxCurve(d.z - 1.5f, d.z + 1.5f);
        }

        void UpdateSounds()
        {
            var a = VcoAudio.Ensure();
            int rain = _profile != null ? _profile.RainLevel : 0;
            string rainId = rain <= 0 ? null : rain <= 4 ? "SE2003" : rain <= 8 ? "SE2004" : "SE2005";
            int wind = Mathf.RoundToInt(Mathf.Clamp(_wind, 0f, 4f) * 3f); // server WindLevel 0..4 -> WeatherSound 0..12
            if (_profile != null && _profile.Storm) wind = Mathf.Max(wind, 10);
            bool windLoops = _profile != null && _profile.Storm && !_profile.NoWeather;
            string windId = !windLoops ? null : wind >= 10 ? "SE2007" : wind >= 7 ? "SE2006" : null;
            if (rainId != _rainId) { a.StopLoop(_rainLoop); _rainLoop = rainId != null ? a.PlayLoop(rainId) : null; _rainId = rainId; }
            if (windId != _windId) { a.StopLoop(_windLoop); _windLoop = windId != null ? a.PlayLoop(windId) : null; _windId = windId; }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (_rain != null && cam != null)
                _rain.transform.position = cam.transform.position + Vector3.up * 14f + cam.transform.forward * 6f;
            if (Time.time >= _nextBolt) Bolt();
            DrawBolt();
            TiltRain();
            if (_flash != null && _flash.color.a > 0f)
            {
                var c = _flash.color;
                c.a = Mathf.MoveTowards(c.a, 0f, Time.deltaTime * 2.2f);
                _flash.color = c;
                if (c.a <= 0f) _flashRoot.SetActive(false);
            }
        }

        // ---- lightning bolt sprite (Storm LIGHTNING: flicker by a time bitmask, then fade 0.01 per ms; the flash
        // power drops 0.31 for each of three rays to the bolt's top / middle / foot that the land hides) ----
        Mesh _boltMesh; Material _boltMat; Vector3 _boltPos; float _boltTime, _boltAlpha, _boltSize; uint _boltMask; bool _boltOn;

        float StartBoltSprite()
        {
            var cam = Camera.main;
            if (cam == null) return 1f;
            if (_boltMat == null)
            {
                string tex = Rendering.VcoAssets.Instance.Locator.FindTexture("WEATHER\\lightning\\lighting" + Random.Range(0, 2) + ".tga");
                if (tex == null) return 1f;
                _boltMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "lightning" };
                _boltMat.SetTexture("_BaseMap", Rendering.VcoAssets.Instance.Texture(tex));
                _boltMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                _boltMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                _boltMat.SetFloat("_LumAlpha", 1f);
            }
            float dist = Mathf.Min(1500f, cam.farClipPlane * 0.8f);
            var dir = Quaternion.Euler(0, Random.Range(-50f, 50f), 0) * Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            _boltSize = dist * 0.25f;
            _boltPos = cam.transform.position + dir * dist + Vector3.up * _boltSize * 0.6f;
            if (MapView)
            {
                // a point of the sea inside the upper part of the view; the bolt stands on it, a third of the camera's height tall
                var ray = cam.ViewportPointToRay(new Vector3(Random.Range(0.15f, 0.85f), Random.Range(0.45f, 0.85f), 0f));
                float sea = OceanWaves.SeaLevel;
                if (ray.direction.y < -0.05f)
                {
                    var hit = ray.origin + ray.direction * ((sea - ray.origin.y) / ray.direction.y);
                    _boltSize = Mathf.Max(4f, (cam.transform.position.y - sea) * 0.35f);
                    _boltPos = hit + Vector3.up * _boltSize;
                }
            }
            _steady = false;
            _boltTime = Random.Range(0.3f, 0.8f);
            _boltMask = (uint)Random.Range(0x20, 0x80);
            _boltAlpha = 1f;
            _boltOn = true;
            float power = 1f;
            foreach (float k in new[] { 0.9f, 0f, -0.9f })
            {
                var target = _boltPos + Vector3.up * _boltSize * k;
                var to = target - cam.transform.position;
                // Storm traces the sun_trace layer (islands, town walls) only: the camera's solid set
                if (CameraRig.CameraPatches.Blocks(cam.transform.position, to.normalized, to.magnitude)) power -= 0.31f;
            }
            return Mathf.Max(0.07f, power);
        }

        bool _steady;

        /// <summary>The bolt of a city's thunderstorm: where the stroke is, the same direction for every player. It stands and
        /// fades without the flicker of the sea storm's.</summary>
        internal void CityBolt(float bearing, float metres)
        {
            StartBoltSprite();
            var cam = Camera.main;
            if (_boltMat == null || cam == null) return;
            float dist = Mathf.Min(metres, cam.farClipPlane * 0.8f);
            _boltSize = dist * Mathf.Lerp(0.42f, 0.2f, metres / 4500f);
            _boltPos = cam.transform.position + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * dist + Vector3.up * _boltSize * 0.7f;
            _steady = true;
            _boltTime = 0.12f;
            _boltAlpha = 1f;
            _boltOn = true;
        }

        void DrawBolt()
        {
            if (!_boltOn || _boltMat == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            float dt = Time.deltaTime;
            if (_boltTime > 0f)
            {
                _boltAlpha = _steady || (((uint)(_boltTime * 1000f)) & _boltMask) != 0 ? 1f : 0f;
                _boltTime -= dt;
                if (_boltTime <= 0f) _boltAlpha = 1f;
            }
            else
            {
                _boltAlpha -= dt * (_steady ? 3.5f : 10f);
                if (_boltAlpha <= 0f) { _boltOn = false; return; }
            }
            if (_boltMesh == null)
            {
                _boltMesh = new Mesh { name = "lightning" };
                _boltMesh.vertices = new Vector3[4];
                _boltMesh.uv = new[] { new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1) };
                _boltMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            }
            Vector3 r = cam.transform.right * _boltSize * 0.5f, u = Vector3.up * _boltSize;
            _boltMesh.vertices = new[] { _boltPos - r + u, _boltPos - r - u, _boltPos + r - u, _boltPos + r + u };
            var c = new Color(_boltAlpha, _boltAlpha, _boltAlpha, 1f);
            _boltMesh.colors = new[] { c, c, c, c };
            _boltMesh.RecalculateBounds();
            Graphics.DrawMesh(_boltMesh, Matrix4x4.identity, _boltMat, 0, cam, 0, null, false, false, false);
        }

        /// <summary>One lightning flash, thunder after it (WeatherSound.ini Thunder entries).</summary>
        public void Bolt()
        {
            Bolts++;
            _nextBolt = _profile != null && _profile.Storm ? Time.time + Random.Range(8f, 25f) : float.MaxValue;
            if (_flash == null)
            {
                var go = new GameObject("LightningFlash", typeof(Canvas));
                go.transform.SetParent(transform, false);
                _flashRoot = go;
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = -50; // under the game UI canvases
                var img = new GameObject("flash", typeof(RectTransform), typeof(Image));
                img.transform.SetParent(go.transform, false);
                var rt = (RectTransform)img.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                _flash = img.GetComponent<Image>();
                _flash.raycastTarget = false;
            }
            // SET DISPLAY "Lightning flashes: No" (light-sensitive players): thunder only
            if (Core.ClientConfig.Current.LightningFlashes)
            {
                _flashRoot.SetActive(true);
                float power = StartBoltSprite();
                _flash.color = new Color(0.85f, 0.9f, 1f, 0.55f * power);
            }
            string[] thunder = { "SE2008", "SE2009", "SE2010", "SE2011" };
            StartCoroutine(Thunder(thunder[Random.Range(0, thunder.Length)], Random.Range(0.4f, 1.8f)));
        }

        System.Collections.IEnumerator Thunder(string id, float delay)
        {
            yield return new WaitForSeconds(delay);
            VcoAudio.Ensure().Play(id);
        }

        void OnDestroy()
        {
            if (VcoAudio.Instance != null) { VcoAudio.Instance.StopLoop(_rainLoop); VcoAudio.Instance.StopLoop(_windLoop); }
        }
    }
}

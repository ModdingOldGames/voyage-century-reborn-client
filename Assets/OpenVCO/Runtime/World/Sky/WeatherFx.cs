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
        ParticleSystem.Particle[] _drops;
        Vector3 _box, _dropsAt;
        float _nextDrops, _dropsYaw;
        Color _dropColor;
        bool _rainEnds;
        Image _flash;
        GameObject _flashRoot;
        AudioSource _rainLoop, _windLoop;
        string _rainId, _windId;
        WeatherProfile _profile;
        float _wind;
        float _nextBolt = float.MaxValue;
        /// <summary>The world map's high camera: bolts strike the sea inside the view, not on the horizon.</summary>
        public bool MapView;
        /// <summary>A storm sounds here: lightning, rain and wind of the sea.</summary>
        public bool StormAtSea => _profile != null && _profile.Storm && !_profile.NoWeather;
        public bool Raining => _rain != null && _rain.isPlaying;
        public int Bolts { get; private set; }

        public void Apply(WeatherProfile p, float windLevel)
        {
            _profile = p;
            _wind = windLevel;
            // the world map's high camera sees the camera-box drops as a few huge bars: WorldMapStorm draws its rain there
            if (p.Rain && !MapView) StartRain(p); else _rainEnds = true;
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
                main.startLifetime = DropLife;
                main.startSpeed = 0f;
                main.startSize = 0.035f;
                main.maxParticles = MaxDrops;
                main.playOnAwake = false;
                var em = _rain.emission;
                em.enabled = false; // Drops() keeps the number itself
                var vel = _rain.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
                vel.y = new ParticleSystem.MinMaxCurve(-24f, -20f);
                vel.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.02f;
                r.maxParticleSize = 0.003f; // a drop right before the lens stays a streak, not a bar across the picture
                _rainMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "rain" };
                _rainMat.SetTexture("_BaseMap", Texture2D.whiteTexture);
                r.sharedMaterial = _rainMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // RainColor is the D3D vertex colour of additive-ish streaks (0x3F3F3F): show it as a pale translucent grey
            _dropColor = Color.Lerp(p.RainColor, new Color(0.8f, 0.84f, 0.9f), 0.6f);
            _dropColor.a = (p.Storm ? 0.55f : 0.4f) * RainStrength;
            _rain.GetComponent<ParticleSystemRenderer>().lengthScale = 1.2f + p.RainLength * 2.5f;
            _rainEnds = false;
            if (!_rain.isPlaying) _rain.Play();
        }

        const int MaxDrops = 5000;
        const float DropLife = 1e5f;
        /// <summary>
        /// How much of the client's storm rain falls [estimate]: with all of it, and a second set before the ship, the rain hid
        /// the picture (Lorântes on 0.2.0). About half the drops, and paler ones; thunder, sound, waves and sway are the storm's
        /// as before (WeatherProfile.RainDrops, which picks the sound too, stays). QA: AgentBridge "weather rain".
        /// </summary>
        public static float RainNumber = 0.55f, RainStrength = 0.75f;

        /// <summary>QA (AgentBridge "weather rain &lt;number&gt; &lt;strength&gt;"): 1 1 with "weather deck 1 1 1" is the rain of 0.2.0.</summary>
        public void SetRain(float number, float strength)
        {
            RainNumber = number; RainStrength = strength;
            if (Raining && _profile != null && _profile.Rain && !_rainEnds) StartRain(_profile);
        }

        /// <summary>
        /// NumDrops is the live drop count of the client's camera box, so the same drops fall all the time in a box that
        /// travels with the camera: one that leaves it comes in again on the other side. (Emitting them at a rate made waves
        /// with gaps between them: the pool ran full, and a turning camera left the rain behind.) When the rain ends, each
        /// drop falls out of the box once more and is gone.
        /// </summary>
        void Drops(Camera cam)
        {
            if (_rain == null || !_rain.isPlaying) return;
            // from the sea camera's height the drops fall in a wide box well before the lens: close by they are a few thick bars
            var t = cam.transform;
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 17f, t.position.y - OceanWaves.SeaLevel));
            var box = Vector3.Lerp(new Vector3(36f, 24f, 36f), new Vector3(110f, 44f, 70f), high);
            var middle = t.position + t.forward * Mathf.Lerp(6f, 60f, high) + Vector3.up * Mathf.Lerp(2f, 0f, high);
            float yaw = t.eulerAngles.y;

            // ten times a second is enough while the camera holds still: the drops fall by themselves, and one that is
            // a metre or two outside the box is not seen there
            bool same = box == _box;
            if (same && Time.time < _nextDrops && Mathf.Abs(Mathf.DeltaAngle(yaw, _dropsYaw)) < 4f && (middle - _dropsAt).sqrMagnitude < 4f) return;
            _nextDrops = Time.time + 0.1f; _dropsYaw = yaw; _dropsAt = middle;

            int want = Mathf.RoundToInt(Mathf.Clamp(_profile.RainDrops * 2f, 500, MaxDrops) * RainNumber * Mathf.Clamp01(Core.ClientConfig.Current.FxParticles / 100f + 0.25f));
            if (_drops == null) _drops = new ParticleSystem.Particle[MaxDrops];
            int had = _rain.particleCount;
            if (!_rainEnds && had < want) _rain.Emit(want - had);
            int n = _rain.GetParticles(_drops);
            if (!_rainEnds) n = Mathf.Min(n, want);
            // a box that grows or shrinks takes its drops along
            var grow = _box.x > 0f ? new Vector3(box.x / _box.x, box.y / _box.y, box.z / _box.z) : Vector3.one;
            _box = box;
            float sin = Mathf.Sin(yaw * Mathf.Deg2Rad), cos = Mathf.Cos(yaw * Mathf.Deg2Rad);
            float hx = 0.5f * box.x, hy = 0.5f * box.y, hz = 0.5f * box.z;
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                float x, y, z;
                if (i >= had) { x = Random.Range(-hx, hx); y = Random.Range(-hy, hy); z = Random.Range(-hz, hz); }
                else
                {
                    var p = _drops[i].position;
                    float dx = p.x - middle.x, dz = p.z - middle.z;
                    x = (dx * cos - dz * sin) * grow.x;
                    y = (p.y - middle.y) * grow.y;
                    z = (dx * sin + dz * cos) * grow.z;
                    bool inside = x >= -hx && x <= hx && y >= -hy && y <= hy && z >= -hz && z <= hz;
                    if (inside && same) { if (kept != i) _drops[kept] = _drops[i]; kept++; continue; }
                    if (_rainEnds && y < -hy) continue;
                    if (y < -hy || y > hy) { x = Random.Range(-hx, hx); z = Random.Range(-hz, hz); }
                    x = Mathf.Repeat(x + hx, box.x) - hx;
                    y = Mathf.Repeat(y + hy, box.y) - hy;
                    z = Mathf.Repeat(z + hz, box.z) - hz;
                }
                if (kept != i) _drops[kept] = _drops[i];
                _drops[kept].position = new Vector3(middle.x + x * cos + z * sin, middle.y + y, middle.z - x * sin + z * cos);
                _drops[kept].startColor = _dropColor;
                _drops[kept].remainingLifetime = DropLife;
                kept++;
            }
            _rain.SetParticles(_drops, kept);
            if (_rainEnds && kept == 0) { _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); _box = Vector3.zero; }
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

        // ---- the rain before the ship ---------------------------------------------------------------------------------------

        /// <summary>Drops between the sea camera and the ship at full particles; one in fifteen or so is in view.</summary>
        const int DeckDrops = 8000, DeckSplashes = 700;
        /// <summary>The box they fall in (DeckBox in Shaders/VcoRain.shader).</summary>
        static readonly Vector3 DeckBox = new Vector3(40f, 32f, 40f);
        /// <summary>QA (AgentBridge "weather deck 0|1"): the rain before the ship.</summary>
        public static bool DeckRainOn = true;
        /// <summary>Fewest drops right before the ship, where they hide her: a third of what fell there in 0.2.0 [estimate]. QA:
        /// "weather deck 1 [strength] [number]".</summary>
        public static float DeckStrength = 1f, DeckNumber = 0.35f;
        Mesh _deckDrops, _deckSplashes;
        Material _deckMat, _deckSplashMat;
        Vector3 _deckFallen;
        float _deckShare;
        public int DeckDrawn { get; private set; }

        /// <summary>
        /// From the sea camera's usual height the drops of <see cref="Drops"/> fall 25 m and more before the lens, behind the
        /// ship: against deck and sails there was no rain. A second set falls between the camera and the ship and shows only
        /// where the ship stands close behind it (the depth buffer tells), so the rain over the sea stays as it is. Deck
        /// splashes with SET DISPLAY "Weather effects: detailed".
        /// </summary>
        void DeckRain(Camera cam)
        {
            DeckDrawn = 0;
            bool falls = _rain != null && _rain.isPlaying && !_rainEnds && _profile != null && !MapView;
            float full = Mathf.Clamp01(Core.ClientConfig.Current.FxParticles / 100f + 0.25f);
            _deckShare = Mathf.MoveTowards(_deckShare, falls ? full * Mathf.Clamp01(_profile.RainDrops * 2f / MaxDrops) : 0f, Time.deltaTime * 0.6f);
            var env = SceneEnvironment.Instance;
            if (_deckShare <= 0f || !DeckRainOn || env == null || !env.SeaScene) return;
            var t = cam.transform;
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 17f, t.position.y - OceanWaves.SeaLevel));
            if (high <= 0.01f) return; // from low down the drops of Drops fall round the camera and before the ship
            if (_deckMat == null)
            {
                var shader = Shader.Find("OpenVCO/Rain");
                if (shader == null) return;
                _deckMat = new Material(shader) { name = "deck rain" };
                _deckSplashMat = new Material(shader) { name = "deck splashes" };
                _deckMat.SetFloat("_Deck", 1f);
                _deckSplashMat.SetFloat("_Deck", 1f);
                _deckSplashMat.SetFloat("_Splash", 1f);
                _deckDrops = CityWeatherFx.Quads("deck rain", DeckDrops);
                _deckSplashes = CityWeatherFx.Quads("deck splashes", DeckSplashes);
            }
            // as fast and as slanting as the other drops (StartRain, TiltRain)
            float wind = Mathf.Clamp(_wind, 0f, 4f) * 3f;
            if (_profile != null && _profile.Storm) wind = Mathf.Max(wind, 12f);
            var speed = ParticleFx.WindDirection * (22f * wind / 18f) + Vector3.down * 22f;
            _deckFallen += speed * Time.deltaTime;
            for (int i = 0; i < 3; i++) _deckFallen[i] = Mathf.Repeat(_deckFallen[i], DeckBox[i]);
            var colour = _dropColor.linear;
            colour.a = _dropColor.a * high;
            colour.a = Mathf.Clamp01(colour.a * DeckStrength);
            var client = Net.NetSession.Instance != null ? Net.NetSession.Instance.Client : null;
            var self = client != null && client.World.Self != null && OpenVCO.Game.WorldController.Instance != null ? OpenVCO.Game.WorldController.Instance.ViewOf(client.World.Self.Id) : null;
            // the further the ship, the more of the other drops fall before it: together as much rain as over the sea
            float away = self != null ? Vector3.Dot(self.transform.position - t.position, t.forward) : 48f;
            float share = _deckShare * Mathf.Clamp01(Mathf.Lerp(1f, 0.28f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(28f, 55f, away))) * DeckNumber);
            var way = speed.normalized;
            var middle = t.position + t.forward * 16f;
            _deckMat.SetVector("_DeckColor", colour);
            _deckMat.SetVector("_DeckFall", new Vector4(_deckFallen.x, _deckFallen.y, _deckFallen.z, share));
            _deckMat.SetVector("_DeckWay", new Vector4(way.x, way.y, way.z, OceanWaves.SeaLevel));
            _deckMat.SetVector("_DeckMiddle", middle);
            Graphics.DrawMesh(_deckDrops, Matrix4x4.identity, _deckMat, 0, cam, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
            DeckDrawn = Mathf.RoundToInt(share * DeckDrops);

            if (Core.ClientConfig.Current.WeatherEffects < 2) return;
            var ship = self != null && self.Ship != null && !self.Ship.Sinking ? self.Ship.Model : null;
            if (ship == null) return;
            float half = 0.5f * (ship.WaterStem - ship.WaterStern);
            if (half < 1f) half = 0.5f * ship.Length;
            _deckSplashMat.SetVector("_DeckColor", colour);
            _deckSplashMat.SetVector("_DeckFall", new Vector4(0f, 0f, 0f, _deckShare * Mathf.Clamp01(RainNumber)));
            _deckSplashMat.SetVector("_DeckWay", new Vector4(way.x, way.y, way.z, OceanWaves.SeaLevel));
            // no deck is higher over the water than a third of the hull's length; the sails above it catch no splashes
            _deckSplashMat.SetVector("_DeckHull", new Vector4(ship.Beam * 0.5f, half, Mathf.Clamp(half * 0.65f, 3f, 14f), Mathf.Repeat(Time.time, 600f)));
            var place = ship.transform.localToWorldMatrix * Matrix4x4.Translate(new Vector3(0f, 0f, ship.WaterStern + half));
            _deckSplashMat.SetVector("_DeckShipX", place.GetRow(0));
            _deckSplashMat.SetVector("_DeckShipY", place.GetRow(1));
            _deckSplashMat.SetVector("_DeckShipZ", place.GetRow(2));
            Graphics.DrawMesh(_deckSplashes, Matrix4x4.identity, _deckSplashMat, 0, cam, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }

        public string DescribeRain() => $"storm rain {(Raining ? _rain.particleCount : 0)} drops, before the ship {DeckDrawn} ({(DeckRainOn ? "on" : "off")})";

        void UpdateSounds()
        {
            var a = VcoAudio.Ensure();
            int rain = _profile != null ? _profile.RainLevel : 0;
            string rainId = rain <= 0 ? null : rain <= 4 ? "SE2003" : rain <= 8 ? "SE2004" : "SE2005";
            int wind = Mathf.RoundToInt(Mathf.Clamp(_wind, 0f, 4f) * 3f); // server WindLevel 0..4 -> WeatherSound 0..12
            if (_profile != null && _profile.Storm) wind = Mathf.Max(wind, 10);
            bool windLoops = _profile != null && _profile.Storm && !_profile.NoWeather;
            string windId = !windLoops ? null : wind >= 10 ? "SE2007" : wind >= 7 ? "SE2006" : null;
            if (rainId != _rainId) { a.StopLoop(_rainLoop); _rainLoop = rainId != null ? a.PlayLoop(rainId, null, null, StormMix.Weather) : null; _rainId = rainId; }
            if (windId != _windId) { a.StopLoop(_windLoop); _windLoop = windId != null ? a.PlayLoop(windId, null, null, StormMix.Weather) : null; _windId = windId; }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) Drops(cam);
            if (Time.time >= _nextBolt) Bolt();
            DrawBolt();
            TiltRain();
            if (cam != null) DeckRain(cam);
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
            VcoAudio.Ensure().Play(id, null, null, StormMix.Thunder);
        }

        void OnDestroy()
        {
            foreach (var o in new Object[] { _deckDrops, _deckSplashes, _deckMat, _deckSplashMat }) if (o != null) Destroy(o);
            if (VcoAudio.Instance != null) { VcoAudio.Instance.StopLoop(_rainLoop); VcoAudio.Instance.StopLoop(_windLoop); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Scenes;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Applies the scene's weather to Unity: sky box, linear fog (fog.ini), sun light and the time-of-day tint for
    /// unbaked geometry, and the ocean (in scenes flagged SEA and the open ocean). Re-applies when the server's scene
    /// properties (Hour, WeatherType, WindLevel) change. A local hour override is available for previews (F7).
    /// </summary>
    public sealed class SceneEnvironment : MonoBehaviour
    {
        public static SceneEnvironment Instance { get; private set; }
        /// <summary>The bound world scene has water (the ocean belongs to it, not to the login stage).</summary>
        public bool SeaScene { get; private set; }

        SceneDefinition _scene;
        int _sceneId;
        SkyDome _sky;
        bool _ownRoom;
        /// <summary>An outdoor map of an overland expedition: its light is painted for one hour, at which the clock stands still.</summary>
        OpenVCO.Formats.Trails.TrailFile _trail;
        /// <summary>The two lower floors of the Crete maze, all dark walls: the far end of a corridor fades into the dark, not into the
        /// grey haze of the day outside. Their fog has this share of the light the scene gives itself (AMBIENT). The third floor
        /// and the Pyramid Passage have lighter walls and keep the haze [OpenVCO, owner 2026-12-26; docs/client-values.csv].</summary>
        const float DarkFloorFog = 0.12f;
        static bool DarkFloor(int sceneId) => sceneId == 1505005 || sceneId == 1505006;
        Color? _darkFog;
        Light _sun;
        int _hour = -1, _weather = -1;
        float _wind = -1;
        bool _stormCell;
        /// <summary>The server says the ship is in a sea storm: WeatherType 5 with a gale (WindLevel 12, the top of the 0.70
        /// 0-12 scale, 4 on the visual one; emulator StormRules): rain, lightning, thunder and the storm sea.</summary>
        public bool StormCell => _stormCell;
        public int? HourOverride;
        int _lastKnownWeather = 3;
        /// <summary>Local weather preview (WeatherType 3 sunny, 4 cloudy, 5 heavy cloud / storm); null = the server's.</summary>
        public int? WeatherOverride;
        public int Weather => _weather;
        public WeatherFx Fx => _fx;
        WeatherFx _fx;
        WorldMapStorm _mapStorm;
        public WorldMapStorm MapStorm => _mapStorm;
        SunGlow _sunGlow;
        /// <summary>QA: the sun glow state (AgentBridge "sun").</summary>
        public string SunInfo => LightInfo + " | " + (_sunGlow != null ? _sunGlow.Describe() : "no sun glow");
        public WeatherProfile Profile { get; private set; }
        /// <summary>The bound scene is indoors or underground (WeatherProfile.IsIndoors): no weather, no seasonal snow.</summary>
        public bool Indoors => Profile != null && Profile.Indoors;
        public int Hour => _hour;
        /// <summary>The server's WindLevel and WeatherType as sent (the enhanced water uses them even when the faithful
        /// rendering ignores them).</summary>
        float _rawWind = 1f;
        int _rawWeather = 3;
        /// <summary>The server's WindLevel on the 0.70 0-12 scale (WeatherSound.ini levels, Login.ini WINDLEVEL 3; the server's
        /// wind model sends BBO's 5-9 at sea, 3 on land, 12 in a storm) as the 0..4 the water, sounds, rigging and grass were
        /// tuned on (1 = a breeze, 4 = a gale).</summary>
        public static float VisualWind(float level) => level / 3f;

        /// <summary>The wind that grass, flags and rigging show, on the 0..4 visual scale: the server's WindLevel, gustier in a
        /// town's rain and thunderstorms.</summary>
        public float RawWind => _cityShare > 0f ? Mathf.Max(_rawWind, 1f + 2f * CityWeather.Now.Wind) : _rawWind;
        int _waterLevelApplied = -1;

        /// <summary>Real seconds per game hour (the emulator's HourSeconds; the audit measured 60 s).</summary>
        public float HourSeconds = 60f;
        /// <summary>0 by day .. 1 at night, following the blended hour (glows, lanterns).</summary>
        public float Darkness { get; private set; }
        /// <summary>Fractional game hour (hour + progress towards the next one).</summary>
        public float HourF => _clock < 0 ? 12f : (float)_clock;
        WeatherProfile _next;
        float _nextBlend;
        /// <summary>The hour whose weather file section is Profile (the integer part of the smooth clock).</summary>
        int _profHour = -1;
        Color _bakedSun = Color.white;
        bool _bakedSet;
        Seagulls _gulls;

        /// <summary>Colour rule for baked scene geometry: the D3D8 client modulates texture and COL in gamma space with stage
        /// modulate2x (location/city.sha, island.sha), so every scene's baked product is computed that way.</summary>
        public static float GammaBaked = 1f, BakedGain = 2f;
        /// <summary>Unbaked geometry (actors, ships) x the time-of-day tint in gamma space, x this scale; 0 = linear.</summary>
        public static float GammaActors = 0f;

        public static void ApplyColourRule()
        {
            Shader.SetGlobalFloat("_VcoGammaBaked", GammaBaked);
            Shader.SetGlobalFloat("_VcoBakedGain", BakedGain);
            Shader.SetGlobalFloat("_VcoGammaActors", GammaActors);
        }

        public static SceneEnvironment Ensure()
        {
            if (Instance != null) return Instance;
            ApplyColourRule();
            var go = new GameObject("[OpenVCO Environment]");
            Instance = go.AddComponent<SceneEnvironment>();
            return Instance;
        }

        public static int SceneInt(IReadOnlyDictionary<string, object> props, string name, int fallback)
        {
            if (props == null || !props.TryGetValue(name, out object v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch (Exception) { return fallback; }
        }

        public static float SceneFloat(IReadOnlyDictionary<string, object> props, string name, float fallback)
        {
            if (props == null || !props.TryGetValue(name, out object v) || v == null) return fallback;
            try { return Convert.ToSingle(v, CultureInfo.InvariantCulture); } catch (Exception) { return fallback; }
        }

        /// <summary>Binds the environment to a scene; the first Apply happens on the next Tick.</summary>
        public void SetScene(int sceneId, SceneDefinition scene)
        {
            _sceneId = sceneId;
            _scene = scene;
            _hour = -1;
            _bakedSet = false;
            _actorTarget = null;
            _overcast = _overcastNext = null;
            _offshore = scene != null && scene.IsSea && scene.IsIsland && !scene.IsCity;
            if (sceneId != 0 && scene != null)
                CityWeather.SceneChanged(sceneId, WeatherProfile.IsIndoors(scene, sceneId), sceneId / 1000 == 1000 || _offshore);
            if (_sky == null) _sky = SkyDome.Create(transform);
            // a room of our own carries its light in its colours; a sky only if it is open above
            _trail = Rooms.TrailLibrary.Of(sceneId);
            _ownRoom = _trail == null && OpenVCO.Formats.Scenes.RoomFile.IsRoom(sceneId);
            _darkFog = null;
            if (scene != null && DarkFloor(sceneId))
            {
                Color dark = VcoIni.Rgb(scene.Header, "AMBIENT", Color.black) * DarkFloorFog;
                dark.a = 1f;
                _darkFog = dark;
            }
            _sky.gameObject.SetActive(!_ownRoom || Rooms.RoomLibrary.Of(sceneId)?.Sky == true);
            bool sea = scene != null && (scene.IsSea || sceneId / 1000 == 1000);
            SeaScene = sea;
            OceanWaves.SeaLevel = SeaLevelFor(sceneId, scene);
            if (sea) Ocean.Ensure();
            else if (Ocean.Instance != null) Destroy(Ocean.Instance.gameObject);
        }

        /// <summary>Called every frame with the server's scene properties and its weather for the city (null: none; readAt as
        /// WorldState.WeatherReadAt).</summary>
        public void Tick(IReadOnlyDictionary<string, object> props, IReadOnlyList<OpenVCO.Protocol.WeatherSpell> spells = null, double readAt = 0)
        {
            if (_scene == null) return;
            if (_trail != null) { var view = Rooms.TrailView.Current; spells = view != null && view.Trail.Scene == _sceneId ? view.Weather : null; readAt = 0; }
            CityWeather.Tick(WeatherOverride.HasValue ? null : spells, readAt, _sceneId);
            int hour = HourOverride ?? (_trail != null ? (int)_trail.Hour % 24 : (int?)null) ?? (_ownRoom && Rooms.RoomView.Current ? Rooms.RoomView.Current.FixedHour : null) ?? SceneInt(props, "Hour", 12);
            int weather = WeatherOverride ?? SceneInt(props, "WeatherType", 0);
            // a city with weather of its own: the WeatherType only repeats it for the original client; here the clouds are
            // drawn gradually over the sunny set (Overcast) and the harbour's waves stay as they are
            bool city = CityWeather.Active && !_offshore;
            if (city || _trail != null) weather = 3;
            // 1.21 knows WeatherType 3 sunny, 4 cloudy, 5 heavy cloud; any other value keeps the weather already loaded
            // (second audit section 19)
            if (weather >= 3 && weather <= 5) _lastKnownWeather = weather;
            weather = _lastKnownWeather;
            float wind = VisualWind(SceneFloat(props, "WindLevel", 3f));
            _rawWind = wind;
            _rawWeather = city ? 3 : WeatherOverride ?? SceneInt(props, "WeatherType", 0);
            bool stormCell = _rawWeather == 5 && wind >= 4f;
            // WindLevel only changes the sea HUD label (and the server's ship speed) in the original: the water does not
            // react outside a sea storm
            if (!stormCell) wind = 1f;
            if (stormCell != _stormCell) { _stormCell = stormCell; _hour = -1; }
            UpdateClock(hour);
            int profHour = ((int)Math.Floor(_clock)) % 24;
            if (hour == _hour && profHour == _profHour && weather == _weather && Mathf.Approximately(wind, _wind) && (_waterLevelApplied == WaterQuality.Level || !SeaScene))
            {
                // between hour changes the colours glide towards the next hour and the light follows the clock, every
                // frame (a 4 Hz blend stepped the sea's sun streak at dusk visibly)
                Blend();
                return;
            }
            _hour = hour; _profHour = profHour; _weather = weather; _wind = wind;
            Apply();
        }

        // ---- smooth game clock ---------------------------------------------------------------------------------------
        // The server only sends the integer Hour (emulator GameTime: hours since the epoch / Clock.HourSeconds). The clock
        // runs on between those ticks at the known rate (60 real seconds a game hour, 30 x 24 min = a 720 min month),
        // re-measured from consecutive hour ticks, and eases into a server correction instead of jumping: it never runs
        // backwards (a clock ahead of the server pauses), only a gap of more than two hours (hour preview, reconnect) snaps.
        double _clock = -1;
        int _srvHour = -1;
        float _srvAt, _srvPhase0;
        bool _srvStepSeen;
        /// <summary>Game hours over which a clock error is worked off (0.15 h = 9 real seconds at 60 s an hour).</summary>
        public static float ClockEase = 0.15f;

        void UpdateClock(int hour)
        {
            if (_trail != null && !HourOverride.HasValue) { _clock = _trail.Hour; _srvHour = -1; return; }
            float now = Time.time;
            if (hour != _srvHour)
            {
                bool step = _srvHour >= 0 && hour == (_srvHour + 1) % 24;
                if (step && _srvStepSeen)
                {
                    float iv = now - _srvAt;
                    if (iv > 0.5f && iv < 900f)
                        HourSeconds = iv > HourSeconds * 1.5f || iv < HourSeconds / 1.5f ? iv : Mathf.Lerp(HourSeconds, iv, 0.5f);
                }
                // an hour tick means the hour has just begun; the first hour seen is somewhere in its hour: take its middle
                _srvPhase0 = step ? 0f : 0.5f;
                _srvStepSeen |= step;
                _srvHour = hour;
                _srvAt = now;
            }
            double est = hour + Mathf.Clamp((now - _srvAt) / Mathf.Max(0.5f, HourSeconds) + _srvPhase0, 0f, 0.999f);
            if (_clock < 0) { _clock = est; return; }
            double err = est - _clock;
            err -= 24.0 * Math.Floor((err + 12.0) / 24.0);
            if (Math.Abs(err) > 2.0) { _clock = est; return; }
            double rate = Math.Max(0.0, Math.Min(4.0, 1.0 + err / ClockEase));
            _clock += Time.deltaTime / Mathf.Max(0.5f, HourSeconds) * rate;
            _clock -= 24.0 * Math.Floor(_clock / 24.0);
        }

        float BlendT => _clock < 0 ? 0f : Mathf.Clamp01((float)(_clock - Math.Floor(_clock)));

        void Blend()
        {
            if (Profile == null || _next == null) return;
            ApplyHour(WeatherHour.Lerp(Profile.Hour, _next.Hour, BlendT), false);
        }

        static float NightOf(float hourF)
        {
            // full night 21:00..04:00, dusk 18..21, dawn 04..06
            float h = ((hourF % 24f) + 24f) % 24f;
            if (h >= 21f || h < 4f) return 1f;
            if (h >= 18f) return Mathf.SmoothStep(0f, 1f, (h - 18f) / 3f);
            if (h < 6f) return Mathf.SmoothStep(1f, 0f, (h - 4f) / 2f);
            return 0f;
        }

        // ---- the city weather over the hour's sky and light ------------------------------------------------------------

        bool _offshore;
        /// <summary>The heavy cloud set (WeatherType 5) of this hour and the next: the colours the city's clouds lead to.</summary>
        WeatherHour _overcast, _overcastNext;
        float _cityShare;

        /// <summary>The hour under the city's clouds, rain and mist; also how much of the scene's light is left (dim) and how
        /// far the sky is covered.</summary>
        WeatherHour Overcast(WeatherHour w, out float cover, out float mist, out float dim)
        {
            cover = mist = 0f;
            dim = 1f;
            _cityShare = CityWeather.Active && Profile != null && !Profile.Rain ? 1f : 0f;
            if (_cityShare <= 0f || Profile.Indoors) return w;
            var now = CityWeather.Now;
            cover = Mathf.SmoothStep(0f, 1f, now.Clouds);
            mist = _offshore ? 0f : now.Mist;
            if (cover <= 0.001f && mist <= 0.001f) return w;
            float night = NightOf(HourF);
            var o = _overcast != null && _overcastNext != null ? WeatherHour.Lerp(_overcast, _overcastNext, BlendT) : w;
            w = WeatherHour.Lerp(w, w, 0f);
            w.SkyColor = Color.Lerp(w.SkyColor, o.SkyColor, cover);
            w.FogColor = Color.Lerp(w.FogColor, o.FogColor, cover * 0.85f);
            w.WaterColor = Color.Lerp(w.WaterColor, o.WaterColor, cover * 0.6f);
            // no sun: its colour goes grey and weak (the glint on the water, the hue of the key light)
            float sun = Lum(w.SunColor) * 0.45f;
            w.SunColor = Color.Lerp(w.SunColor, new Color(sun, sun, sun * 1.04f, 1f), cover);
            var haze = Color.Lerp(new Color(0.78f, 0.81f, 0.83f), new Color(0.13f, 0.15f, 0.19f), night);
            w.FogColor = Color.Lerp(w.FogColor, haze, mist * 0.85f);
            // darker under rain clouds, but never so dark that signs and faces get lost; at night the clouds take little
            dim = 1f - Mathf.Lerp(0.13f * cover + 0.15f * Mathf.Clamp01(now.Rain * 1.2f), 0.07f * cover, night);
            return w;
        }

        void Apply()
        {
            if (_profHour < 0) _profHour = _hour;
            Profile = WeatherProfile.For(_scene, _sceneId, _profHour, _weather, _stormCell);
            var noon = WeatherProfile.For(_scene, _sceneId, 12, _weather, _stormCell).Hour;
            _noonTint = Color.Lerp(noon.SceneSunColor, Color.white, 0.35f + 0.3f * Mathf.Clamp01(noon.SceneAmbient));
            _next = WeatherProfile.For(_scene, _sceneId, (_profHour + 1) % 24, _weather, _stormCell);
            if (!Profile.Indoors)
            {
                _overcast = WeatherProfile.For(_scene, _sceneId, _profHour, 5).Hour;
                _overcastNext = WeatherProfile.For(_scene, _sceneId, (_profHour + 1) % 24, 5).Hour;
            }
            else _overcast = _overcastNext = null;
            if (!_bakedSet) { _bakedSun = Profile.Hour.SceneSunColor; _bakedSet = true; }
            ApplyHour(WeatherHour.Lerp(Profile.Hour, _next.Hour, BlendT), true);
            if (_gulls == null) _gulls = Seagulls.Create(transform);
            _gulls.Active = Profile.HasSea && !Profile.Rain;
            if (_fx == null) _fx = gameObject.AddComponent<WeatherFx>();
            // the world map (1000xxx) looks down from high above: WeatherFx puts its bolt inside the view there, and
            // WorldMapStorm draws the storm over the miniature sea (rain streaks, cloud shadows, the dark cloud edge)
            _fx.MapView = _sceneId / 1000 == 1000;
            _fx.Apply(Profile, _wind);
            CityWeatherFx.Ensure(gameObject);
            if (_mapStorm == null) _mapStorm = gameObject.AddComponent<WorldMapStorm>();
            _mapStorm.Active = _fx.MapView && Profile.Storm;
            // Weather.dll sun glow / flares / overflow from the scene WEATHERINI's [WeatherType] section
            if (_sunGlow == null) _sunGlow = gameObject.AddComponent<SunGlow>();
            _sunGlow.Load(_scene.WeatherIni, _weather);
            Debug.Log($"[OpenVCO] environment scene {_sceneId}: hour {_hour} weather {_weather} wind {_wind:0.#} region {Profile.Region}/{Profile.WeatherFile} sky {Profile.Hour.SkyNumber} fog {Profile.FogType} {RenderSettings.fogStartDistance:0}-{RenderSettings.fogEndDistance:0} COL {Profile.ColIndex} sea {Profile.HasSea}");
        }

        void ApplyHour(WeatherHour w, bool full)
        {
            // the world map's storm rises and passes over a few seconds, sky and light with it (also after the server has ended it)
            bool map = _sceneId / 1000 == 1000;
            float storm = map && _mapStorm != null ? Mathf.SmoothStep(0f, 1f, _mapStorm.Level) : 0f;
            if (storm > 0f && _overcast != null && _overcastNext != null)
            {
                var o = WeatherHour.Lerp(_overcast, _overcastNext, BlendT);
                w = WeatherHour.Lerp(w, w, 0f);
                w.SkyColor = Color.Lerp(w.SkyColor, o.SkyColor, storm);
                w.FogColor = Color.Lerp(w.FogColor, o.FogColor, storm);
                w.SunColor = Color.Lerp(w.SunColor, Color.white * (Lum(w.SunColor) * 0.45f), storm);
            }
            if (Profile != null && (Profile.Rain || storm > 0f))
            {
                // overcast: the rain sky and fog go grey (the hcloudy hour files are only slightly duller than sunny ones)
                float g = map ? 0.7f * storm : Profile.Storm ? 0.7f : 0.5f;
                w = WeatherHour.Lerp(w, w, 0f);
                Color Grey(Color c, float dim) { float l = Lum(c) * dim; return Color.Lerp(c, new Color(l, l, l * 1.05f, c.a), g); }
                w.SkyColor = Grey(w.SkyColor, 0.8f); w.FogColor = Grey(w.FogColor, 0.75f); w.SunColor = Grey(w.SunColor, 0.7f);
                w.WaterColor = Grey(w.WaterColor, 0.85f);
            }
            w = Overcast(w, out float cover, out float mist, out float dim);
            float flash = _cityShare > 0f ? CityWeatherFx.Flash : 0f;
            Darkness = NightOf(HourF);
            // Sunset / sunrise horizon: the weather files' dusk FogColor (90,70,50) is a dark brown, but the 0.70 captures
            // show the horizon over the sea a flat orange (Athens / Lisbon / Istanbul Port at 18:00: (198,124,67) at the top
            // of the frame) and the sea reflecting it. The low sun's colour is mixed into the horizon colour (sky fade, sea
            // fog, the water's sky reflection, the clear colour) by how low and how warm the sun is.
            w = WithHorizonGlow(w, Darkness);
            // the light's direction follows the sun's / moon's arc (see Arc), not the weather file's hourly angles; the
            // colours stay the files' (the horizon glow above was taken from them)
            Vector3 body = LightBody(HourF, out _);
            w.SunAzimuth = Mathf.Atan2(body.z, body.x);
            w.SunHeight = Mathf.Asin(Mathf.Clamp(body.y, -1f, 1f));
            // the hour's sky picture dissolves into the next hour's over the hour (the 0.70 client swapped it at once; the
            // swap showed on the sky and in the sea's reflection of it)
            if (Profile != null && _next != null) _sky.Apply(w, Profile.Hour.SkyNumber, _next.Hour.SkyNumber, BlendT);
            else _sky.Apply(w);
            _sky.Overcast(Mathf.Max(cover, storm), Darkness, mist);
            if (flash > 0f && !Profile.Indoors)
            {
                // lightning lights the clouds from within
                var lit = Color.Lerp(Color.white, w.SkyColor, 0.5f) * (1.05f + flash * Mathf.Lerp(0.5f, 2.6f, Darkness));
                Shader.SetGlobalColor("_VcoSkyTint", lit);
            }
            // alpha: how far clouds take the sun off the baked scene by day (VcoCloudShade)
            var wetSky = Color.Lerp(w.FogColor, w.SkyColor * Mathf.Lerp(0.8f, 0.18f, Darkness), 0.4f) * Brightness + Color.white * (flash * 0.25f);
            wetSky.a = Profile != null && Profile.Indoors ? 0f : cover * (1f - Darkness);
            Shader.SetGlobalColor("_VcoWetSky", wetSky);
            if (_sunGlow != null) _sunGlow.Clear = (1f - cover) * (1f - mist) * (1f - storm);
            if (_sunGlow != null) { _sunGlow.ToSun = Arc(HourF, SunriseHour); _sunGlow.Night = Darkness; _sunGlow.Enabled = Profile == null || !Profile.Rain; _sunGlow.ApplyHour(w); }
            Shader.SetGlobalFloat("_VcoDarkness", Darkness);
            // baked geometry keeps the COL set of the hour it was loaded with: scale it by how far the scene sun moved since
            // (brightness only: per-channel ratios of the hourly sun colours tint the baked COL colours unnaturally)
            float k = Mathf.Clamp(Ratio(Lum(w.SceneSunColor), Lum(_bakedSun)), 0.55f, 1.35f);
            // under a roof the hour changes nothing: the light of the walls is painted, and the sun that moved is outside
            bool roofed = _ownRoom || Profile != null && Profile.Indoors;
            if (roofed) k = 1f;
            // rain and storms dim the scene (the cloudy/hcloudy hour files carry the grey skies)
            float wet = map ? Mathf.Lerp(1f, 0.72f, storm) : Profile != null && Profile.Rain ? (Profile.Storm ? 0.72f : 0.85f) : 1f;
            // clouds and rain of the city, and its lightning (indoors a glimmer through the windows)
            wet *= dim * (1f + flash * (Profile != null && Profile.Indoors ? 0.10f : Mathf.Lerp(0.22f, 0.9f, Darkness)));
            k *= wet * Brightness;
            // (alpha: the brightness alone, for the world map's sea floor, which darkens by itself: VcoSeaMap)
            var r = new Color(k, k, k, k);
            var falling = Vector3.one;
            if (map)
            {
                falling = MapDusk(out Vector3 onLand);
                r = new Color(k * onLand.x, k * onLand.y, k * onLand.z, k);
            }
            // the world map has no evening set of baked colours: the low sun warms its coasts a little [estimate]
            if (map && GlowShare > 0f) r = Color.Lerp(r, new Color(r.r, r.g * 0.84f, r.b * 0.66f, k), Glow / GlowShare);
            Shader.SetGlobalColor("_VcoBakedTint", r);
            Shader.SetGlobalFloat("_VcoBakedSet", 1f);

            Color fogColor = _darkFog ?? w.FogColor;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            // The client's fog distances are for its own camera; keep the near part of town clear.
            RenderSettings.fogStartDistance = Mathf.Max(40f, Profile.FogStart * 0.5f);
            RenderSettings.fogEndDistance = Mathf.Clamp(Profile.FogEnd, 400f, 6000f);
            if (Profile.FixedWeather && Profile.FogDensity > 0f)
            {
                // scenes with their own weather file (Seward, Hurricane Island ...) are fogged by its exponential density
                RenderSettings.fogMode = FogMode.Exponential;
                float density = Hazy(Profile.FogDensity) * FogScale;
                RenderSettings.fogDensity = density;
                RenderSettings.fogEndDistance = Mathf.Clamp(4.6f / Mathf.Max(1e-4f, density), 150f, 6000f);
            }
            if (_trail != null)
            {
                // a small map: the hills round it stand in the haze, and nothing is behind them
                RenderSettings.fogStartDistance = _trail.Haze > 1f ? Mathf.Lerp(8f, 1f, _trail.Haze - 1f) : Mathf.Lerp(45f, 8f, _trail.Haze); // 1 to 2 is thick fog
                RenderSettings.fogEndDistance = _trail.Haze > 1f ? Mathf.Lerp(110f, 34f, _trail.Haze - 1f) : Mathf.Lerp(420f, 110f, _trail.Haze);
            }
            if (cover > 0f || mist > 0f)
            {
                // rain closes the view a little, mist more; the street round the player stays clear
                float rain = CityWeather.RainAmount;
                float start = Mathf.Lerp(RenderSettings.fogStartDistance, 25f, rain), end = RenderSettings.fogEndDistance;
                RenderSettings.fogStartDistance = Mathf.Lerp(start, 8f, mist);
                RenderSettings.fogEndDistance = Mathf.Lerp(end * Mathf.Lerp(1f, 0.72f, rain), Mathf.Min(end, 190f), mist);
            }
            // the sea surface fades into the fog colour with the weather file's FogSeaDensity (Ocean shader)
            Shader.SetGlobalFloat("_VcoSeaFogDensity", Hazy(Profile.SeaFogDensity) * SeaFogScale + 0.010f * mist);
            Shader.SetGlobalColor("_VcoSeaFogColor", w.FogColor);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = _ownRoom ? new Color(0.02f, 0.02f, 0.025f, 1f) : fogColor;
                cam.farClipPlane = Mathf.Clamp(RenderSettings.fogEndDistance * 1.05f * DisplayOptions.FarScale, 250f, 6500f);
            }

            if (_sun == null)
            {
                var go = new GameObject("Sun");
                go.transform.SetParent(transform, false);
                _sun = go.AddComponent<Light>();
                _sun.type = LightType.Directional;
                _sun.shadows = LightShadows.None;
            }
            _sun.color = w.SunColor;
            _sun.intensity = 1f;
            // dynamic lighting key light: the sun by day, the moon by night (Arc / KeyDirection), constant strength either
            // way; colour = the sun's hue at unit brightness, cool at night
            {
                Color sun = w.SunColor;
                float lum = Mathf.Max(0.05f, sun.r * 0.3f + sun.g * 0.59f + sun.b * 0.11f);
                Color hue = Color.Lerp(Color.white, sun / lum, 0.35f);
                Color moon = new Color(0.86f, 0.93f, 1.12f, 1f);
                Color keyColor = Color.Lerp(hue, moon, Darkness);
                keyColor.a = 1f;
                _keyColor = keyColor;
                // the URP main light is the shadow caster: aim it along the key light (the moon at night). Not on the world map
                // (1000xxx): the only receiver under its toy ships is the painted seabed 2.5-100 units below the ripple sheet, so
                // a ship's shadow landed far from the hull (and long dark streaks crossed the sea); 0.70 draws no ship shadow at sea
                _shadowsOn = DisplayOptions.Lighting && _sceneId / 1000 != 1000 && !roofed;
                if (_shadowsOn)
                {
                    // URP's main light (the shadow caster) is RenderSettings.sun when set: this light, not a scene's stray one
                    RenderSettings.sun = _sun;
                    _sun.shadows = LightShadows.Soft;
                    _sun.shadowBias = 0.6f;
                    _sun.shadowNormalBias = 0.6f;
                }
                else _sun.shadows = LightShadows.None;
                _sunShare = (1f - 0.85f * cover) * (1f - 0.7f * mist);
                ApplyDirection();
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = w.SkyColor * Mathf.Clamp01(w.SunAmbient + 0.2f);
            // enhanced water: sun for the world-map sheet, tint of the beach swash film (the hour's water, lit)
            Shader.SetGlobalVector("_VcoSunDirG", BodyDirection(HourF));
            // under storm clouds the miniature sea shows no sun glint
            // the sea's sun streak: the sun's own direction by day, the moon's by night; it fades out as the body nears the
            // horizon and the other one takes over (the same hand-over as the key light), so it never jumps across the sky
            LightBody(HourF, out float sunShare);
            float streak = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, Mathf.Abs(2f * sunShare - 1f)));
            Ocean.SunStreak = streak;
            // on the world map the moon's streak grows with the dark: it stood gold on the sea opposite to the sunset
            if (map && sunShare < 0.5f) streak *= Darkness;
            var streakColor = new Color(w.SunColor.r * streak, w.SunColor.g * streak, w.SunColor.b * streak, w.SunColor.a);
            Shader.SetGlobalColor("_VcoSunColorG", Profile != null && Profile.Storm ? streakColor * 0.08f : streakColor);
            var film = w.WaterColor.linear * 3.2f + w.SkyColor.linear * 0.08f * (1f - Darkness);
            film.a = Mathf.Lerp(1f, 0.18f, Darkness) * (1f - 0.5f * Glow);
            Shader.SetGlobalFloat("_VcoGlow", Glow);
            Shader.SetGlobalVector("_VcoSwashTint", film);

            // Unbaked geometry (actors, ships) follows the hour: scene sun colour, lifted towards white by day.
            var tint = Color.Lerp(w.SceneSunColor, Color.white, 0.35f + 0.3f * Mathf.Clamp01(w.SceneAmbient));
            float night = Mathf.Lerp(1f, 0.75f, Darkness) * wet * Brightness;
            if (!_actorTarget.HasValue && _sceneId > 0) // not the login stage (its hour files are a fixed sunset)
            {
                // scenes without baked COL (the offshore seas: island_obj models, no .COL) dim from the noon tint towards a
                // night ratio fitted on audit 2 sea-w5-h22 vs sea-w3-wind12 (Athens Offshore land and rocks at 22:00 are
                // (0.28, 0.40, 0.48) of noon in gamma); the old sun-colour formula left the land near daylight at night
                // (linear; with the night fog on top this measured land (19,33,26) vs the audit's (19,33,26) target range)
                var nightLin = new Color(0.26f, 0.42f, 0.44f, 1f);
                tint = _noonTint * Color.Lerp(Color.white, nightLin, Darkness);
                night = wet * Brightness;
            }
            if (_actorTarget.HasValue)
            {
                // baked scenes: the noon tint x the COL set's light relative to noon. Fitted on audit 2 08-world (Athens Port
                // at 03:00: the white-shirted character measured (33,41,56) against (108,83,71) at noon, i.e. about the
                // square root of the cobbles' gamma ratio): ratio^0.5 in gamma = ratio^1.1 in linear
                _actorShown = Vector3.Lerp(_actorShown, _actorTarget.Value, 0.2f);
                var ar = map ? falling : _actorShown;
                tint = _noonTint * new Color(Mathf.Pow(Mathf.Clamp(ar.x, 0.02f, 2f), 1.1f), Mathf.Pow(Mathf.Clamp(ar.y, 0.02f, 2f), 1.1f), Mathf.Pow(Mathf.Clamp(ar.z, 0.02f, 2f), 1.1f), 1f);
                night = wet * Brightness;
            }
            Shader.SetGlobalColor("_VcoUnbakedTint", tint * night);
            Shader.SetGlobalFloat("_VcoTintSet", 1f);

            if (Profile.HasSea && full)
            {
                var o = Ocean.Ensure();
                bool openSea = _scene.IsSea && !_scene.IsCity;
                // Harbour harmonics are gentle; open water gets the wind on top (WindLevel 0..4).
                float scale = openSea ? 2.5f + 0.8f * Mathf.Clamp(_wind, 0, 4) : 1.2f;
                // the world map is built at about 1/22 of the port scale (the 60110nn ships): waves shrink with it
                o.WorldMap = _sceneId / 1000 == 1000;
                OceanWaves.Steepness = InStormScene ? 2.4f : 0.7f;
                if (InStormScene) scale *= 1.5f;
                if (WaterQuality.IsEnhanced)
                {
                    // Enhanced: the server's WindLevel and WeatherType drive the sea (the original ignores them)
                    float windAngle = Profile.Waves.Count > 0 ? Profile.Waves[0].Angle : 0.7f;
                    int count = WaterQuality.IsHigh ? 14 : 10;
                    bool harbour = !openSea;
                    if (o.WorldMap) OceanWaves.SetEnhanced(_rawWind, _rawWeather, Profile.Storm, false, windAngle, count, 1f / 22f, 0.8f, 1f / 6f);
                    // a storm scene: shorter, higher, breaking seas, which the long swell of a sea battle's gale is not from above
                    else OceanWaves.SetEnhanced(_rawWind, _rawWeather, Profile.Storm, harbour, windAngle, count, InStormScene ? StormWaveLength : 1f, InStormScene ? StormWaveHeight : 1f);
                    float wn = Mathf.Clamp(_rawWind, 0f, 4f);
                    float run = harbour ? 0.28f + 0.08f * wn : 0.38f + 0.12f * wn;
                    if (Profile.Storm || _rawWeather == 5) run *= 1.6f;
                    // the world map is a 1/22 miniature: a few centimetres of run-up, a quarter metre of reach
                    if (o.WorldMap) run *= 0.08f;
                    Shader.SetGlobalFloat("_VcoSwashRunup", run);
                    // (no swash film on the world map: its island skirts sit at the sheet's level and would wet whole polygons)
                    Shader.SetGlobalFloat("_VcoSwashReach", o.WorldMap ? 0f : 2.5f + 6f * run);
                    Shader.SetGlobalFloat("_VcoSwashPeriod", 7.5f + 0.8f * wn);
                }
                else if (o.WorldMap) OceanWaves.Set(Profile.Waves, 0.06f, 1f / 22f);
                else OceanWaves.Set(Profile.Waves, scale);
                _waterLevelApplied = WaterQuality.Level;
                // harbours reflect more of the sky towards the horizon than the open-sea fit (0.70 Athens Port noon capture)
                Shader.SetGlobalFloat("_VcoSeaSky", Profile.PortWater ? Ocean.PortSky : Ocean.SeaSky);
                o.Apply(w, _wind);
            }
            else if (Profile.HasSea && Ocean.Instance != null) Ocean.Instance.Apply(w, _wind);
        }

        /// <summary>Scales of the weather files' exponential fog densities (land in fixed-weather scenes, the sea surface);
        /// tunable from the agent bridge ("global" cannot reach them).</summary>
        public static float FogScale = 1f, SeaFogScale = 1f;

        bool InStormScene => _sceneId >= StormCloud.FirstScene && _sceneId <= StormCloud.LastScene;
        const float StormWaveLength = 0.35f, StormWaveHeight = 4.4f;

        /// <summary>The storm scenes' fog is meant for a camera at the ship; from the sea camera's height (some 290 units) it hid ship
        /// and waves. There it is held to a haze that leaves about two thirds of the colours at that distance.</summary>
        float Hazy(float density) => InStormScene ? Mathf.Min(density, 0.0014f) : density;

        /// <summary>Port sea level (m) fitted on the 0.70 Athens Port captures (the sea covers the beach to the narrow strip
        /// under the quay wall); offshore seas, the world map and walk-patch seas stay at 0 where the server sails ships.</summary>
        public static float PortSeaLevel = 0f;

        public void ReapplySeaLevel() => OceanWaves.SeaLevel = SeaLevelFor(_sceneId, _scene);

        public static float SeaLevelFor(int sceneId, SceneDefinition scene)
        {
            if (scene == null || sceneId / 1000 == 1000) return 0f;
            return scene.IsSea && scene.IsCity ? PortSeaLevel : 0f;
        }

        /// <summary>SET DISPLAY brightness (0..1000, default 475) as a light multiplier (0.7 .. 1.3).</summary>
        public static float Brightness => Mathf.Lerp(0.7f, 1.3f, Mathf.Clamp01(Core.ClientConfig.Current.Brightness / 1000f)) / Mathf.Lerp(0.7f, 1.3f, 0.475f);

        Vector3? _actorTarget;
        Vector3 _actorShown = Vector3.one;
        Color _noonTint = Color.white;

        Vector3 _setBefore = Vector3.one, _mapNight = new Vector3(0.41f, 0.62f, 0.91f);

        /// <summary>
        /// The world map's light between day and night (OpenVCO). Its evening and dawn COL sets are its noon set again (measured:
        /// ratio 1, 1, 1; the night set 0.41, 0.62, 0.91), so its coasts stood in daylight under a night sky until 21:00. They
        /// darken with the hour instead: returns the light wanted now relative to noon, <paramref name="onLand"/> what the
        /// loaded set lacks for it. While a new set fades in (_VcoColFrom) both count, so the change of sets does not show.
        /// </summary>
        Vector3 MapDusk(out Vector3 onLand)
        {
            var set = _actorTarget ?? Vector3.one;
            if (set.x < 0.8f) _mapNight = set;
            var wanted = Vector3.Lerp(Vector3.one, _mapNight, Darkness);
            var shown = Vector3.Lerp(set, _setBefore, Shader.GetGlobalFloat("_VcoColFrom"));
            onLand = new Vector3(wanted.x / Mathf.Max(0.2f, shown.x), wanted.y / Mathf.Max(0.2f, shown.y), wanted.z / Mathf.Max(0.2f, shown.z));
            return wanted;
        }

        /// <summary>Per-channel light of the current COL set relative to noon (gamma); null = no baked scene (hour formula).</summary>
        public void SetActorLight(Vector3? ratio)
        {
            if (ratio.HasValue && !_actorTarget.HasValue) _actorShown = ratio.Value; // first value of a scene: no fade
            _setBefore = _actorTarget ?? ratio ?? Vector3.one;
            _actorTarget = ratio;
            if (ratio.HasValue) Debug.Log($"[OpenVCO] actor light {ratio.Value.x:0.00} {ratio.Value.y:0.00} {ratio.Value.z:0.00} (COL vs noon)");
            Blend();
        }

        /// <summary>The baked COL set was swapped for the current hour's: brightness drift restarts from this hour's sun.</summary>
        public void RebaseBakedLight()
        {
            if (Profile == null) return;
            _bakedSun = Profile.Hour.SceneSunColor;
            _bakedSet = true;
            Blend();
        }

        /// <summary>Re-applies the current hour (after a Control Panel change).</summary>
        public void Refresh() { if (Profile != null) Apply(); }

        /// <summary>Dusk / dawn horizon colour fit (see ApplyHour): FogColor towards SunColor by sun height and warmth.</summary>
        public static float GlowShare = 0.78f;
        /// <summary>Current dusk glow share (0 by day and night): the sea's own colour is lit by the low sun as much (Ocean.Apply).</summary>
        public static float Glow { get; private set; }

        static WeatherHour WithHorizonGlow(WeatherHour w, float darkness)
        {
            float low = Mathf.Clamp01(1f - w.SunHeight / 0.45f);
            float warm = Mathf.Clamp01((w.SunColor.r - w.SunColor.b) / 0.5f);
            float k = GlowShare * low * warm * (1f - darkness);
            Glow = k;
            if (k <= 0.001f) return w;
            var c = WeatherHour.Lerp(w, w, 0f);
            c.FogColor = Color.Lerp(w.FogColor, new Color(w.SunColor.r, w.SunColor.g, Mathf.Max(w.SunColor.b, w.FogColor.b * 1.1f), 1f), k);
            return c;
        }

        // ---- sun and moon arcs ---------------------------------------------------------------------------------------
        // 0.70's hourly weather files (resource/ini/weather/<region>/0/*.ini) put the sun on the eastern horizon at 06:00
        // (fSunAzimuthAngle -3.14, fSunHeightAngle 0.07), 45 degrees high in the south at 12:00 (-1.57, 0.785) and on the
        // western horizon at 18:00 (0.0, 0.07), but hold it there until 20:00, then jump to a "moon" arc (21:00 -2.618 ..
        // 05:00 -0.523, highest at 01:00) and back to the eastern horizon at 06:00: shadows stood still, then swung 150
        // degrees in one game hour. The light now runs along one great circle through those three day anchors: the sun
        // from 06:00 to 18:00, the moon on the same circle twelve hours later (rising at 18:00, highest at 00:00, setting
        // at 06:00). Darkness (NightOf: dusk 18-21, dawn 04-06) and every colour still come from the 0.70 tables.
        public const float SunriseHour = 6f;
        /// <summary>Noon height of the arc (radians; the files' 12:00 fSunHeightAngle).</summary>
        public static float ArcPeak = 0.785f;
        /// <summary>Lowest height the key light falls to (radians): the light of a body on the horizon still lands at this
        /// angle (shadows long but finite), lifted smoothly as sqrt(h^2 + floor^2).</summary>
        public static float KeyFloor = 0.2f;
        /// <summary>Height band (radians, either side of the horizon) over which the key light hands over between sun and moon
        /// (0.2 = about 65 game minutes either side of 06:00 and 18:00).</summary>
        public static float HandOver = 0.2f;

        /// <summary>Unit vector towards a body on the day arc that rises at riseHour (towards the sun / moon), world space.</summary>
        public static Vector3 Arc(float hourF, float riseHour)
        {
            float phi = Mathf.PI * (hourF - riseHour) / 12f;
            return new Vector3(-Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(ArcPeak), -Mathf.Sin(phi) * Mathf.Cos(ArcPeak));
        }

        /// <summary>The body that lights the scene (towards it): the sun, or the moon while the sun is down; sunShare 0..1.</summary>
        public static Vector3 LightBody(float hourF, out float sunShare)
        {
            Vector3 sun = Arc(hourF, SunriseHour), moon = Arc(hourF, SunriseHour + 12f);
            sunShare = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-HandOver, HandOver, sun.y));
            return sunShare >= 0.5f ? sun : moon;
        }

        /// <summary>Direction the light of the sun (by day) or moon (by night) travels, kept just above the horizon as the
        /// weather files' angles were (sea glint, world-map sheet).</summary>
        static Vector3 BodyDirection(float hourF)
        {
            Vector3 b = LightBody(hourF, out _);
            float h = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(b.y, -1f, 1f)), 0.02f, 1.5f);
            var flat = new Vector3(b.x, 0f, b.z);
            flat = flat.sqrMagnitude < 1e-8f ? Vector3.right : flat.normalized;
            return -(flat * Mathf.Cos(h) + Vector3.up * Mathf.Sin(h));
        }

        static Vector3 Lifted(Vector3 toBody)
        {
            var flat = new Vector3(toBody.x, 0f, toBody.z);
            if (flat.sqrMagnitude < 1e-8f) return Vector3.up;
            float h = Mathf.Asin(Mathf.Clamp(toBody.y, -1f, 1f));
            float hk = Mathf.Sqrt(h * h + KeyFloor * KeyFloor);
            return flat.normalized * Mathf.Cos(hk) + Vector3.up * Mathf.Sin(hk);
        }

        /// <summary>Direction the key light travels at hourF, and the shadow strength. Sun and moon stand on opposite horizons
        /// at dusk and dawn, so the key light hands over between the two (each lifted to KeyFloor) over about two game hours:
        /// it sweeps low through the south (the side the arc culminates on) while the shadows fade out, and fade back in
        /// under the new body; nothing pops and nothing swings fast (at most about 1.6 degrees a real second).</summary>
        public static Vector3 KeyDirection(float hourF, out float shadowStrength)
        {
            Vector3 sun = Lifted(Arc(hourF, SunriseHour)), moon = Lifted(Arc(hourF, SunriseHour + 12f));
            float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-HandOver, HandOver, Arc(hourF, SunriseHour).y));
            Vector3 hs = new Vector3(sun.x, 0f, sun.z).normalized, hm = new Vector3(moon.x, 0f, moon.z).normalized;
            Vector3 south = new Vector3(0f, 0f, -1f); // horizontal direction of the arc's noon point
            Vector3 flat = (hs * s + hm * (1f - s) + south * (4f * s * (1f - s))).normalized;
            float h = Mathf.Lerp(Mathf.Asin(Mathf.Clamp(moon.y, -1f, 1f)), Mathf.Asin(Mathf.Clamp(sun.y, -1f, 1f)), s);
            shadowStrength = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, Mathf.Abs(2f * s - 1f)));
            return -(flat * Mathf.Cos(h) + Vector3.up * Mathf.Sin(h));
        }

        Color _keyColor = Color.white;
        bool _shadowsOn;
        Vector3 _keyNow;
        float _shadowNow;
        /// <summary>1 full sun or moon .. nearly 0 behind the city's clouds: the strength of the shadows.</summary>
        float _sunShare = 1f;

        /// <summary>Aims the key light / shadow caster along the smooth clock's sun or moon (every frame).</summary>
        void ApplyDirection()
        {
            if (_sun == null) return;
            Vector3 key = KeyDirection(HourF, out float strength);
            _keyNow = key; _shadowNow = strength;
            _sun.transform.rotation = Quaternion.LookRotation(key);
            if (_shadowsOn) _sun.shadowStrength = strength * _sunShare;
            DisplayOptions.ApplyLighting(key, _keyColor);
            if (_sunGlow != null) _sunGlow.ToSun = Arc(HourF, SunriseHour);
            Shader.SetGlobalVector("_VcoSunDirG", BodyDirection(HourF));
            if (TracePath != null)
            {
                try { System.IO.File.AppendAllText(TracePath, string.Format(CultureInfo.InvariantCulture, "{0:0.0000},{1},{2:0.000000},{3:0.000000},{4:0.000000},{5:0.000},{6:0.000}\n", Time.time, Time.frameCount, key.x, key.y, key.z, strength, HourF)); }
                catch (Exception) { TracePath = null; }
            }
        }

        /// <summary>QA: appends "time,frame,keyX,keyY,keyZ,shadowStrength,hour" each frame the light is aimed (null = off).</summary>
        public static string TracePath;

        /// <summary>QA: clock and key light state (AgentBridge "sun").</summary>
        public string LightInfo => string.Format(CultureInfo.InvariantCulture, "clock {0:0.000} server hour {1} hourSeconds {2:0.00} key ({3:0.000},{4:0.000},{5:0.000}) shadow {6:0.00}", HourF, _srvHour, HourSeconds, _keyNow.x, _keyNow.y, _keyNow.z, _shadowNow);

        static float Lum(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

        static float Ratio(float now, float baked) => Mathf.Clamp(baked > 0.02f ? now / baked : 1f, 0.45f, 1.6f);

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Shader.SetGlobalFloat("_VcoTintSet", 0f);
            Shader.SetGlobalFloat("_VcoBakedSet", 0f);
        }
    }
}

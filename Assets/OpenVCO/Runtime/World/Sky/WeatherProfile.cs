using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>One hour of a weather file (resource/ini/weather/&lt;region&gt;/0/&lt;sunny|cloudy|hcloudy&gt;.ini, section [HH:00]).</summary>
    public sealed class WeatherHour
    {
        public int SkyNumber = 10815;
        public Color SkyColor = new Color(0.82f, 0.9f, 0.98f), WaterColor = new Color(0.04f, 0.16f, 0.35f);
        public Color SunColor = new Color(0.84f, 0.76f, 0.8f), FogColor = new Color(0.81f, 0.84f, 0.85f);
        public Color PenaColor = new Color(0.69f, 0.69f, 0.61f), SceneSunColor = Color.white;
        public float BumpTile = 0.05f, BumpAnimSpeed = 15f, WaterTransparency = 0.8f, Fresnel = 0.7f, WaterReflection = 0.7f;
        public float SunAmbient = 0.5f, SunAzimuth = -1.8f, SunHeight = 0.65f, SceneAmbient = 0.4f;
        /// <summary>Weather.dll sun glow of the hour (iSunGlowEnable, fSunGlowSize, SunGlowColor, sSunGlowTexName).</summary>
        public bool SunGlowEnable;
        public float SunGlowSize;
        public Color SunGlowColor = Color.white;
        public string SunGlowTexture;

        public static WeatherHour Read(IniSection s)
        {
            var w = new WeatherHour();
            if (s == null) return w;
            w.SkyNumber = VcoIni.I(s, "iSkyNumber", w.SkyNumber);
            w.SkyColor = VcoIni.Rgb(s, "SkyColor", w.SkyColor);
            w.WaterColor = VcoIni.Rgb(s, "WaterColor", w.WaterColor);
            w.SunColor = VcoIni.Rgb(s, "SunColor", w.SunColor);
            w.FogColor = VcoIni.Rgb(s, "FogColor", w.FogColor);
            w.PenaColor = VcoIni.Rgb(s, "PenaColor", w.PenaColor);
            w.SceneSunColor = VcoIni.Rgb(s, "SceneSunColor", w.SceneSunColor);
            w.BumpTile = VcoIni.F(s, "fBumpTile", w.BumpTile);
            w.BumpAnimSpeed = VcoIni.F(s, "fBumpAnimSpeed", w.BumpAnimSpeed);
            w.WaterTransparency = VcoIni.F(s, "fWaterTransparency", w.WaterTransparency);
            w.Fresnel = VcoIni.F(s, "fFrenelCoefficient", w.Fresnel);
            w.WaterReflection = VcoIni.F(s, "fWaterReflection", w.WaterReflection);
            w.SunAmbient = VcoIni.F(s, "fSunAmbient", w.SunAmbient);
            w.SunAzimuth = VcoIni.F(s, "fSunAzimuthAngle", w.SunAzimuth);
            w.SunHeight = VcoIni.F(s, "fSunHeightAngle", w.SunHeight);
            w.SceneAmbient = VcoIni.F(s, "fSceneAmbient", w.SceneAmbient);
            w.SunGlowEnable = VcoIni.I(s, "iSunGlowEnable", 0) != 0;
            w.SunGlowSize = VcoIni.F(s, "fSunGlowSize", 0f);
            w.SunGlowColor = VcoIni.Rgb(s, "SunGlowColor", w.SunGlowColor);
            w.SunGlowTexture = s.Get("sSunGlowTexName")?.Trim();
            // the open-ocean weather files (weather/1000001.ini ...) use the Storm-engine keys with packed 0xRRGGBB colours
            if (s.Get("SeaGF3WaterColor") != null)
            {
                w.WaterColor = VcoIni.Packed(s, "SeaGF3WaterColor", w.WaterColor);
                w.SkyColor = VcoIni.Packed(s, "SeaGF3SkyColor", w.SkyColor);
                w.BumpTile = VcoIni.F(s, "SeaGF3BumpTile", w.BumpTile);
                w.BumpAnimSpeed = VcoIni.F(s, "SeaGF3BumpAnimSpeed", w.BumpAnimSpeed);
                w.WaterTransparency = VcoIni.F(s, "SeaTransparency", w.WaterTransparency);
                w.Fresnel = VcoIni.F(s, "SeaFrenelCoefficient", w.Fresnel);
                w.WaterReflection = VcoIni.F(s, "SeaWaterReflection", w.WaterReflection);
                w.PenaColor = VcoIni.Packed(s, "SeaPenaColor", w.PenaColor);
                if ((s.Get("SunColor") ?? "").IndexOf(',') < 0) w.SunColor = VcoIni.Packed(s, "SunColor", w.SunColor);
                if ((s.Get("FogColor") ?? "").IndexOf(',') < 0) w.FogColor = VcoIni.Packed(s, "FogColor", w.FogColor);
            }
            return w;
        }

        /// <summary>Blend of two hours (the client's gradual hour change); the sky picture switches half way.</summary>
        public static WeatherHour Lerp(WeatherHour a, WeatherHour b, float t)
        {
            t = Mathf.Clamp01(t);
            return new WeatherHour
            {
                SkyNumber = t < 0.5f ? a.SkyNumber : b.SkyNumber,
                SkyColor = Color.Lerp(a.SkyColor, b.SkyColor, t), WaterColor = Color.Lerp(a.WaterColor, b.WaterColor, t),
                SunColor = Color.Lerp(a.SunColor, b.SunColor, t), FogColor = Color.Lerp(a.FogColor, b.FogColor, t),
                PenaColor = Color.Lerp(a.PenaColor, b.PenaColor, t), SceneSunColor = Color.Lerp(a.SceneSunColor, b.SceneSunColor, t),
                BumpTile = Mathf.Lerp(a.BumpTile, b.BumpTile, t), BumpAnimSpeed = Mathf.Lerp(a.BumpAnimSpeed, b.BumpAnimSpeed, t),
                WaterTransparency = Mathf.Lerp(a.WaterTransparency, b.WaterTransparency, t), Fresnel = Mathf.Lerp(a.Fresnel, b.Fresnel, t),
                WaterReflection = Mathf.Lerp(a.WaterReflection, b.WaterReflection, t), SunAmbient = Mathf.Lerp(a.SunAmbient, b.SunAmbient, t),
                SunAzimuth = Mathf.LerpAngle(a.SunAzimuth * Mathf.Rad2Deg, b.SunAzimuth * Mathf.Rad2Deg, t) * Mathf.Deg2Rad,
                SunHeight = Mathf.Lerp(a.SunHeight, b.SunHeight, t), SceneAmbient = Mathf.Lerp(a.SceneAmbient, b.SceneAmbient, t),
                SunGlowEnable = t < 0.5f ? a.SunGlowEnable : b.SunGlowEnable, SunGlowSize = Mathf.Lerp(a.SunGlowSize, b.SunGlowSize, t),
                SunGlowColor = Color.Lerp(a.SunGlowColor, b.SunGlowColor, t), SunGlowTexture = t < 0.5f ? a.SunGlowTexture : b.SunGlowTexture,
            };
        }

        /// <summary>Direction the sunlight travels (from the sun towards the ground), Unity world space.</summary>
        public Vector3 SunDirection
        {
            get
            {
                // Azimuth/height in radians; azimuth measured in the ground plane from +X (guess, consistent with sunsets in the west).
                float h = Mathf.Clamp(SunHeight, 0.02f, 1.5f);
                var toSun = new Vector3(Mathf.Cos(SunAzimuth) * Mathf.Cos(h), Mathf.Sin(h), Mathf.Sin(SunAzimuth) * Mathf.Cos(h));
                return -toSun.normalized;
            }
        }
    }

    /// <summary>A sea wave harmonic from weather.ini "hN = angle, length, amplitude, a, b".</summary>
    public struct WaveHarmonic
    {
        public float Angle, Length, Amplitude;
    }

    /// <summary>
    /// Everything the original client's Weather.dll / Sea.dll configuration says about one scene at one hour:
    /// region weather file (hourly sky, colours, sun), fog distances (fog.ini by FOGTYPE), sea harmonics
    /// (weather.ini or the scene's WEATHERINI, section [WeatherType]), and the baked-light COL index (Core.INI [colmap]).
    /// </summary>
    public sealed class WeatherProfile
    {
        public string Region = "city", WeatherFile = "sunny", FogType = "city";
        public WeatherHour Hour = new WeatherHour();
        public float FogStart = 300, FogEnd = 3000, ViewDistance = 4000;
        /// <summary>Exponential fog of the scene's WEATHERINI section [0]: FogDensity (land) and FogSeaDensity (the sea surface).</summary>
        public float FogDensity, SeaFogDensity;
        /// <summary>The scene has its own weather file (weather/&lt;scene id&gt;.ini: Seward, Hurricane Island, ...): its sky picture,
        /// fog colour and density and water colour replace the hourly set by day (the original shows these scenes overcast).</summary>
        public bool FixedWeather;
        /// <summary>Harbour water from the scene WEATHERINI's Storm-engine keys (ports).</summary>
        public bool PortWater;
        /// <summary>Fit of the harbour water against the 0.70 captures (AgentBridge "portfit gain reflection").</summary>
        public static float PortGain = 1f, PortReflection = 1f, PortGreen = 1.3f, PortNight = 0.9f;
        public readonly List<WaveHarmonic> Waves = new List<WaveHarmonic>();
        public bool HasSea;
        public int ColIndex;
        /// <summary>Weather.dll rain (rain.cpp): RainEnable / RainNumDrops / RainDropLength / RainColor of the scene WEATHERINI
        /// section [WeatherType]; Storm adds lightning and thunder (heavy rain, or the storm sea preset).</summary>
        public bool Rain, Storm;
        public int RainDrops;
        public float RainLength = 0.5f;
        public Color RainColor = new Color(0.25f, 0.25f, 0.25f);
        public int WeatherType;
        /// <summary>The scene's 0.70 ini has no WEATHER flag (every tavern, church, prison, cave, dungeon and instance;
        /// 1018004 "LOCATION CITY" against 1024001 "LOCATION WEATHER CITY"): no rain, lightning, thunder or wind loops there.
        /// The world maps (1000xxx, flagged CITY only) keep their storms.</summary>
        public bool NoWeather;
        /// <summary>A roofed or underground scene (IsIndoors): the seasonal weather buffs' snow / petals stay off too.</summary>
        public bool Indoors;
        /// <summary>WeatherSound.ini [sea] RainLevel 1..12 (0 = dry).</summary>
        public int RainLevel => !Rain ? 0 : RainDrops <= 500 ? 4 : RainDrops <= 2000 ? 8 : 12;

        /// <summary>The Sea Battle Arena (0.70 "SEA CITY", FOGTYPE=city): the city fog ends at 400, but the walled bay with the
        /// temples lies 600 and more from the ships in its middle, so nothing but water was to be seen. It takes the fog of the
        /// offshore scenes (fog.ini [land], 300 to 3000) [OpenVCO, owner's coordinator 2026-12-26; docs/client-values.csv].</summary>
        const int SeaArena = 1602400;
        const string SeaArenaFog = "land";

        const int OpenSeaBattleScene = 1900001;
        const float OpenSeaBattleSeaFog = 0.0002f;

        static readonly string[] WeatherFiles = { "sunny", "cloudy", "hcloudy" };

        public static WeatherProfile For(SceneDefinition scene, int sceneId, int hour, int weatherType, bool stormCell = false)
        {
            var p = new WeatherProfile();
            var h = scene.Header;
            bool ocean = sceneId / 1000 == 1000;
            p.HasSea = scene.IsSea || ocean;
            p.FogType = (scene.FogType ?? (scene.IsCity ? "city" : p.HasSea ? "sea" : "land")).Trim().ToLowerInvariant();

            if (sceneId == SeaArena) p.FogType = SeaArenaFog;

            // Region folder: explicit WEATHERDIR, else by scene kind (city ports, outer-sea islands, open ocean, sea, field).
            string dir = h.Get("WEATHERDIR");
            string ini = scene.WeatherIni ?? "";
            if (string.IsNullOrWhiteSpace(dir))
            {
                // ports (SEA + CITY) take the sea set: the 0.70 Athens / Lisbon Port captures show the sunset sky at 18:00 and
                // night at 22:00 (weather/sea: sunset 17-19), while weather/city keeps the day sky until 18:00
                // (95-v070-final/port-*-h18); land towns keep weather/city
                string region = scene.IsCity && !scene.IsSea ? "city"
                    : ocean ? "ocean"
                    : ini.IndexOf("cave", StringComparison.OrdinalIgnoreCase) >= 0 ? "cave"
                    // SEA + ISLAND scenes (all 45 offshore seas) take weather/island: its hours run day -> night (audit 2
                    // sea-w5-h22, Athens Offshore at 22:00 is night), while every hour of weather/waihai is the 12:00 set
                    : scene.IsSea && scene.IsIsland ? "island"
                    : scene.IsSea ? "sea" : "field";
                dir = "ini/weather/" + region + "/";
            }
            p.Region = Path.GetFileName(dir.Replace('\\', '/').TrimEnd('/'));
            // WeatherType 3/4/5 = sunny/cloudy/hcloudy (traced in Login.dll's scene weather loader); anything else -> sunny.
            int kind = weatherType >= 3 && weatherType <= 5 ? weatherType - 3 : 0;
            // the world map's storm is laid over the fair sky (MapSky)
            p.WeatherFile = WeatherFiles[ocean && stormCell ? 0 : kind];
            string root = dir.TrimEnd('\\', '/');
            var file = VcoIni.Load(root + "/0/" + p.WeatherFile + ".ini") ?? VcoIni.Load(root + "/" + p.WeatherFile + ".ini"); // weather/login has no 0/ folder
            // some regions ship only one sky set (waihai/0 has cloudy.ini alone): use whichever exists
            foreach (string alt in WeatherFiles)
            {
                if (file != null) break;
                file = VcoIni.Load(root + "/0/" + alt + ".ini") ?? VcoIni.Load(root + "/" + alt + ".ini");
                if (file != null) p.WeatherFile = alt;
            }
            int hh = ((hour % 24) + 24) % 24;
            p.Hour = WeatherHour.Read(file?.GetSection($"{hh:00}:00"));

            // Fog distances: fog.ini [sea]/[land]/[city]/[default], level 1 (clear) .. higher = thicker.
            var fog = VcoIni.Load("ini/weather/fog.ini");
            var fs = fog?.GetSection(p.FogType) ?? fog?.GetSection("default");
            int level = 1 + kind * 2;
            p.FogStart = VcoIni.F(fs, "FogStart" + level, p.FogStart);
            p.FogEnd = VcoIni.F(fs, "FogEnd" + level, p.FogEnd);
            p.ViewDistance = VcoIni.F(fs, "ViewDist" + level, p.ViewDistance);

            // Sea harmonics.
            var seaIni = (!string.IsNullOrWhiteSpace(scene.WeatherIni) ? VcoIni.Load(scene.WeatherIni) : null) ?? VcoIni.Load("ini/weather.ini");
            // weather.ini keeps the Storm-engine presets [0]..[5] ([4] = storm); calm water unless heavily clouded.
            // Original 1.21: WeatherType changes only the sky set and the water colour, never the waves (second audit
            // section 19); only a sea storm from the server (SceneEnvironment.StormCell) takes the storm preset.
            var ss = seaIni?.GetSection(stormCell && kind == 2 ? "4" : "0") ?? seaIni?.GetSection("0");
            int n = VcoIni.I(ss, "iNumHarmonics", 0);
            for (int i = 1; i <= n; i++)
            {
                var v = VcoIni.Floats(ss?.Get("h" + i));
                if (v.Length >= 3 && v[1] > 0.5f) p.Waves.Add(new WaveHarmonic { Angle = v[0], Length = v[1], Amplitude = v[2] });
            }
            // Fog of the scene's weather file: the sea surface fades into the fog colour with FogSeaDensity (offshore dusk seas
            // turn the sky's mauve, audit 74.1); scene-specific files (weather/1603001.ini Seward ...) also fix sky and fog.
            if (VcoIni.I(ss, "FogEnable", 1) != 0)
            {
                p.FogDensity = Mathf.Clamp(VcoIni.F(ss, "FogDensity", 0f), 0f, 0.05f);
                p.SeaFogDensity = Mathf.Clamp(VcoIni.F(ss, "FogSeaDensity", 0f), 0f, 0.05f);
            }
            string wname = Path.GetFileNameWithoutExtension((scene.WeatherIni ?? "").Replace('\\', '/'));
            // interiors (LOCATION: the Athens Church 1024006, whose file asks for FogDensity 0.008) show no fog in the 0.70
            // captures; the outdoor scene files (Seward, Hurricane Island) do
            p.FixedWeather = wname.Length > 0 && int.TryParse(wname, out _) && ss != null && hh >= 6 && hh < 20 && !scene.IsLocation;
            if (scene.IsLocation) p.SeaFogDensity = 0f;
            // The open-sea battle scene (1900001: quest battles, and fights moved off the world map) has no weather file of its
            // own and took weather.ini [0] FogSeaDensity 0.0008: with the camera pulled out to watch a fleet battle (up to 500
            // away) a third to a half of the picture was grey haze. Clear air there: a quarter of that density [OpenVCO, owner's
            // coordinator 2026-12-26, like the Sea Battle Arena's fog].
            if (sceneId == OpenSeaBattleScene) p.SeaFogDensity = Mathf.Min(p.SeaFogDensity, OpenSeaBattleSeaFog);
            // Ports (CITY + SEA, WEATHERINI dockweather.ini / dockweatherQing.ini): Sea.dll draws the harbour water with the
            // Storm-engine keys of the file's [WeatherType] section (SeaGF3WaterColor / SkyColor, SeaTransparency, Fresnel,
            // Reflection) - [3] sunny 0x0C3B6B - not the region file's hourly WaterColor (10,40,90), which left the noon port
            // water grey-blue (audit 83: (100,115,140) / by grazing angle (92,106,128) at 3 deg vs the original (91,134,158)).
            // At night it darkens by PortNight (below).
            if (scene.IsCity && p.HasSea && seaIni != null)
            {
                var port = seaIni.GetSection(weatherType.ToString()) ?? seaIni.GetSection("0");
                if (port != null && port.Get("SeaGF3WaterColor") != null)
                {
                    // the harbour water darkens far less at night than the hourly WaterColor says (1,8,15 vs 10,40,90): the 0.70
                    // night captures keep a navy (30,54,82) at 12 deg against the noon (52,95,118); fitted as a night factor
                    float h24 = hh;
                    float night = h24 >= 21f || h24 < 4f ? 1f : h24 >= 18f ? Mathf.SmoothStep(0f, 1f, (h24 - 18f) / 3f) : h24 < 6f ? Mathf.SmoothStep(1f, 0f, (h24 - 4f) / 2f) : 0f;
                    float day = Mathf.Lerp(1f, PortNight, night);
                    p.Hour.WaterColor = VcoIni.Packed(port, "SeaGF3WaterColor", p.Hour.WaterColor) * day;
                    p.Hour.Fresnel = VcoIni.F(port, "SeaFrenelCoefficient", p.Hour.Fresnel);
                    p.Hour.WaterReflection = VcoIni.F(port, "SeaWaterReflection", p.Hour.WaterReflection);
                    p.PortWater = true;
                    p.Hour.WaterColor = new Color(p.Hour.WaterColor.r * PortGain, p.Hour.WaterColor.g * PortGain * PortGreen, p.Hour.WaterColor.b * PortGain, 1f);
                    p.Hour.WaterReflection *= PortReflection;
                }
            }
            var hourly = p.Hour;
            if (p.FixedWeather)
            {
                p.Hour = WeatherHour.Lerp(p.Hour, p.Hour, 0f);
                string skyDir = (ss.Get("SkyDir") ?? "").Replace('\\', '/').TrimEnd('/');
                if (int.TryParse(Path.GetFileName(skyDir), out int skyNumber)) p.Hour.SkyNumber = skyNumber;
                if (ss.Get("FogColor") != null) p.Hour.FogColor = VcoIni.Packed(ss, "FogColor", p.Hour.FogColor);
                if (ss.Get("SeaGF3WaterColor") != null) p.Hour.WaterColor = VcoIni.Packed(ss, "SeaGF3WaterColor", p.Hour.WaterColor);
                if ((ss.Get("SunColor") ?? "").IndexOf(',') < 0 && ss.Get("SunColor") != null) p.Hour.SunColor = VcoIni.Packed(ss, "SunColor", p.Hour.SunColor);
            }
            if (ocean)
            {
                // the map's scene ini names weather/city, where the day sky lasts to 18:00 and the sunset runs into the night (19-21);
                // the open sea's own set has it at 17-19, as the ports
                var evening = hh >= 17 && hh <= 21 ? VcoIni.Load("ini/weather/ocean/0/" + p.WeatherFile + ".ini")?.GetSection($"{hh:00}:00") : null;
                MapSky(p.Hour, evening != null ? WeatherHour.Read(evening) : hourly, hh, kind, stormCell);
            }

            // Rain of a sea storm. The generic sea file has no rain keys, but WeatherSound.ini only defines [sea] rain levels and
            // weather.ini [4] is the storm sea, so the storm preset at sea rains heavily with thunder. (The rain keys of
            // dockweather/cityweather [4] and [5] stay unused: the rain of the cities is CityWeather's.)
            p.WeatherType = weatherType;
            p.Indoors = IsIndoors(scene, sceneId);
            p.NoWeather = (!scene.HasWeather || p.Indoors) && !ocean;
            // (the world map 1000xxx is flagged CITY in its scene ini, region weather/city: a storm cell there still rains)
            if (!p.NoWeather && stormCell && kind == 2 && p.HasSea && (!scene.IsCity || ocean))
            {
                p.Rain = true; p.Storm = true; p.RainDrops = 3000; p.RainLength = 1.6f;
            }
            if (p.Waves.Count == 0)
            {
                p.Waves.Add(new WaveHarmonic { Angle = 0f, Length = 30f, Amplitude = 0.08f });
                p.Waves.Add(new WaveHarmonic { Angle = 1.57f, Length = 17f, Amplitude = 0.04f });
            }
            p.ColIndex = ColIndexForHour(hh);
            return p;
        }

        /// <summary>
        /// World map (OpenVCO): weather/1000001.ini holds one noon sky and fog for 06:00-20:00 and for every weather. The 2007
        /// camera looks straight down, so nobody saw that sky; the player's own angle shows it to the horizon. At dawn and
        /// dusk, and under clouds, the map therefore takes sky, horizon and sun from the hourly sets (the evening from weather/ocean,
        /// as the ports take theirs from weather/sea). The water goes over from the map's own blue to the hourly colour by degrees [estimate].
        /// A storm cell keeps the fair sky here: SceneEnvironment draws the storm over it as it rises (WorldMapStorm.Level).
        /// </summary>
        static void MapSky(WeatherHour map, WeatherHour hourly, int hour, int kind, bool stormCell)
        {
            float low = hour == 6 ? 0.5f : hour == 17 ? 0.3f : hour == 18 ? 0.6f : hour == 19 ? 0.85f : 0f;
            map.WaterColor = Color.Lerp(map.WaterColor, hourly.WaterColor, low);
            if (hour >= 7 && hour <= 16 && (kind == 0 || stormCell)) return;
            map.SkyNumber = hourly.SkyNumber;
            map.FogColor = hourly.FogColor;
            map.SunColor = hourly.SunColor;
            map.SunHeight = hourly.SunHeight;
        }

        /// <summary>
        /// Indoors / underground: the scene ini lacks the WEATHER flag (0.70 Weather.dll draws no weather there) and the scene
        /// is not open sky - not a world map, not an ISLAND (prologue beaches), not a port or town copy (WEATHERINI
        /// dockweather / cityweather: Barcelona instances 13/14, prologue town 1900022, Crete maze top), not Jejudo (1059xxx,
        /// an open village flagged LOCATION without WEATHER). That leaves the taverns, churches, the prison, caves,
        /// dungeons, mausoleums, the Taj Mahal and the maze floors. Generated taverns without their own ini (Athens 1024004
        /// on the Genoa tavern) are judged by the ini they are built from.
        /// </summary>
        public static bool IsIndoors(SceneDefinition scene, int sceneId)
        {
            if (scene == null || sceneId / 1000 == 1000) return false;
            // before the minimap's switch: the suburb 1059999, an open field, says "weather = false" there
            if (sceneId / 1000 == 1059) return false;
            // the minimap ini's own switch: "weather = false" on the taverns, churches (whose scene inis carry the WEATHER
            // flag: Athens Church 1024006 snowed), the prison, mosques, mausoleums and the Crete caves
            if (MapWeatherOff(sceneId)) return true;
            if (scene.HasWeather || scene.IsIsland) return false;
            string ini = scene.WeatherIni ?? "";
            if (ini.IndexOf("dockweather", StringComparison.OrdinalIgnoreCase) >= 0 || ini.IndexOf("cityweather", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        static readonly Dictionary<int, bool> _mapWeatherOff = new Dictionary<int, bool>();

        /// <summary>ini/window/map/&lt;scene&gt;.ini says "weather = false" (a stand-in room without its own minimap: its
        /// template's).</summary>
        public static bool MapWeatherOff(int sceneId)
        {
            if (_mapWeatherOff.TryGetValue(sceneId, out bool off)) return off;
            off = false;
            try
            {
                var loc = VcoAssets.Instance != null ? VcoAssets.Instance.Locator : null;
                string path = loc?.Find("ini/window/map/" + sceneId + ".ini") ?? loc?.Find("ini/window/map/" + SceneStandIns.FilesOf(sceneId) + ".ini");
                if (path != null)
                {
                    string w = IniFile.Load(path).Global.Get("weather")?.Trim();
                    off = w != null && (w.Equals("false", StringComparison.OrdinalIgnoreCase) || w == "0");
                }
            }
            catch (IOException) { }
            _mapWeatherOff[sceneId] = off;
            return off;
        }

        static int[] _colmap;

        /// <summary>
        /// Baked vertex-light set for an hour. Core.INI [colmap] col0..col5 maps six day phases to COL files 0..4 (read by
        /// GameProj.dll at start-up). The hour -> phase split is not traced in the binary: it follows the hourly weather files'
        /// sky changes and the COL brightness (COL 1 brightest/noon, 2 red/dusk, 3 dark/night, 4 pre-dawn, 0 morning).
        /// </summary>
        public static int ColIndexForHour(int hour)
        {
            if (_colmap == null)
            {
                _colmap = new[] { 0, 1, 2, 3, 4, 3 };
                try
                {
                    string core = Path.Combine(VcoAssets.Instance.Locator.ClientRoot, "Core.INI");
                    if (File.Exists(core))
                    {
                        var s = IniFile.Load(core).GetSection("colmap");
                        for (int i = 0; i < 6; i++) _colmap[i] = VcoIni.I(s, "col" + i, _colmap[i]);
                    }
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] Core.INI colmap: " + e.Message); }
            }
            int phase = hour >= 6 && hour < 9 ? 0
                : hour >= 9 && hour < 17 ? 1
                : hour >= 17 && hour < 21 ? 2
                : hour >= 21 || hour < 1 ? 3
                : hour >= 4 ? 4
                : 5;
            return _colmap[phase];
        }
    }

    /// <summary>resource/ini/vidicon.ini: per-scene camera class ([little]/[big]/[huge]) and per-model ship cameras.</summary>
    public static class Vidicon
    {
        public struct Settings { public float MinDistance, DefaultDistance, MaxDistance, MinPitch, MaxPitch, DefaultPitch, Height; }

        static IniFile _ini;

        /// <summary>Angles in the file are milliradians (500 = 28.6 deg, 1200 = 68.8 deg).</summary>
        public static Settings For(string sceneClass, int model)
        {
            _ini ??= VcoIni.Load("ini/vidicon.ini");
            if (model != 0 && string.IsNullOrEmpty(sceneClass)) sceneClass = "huge";
            var cls = _ini?.GetSection(string.IsNullOrEmpty(sceneClass) ? "big" : sceneClass) ?? _ini?.GetSection("big");
            var s = new Settings
            {
                MaxDistance = VcoIni.F(cls, "MaxDistance", 12),
                MaxPitch = VcoIni.F(cls, "MaxAngle", 1200) / 1000f * Mathf.Rad2Deg,
                MinPitch = VcoIni.F(cls, "MinAngle", 500) / 1000f * Mathf.Rad2Deg,
                MinDistance = 3, DefaultDistance = 0, DefaultPitch = 0, Height = 1.6f,
            };
            // [main] is the walking character's camera (MinDistance 1, DefaultDistance 11.0141, DefaultAngle 681, CameraH 2)
            var m = model != 0 ? _ini?.GetSection(model.ToString()) : _ini?.GetSection("main");
            if (m != null)
            {
                s.MinDistance = VcoIni.F(m, "MinDistance", s.MinDistance);
                s.DefaultDistance = VcoIni.F(m, "DefaultDistance", 0);
                s.DefaultPitch = VcoIni.F(m, "DefaultAngle", 0) / 1000f * Mathf.Rad2Deg;
                s.Height = VcoIni.F(m, "CameraH", s.Height);
            }
            return s;
        }
    }
}

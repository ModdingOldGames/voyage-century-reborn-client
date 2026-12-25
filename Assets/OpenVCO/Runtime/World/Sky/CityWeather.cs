using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Core;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The weather of the city the player is in, for everything that reacts to it (townsfolk, beggars, strays, gulls).
    /// Client side and read only; the server decides the weather, the same for every player and every district of a city
    /// (docs/city-weather.md in the server repo). "Outside" values also hold inside a tavern or church (guests come in wet,
    /// the priest hears the rain); the plain ones are 0 / false indoors, at sea and in the holiday snow.
    /// Main thread only, except RoofsKnown, Indoors and Sheltered.
    /// </summary>
    public static class CityWeather
    {
        const float RainsUntil = 0.05f, HeavyUntil = 0.45f;

        static WeatherNow _now = new WeatherNow { RainIn = -1f };
        static bool _raining, _heavy, _rising;
        static volatile bool _indoors, _known;
        static volatile RoofMap _roofs;
        static int _group, _seq;
        static float _ticked = -100f;
        /// <summary>The server's spells of this city, times relative to ReadAt (GameClock.Seconds); null: no city weather here.</summary>
        internal static IReadOnlyList<WeatherSpell> Spells { get; private set; }
        internal static double ReadAt { get; private set; }

        /// <summary>Rain at 0..1 by strength (drizzle up to .25, rain about .5, heavy rain and thunderstorms from .7), eased.</summary>
        public static float RainAmount => Indoors ? 0f : RainOutside;

        /// <summary>The city's rain, indoors too.</summary>
        public static float RainOutside => _now.Rain;

        /// <summary>Mist in the streets 0..1, eased; none indoors.</summary>
        public static float Mist => Indoors ? 0f : _now.Mist;

        /// <summary>It rains here: on from .12, off below .05, so everybody switches at the same moment.</summary>
        public static bool Raining => _raining && !Indoors;

        /// <summary>Rain that sends everybody off the street: on from .6, off below .45.</summary>
        public static bool HeavyRain => _heavy && !Indoors;

        /// <summary>Few clouds and no rain near: weather to praise. False where there is no city weather.</summary>
        public static bool Fair => Spells != null && !_raining && _now.Clouds < 0.35f && RainWarning < 0f;

        /// <summary>A thunderstorm is over the city (indoors too).</summary>
        public static bool Thunder => _now.Thunder > 0.5f;

        /// <summary>Wet ground 0..1: rises in the rain, dries for some minutes after it.</summary>
        public static float Wetness => Indoors ? 0f : _now.Wet;

        /// <summary>Real seconds until rain starts, 0 while it rains, -1 when none is near.</summary>
        public static float RainWarning => _raining ? 0f : _now.RainIn > 0f ? _now.RainIn : _now.RainIn == 0f && _rising ? 0f : -1f;

        /// <summary>The town's clock, 0..24, running smoothly (one game hour is one real minute).</summary>
        public static float HourF => SceneEnvironment.Instance != null ? SceneEnvironment.Instance.HourF : 12f;

        public static bool Indoors => _indoors;

        /// <summary>The roofs of the current scene are read: false from every scene change until its map is there (up to
        /// some tenths of a second). Any thread may ask.</summary>
        public static bool RoofsKnown => _known;

        /// <summary>A roof, arch, awning or thick tree is over the point: no rain falls there. False while RoofsKnown is
        /// false, always true indoors. Any thread may ask.</summary>
        public static bool Sheltered(Vector3 at)
        {
            if (_indoors) return true;
            var roofs = _roofs;
            return roofs != null && roofs.Sheltered(at.x, at.y, at.z);
        }

        /// <summary>A thunder clap reaches the player: where the lightning struck, and its loudness 0..1.</summary>
        public static event Action<Vector3, float> ThunderClap;

        internal static void Clap(Vector3 at, float loud) => ThunderClap?.Invoke(at, loud);

        // ---- for the sky, the rain and the sound (SceneEnvironment, CityWeatherFx, CityWeatherSound) -----------------------

        internal static WeatherNow Now => _now;
        /// <summary>The server sends weather for this scene.</summary>
        internal static bool Active => Spells != null;
        /// <summary>The game still runs in the world (a logout ends the sound of the rain).</summary>
        internal static bool Alive => Time.unscaledTime - _ticked < 5f;
        internal static RoofMap Roofs => _roofs;

        /// <summary>A scene is bound: its roofs are read on a worker thread.</summary>
        internal static void SceneChanged(int sceneId, bool indoors, bool openSea)
        {
            int seq = ++_seq;
            _known = false;
            _roofs = null;
            _indoors = indoors;
            if (indoors || openSea) { _known = true; return; }
            string path = ClientConfig.Current.ClientPath;
            Task.Run(() =>
            {
                RoofMap map = null;
                try { map = RoofMap.Get(path, sceneId); }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] roofs of " + sceneId + ": " + e.Message); }
                if (seq != _seq) return;
                _roofs = map;
                _known = true;
            });
        }

        /// <summary>Every frame. The values follow the server's curve; a GM's sudden change eases in over some seconds, a new
        /// city's weather is there at once.</summary>
        internal static void Tick(IReadOnlyList<WeatherSpell> spells, double readAt, int sceneId)
        {
            Spells = spells;
            ReadAt = readAt;
            bool snap = sceneId / 1000 != _group || Time.unscaledTime - _ticked > 20f;
            _group = sceneId / 1000;
            _ticked = Time.unscaledTime;
            var to = new WeatherNow { RainIn = -1f };
            _rising = false;
            if (spells != null)
            {
                double t = GameClock.Seconds - readAt;
                to = WeatherSpells.At(spells, t);
                _rising = to.Rain > 0f && WeatherSpells.At(spells, t + 4).Rain > to.Rain;
            }
            float step = snap ? 10f : Time.unscaledDeltaTime * 0.12f;
            _now.Clouds = Mathf.MoveTowards(_now.Clouds, to.Clouds, step);
            _now.Rain = Mathf.MoveTowards(_now.Rain, to.Rain, step);
            _now.Thunder = Mathf.MoveTowards(_now.Thunder, to.Thunder, step);
            _now.Mist = Mathf.MoveTowards(_now.Mist, to.Mist, step);
            _now.Wind = Mathf.MoveTowards(_now.Wind, to.Wind, step);
            _now.Wet = Mathf.MoveTowards(_now.Wet, to.Wet, step);
            _now.RainIn = to.RainIn;
            _now.State = to.State;
            _raining = _raining ? _now.Rain >= RainsUntil : _now.Rain > WeatherSpells.RainsFrom;
            _heavy = _heavy ? _now.Rain >= HeavyUntil : _now.Rain > WeatherSpells.HeavyFrom;
        }

        /// <summary>For checks (AgentBridge "weather").</summary>
        public static string Describe() => Spells == null ? "no city weather here"
            : FormattableString.Invariant($"{_now.State} clouds {_now.Clouds:0.00} rain {_now.Rain:0.00} thunder {_now.Thunder:0.00} mist {_now.Mist:0.00} wind {_now.Wind:0.00} wet {_now.Wet:0.00} warning {RainWarning:0} indoors {Indoors} raining {Raining} heavy {HeavyRain} roofs {(_known ? _roofs != null ? _roofs.Width + "x" + _roofs.Height : "none" : "reading")} spells {Spells.Count}");
    }
}

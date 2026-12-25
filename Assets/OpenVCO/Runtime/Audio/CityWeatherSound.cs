using System;
using System.Collections.Generic;
using System.Text;
using OpenVCO.Protocol;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>
    /// The sound of the city weather, from the player's own 0.70 files (WeatherSound.ini): rain se2003 (light), se2004, se2005
    /// (heavy), wind se2006 / se2007, thunder se2008-se2011. The loops belong to no scene: they run on over a map change and only
    /// their loudness and muffling glide, so a tavern door closes on the rain. Indoors everything is faint and dull (a low-pass
    /// filter). Follows the SET SOUND effects volume.
    /// </summary>
    public sealed class CityWeatherSound : MonoBehaviour
    {
        /// <summary>Share of the outdoor loudness left indoors, and the highest pitch (Hz) that comes through walls.</summary>
        public static float IndoorShare = 0.4f, IndoorCutoff = 900f;
        /// <summary>Loudness of the thunder against its files (se2008 and se2011 are recorded near full scale), and the share of
        /// it left indoors.</summary>
        public static float ThunderGain = 0.65f, ThunderIndoors = 0.3f;
        /// <summary>The 0.70 rain and wind files are recorded some 10 dB below its music, and a source cannot play a file louder
        /// than it is; this lifts them (Lift).</summary>
        public static float LoopGain = 1.6f;
        const float Open = 21000f;

        public static CityWeatherSound Instance { get; private set; }

        sealed class Loop
        {
            public string Id;
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public float Volume, Silent;
            public Func<float> Wanted;
        }

        sealed class Lift : MonoBehaviour
        {
            void OnAudioFilterRead(float[] data, int channels)
            {
                float gain = LoopGain;
                for (int i = 0; i < data.Length; i++) data[i] *= gain;
            }
        }

        struct Clap { public float At, Metres, Bearing; public int Seed; }

        readonly List<Loop> _loops = new List<Loop>();
        readonly List<Clap> _claps = new List<Clap>();
        readonly AudioSource[] _thunder = new AudioSource[3];
        int _nextThunder;
        float _inside;
        public int Thunders { get; private set; }
        string _last = "-";

        public static CityWeatherSound Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO City weather sound]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CityWeatherSound>();
            return Instance;
        }

        void Awake()
        {
            Add("SE2003", () => Peak(Rain, 0.02f, 0.2f, 0.55f));
            Add("SE2004", () => Peak(Rain, 0.15f, 0.55f, 0.95f) * 0.95f);
            Add("SE2005", () => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.9f, Rain)));
            Add("SE2006", () => Peak(Wind, 0.2f, 0.65f, 1f) * 0.45f);
            Add("SE2007", () => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, Wind)) * 0.6f);
        }

        void Add(string id, Func<float> wanted) => _loops.Add(new Loop { Id = id, Wanted = wanted });

        static float Rain => CityWeather.Alive ? CityWeather.RainOutside : 0f;
        static float Wind => CityWeather.Alive && CityWeather.Active ? CityWeather.Now.Wind : 0f;

        /// <summary>0 below from, 1 at top, fading out towards 0 at to.</summary>
        static float Peak(float x, float from, float top, float to) =>
            x <= top ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, top, x)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(top, to, x));

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _inside = Mathf.MoveTowards(_inside, CityWeather.Indoors ? 1f : 0f, dt / 1.5f);
            float share = Mathf.Lerp(1f, IndoorShare, _inside);
            float cutoff = Open * Mathf.Pow(IndoorCutoff / Open, _inside);
            foreach (var loop in _loops)
            {
                float to = loop.Wanted();
                loop.Volume = Mathf.MoveTowards(loop.Volume, to, dt / 2.5f);
                if (loop.Volume <= 0f)
                {
                    loop.Silent += dt;
                    if (loop.Source != null && loop.Source.isPlaying && loop.Silent > 5f) loop.Source.Pause();
                    if (loop.Source != null) loop.Source.volume = 0f;
                    continue;
                }
                loop.Silent = 0f;
                if (loop.Source == null)
                {
                    var bed = SoundBank.Bed(SoundBank.Get(loop.Id));
                    var clip = bed != null ? bed : SoundBank.PickClip(SoundBank.Get(loop.Id));
                    if (clip == null) continue;
                    loop.Source = Source(loop.Id, out loop.Filter);
                    loop.Source.gameObject.AddComponent<Lift>();
                    loop.Source.clip = clip;
                    loop.Source.loop = true;
                    if (bed == null) loop.Source.time = UnityEngine.Random.Range(0f, clip.length * 0.9f);
                    loop.Source.Play();
                }
                else if (!loop.Source.isPlaying) loop.Source.UnPause();
                loop.Source.volume = loop.Volume * share * VcoAudio.SfxVolume;
                Muffle(loop.Filter, cutoff);
            }
            for (int i = _claps.Count - 1; i >= 0; i--)
            {
                if (Time.time < _claps[i].At) continue;
                var clap = _claps[i];
                _claps.RemoveAt(i);
                if (CityWeather.Alive) Play(clap);
            }
        }

        /// <summary>The thunder of a stroke, when its sound arrives.</summary>
        public void Thunder(LightningStroke stroke) =>
            _claps.Add(new Clap { At = Time.time + stroke.ThunderDelay, Metres = stroke.Metres, Bearing = stroke.Bearing, Seed = stroke.Seed });

        void Play(Clap clap)
        {
            // se2008 and se2011 are the hard claps (and much louder files), se2009 and se2010 long rolls
            bool near = clap.Metres < 1800f, odd = (clap.Seed & 1) != 0;
            string id = near ? odd ? "SE2008" : "SE2011" : odd ? "SE2009" : "SE2010";
            float file = id == "SE2011" ? 0.55f : id == "SE2008" ? 0.75f : 0.95f;
            var clip = SoundBank.PickClip(SoundBank.Get(id));
            float loud = Mathf.Clamp01(1.15f / (1f + Mathf.Pow(clap.Metres / 2200f, 1.4f)));
            Vector3 ear = VcoAudio.ListenerPosition;
            CityWeather.Clap(ear + Quaternion.Euler(0f, clap.Bearing, 0f) * Vector3.forward * clap.Metres, loud);
            if (clip == null) return;
            int n = _nextThunder = (_nextThunder + 1) % _thunder.Length;
            AudioLowPassFilter filter;
            if (_thunder[n] == null) _thunder[n] = Source("thunder " + n, out filter);
            else filter = _thunder[n].GetComponent<AudioLowPassFilter>();
            var s = _thunder[n];
            s.Stop();
            s.clip = clip;
            s.volume = loud * file * ThunderGain * Mathf.Lerp(1f, ThunderIndoors, _inside) * VcoAudio.SfxVolume;
            // the air swallows the high notes of a far clap, the walls most of the rest
            float cutoff = Mathf.Lerp(9000f, 700f, Mathf.Clamp01(clap.Metres / 6000f));
            Muffle(filter, Mathf.Lerp(cutoff, Mathf.Min(cutoff, 450f), _inside));
            var cam = Camera.main;
            float side = cam != null ? Mathf.DeltaAngle(cam.transform.eulerAngles.y, clap.Bearing) : 0f;
            s.panStereo = Mathf.Sin(side * Mathf.Deg2Rad) * 0.45f;
            s.pitch = Mathf.Lerp(0.92f, 1.04f, ((clap.Seed >> 3) & 255) / 255f);
            s.Play();
            Thunders++;
            _last = FormattableString.Invariant($"{id} {clap.Metres:0} m volume {s.volume:0.00} cutoff {filter.cutoffFrequency:0}");
        }

        AudioSource Source(string name, out AudioLowPassFilter filter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.priority = 40;
            filter = go.AddComponent<AudioLowPassFilter>();
            filter.lowpassResonanceQ = 1f;
            return s;
        }

        static void Muffle(AudioLowPassFilter filter, float cutoff)
        {
            filter.cutoffFrequency = cutoff;
            filter.enabled = cutoff < Open * 0.95f;
        }

        /// <summary>For checks (AgentBridge "weather"): every loop with its volume, muffling and place in the file.</summary>
        public string Describe()
        {
            var b = new StringBuilder("sound inside ").Append(_inside.ToString("0.00"));
            foreach (var l in _loops)
                if (l.Source != null)
                    b.Append(FormattableString.Invariant($" | {l.Id} {(l.Source.isPlaying ? "on" : "off")} volume {l.Source.volume:0.000} cutoff {(l.Filter.enabled ? l.Filter.cutoffFrequency : 0):0} at {l.Source.time:0.0}s"));
            return b.Append(" | thunder ").Append(Thunders).Append(" waiting ").Append(_claps.Count).Append(" last ").Append(_last).ToString();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}

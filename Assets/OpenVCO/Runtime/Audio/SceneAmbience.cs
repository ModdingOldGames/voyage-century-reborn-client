using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>
    /// Scene ambience. Scene INIs list an invisible "sound" / "sound1" model; its GM labels are named after soundlist.ini
    /// entries (e.g. Athens Port day/3/sound1.gm: SE4008 SE4009 SE4013 SE4049 SE4050 SE4053 SE4054) and placed in world
    /// coordinates. Time-of-day variants live in MODELPATH/day|night/&lt;n&gt;/ (n = 3 or 4: weather folders, the WeatherType
    /// 3 sunny / 4 cloudy). Looping entries play continuously at their label (as seamless beds, server repo docs/voices.md); the others repeat after a random min_time ..
    /// max_time pause. At sea come the rush of the sea under way (SE5255 "sailing at sea"), softly the water along the hull (SE5102;
    /// next to nothing on the high seas, where the open wind SE4064 blows) and seagulls (SE5028).
    /// </summary>
    public sealed class SceneAmbience : MonoBehaviour
    {
        public static SceneAmbience Instance { get; private set; }

        sealed class Emitter
        {
            public SoundEntry Entry;
            public Vector3 Position;
            public AudioSource Loop;
            /// <summary>Runs on without a pause: the loops of soundlist.ini, and the crowd and the water it lets break in and off (SoundBed).</summary>
            public bool Bed => Entry.Loop || OpenVCO.Formats.Audio.SoundBed.Wanted(Entry.Id, false);
            public float Next;
            /// <summary>Of a room of our own: how far it is heard (0 = as the sound says), and whether it is there now.</summary>
            public float Radius;
            public Func<bool> On;
        }

        /// <summary>Loudness of a sound which the original plays now and then, and which is there all the time here.</summary>
        const float AlwaysThere = 0.75f;

        readonly List<Emitter> _emitters = new List<Emitter>();
        SceneDefinition _scene;
        int _sceneId;
        bool _night;
        int _weatherFolder;
        bool _sea;
        // AUDIO-08: the short slap of water along a hull (SE5102) ran alone at 0.7 on every sea, at anchor as well
        AudioSource _hull, _rush, _wind;
        float _way;
        const float HullAtRest = 0.08f, HullUnderWay = 0.2f, HullHighSeas = 0.04f, Rush = 0.55f, HighWind = 0.9f;
        float _nextGull;
        public int Emitters => _emitters.Count;
        public int ActiveLoops { get { int n = 0; foreach (var e in _emitters) if (e.Loop != null) n++; return n; } }

        public static SceneAmbience Bind(int sceneId, SceneDefinition scene)
        {
            if (Instance == null)
            {
                var go = new GameObject("[OpenVCO Ambience]");
                Instance = go.AddComponent<SceneAmbience>();
            }
            Instance.SetScene(sceneId, scene);
            return Instance;
        }

        public void SetScene(int sceneId, SceneDefinition scene)
        {
            _sceneId = sceneId;
            _scene = scene;
            // Ports also have IsSea set for the water renderer. Only a sailing player
            // gets the ship-water loop and extra gulls. Keep the port's own GM emitters.
            _sea = scene != null && UI.UiData.AtSea;
            _night = IsNight();
            _weatherFolder = WeatherFolder();
            Rebuild();
            var audio = VcoAudio.Ensure();
            audio.PeaceMusic = scene?.PeaceMusic?.Trim();
            audio.BattleMusic = scene?.BattleMusic?.Trim();
            audio.SetPlan(OpenVCO.Formats.Audio.MusicPlan.For(sceneId));
            audio.RestartMusic();
        }

        static bool IsNight() => SceneEnvironment.Instance != null && SceneEnvironment.Instance.Darkness > 0.5f;

        static int WeatherFolder() => CityWeather.Raining || (SceneEnvironment.Instance != null && SceneEnvironment.Instance.Weather == 4) ? 4 : 3;

        void Clear()
        {
            var a = VcoAudio.Instance;
            foreach (var e in _emitters) if (e.Loop != null && a != null) a.StopLoop(e.Loop);
            _emitters.Clear();
            if (a != null) { a.StopLoop(_hull); a.StopLoop(_rush); a.StopLoop(_wind); }
            _hull = _rush = _wind = null;
        }

        void Rebuild()
        {
            Clear();
            if (_scene == null) return;
            var loc = VcoAssets.Instance.Locator;
            foreach (var entry in _scene.Models)
            {
                if (entry.FileName == null || !entry.FileName.StartsWith("sound", StringComparison.OrdinalIgnoreCase)) continue;
                string path = loc.FindModel(entry.ModelFile);
                if (path == null)
                {
                    string tod = _night ? "night" : "day";
                    foreach (int n in new[] { _weatherFolder, 3, 4 })
                    {
                        path = loc.Find(ScenePaths.Combine("MODELS", entry.ModelPath, tod, n.ToString(), entry.FileName + ".GM"))
                               ?? loc.Find(ScenePaths.Combine("MODELS", entry.ModelPath, "day", n.ToString(), entry.FileName + ".GM"));
                        if (path != null) break;
                    }
                }
                if (path == null) continue;
                GmModel gm;
                try { gm = GmModel.Load(path); }
                catch (Exception) { continue; }
                foreach (var label in gm.Labels)
                {
                    var e = SoundBank.Get(label.Name) ?? SoundBank.Get(label.NodeName);
                    if (e == null) continue;
                    var p = label.Position;
                    _emitters.Add(new Emitter
                    {
                        Entry = e,
                        Position = new Vector3(p.X, p.Y, p.Z),
                        Next = Time.time + UnityEngine.Random.Range(1f, 8f),
                    });
                }
            }
            if (Rooms.RoomView.Current && Rooms.RoomView.Current.Model.File.Room == _sceneId)
                foreach (var (sound, at, radius, on) in Rooms.RoomView.Current.Sounds())
                    if (SoundBank.Get(sound) is SoundEntry entry) _emitters.Add(new Emitter { Entry = entry, Position = at, Radius = radius, On = on, Next = Time.time + UnityEngine.Random.Range(1f, 8f) });
            if (Rooms.TrailView.Current && Rooms.TrailView.Current.Trail.Scene == _sceneId)
                foreach (var (sound, at, radius) in Rooms.TrailView.Current.Sounds())
                    if (SoundBank.Get(sound) is SoundEntry entry) _emitters.Add(new Emitter { Entry = entry, Position = at, Radius = radius, Next = Time.time + UnityEngine.Random.Range(1f, 8f) });
            foreach (var (sound, at, radius, on) in Rooms.CampView.Sounds(_sceneId))
                if (SoundBank.Get(sound) is SoundEntry entry) _emitters.Add(new Emitter { Entry = entry, Position = at, Radius = radius, On = on, Next = Time.time + UnityEngine.Random.Range(1f, 8f) });
            if (_sea)
            {
                var audio = VcoAudio.Ensure();
                _hull = audio.PlayLoop("SE5102", null, null, OnHighSeas ? HullHighSeas : HullAtRest);
                _rush = audio.PlayLoop("SE5255", null, null, 0f);
                _wind = OnHighSeas ? audio.PlayLoop("SE4064", null, null, HighWind) : null;
                TendSea(audio, 0f);
            }
            _nextGull = Time.time + UnityEngine.Random.Range(4f, 10f);
            Debug.Log($"[OpenVCO] ambience scene {_sceneId}: {_emitters.Count} emitters ({(_night ? "night" : "day")}/{_weatherFolder}), sea {_sea}, music {_scene.PeaceMusic}/{_scene.BattleMusic}");
        }

        static bool OnHighSeas => UI.UiData.Self != null && UI.UiData.Self.Kind == OpenVCO.Protocol.ObjectKind.OceanSelf;

        /// <summary>The sea is heard by the way the own ship makes: two seconds from anchor to full sail and back.</summary>
        void TendSea(VcoAudio audio, float seconds)
        {
            var self = UI.UiData.Self;
            bool moving = self != null && self.IsMoving(OpenVCO.Client.GameClient.Now);
            _way = Mathf.MoveTowards(_way, moving ? 1f : 0f, seconds * 0.5f);
            audio.SetLoopVolume(_rush, Rush * _way);
            audio.SetLoopVolume(_hull, OnHighSeas ? HullHighSeas : Mathf.Lerp(HullAtRest, HullUnderWay, _way));
        }

        void Update()
        {
            if (_scene == null) return;
            bool night = IsNight();
            int folder = WeatherFolder();
            if (night != _night || folder != _weatherFolder) { _night = night; _weatherFolder = folder; Rebuild(); return; }
            var a = VcoAudio.Ensure();
            var lp = VcoAudio.ListenerPosition;
            foreach (var e in _emitters)
            {
                var conf = e.Entry.Config ?? new SoundConfig();
                float range = conf.Is3D ? conf.MaxDistance : 60f;
                float d2 = (lp - e.Position).sqrMagnitude;
                if (e.Radius > 0f) range = Mathf.Min(range, e.Radius);
                if (e.On != null && !e.On()) { if (e.Loop != null) { a.StopLoop(e.Loop); e.Loop = null; } continue; }
                if (e.Bed)
                {
                    // keep real voices only for loops in earshot
                    if (e.Loop == null && d2 < range * range * 1.1f) e.Loop = a.PlayLoop(e.Entry.Id, e.Position, null, e.Entry.Loop ? 1f : AlwaysThere);
                    else if (e.Loop != null && d2 > range * range * 1.4f) { a.StopLoop(e.Loop); e.Loop = null; }
                    continue;
                }
                if (Time.time < e.Next || a.Hushed) continue;
                float min = e.Entry.MinTime > 0 ? e.Entry.MinTime / 1000f : 10f;
                float max = e.Entry.MaxTime > 0 ? Mathf.Min(e.Entry.MaxTime / 1000f, 300f) : 25f;
                e.Next = Time.time + UnityEngine.Random.Range(min, Mathf.Max(min, max));
                if (d2 < range * range) a.Play(e.Entry.Id, e.Position);
            }
            if (_sea) TendSea(a, Time.deltaTime);
            if (_sea && Time.time >= _nextGull && !a.Hushed)
            {
                _nextGull = Time.time + UnityEngine.Random.Range(8f, 22f);
                if (SceneEnvironment.Instance == null || SceneEnvironment.Instance.Darkness < 0.6f)
                    a.Play("SE5028", lp + new Vector3(UnityEngine.Random.Range(-25f, 25f), 12f, UnityEngine.Random.Range(-25f, 25f)));
            }
        }

        void OnDestroy()
        {
            Clear();
            if (Instance == this) Instance = null;
        }
    }
}

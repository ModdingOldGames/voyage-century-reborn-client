// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/sound_service (3D roll-off), GPL-3.0
using System;
using System.Collections;
using System.Collections.Generic;
using OpenVCO.Core;
using OpenVCO.Formats.Audio;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.Networking;

namespace OpenVCO.Audio
{
    /// <summary>
    /// Sound and music for the remake, from the install (SoundBank tables, resource/sound files). One-shots come from a voice
    /// pool limited per sound by its class's MaxPlay; positional classes (DSBCAPS_CTRL3D) use a linear roll-off between the
    /// class's MinDistance and MaxDistance and are muted beyond it (DSBCAPS_MUTE3DATMAXDISTANCE); the listener is the main
    /// camera. Music (.ogg, streamed) loops and cross-fades: 1025_1.ogg on the front end (Login.dll), the scene's SOUNDPEACE in
    /// the world and SOUNDATTACK while the player fights (GameProj.dll reads both keys). Volumes follow the Control Panel's
    /// SET SOUND sliders (ClientConfig.SoundVolume / MusicVolume).
    /// </summary>
    public sealed class VcoAudio : MonoBehaviour
    {
        public const string LoginMusic = "1025_1.ogg";
        const float CombatHold = 20f, MusicFade = 2.5f;

        public static VcoAudio Instance { get; private set; }

        sealed class Voice
        {
            public AudioSource Source;
            public string Id;
            public Transform Follow;
            public float Base = 1f;
            public bool Owned; // a loop handed to a caller (not pooled)
            public AudioClip Bed;  // of its own: an endless bed (SoundBank.Bed)
            public float Swell = 1f, Phase; // a loop comes in and goes out softly
            public bool Leaving;
            public bool Placed; // it sounds from somewhere in the world, not from the window
        }

        readonly List<Voice> _voices = new List<Voice>();
        AudioSource _musicA, _musicB;
        string _musicWanted, _musicPlaying;
        /// <summary>The fade of each source, 0 to 1, and the gain of its track; the slider and the talk's dip come on top.</summary>
        float _fadeA, _fadeB, _gainA = 1f, _gainB = 1f;
        /// <summary>Tracks that take turns in this scene, with pauses (MusicPlan); null = PeaceMusic loops. And whether the wanted track is one of them.</summary>
        MusicTurn _turn;
        MusicPlan.Track _planned;

        /// <summary>Music and the murmur of the street step back for an NPC who speaks to the player, as far as his voice needs it. The switch is for checks.</summary>
        readonly TalkDip _dip = new TalkDip();
        public static bool Dips = true;
        /// <summary>The music as the player hears it without the dip, LUFS.</summary>
        float MusicNow => _musicA.isPlaying ? TalkDip.LoudnessOf(_musicA.clip != null ? _musicA.clip.name : null) + TalkDip.Decibels(_gainA * MusicVolume) : -80f;
        float _combatUntil = -100f, _nextListenerCheck;
        AudioListener _listener;
        string _craftId;
        float _craftUntil, _craftNext;
        Coroutine _musicLoad;
        readonly Dictionary<string, AudioClip> _music = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Scene music set by the world (SOUNDPEACE / SOUNDATTACK of the loaded scene).</summary>
        public string PeaceMusic, BattleMusic;
        public int Played { get; private set; }
        public string CurrentMusic => _musicPlaying;
        public bool InCombat => Time.time < _combatUntil;

        public static float SfxVolume => Mathf.Clamp01(ClientConfig.Current.SoundVolume / 100f);
        public static float MusicVolume => Mathf.Clamp01(ClientConfig.Current.MusicVolume / 100f);

        public static VcoAudio Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO Audio]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<VcoAudio>();
            return Instance;
        }

        void Awake()
        {
            _musicA = MakeMusicSource("musicA");
            _musicB = MakeMusicSource("musicB");
            var lgo = new GameObject("[OpenVCO Listener]");
            lgo.transform.SetParent(transform, false);
            _listener = lgo.AddComponent<AudioListener>();
            var capture = lgo.AddComponent<AudioCapture>();
            // -recordAudio <file.wav>: the whole session's mix to a WAV (recording runs that need the game's own sound)
            var args = Environment.GetCommandLineArgs();
            int ra = Array.IndexOf(args, "-recordAudio");
            if (ra >= 0 && ra + 1 < args.Length) Debug.Log("[OpenVCO] " + capture.Begin(args[ra + 1]));
        }

        /// <summary>
        /// Where the ear is: the player's character (at sea its ship), turned as the camera looks; the camera itself before
        /// there is a character. The 0.70 roll-off classes only make sense around the player: "act" sounds (swings, gathering,
        /// cries) are muted beyond 10 m and "voyage" (hull, sails) beyond 60 m, while the default cameras stand 8-14 m from
        /// the character on land and about 90 m from the ship at sea, so a camera-mounted ear never heard the player's own
        /// actions or ship (inferred from soundconfig.ini and cam.ini; the listener call in Sound.dll was not traced).
        /// </summary>
        public static Vector3 ListenerPosition
        {
            get
            {
                if (Instance != null && Instance._listener != null) return Instance._listener.transform.position;
                var cam = Camera.main;
                return cam != null ? cam.transform.position : Vector3.zero;
            }
        }

        static Transform SelfTransform()
        {
            var flow = GameFlow.Instance;
            if (flow == null || flow.State != FlowState.InWorld) return null;
            var me = OpenVCO.UI.UiData.Self;
            var w = WorldController.Instance;
            var v = me != null && w != null ? w.ViewOf(me.Id) : null;
            return v != null ? v.transform : null;
        }

        void PlaceListener()
        {
            if (_listener == null) return;
            var cam = Camera.main;
            var self = SelfTransform();
            var t = _listener.transform;
            if (self != null) t.position = self.position + Vector3.up * 1.5f;
            else if (cam != null) t.position = cam.transform.position;
            t.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
            if (Time.unscaledTime >= _nextListenerCheck)
            {
                // one ear only: the scene camera's listener (SampleScene Main Camera) is switched off
                _nextListenerCheck = Time.unscaledTime + 1f;
                foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                    if (l != _listener && l.enabled) l.enabled = false;
                if (!_listener.enabled) _listener.enabled = true;
            }
        }

        void LateUpdate() => PlaceListener();

        // ---- crafting ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// The work sound of a production skill while the Compose window's timer runs (MakingItemTimer): soundlist.ini
        /// SE5260 "冶炼技能特技声" (smelting) for Foundry and ore smelting, SE5261 "合成技能锯木声" (sawing) for Shipbuilding
        /// and timber, SE5262 "炼金技能声" (alchemy) for Alchemy. The 0.70 files hold these sounds but no trigger for them
        /// was found in the .ani events, the ini files or the DLL strings, so the pairing with the timer is an estimate.
        /// Sewing has no sound in the data. Null: no sound for that skill.
        /// </summary>
        public static string CraftSoundOf(string skill) => skill switch
        {
            "SKILL_FOUNDRY" or "SKILL_MINING" => "SE5260",
            "SKILL_SHIPBUILDING" or "SKILL_LUMBER" => "SE5261",
            "SKILL_ALCHEMY" => "SE5262",
            _ => null,
        };

        /// <summary>The compose timer started (milliseconds) for an article of this skill.</summary>
        public void BeginCraft(string skill, int milliseconds)
        {
            _craftId = CraftSoundOf(skill);
            _craftUntil = Time.time + Mathf.Max(0.5f, milliseconds / 1000f);
            _craftNext = Time.time;
        }

        public void EndCraft() => _craftId = null;

        public string CraftSound => _craftId != null && Time.time < _craftUntil ? _craftId : null;

        void UpdateCraft()
        {
            if (_craftId == null || Time.time < _craftNext) return;
            if (Time.time >= _craftUntil) { _craftId = null; return; }
            var self = SelfTransform();
            var s = Play(_craftId, self != null ? self.position : (Vector3?)null, self);
            float len = s != null && s.clip != null ? s.clip.length : 1f;
            _craftNext = Time.time + len + 0.4f;
        }

        AudioSource MakeMusicSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.priority = 0; s.volume = 0f;
            return s;
        }

        // ---- effects ----------------------------------------------------------------------------------------------------

        /// <summary>UI sound (2D): "SE3018" etc.</summary>
        public static void Ui(string id) { if (!string.IsNullOrEmpty(id)) Ensure().Play(id); }

        /// <summary>UI click (button, tab, check box): the same 2D sound at ClientConfig.UiClickVolume. The original's
        /// clicks were inaudible in the audit recording (most of those files are not installed), so the default is low.</summary>
        public static void Click(string id)
        {
            float v = Mathf.Clamp01(ClientConfig.Current.UiClickVolume / 100f);
            if (!string.IsNullOrEmpty(id) && v > 0.001f) Ensure().Play(id, volume: v);
        }

        /// <summary>Effect number n (sound.ini / .ani "t, n, ..."): SE5000+n.</summary>
        public static AudioSource Effect(int n, Vector3? at = null, Transform follow = null) => Ensure().Play(SoundBank.EffectId(n), at, follow);

        /// <summary>Plays a sound once; null when unknown, missing, over its class's MaxPlay, or out of earshot.</summary>
        public AudioSource Play(string id, Vector3? at = null, Transform follow = null, float volume = 1f, SoundConfig heard = null)
        {
            var e = SoundBank.Get(id);
            if (e == null) return null;
            var conf = heard ?? e.Config ?? new SoundConfig(); // heard: a sound 0.70 has for the screen, at a place in the world
            bool spatial = conf.Is3D && (at != null || follow != null);
            Vector3 pos = follow != null ? follow.position : at ?? Vector3.zero;
            if (spatial && Listener(out var lp) && (lp - pos).sqrMagnitude > conf.MaxDistance * conf.MaxDistance) return null;
            int playing = 0;
            foreach (var v in _voices) if (!v.Owned && v.Id == e.Id && v.Source != null && v.Source.isPlaying) playing++;
            if (playing >= conf.MaxPlay) return null;
            var clip = SoundBank.PickClip(e);
            if (clip == null) return null;
            var voice = FreeVoice();
            Setup(voice, e, conf, spatial, pos, follow, volume);
            voice.Source.loop = false;
            voice.Source.clip = clip;
            voice.Source.Play();
            Played++;
            return voice.Source;
        }

        /// <summary>A looping sound kept until StopLoop (ambient beds, weather, burning ships). Null when unknown.</summary>
        public AudioSource PlayLoop(string id, Vector3? at = null, Transform follow = null, float volume = 1f)
        {
            var e = SoundBank.Get(id);
            if (e == null) return null;
            var bed = SoundBank.Bed(e);
            var clip = bed != null ? bed : SoundBank.PickClip(e);
            if (clip == null) return null;
            var conf = e.Config ?? new SoundConfig();
            var go = new GameObject("loop " + e.Id);
            go.transform.SetParent(transform, false);
            var voice = new Voice { Source = go.AddComponent<AudioSource>(), Owned = true, Bed = bed, Swell = 0f, Phase = UnityEngine.Random.Range(0f, 100f) };
            _voices.Add(voice);
            Setup(voice, e, conf, conf.Is3D && (at != null || follow != null), follow != null ? follow.position : at ?? Vector3.zero, follow, volume);
            voice.Source.loop = true;
            voice.Source.clip = clip;
            if (bed == null) voice.Source.time = UnityEngine.Random.Range(0f, clip.length * 0.9f);
            voice.Source.volume = 0f;
            voice.Source.Play();
            Played++;
            return voice.Source;
        }

        public void StopLoop(AudioSource s)
        {
            if (s == null) return;
            for (int i = _voices.Count - 1; i >= 0; i--)
                if (_voices[i].Source == s) { _voices[i].Leaving = true; _voices[i].Follow = null; return; }
            Destroy(s.gameObject);
        }

        /// <summary>Seconds a loop takes to come in and to go out.</summary>
        const float LoopIn = 1.5f, LoopOut = 0.8f;

        /// <summary>The slow life of a loop; false when it has gone out.</summary>
        bool Tend(Voice v)
        {
            float to = v.Leaving ? 0f : 1f;
            if (v.Swell != to)
            {
                v.Swell = Mathf.MoveTowards(v.Swell, to, Mathf.Min(Time.unscaledDeltaTime, 0.1f) / (v.Leaving ? LoopOut : LoopIn));
                if (v.Leaving && v.Swell <= 0f)
                {
                    Destroy(v.Source.gameObject);
                    if (v.Bed != null) Destroy(v.Bed);
                    return false;
                }
                v.Source.volume = Loud(v);
            }
            // at most 1 % higher or lower, so that nothing comes back exactly
            if (v.Bed != null) v.Source.pitch = 1f + 0.01f * Mathf.Sin((Time.unscaledTime + v.Phase) * 0.17f);
            return true;
        }

        /// <summary>The street steps back for a talk: its endless beds (crowd, water) a little, a single sound more. Windows and buttons do not.</summary>
        float Loud(Voice v) => v.Base * v.Swell * (v.Bed != null ? _dip.Street : v.Placed ? _dip.Single : 1f) * SfxVolume;

        /// <summary>An NPC speaks to the player, or did a moment ago: nothing new begins to sound in the street by itself.</summary>
        public bool Hushed => _dip.Street < 0.99f;

        /// <summary>Sets a loop's volume factor (0..1, before the SET SOUND volume).</summary>
        public void SetLoopVolume(AudioSource s, float volume)
        {
            foreach (var v in _voices)
                if (v.Source == s) { v.Base = volume; s.volume = Loud(v); return; }
        }

        Voice FreeVoice()
        {
            foreach (var v in _voices)
                if (!v.Owned && v.Source != null && !v.Source.isPlaying) return v;
            var go = new GameObject("voice");
            go.transform.SetParent(transform, false);
            var voice = new Voice { Source = go.AddComponent<AudioSource>() };
            voice.Source.playOnAwake = false;
            _voices.Add(voice);
            return voice;
        }

        void Setup(Voice v, SoundEntry e, SoundConfig conf, bool spatial, Vector3 pos, Transform follow, float volume)
        {
            var s = v.Source;
            v.Id = e.Id;
            v.Follow = follow;
            v.Base = e.Volume * volume * (conf.RandomVolume ? UnityEngine.Random.Range(0.6f, 1f) : 1f);
            v.Placed = spatial;
            s.volume = Loud(v);
            s.pitch = 1f;
            s.dopplerLevel = 0f;
            s.panStereo = !spatial && conf.RandomPan ? UnityEngine.Random.Range(-0.7f, 0.7f) : 0f;
            s.spatialBlend = spatial ? 1f : 0f;
            // DirectSound3D (Sound.dll [Listener] Rolloff 1, Storm sound_service): inverse distance, gain = min / max(d, min),
            // silent beyond the max distance (a shotwater splash 20..250 m is ~0.2 at 100 m; the linear ramp gave ~0.68)
            s.minDistance = conf.MinDistance;
            s.maxDistance = conf.MaxDistance;
            s.rolloffMode = AudioRolloffMode.Custom;
            s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, InverseRolloff(conf.MinDistance, conf.MaxDistance));
            s.priority = spatial ? 160 : 96;
            s.transform.position = pos;
        }

        static readonly System.Collections.Generic.Dictionary<long, AnimationCurve> Rolloffs = new System.Collections.Generic.Dictionary<long, AnimationCurve>();

        /// <summary>1/d roll-off as a Unity custom curve (x = distance / maxDistance): min / max(d, min), 0 past max.</summary>
        public static AnimationCurve InverseRolloff(float min, float max)
        {
            min = Mathf.Max(0.01f, min); max = Mathf.Max(min + 0.01f, max);
            long key = ((long)Mathf.RoundToInt(min * 100f) << 32) | (uint)Mathf.RoundToInt(max * 100f);
            if (Rolloffs.TryGetValue(key, out var c)) return c;
            var keys = new System.Collections.Generic.List<Keyframe>();
            const int n = 24;
            for (int i = 0; i <= n; i++)
            {
                // denser near the source, where 1/d bends most
                float x = Mathf.Pow(i / (float)n, 2f);
                float d = x * max;
                keys.Add(new Keyframe(x, Mathf.Min(1f, min / Mathf.Max(d, min))));
            }
            keys[keys.Count - 1] = new Keyframe(1f, 0f);
            c = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            Rolloffs[key] = c;
            return c;
        }

        static bool Listener(out Vector3 p)
        {
            p = ListenerPosition;
            return Instance != null && Instance._listener != null || Camera.main != null;
        }

        /// <summary>Re-applies the SET SOUND volumes to everything playing.</summary>
        public void ApplyVolumes()
        {
            foreach (var v in _voices) if (v.Source != null) v.Source.volume = Loud(v);
            AudioListener.volume = 1f;
        }

        // ---- music ------------------------------------------------------------------------------------------------------

        static OpenVCO.Formats.Ini.IniSection _systemSounds;
        static bool _systemLoaded;

        /// <summary>ini/window/systeminfo.ini [sound]: system message kind -> sound (3 skill up SE3009, 5/7 item gained SE3004,
        /// 6 item lost SE3005, 101 SE3018; 0/1 name SE3017/SE3016, which soundlist.ini comments out).</summary>
        public static void SystemSound(int kind)
        {
            if (!_systemLoaded) { _systemLoaded = true; _systemSounds = OpenVCO.World.VcoIni.Load("ini/window/systeminfo.ini")?.GetSection("sound"); }
            string id = _systemSounds?.Get(kind.ToString())?.Trim();
            if (!string.IsNullOrEmpty(id)) Ui(id);
        }

        /// <summary>The player attacked or was hit. The original never switched to the SOUNDATTACK track on that alone
        /// (second audit section 29: 1012/1024 were never opened in sea or land fights), so this only arms battle music
        /// while the server flags a battle (&lt;see cref="ServerBattle"/&gt;).</summary>
        public void NoteCombat() => _combatUntil = Time.time + CombatHold;

        /// <summary>Battle flag from the server: script "BattleMusic 1" / "BattleMusic 0", or a non-zero "BattleState"
        /// property on the player. No 1.21 server message is known to carry it, so battle music stays off unless a server
        /// sends one.</summary>
        public static bool ServerBattle;

        string _restartFor;

        /// <summary>Scene entered: the scene track starts again from the top, even when it is the track already playing
        /// (the original reopened 1005_1.ogg on every port / city change).</summary>
        public void RestartMusic() => _restartFor = _musicPlaying;

        /// <summary>The scene's tracks take turns; null = its one track loops.</summary>
        public void SetPlan(MusicPlan plan) => _turn = plan != null ? new MusicTurn(plan, () => UnityEngine.Random.value) : null;

        /// <summary>The constant gain of the track that is wanted now (MusicLevel): every town alike, a fight a little stronger.</summary>
        float GainOf(string file)
        {
            if (_planned != null) return _planned.Gain;
            var flow = GameFlow.Instance;
            bool world = flow != null && (flow.State == FlowState.InWorld || (flow.State == FlowState.Busy && flow.Previous == FlowState.InWorld));
            return MusicLevel.Gain(file, !world ? MusicLevel.Login : ServerBattle && file == BattleMusic ? MusicLevel.Battle : StormAtSea ? StormMix.Music : MusicLevel.Peace);
        }

        static bool StormAtSea => World.SceneEnvironment.Instance is World.SceneEnvironment sky && sky && sky.Fx && sky.Fx.StormAtSea;

        string WantedMusic()
        {
            _planned = null;
            var flow = GameFlow.Instance;
            bool world = flow != null && (flow.State == FlowState.InWorld || (flow.State == FlowState.Busy && flow.Previous == FlowState.InWorld));
            if (!world) return LoginMusic;
            if (ServerBattle && !string.IsNullOrEmpty(BattleMusic)) return BattleMusic;
            if (_turn != null) return (_planned = _turn.Wanted(Time.unscaledTime))?.File;
            return string.IsNullOrEmpty(PeaceMusic) ? null : PeaceMusic;
        }

        readonly float[] _heard = new float[512];
        string _heardTrack;
        float _heardVolume;

        /// <summary>Lets the dip know how loud the passage is, as it would sound without the dip; not while a track fades.</summary>
        void HearMusic()
        {
            string track = _musicA.isPlaying && _musicA.clip != null ? _musicA.clip.name : null;
            if (track != _heardTrack || MusicVolume != _heardVolume) { _heardTrack = track; _heardVolume = MusicVolume; _dip.Unheard(); }
            if (track == null || _fadeA < 1f || MusicVolume <= 0f) return;
            _musicA.GetOutputData(_heard, 0);
            float sum = 0f;
            foreach (float x in _heard) sum += x * x;
            _dip.Hear(sum / _heard.Length / (_dip.Music * _dip.Music), Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        IEnumerator LoadMusic(string file)
        {
            string path = SoundBank.SoundPath(file);
            if (path == null) { _music[file] = null; _musicLoad = null; yield break; }
            var type = path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? AudioType.OGGVORBIS : AudioType.WAV;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = true;
                yield return req.SendWebRequest();
                AudioClip clip = null;
                if (req.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(req);
                else Debug.LogWarning("[OpenVCO] music " + file + ": " + req.error);
                if (clip != null) clip.name = file;
                _music[file] = clip;
            }
            _musicLoad = null;
        }

        void Update()
        {
            // voices that follow a moving object (ships, actors)
            for (int i = 0; i < _voices.Count; i++)
            {
                var v = _voices[i];
                if (v.Source == null) { if (v.Bed != null) Destroy(v.Bed); _voices.RemoveAt(i--); continue; }
                if (v.Owned && !Tend(v)) { _voices.RemoveAt(i--); continue; }
                if (v.Follow != null && (v.Owned || v.Source.isPlaying)) v.Source.transform.position = v.Follow.position;
            }

            float street = _dip.Street;
            bool speaking = Dips && PeopleVoices.Talking;
            HearMusic();
            _dip.Step(Time.unscaledTimeAsDouble, Mathf.Min(Time.unscaledDeltaTime, 0.1f), speaking, speaking ? TalkDip.Need(MusicNow + _dip.Passage, PeopleVoices.Level) : 0f);
            if (_dip.Street != street)
            {
                foreach (var v in _voices) if ((v.Bed != null || v.Placed) && v.Source != null) v.Source.volume = Loud(v);
            }

            // music cross-fade
            _musicWanted = WantedMusic();
            // a track of a plan does not loop: at its end it is the next one's turn, or quiet
            if (_planned != null && _musicPlaying == _musicWanted && _restartFor == null && !AudioListener.pause && _musicA.clip != null && _musicA.clip.name == _musicPlaying && !_musicA.loop && !_musicA.isPlaying)
            {
                _turn.Ended(Time.unscaledTime);
                _musicPlaying = null;
                _musicWanted = WantedMusic();
            }
            if (_restartFor != null)
            {
                if (_restartFor == _musicWanted && _musicA.clip != null && _musicA.clip.name == _musicWanted) { _musicA.Stop(); _musicA.time = 0f; _musicA.loop = _planned == null; _gainA = GainOf(_musicWanted); _musicA.volume = _fadeA = 0f; _musicA.Play(); }
                _restartFor = null;
            }
            if (_musicWanted != _musicPlaying)
            {
                if (_musicWanted == null) _musicPlaying = null;
                else if (_music.TryGetValue(_musicWanted, out var clip))
                {
                    if (clip == null && _planned != null) _turn.Missing(_musicWanted);
                    if (clip != null)
                    {
                        (_musicA, _musicB) = (_musicB, _musicA); // A fades in, B fades out
                        (_fadeB, _gainB) = (_fadeA, _gainA);
                        _musicA.clip = clip;
                        _musicA.loop = _planned == null;
                        _gainA = GainOf(_musicWanted);
                        _musicA.volume = _fadeA = 0f;
                        _musicA.Play();
                    }
                    _musicPlaying = _musicWanted;
                }
                else if (_musicLoad == null) _musicLoad = StartCoroutine(LoadMusic(_musicWanted));
            }
            // the same track for peace and fight does not begin again, it only changes its loudness
            if (_musicPlaying != null && _musicPlaying == _musicWanted) _gainA = Mathf.MoveTowards(_gainA, GainOf(_musicWanted), Time.unscaledDeltaTime * 0.2f);
            float step = Time.unscaledDeltaTime / MusicFade;
            _fadeA = Mathf.MoveTowards(_fadeA, _musicPlaying != null && _musicA.clip != null && _musicA.clip.name == _musicPlaying ? 1f : 0f, step);
            _fadeB = Mathf.MoveTowards(_fadeB, 0f, step);
            _musicA.volume = _fadeA * _gainA * _dip.Music * MusicVolume;
            _musicB.volume = _fadeB * _gainB * _dip.Music * MusicVolume;
            if (_musicB.isPlaying && _fadeB <= 0f) _musicB.Stop();

            UpdateCraft();
        }

        public string Status()
        {
            int loops = 0, busy = 0;
            string once = "";
            foreach (var v in _voices) if (v.Source != null && v.Source.isPlaying) { if (v.Owned) loops++; else { busy++; once += " " + v.Id; } }
            var cfg = AudioSettings.GetConfiguration();
            var lp = ListenerPosition;
            var cam = Camera.main;
            string mute = "";
#if UNITY_EDITOR
            mute = " editorMute " + UnityEditor.EditorUtility.audioMasterMute;
#endif
            var cap = AudioCapture.Instance;
            return $"sounds {SoundBank.Count} clips {SoundBank.LoadedClips} played {Played} voices {_voices.Count} (one-shots playing {busy}{once}, loops {loops}) " +
                   $"music {_musicPlaying ?? "-"} (A {(_musicA.isPlaying ? _musicA.volume.ToString("0.00") : "off")} {(_musicA.clip != null ? _musicA.clip.name : "-")}) " +
                   $"dip {_dip.Depth:0.0} dB for {PeopleVoices.Level:0.0} over {MusicNow:0.0} LUFS +{_dip.Passage:0.0} turns {(_turn == null ? "-" : _planned == null ? "pause" : _planned.File)} combat {InCombat} battle {ServerBattle} sfx {SfxVolume:0.00} music {MusicVolume:0.00} craft {CraftSound ?? "-"}\n" +
                   $"listener {lp.x:0.0} {lp.y:0.0} {lp.z:0.0} on {(SelfTransform() != null ? "self" : "camera")} camDist {(cam != null ? Vector3.Distance(cam.transform.position, lp).ToString("0.0") : "-")} " +
                   $"AudioListener.volume {AudioListener.volume:0.00} paused {AudioListener.pause} rate {cfg.sampleRate} speakers {cfg.speakerMode}{mute}\n" +
                   (cap != null ? cap.Describe() : "no capture");
        }
    }
}

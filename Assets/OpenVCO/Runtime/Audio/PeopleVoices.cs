using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Core;
using OpenVCO.Formats.Audio;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.Networking;

namespace OpenVCO.Audio
{
    /// <summary>
    /// The voices of the townsfolk and the NPCs (server repo docs/voices.md): recorded clips of our own from
    /// StreamingAssets/OpenVCO/voices, listed in voices.csv; a row without its file is left out, without the folder nobody makes a
    /// sound. Who, when and which clip is VoiceDirector's; this plays it, one at a time, at the speaker, with the volume of the
    /// "Voices" slider. A voice is raised a little in the rain and lowered indoors, as the weather's own sound is.
    /// </summary>
    public sealed class PeopleVoices : MonoBehaviour
    {
        /// <summary>An NPC is speaking to the player, or about to: music and murmur step back (TalkDip).</summary>
        public static bool Talking => Instance != null && (Time.unscaledTime < Instance._talkSoon || Instance._talk && Instance._source.isPlaying);

        /// <summary>The loudness (LUFS) at which that NPC reaches the player: the slider, the place and the distance.</summary>
        public static float Level
        {
            get
            {
                if (Instance == null || Instance._talker == null) return TalkDip.Speech;
                float d = Vector3.Distance(VcoAudio.ListenerPosition, Instance._talker.position + Vector3.up * Instance._talkerHeight);
                return TalkDip.Speech + TalkDip.Decibels(Volume * (CityWeather.Indoors ? TalkIndoors : Talk) * Left(d));
            }
        }

        /// <summary>Half as loud at 1.7 times Near metres, nothing beyond Far; and the share of the slider's loudness in quiet weather outdoors and in a room.</summary>
        public static float Near = 3.5f, Far = 18f, Outdoors = 0.75f, Indoors = 0.55f;

        /// <summary>The share for who answers a click, and for a passer-by, who belongs to the noise of the street.</summary>
        public static float Beside = 0.76f, Passing = 0.55f;

        /// <summary>
        /// The loudness of an NPC in a talk, outdoors and in a room, as a share of the slider: 4.9 dB above 0.2.0 in dry weather, 2.4 dB in full
        /// rain (when 0.2.0 raised it already), 5.4 dB in a room.
        /// </summary>
        public static float Talk = 1f, TalkIndoors = 0.78f;

        public static PeopleVoices Instance { get; private set; }

        readonly Dictionary<string, AudioClip> _loaded = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        List<VoiceClip> _clips = new List<VoiceClip>();
        VoiceDirector _director;
        AudioSource _source;
        Transform _speaker;
        float _height;
        float _share = 1f;
        bool _talk;
        float _talkSoon, _talkerHeight;
        Transform _talker;
        int _turn;
        string _last = "-";
        int _played;

        /// <summary>Who lent the voices (the About page).</summary>
        public static string Authors
        {
            get
            {
                var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in Ensure()._clips) if (c.Author.Length > 0 && !c.Generated) names.Add(c.Author);
                return string.Join(", ", names);
            }
        }

        /// <summary>Some of the clips are spoken by AI voices (the About page says so).</summary>
        public static bool Generated => Ensure()._clips.Exists(c => c.Generated);

        public static string Folder => Path.Combine(Application.streamingAssetsPath, "OpenVCO", "voices");

        /// <summary>0 = the slider is at Off. A player who never touched it hears voices as loud as the other sounds.</summary>
        public static float Volume => Mathf.Clamp01(ClientConfig.Current.VoicePercent / 100f);

        public static PeopleVoices Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO Voices]");
            DontDestroyOnLoad(go);
            return Instance = go.AddComponent<PeopleVoices>();
        }

        void Awake()
        {
            var clips = _clips;
            try
            {
                string list = Path.Combine(Folder, VoiceBook.FileName);
                if (File.Exists(list)) clips.AddRange(VoiceBook.Parse(File.ReadAllText(list)));
                clips.RemoveAll(c => !File.Exists(Path.Combine(Folder, c.File)));
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] voices: " + e.Message); }
            _director = new VoiceDirector(clips, () => UnityEngine.Random.value);
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.dopplerLevel = 0f;
            _source.priority = 110;
            _source.minDistance = Near;
            _source.maxDistance = Far;
            _source.rolloffMode = AudioRolloffMode.Custom;
            _source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Fall());
            Debug.Log("[OpenVCO] voices: " + clips.Count + " clips");
        }

        /// <summary>Lets this person be heard now, if it is their turn; delay: seconds to wait first (a window's own sound).</summary>
        public static bool Say(int person, int model, VoiceMoment moment, bool asked, string tongue, float hour, Transform speaker, float height, float delay = 0f, bool seller = false)
        {
            if (speaker == null || Volume <= 0f) return false;
            var v = Ensure();
            var clip = v._director.Next(person, VoicePeople.Of(model), moment, asked, tongue ?? "", hour, Time.unscaledTimeAsDouble, seller, CityWeather.Fair);
            if (clip == null) return false;
            // the turn is taken at once; the length is put right when the file is there
            v._director.Began(person, clip, Time.unscaledTimeAsDouble, delay + 3f);
            v.StartCoroutine(v.Play(person, clip, moment, asked, speaker, height, delay));
            return true;
        }

        /// <summary>An NPC greets, or says goodbye, in words. Whoever is heard in the street breaks off for it.</summary>
        public static bool SayInTalk(int person, VoiceBody body, bool farewell, string tongue, float hour, Transform speaker, float height, float delay, bool seller, int place)
        {
            if (speaker == null || Volume <= 0f) return false;
            var v = Ensure();
            var clip = v._director.Talk(person, body, farewell, tongue, hour, Time.unscaledTimeAsDouble, seller, place);
            if (clip == null) return false;
            if (v._source.isPlaying) v._source.Stop();
            v._talkSoon = Time.unscaledTime + delay + .1f;
            v._talker = speaker;
            v._talkerHeight = height;
            v._director.Began(person, clip, Time.unscaledTimeAsDouble, delay + 3f, true);
            v.StartCoroutine(v.Play(person, clip, farewell ? VoiceMoment.Farewell : VoiceMoment.Greeting, true, speaker, height, delay, v._director.TalkVoice(person, body, tongue, place).Pitch));
            return true;
        }

        /// <summary>A soft fall from the first step on, without the edge of min / d: 0.9 at 1.8 m, 0.5 at 6 m, 0.3 at 10 m, gone at Far.</summary>
        static float Left(float d) => Mathf.SmoothStep(0f, 1f, (1f - d / Far) / 0.35f) / Mathf.Sqrt(1f + d * d / (Near * Near));

        static AnimationCurve Fall()
        {
            const int n = 24;
            var keys = new Keyframe[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float x = i / (float)n;
                keys[i] = new Keyframe(x, Left(x * Far));
            }
            var c = new AnimationCurve(keys);
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            return c;
        }

        IEnumerator Play(int person, VoiceClip row, VoiceMoment moment, bool asked, Transform speaker, float height, float delay, float talkPitch = 0f)
        {
            bool talk = talkPitch > 0f;
            int turn = ++_turn;
            float at = Time.unscaledTime + delay;
            if (!_loaded.TryGetValue(row.File, out var clip))
            {
                string path = Path.Combine(Folder, row.File);
                var type = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? AudioType.WAV : AudioType.OGGVORBIS;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type))
                {
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(req);
                    else Debug.LogWarning("[OpenVCO] voice " + row.File + ": " + req.error);
                }
                _loaded[row.File] = clip;
            }
            while (Time.unscaledTime < at) yield return null;
            // somebody else has begun meanwhile
            if (turn != _turn || clip == null || speaker == null || !speaker.gameObject.activeInHierarchy) yield break;
            _talk = talk;
            _speaker = speaker;
            _height = height;
            _source.clip = clip;
            _source.pitch = talk ? talkPitch : VoiceDirector.Pitch(person);
            _share = row.Volume * (talk ? 1f : asked || moment == VoiceMoment.Greeting || moment == VoiceMoment.Talking || moment == VoiceMoment.Farewell ? Beside : Passing);
            Place();
            _source.Play();
            _played++;
            _director.Began(person, row, Time.unscaledTimeAsDouble, clip.length / _source.pitch, talk);
            _last = FormattableString.Invariant($"{row.File} {moment} by {speaker.name} at {Vector3.Distance(VcoAudio.ListenerPosition, _source.transform.position):0.0} m volume {_source.volume:0.00}");
            Debug.Log("[OpenVCO] voice " + _last);
        }

        void Place()
        {
            if (_speaker != null) _source.transform.position = _speaker.position + Vector3.up * _height;
            float share = _talk ? (CityWeather.Indoors ? TalkIndoors : Talk) : CityWeather.Indoors ? Indoors : Mathf.Lerp(Outdoors, 1f, CityWeather.Alive ? CityWeather.RainAmount : 0f);
            _source.volume = Volume * share * _share;
        }

        void Update()
        {
            if (_met != null && (_met.position - VcoAudio.ListenerPosition).sqrMagnitude > Leave * Leave) _met = null;
            if (!_source.isPlaying) return;
            // whoever is gone or fades out of the scene falls silent
            if (_speaker == null || !_speaker.gameObject.activeInHierarchy) { _source.Stop(); return; }
            Place();
        }

        // ---- a meeting: one greeting as a talk begins, none on its other pages nor on the way back from a shop, bank or yard -----------------

        /// <summary>So far (m) the player walks off before the next talk with the same NPC counts as a new one.</summary>
        const float Leave = 5f;
        /// <summary>And so long (s) after the last page of the talk before: longer than a look into a shop.</summary>
        const float Lapse = 45f;
        Transform _met;
        float _metAt;

        /// <summary>True when the player was not in talk with this NPC already.</summary>
        public static bool Meet(Transform npc)
        {
            var v = Ensure();
            bool same = v._met == npc && Time.unscaledTime - v._metAt < Lapse;
            v._metAt = Time.unscaledTime;
            if (same) return false;
            v._met = npc;
            return true;
        }

        /// <summary>Goodbye was said.</summary>
        public static void Part() { if (Instance != null) Instance._met = null; }

        /// <summary>Other people: a new scene.</summary>
        public static void Forget() { if (Instance != null) Instance._director.Forget(); }

        /// <summary>For checks (AgentBridge "town voices").</summary>
        public static string Describe()
        {
            var v = Ensure();
            return FormattableString.Invariant($"voices {v._director.Clips} clips volume {Volume:0.00} played {v._played} {(v._source.isPlaying ? "speaking" : "silent")} last {v._last}");
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Audio;
using OpenVCO.Client.World;
using OpenVCO.Formats.Audio;
using OpenVCO.Protocol;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Who of the town is heard (OpenVCO addition, server repo docs/voices.md): somebody who passes close to the player now and then,
    /// who is clicked, and the NPC a conversation begins with. No child, no soldier or watchman, no monk, nobody at prayer; a beggar
    /// sighs at most once in a long while and is not made to by a click.
    /// </summary>
    public sealed partial class TownLife
    {
        /// <summary>How near (m) somebody passes to be heard unasked; less in the rain.</summary>
        public static float VoiceReach = 8f;

        static int _tongueScene;
        static string _townTongue = "";
        static readonly Dictionary<int, (string Tongue, bool Seller)> _tongues = new Dictionary<int, (string, bool)>();
        /// <summary>NPCs standing near each other have different places, and so different voices (VoiceNeighbours).</summary>
        static readonly Dictionary<int, int> _voicePlaces = new Dictionary<int, int>();
        static int _voicePlacesScene;
        float _voiceAt;
        readonly List<(Folk F, VoiceMoment Moment)> _voiceNear = new List<(Folk, VoiceMoment)>();

        void AskVoices(Client.GameClient c)
        {
            _tongueScene = 0; _townTongue = ""; _tongues.Clear();
            _voiceAt = Time.time + Random.Range(10f, 20f);
            PeopleVoices.Forget();
            c.Command("TownLife Voices");
        }

        void OnVoicePlaces(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3) return;
            _voicePlaces.Clear();
            _voicePlacesScene = int.Parse(w[1], CultureInfo.InvariantCulture);
            for (int i = 3; i + 1 < w.Length; i += 2) _voicePlaces[int.Parse(w[i], CultureInfo.InvariantCulture)] = int.Parse(w[i + 1], CultureInfo.InvariantCulture);
        }

        void OnVoices(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 4) return;
            _tongues.Clear();
            _tongueScene = int.Parse(w[1], CultureInfo.InvariantCulture);
            _townTongue = w[2] == "-" ? "" : w[2];
            for (int i = 4; i + 2 < w.Length; i += 3) _tongues[int.Parse(w[i], CultureInfo.InvariantCulture)] = (w[i + 1], w[i + 2] == "1");
        }

        /// <summary>A page of a conversation opens: at the first one of a meeting the NPC greets, after the window's own sound.</summary>
        public static void GreetVoice(EntityView view, int scene)
        {
            if (view == null || view.Entity == null || view.Entity.Kind != ObjectKind.Npc || !PeopleVoices.Meet(view.transform)) return;
            SpeakInTalk(view, scene, false);
        }

        /// <summary>
        /// In the language of his birth, else the town's, else English (for talks only: passers-by without
        /// words of their own stay with sounds). The watch greets like others; a chest that has a person's model does not.
        /// </summary>
        static void SpeakInTalk(EntityView view, int scene, bool farewell)
        {
            var e = view.Entity;
            var body = VoicePeople.InTalk(EntityView.ModelOf(e));
            if (body == VoiceBody.None && e.IsCityGuard) body = VoiceBody.Man;
            if (body == VoiceBody.None || (e.Name ?? "").IndexOf("Chest", StringComparison.OrdinalIgnoreCase) >= 0) return;
            (string Tongue, bool Seller) own = ("", false);
            if (_tongueScene == scene && _tongues.TryGetValue(e.Id, out var known)) own = known;
            string tongue = own.Tongue.Length > 0 ? own.Tongue : _tongueScene == scene && _townTongue.Length > 0 ? _townTongue : "en";
            int place = _voicePlacesScene == scene && _voicePlaces.TryGetValue(e.Id, out int p) ? p : -1;
            PeopleVoices.SayInTalk(e.Id, body, farewell, tongue, Hour, view.transform, 1.6f, .3f, own.Seller, place);
        }

        /// <summary>Goodbye was chosen: the NPC answers in words, or not at all where the speaker has none.</summary>
        public static void PartVoice(EntityView view, int scene)
        {
            PeopleVoices.Part();
            if (view == null || view.Entity == null || view.Entity.Kind != ObjectKind.Npc) return;
            SpeakInTalk(view, scene, true);
        }

        /// <summary>A townsperson who may be heard at all, and why he or she would be; null = stays silent.</summary>
        VoiceMoment? VoiceOf(Folk f, bool asked)
        {
            if (!f.Loaded || f.Failed || !f.Root || !f.Root.activeSelf || f.Role == Role.Child || f.Role == Role.Guard || f.Role == Role.Singer
                || Array.IndexOf(TownCultures.Soldiers, f.Model) >= 0) return null;
            if (f.Devout != null || f.Monk != null)
            {
                string kind = (f.Devout?.Look ?? f.Monk).Kind;
                return kind == "smoker" ? VoiceMoment.Talking : kind == "beggar" && !asked ? VoiceMoment.Beggar : (VoiceMoment?)null;
            }
            if (f.Role == Role.Drunk) return VoiceMoment.Drunk;
            if (Raining && !f.Shelter.HasValue || Raining && Random.value < .5f) return VoiceMoment.Wet;
            if (asked || f.State == State.Chat) return VoiceMoment.Talking;
            return (Hour >= 21.5f || Hour < 6.5f) && _place != "tavern" ? VoiceMoment.Tired : VoiceMoment.Passing;
        }

        /// <summary>The number of a person's voice: apart from the NPCs' ids.</summary>
        static int VoiceId(Folk f) => -f.Id;

        /// <summary>The language of the townsfolk here, "" = none there are words for.</summary>
        string Tongue => _tongueScene == _scene ? _townTongue : "";

        /// <summary>Bids customers welcome.</summary>
        static bool Sells(Folk f) => f.Role == Role.Merchant || f.Role == Role.Barmaid;

        void AnswerVoice(Folk f)
        {
            if (VoiceOf(f, true) is VoiceMoment moment)
                PeopleVoices.Say(VoiceId(f), f.Model, f.Role == Role.Drunk || moment == VoiceMoment.Wet ? moment : VoiceMoment.Greeting, true, Tongue, Hour, f.Root.transform, f.Height * .8f, 0f, Sells(f));
        }

        /// <summary>Now and then one of those close by is heard. In a downpour only who stands under a roof with the player.</summary>
        void TickVoices(Vector2 me)
        {
            if (Time.time < _voiceAt) return;
            _voiceAt = Time.time + Random.Range(6f, 14f) * (Night ? 2f : 1f);
            if (PeopleVoices.Volume <= 0f) return;
            float reach = VoiceReach * (Raining ? .7f : 1f);
            _voiceNear.Clear();
            void Look(Folk f)
            {
                if (f == null || (f.P - me).sqrMagnitude > reach * reach || HeavyRain && !f.Shelter.HasValue) return;
                if (VoiceOf(f, false) is VoiceMoment moment) _voiceNear.Add((f, moment));
            }
            foreach (var f in _folk) Look(f);
            foreach (var d in _devout) if (d.F != null && !_folk.Contains(d.F)) Look(d.F);
            // one is picked first and may turn out to have nothing to say: the more people, not the more noise
            if (_voiceNear.Count == 0) return;
            var (who, why) = _voiceNear[Random.Range(0, _voiceNear.Count)];
            if (PeopleVoices.Say(VoiceId(who), who.Model, why, false, Tongue, Hour, who.Root.transform, who.Height * .8f, 0f, Sells(who))) _voiceAt = Time.time + Random.Range(22f, 55f) * (Night ? 1.6f : 1f);
        }

        /// <summary>QA: "voices" reports, "voices now" lets the next passer-by be heard at once.</summary>
        string VoicesQa(string[] w, Vector2 me)
        {
            if (w.Length > 1 && w[1] == "now") _voiceAt = 0f;
            int near = 0, can = 0;
            foreach (var f in _folk)
                if ((f.P - me).magnitude < VoiceReach) { near++; if (VoiceOf(f, false).HasValue && VoicePeople.Of(f.Model) != VoiceBody.None) can++; }
            return PeopleVoices.Describe() + FormattableString.Invariant($" | scene {_tongueScene} tongue {(_townTongue.Length > 0 ? _townTongue : "-")} speakers {_tongues.Count} near {near} with a voice {can}");
        }
    }
}

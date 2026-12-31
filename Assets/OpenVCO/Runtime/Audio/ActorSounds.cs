using System;
using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using OpenVCO.World;
using UnityEngine;
using AnimationEvent = OpenVCO.Formats.Animation.AnimationEvent;

namespace OpenVCO.Audio
{
    /// <summary>
    /// Sounds driven by the .ani clip events of one actor, resolved through resource/ini/sound.ini:
    /// <list type="bullet">
    /// <item>"stepNN": footsteps; [stepNN] maps the ground material (grass / dirt / flagstone / snow / board / water) to an
    /// effect number (SE5000 + n: 2 grass, 30 stone, 31 wooden boards, 32 sand, 33 snow, 109 water; 38/40/89/91 animals).</item>
    /// <item>"t, n, label": effect n at the actor (swings, cries, emote sounds).</item>
    /// <item>"asubXN_M" / "attackN": hit sounds per struck material (AIR / BODY / STONE / WOOD / METAL / BONE); the
    /// struck material is the target's body.</item>
    /// </list>
    /// "eftNN", "patNN", "zskill*" and "o, n" are particle effects, not sounds.
    /// </summary>
    public sealed class ActorSounds : MonoBehaviour
    {
        static IniFile _soundIni;
        static readonly Dictionary<string, IniSection> Sections = new Dictionary<string, IniSection>(StringComparer.OrdinalIgnoreCase);

        public EntityView View;
        ActorAnimator _anim;
        public static int Fired { get; private set; }
        /// <summary>.ani particle events played (zskill / pat / eft sections of sound.ini) (QA).</summary>
        public static int FxFired { get; private set; }
        /// <summary>The last .ani "t, n" effect numbers fired (QA: SE5000 + n), newest last.</summary>
        public static readonly System.Collections.Generic.List<int> Recent = new System.Collections.Generic.List<int>();

        public static void Attach(EntityView view, ActorAnimator anim)
        {
            if (anim == null) return;
            var s = anim.gameObject.GetComponent<ActorSounds>() ?? anim.gameObject.AddComponent<ActorSounds>();
            s.View = view;
            s._anim = anim;
            anim.EventFired -= s.OnEvent;
            anim.EventFired += s.OnEvent;
        }

        static IniSection Section(string name)
        {
            if (_soundIni == null)
            {
                _soundIni = VcoIni.Load("ini/sound.ini");
                if (_soundIni != null) foreach (var s in _soundIni.Sections) Sections[s.Name.Trim()] = s;
            }
            return Sections.TryGetValue(name, out var sec) ? sec : null;
        }

        /// <summary>Ground under the actor, as sound.ini names it. The scene kind decides (the original reads the ground
        /// texture's material): ships' decks are boards, cities are paved, wild land is grass, shallow water splashes.</summary>
        string Ground()
        {
            var t = transform.position;
            if (OpenVCO.World.Ocean.Instance != null && t.y < OceanWaves.SeaLevel - 0.25f) return "water";
            var w = OpenVCO.Game.WorldController.Instance;
            var scene = w != null ? w.Scene : null;
            if (scene == null) return LoginStage.Instance != null && LoginStage.Instance.Built ? "board" : "flagstone";
            if (scene.IsCity) return "flagstone";
            if (scene.IsSea) return "dirt";
            return "grass";
        }

        /// <summary>An event of a clip that another part of the figure plays (World/OffhandArm).</summary>
        internal void Play(AnimationEvent e, float volume = 1f)
        {
            _volume = volume;
            try { OnEvent(e); }
            finally { _volume = 1f; }
        }
        float _volume = 1f;

        void OnEvent(AnimationEvent e)
        {
            string name = e.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return;
            var a = VcoAudio.Ensure();
            // particle events ("zskill*", "patNN", "eftNN", "z_*"): sound.ini sections with an effect line
            if (!name.StartsWith("t,", StringComparison.Ordinal) && !name.StartsWith("t ", StringComparison.Ordinal))
            {
                var fx = Section(name);
                if (fx != null && !string.IsNullOrEmpty(fx.Get("effect")))
                {
                    FxFired++;
                    OpenVCO.World.SpecialEffects.PlayAniEvent(fx, transform, View);
                    return;
                }
            }
            if (name.StartsWith("t,", StringComparison.OrdinalIgnoreCase) || name.StartsWith("t ", StringComparison.OrdinalIgnoreCase))
            {
                var parts = name.Split(',');
                if (parts.Length >= 2 && IniFile.TryParseInt(parts[1].Trim(), out int n))
                {
                    Fired++;
                    a.Play(SoundBank.EffectId(n), null, transform, _volume);
                    if (!Recent.Contains(n))
                    {
                        Recent.Add(n);
                        if (Recent.Count > 24) Recent.RemoveAt(0);
                        // first time this sound plays in the session (QA: the 0.70 creature sounds, Soundeffect.ini 361+)
                        Debug.Log("[OpenVCO] actor sound " + n + " (" + name + ") from " + gameObject.name);
                    }
                }
                return;
            }
            if (name.StartsWith("step", StringComparison.OrdinalIgnoreCase))
            {
                var s = Section(name);
                int n = s != null ? s.GetInt(Ground()) ?? s.GetInt("flagstone") ?? 0 : 0;
                if (n > 0) { Fired++; VcoAudio.Effect(n, transform.position); }
                return;
            }
            if (name.StartsWith("asub", StringComparison.OrdinalIgnoreCase) || name.StartsWith("attack", StringComparison.OrdinalIgnoreCase))
            {
                var s = Section(name);
                if (s == null) return;
                int n = s.GetInt("BODY") ?? s.GetInt("body") ?? s.GetInt("AIR") ?? s.GetInt("air") ?? 0;
                if (n > 0) { Fired++; a.Play(SoundBank.EffectId(n), transform.position, null, _volume); }
            }
        }

        static readonly SoundConfig Own = new SoundConfig { Name = "own hammer", MaxPlay = 4 };
        readonly HammerClick _hammer = new HammerClick();

        /// <summary>The hammer of the left hand's pistol is drawn.</summary>
        internal void Cock() => Cock(_hammer.Left(Time.time));

        void Cock(string sound)
        {
            if (sound == null) return;
            bool self = View && View.IsSelf;
            VcoAudio.Ensure().Play(sound, null, transform, OtherSide.CockLoudness, self ? Own : OpenVCO.World.SheathedWeapon.Near);
        }

        // the right hand's gun, alone or together with the left one: once for each shot
        void LateUpdate()
        {
            var clip = _anim ? _anim.Heard : null;
            if (clip == null || View == null || View.Entity == null || !(View.Entity.Category is EntityCategory.Self or EntityCategory.Player)) return;
            Cock(_hammer.Right(clip, _anim.JointFrame, _anim.Once, Time.time));
        }

        void OnDestroy()
        {
            if (_anim != null) _anim.EventFired -= OnEvent;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenVCO.Formats.Audio;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>A playback class from resource/ini/sound/soundconfig.ini ([default], [act], [footfall], [runshot] ...).</summary>
    public sealed class SoundConfig
    {
        public string Name = "default";
        public int MaxPlay = 2;
        public float MinDistance = 1f, MaxDistance = 1000f;
        /// <summary>DSBCAPS_CTRL3D: positional; otherwise a plain (2D) buffer.</summary>
        public bool Is3D;
        public bool RandomVolume, RandomPan;
    }

    /// <summary>One [SExxxx] of resource/ini/sound/soundlist.ini.</summary>
    public sealed class SoundEntry
    {
        public string Id;
        public readonly List<string> Files = new List<string>();
        /// <summary>"number": how many of the fileN entries are picked from at random (missing = all).</summary>
        public int Number;
        public bool Loop;
        /// <summary>min_time/max_time (ms): ambient one-shots repeat after a random pause in this range.</summary>
        public int MinTime, MaxTime;
        public float Volume = 1f;
        public SoundConfig Config;

        public string PickFile()
        {
            if (Files.Count == 0) return null;
            int n = Number > 0 ? Math.Min(Number, Files.Count) : Files.Count;
            return Files[UnityEngine.Random.Range(0, n)];
        }
    }

    /// <summary>
    /// The original Sound.dll tables. Sound::ReadSoundConfig reads resource\ini\sound\soundConfig.ini (playback classes:
    /// MaxPlay voices, DirectSound 3D min/max distance, DSBCAPS_* flags, rand_volume / rand_pan) and soundlist.ini
    /// ([SExxxx]: number, file%d, loop, min_time, max_time, volume, config). Files live in resource/sound (PCM .wav for effects,
    /// Vorbis .ogg for music). Game code refers to effects as "SExxxx" or by number (sound.ini / CannonEffect.ini /
    /// ShellEffect.ini / .ani "t, n, label" events give n = SE5000 + n).
    /// </summary>
    public static class SoundBank
    {
        static Dictionary<string, SoundEntry> _entries;
        static Dictionary<string, SoundConfig> _configs;
        static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static int Count { get { Load(); return _entries.Count; } }
        public static int LoadedClips => Clips.Count;

        /// <summary>Forgets the tables and clips (after the first-run setup changed ClientPath).</summary>
        public static void Reset() { _entries = null; _configs = null; Clips.Clear(); Raw.Clear(); Missing.Clear(); }

        static void Load()
        {
            if (_entries != null) return;
            _entries = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
            _configs = new Dictionary<string, SoundConfig>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var cfg = VcoIni.Load("ini/sound/soundconfig.ini");
                if (cfg != null)
                    foreach (var s in cfg.Sections)
                    {
                        if (string.IsNullOrWhiteSpace(s.Name)) continue;
                        var c = new SoundConfig { Name = s.Name.Trim() };
                        c.MaxPlay = Math.Max(1, VcoIni.I(s, "MaxPlay", 2));
                        c.MinDistance = VcoIni.F(s, "MinDistance", 1f);
                        c.MaxDistance = Mathf.Max(c.MinDistance + 0.5f, VcoIni.F(s, "MaxDistance", 1000f));
                        foreach (var e in s.Entries)
                        {
                            string k = e.Key.Trim();
                            if (k.Equals("DSBCAPS_CTRL3D", StringComparison.OrdinalIgnoreCase)) c.Is3D = true;
                            else if (k.Equals("rand_volume", StringComparison.OrdinalIgnoreCase)) c.RandomVolume = true;
                            else if (k.Equals("rand_pan", StringComparison.OrdinalIgnoreCase)) c.RandomPan = true;
                        }
                        _configs[c.Name] = c;
                    }
                var list = VcoIni.Load("ini/sound/soundlist.ini");
                if (list != null)
                    foreach (var s in list.Sections)
                    {
                        string id = Normalize(s.Name);
                        if (id == null) continue;
                        var e = new SoundEntry { Id = id };
                        for (int i = 0; i < 16; i++)
                        {
                            string f = s.Get("file" + i)?.Trim();
                            if (!string.IsNullOrEmpty(f)) e.Files.Add(StripComment(f));
                        }
                        e.Number = VcoIni.I(s, "number", 0);
                        e.MinTime = VcoIni.I(s, "min_time", 0);
                        e.MaxTime = Math.Max(e.MinTime, VcoIni.I(s, "max_time", 0));
                        float vol = VcoIni.F(s, "volume", 1f); // 0..1 in the shipped list ("volume = 0.8")
                        e.Volume = Mathf.Clamp01(vol > 1f ? vol / 100f : vol);
                        if (e.Volume <= 0f) e.Volume = 1f;
                        foreach (var en in s.Entries)
                            if (en.Key.Trim().Equals("loop", StringComparison.OrdinalIgnoreCase) && (en.Value == null || en.Value.Trim() != "0")) e.Loop = true;
                        string cn = StripComment(s.Get("config") ?? "default").Trim();
                        e.Config = _configs.TryGetValue(cn, out var conf) ? conf : _configs.TryGetValue("default", out var def) ? def : new SoundConfig();
                        if (e.Files.Count > 0) _entries[id] = e;
                    }
            }
            catch (Exception ex) { Debug.LogWarning("[OpenVCO] sound tables: " + ex.Message); }
            Debug.Log($"[OpenVCO] sound tables: {_entries.Count} sounds, {_configs.Count} playback classes");
        }

        static string StripComment(string v)
        {
            int c = v.IndexOf(';');
            if (c >= 0) v = v.Substring(0, c);
            c = v.IndexOf("//", StringComparison.Ordinal);
            if (c >= 0) v = v.Substring(0, c);
            return v.Trim();
        }

        /// <summary>"SE5034", "se5034", "[SE4056] Other.." -> "SE5034"; null when it is not an SE id.</summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string n = name.Trim().TrimStart('[');
            if (n.Length < 3 || !(n[0] == 'S' || n[0] == 's') || !(n[1] == 'E' || n[1] == 'e')) return null;
            int i = 2;
            while (i < n.Length && char.IsDigit(n[i])) i++;
            return i > 2 ? "SE" + n.Substring(2, i - 2) : null;
        }

        /// <summary>Effect number from sound.ini / CannonEffect.ini / .ani events: n -> SE(5000 + n).</summary>
        public static string EffectId(int n) => n <= 0 ? null : n >= 1000 ? "SE" + n.ToString(CultureInfo.InvariantCulture) : "SE" + (5000 + n).ToString(CultureInfo.InvariantCulture);

        /// <summary>"own/name": a sound of ours, Resources/OpenVCO/Weapons/name (made by tools/weapon-sounds), not one of the install.</summary>
        const string Own = "own/";

        public static SoundEntry Get(string id)
        {
            if (id != null && id.StartsWith(Own, StringComparison.Ordinal)) return new SoundEntry { Id = id, Files = { id } };
            Load();
            string n = Normalize(id);
            return n != null && _entries.TryGetValue(n, out var e) ? e : null;
        }

        public static SoundConfig Config(string name)
        {
            Load();
            return name != null && _configs.TryGetValue(name, out var c) ? c : null;
        }

        public static string SoundPath(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            return VcoAssets.Instance?.Locator.Find("sound/" + file.Trim());
        }

        /// <summary>A clip of the entry: one of its first "number" files at random, else any of its files that is installed
        /// (SE4008 lists 4008_2.wav and SE4034 4034_2.wav, which the 0.70 install does not have).</summary>
        public static AudioClip PickClip(SoundEntry e)
        {
            if (e == null) return null;
            var c = Clip(e.PickFile());
            if (c != null) return c;
            foreach (var f in e.Files)
                if ((c = Clip(f)) != null) return c;
            return null;
        }

        static readonly Dictionary<string, (float[] Samples, int Channels, int Rate)> Raw = new Dictionary<string, (float[], int, int)>(StringComparer.OrdinalIgnoreCase);
        static int _beds;

        /// <summary>The entry as an endless bed without a seam (SoundBed), or null when it is none or its file is missing. Every call
        /// gives a clip of its own, to be destroyed with its source; the samples are read once and shared.</summary>
        public static AudioClip Bed(SoundEntry e)
        {
            if (e == null || !SoundBed.Wanted(e.Id, e.Loop)) return null;
            foreach (var file in e.Files)
            {
                if (!Raw.TryGetValue(file, out var raw))
                {
                    string path = SoundPath(file);
                    if (path != null && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        try { raw.Samples = WavLoader.Decode(File.ReadAllBytes(path), out raw.Channels, out raw.Rate); }
                        catch (Exception ex) { Debug.LogWarning("[OpenVCO] sound " + path + ": " + ex.Message); }
                    Raw[file] = raw;
                }
                if (raw.Samples == null || raw.Samples.Length < 4 * raw.Channels) continue;
                var bed = new SoundBed(raw.Samples, raw.Channels, raw.Rate, Environment.TickCount + 7919 * ++_beds, SoundBed.Crowd(e.Id));
                // the length only says how often Unity asks from the top again: the bed itself goes on
                return AudioClip.Create("bed " + Path.GetFileNameWithoutExtension(file), raw.Rate * 60, raw.Channels, raw.Rate, true, bed.Read);
            }
            return null;
        }

        /// <summary>A .wav from resource/sound, decoded once and cached; null when missing.</summary>
        public static AudioClip Clip(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (Clips.TryGetValue(file, out var c) && c != null) return c;
            if (Missing.Contains(file)) return null;
            bool own = file.StartsWith(Own, StringComparison.Ordinal);
            string path = own ? null : SoundPath(file);
            c = own ? Resources.Load<AudioClip>("OpenVCO/Weapons/" + file.Substring(Own.Length)) : path != null && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? WavLoader.Load(path) : null;
            if (c == null) { Missing.Add(file); return null; }
            Clips[file] = c;
            return c;
        }
    }
}

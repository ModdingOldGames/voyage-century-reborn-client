// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/sea_foam/src/seafoam_ps.cpp, src/libs/sea_foam/src/seafoam_ps.h, src/libs/sink_effect/src/seps.cpp, GPL-3.0
using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The client's resource/ini/particles.ini systems with the Storm ini particle semantics VCO's Particles.dll inherited
    /// (Storm's SEAFOAM_PS / SEPS class): every time is in ms and integration uses the raw ms delta; speed is metres per ms
    /// times key_pspeed(t) (0 before the first curve update); weight x gravity is a constant sink per ms (not an
    /// acceleration); spin is rad/ms x key_spin(t), key_angle overrides the angle; wind moves a particle by
    /// dt x key_windeffect(t) x windeffect x wind power along the wind; every *_deviation adds a uniform +-deviation/2,
    /// ddeviation jitters the emit direction per axis before normalising, randomdirection makes it uniform; curves are up to
    /// 16 "value, time_ms" keys interpolated from an implicit (0, 0), holding the last value; key_psize is the full quad edge
    /// in metres, key_alpha x 255 the vertex alpha; one particle per emissiontime + rand(emissiontime_rand) ms reuses a dead
    /// slot, nonstopemit repeats, and each step damps the speed by 0.9-1.0. VCO's Particles.dll adds: one emission
    /// releases one_emit_particles_num particles at once; texture_frame N splits the texture into an N x N atlas, one
    /// random cell per particle; flashtail draws each particle as a strip from its previous position along its motion
    /// (fixuptailsize: as long as its size). Other VCO-only keys (frames_u/v, tailtime, LocalSpaceEmitter,
    /// emit_radiusX/Y/Z, psize_min/max, pscale, initial_speed) are not decoded and ignored.
    /// </summary>
    public static class ParticleFx
    {
        public const int TrackMax = 16;

        public sealed class Def
        {
            public string Name, Texture, Technique;
            public int Count = 32, Lifetime = 1000, OneEmit = 1, TextureFrame = 1;
            public float EmissionTime, EmissionTimeRand, WindEffect, DirectionDeviation, Gravity, Speed, SpeedDeviation;
            public float Spin, SpinDeviation, Weight, WeightDeviation, EmitRadius;
            public float EmitHeight = 1f;
            public bool Repeat, RandomDirection, TrackAngle, FlashTail, FixupTailSize;
            public Color32 Color = new Color32(255, 255, 255, 255);
            public Vector2[] Alpha, Size, PSpeed, PSpin, Angle, Wind; // (time ms, value), time < 0 ends
        }

        /// <summary>Wind for windeffect (unit direction on the water plane, power); set by the scene environment.</summary>
        public static Vector3 WindDirection = new Vector3(0.7f, 0, 0.7f);
        public static float WindPower = 1f;

        static Dictionary<string, Def> _defs;
        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        static void Ensure()
        {
            if (_defs != null) return;
            _defs = new Dictionary<string, Def>(StringComparer.OrdinalIgnoreCase);
            var ini = VcoIni.Load("ini/particles.ini");
            if (ini == null) return;
            foreach (IniSection s in ini.Sections)
            {
                if (string.IsNullOrEmpty(s.Name) || _defs.ContainsKey(s.Name.Trim())) continue;
                if (s.Get("technique") == null) continue; // [geo] model lists etc.
                var d = new Def { Name = s.Name.Trim() };
                d.Texture = s.Get("texture");
                d.Technique = (s.Get("technique") ?? "particles").Trim().ToLowerInvariant();
                d.Count = Mathf.Clamp(VcoIni.I(s, "particles_num", 32), 1, 1000);
                d.EmissionTime = VcoIni.F(s, "emissiontime", 0);
                d.EmissionTimeRand = VcoIni.F(s, "emissiontime_rand", 0);
                d.WindEffect = VcoIni.F(s, "windeffect", 0);
                d.DirectionDeviation = VcoIni.F(s, "ddeviation", 0);
                d.Gravity = VcoIni.F(s, "gravity", 0);
                d.Speed = VcoIni.F(s, "speed", 0);
                d.SpeedDeviation = VcoIni.F(s, "speed_deviation", 0);
                d.Lifetime = Mathf.Max(1, VcoIni.I(s, "lifetime", 1000));
                d.Spin = VcoIni.F(s, "spin", 0);
                d.SpinDeviation = VcoIni.F(s, "spin_deviation", 0);
                d.Weight = VcoIni.F(s, "weight", 0);
                d.WeightDeviation = VcoIni.F(s, "weight_deviation", 0);
                // Storm reads emit_radius; VCO's older sections spell it emitradius
                d.EmitRadius = VcoIni.F(s, "emit_radius", VcoIni.F(s, "emitradius", 0));
                d.Repeat = s.HasFlag("nonstopemit") || s.Get("nonstopemit") != null;
                d.RandomDirection = s.HasFlag("randomdirection") || s.Get("randomdirection") != null;
                d.OneEmit = Mathf.Max(1, VcoIni.I(s, "one_emit_particles_num", 1));
                d.TextureFrame = Mathf.Max(1, VcoIni.I(s, "texture_frame", 1));
                d.FlashTail = s.HasFlag("flashtail") || s.Get("flashtail") != null;
                d.FixupTailSize = s.HasFlag("fixuptailsize") || s.Get("fixuptailsize") != null;
                string col = s.Get("color");
                if (col != null && IniFile.TryParseInt(col.Trim(), out int c))
                    d.Color = new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
                d.Alpha = Track(s, "key_alpha", out _);
                d.Size = Track(s, "key_psize", out _);
                d.PSpeed = Track(s, "key_pspeed", out _);
                d.PSpin = Track(s, "key_spin", out _);
                d.Wind = Track(s, "key_windeffect", out _);
                d.Angle = Track(s, "key_angle", out d.TrackAngle);
                _defs[d.Name] = d;
            }
        }

        /// <summary>Up to 16 "value,time" keys in file order; a missing key reads as the single key "0,-1" (empty track).</summary>
        static Vector2[] Track(IniSection s, string key, out bool found)
        {
            var list = new List<Vector2>();
            foreach (string raw in s.GetAll(key))
            {
                if (list.Count >= TrackMax) break;
                int comma = raw.IndexOf(',');
                if (comma < 0) { list.Add(new Vector2(-1, 0)); break; }
                float.TryParse(raw.Substring(0, comma).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v);
                // atol: leading integer part of the time
                string t = raw.Substring(comma + 1).Trim();
                int end = 0;
                while (end < t.Length && (char.IsDigit(t[end]) || (end == 0 && (t[end] == '-' || t[end] == '+')))) end++;
                int.TryParse(t.Substring(0, end), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms);
                list.Add(new Vector2(ms, v));
            }
            found = list.Count > 0;
            return list.ToArray();
        }

        /// <summary>Storm's track lookup: linear from an implicit (0, 0) to the first key, between keys, then the last value.</summary>
        public static float Value(Vector2[] track, float time)
        {
            if (time < 0 || track == null) return 0;
            for (int n = 0; n < TrackMax; n++)
            {
                if (n >= track.Length || track[n].x < 0) return n == 0 ? 0 : track[n - 1].y;
                if (time == track[n].x) return track[n].y;
                if (time > track[n].x) continue;
                float v1 = n == 0 ? 0 : track[n - 1].y, t1 = n == 0 ? 0 : track[n - 1].x;
                float v2 = track[n].y, t2 = track[n].x;
                if (t1 == t2) return v2;
                return v1 + (time - t1) * (v2 - v1) / (t2 - t1);
            }
            return 0;
        }

        public static bool Exists(string name) { Ensure(); return name != null && _defs.ContainsKey(name.Trim()); }

        public static Def Find(string name) { Ensure(); return name != null && _defs.TryGetValue(name.Trim(), out var d) ? d : null; }

        /// <summary>Material per texture and Particles.sha block: Particles = srcalpha/invsrcalpha, Particles_fire(8) =
        /// srcalpha/one, Particles_Inv = zero/invsrccolor with colour = texture x diffuse alpha and no fog.</summary>
        internal static Material MaterialFor(Def d)
        {
            string key = d.Texture + "|" + d.Technique;
            if (Materials.TryGetValue(key, out var m)) return m;
            var shader = Shader.Find("OpenVCO/Particle");
            m = new Material(shader) { name = "fx " + d.Name };
            string tex = d.Texture != null ? VcoAssets.Instance.Locator.FindTexture(d.Texture.Trim(), new[] { "particles", "effect" }) : null;
            if (tex != null)
            {
                m.SetTexture("_BaseMap", VcoAssets.Instance.Texture(tex));
                // Textures without an alpha channel (DXT1, R5G6B5, X8R8G8B8), or with an alpha channel that is opaque
                // everywhere (watersplash.tga: DXT5, alpha 255 on a black field), are drawn white-on-black: take alpha from
                // brightness.
                try
                {
                    var tx = OpenVCO.Formats.Textures.TxTexture.Load(tex);
                    var f = tx.Format.ToString();
                    bool alpha = f.Contains("Dxt3") || f.Contains("Dxt5") || f.StartsWith("A");
                    if (alpha)
                    {
                        int level = 0;
                        while (level + 1 < tx.LevelCount && tx.LevelWidth(level) > 32) level++;
                        var rgba = tx.DecodeRgba32(level);
                        byte min = 255;
                        for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] < min) min = rgba[i];
                        alpha = min < 250;
                    }
                    if (!alpha) m.SetFloat("_LumAlpha", 1f);
                }
                catch (Exception) { }
            }
            if (d.Technique.Contains("inv"))
            {
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcColor);
                m.SetFloat("_Inverse", 1);
            }
            else if (d.Technique.Contains("fire"))
            {
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                if (d.Technique == "particles_fire8") m.SetColor("_BaseColor", new Color(1, 1, 1, 0xca / 255f));
            }
            Materials[key] = m;
            return m;
        }

        /// <summary>
        /// Spawns the named particles.ini system (comma lists spawn each) emitting along rotation's up axis; returns the
        /// first root or null. scale multiplies sizes, speeds and radii (1 = the original metres). A nonstopemit system runs
        /// for systemSeconds (default: one emission cycle, 1..8 s) and then lets its live particles finish.
        /// </summary>
        public static GameObject Spawn(string names, Vector3 position, Quaternion rotation, float scale = 1f, Transform follow = null, float systemSeconds = -1f)
        {
            Ensure();
            if (string.IsNullOrEmpty(names) || !DisplayOptions.AllowParticle()) return null;
            GameObject first = null;
            foreach (string raw in names.Split(','))
            {
                if (!_defs.TryGetValue(raw.Trim(), out var d)) continue;
                var effect = Spawn(d, position, rotation, scale, follow, systemSeconds);
                first ??= effect;
            }
            return first;
        }

        static GameObject Spawn(Def d, Vector3 position, Quaternion rotation, float scale, Transform follow, float systemSeconds)
        {
            var go = new GameObject("fx " + d.Name);
            if (follow != null) go.transform.SetParent(follow, false);
            go.transform.SetPositionAndRotation(position, rotation);
            float life = systemSeconds;
            if (life < 0) life = d.Repeat ? Mathf.Clamp(d.Count * (d.EmissionTime + d.EmissionTimeRand * 0.5f) / 1000f, 1f, 8f) : 0f;
            go.AddComponent<StormParticles>().Init(d, scale, life * 1000f);
            return go;
        }

        // Approximate the surface twinkle with the 0.70 star atlas. The original finding1-2 gives the burst timing.
        // This is a gameplay cue and bypasses the display setting for optional particles.
        static Def _discoveryGlint;

        public static GameObject DiscoveryGlint(Vector3 position, Transform parent)
        {
            var finding = Find("finding1-2");
            if (finding == null) return null;
            _discoveryGlint ??= new Def
            {
                Name = finding.Name, Technique = finding.Technique, Texture = "star.tga", TextureFrame = 2,
                Count = finding.Count, OneEmit = finding.OneEmit, EmissionTime = finding.EmissionTime,
                EmissionTimeRand = finding.EmissionTimeRand, Lifetime = finding.Lifetime,
                EmitRadius = 4.8f, EmitHeight = 0.025f,
                Alpha = new[] { new Vector2(0, 0), new Vector2(90, 0.95f), new Vector2(200, 0.75f), new Vector2(500, 0) },
                Size = new[] { new Vector2(0, 0.3f), new Vector2(115, 1.8f), new Vector2(500, 0.16f) }
            };
            return Spawn(_discoveryGlint, position, Quaternion.identity, 1f, parent, 0f);
        }
    }
}

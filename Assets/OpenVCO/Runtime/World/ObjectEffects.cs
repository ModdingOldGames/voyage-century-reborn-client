using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Effect sections of an object ini (MODELTYPE 9 with an effect\ MODEL, TECHNIC 8, ISTRANSPARENCY 1), which the actor
    /// recipe skips as placeholders: e.g. the 0.70 instance door 4000190, whose main model is hidden (MODVISIBLE 0) and whose
    /// [1] section effect\wy0114b (motive wy0114b) is the blue anchor and light column over the doors of Hurricane Island
    /// (audit 74.6). Drawn additively like the ships' INCLUDE effects; the motive's "00.1w" transform track (120 frames,
    /// 0 .. -2 pi about Y at 30 / s) is played as a turn about Y every 4 s [approx].
    /// </summary>
    public static class ObjectEffects
    {
        static readonly Dictionary<int, List<(string File, List<string> Folders, string Motive)>> Cache = new Dictionary<int, List<(string, List<string>, string)>>();

        public static int Attach(int model, Transform parent)
        {
            if (model == 0 || parent == null) return 0;
            var parts = Parts(model);
            int n = 0;
            foreach (var p in parts)
            {
                try
                {
                    Build(p.File, p.Folders, p.Motive, parent);
                    n++;
                }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] object {model} effect {p.File}: {e.Message}"); }
            }
            return n;
        }

        /// <summary>One effect GM (additive, its motive's turn / bob per object) under parent; the GameObject, or throws.</summary>
        public static GameObject Build(string file, List<string> folders, string motive, Transform parent)
        {
            var gm = GmModel.Load(file);
            var mesh = VcoAssets.BuildMesh(gm, Path.GetFileNameWithoutExtension(file), out var objMats, false);
            var go = new GameObject("effect:" + Path.GetFileNameWithoutExtension(file));
            go.transform.SetParent(parent, false);
            var mats = new Material[objMats.Length];
            string folder = Path.GetDirectoryName(file);
            for (int i = 0; i < objMats.Length; i++)
            {
                string texPath = null;
                int mi = objMats[i];
                if (mi >= 0 && mi < gm.Materials.Length)
                {
                    int ti = gm.Materials[mi].DiffuseTexture;
                    if (ti >= 0 && ti < gm.Textures.Length)
                    {
                        string t = gm.Textures[ti];
                        texPath = VcoAssets.Instance.Locator.FindTexture(t, folders);
                        if (texPath == null && File.Exists(Path.Combine(folder, t + ".tx"))) texPath = Path.Combine(folder, t + ".tx");
                    }
                }
                var m = new Material(Shader.Find("OpenVCO/Particle")) { name = "effect " + Path.GetFileNameWithoutExtension(file) };
                var tex = texPath != null ? VcoAssets.Instance.Texture(texPath) : null;
                if (tex != null) m.SetTexture("_BaseMap", tex);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_LumAlpha", 1f);
                m.renderQueue = 3100;
                // the haze and lightning bands (wy0114 / wy0115, dark teal on black) glow far brighter in the 0.70
                // captures than a plain add of their texels: TECHNIC 8 is taken as a 2x add [approx]; the anchor
                // picture (tag) is already bright
                if (texPath != null && texPath.IndexOf("tag", StringComparison.OrdinalIgnoreCase) < 0 && m.HasProperty("_BaseColor"))
                {
                    Bands.Add(m);
                    ApplyBand(m);
                }
                mats[i] = m;
            }
            var tracks = Motive.Read(motive);
            // one child per GM object, each placed and animated by its motive block (column and lightning ring
            // turn, the anchor floats and pulses)
            var verts = mesh.vertices; var uvs = mesh.uv; var cols = mesh.colors32;
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                var tris = mesh.GetTriangles(s);
                if (tris.Length == 0) continue;
                int lo = int.MaxValue, hi = -1;
                foreach (int t in tris) { if (t < lo) lo = t; if (t > hi) hi = t; }
                var part = new Mesh { name = mesh.name + "/" + s };
                var pv = new Vector3[hi - lo + 1]; var pu = new Vector2[pv.Length];
                for (int k = 0; k < pv.Length; k++) { pv[k] = verts[lo + k]; pu[k] = uvs.Length > lo + k ? uvs[lo + k] : Vector2.zero; }
                var tr = s < tracks.Count ? tracks[s] : null;
                if (tr != null && tr.HasMatrix) for (int k = 0; k < pv.Length; k++) pv[k] = tr.Apply(pv[k]);
                var pt = new int[tris.Length];
                for (int k = 0; k < tris.Length; k++) pt[k] = tris[k] - lo;
                part.vertices = pv; part.uv = pu; part.triangles = pt;
                part.RecalculateBounds();
                var child = new GameObject("part" + s);
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = part;
                var mr = child.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sharedMaterial = mats[s];
                if (tr == null) { if (!string.IsNullOrEmpty(motive)) child.AddComponent<Spin>().DegreesPerSecond = -90f; continue; }
                if (tr.Tm != null)
                {
                    // node transform keys (scale x rotation) replace the rest matrix; the alpha track fades the part
                    var tm = child.AddComponent<TmKeyed>();
                    tm.Track = tr;
                    tm.Material = mats[s];
                    tm.Apply(0f);
                    continue;
                }
                if (tr.Scales != null)
                {
                    // keyed clip: base matrix baked above; turn and scale keys relative to the base scale, played once
                    var keyedAnim = child.AddComponent<Keyed>();
                    keyedAnim.Track = tr;
                    keyedAnim.Base = new Vector3(new Vector3(tr.M[0], tr.M[1], tr.M[2]).magnitude, new Vector3(tr.M[4], tr.M[5], tr.M[6]).magnitude, new Vector3(tr.M[8], tr.M[9], tr.M[10]).magnitude);
                    continue;
                }
                var anim = child.AddComponent<Spin>();
                anim.DegreesPerSecond = tr.Turns ? -360f / tr.Seconds : 0f;
                anim.BobFrom = tr.BobFrom; anim.BobTo = tr.BobTo; anim.Period = tr.Seconds;
                if (tr.Uniform > 0f) { child.transform.localScale = Vector3.one * tr.Uniform; }
            }
            return go;
        }

        /// <summary>True when the motive fades its parts out itself (an alpha track, e.g. shine: 0 -> 1 -> 0 over 20 frames);
        /// the clip then plays once and the effect ends with it.</summary>
        public static bool MotiveFades(string motive)
        {
            foreach (var m in Motive.Read(motive)) if (m.Alpha != null && m.Alpha.Count > 0) return true;
            return false;
        }

        /// <summary>Where the rest matrix of the motive's first object (a node-key motive: shine) turns a direction of the
        /// model (normalized), for emitters linked to the model's labels; false when the motive has no node keys.</summary>
        public static bool RestDirection(string motive, Vector3 local, out Vector3 turned)
        {
            turned = local;
            foreach (var m in Motive.Read(motive))
            {
                if (m.Tm == null || m.Tm.Count == 0 || !m.HasMatrix) return false;
                var d = m.Apply(local) - m.Apply(Vector3.zero);
                if (d.sqrMagnitude < 1e-12f) return false;
                turned = d.normalized;
                return true;
            }
            return false;
        }

        /// <summary>The length of one cycle of a motive (120 frames at its rate), or 0 when it has none.</summary>
        public static float MotiveSeconds(string motive)
        {
            foreach (var m in Motive.Read(motive)) return m.Seconds;
            return 0f;
        }

        static List<(string File, List<string> Folders, string Motive)> Parts(int model)
        {
            if (Cache.TryGetValue(model, out var list)) return list;
            list = new List<(string, List<string>, string)>();
            Cache[model] = list;
            var loc = VcoAssets.Instance.Locator;
            string path = loc.Find("ini/objects/" + model + ".ini");
            if (path == null) return list;
            IniFile ini;
            try { ini = IniFile.Load(path); } catch (Exception) { return list; }
            foreach (IniSection s in ini.Sections)
            {
                if (Int(s, "MODELTYPE", 8) != 9 || Int(s, "MODVISIBLE", 1) == 0) continue;
                string mp = s.Get("MODEL")?.Trim();
                if (string.IsNullOrEmpty(mp) || !mp.StartsWith("effect", StringComparison.OrdinalIgnoreCase)) continue;
                if (Int(s, "ISTRANSPARENCY", 0) == 0 && Int(s, "TECHNIC", 0) != 8) continue;
                string file = loc.FindModel(mp + ".GM");
                if (file == null) continue;
                var folders = new List<string>();
                for (int i = 1; i <= 3; i++) { string t = s.Get("TEX" + i)?.Trim(); if (!string.IsNullOrEmpty(t)) folders.Add(t); }
                folders.Add("effect\\");
                list.Add((file, folders, s.Get("motive")?.Trim() ?? s.Get("MOTIVE")?.Trim()));
            }
            return list;
        }

        /// <summary>
        /// The haze / lightning band materials (wy0114 / wy0115: opaque dark-teal texels, no alpha). Fitted on the Athens
        /// Church door (93-v070-partB/10-church): the original column adds ~(40,100,90) to the floor at mid height, i.e. the
        /// texel added once per side of the cylinder (Cull Off) without a luminance alpha [fit]. The "cone" of the capture is
        /// this cylinder seen from the interior camera close above it (perspective), not a different mesh.
        /// </summary>
        public static float BandGain = 1f, BandLumAlpha = 0f;
        static readonly List<Material> Bands = new List<Material>();

        static void ApplyBand(Material m)
        {
            m.SetColor("_BaseColor", new Color(BandGain, BandGain, BandGain, 1f));
            m.SetFloat("_LumAlpha", BandLumAlpha);
        }

        /// <summary>Live fit (AgentBridge "doorfx gain lum").</summary>
        public static int Retune(float gain, float lumAlpha)
        {
            BandGain = gain; BandLumAlpha = lumAlpha;
            Bands.RemoveAll(m => m == null);
            foreach (var m in Bands) ApplyBand(m);
            return Bands.Count;
        }

        static int Int(IniSection s, string key, int fallback)
            => int.TryParse((s.Get(key) ?? "").Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) ? v : fallback;

        sealed class Spin : MonoBehaviour
        {
            public float DegreesPerSecond, BobFrom, BobTo, Period = 4f;
            void Update()
            {
                if (DegreesPerSecond != 0f) transform.Rotate(0f, DegreesPerSecond * Time.deltaTime, 0f, Space.Self);
                if (BobFrom != 0f || BobTo != 0f)
                {
                    float t = 0.5f - 0.5f * Mathf.Cos(Time.time / Mathf.Max(0.1f, Period) * 2f * Mathf.PI);
                    var lp = transform.localPosition; lp.y = Mathf.Lerp(BobFrom, BobTo, t); transform.localPosition = lp;
                }
            }
        }

        /// <summary>
        /// Plays node keys once: per frame the part's transform is scale x rotation of the interpolated keys (D3D row-vector
        /// order, i.e. Unity's localScale then localRotation; the quaternion is used as stored), its colour times the alpha
        /// track. Holds the last key at the end of the clip.
        /// </summary>
        sealed class TmKeyed : MonoBehaviour
        {
            public Motive Track;
            public Material Material;
            Color _base = Color.white;
            bool _hasBase;
            float _born = -1f;
            Renderer _renderer;

            void Update()
            {
                if (_born < 0f) _born = Time.time;
                Apply(Mathf.Min((Time.time - _born) * Track.Rate, Track.Frames));
            }

            public void Apply(float frame)
            {
                var keys = Track.Tm;
                if (keys.Count > 0)
                {
                    int i = 0;
                    while (i + 1 < keys.Count && frame > keys[i + 1].Frame) i++;
                    var a = keys[i];
                    var b = i + 1 < keys.Count ? keys[i + 1] : a;
                    float u = b.Frame > a.Frame ? Mathf.Clamp01((frame - a.Frame) / (b.Frame - a.Frame)) : 0f;
                    transform.localScale = Vector3.Lerp(a.Scale, b.Scale, u);
                    transform.localRotation = Quaternion.Slerp(a.Rot, b.Rot, u);
                }
                var alpha = Track.Alpha;
                // the renderer's material may since have been replaced by an instance (SpecialEffects' Fade)
                if (_renderer == null) _renderer = GetComponent<Renderer>();
                var mat = _renderer != null && _renderer.sharedMaterial != null ? _renderer.sharedMaterial : Material;
                if (alpha == null || alpha.Count == 0 || mat == null || !mat.HasProperty("_BaseColor")) return;
                if (!_hasBase) { _base = mat.GetColor("_BaseColor"); _hasBase = true; }
                float v = alpha[alpha.Count - 1].Value;
                if (frame <= alpha[0].Frame) v = alpha[0].Value;
                else
                    for (int k = 0; k + 1 < alpha.Count; k++)
                        if (frame <= alpha[k + 1].Frame)
                        {
                            v = Mathf.Lerp(alpha[k].Value, alpha[k + 1].Value, Mathf.InverseLerp(alpha[k].Frame, alpha[k + 1].Frame, frame));
                            break;
                        }
                // additive: the alpha scales what the part adds
                mat.SetColor("_BaseColor", _base * v);
            }
        }

        /// <summary>Plays one "00.17" track once: turn about Y and the scale keys (relative to the baked base scale).</summary>
        sealed class Keyed : MonoBehaviour
        {
            public Motive Track;
            public Vector3 Base = Vector3.one;
            float _born = -1f;

            void Update()
            {
                if (_born < 0f) _born = Time.time;
                float frame = Mathf.Min((Time.time - _born) * Track.Rate, Track.Frames);
                float t = Track.Frames > 0f ? frame / Track.Frames : 1f;
                transform.localRotation = Quaternion.Euler(0f, -Track.TurnRadians * Mathf.Rad2Deg * t, 0f);
                var keys = Track.Scales;
                if (keys.Count == 0) return;
                Vector3 s = keys[0].Scale;
                if (frame >= keys[0].Frame)
                {
                    s = keys[keys.Count - 1].Scale;
                    for (int i = 0; i + 1 < keys.Count; i++)
                        if (frame >= keys[i].Frame && frame <= keys[i + 1].Frame)
                        {
                            float u = Mathf.InverseLerp(keys[i].Frame, keys[i + 1].Frame, frame);
                            s = Vector3.Lerp(keys[i].Scale, keys[i + 1].Scale, u);
                            break;
                        }
                }
                else s = Base;
                transform.localScale = new Vector3(s.x / Mathf.Max(1e-6f, Base.x), s.y / Mathf.Max(1e-6f, Base.y), s.z / Mathf.Max(1e-6f, Base.z));
            }
        }

        /// <summary>
        /// motive/*.tsx with magic "00.1w" (object transform tracks; partly decoded from wy0114b): float rate at 0x08, then per
        /// GM object either a block "2,2,2,0" + a row-major 4x4 base matrix followed by a 0..-2 pi turn about Y over 120 frames,
        /// or a block "4,3,4,0" with a uniform scale (+0x1c) and a Y position track (+0x50, keys at 1/61/120: rest, top, rest).
        /// Anything else plays as a plain turn [approx].
        /// </summary>
        sealed class Motive
        {
            public bool HasMatrix, Turns;
            public float[] M;
            public float Uniform, BobFrom, BobTo, Seconds = 4f;
            /// <summary>"00.17" motives: scale keys (frame, x/y/z) relative to the base matrix, a turn about Y over the
            /// clip, the clip length in frames and the rate.</summary>
            public List<(float Frame, Vector3 Scale)> Scales;
            public float TurnRadians, Frames, Rate = 30f;
            /// <summary>Node keys (frame, signed scale, rotation) that replace the rest matrix, and the alpha track (frame,
            /// 0..1), of the shine-type motives (see ReadNodeKeys).</summary>
            public List<(float Frame, Vector3 Scale, Quaternion Rot)> Tm;
            public List<(float Frame, float Value)> Alpha;

            public Vector3 Apply(Vector3 v) => new Vector3(
                v.x * M[0] + v.y * M[4] + v.z * M[8] + M[12],
                v.x * M[1] + v.y * M[5] + v.z * M[9] + M[13],
                v.x * M[2] + v.y * M[6] + v.z * M[10] + M[14]);

            public static List<Motive> Read(string motive)
            {
                var list = new List<Motive>();
                if (string.IsNullOrEmpty(motive)) return list;
                string path = VcoAssets.Instance.Locator.Find("motive/" + motive + ".tsx");
                if (path == null) return list;
                byte[] b;
                try { b = File.ReadAllBytes(path); } catch (Exception) { return list; }
                if (b.Length >= 0x40 && b[0] == (byte)'0' && b[4] == (byte)'7') return ReadKeyed(b);
                if (b.Length >= 0x40 && b[0] == (byte)'0' && b[4] != (byte)'w') return ReadNodeKeys(b);
                if (b.Length < 0x40 || b[0] != (byte)'0' || b[4] != (byte)'w') return list;
                float rate = BitConverter.ToSingle(b, 8);
                for (int i = 0x10; i + 0x60 <= b.Length; i += 4)
                {
                    int a0 = BitConverter.ToInt32(b, i), a1 = BitConverter.ToInt32(b, i + 4), a2 = BitConverter.ToInt32(b, i + 8), a3 = BitConverter.ToInt32(b, i + 12);
                    if (a0 == 2 && a1 == 2 && a2 == 2 && a3 == 0)
                    {
                        var m = new float[16];
                        for (int k = 0; k < 16; k++) m[k] = BitConverter.ToSingle(b, i + 16 + k * 4);
                        list.Add(new Motive { HasMatrix = true, M = m, Turns = true, Seconds = 120f / Mathf.Max(1f, rate) });
                        i += 16 + 64 - 4;
                    }
                    else if (a0 == 4 && a1 == 3 && a2 == 4 && a3 == 0 && i + 0x58 <= b.Length)
                    {
                        float scale = Mathf.Abs(BitConverter.ToSingle(b, i + 0x1c));
                        float y = BitConverter.ToSingle(b, i + 0x50);
                        float top = y;
                        // the Y track (frame, value pairs): rest -> top -> rest
                        for (int k = i + 0x60; k + 8 <= Mathf.Min(b.Length, i + 0xb0); k += 4)
                            if (BitConverter.ToInt32(b, k) == 61) { float v = BitConverter.ToSingle(b, k + 4); if (Mathf.Abs(v - y) < 2f && v != 0f) top = v; }
                        list.Add(new Motive { Uniform = scale > 0.01f && scale < 10f ? scale : 1f, BobFrom = y, BobTo = top, Seconds = 120f / Mathf.Max(1f, rate) });
                        i += 0x58;
                    }
                }
                return list;
            }

            /// <summary>
            /// "00.1" motives with node keys (motive\shine, the hit flash), as MotiveEffect.dll reads them (loader
            /// FUN_10009710, player FUN_100016c0): a 0x1c-byte header (frames int at 0x04, rate float at 0x08, object count
            /// at 0x0c); per object 7 key counts (position x/y/z, rotation x/y/z, scale), a row-major 4x4 rest matrix, the
            /// float tracks as (int frame, float) pairs and the scale keys of 32 bytes (int frame, scale x/y/z, a quaternion
            /// the player does not read); the alpha track follows. The player draws the part with the rest matrix (its
            /// translation cleared) times scale(key / first key), then the rotation and position tracks as offsets from their
            /// first values. shine has only scale keys: rest = 0.125 x (Y -> -Z, Z -> -Y), so the dish (axis +Y in the GM)
            /// stands upright with its hollow away from the effect's +Z, and grows 1 / 10.2 / 12.7 times at frames 0 / 2 / 20;
            /// alpha 0 / 1 / 0. Here the object is found by scanning for the scale count 3 and the matrix, and the rotation
            /// and position tracks are not played [approx: shine has none]. Files without such a block give no tracks.
            /// </summary>
            static List<Motive> ReadNodeKeys(byte[] b)
            {
                var list = new List<Motive>();
                int frames = BitConverter.ToInt32(b, 4);
                float rate = BitConverter.ToSingle(b, 8);
                if (frames <= 0 || frames > 100000 || !(rate > 0f && rate < 1000f)) return list;
                for (int i = 0x10; i + 4 + 64 + 32 <= b.Length; i += 4)
                {
                    if (BitConverter.ToInt32(b, i) != 3) continue;
                    int m0 = i + 4;
                    if (Mathf.Abs(BitConverter.ToSingle(b, m0 + 60) - 1f) > 1e-4f) continue;
                    if (Mathf.Abs(BitConverter.ToSingle(b, m0 + 12)) > 1e-4f || Mathf.Abs(BitConverter.ToSingle(b, m0 + 28)) > 1e-4f || Mathf.Abs(BitConverter.ToSingle(b, m0 + 44)) > 1e-4f) continue;
                    var keys = new List<(float, Vector3, Quaternion)>();
                    int k = m0 + 64, last = -1;
                    while (k + 32 <= b.Length)
                    {
                        int f = BitConverter.ToInt32(b, k);
                        if (f <= last || f > frames) break;
                        var sc = new Vector3(BitConverter.ToSingle(b, k + 4), BitConverter.ToSingle(b, k + 8), BitConverter.ToSingle(b, k + 12));
                        var q = new Quaternion(BitConverter.ToSingle(b, k + 16), BitConverter.ToSingle(b, k + 20), BitConverter.ToSingle(b, k + 24), BitConverter.ToSingle(b, k + 28));
                        float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                        bool okScale = Mathf.Abs(sc.x) > 1e-4f && Mathf.Abs(sc.x) < 100f && Mathf.Abs(sc.y) > 1e-4f && Mathf.Abs(sc.y) < 100f && Mathf.Abs(sc.z) > 1e-4f && Mathf.Abs(sc.z) < 100f;
                        if (!okScale || Mathf.Abs(len - 1f) > 1e-3f) break;
                        keys.Add((f, sc, q));
                        last = f; k += 32;
                    }
                    if (keys.Count == 0) continue;
                    // MotiveEffect.dll (FUN_100016c0): the part's matrix is the rest matrix (translation cleared) times the
                    // scale key divided by the first scale key; the keys' quaternions are not read
                    var s0 = keys[0].Item2;
                    for (int q = 0; q < keys.Count; q++)
                    {
                        var s = keys[q].Item2;
                        keys[q] = (keys[q].Item1, new Vector3(s.x / s0.x, s.y / s0.y, s.z / s0.z), Quaternion.identity);
                    }
                    var rest = new float[16];
                    for (int q = 0; q < 16; q++) rest[q] = BitConverter.ToSingle(b, m0 + q * 4);
                    rest[12] = rest[13] = rest[14] = 0f;
                    var mo = new Motive { HasMatrix = true, M = rest, Frames = frames, Rate = rate, Seconds = frames / rate, Tm = keys, Alpha = new List<(float, float)>() };
                    // the alpha track: a count, then (frame, value) pairs from frame 0, values 0..1
                    for (int j = k; j + 4 + 16 <= b.Length && mo.Alpha.Count == 0; j += 4)
                    {
                        int n = BitConverter.ToInt32(b, j);
                        if (n < 2 || n > 64 || j + 4 + n * 8 > b.Length || BitConverter.ToInt32(b, j + 4) != 0) continue;
                        var pairs = new List<(float, float)>();
                        int prev = -1;
                        for (int p = 0; p < n; p++)
                        {
                            int f = BitConverter.ToInt32(b, j + 4 + p * 8);
                            float v = BitConverter.ToSingle(b, j + 8 + p * 8);
                            if (f <= prev || f > frames || !(v >= 0f && v <= 1f)) { pairs = null; break; }
                            pairs.Add((f, v)); prev = f;
                        }
                        if (pairs != null && pairs.Exists(x => x.Item2 > 0f)) mo.Alpha = pairs;
                    }
                    list.Add(mo);
                    i = k - 4;
                }
                return list;
            }

            /// <summary>
            /// "00.17" (effect\uplevel: frames int at 0x04, rate float at 0x08). Per animated object a block "2,2,2,n" and a
            /// row-major affine 4x4 base matrix (uplevel: uniform 0.0089 / 0.0097, shrinking the 56-70 m exporter cylinders to
            /// rings of ~0.6 m), then keys of (int frame, float value...): a turn (frame, +-2 pi) and scale keys (frame,
            /// sx, sy, sz, quaternion 0,0,0,1) that widen and stretch the rings near the end of the clip. Objects without a
            /// block (the actor-sized column) play untransformed. Partly decoded [approx].
            /// </summary>
            static List<Motive> ReadKeyed(byte[] b)
            {
                var list = new List<Motive>();
                int frames = BitConverter.ToInt32(b, 4);
                float rate = BitConverter.ToSingle(b, 8);
                if (frames <= 0 || frames > 10000) frames = 120;
                if (!(rate > 0f && rate < 1000f)) rate = 30f;
                var starts = new List<int>();
                for (int i = 0x0c; i + 16 + 64 <= b.Length; i += 4)
                {
                    if (BitConverter.ToInt32(b, i) != 2 || BitConverter.ToInt32(b, i + 4) != 2 || BitConverter.ToInt32(b, i + 8) != 2) continue;
                    int n = BitConverter.ToInt32(b, i + 12);
                    if (n < 0 || n > 64) continue;
                    float w = BitConverter.ToSingle(b, i + 16 + 60);
                    if (Mathf.Abs(w - 1f) > 1e-4f || Mathf.Abs(BitConverter.ToSingle(b, i + 16 + 12)) > 1e-4f) continue;
                    starts.Add(i);
                    i += 16 + 64 - 4;
                }
                for (int k = 0; k < starts.Count; k++)
                {
                    int at = starts[k], end = k + 1 < starts.Count ? starts[k + 1] : b.Length;
                    var m = new float[16];
                    for (int j = 0; j < 16; j++) m[j] = BitConverter.ToSingle(b, at + 16 + j * 4);
                    var mo = new Motive { HasMatrix = true, M = m, Frames = frames, Rate = rate, Seconds = frames / rate, Scales = new List<(float, Vector3)>() };
                    for (int i = at + 16 + 64; i + 4 <= end; i += 4)
                    {
                        int f = BitConverter.ToInt32(b, i);
                        if (f < 0 || f > frames) continue;
                        if (i + 8 <= end)
                        {
                            float v = BitConverter.ToSingle(b, i + 4);
                            if (f > 0 && Mathf.Abs(Mathf.Abs(v) - 2f * Mathf.PI) < 0.01f) { mo.TurnRadians = v * frames / f; mo.Turns = true; continue; }
                        }
                        if (i + 32 > end) continue;
                        float sx = BitConverter.ToSingle(b, i + 4), sy = BitConverter.ToSingle(b, i + 8), sz = BitConverter.ToSingle(b, i + 12);
                        float q0 = BitConverter.ToSingle(b, i + 16), q1 = BitConverter.ToSingle(b, i + 20), q2 = BitConverter.ToSingle(b, i + 24), q3 = BitConverter.ToSingle(b, i + 28);
                        bool scale = sx > 1e-4f && sx < 100f && sy > 1e-4f && sy < 100f && sz > 1e-4f && sz < 100f;
                        bool unitQ = Mathf.Abs(q0) < 1e-3f && Mathf.Abs(q1) < 1e-3f && Mathf.Abs(q2) < 1e-3f && Mathf.Abs(q3 - 1f) < 1e-3f;
                        if (scale && unitQ) { mo.Scales.Add((f, new Vector3(sx, sy, sz))); i += 28; }
                    }
                    mo.Scales.Sort((x, y) => x.Frame.CompareTo(y.Frame));
                    list.Add(mo);
                }
                return list;
            }
        }
    }
}

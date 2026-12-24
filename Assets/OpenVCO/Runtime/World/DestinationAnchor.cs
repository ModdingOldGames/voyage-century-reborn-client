using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The move-order marker: the original's DIndicator [RE: BBO GameProj DLandRole / DOceanRole::CreateSceneObj create
    /// "DIndicator" and send it (0, "goto", 0): model MODELS/goto.GM with motive motive/goto.tsx, technique motivefactor80,
    /// played looping; DSceneObjBase::MoveObj hides it (1), puts it at the picked point (2, x, y, z) and shows it (1, 1) on
    /// every move order, on land and at sea; the 0.70 GameProj.dll carries the same "goto" indicator]. goto.GM holds three
    /// objects: the anchor card (tag.TGA) and two ground glows (GLOW1.TGA, glow.TGA). goto.tsx (90 frames at 30 / s):
    /// the anchor bobs between 0.227 and 0.340 m every second and turns once about Y in 3 s; the first glow pulses 1.2 /
    /// 0.84 each half second; the second glow (1.7) flashes (visibility track, 1 at frames 25-28, 55-58, 85-88) while it
    /// snaps to 1.2. motivefactor80 = srcalpha / one with texture alpha x the motive's factor (DLL/Techniques/motive.sha).
    /// Everything is read from the client install at run time. The original hides it only on the next order; OpenVCO also
    /// removes it when the character / ship arrives or stops.
    /// </summary>
    public sealed class DestinationAnchor : MonoBehaviour
    {
        const string Model = "goto.GM", MotiveName = "goto";

        sealed class Track
        {
            public List<(float F, float V)>[] Channels = new List<(float, float)>[6]; // pos x y z, rot x y z (radians)
            public List<(float F, Vector3 S)> Scales = new List<(float, Vector3)>();
            public List<(float F, float V)> Visibility;
            public Vector3 BasePos = Vector3.zero, BaseScale = Vector3.one;
            public Quaternion BaseRot = Quaternion.identity;
        }

        readonly List<(Transform T, Material M, Track K)> _parts = new List<(Transform, Material, Track)>();
        float _frames = 90f, _rate = 30f, _born;
        Transform _mover;
        Vector3 _target, _lastMoverPos;
        float _stillSince, _arriveRadius, _stallStep = 0.1f;

        public static DestinationAnchor Create()
        {
            var go = new GameObject("[OpenVCO DestinationAnchor]");
            var a = go.AddComponent<DestinationAnchor>();
            try { a.Build(); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] destination marker " + Model + ": " + e.Message); }
            go.SetActive(false);
            return a;
        }

        /// <summary>Shows the marker at p (restarting its motive) until mover reaches it or stops, or Hide.</summary>
        public void Show(Vector3 p, Transform mover, bool ship, bool worldMap = false)
        {
            // The area map also uses this lifetime, even on installs missing the 3D model.
            _target = p;
            transform.position = p + Vector3.up * 0.02f;
            _mover = mover;
            // the world map draws everything at about 1/22 of port scale (a ship there is ~0.5 units long)
            _arriveRadius = !ship ? 0.6f : worldMap ? 0.4f : 6f;
            _stallStep = worldMap ? 0.02f : 0.1f;
            _born = Time.time;
            _stillSince = Time.time;
            _lastMoverPos = mover != null ? mover.position : p;
            gameObject.SetActive(true);
            Animate(0f);
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void Update()
        {
            if (_mover == null) { Hide(); return; }
            var m = _mover.position;
            var d = m - _target; d.y = 0f;
            if (d.sqrMagnitude <= _arriveRadius * _arriveRadius) { Hide(); return; }
            // stopped short (blocked, a server correction): no longer heading there. Measured over a distance, not per frame:
            // a ship gathering way (or the 1/22-scale world-map toy) moves less than a hair per frame at a high frame rate,
            // and the per-frame test hid the anchor a split second after every sail order (audit 2026-12-12)
            var moved = m - _lastMoverPos; moved.y = 0f;
            if (moved.sqrMagnitude > _stallStep * _stallStep) { _lastMoverPos = m; _stillSince = Time.time; }
            else if (Time.time - _stillSince > 2f && Time.time - _born > 2f) { Hide(); return; }
            Animate(Time.time - _born);
        }

        void Animate(float age)
        {
            float f = _frames > 0f ? Mathf.Repeat(age * _rate, _frames) : 0f;
            bool drawn = !OpenVCO.UI.VcoUi.HudHidden; // no marker in a trailer take
            foreach (var (t, mat, k) in _parts)
            {
                if (t.gameObject.activeSelf != drawn) t.gameObject.SetActive(drawn);
                if (k == null) continue;
                var bp = k.BasePos;
                var pos = new Vector3(Eval(k.Channels[0], f, bp.x), Eval(k.Channels[1], f, bp.y), Eval(k.Channels[2], f, bp.z));
                bool turns = k.Channels[3].Count > 0 || k.Channels[4].Count > 0 || k.Channels[5].Count > 0;
                var rot = turns
                    ? Quaternion.Euler(Eval(k.Channels[3], f, 0f) * Mathf.Rad2Deg, Eval(k.Channels[4], f, 0f) * Mathf.Rad2Deg, Eval(k.Channels[5], f, 0f) * Mathf.Rad2Deg)
                    : k.BaseRot;
                t.localPosition = pos;
                t.localRotation = rot;
                t.localScale = k.Scales.Count > 0 ? EvalScale(k.Scales, f) : k.BaseScale;
                if (mat != null) mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, k.Visibility != null ? Mathf.Clamp01(Eval(k.Visibility, f, 1f)) : 1f));
            }
        }

        static float Eval(List<(float F, float V)> keys, float f, float fallback)
        {
            if (keys == null || keys.Count == 0) return fallback;
            if (f <= keys[0].F) return keys[0].V;
            for (int i = 0; i + 1 < keys.Count; i++)
                if (f <= keys[i + 1].F)
                {
                    float span = keys[i + 1].F - keys[i].F;
                    return span <= 0f ? keys[i + 1].V : Mathf.Lerp(keys[i].V, keys[i + 1].V, (f - keys[i].F) / span);
                }
            return keys[keys.Count - 1].V;
        }

        static Vector3 EvalScale(List<(float F, Vector3 S)> keys, float f)
        {
            if (f <= keys[0].F) return keys[0].S;
            for (int i = 0; i + 1 < keys.Count; i++)
                if (f <= keys[i + 1].F)
                {
                    float span = keys[i + 1].F - keys[i].F;
                    return span <= 0f ? keys[i + 1].S : Vector3.Lerp(keys[i].S, keys[i + 1].S, (f - keys[i].F) / span);
                }
            return keys[keys.Count - 1].S;
        }

        void Build()
        {
            var loc = VcoAssets.Instance.Locator;
            string file = loc.FindModel(Model) ?? throw new FileNotFoundException("not in the client install");
            var gm = GmModel.Load(file);
            var tracks = ReadMotive(loc.Find("motive/" + MotiveName + ".tsx"), out _frames, out _rate);
            var folders = new List<string> { "particles\\", "effect\\" };
            string folder = Path.GetDirectoryName(file);
            for (int oi = 0; oi < gm.Objects.Length; oi++)
            {
                var obj = gm.Objects[oi];
                if (obj.TriangleCount == 0 || obj.VertexCount == 0 || !VcoAssets.Drawn(obj)) continue;
                var b = gm.Buffers[obj.BufferIndex];
                var v = new Vector3[obj.VertexCount]; var uv = new Vector2[obj.VertexCount]; var col = new Color32[obj.VertexCount];
                for (int i = 0; i < obj.VertexCount; i++)
                {
                    var p = b.Positions[obj.FirstVertex + i]; v[i] = new Vector3(p.X, p.Y, p.Z);
                    if (b.UVs.Length > 0 && b.UVs[0].Length > obj.FirstVertex + i) { var t = b.UVs[0][obj.FirstVertex + i]; uv[i] = new Vector2(t.X, 1f - t.Y); }
                    col[i] = new Color32(255, 255, 255, 255);
                }
                var tris = new int[obj.TriangleCount * 3];
                for (int i = 0; i < tris.Length; i++) tris[i] = gm.Indices[obj.FirstTriangle * 3 + i];
                var mesh = new Mesh { name = "goto/" + oi, vertices = v, uv = uv, colors32 = col, triangles = tris };
                mesh.RecalculateBounds();

                string texPath = null;
                int mi = obj.MaterialIndex;
                if (mi >= 0 && mi < gm.Materials.Length)
                {
                    int ti = gm.Materials[mi].DiffuseTexture;
                    if (ti >= 0 && ti < gm.Textures.Length)
                    {
                        string t = gm.Textures[ti];
                        texPath = loc.FindTexture(t, folders);
                        if (texPath == null && File.Exists(Path.Combine(folder, t + ".tx"))) texPath = Path.Combine(folder, t + ".tx");
                    }
                }
                // motivefactor80: srcalpha / one, alpha = texture alpha x factor (the shader premultiplies for Dst One)
                var mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "goto " + oi };
                var tex = texPath != null ? VcoAssets.Instance.Texture(texPath) : null;
                if (tex != null) mat.SetTexture("_BaseMap", tex);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.renderQueue = 3100;

                var child = new GameObject("part" + oi);
                child.transform.SetParent(transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _parts.Add((child.transform, mat, oi < tracks.Count ? tracks[oi] : null));
            }
        }

        /// <summary>
        /// A "00.1" motive (as read from goto.tsx / 4000292.tsx): int frames at 0x04, float rate at 0x08, the object count
        /// three times and a 0 at 0x0c, then per object six key counts (position x y z, rotation x y z), a scale key count, a
        /// row-major 4x4 base matrix (D3D row vectors), the (int frame, float value) keys of the six channels and the scale
        /// keys (int frame, sx sy sz, quaternion). After the objects one 0x70 block per object; a flag 1 starts a visibility
        /// (factor) track: count, then (int frame, float 0..1) pairs. Decoded from these two files [approx].
        /// </summary>
        static List<Track> ReadMotive(string path, out float frames, out float rate)
        {
            frames = 90f; rate = 30f;
            var list = new List<Track>();
            if (path == null) return list;
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 0x20 || b[0] != (byte)'0' || b[1] != (byte)'0' || b[2] != (byte)'.' || b[3] != (byte)'1') return list;
            int fr = BitConverter.ToInt32(b, 4);
            float rt = BitConverter.ToSingle(b, 8);
            if (fr > 0 && fr < 100000) frames = fr;
            if (rt > 0f && rt < 1000f) rate = rt;
            int n = BitConverter.ToInt32(b, 0x0c);
            if (n <= 0 || n > 64) return list;
            int p = 0x1c;
            for (int o = 0; o < n; o++)
            {
                if (p + 28 + 64 > b.Length) return list;
                var counts = new int[7];
                for (int k = 0; k < 7; k++) { counts[k] = BitConverter.ToInt32(b, p + k * 4); if (counts[k] < 0 || counts[k] > 10000) return list; }
                p += 28;
                var m = new float[16];
                for (int k = 0; k < 16; k++) m[k] = BitConverter.ToSingle(b, p + k * 4);
                p += 64;
                var tr = new Track();
                var r0 = new Vector3(m[0], m[1], m[2]); var r1 = new Vector3(m[4], m[5], m[6]); var r2 = new Vector3(m[8], m[9], m[10]);
                tr.BasePos = new Vector3(m[12], m[13], m[14]);
                tr.BaseScale = new Vector3(r0.magnitude, r1.magnitude, r2.magnitude);
                if (r2.sqrMagnitude > 1e-12f && r1.sqrMagnitude > 1e-12f) tr.BaseRot = Quaternion.LookRotation(r2.normalized, r1.normalized);
                for (int c = 0; c < 6; c++)
                {
                    tr.Channels[c] = new List<(float, float)>();
                    if (p + counts[c] * 8 > b.Length) return list;
                    for (int k = 0; k < counts[c]; k++, p += 8) tr.Channels[c].Add((BitConverter.ToInt32(b, p), BitConverter.ToSingle(b, p + 4)));
                }
                if (p + counts[6] * 32 > b.Length) return list;
                for (int k = 0; k < counts[6]; k++, p += 32)
                    tr.Scales.Add((BitConverter.ToInt32(b, p), new Vector3(BitConverter.ToSingle(b, p + 4), BitConverter.ToSingle(b, p + 8), BitConverter.ToSingle(b, p + 12))));
                list.Add(tr);
            }
            // visibility tracks: a count followed by (frame, 0..1) pairs whose frames rise to the clip end
            int visStart = p;
            for (int i = visStart; i + 4 <= b.Length; i += 4)
            {
                int cnt = BitConverter.ToInt32(b, i);
                if (cnt < 2 || cnt > 1000 || i + 4 + cnt * 8 > b.Length) continue;
                var keys = new List<(float, float)>();
                int last = -1;
                bool ok = true;
                for (int k = 0; k < cnt && ok; k++)
                {
                    int f = BitConverter.ToInt32(b, i + 4 + k * 8);
                    float v = BitConverter.ToSingle(b, i + 8 + k * 8);
                    if (f < last || f > frames || !(v >= 0f && v <= 1f)) ok = false;
                    last = f;
                    keys.Add((f, v));
                }
                if (!ok || last != (int)frames) continue;
                int obj = Mathf.Clamp((i - visStart) / 0x70, 0, list.Count - 1);
                list[obj].Visibility = keys;
                i += cnt * 8;
            }
            return list;
        }
    }
}

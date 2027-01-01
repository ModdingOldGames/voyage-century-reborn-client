// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/rigging/src/sail.cpp (LoadSailIni, wind table), sailone.cpp (goWave, GoVWave, GoTWave), rope.cpp
// (ROPE::SetVertexes, LoadIni), vant.cpp (VANT ropes and ratline quad, LoadIni), flag.cpp (LoadIni), GPL-3.0
using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Rigging.dll behaviour from resource/ini/rigging.ini (the same four sections and keys as Storm's rigging, typos
    /// included): [SAILS] fSsailWindDepend / fTsailWindDepend / fWindAdding / WINDVECTOR_QNT, _SINCR, _SADD, _TINCR, _TADD
    /// drive the cloth flutter; [ROPES] fWIDTH, fSEG_LENGTH, fWAVE, fMinDeepMul / fVarDeepMul, fTexHeight, TextureName
    /// sail_rope.tga give tube ropes that sag; [VANTS] fWidth, fRopeQuant, fTreangWidth / Height, fHRopeHeight, the
    /// vant.tga UV ranges give the shrouds; [FLAGS] fWindAm, fDownVal, fSegLen shape the flags.
    /// </summary>
    public static class RiggingIni
    {
        public static float SsailWindDepend = 0.3f, TsailWindDepend = 0.1f, WindAdding = 0.5f;
        public static int WindQnt = 200, SIncr = 40, SAdd = 10, TIncr = 30, TAdd = 8;
        public static float RopeWidth = 0.06f, RopeSegLength = 2f, RopeWave = 0.1f, MinDeepMul = 1f, VarDeepMul = 0.7f, RopeTexHeight = 0.2f;
        public static string RopeTexture = "sail_rope.tga", VantTexture = "vant.tga";
        public static float VantWidth = 0.07f, TreangWidth = 1.2f, TreangHeight = 1f, HRopeHeight = 1f;
        public static int VantRopes = 5;
        public static float HRopeXbeg = 0.5f, HRopeXend = 1f, TreangXbeg = 0.125f, TreangXend = 0.5f, TreangYbeg = 0f, TreangYend = 0.9f;
        public static float VRopeXbeg = 0f, VRopeXend = 0.125f;
        public static float FlagWindAm = 0.2f, FlagDownVal = 0.07f, FlagSegLen = 0.5f;
        static bool _loaded;

        public static void Ensure()
        {
            if (_loaded) return;
            _loaded = true;
            var ini = VcoIni.Load("ini/rigging.ini");
            if (ini == null) return;
            var s = ini.GetSection("SAILS");
            SsailWindDepend = VcoIni.F(s, "fSsailWindDepend", SsailWindDepend);
            TsailWindDepend = VcoIni.F(s, "fTsailWindDepend", TsailWindDepend);
            WindAdding = VcoIni.F(s, "fWindAdding", WindAdding);
            WindQnt = Mathf.Max(8, VcoIni.I(s, "WINDVECTOR_QNT", WindQnt));
            SIncr = VcoIni.I(s, "WINDVECTOR_SINCR", SIncr); SAdd = VcoIni.I(s, "WINDVECTOR_SADD", SAdd);
            TIncr = VcoIni.I(s, "WINDVECTOR_TINCR", TIncr); TAdd = VcoIni.I(s, "WINDVECTOR_TADD", TAdd);
            SailRoll.Seconds = 1f / (Mathf.Max(0.00001f, VcoIni.F(s, "ROLLINGSPEED", 0.0003f)) * 1000f);
            SailRoll.RollZ = VcoIni.F(s, "ROLL_Z_VAL", SailRoll.RollZ); SailRoll.RollY = VcoIni.F(s, "ROLL_Y_VAL", SailRoll.RollY);
            var r = ini.GetSection("ROPES");
            RopeWidth = VcoIni.F(r, "fWIDTH", RopeWidth);
            RopeSegLength = Mathf.Max(0.2f, VcoIni.F(r, "fSEG_LENGTH", RopeSegLength));
            RopeWave = VcoIni.F(r, "fWAVE", RopeWave);
            MinDeepMul = VcoIni.F(r, "fMinDeepMul", MinDeepMul);
            VarDeepMul = VcoIni.F(r, "fVarDeepMul", VarDeepMul);
            RopeTexHeight = Mathf.Max(0.01f, VcoIni.F(r, "fTexHeight", RopeTexHeight));
            RopeTexture = r?.Get("TextureName")?.Trim() ?? RopeTexture;
            var v = ini.GetSection("VANTS");
            VantTexture = v?.Get("TextureName")?.Trim() ?? VantTexture;
            VantWidth = VcoIni.F(v, "fWidth", VantWidth);
            VantRopes = Mathf.Max(2, VcoIni.I(v, "fRopeQuant", VantRopes));
            TreangWidth = VcoIni.F(v, "fTreangWidth", TreangWidth);
            TreangHeight = VcoIni.F(v, "fTreangHeight", TreangHeight);
            HRopeHeight = Mathf.Max(0.05f, VcoIni.F(v, "fHRopeHeight", HRopeHeight));
            HRopeXbeg = VcoIni.F(v, "fHRopeXbeg", HRopeXbeg); HRopeXend = VcoIni.F(v, "fHRopeXend", HRopeXend);
            TreangXbeg = VcoIni.F(v, "fTreangXbeg", TreangXbeg); TreangXend = VcoIni.F(v, "fTreangXend", TreangXend);
            TreangYbeg = VcoIni.F(v, "fTreangYbeg", TreangYbeg); TreangYend = VcoIni.F(v, "fTreangYend", TreangYend);
            VRopeXbeg = VcoIni.F(v, "fVRopeXbeg", VRopeXbeg); VRopeXend = VcoIni.F(v, "fVRopeXend", VRopeXend);
            var f = ini.GetSection("FLAGS");
            FlagWindAm = VcoIni.F(f, "fWindAm", FlagWindAm);
            FlagDownVal = VcoIni.F(f, "fDownVal", FlagDownVal);
            FlagSegLen = Mathf.Max(0.1f, VcoIni.F(f, "fSegLen", FlagSegLen));
        }

        /// <summary>Storm's globalWind.base: wind speed / maximum, here the server's WindLevel on the 0..4 visual scale (1 = a breeze; SceneEnvironment.VisualWind).</summary>
        public static float WindBase
        {
            get
            {
                var env = SceneEnvironment.Instance;
                float level = env != null ? env.RawWind : 1f;
                return Mathf.Clamp01(0.3f + 0.15f * Mathf.Clamp(level, 0f, 4.67f));
            }
        }
    }

    /// <summary>
    /// Builds the standing and running rigging of a ship prototype in ship space: ropes between rbN / reN labels as
    /// 6-sided tubes (fWIDTH) with Storm's parabolic sag deepVal x 4 t (1 - t) (deepVal = fWAVE x (fMinDeepMul +
    /// fVarDeepMul x sin(phase)), a fixed phase per rope), one ring per fSEG_LENGTH, sail_rope.tga repeated every
    /// fTexHeight; shrouds from vNNb / vNNf (feet) and vNNu (head): Storm's VANT — fRopeQuant tubes from a fTreangWidth
    /// bar fTreangHeight under the head down to points spread between the feet, the head triangle and the ratlines as
    /// vant.tga quads (ratlines tiled once per fHRopeHeight).
    /// </summary>
    public static class ShipRigging
    {
        const int Edge = 6;
        static Material _ropeMat, _vantMat;

        /// <param name="clews">the lower corners of the sails: "101_3" is corner 3 of sail 101, where it is with the sail set and
        /// furled. A rope named for a corner and made fast to it goes up to the yard with it.</param>
        public static void Build(Transform root, List<(string Node, string Name, Vector3 Pos)> labels, List<(string Name, Vector3 Set, Vector3 Furled)> clews = null)
        {
            RiggingIni.Ensure();
            var starts = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            var ends = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            var vants = new Dictionary<string, Dictionary<char, Vector3>>();
            foreach (var l in labels)
            {
                string n = l.Name;
                if (n.Length > 2 && n.StartsWith("rb", StringComparison.OrdinalIgnoreCase)) starts[n.Substring(2)] = l.Pos;
                else if (n.Length > 2 && n.StartsWith("re", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("rey", StringComparison.OrdinalIgnoreCase)) ends[n.Substring(2)] = l.Pos;
                else if (l.Node.Equals("vant", StringComparison.OrdinalIgnoreCase) && n.Length >= 4)
                {
                    string k = n.Substring(0, n.Length - 1);
                    if (!vants.TryGetValue(k, out var d)) vants[k] = d = new Dictionary<char, Vector3>();
                    d[char.ToLowerInvariant(n[n.Length - 1])] = l.Pos;
                }
            }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            var rng = new System.Random(labels.Count * 7919 + 17);
            var sv = new List<Vector3>(); var suv = new List<Vector2>(); var st = new List<int>(); // ropes on the sails' corners
            var up3 = new List<Vector3>();
            float r = RiggingIni.RopeWidth * 0.5f;
            foreach (var s in starts)
            {
                if (!ends.TryGetValue(s.Key, out var e) || (e - s.Value).sqrMagnitude < 0.01f) continue;
                float deep = RiggingIni.RopeWave * (RiggingIni.MinDeepMul + RiggingIni.VarDeepMul * Mathf.Sin((float)rng.NextDouble() * Mathf.PI * 2f));
                Vector3 a2 = WithSail(s.Key, s.Value, clews), e2 = WithSail(s.Key, e, clews);
                if (a2 == s.Value && e2 == e) { Tube(s.Value, e, r, deep, v, uv, t); continue; }
                int seg = Tube(s.Value, e, r, deep, sv, suv, st);
                if ((e2 - a2).sqrMagnitude < 0.01f) e2 = a2 + (e - s.Value).normalized * 0.1f;
                Tube(a2, e2, r, deep, up3, new List<Vector2>(), new List<int>(), seg);
            }
            // shrouds
            var vv = new List<Vector3>(); var vuv = new List<Vector2>(); var vt = new List<int>();
            float vr = RiggingIni.VantWidth * 0.5f;
            foreach (var d in vants.Values)
            {
                if (!d.TryGetValue('u', out var up) || !d.TryGetValue('b', out var lp) || !d.TryGetValue('f', out var rp)) continue;
                Vector3 horz = (rp - lp).normalized;
                Vector3 mid = (lp + rp) * 0.5f;
                Vector3 vert = (up - mid).normalized;
                float h = (up - mid).magnitude;
                if (h < 0.5f) continue;
                float bar = Mathf.Min(RiggingIni.TreangWidth, (rp - lp).magnitude * 0.5f);
                float th = Mathf.Min(RiggingIni.TreangHeight, h * 0.25f);
                Vector3 barMid = up - vert * th;
                // head triangle (vant.tga treang region)
                Vector3 n = Vector3.Cross(horz, vert).normalized;
                int b0 = vv.Count;
                vv.Add(up); vv.Add(barMid - horz * bar * 0.5f); vv.Add(barMid + horz * bar * 0.5f);
                vuv.Add(new Vector2((RiggingIni.TreangXbeg + RiggingIni.TreangXend) * 0.5f, 1f - RiggingIni.TreangYbeg));
                vuv.Add(new Vector2(RiggingIni.TreangXbeg, 1f - RiggingIni.TreangYend));
                vuv.Add(new Vector2(RiggingIni.TreangXend, 1f - RiggingIni.TreangYend));
                vt.Add(b0); vt.Add(b0 + 1); vt.Add(b0 + 2);
                // ratlines: a quad between the bar and the feet, tiled once per fHRopeHeight
                float reps = Mathf.Max(1f, Mathf.Round((barMid - mid).magnitude / RiggingIni.HRopeHeight));
                int q0 = vv.Count;
                vv.Add(barMid - horz * bar * 0.5f); vv.Add(barMid + horz * bar * 0.5f); vv.Add(rp); vv.Add(lp);
                vuv.Add(new Vector2(RiggingIni.HRopeXbeg, reps)); vuv.Add(new Vector2(RiggingIni.HRopeXend, reps));
                vuv.Add(new Vector2(RiggingIni.HRopeXend, 0)); vuv.Add(new Vector2(RiggingIni.HRopeXbeg, 0));
                vt.Add(q0); vt.Add(q0 + 1); vt.Add(q0 + 2); vt.Add(q0); vt.Add(q0 + 2); vt.Add(q0 + 3);
                // the vertical shroud ropes
                for (int i = 0; i < RiggingIni.VantRopes; i++)
                {
                    float k = i / (float)(RiggingIni.VantRopes - 1);
                    Vector3 top = barMid + horz * bar * (k - 0.5f);
                    Vector3 foot = Vector3.Lerp(lp, rp, k);
                    Tube(foot, top, vr, 0f, v, uv, t);
                }
            }
            if (t.Count > 0)
            {
                var mesh = new Mesh { name = "ropes", indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                Add(root, "rigging", mesh, RopeMaterial());
            }
            if (st.Count > 0)
            {
                var mesh = new Mesh { name = "sheets" };
                mesh.SetVertices(sv); mesh.SetUVs(0, suv); mesh.SetTriangles(st, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                mesh.SetUVs(SailFlutter.FurledPlace, up3);
                Add(root, "sheets", mesh, RopeMaterial()).AddComponent<SailFlutter>();
            }
            if (vt.Count > 0)
            {
                var mesh = new Mesh { name = "vants" };
                mesh.SetVertices(vv); mesh.SetUVs(0, vuv); mesh.SetTriangles(vt, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var m = VantMaterial();
                if (m != null) Add(root, "vants", mesh, m);
            }
        }

        /// <summary>Where the end of a rope is with the sails furled: with the sail's corner it is made fast to, else where it was.</summary>
        static Vector3 WithSail(string rope, Vector3 end, List<(string Name, Vector3 Set, Vector3 Furled)> clews)
        {
            if (clews == null) return end;
            float near = 0.5f * 0.5f;
            var to = end;
            foreach (var c in clews)
                if ((c.Set - end).sqrMagnitude < near && string.Equals(c.Name, rope, StringComparison.OrdinalIgnoreCase)) { near = (c.Set - end).sqrMagnitude; to = end + (c.Furled - c.Set); }
            return to;
        }

        static GameObject Add(Transform root, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>A rope tube a -> b, sagging by deep x 4 t (1 - t) (Storm ROPE::SetVertexes). Returns its number of segments.</summary>
        static int Tube(Vector3 a, Vector3 b, float radius, float deep, List<Vector3> v, List<Vector2> uv, List<int> t, int segments = 0)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            int seg = Mathf.Clamp(Mathf.CeilToInt(len / RiggingIni.RopeSegLength), 1, 32);
            if (deep == 0f) seg = 1;
            if (segments > 0) seg = segments;
            Vector3 fwd = dir / len;
            Vector3 side = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 up2 = Vector3.Cross(side, fwd);
            int start = v.Count;
            for (int s = 0; s <= seg; s++)
            {
                float k = s / (float)seg;
                Vector3 c = a + dir * k + Vector3.down * deep * 4f * k * (1f - k);
                for (int e = 0; e < Edge; e++)
                {
                    float ang = e / (float)Edge * Mathf.PI * 2f;
                    v.Add(c + (side * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * radius);
                    uv.Add(new Vector2(e / (float)Edge, len * k / RiggingIni.RopeTexHeight * 0.05f));
                }
            }
            for (int s = 0; s < seg; s++)
            for (int e = 0; e < Edge; e++)
            {
                int i0 = start + s * Edge + e, i1 = start + s * Edge + (e + 1) % Edge;
                int j0 = i0 + Edge, j1 = i1 + Edge;
                t.Add(i0); t.Add(j0); t.Add(i1); t.Add(i1); t.Add(j0); t.Add(j1);
            }
            return seg;
        }

        static Material RopeMaterial()
        {
            if (_ropeMat != null) return _ropeMat;
            string tex = VcoAssets.Instance.Locator.FindTexture(RiggingIni.RopeTexture);
            _ropeMat = new Material(VcoAssets.Instance.ActorMaterial(tex)) { name = "rope " + RiggingIni.RopeTexture };
            _ropeMat.SetFloat("_Cutoff", 0f);
            return _ropeMat;
        }

        static Material VantMaterial()
        {
            if (_vantMat != null) return _vantMat;
            string tex = VcoAssets.Instance.Locator.FindTexture(RiggingIni.VantTexture);
            if (tex == null) return null;
            _vantMat = VcoAssets.Instance.ActorMaterial(tex);
            return _vantMat;
        }
    }

    /// <summary>
    /// Sail cloth flutter (Storm SAILONE::goWave / GoVWave / GoTWave): every frame the wind-table index advances by
    /// WINDVECTOR_SADD (square) / _TADD (triangle) x dt x 0.02 entries of WINDVECTOR_QNT, so a square sail ripples at
    /// 10 x 0.02 x 1000 / 200 = 1 Hz; each pair of the 13 cloth columns lags the previous pair by WINDVECTOR_SINCR / _TINCR
    /// entries; a column's bulge is sin(phase) x the amplitude fSsailWindDepend x height x (wind + fWindAdding) /
    /// (fWindAdding + 1) / 8 x (k + 1/13) x (0.5 wind + 0.1), k = 0 at the leeches, 0.5 in the middle, integrated down the
    /// column (strongest at the foot). Vertex data (column, profile, kind) is baked into UV2 by ShipFactory.
    /// It also takes the cloth in and lets it fall (<see cref="Furl"/>): every vertex goes from its place in the set sail to the one it
    /// has in the roll under the yard. Modelled sails and the ropes on the sails' corners have only that second place.
    /// </summary>
    public sealed class SailFlutter : MonoBehaviour
    {
        Mesh _mesh;
        Vector3[] _base, _normals, _work;
        Vector4[] _data; // x: column 0..12, y: profile weight, z: 1 square / 0 triangle, w: sail height
        float _idxS, _idxT;
        /// <summary>Texture channels of the mesh that hold each vertex' place and normal with the sails furled.</summary>
        public const int FurledPlace = 3, FurledNormal = 4;
        Vector3[] _rolled, _rolledNormals, _light;
        float _shown;

        /// <summary>How far the sails are taken in (<see cref="SailRoll"/>): 0 set, 1 furled.</summary>
        [System.NonSerialized] public float Furl;

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) { enabled = false; return; }
            _mesh = Instantiate(mf.sharedMesh);
            _mesh.MarkDynamic();
            mf.sharedMesh = _mesh;
            _base = _mesh.vertices;
            _normals = _mesh.normals;
            _work = new Vector3[_base.Length];
            var places = new List<Vector3>(); _mesh.GetUVs(FurledPlace, places);
            if (places.Count == _base.Length)
            {
                _rolled = places.ToArray();
                var bounds = _mesh.bounds;
                foreach (var p in _rolled) bounds.Encapsulate(p);
                _mesh.bounds = bounds;
                var n = new List<Vector3>(); _mesh.GetUVs(FurledNormal, n);
                if (n.Count == _base.Length) { _rolledNormals = n.ToArray(); _light = (Vector3[])_normals.Clone(); }
            }
            var d = new List<Vector4>();
            _mesh.GetUVs(2, d);
            if (d.Count != _base.Length) { if (_rolled == null) enabled = false; return; }
            _data = d.ToArray();
            _idxS = UnityEngine.Random.value * RiggingIni.WindQnt;
            _idxT = UnityEngine.Random.value * RiggingIni.WindQnt;
        }

        void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

        void LateUpdate()
        {
            if (_mesh == null) return;
            // only animate what is on screen and near enough to see cloth move
            float furl = _rolled != null ? Mathf.Clamp01(Furl) : 0f;
            bool turned = furl != _shown;
            var cam = Camera.main;
            bool wave = _data != null && furl < 1f && cam != null && (cam.transform.position - transform.position).sqrMagnitude <= 400f * 400f;
            if (!wave && !turned) return;
            _shown = furl;
            if (turned && _rolledNormals != null)
            {
                for (int i = 0; i < _light.Length; i++) _light[i] = Vector3.Lerp(_normals[i], _rolledNormals[i], furl).normalized;
                _mesh.normals = _light;
            }
            if (!wave)
            {
                for (int i = 0; i < _base.Length; i++) _work[i] = Vector3.LerpUnclamped(_base[i], _rolled[i], furl);
                _mesh.vertices = _work;
                return;
            }
            float dt = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            int q = RiggingIni.WindQnt;
            _idxS = Mathf.Repeat(_idxS + RiggingIni.SAdd * dt * 0.02f, q);
            _idxT = Mathf.Repeat(_idxT + RiggingIni.TAdd * dt * 0.02f, q);
            float wb = RiggingIni.WindBase, add = RiggingIni.WindAdding;
            float windComp = wb * 0.5f + 0.1f;
            for (int i = 0; i < _base.Length; i++)
            {
                var dd = _data[i];
                bool square = dd.z > 0.5f;
                int pairs = (int)(dd.x * 0.5f);
                float idx = (square ? _idxS : _idxT) + pairs * (square ? RiggingIni.SIncr : RiggingIni.TIncr);
                float s = Mathf.Sin(idx / q * Mathf.PI * 2f);
                float depend = square ? RiggingIni.SsailWindDepend : RiggingIni.TsailWindDepend;
                float amp = depend * dd.w * (wb + add) / (add + 1f) / 8f * windComp;
                _work[i] = _base[i] + _normals[i] * (s * amp * dd.y);
                if (furl > 0f) _work[i] = Vector3.LerpUnclamped(_work[i], _rolled[i], furl);
            }
            _mesh.vertices = _work;
        }
    }

    /// <summary>
    /// Flags (Storm FLAG): the fly waves along its length, phase running from the hoist to the fly end, amplitude
    /// fWindAm x length growing towards the free end, and droops by fDownVal x length at the fly end. Vertex data: UV2.x =
    /// position along the fly 0..1, UV2.y = flag length, UV2.z..w unused; the side direction is the mesh normal.
    /// </summary>
    public sealed class FlagWave : MonoBehaviour
    {
        Mesh _mesh;
        Vector3[] _base, _normals, _work;
        Vector4[] _data;
        float _phase;

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) { enabled = false; return; }
            _mesh = Instantiate(mf.sharedMesh);
            _mesh.MarkDynamic();
            mf.sharedMesh = _mesh;
            _base = _mesh.vertices; _normals = _mesh.normals; _work = new Vector3[_base.Length];
            var d = new List<Vector4>(); _mesh.GetUVs(2, d);
            if (d.Count != _base.Length) { enabled = false; return; }
            _data = d.ToArray();
            _phase = UnityEngine.Random.value * 10f;
        }

        void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

        void LateUpdate()
        {
            if (_mesh == null) return;
            float wb = RiggingIni.WindBase;
            _phase += Time.deltaTime * (2f + 3f * wb);
            for (int i = 0; i < _base.Length; i++)
            {
                float a = _data[i].x, len = _data[i].y;
                float side = Mathf.Sin(_phase - a * 6f) * RiggingIni.FlagWindAm * len * a * (0.4f + wb * 0.6f);
                _work[i] = _base[i] + _normals[i] * side + Vector3.down * RiggingIni.FlagDownVal * len * a * a * (1.2f - wb);
            }
            _mesh.vertices = _work;
        }
    }
}

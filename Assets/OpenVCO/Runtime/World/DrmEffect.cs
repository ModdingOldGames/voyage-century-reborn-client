using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The "DMRC" effect models (MODELS\effect\*.drm: the stunt effects of the actor skill clips, specialeffectres.ini spec40 ..
    /// spec64 such as tx05 = Power's fiery column, the level-up and buff effects), read as GameProj.dll's loader reads them
    /// (FUN_10088500 and its node / mesh readers FUN_10088ad0 / FUN_10088d30); the layout below parses all 135 .drm files of
    /// the 0.70 install to their last byte except wjq034a (its header holds the byte size of the string table, 58, where the
    /// others hold the string count; GameProj reads a count there too, so the original cannot load it either, and no ini names
    /// it).
    /// <para>Header: "DMRC", u32 0x10001, u32 string count, u32 root node count, u32 frame count, u32 frames per second; the
    /// strings (node names and texture file names, zero terminated). Node: u32 name string, u32 key count, u32 mesh count,
    /// u32 child count, key count row-major 4x4 matrices (the node's transform relative to its parent per frame, 3ds Max Z
    /// up), the meshes, the child nodes. Mesh: u32 flags, u32 vertex count, u32 triangle count, 4 x i32 texture string (-1
    /// none); then tracks that hold one value, or one per frame when their flag bit is set: 4 texture transforms (64 bytes;
    /// bits 0x1 0x4000 0x8000 0x10000, stages 0..3), 4 colours (4 bytes; bits 0x2 0x4 0x8 0x20000: ambient, diffuse,
    /// specular D3DCOLORs, the Max transparency as a float), positions and normals (12 bytes a vertex; 0x10 0x20), the UVs of
    /// each texture (8 bytes a vertex; 0x100 0x200 0x400 0x800), triangles (3 x u32).</para>
    /// <para>The loader puts all nodes under a root turned by -pi/2 about X (Max Z up to the engine's Y up). Drawn with the
    /// specialeffectres TECHNIC motiveblend (motive.sha MotiveBlend: no culling, no depth write, colour = texture, alpha =
    /// texture x texture factor, SrcAlpha / One). The texture factor is taken as the diffuse colour track [approx: the call
    /// that sets it is not decoded; its alpha follows the transparency track, 1 - transparency wrapped to a byte as the
    /// exporter wrote it]. Played once at the file's rate.</para>
    /// <para>Nodes named "particles" and "dlight" carry no meshes: GameProj (FUN_1008f7d0, kind 1 / 2) turns each of their
    /// children into a particles.ini system or a dynamic light, the child's name giving "system:first-last" (frames). The
    /// systems emit from their node's place over those frames; the lights are not drawn.</para>
    /// </summary>
    public static class DrmEffect
    {
        sealed class DMesh
        {
            public int Flags;
            public Vector3[][] Pos;
            public Vector2[][] Uv;
            public float[][] TexM;
            public uint[] Diffuse;
            public int[] Tris;
            public string Texture;
        }

        sealed class DNode
        {
            public string Name;
            public Matrix4x4[] Keys;
            public readonly List<DMesh> Meshes = new List<DMesh>();
            public readonly List<DNode> Children = new List<DNode>();
        }

        sealed class DModel
        {
            public int Frames;
            public float Fps;
            public readonly List<DNode> Roots = new List<DNode>();
        }

        static readonly Dictionary<string, DModel> Cache = new Dictionary<string, DModel>(StringComparer.OrdinalIgnoreCase);

        /// <summary>True for a .drm model path (the stunt effects).</summary>
        public static bool Is(string model) => model != null && model.EndsWith(".drm", StringComparison.OrdinalIgnoreCase);

        /// <summary>Clip length in seconds of a loaded file, 0 when it does not load.</summary>
        public static float Seconds(string file)
        {
            var m = Load(file);
            return m != null && m.Fps > 0f ? m.Frames / m.Fps : 0f;
        }

        static DModel Load(string file)
        {
            if (file == null) return null;
            if (Cache.TryGetValue(file, out var cached)) return cached;
            DModel model = null;
            try { model = Parse(File.ReadAllBytes(file)); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] drm " + Path.GetFileName(file) + ": " + e.Message); }
            Cache[file] = model;
            return model;
        }

        static DModel Parse(byte[] b)
        {
            int o = 0;
            int U() { int v = BitConverter.ToInt32(b, o); o += 4; return v; }
            if (b.Length < 24 || b[0] != (byte)'D' || b[1] != (byte)'M' || b[2] != (byte)'R' || b[3] != (byte)'C') throw new InvalidDataException("not DMRC");
            o = 4;
            if (U() != 0x10001) throw new InvalidDataException("version");
            int strings = U(), roots = U();
            var m = new DModel { Frames = U(), Fps = U() };
            if (m.Frames <= 0 || m.Fps <= 0f) throw new InvalidDataException("frames");
            var names = new string[strings];
            for (int i = 0; i < strings; i++)
            {
                int e = Array.IndexOf(b, (byte)0, o);
                if (e < 0) throw new InvalidDataException("strings");
                names[i] = System.Text.Encoding.ASCII.GetString(b, o, e - o);
                o = e + 1;
            }
            Matrix4x4 Mat()
            {
                // row-major D3D (row vectors) -> Unity (column vectors): the transpose
                var r = new Matrix4x4();
                for (int row = 0; row < 4; row++)
                    for (int col = 0; col < 4; col++)
                        r[col, row] = BitConverter.ToSingle(b, o + (row * 4 + col) * 4);
                o += 64;
                return r;
            }
            DMesh Mesh()
            {
                var d = new DMesh { Flags = U() };
                int nv = U(), nf = U();
                var tex = new int[4];
                for (int i = 0; i < 4; i++) tex[i] = U();
                int f = m.Frames;
                int N(int bit) => (d.Flags & bit) != 0 ? f : 1;
                int[] mbits = { 0x1, 0x4000, 0x8000, 0x10000 };
                for (int t = 0; t < 4; t++)
                {
                    int n = N(mbits[t]);
                    if (t == 0)
                    {
                        d.TexM = new float[n][];
                        for (int k = 0; k < n; k++) { d.TexM[k] = new float[16]; for (int j = 0; j < 16; j++) d.TexM[k][j] = BitConverter.ToSingle(b, o + k * 64 + j * 4); }
                    }
                    o += 64 * n;
                }
                int[] cbits = { 0x2, 0x4, 0x8, 0x20000 };
                for (int t = 0; t < 4; t++)
                {
                    int n = N(cbits[t]);
                    if (t == 1) { d.Diffuse = new uint[n]; for (int k = 0; k < n; k++) d.Diffuse[k] = BitConverter.ToUInt32(b, o + k * 4); }
                    o += 4 * n;
                }
                // A mesh with neither a diffuse nor a transparency track whose one diffuse value has alpha 0 (written with
                // transparency 1.0) is drawn at full strength: the ship stance shields of jiebei.drm and the ship effects
                // 2700003/2700004 are all of this kind, and taken literally they would never show. [approx: the GameProj call
                // that sets the texture factor is not decoded; every animated track, and the static ones with another value
                // (buhuo 0x7f / 0.5, tx07 0xff / 0.0), keep alpha = 1 - transparency.]
                if ((d.Flags & (0x4 | 0x20000)) == 0 && d.Diffuse.Length == 1 && (d.Diffuse[0] >> 24) == 0) d.Diffuse[0] |= 0xFF000000u;
                int np = N(0x10);
                d.Pos = new Vector3[np][];
                for (int k = 0; k < np; k++)
                {
                    var p = new Vector3[nv];
                    for (int v = 0; v < nv; v++) p[v] = new Vector3(BitConverter.ToSingle(b, o + v * 12), BitConverter.ToSingle(b, o + v * 12 + 4), BitConverter.ToSingle(b, o + v * 12 + 8));
                    d.Pos[k] = p; o += nv * 12;
                }
                o += nv * 12 * N(0x20); // normals: unlit
                int[] ubits = { 0x100, 0x200, 0x400, 0x800 };
                for (int t = 0; t < 4; t++)
                {
                    if (tex[t] == -1) continue;
                    int n = N(ubits[t]);
                    if (t == 0)
                    {
                        d.Uv = new Vector2[n][];
                        for (int k = 0; k < n; k++)
                        {
                            var u = new Vector2[nv];
                            for (int v = 0; v < nv; v++) u[v] = new Vector2(BitConverter.ToSingle(b, o + v * 8), 1f - BitConverter.ToSingle(b, o + v * 8 + 4));
                            d.Uv[k] = u; o += nv * 8;
                        }
                    }
                    else o += nv * 8 * n;
                }
                d.Tris = new int[nf * 3];
                for (int i = 0; i < nf * 3; i++) d.Tris[i] = U();
                d.Texture = tex[0] >= 0 && tex[0] < names.Length ? names[tex[0]] : null;
                return d;
            }
            DNode Node()
            {
                int name = U();
                int keys = U(), meshes = U(), children = U();
                var n = new DNode { Name = name >= 0 && name < names.Length ? names[name] : "", Keys = new Matrix4x4[keys] };
                for (int k = 0; k < keys; k++) n.Keys[k] = Mat();
                for (int i = 0; i < meshes; i++) n.Meshes.Add(Mesh());
                for (int i = 0; i < children; i++) n.Children.Add(Node());
                return n;
            }
            for (int i = 0; i < roots; i++) m.Roots.Add(Node());
            return m;
        }

        /// <summary>The effect under parent (its local space: the effect's origin and facing), playing once, or over and over
        /// with loop (GameProj FUN_1008fd60 wraps the clip time to 0 at its end: the ship stance models of MarineStrategy);
        /// null when the file does not load.</summary>
        public static GameObject Build(string file, List<string> folders, Transform parent, bool loop = false)
        {
            var model = Load(file);
            if (model == null) return null;
            var go = new GameObject("effect:" + Path.GetFileNameWithoutExtension(file));
            go.transform.SetParent(parent, false);
            var player = go.AddComponent<Player>();
            player.Model = model;
            player.Loop = loop;
            var textures = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
            void Add(DNode n)
            {
                foreach (var d in n.Meshes)
                {
                    if (d.Tris.Length == 0 || d.Pos.Length == 0 || d.Pos[0].Length == 0) continue;
                    var child = new GameObject("mesh");
                    child.transform.SetParent(go.transform, false);
                    var mesh = new Mesh { name = "drm" };
                    mesh.MarkDynamic();
                    mesh.vertices = d.Pos[0];
                    var white = new Color32[d.Pos[0].Length];
                    for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
                    mesh.colors32 = white;
                    if (d.Uv != null) mesh.uv = d.Uv[0];
                    mesh.triangles = d.Tris;
                    child.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = child.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    var mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "drm " + d.Texture };
                    if (!string.IsNullOrEmpty(d.Texture))
                    {
                        if (!textures.TryGetValue(d.Texture, out var tex))
                        {
                            string path = VcoAssets.Instance.Locator.FindTexture(d.Texture, folders);
                            textures[d.Texture] = tex = path != null ? VcoAssets.Instance.Texture(path) : null;
                        }
                        if (tex != null) mat.SetTexture("_BaseMap", tex);
                    }
                    // motiveblend: SrcAlpha / One, no culling, no depth write
                    mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                    mat.renderQueue = 3100;
                    mr.sharedMaterial = mat;
                    player.Parts.Add((n, d, mesh, mat));
                }
                foreach (var c in n.Children)
                {
                    // the children of a node named "particles" are particles.ini systems, "name:first-last" the frames they
                    // emit in (yyshine03 Stab: yoblue:18-27); those of "dlight" are dynamic lights (not drawn here)
                    if (n.Name.Equals("particles", StringComparison.OrdinalIgnoreCase)) { AddEmitter(c); continue; }
                    if (n.Name.Equals("dlight", StringComparison.OrdinalIgnoreCase)) continue;
                    Add(c);
                }
            }
            void AddEmitter(DNode c)
            {
                string[] p = c.Name.Split(':');
                string sys = p[0].Trim();
                if (sys.Length == 0 || !ParticleFx.Exists(sys)) return;
                int first = 0, last = 0;
                if (p.Length > 1)
                {
                    string[] f = p[1].Split('-');
                    int.TryParse(f[0].Trim(), out first);
                    if (f.Length > 1) int.TryParse(f[1].Trim(), out last);
                }
                player.Emitters.Add(new Emitter { Node = c, System = sys, First = first, Last = last });
            }
            foreach (var r in model.Roots)
            {
                if (r.Name.Equals("particles", StringComparison.OrdinalIgnoreCase)) { foreach (var c in r.Children) AddEmitter(c); continue; }
                if (r.Name.Equals("dlight", StringComparison.OrdinalIgnoreCase)) continue;
                Add(r);
            }
            player.Apply(0f);
            return go;
        }

        sealed class Emitter
        {
            public DNode Node;
            public string System;
            public int First, Last;
            public GameObject Live;
            public bool Started;
        }

        sealed class Player : MonoBehaviour
        {
            public DModel Model;
            public bool Loop;
            public readonly List<Emitter> Emitters = new List<Emitter>();
            public readonly List<(DNode Node, DMesh Mesh, Mesh Unity, Material Mat)> Parts = new List<(DNode, DMesh, Mesh, Material)>();
            readonly Dictionary<DNode, Matrix4x4> _world = new Dictionary<DNode, Matrix4x4>();
            Vector3[] _buf;
            Vector2[] _uvBuf;
            float _born = -1f;

            // the loader's root: D3DX rotation by -pi/2 about X (Max (x, y, z) -> (x, z, -y))
            static readonly Matrix4x4 Root = new Matrix4x4(new Vector4(1f, 0f, 0f, 0f), new Vector4(0f, 0f, -1f, 0f), new Vector4(0f, 1f, 0f, 0f), new Vector4(0f, 0f, 0f, 1f));

            void Update()
            {
                if (_born < 0f) _born = Time.time;
                float frame = (Time.time - _born) * Model.Fps;
                if (frame >= Model.Frames)
                {
                    if (!Loop) { Destroy(gameObject); return; }
                    // wrap to the first frame; the particle emitters start again with the clip
                    _born = Time.time;
                    frame = 0f;
                    foreach (var e in Emitters) e.Started = false;
                }
                Apply(frame);
            }

            static Matrix4x4 Key(Matrix4x4[] keys, int i0, int i1, float u)
            {
                if (keys.Length == 0) return Matrix4x4.identity;
                var a = keys[Mathf.Min(i0, keys.Length - 1)];
                if (u <= 0f || i1 >= keys.Length) return a;
                var b = keys[i1];
                var r = new Matrix4x4();
                for (int k = 0; k < 16; k++) r[k] = a[k] + (b[k] - a[k]) * u;
                return r;
            }

            void World(DNode n, Matrix4x4 parent, int i0, int i1, float u)
            {
                var w = parent * Key(n.Keys, i0, i1, u);
                _world[n] = w;
                foreach (var c in n.Children) World(c, w, i0, i1, u);
            }

            public void Apply(float frame)
            {
                int last = Model.Frames - 1;
                int i0 = Mathf.Clamp(Mathf.FloorToInt(frame), 0, last), i1 = Mathf.Min(i0 + 1, last);
                float u = Mathf.Clamp01(frame - i0);
                _world.Clear();
                foreach (var r in Model.Roots) World(r, Root, i0, i1, u);
                foreach (var e in Emitters)
                {
                    if (!_world.TryGetValue(e.Node, out var ew)) continue;
                    var world = transform.localToWorldMatrix * ew;
                    Vector3 at = world.GetColumn(3);
                    if (!e.Started && frame >= e.First)
                    {
                        // emits from its first frame to its last (or to the clip's end), riding on its node
                        e.Started = true;
                        int stop = e.Last > e.First ? e.Last : Model.Frames;
                        Vector3 fz = world.GetColumn(2), fy = world.GetColumn(1);
                        var rot = fz.sqrMagnitude > 1e-8f && fy.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(fz, fy) : Quaternion.identity;
                        e.Live = ParticleFx.Spawn(e.System, at, rot, 1f, null, (stop - e.First) / Mathf.Max(1f, Model.Fps));
                    }
                    else if (e.Live != null) e.Live.transform.position = at;
                }
                foreach (var (node, d, mesh, mat) in Parts)
                {
                    var w = _world[node];
                    var src = d.Pos[Mathf.Min(i0, d.Pos.Length - 1)];
                    if (_buf == null || _buf.Length < src.Length) _buf = new Vector3[src.Length];
                    for (int v = 0; v < src.Length; v++) _buf[v] = w.MultiplyPoint3x4(src[v]);
                    mesh.SetVertices(_buf, 0, src.Length);
                    if (d.Uv != null)
                    {
                        var uv = d.Uv[Mathf.Min(i0, d.Uv.Length - 1)];
                        var tm = d.TexM[Mathf.Min(i0, d.TexM.Length - 1)];
                        if (_uvBuf == null || _uvBuf.Length < uv.Length) _uvBuf = new Vector2[uv.Length];
                        for (int v = 0; v < uv.Length; v++)
                        {
                            // D3D texture transform (count 2): (u, v, 1) x the matrix's first three rows; V flipped as stored
                            float su = uv[v].x, sv = 1f - uv[v].y;
                            _uvBuf[v] = new Vector2(su * tm[0] + sv * tm[4] + tm[8], 1f - (su * tm[1] + sv * tm[5] + tm[9]));
                        }
                        mesh.SetUVs(0, _uvBuf, 0, uv.Length);
                    }
                    mesh.RecalculateBounds();
                    uint c = d.Diffuse[Mathf.Min(i0, d.Diffuse.Length - 1)];
                    mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, ((c >> 24) & 0xFF) / 255f));
                }
            }
        }
    }
}

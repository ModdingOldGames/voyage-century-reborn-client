using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using OpenVCO.Formats;
using OpenVCO.Formats.Scenes;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.World
{
    /// <summary>
    /// The scene's grass tufts (yellow tufts in Athens Suburb and the other fields): every hidden scene model with
    /// <c>grass=n</c> / <c>Technic=Grass</c> brings MODELS/grass/&lt;FILENAME&gt;.grs (OpenVCO.Formats.GrassFile) drawn with the
    /// ini/grass.ini type n. All tufts of a layer sit in one GPU buffer ordered by chunks of 24 x 24 cells; each frame the
    /// chunks within the 100 m view distance and the frustum are drawn instanced (Graphics.RenderPrimitives, 6 vertices a
    /// tuft) with shader OpenVCO/Grass, which does the original's per-tuft LOD (count &gt;&gt; lod, shrink band), lean and wind.
    /// The wind phases advance here as the client's (six phases, W from the scene's wind level [assumed: WindLevel / 12]).
    /// </summary>
    public sealed class GrassField : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)]
        struct GpuTuft { public Vector3 Pos; public float Yaw; public float HalfWidth; public float Height; public uint Packed; }
        const int Stride = 28;
        const int ChunkCells = 24;

        sealed class Chunk { public Bounds Bounds; public int Start, Count; public MaterialPropertyBlock Props; }

        sealed class Layer
        {
            public string Name;
            public GrassType Type;
            public GraphicsBuffer Buffer;
            public Material Material;
            public readonly List<Chunk> Chunks = new List<Chunk>();
            public int Tufts;
            public Color? Ambient;
        }

        sealed class Parsed
        {
            public Color? Ambient;
            public string Name, TexturePath;
            public GrassType Type;
            public GpuTuft[] Tufts;
            public List<(Bounds Bounds, int Start, int Count)> Chunks;
        }

        readonly List<Layer> _layers = new List<Layer>();
        static readonly float[] Phase = (float[])GrassRendering.WindPhaseStart.Clone();
        static readonly Plane[] Planes = new Plane[6];
        CameraRig.OrbitCamera _orbit;
        public static int TotalTufts { get; private set; }
        public static int DrawnChunks { get; private set; }
        /// <summary>QA / options: false hides the grass.</summary>
        public static bool Enabled = true;
        /// <summary>Ambient (gamma) of the Grass technique's diffuse; 2 x ambient x texel (modulate2x). [fitted on the 0.70
        /// Athens Suburb noon capture: the technique takes D3DRS_AMBIENT, whose source in the weather files is not decoded]</summary>
        public static Color Ambient = new Color(0.66f, 0.7f, 0.42f, 1f);

        /// <summary>Loads the grass layers of a scene (off the main thread) and adds the field under the scene root.</summary>
        public static async Task AttachAsync(GameObject root, SceneDefinition scene, ResourceLocator loc)
        {
            if (root == null || scene == null || loc == null) return;
            var entries = new List<(SceneModelEntry Entry, int Type)>();
            foreach (var e in scene.Models)
            {
                if (!string.Equals(e.Technique, "Grass", StringComparison.OrdinalIgnoreCase)) continue;
                string g = e.Section?.Get("grass");
                if (g == null || !int.TryParse(g.Trim(), out int type)) continue;
                entries.Add((e, type));
            }
            if (entries.Count == 0) return;
            string iniPath = loc.Find(GrassIni.RelativePath);
            List<Parsed> parsed = await Task.Run(() =>
            {
                var list = new List<Parsed>();
                GrassIni ini;
                try { ini = iniPath != null ? GrassIni.Load(iniPath) : new GrassIni(); }
                catch (Exception) { ini = new GrassIni(); }
                foreach (var (entry, typeIndex) in entries)
                {
                    try
                    {
                        string path = loc.Find(GrassFile.RelativePathFor(entry.FileName));
                        if (path == null) continue; // the client then builds grass from the mesh at run time (4 scenes; not done)
                        var file = GrassFile.Load(path);
                        var type = ini.Get(typeIndex);
                        list.Add(Build(entry.SectionName + ":" + entry.FileName, file, type, loc));
                    }
                    catch (Exception ex) { Debug.LogWarning("[OpenVCO] grass " + entry.FileName + ": " + ex.Message); }
                }
                return list;
            });
            if (root == null) return;
            var field = root.AddComponent<GrassField>();
            foreach (var p in parsed) field.Add(p);
            int total = 0; foreach (var l in field._layers) total += l.Tufts;
            TotalTufts = total;
            Debug.Log($"[OpenVCO] grass scene {scene.SceneId}: {field._layers.Count} layers, {total} tufts");
        }

        /// <summary>The grass of an outdoor map of ours: types, pictures and wind of 0.70, the places from the map's file.</summary>
        public static async Task AttachAsync(GameObject root, OpenVCO.Formats.Trails.TrailFile trail, ResourceLocator loc)
        {
            if (trail.Grass.Count == 0) return;
            var parsed = await Task.Run(() =>
            {
                string iniPath = loc.Find(GrassIni.RelativePath);
                GrassIni ini;
                try { ini = iniPath != null ? GrassIni.Load(iniPath) : new GrassIni(); } catch (Exception) { ini = new GrassIni(); }
                return trail.Grass.ConvertAll(g => Build(trail.Name, g, ini.Get(g.Type), loc));
            });
            if (!root) return;
            var field = root.AddComponent<GrassField>();
            foreach (var p in parsed) field.Add(p);
            int total = 0; foreach (var l in field._layers) total += l.Tufts;
            TotalTufts = total;
        }

        static Parsed Build(string name, OpenVCO.Formats.Trails.TrailGrass g, GrassType type, ResourceLocator loc)
        {
            const float side = 14f, pad = 1.5f;
            var tufts = new List<GpuTuft>(g.Tufts.Count); var chunks = new List<(Bounds, int, int)>();
            foreach (var chunk in System.Linq.Enumerable.GroupBy(g.Tufts, t => ((int)Mathf.Floor(t.At.X / side), (int)Mathf.Floor(t.At.Z / side))))
            {
                int first = tufts.Count; Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                foreach (var t in chunk)
                {
                    var at = new Vector3(t.At.X, t.At.Y, t.At.Z); lo = Vector3.Min(lo, at); hi = Vector3.Max(hi, at);
                    // a run of sixteen thins out with the distance as the cells of 0.70 do
                    tufts.Add(new GpuTuft { Pos = at, Yaw = t.Turn * 6.2831853f, HalfWidth = (0.8f + 0.2f * t.Size) * type.MaxWidth, Height = (0.7f + 0.3f * t.Size) * type.MaxHeight, Packed = (uint)(t.Frame & 255) | (uint)((tufts.Count - first) % 16 << 8) | 16u << 13 });
                }
                var b = new Bounds(); b.SetMinMax(lo - new Vector3(pad, 0.2f, pad), hi + Vector3.one * pad);
                chunks.Add((b, first, tufts.Count - first));
            }
            return new Parsed { Name = name, Type = type, Tufts = tufts.ToArray(), Chunks = chunks, TexturePath = loc.FindTexture(type.TexturePath) ?? loc.Find("TEXTURES/" + type.TexturePath + ".tx"), Ambient = new Color(g.Colour.X, g.Colour.Y, g.Colour.Z, 1f) };
        }

        /// <summary>Takes away the tufts at these places (a camp of ours stands there).</summary>
        public static void Clear(GameObject root, Func<Vector3, bool> there)
        {
            if (!root.TryGetComponent<GrassField>(out var field)) return;
            foreach (var l in field._layers)
            {
                var tufts = new GpuTuft[l.Tufts];
                l.Buffer.GetData(tufts);
                bool any = false;
                for (int i = 0; i < tufts.Length; i++) if (there(tufts[i].Pos)) { tufts[i].HalfWidth = tufts[i].Height = 0f; any = true; }
                if (any) l.Buffer.SetData(tufts);
            }
        }

        static Parsed Build(string name, GrassFile file, GrassType type, ResourceLocator loc)
        {
            float bd = type.BlockDist;
            int chunksX = (file.Columns + ChunkCells - 1) / ChunkCells, chunksZ = (file.Rows + ChunkCells - 1) / ChunkCells;
            var counts = new int[chunksX * chunksZ];
            foreach (var cell in file.Cells) counts[(cell.Row / ChunkCells) * chunksX + cell.Column / ChunkCells] += cell.Count;
            var starts = new int[counts.Length];
            for (int i = 1; i < counts.Length; i++) starts[i] = starts[i - 1] + counts[i - 1];
            var fill = (int[])starts.Clone();
            var tufts = new GpuTuft[file.Tufts.Length];
            var lo = new Vector3[counts.Length]; var hi = new Vector3[counts.Length];
            for (int i = 0; i < counts.Length; i++) { lo[i] = new Vector3(1e9f, 1e9f, 1e9f); hi[i] = new Vector3(-1e9f, -1e9f, -1e9f); }
            foreach (var cell in file.Cells)
            {
                int ch = (cell.Row / ChunkCells) * chunksX + cell.Column / ChunkCells;
                for (int k = 0; k < cell.Count; k++)
                {
                    var t = file.Tufts[cell.FirstTuft + k];
                    var pos = file.TuftPosition(t, bd);
                    var v = new Vector3(pos.X, pos.Y, pos.Z);
                    uint packed = (uint)(t.Frame & 255) | (uint)(Math.Min(t.IndexInCell, 31) << 8) | (uint)(Math.Min(cell.Count, 31) << 13);
                    tufts[fill[ch]++] = new GpuTuft { Pos = v, Yaw = t.YawRadians, HalfWidth = t.HalfWidth(type), Height = t.Height(type), Packed = packed };
                    lo[ch] = Vector3.Min(lo[ch], v); hi[ch] = Vector3.Max(hi[ch], v);
                }
            }
            var chunks = new List<(Bounds, int, int)>();
            float pad = type.MaxWidth + type.MaxHeight + 0.5f;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == 0) continue;
                var b = new Bounds(); b.SetMinMax(lo[i] - new Vector3(pad, 0.2f, pad), hi[i] + new Vector3(pad, type.MaxHeight + 0.5f, pad));
                chunks.Add((b, starts[i], counts[i]));
            }
            string tex = loc.FindTexture(type.TexturePath) ?? loc.Find("TEXTURES/" + type.TexturePath + ".tx");
            return new Parsed { Name = name, Type = type, Tufts = tufts, Chunks = chunks, TexturePath = tex };
        }

        void Add(Parsed p)
        {
            if (p.Tufts.Length == 0) return;
            var shader = Shader.Find("OpenVCO/Grass");
            if (shader == null) { Debug.LogWarning("[OpenVCO] shader OpenVCO/Grass missing"); return; }
            var layer = new Layer { Name = p.Name, Type = p.Type, Tufts = p.Tufts.Length, Ambient = p.Ambient };
            layer.Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, p.Tufts.Length, Stride);
            layer.Buffer.SetData(p.Tufts);
            layer.Material = new Material(shader) { name = "grass " + p.Name };
            if (p.TexturePath != null) layer.Material.SetTexture("_BaseMap", Rendering.VcoAssets.Instance.Texture(p.TexturePath));
            layer.Material.SetVector("_Frames", new Vector4(p.Type.FrameColumns, p.Type.FrameRows, 0, 0));
            layer.Material.SetBuffer("_Tufts", layer.Buffer);
            foreach (var (b, start, count) in p.Chunks)
            {
                var mpb = new MaterialPropertyBlock();
                mpb.SetInt("_Base", start);
                layer.Chunks.Add(new Chunk { Bounds = b, Start = start, Count = count, Props = mpb });
            }
            _layers.Add(layer);
        }

        void OnDestroy()
        {
            foreach (var l in _layers)
            {
                l.Buffer?.Release();
                if (l.Material != null) Destroy(l.Material);
            }
            _layers.Clear();
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || _layers.Count == 0 || !Enabled) { DrawnChunks = 0; return; }
            // wind phases (the client's AncGrass): ph[i] += W * 3 * (1 + 0.2 sin ph[5-i]) * speed[i] * dt
            float level = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.RawWind : 1f;
            float W = Mathf.Max(0.05f, level / 12f * Mathf.Cos(1f));
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var speed = GrassRendering.WindPhaseSpeeds;
            for (int i = 0; i < 6; i++)
            {
                Phase[i] += W * 3f * (1f + 0.2f * Mathf.Sin(Phase[5 - i])) * speed[i] * dt;
                if (Phase[i] > Mathf.PI * 2f) Phase[i] -= Mathf.PI * 2f;
            }
            Shader.SetGlobalVector("_VcoGrassWind", new Vector4(0.4f * Mathf.Sqrt(W), 1f / (5f * W + 1f), 0, 0));
            Shader.SetGlobalVector("_VcoGrassPh0", new Vector4(Phase[0], Phase[1], Phase[2], Phase[3]));
            Shader.SetGlobalVector("_VcoGrassPh1", new Vector4(Phase[4], Phase[5], 0, 0));
            var eye = cam.transform.position;
            Shader.SetGlobalVector("_VcoGrassEye", eye);
            if (_orbit == null) _orbit = cam.GetComponentInParent<CameraRig.OrbitCamera>() ?? FindAnyObjectByType<CameraRig.OrbitCamera>();
            var target = _orbit != null ? _orbit.Target : null;
            Shader.SetGlobalVector("_VcoGrassLean", target != null ? new Vector4(target.position.x, target.position.y, target.position.z, 1f) : Vector4.zero);
            GeometryUtility.CalculateFrustumPlanes(cam, Planes);
            int drawn = 0;
            float reach = GrassRendering.ViewDistance;
            foreach (var l in _layers)
            {
                l.Material.SetColor("_Ambient", l.Ambient ?? Ambient);
                var rp = new RenderParams(l.Material)
                {
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = gameObject.layer,
                };
                foreach (var ch in l.Chunks)
                {
                    var b = ch.Bounds;
                    float dx = Mathf.Max(0f, Mathf.Abs(eye.x - b.center.x) - b.extents.x), dz = Mathf.Max(0f, Mathf.Abs(eye.z - b.center.z) - b.extents.z);
                    if (dx * dx + dz * dz >= reach * reach) continue;
                    if (!GeometryUtility.TestPlanesAABB(Planes, b)) continue;
                    rp.worldBounds = b;
                    rp.matProps = ch.Props;
                    Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, ch.Count);
                    drawn++;
                }
            }
            DrawnChunks = drawn;
        }
    }
}

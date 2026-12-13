using System;
using System.Collections.Generic;
using System.Diagnostics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Textures;
using UnityEngine;

namespace OpenVCO.CameraRig
{
    /// <summary>One scene model offered to the camera collision (see <see cref="CameraSolids.Extract"/>).</summary>
    public sealed class CameraSolidInput
    {
        public GmModel Model;
        public string FileName, Technique;
        public bool Visible, CamPatch;
        /// <summary>Resolved diffuse texture path per GM object (null = none / not found).</summary>
        public string[] ObjectTextures;
    }

    /// <summary>The solid triangles of a scene for the camera, with what was left out.</summary>
    public sealed class CameraSolidResult
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<int> Triangles = new List<int>();
        public int Models, SkippedModels, Objects, CutoutObjects, Parts, ThinParts, SourceTriangles;
        public double Milliseconds;
        public readonly List<string> SkippedNames = new List<string>();

        public override string ToString() =>
            "models " + Models + " (skipped " + SkippedModels + ": " + string.Join(",", SkippedNames) + ") objects " + Objects + " (cutout " + CutoutObjects + ") parts " + Parts
            + " (thin " + ThinParts + ") triangles " + Triangles.Count / 3 + "/" + SourceTriangles + " extract " + Milliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms";
    }

    /// <summary>
    /// Which scene geometry stops the follow camera (Control Panel OPERATION "Camera collision"). A scene INI model is solid
    /// when it is drawn and is not foliage, grass, water, sky, light halos / glows, particles, sound / locator helpers or
    /// alpha-blended (technique alpha*, sea_map, grass, *qing*); invisible models flagged IsCamPatch (the designers' own camera
    /// blockers, e.g. the church's) are always solid, and where a scene has them they are its whole set (SceneBuilder). Inside a solid model, GM objects drawn with an alpha-tested texture
    /// (more than <see cref="CutoutShare"/> of the texels below the 0.5 cutoff: fences, leaves, decals) are left out, and so are
    /// small connected parts (posts, lamp posts, pillars, barrels: footprint under <see cref="ThinSize"/> on both horizontal
    /// axes) - the camera passes those and the scene shader dithers them away (<see cref="CameraPatches.SetFade"/>).
    /// </summary>
    public static class CameraSolids
    {
        public static float ThinSize = 1.0f, CutoutShare = 0.15f;

        static readonly string[] SkipPrefixes =
        {
            "tree", "shu", "grass", "light", "deng", "ldeng", "ludeng", "lu_light", "guanyun", "guangyun", "particles", "night",
            "sound", "locator", "walk_patch", "visual_patch", "water", "wave", "sea", "cloud", "yun", "baiyun", "heiyun", "fog",
            "leaf", "hua", "candle", "firelight", "huoba", "yingz", "paopao", "nocamera", "sail", "windows", "lightmap", "seagull",
        };
        static readonly string[] SkipExact = { "noc", "win", "pu", "zhizhu" };

        /// <summary>True when a scene INI model belongs to the camera's solid set (before the per-object filters).</summary>
        public static bool SolidModel(string fileName, string technique, bool visible, bool camPatch)
        {
            if (!visible) return camPatch;
            string f = (fileName ?? "").ToLowerInvariant();
            string t = (technique ?? "").ToLowerInvariant();
            if (t.StartsWith("alpha", StringComparison.Ordinal) || t.StartsWith("sea", StringComparison.Ordinal) || t.StartsWith("grass", StringComparison.Ordinal)
                || t.Contains("qing") || t.StartsWith("lightmap", StringComparison.Ordinal)) return false;
            foreach (var p in SkipPrefixes) if (f.StartsWith(p, StringComparison.Ordinal)) return false;
            foreach (var p in SkipExact) if (f == p) return false;
            // grass sets gr0349991, g1001002 ...; fog wu1..4 / waterfall pu1..3 sheets
            if (f.Length > 1 && f[0] == 'g' && (char.IsDigit(f[1]) || (f[1] == 'r' && f.Length > 2 && char.IsDigit(f[2])))) return false;
            if (f.Length == 3 && (f.StartsWith("wu", StringComparison.Ordinal) || f.StartsWith("pu", StringComparison.Ordinal)) && char.IsDigit(f[2])) return false;
            return true;
        }

        static readonly Dictionary<string, float> _cutout = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Share of texels below the alpha cutoff (0.5), read from a small mip level; cached per path.</summary>
        public static float CutoutFraction(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0f;
            lock (_cutout) if (_cutout.TryGetValue(path, out float known)) return known;
            float share = 0f;
            try
            {
                var tx = TxTexture.Load(path);
                if (tx.HasAlpha || tx.Format == TxFormat.Dxt1)
                {
                    int level = 0;
                    while (level + 1 < tx.LevelCount && tx.LevelWidth(level) > 64 && tx.LevelHeight(level) > 4) level++;
                    var rgba = tx.DecodeRgba32(level);
                    int n = 0, all = rgba.Length / 4;
                    for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] < 128) n++;
                    share = all > 0 ? (float)n / all : 0f;
                }
            }
            catch (Exception) { share = 0f; }
            lock (_cutout) _cutout[path] = share;
            return share;
        }

        /// <summary>Solid triangles of the given models (thread-safe: no Unity objects are touched).</summary>
        public static CameraSolidResult Extract(IList<CameraSolidInput> inputs)
        {
            var sw = Stopwatch.StartNew();
            var r = new CameraSolidResult();
            var weldIds = new Dictionary<long, int>();
            foreach (var input in inputs)
            {
                var m = input.Model;
                if (m == null) continue;
                if (!SolidModel(input.FileName, input.Technique, input.Visible, input.CamPatch)) { r.SkippedModels++; r.SkippedNames.Add(input.FileName); continue; }
                r.Models++;
                bool filter = input.Visible; // invisible camera patches are taken whole
                for (int oi = 0; oi < m.Objects.Length; oi++)
                {
                    var obj = m.Objects[oi];
                    if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                    r.SourceTriangles += obj.TriangleCount;
                    r.Objects++;
                    if (filter && input.ObjectTextures != null && oi < input.ObjectTextures.Length && CutoutFraction(input.ObjectTextures[oi]) > CutoutShare) { r.CutoutObjects++; continue; }
                    var b = m.Buffers[obj.BufferIndex];
                    int nv = obj.VertexCount;
                    // weld by position (5 cm) so the parts of one connected piece share ids
                    weldIds.Clear();
                    var weld = new int[nv];
                    for (int v = 0; v < nv; v++)
                    {
                        var p = b.Positions[obj.FirstVertex + v];
                        long key = (((long)(Mathf.RoundToInt(p.X * 20f) + (1 << 20)) & 0x1FFFFF) << 42) | (((long)(Mathf.RoundToInt(p.Y * 20f) + (1 << 20)) & 0x1FFFFF) << 21)
                                   | ((long)(Mathf.RoundToInt(p.Z * 20f) + (1 << 20)) & 0x1FFFFF);
                        if (!weldIds.TryGetValue(key, out int id)) { id = weldIds.Count; weldIds[key] = id; }
                        weld[v] = id;
                    }
                    var parent = new int[weldIds.Count];
                    for (int i = 0; i < parent.Length; i++) parent[i] = i;
                    int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                    void Union(int x, int y) { x = Find(x); y = Find(y); if (x != y) parent[x] = y; }
                    int first = obj.FirstTriangle * 3;
                    for (int t = 0; t < obj.TriangleCount; t++)
                    {
                        int a = m.Indices[first + t * 3], c1 = m.Indices[first + t * 3 + 1], c2 = m.Indices[first + t * 3 + 2];
                        if (a >= nv || c1 >= nv || c2 >= nv) continue;
                        Union(weld[a], weld[c1]); Union(weld[a], weld[c2]);
                    }
                    // footprint per connected part
                    var min = new Dictionary<int, Vector3>();
                    var max = new Dictionary<int, Vector3>();
                    for (int v = 0; v < nv; v++)
                    {
                        var p = b.Positions[obj.FirstVertex + v];
                        var q = new Vector3(p.X, p.Y, p.Z);
                        int root = Find(weld[v]);
                        if (min.TryGetValue(root, out var lo)) { min[root] = Vector3.Min(lo, q); max[root] = Vector3.Max(max[root], q); }
                        else { min[root] = q; max[root] = q; }
                    }
                    var thin = new HashSet<int>();
                    foreach (var kv in min)
                    {
                        r.Parts++;
                        var size = max[kv.Key] - kv.Value;
                        if (filter && size.x < ThinSize && size.z < ThinSize) { thin.Add(kv.Key); r.ThinParts++; }
                    }
                    var remap = new Dictionary<int, int>();
                    for (int t = 0; t < obj.TriangleCount; t++)
                    {
                        int a = m.Indices[first + t * 3], c1 = m.Indices[first + t * 3 + 1], c2 = m.Indices[first + t * 3 + 2];
                        if (a >= nv || c1 >= nv || c2 >= nv) continue;
                        if (thin.Count > 0 && thin.Contains(Find(weld[a]))) continue;
                        r.Triangles.Add(Vertex(a)); r.Triangles.Add(Vertex(c1)); r.Triangles.Add(Vertex(c2));
                    }
                    int Vertex(int local)
                    {
                        if (remap.TryGetValue(local, out int at)) return at;
                        var p = b.Positions[obj.FirstVertex + local];
                        at = r.Vertices.Count;
                        r.Vertices.Add(new Vector3(p.X, p.Y, p.Z));
                        remap[local] = at;
                        return at;
                    }
                }
            }
            r.Milliseconds = sw.Elapsed.TotalMilliseconds;
            return r;
        }
    }
}

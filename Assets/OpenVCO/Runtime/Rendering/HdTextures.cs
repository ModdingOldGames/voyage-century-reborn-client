using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Upscaled texture overrides made by the local night job VCO/hd-pipeline (tools/OpenVCO.TexUpscale). Layout:
    /// &lt;HdTexturePath&gt;/&lt;path of the .tx relative to the install's voyage folder, without ".tx"&gt;.dds or .png, e.g.
    /// resource/TEXTURES/scene/024/001/yddi.bmp.dds. The tree holds the 0.70 textures plus beta-1.21-only ones; 1.21 files
    /// that differ from their 0.70 namesake are under _beta121/. hd-manifest.tsv ("rel TAB origin": 070, both, 121only,
    /// 121diff) tells a 1.21 install which main-tree files are its own. DDS files are stored bottom-up (the job flips them)
    /// so they upload as-is like the row-flipped .tx levels; PNGs are decoded by Unity, which flips them itself.
    /// Used only with the Graphics option "HD textures" (ClientConfig.HdTextures) on and the folder present.
    /// </summary>
    public static class HdTextures
    {
        public const string ManifestName = "hd-manifest.tsv";

        /// <summary>Overrides loaded this session (for logs / the agent bridge).</summary>
        public static int Loaded { get; private set; }

        static string _checkedRoot;
        static bool _rootOk;
        static Dictionary<string, string> _origins;
        static string _originsRoot;

        public static bool Enabled
        {
            get
            {
                var c = Core.ClientConfig.Current;
                if (!c.HdTextures || string.IsNullOrWhiteSpace(c.HdTexturePath)) return false;
                if (_checkedRoot != c.HdTexturePath)
                {
                    _checkedRoot = c.HdTexturePath;
                    try { _rootOk = Directory.Exists(c.HdTexturePath); } catch (Exception) { _rootOk = false; }
                    if (_rootOk) Debug.Log("[OpenVCO] HD texture overrides from " + c.HdTexturePath);
                }
                return _rootOk;
            }
        }

        /// <summary>The override of an original .tx, or null (none, unreadable, or a format the GPU lacks).</summary>
        public static Texture2D TryLoad(string txPath, string clientPath)
        {
            try
            {
                string rel = Relative(txPath, clientPath);
                if (rel == null) return null;
                string baseRel = rel.EndsWith(".tx", StringComparison.OrdinalIgnoreCase) ? rel.Substring(0, rel.Length - 3) : rel;
                var cfg = Core.ClientConfig.Current;
                string root = cfg.HdTexturePath;
                string name = Path.GetFileName(txPath) + " (HD)";
                foreach (string candidate in Candidates(root, baseRel, cfg.Is070))
                {
                    string dds = candidate + ".dds";
                    if (File.Exists(dds))
                    {
                        var t = LoadDds(File.ReadAllBytes(dds), name);
                        if (t != null) { Loaded++; return t; }
                    }
                    string png = candidate + ".png";
                    if (File.Exists(png))
                    {
                        var t = LoadPng(File.ReadAllBytes(png), name);
                        if (t != null) { Loaded++; return t; }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] HD texture for {txPath}: {e.Message}"); }
            return null;
        }

        static IEnumerable<string> Candidates(string root, string baseRel, bool is070)
        {
            if (is070)
            {
                yield return Path.Combine(root, baseRel);
                yield break;
            }
            yield return Path.Combine(root, "_beta121", baseRel);
            string origin = Origin(root, baseRel);
            if (origin == "both" || origin == "121only") yield return Path.Combine(root, baseRel);
        }

        static string Origin(string root, string baseRel)
        {
            if (_origins == null || _originsRoot != root)
            {
                _originsRoot = root;
                _origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string manifest = Path.Combine(root, ManifestName);
                if (File.Exists(manifest))
                    foreach (string line in File.ReadLines(manifest))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab > 0) _origins[Normalize(line.Substring(0, tab))] = line.Substring(tab + 1).Trim();
                    }
            }
            return _origins.TryGetValue(Normalize(baseRel), out string o) ? o : null;
        }

        static string Normalize(string rel) => rel.Replace('\\', '/').TrimStart('/');

        static string Relative(string txPath, string clientPath)
        {
            if (string.IsNullOrEmpty(clientPath)) return null;
            string rel = Path.GetRelativePath(Path.GetFullPath(clientPath), Path.GetFullPath(txPath));
            if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return null;
            return rel;
        }

        /// <summary>BC1 / BC3 (legacy FourCC or DX10 header) and BC7 DDS with their stored mip chain.</summary>
        public static Texture2D LoadDds(byte[] b, string name)
        {
            if (b.Length < 128 || b[0] != 'D' || b[1] != 'D' || b[2] != 'S' || b[3] != ' ') return null;
            int height = BitConverter.ToInt32(b, 12), width = BitConverter.ToInt32(b, 16);
            int mips = Math.Max(1, BitConverter.ToInt32(b, 28));
            string fourCc = System.Text.Encoding.ASCII.GetString(b, 84, 4);
            int offset = 128;
            TextureFormat fmt;
            switch (fourCc)
            {
                case "DXT1": fmt = TextureFormat.DXT1; break;
                case "DXT5": fmt = TextureFormat.DXT5; break;
                case "DX10":
                    if (b.Length < 148) return null;
                    int dxgi = BitConverter.ToInt32(b, 128);
                    offset = 148;
                    if (dxgi == 71 || dxgi == 72) fmt = TextureFormat.DXT1;
                    else if (dxgi == 77 || dxgi == 78) fmt = TextureFormat.DXT5;
                    else if (dxgi == 98 || dxgi == 99) fmt = TextureFormat.BC7;
                    else return null;
                    break;
                default: return null;
            }
            if (width <= 0 || height <= 0 || !SystemInfo.SupportsTextureFormat(fmt)) return null;
            int block = fmt == TextureFormat.DXT1 ? 8 : 16;
            int full = 1;
            for (int w = width, h = height; w > 1 || h > 1; w = Math.Max(1, w >> 1), h = Math.Max(1, h >> 1)) full++;
            mips = Math.Min(mips, full);
            int size = 0;
            for (int i = 0; i < mips; i++)
                size += ((Math.Max(1, width >> i) + 3) / 4) * ((Math.Max(1, height >> i) + 3) / 4) * block;
            if (b.Length - offset < size) return null;
            var data = new byte[size];
            Buffer.BlockCopy(b, offset, data, 0, size);
            var tex = new Texture2D(width, height, fmt, mips, false)
            {
                name = name, wrapMode = TextureWrapMode.Repeat,
                filterMode = mips > 1 ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = 4,
            };
            tex.LoadRawTextureData(data);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>RGBA PNG (Unity decodes it bottom-up, matching the meshes' flipped V); full mip chain.</summary>
        public static Texture2D LoadPng(byte[] bytes, string name)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = name };
            if (!ImageConversion.LoadImage(tex, bytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply(true, true);
            return tex;
        }
    }
}

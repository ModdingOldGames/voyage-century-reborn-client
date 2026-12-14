using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Textures;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The world map's water (open ocean 1000xxx): the original draws no Sea.dll surface there (the audit-3 file trace of
    /// scene 1000001 opens no weather/sea bump or foam texture). The sea is the painted seabed (seabed.gm, SEABLACKnn
    /// textures, baked seabed_N.COL) seen through an additive sheet of fine ripples: the scene model with Technic=sea_map
    /// (wave.gm, a 10326 x 17351 plane at y 0.05 whose UVs repeat the texture every 7 x 10 units) with Motive=wave,
    /// animated by motive/wave.tsx -> textures/wave.ifl (WAVE_0000..0031). Shader: OpenVCO/SeaMap.
    /// </summary>
    public static class SeaMap
    {
        static readonly Dictionary<string, (Texture2DArray Frames, float Fps)> Motives = new Dictionary<string, (Texture2DArray, float)>(StringComparer.OrdinalIgnoreCase);

        public static bool IsSeaMap(SceneModelEntry e) => string.Equals(e.Technique, "sea_map", StringComparison.OrdinalIgnoreCase);

        /// <summary>Material for a sea_map model: the motive's frames, or the model's own texture as a single frame.</summary>
        public static Material MaterialFor(SceneModelEntry entry, string texturePath, int sceneId)
        {
            var shader = Shader.Find("OpenVCO/SeaMap");
            if (shader == null) { Debug.LogError("[OpenVCO] shader OpenVCO/SeaMap not found"); return null; }
            string motive = entry.Section?.Get("MOTIVE");
            var (frames, fps) = Load(motive, texturePath);
            var m = new Material(shader) { name = "sea_map " + (motive ?? "static") };
            if (frames != null) { m.SetTexture("_Frames", frames); m.SetFloat("_FrameCount", frames.depth); }
            m.SetFloat("_Fps", fps);
            // Both charts join submerged meshes with different baked colours.
            m.SetFloat("_BlendSeabedDepth", sceneId is 1000001 or 1000003 ? 1f : 0f);
            m.SetFloat("_WesternChart", sceneId == 1000001 ? 1f : 0f);
            return m;
        }

        static (Texture2DArray, float) Load(string motive, string fallbackTexture)
        {
            string key = (motive ?? "") + "|" + (fallbackTexture ?? "");
            if (Motives.TryGetValue(key, out var hit)) return hit;
            var loc = VcoAssets.Instance.Locator;
            var paths = new List<string>();
            float fps = 30f;
            if (!string.IsNullOrEmpty(motive))
            {
                string tsx = loc.Find("motive/" + motive.Trim() + ".tsx");
                if (tsx != null && ReadTsx(tsx, out string ifl, out float rate))
                {
                    if (rate > 0.5f && rate < 120f) fps = rate;
                    string iflPath = ifl != null ? loc.Find("textures/" + ifl) : null;
                    if (iflPath != null)
                        foreach (string line in File.ReadAllLines(iflPath))
                        {
                            string name = line.Trim();
                            if (name.Length == 0) continue;
                            string p = loc.FindTexture(name);
                            if (p != null) paths.Add(p);
                        }
                }
            }
            if (paths.Count == 0 && fallbackTexture != null) paths.Add(fallbackTexture);
            Texture2DArray arr = null;
            int size = 0;
            var pixels = new List<Color32[]>();
            foreach (string p in paths)
            {
                try
                {
                    var tx = TxTexture.Load(p);
                    if (size == 0) size = tx.Width;
                    if (tx.Width != size || tx.Height != size) continue;
                    var rgba = tx.DecodeRgba32();
                    var px = new Color32[size * size];
                    // TX rows are top-down (D3D); the GM UVs were flipped to Unity's bottom-up convention on import
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int s = ((size - 1 - y) * size + x) * 4;
                        px[y * size + x] = new Color32(rgba[s], rgba[s + 1], rgba[s + 2], rgba[s + 3]);
                    }
                    pixels.Add(px);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] sea_map frame " + p + ": " + e.Message); }
            }
            if (pixels.Count > 0)
            {
                // linear = raw gamma values: the shader blends in gamma space like the original
                arr = new Texture2DArray(size, size, pixels.Count, TextureFormat.RGBA32, true, true)
                    { name = "sea_map " + motive, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 1 };
                for (int i = 0; i < pixels.Count; i++) arr.SetPixels32(pixels[i], i, 0);
                arr.Apply(true, true);
            }
            Debug.Log($"[OpenVCO] sea_map motive {motive}: {pixels.Count} frames at {fps:0.#} fps");
            Motives[key] = (arr, fps);
            return (arr, fps);
        }

        /// <summary>motive/*.tsx (magic "00.1d"): float at 0x08 = playback rate (30.0 in wave.tsx and the water*.tsx files),
        /// the first texture-sequence name (an .ifl) as a NUL-terminated string at 0x88. Other fields are not decoded.</summary>
        static bool ReadTsx(string path, out string ifl, out float rate)
        {
            ifl = null; rate = 0;
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 0x90 || b[0] != (byte)'0' || b[1] != (byte)'0' || b[2] != (byte)'.') return false;
            rate = BitConverter.ToSingle(b, 8);
            int end = 0x88;
            while (end < b.Length && b[end] != 0) end++;
            if (end > 0x88) ifl = Encoding.ASCII.GetString(b, 0x88, end - 0x88);
            return ifl != null;
        }
    }
}

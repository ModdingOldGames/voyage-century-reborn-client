using System;
using System.Globalization;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>Small helpers for reading the client's INI files (resource-relative, any case/separators).</summary>
    public static class VcoIni
    {
        /// <summary>Loads resource/&lt;path&gt; ("RESOURCE\\INI\\x.ini" or "ini/x.ini"); null when missing or unreadable.</summary>
        public static IniFile Load(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            string p = resourcePath.Replace('\\', '/').Trim();
            if (p.StartsWith("resource/", StringComparison.OrdinalIgnoreCase)) p = p.Substring(9);
            string abs = VcoAssets.Instance.Locator.Find(p);
            if (abs == null) return null;
            try { return IniFile.Load(abs); }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] ini {p}: {e.Message}"); return null; }
        }

        public static float F(IniSection s, string key, float fallback)
        {
            if (s == null) return fallback;
            string v = s.Get(key);
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            return float.TryParse(v.Trim().TrimEnd('f'), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;
        }

        public static int I(IniSection s, string key, int fallback)
        {
            if (s == null) return fallback;
            string v = s.Get(key);
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            return IniFile.TryParseInt(v.Trim(), out int i) ? i : fallback;
        }

        /// <summary>"r,g,b" with 0..255 components.</summary>
        public static Color Rgb(IniSection s, string key, Color fallback)
        {
            if (s == null) return fallback;
            string v = s.Get(key);
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            var parts = v.Split(',');
            if (parts.Length < 3) return fallback;
            float c(int i) => float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f / 255f : 0f;
            return new Color(c(0), c(1), c(2), 1f);
        }

        /// <summary>Packed 0xBBGGRR decimal colour (weather.ini "SeaGF3WaterColor = 872832" style, D3D COLORREF order unknown: read as 0xRRGGBB).</summary>
        public static Color Packed(IniSection s, string key, Color fallback)
        {
            int v = I(s, key, -1);
            if (v < 0) return fallback;
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
        }

        public static float[] Floats(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
            var parts = text.Split(',');
            var r = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r[i]);
            return r;
        }
    }
}

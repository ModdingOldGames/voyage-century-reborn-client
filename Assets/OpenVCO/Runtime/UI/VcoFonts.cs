using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 window fonts, rasterised the way the original does it. fonts.ini [DIALOG] / [ST12] / [ST16] name the
    /// system face 宋体 (window_fontname, GBK bytes CB CE CC E5) at Height 14 / 12 / 16 (FW = 700 for ST16 only), and
    /// DX8Render.dll creates each with CreateFontA(Height, 0, 0, 0, FW, 0, 0, 0, char_set = 1, 0, 0, ANTIALIASED_QUALITY,
    /// VARIABLE_PITCH, window_fontname) and copies the GDI glyphs into a texture. On a non-Chinese Windows the face name
    /// does not match and the GDI mapper picks the fallback: Small Fonts for the 12 px cell, Arial for 14 and 16
    /// (measured: the 0.70 tooltip "Click to enter the Sailors' Bar and enjo" is 171 px wide, Small Fonts 12 gives 171).
    /// This class makes the same call through gdi32 at runtime (no font data ships with the client) and builds a
    /// non-dynamic uGUI <see cref="Font"/> from the glyphs; the three .fontsettings under Fonts/Resources only carry
    /// the line metrics a runtime-created Font cannot set. No shadow: the [Shadow] key is commented out in all three.
    /// Off Windows, or if GDI fails, a dynamic Arial / Liberation Sans at the same em size stands in.
    /// </summary>
    public static class VcoFonts
    {
        public enum Face { ST12, Dialog, ST16 }

        sealed class Entry
        {
            public Face Face;
            public int Cell, Weight;
            public Font Font;
            public bool Bitmap;
        }

        static readonly Dictionary<Face, Entry> Fonts = new Dictionary<Face, Entry>();
        static readonly Dictionary<int, Font> Dynamic = new Dictionary<int, Font>();
        static readonly HashSet<Font> Ours = new HashSet<Font>();

        /// <summary>fonts.ini section for a control's font attribute (ST12 when absent, as UiFontTable.HeightOf).</summary>
        public static Face FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return Face.ST12;
            if (name.Equals("ST16", StringComparison.OrdinalIgnoreCase)) return Face.ST16;
            if (name.Equals("DIALOG", StringComparison.OrdinalIgnoreCase)) return Face.Dialog;
            return Face.ST12;
        }

        /// <summary>The original font a code-built text of this size stands for: up to 12 px ST12, 13-15 DIALOG, 16-18 or
        /// bold from 13 px ST16; null for display sizes (19+) that keep a dynamic face.</summary>
        public static Face? FromSize(int size, bool bold)
        {
            if (size >= 19) return null;
            if (size >= 16 || (bold && size >= 13)) return Face.ST16;
            if (size >= 13) return Face.Dialog;
            return Face.ST12;
        }

        public static int CellOf(Face face) => face == Face.ST16 ? 16 : face == Face.Dialog ? 14 : 12;

        /// <summary>The font of an original face (generated on first use).</summary>
        public static Font Get(Face face)
        {
            if (Fonts.TryGetValue(face, out var e)) return e.Font;
            e = Build(face);
            Fonts[face] = e;
            Ours.Add(e.Font);
            return e.Font;
        }

        /// <summary>Puts an original face on a text (its pixel size), no shadow, and keeps later fontSize / fontStyle
        /// changes by code mapped to the three original faces.</summary>
        public static void Apply(Text t, Face face)
        {
            if (t == null) return;
            var f = Get(face);
            var previous = t.font;
            t.font = f;
            t.fontSize = f.dynamic ? EmOf(face) : CellOf(face);
            if (!f.dynamic) t.fontStyle = FontStyle.Normal;
            Bind(t, previous);
        }

        /// <summary><see cref="Apply(Text, Face)"/> for a code-built text that asked for a size (and style).</summary>
        public static void Apply(Text t, int size, bool bold = false)
        {
            if (t == null) return;
            var face = FromSize(size, bold);
            if (face == null)
            {
                var previous = t.font;
                t.font = DynamicArial(size);
                t.fontSize = size;
                t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                Bind(t, previous);
                return;
            }
            Apply(t, face.Value);
        }

        static void Bind(Text t, Font previous)
        {
            // every text of these faces is shown in the chosen language (UI/LocSweep.cs)
            LocSweep.Watch(t);
            // texts that already carried one of these fonts were bound when they got it
            if (previous != null && (Ours.Contains(previous) || Dynamic.ContainsValue(previous))) return;
            t.RegisterDirtyVerticesCallback(() => Recheck(t));
        }

        /// <summary>Code that sets fontSize / fontStyle on one of our texts afterwards (label.fontSize = 11) gets the
        /// original face of that size instead of a scaled bitmap.</summary>
        static void Recheck(Text t)
        {
            if (t == null) return;
            var f = t.font;
            if (f == null || f.dynamic && Ours.Contains(f)) return; // non-Windows stand-in: sizes stay as asked
            bool bold = t.fontStyle == FontStyle.Bold || t.fontStyle == FontStyle.BoldAndItalic;
            int size = t.fontSize;
            Entry entry = null;
            foreach (var kv in Fonts) if (kv.Value.Font == f) entry = kv.Value;
            if (entry != null)
            {
                if (size == entry.Cell && !bold) return; // steady state
                // a style-only change keeps the face's own size (bold DIALOG is ST16; ST12 has no bold weight)
            }
            else if (!Dynamic.ContainsValue(f) || size >= 19) return; // a font set by other code, or a display size
            var face = FromSize(size, bold);
            if (face == null) { t.font = DynamicArial(size); return; }
            var nf = Get(face.Value);
            if (t.font != nf) t.font = nf;
            int want = nf.dynamic ? EmOf(face.Value) : CellOf(face.Value);
            if (t.fontSize != want) t.fontSize = want;
            if (!nf.dynamic && t.fontStyle != FontStyle.Normal) t.fontStyle = FontStyle.Normal;
        }

        /// <summary>Em size of the GDI cell (cell height minus internal leading) for the dynamic stand-in.</summary>
        static int EmOf(Face face) => _builtCjk ? CellOf(face) : face == Face.ST16 ? 13 : face == Face.Dialog ? 11 : 10;

        static Font DynamicArial(int size)
        {
            if (OpenVCO.Core.Loc.Cjk) return DynamicCjk();
            if (Dynamic.TryGetValue(0, out var f) && f != null) return f;
            try { f = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Liberation Sans", "Tahoma" }, 12); }
            catch (Exception) { f = null; }
            if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Dynamic[0] = f;
            return f;
        }

        /// <summary>
        /// The original's line break: the English build wraps tooltip and label text by character, where the next glyph
        /// no longer fits ("...and enjo" / "y some..."), not at spaces. Returns the text with explicit line breaks for a
        /// text area <paramref name="width"/> pixels wide; rich-text tags are kept and take no width.
        /// </summary>
        public static string CharWrap(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text) || font == null || width <= 0) return text;
            var sb = new System.Text.StringBuilder(text.Length + 8);
            int x = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') { sb.Append(c); x = 0; continue; }
                if (c == '<')
                {
                    int close = text.IndexOf('>', i);
                    if (close > i && IsTag(text, i, close)) { sb.Append(text, i, close - i + 1); i = close; continue; }
                }
                int adv = Advance(font, c);
                if (x > 0 && x + adv > width)
                {
                    sb.Append('\n');
                    x = 0;
                }
                sb.Append(c);
                x += adv;
            }
            return sb.ToString();
        }

        static bool IsTag(string s, int open, int close)
        {
            string tag = s.Substring(open + 1, close - open - 1).TrimStart('/');
            return tag.StartsWith("color", StringComparison.OrdinalIgnoreCase) || tag == "b" || tag == "i"
                   || tag.StartsWith("size", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Advance of a character in pixels at the font's own size.</summary>
        public static int Advance(Font font, char c)
        {
            if (font == null) return 0;
            if (!font.dynamic)
                return font.GetCharacterInfo(c, out var ci) ? ci.advance : 0;
            font.RequestCharactersInTexture(c.ToString(), 12);
            return font.GetCharacterInfo(c, out var di, 12) ? di.advance : 6;
        }

        // ---- GDI rasteriser -------------------------------------------------------------------------------------------

        static readonly char[] Extra = { '\u2018', '\u2019', '\u201C', '\u201D', '\u2013', '\u2014', '\u2026', '\u2022', '\u2039', '\u203A', '\u20AC', '\u2122' };

        static Entry Build(Face face)
        {
            int cell = CellOf(face), weight = face == Face.ST16 ? 700 : 0;
            var e = new Entry { Face = face, Cell = cell, Weight = weight };
            _builtCjk = OpenVCO.Core.Loc.Cjk;
            if (_builtCjk)
            {
                // Chinese: thousands of glyphs, no bitmap face; the bundled Noto Sans SC (or an installed CJK face) at the
                // GDI em size, as the Chinese 0.70 drew SimSun
                e.Font = DynamicCjk();
                return e;
            }
            try
            {
                if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
                    e.Font = Rasterise(face, cell, weight);
            }
            catch (Exception ex) { Debug.LogWarning("[OpenVCO.UI] GDI font " + face + ": " + ex.Message); e.Font = null; }
            if (e.Font == null)
            {
                // stand-in: the dynamic face at the GDI em size (Text.fontSize set by Apply)
                var d = DynamicArial(EmOf(face));
                e.Font = d;
                return e;
            }
            e.Bitmap = true;
            return e;
        }

        static bool _builtCjk;
        static Font _cjk;

        /// <summary>The CJK face: Resources/OpenVCO/Fonts/NotoSansSC-Regular (SIL OFL 1.1, NotoSansSC-OFL.txt beside it),
        /// else an installed one.</summary>
        static Font DynamicCjk()
        {
            if (_cjk != null) return _cjk;
            _cjk = Resources.Load<Font>("OpenVCO/Fonts/NotoSansSC-Regular");
            if (_cjk == null)
            {
                try { _cjk = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimSun", "NSimSun", "Noto Sans SC", "Noto Sans CJK SC", "PingFang SC", "WenQuanYi Micro Hei", "Arial Unicode MS", "Arial" }, 12); }
                catch (Exception) { _cjk = null; }
            }
            if (_cjk == null) _cjk = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Ours.Add(_cjk);
            return _cjk;
        }

        /// <summary>After a language switch: when Chinese was switched on or off, the three faces are built again;
        /// returns old font -&gt; new font for the texts that show them (null when nothing changed).</summary>
        public static Dictionary<Font, Font> Rebuild()
        {
            if (Fonts.Count == 0 || _builtCjk == OpenVCO.Core.Loc.Cjk) return null;
            var swap = new Dictionary<Font, Font>();
            foreach (var face in new List<Face>(Fonts.Keys))
            {
                var old = Fonts[face].Font;
                Fonts.Remove(face);
                var now = Get(face);
                if (old != null && !swap.ContainsKey(old)) swap[old] = now;
            }
            return swap;
        }

        /// <summary>Puts the rebuilt font of a face on a text that showed the old one (its size follows the face).</summary>
        public static void Rebind(Text t, Font font)
        {
            if (t == null || font == null) return;
            Face? face = null;
            foreach (var kv in Fonts) if (kv.Value.Font == font) face = kv.Key;
            t.font = font;
            if (face != null) t.fontSize = font.dynamic ? EmOf(face.Value) : CellOf(face.Value);
        }

        static Font Rasterise(Face face, int cell, int weight)
        {
            var template = Resources.Load<Font>("VcoFonts/" + face);
            if (template == null) { Debug.LogWarning("[OpenVCO.UI] VcoFonts/" + face + ".fontsettings missing"); return null; }

            var chars = new List<char>();
            for (char c = ' '; c <= '~'; c++) chars.Add(c);
            for (char c = '\u00A0'; c <= '\u00FF'; c++) chars.Add(c);
            chars.AddRange(Extra);
            // the translations' letters past Latin-1: Turkish ğ ş ı İ, French œ Œ, Romanian-style ș ț, „ ‚ quotes
            for (char c = 'Ā'; c <= 'ſ'; c++) chars.Add(c);
            chars.AddRange(new[] { 'Ș', 'ș', 'Ț', 'ț', '‚', '„', '′', '″' });

            IntPtr dc = IntPtr.Zero, bmp = IntPtr.Zero, font = IntPtr.Zero, oldBmp = IntPtr.Zero, oldFont = IntPtr.Zero, wide = IntPtr.Zero;
            try
            {
                dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
                // fonts.ini window_fontname = 宋体 in GBK, passed as the original does (CreateFontA, ANSI face bytes)
                var faceBytes = new byte[] { 0xCB, 0xCE, 0xCC, 0xE5, 0 };
                font = Gdi.CreateFontA(cell, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 4, 2, faceBytes);
                if (dc == IntPtr.Zero || font == IntPtr.Zero) return null;
                oldFont = Gdi.SelectObject(dc, font);
                Gdi.GetTextMetricsW(dc, out var tm);
                int ascent = tm.tmAscent, height = tm.tmHeight;
                // letters past Latin-1 come from Arial at the same cell: the mapped 12 px face (Small Fonts) is a raster
                // font with the ANSI set only. Baselines are matched.
                wide = Gdi.CreateFontW(cell, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 4, 2, "Arial");
                int wideShift = 0;
                if (wide != IntPtr.Zero)
                {
                    Gdi.SelectObject(dc, wide);
                    Gdi.GetTextMetricsW(dc, out var wtm);
                    wideShift = ascent - wtm.tmAscent;
                    Gdi.SelectObject(dc, font);
                }
                bool Wide(char ch) => wide != IntPtr.Zero && ch > 'ÿ' && Array.IndexOf(Extra, ch) < 0;
                int pad = tm.tmOverhang > 0 ? tm.tmOverhang + 1 : 1;

                // advances and layout: rows of cells (advance + padding), 1 px gutters
                const int atlasW = 512;
                var adv = new int[chars.Count];
                var cx = new int[chars.Count];
                var cy = new int[chars.Count];
                int x = 1, y = 1;
                for (int i = 0; i < chars.Count; i++)
                {
                    Gdi.SelectObject(dc, Wide(chars[i]) ? wide : font);
                    Gdi.GetTextExtentPoint32W(dc, chars[i].ToString(), 1, out var sz);
                    adv[i] = sz.cx;
                    int w = sz.cx + pad * 2;
                    if (x + w + 1 > atlasW) { x = 1; y += height + 1; }
                    cx[i] = x; cy[i] = y;
                    x += w + 1;
                }
                int atlasH = 1;
                while (atlasH < y + height + 1) atlasH *= 2;

                var bmi = new Gdi.BITMAPINFO { biSize = 40, biWidth = atlasW, biHeight = -atlasH, biPlanes = 1, biBitCount = 32 };
                bmp = Gdi.CreateDIBSection(dc, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
                if (bmp == IntPtr.Zero || bits == IntPtr.Zero) return null;
                oldBmp = Gdi.SelectObject(dc, bmp);
                Gdi.SetBkMode(dc, 1);
                Gdi.SetTextColor(dc, 0x00FFFFFF);
                for (int i = 0; i < chars.Count; i++)
                {
                    bool w2 = Wide(chars[i]);
                    Gdi.SelectObject(dc, w2 ? wide : font);
                    Gdi.TextOutW(dc, cx[i] + pad, cy[i] + (w2 ? wideShift : 0), chars[i].ToString(), 1);
                }
                Gdi.SelectObject(dc, font);
                Gdi.GdiFlush();
                var raw = new byte[atlasW * atlasH * 4];
                Marshal.Copy(bits, raw, 0, raw.Length);

                // glyph coverage (GDI writes grey levels into R=G=B) as alpha over white, upscaled k times with nearest
                // neighbour so a scaled canvas samples a sharp pixel font instead of a blurred one
                int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(Screen.height, 768) / 768f), 2, 4);
                int tw = atlasW * k, th = atlasH * k;
                var px = new Color32[tw * th];
                for (int sy = 0; sy < atlasH; sy++)
                for (int sx = 0; sx < atlasW; sx++)
                {
                    int o = (sy * atlasW + sx) * 4;
                    byte a = Math.Max(raw[o], Math.Max(raw[o + 1], raw[o + 2]));
                    if (a == 0) continue;
                    var c32 = new Color32(255, 255, 255, a);
                    int ty = th - 1 - sy * k; // Unity rows bottom-up
                    for (int dy = 0; dy < k; dy++)
                    for (int dx = 0; dx < k; dx++)
                        px[(ty - dy) * tw + sx * k + dx] = c32;
                }
                var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                {
                    name = "vco-font-" + face, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                for (int i = 0; i < px.Length; i++) if (px[i].a == 0) px[i] = new Color32(255, 255, 255, 0);
                tex.SetPixels32(px);
                tex.Apply(false, true);

                var infos = new CharacterInfo[chars.Count];
                for (int i = 0; i < chars.Count; i++)
                {
                    int w = adv[i] + pad * 2;
                    float u0 = (float)cx[i] / atlasW, u1 = (float)(cx[i] + w) / atlasW;
                    float v1 = 1f - (float)cy[i] / atlasH, v0 = 1f - (float)(cy[i] + height) / atlasH;
                    var ci = new CharacterInfo
                    {
                        index = chars[i],
                        advance = adv[i],
                        minX = -pad,
                        maxX = adv[i] + pad,
                        minY = ascent - height,
                        maxY = ascent,
                    };
                    ci.uvBottomLeft = new Vector2(u0, v0);
                    ci.uvTopRight = new Vector2(u1, v1);
                    ci.uvBottomRight = new Vector2(u1, v0);
                    ci.uvTopLeft = new Vector2(u0, v1);
                    infos[i] = ci;
                }
                var f = UnityEngine.Object.Instantiate(template);
                f.name = "vco-" + face;
                f.characterInfo = infos;
                f.material = new Material(Graphic.defaultGraphicMaterial.shader) { name = "vco-font-" + face, mainTexture = tex };
                return f;
            }
            finally
            {
                if (oldBmp != IntPtr.Zero) Gdi.SelectObject(dc, oldBmp);
                if (oldFont != IntPtr.Zero) Gdi.SelectObject(dc, oldFont);
                if (bmp != IntPtr.Zero) Gdi.DeleteObject(bmp);
                if (font != IntPtr.Zero) Gdi.DeleteObject(font);
                if (wide != IntPtr.Zero) Gdi.DeleteObject(wide);
                if (dc != IntPtr.Zero) Gdi.DeleteDC(dc);
            }
        }

        static class Gdi
        {
            [StructLayout(LayoutKind.Sequential)]
            public struct BITMAPINFO
            {
                public int biSize, biWidth, biHeight;
                public short biPlanes, biBitCount;
                public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
                public int bmiColors;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct SIZE { public int cx, cy; }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            public struct TEXTMETRICW
            {
                public int tmHeight, tmAscent, tmDescent, tmInternalLeading, tmExternalLeading, tmAveCharWidth, tmMaxCharWidth,
                    tmWeight, tmOverhang, tmDigitizedAspectX, tmDigitizedAspectY;
                public char tmFirstChar, tmLastChar, tmDefaultChar, tmBreakChar;
                public byte tmItalic, tmUnderlined, tmStruckOut, tmPitchAndFamily, tmCharSet;
            }

            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")] public static extern int SetBkMode(IntPtr dc, int mode);
            [DllImport("gdi32.dll")] public static extern uint SetTextColor(IntPtr dc, uint color);
            [DllImport("gdi32.dll")] public static extern bool GdiFlush();
            [DllImport("gdi32.dll")]
            public static extern IntPtr CreateFontA(int height, int width, int escapement, int orientation, int weight, uint italic,
                uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, byte[] face);
            [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
            public static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic,
                uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
            [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern bool GetTextMetricsW(IntPtr dc, out TEXTMETRICW tm);
            [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int n, out SIZE size);
            [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
            [DllImport("gdi32.dll")]
            public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        }
    }
}

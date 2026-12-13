using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Textures;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 loading pictures (TEXTURES/scenepic/*.bmp.tx, 1024x512) have the "Voyage Century / The March to Glory"
    /// title painted in: top-left on most, bottom-left on general / huangling / naval / pyramid, and the later
    /// "Voyage Century" sword logo bottom-left on switch06-08. In memory only (the install's files are not touched),
    /// that corner is filled from its surroundings (pull-push: a mask-weighted image pyramid, so the fill is a smooth
    /// continuation of the scene with no streaks, feathered at the inner edges), and the "Voyage Century Online:
    /// Reborn" logo (BrandLogo, drawn crisply at screen resolution) is laid over the same corner, anchored to the
    /// picture so it scales and moves with it. Rectangles: measured on all 27 pictures of the 0.70 install, with the
    /// glow and a few pixels' margin.
    /// </summary>
    public static class LoadingRebrand
    {
        const string ChildName = "rebornLogo";
        const int RefW = 1024, RefH = 512;

        // x, y (top-left, picture pixels), w, h of the painted title
        static readonly RectInt TopLeft = new RectInt(0, 0, 276, 94);
        static readonly RectInt BottomLeft = new RectInt(0, 412, 270, 100);
        static readonly RectInt BottomLeftSword = new RectInt(6, 408, 250, 100);
        static readonly Dictionary<string, RectInt> Exceptions = new Dictionary<string, RectInt>(StringComparer.OrdinalIgnoreCase)
        {
            { "general", BottomLeft }, { "huangling", BottomLeft }, { "naval", BottomLeft }, { "pyramid", BottomLeft },
            { "switch06", BottomLeftSword }, { "switch07", BottomLeftSword }, { "switch08", BottomLeftSword },
        };

        static readonly Dictionary<string, Texture2D> Patched = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Called by UiKit.SetBackdrop: rebrands a scenepic picture, removes the logo for any other.</summary>
        public static void Apply(RawImage img, Sprite sprite)
        {
            if (img == null) return;
            var old = img.transform.Find(ChildName);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            string rel = sprite != null ? sprite.name : null;
            if (string.IsNullOrEmpty(rel) || rel.IndexOf("scenepic", StringComparison.OrdinalIgnoreCase) < 0) return;
            string pic = Path.GetFileName(rel.Replace('\\', '/'));
            int dot = pic.IndexOf('.');
            if (dot > 0) pic = pic.Substring(0, dot);
            var tex = sprite.texture;
            var r = Exceptions.TryGetValue(pic, out var e) ? e : TopLeft;
            float sx = tex.width / (float)RefW, sy = tex.height / (float)RefH;
            var rect = new RectInt(Mathf.RoundToInt(r.x * sx), Mathf.RoundToInt(r.y * sy), Mathf.RoundToInt(r.width * sx), Mathf.RoundToInt(r.height * sy));

            if (!Patched.TryGetValue(rel, out var patched))
            {
                patched = Patch(rel, rect);
                Patched[rel] = patched;
            }
            if (patched == null) return;
            img.texture = patched;

            // the logo: 250 x 126 picture pixels, 4 px in from the left, against the top (or bottom) of the old title
            var src = BrandLogo.Source;
            if (src == null) return;
            float lw = 250f * sx, lh = lw * src.height / src.width;
            float lx = rect.x + 4f * sx;
            float ly = rect.y < tex.height / 2 ? rect.y + 2f * sy : tex.height - 4f * sy - lh;
            var uv = img.uvRect;
            Vector2 A(float px, float py) => new Vector2((px / tex.width - uv.x) / uv.width, (1f - py / tex.height - uv.y) / uv.height);
            var logo = BrandLogo.CreateAnchored((RectTransform)img.transform, ChildName, A(lx, ly + lh), A(lx + lw, ly));
            if (logo != null) logo.color = img.color;
        }

        /// <summary>The picture decoded again from the install (the shown texture is GPU-only), the title rectangle
        /// filled from its surroundings.</summary>
        static Texture2D Patch(string rel, RectInt rect)
        {
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find(rel.Replace('\\', '/'));
                if (path == null) return null;
                var tx = TxTexture.Load(path);
                byte[] rgba = tx.DecodeRgba32();
                int w = tx.Width, h = tx.Height;
                Fill(rgba, w, h, rect);
                int stride = w * 4;
                var flipped = new byte[rgba.Length];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * stride, flipped, (h - 1 - y) * stride, stride);
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = rel + " (Reborn)",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                tex.SetPixelData(flipped, 0);
                tex.Apply(false, true);
                return tex;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OpenVCO.UI] loading picture rebrand " + rel + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>Pull-push fill of <paramref name="r"/> (rows top-down, RGBA bytes), feathered over 12 px towards the
        /// sides that border the picture.</summary>
        static void Fill(byte[] px, int w, int h, RectInt r)
        {
            // level 0: colour * weight, weight (1 outside the hole, 0 inside)
            var cols = new List<float[]>();
            var wts = new List<float[]>();
            var ws = new List<int>();
            var hs = new List<int>();
            var c0 = new float[w * h * 3];
            var w0 = new float[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                bool hole = x >= r.x && x < r.xMax && y >= r.y && y < r.yMax;
                if (hole) continue;
                w0[i] = 1f;
                c0[i * 3] = px[i * 4]; c0[i * 3 + 1] = px[i * 4 + 1]; c0[i * 3 + 2] = px[i * 4 + 2];
            }
            cols.Add(c0); wts.Add(w0); ws.Add(w); hs.Add(h);
            // pull: 2x2 sums down to a few pixels
            while (ws[ws.Count - 1] > 2 && hs[hs.Count - 1] > 2)
            {
                int pw = ws[ws.Count - 1], ph = hs[hs.Count - 1], nw = pw / 2, nh = ph / 2;
                var pc = cols[cols.Count - 1]; var pwt = wts[wts.Count - 1];
                var nc = new float[nw * nh * 3]; var nwt = new float[nw * nh];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int o = y * nw + x;
                    for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int s = (y * 2 + dy) * pw + x * 2 + dx;
                        nwt[o] += pwt[s];
                        nc[o * 3] += pc[s * 3]; nc[o * 3 + 1] += pc[s * 3 + 1]; nc[o * 3 + 2] += pc[s * 3 + 2];
                    }
                }
                cols.Add(nc); wts.Add(nwt); ws.Add(nw); hs.Add(nh);
            }
            // push: each level's colour = its own where known, the coarser level (bilinear) where not
            int top = cols.Count - 1;
            float[] col = Normalise(cols[top], wts[top]);
            for (int l = top - 1; l >= 0; l--)
            {
                int lw = ws[l], lh = hs[l], cw = ws[l + 1], ch = hs[l + 1];
                var lc = cols[l]; var lwt = wts[l];
                var next = new float[lw * lh * 3];
                for (int y = 0; y < lh; y++)
                for (int x = 0; x < lw; x++)
                {
                    int o = y * lw + x;
                    float t = Mathf.Clamp01(lwt[o]);
                    float fx = Mathf.Clamp((x + 0.5f) * cw / lw - 0.5f, 0, cw - 1), fy = Mathf.Clamp((y + 0.5f) * ch / lh - 0.5f, 0, ch - 1);
                    int x0 = (int)fx, y0 = (int)fy, x1 = Mathf.Min(x0 + 1, cw - 1), y1 = Mathf.Min(y0 + 1, ch - 1);
                    float ax = fx - x0, ay = fy - y0;
                    for (int k = 0; k < 3; k++)
                    {
                        float up = Mathf.Lerp(Mathf.Lerp(col[(y0 * cw + x0) * 3 + k], col[(y0 * cw + x1) * 3 + k], ax),
                                              Mathf.Lerp(col[(y1 * cw + x0) * 3 + k], col[(y1 * cw + x1) * 3 + k], ax), ay);
                        float known = lwt[o] > 0f ? lc[o * 3 + k] / lwt[o] : 0f;
                        next[o * 3 + k] = known * t + up * (1f - t);
                    }
                }
                col = next;
            }
            // write the hole back, feathered towards the sides inside the picture
            const float feather = 12f;
            for (int y = r.y; y < r.yMax; y++)
            for (int x = r.x; x < r.xMax; x++)
            {
                float m = 1f;
                if (r.x > 0) m = Mathf.Min(m, (x - r.x) / feather);
                if (r.y > 0) m = Mathf.Min(m, (y - r.y) / feather);
                if (r.xMax < w) m = Mathf.Min(m, (r.xMax - 1 - x) / feather);
                if (r.yMax < h) m = Mathf.Min(m, (r.yMax - 1 - y) / feather);
                m = Mathf.Clamp01(m);
                int i = y * w + x;
                for (int k = 0; k < 3; k++)
                    px[i * 4 + k] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(px[i * 4 + k], col[i * 3 + k], m)), 0, 255);
            }
        }

        static float[] Normalise(float[] c, float[] wt)
        {
            var o = new float[c.Length];
            for (int i = 0; i < wt.Length; i++)
            {
                float d = Mathf.Max(wt[i], 1e-6f);
                o[i * 3] = c[i * 3] / d; o[i * 3 + 1] = c[i * 3 + 1] / d; o[i * 3 + 2] = c[i * 3 + 2] / d;
            }
            return o;
        }
    }
}

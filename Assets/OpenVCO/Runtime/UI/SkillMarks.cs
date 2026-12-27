using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// A small needle and thread in the corner of a skill picture. 0.70 has one picture (191424, a hammer) for two skills:
    /// Rapid Repair of Foundry (weapons) and of Sewing (clothes); the mark, drawn here, tells the second one apart.
    /// </summary>
    static class SkillMarks
    {
        public static bool Sewing(string key) => key == "US_SEWING3";

        /// <summary>The picture (RGBA, rows bottom-up) at twice its size with the mark in the lower right corner.</summary>
        public static byte[] Needle(byte[] rgba, int width, int height)
        {
            int w = width * 2, h = height * 2;
            float scale = Mathf.Min(w, h) / 32f, cx = w - 9.5f * scale, cy = 9.5f * scale;
            var marked = new byte[w * h * 4];
            const int fine = 4;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color under = At(rgba, width, height, (x - 0.5f) / 2f, (y - 0.5f) / 2f);
                    float r = 0, g = 0, b = 0;
                    int hits = 0;
                    for (int v = 0; v < fine; v++)
                        for (int u = 0; u < fine; u++)
                        {
                            if (!Mark((x + (u + 0.5f) / fine - cx) / scale, (cy - y - (v + 0.5f) / fine) / scale, out Color32 c)) continue;
                            r += c.r; g += c.g; b += c.b;
                            hits++;
                        }
                    float share = hits / (float)(fine * fine);
                    int i = (y * w + x) * 4;
                    marked[i] = (byte)Mathf.RoundToInt(under.r * (1f - share) + r / (fine * fine));
                    marked[i + 1] = (byte)Mathf.RoundToInt(under.g * (1f - share) + g / (fine * fine));
                    marked[i + 2] = (byte)Mathf.RoundToInt(under.b * (1f - share) + b / (fine * fine));
                    marked[i + 3] = (byte)Mathf.RoundToInt(Mathf.Max(under.a, 255f * share));
                }
            return marked;
        }

        /// <summary>The mark's colour at a point (x to the right, y down, the disc's radius 8.5); false outside it.</summary>
        static bool Mark(float x, float y, out Color32 colour)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            colour = r > 7.5f ? new Color32(74, 48, 28, 255) : new Color32(236, 220, 184, 255);
            if (r >= 8.5f) return false;
            if (r > 7.5f) return true;
            for (int k = 0; k <= 24; k++)
            {
                float t = k / 24f, dx = x - (3.9f - 8f * t), dy = y - (-3.7f + 3.4f * t - 2.6f * Mathf.Sin(t * Mathf.PI * 1.9f));
                if (dx * dx + dy * dy < 0.64f) colour = new Color32(200, 30, 30, 255);
            }
            // the needle from its point to the eye
            const float ax = -4.9f, ay = 4.9f, lx = 9.5f, ly = -9.5f;
            float along = Mathf.Clamp01(((x - ax) * lx + (y - ay) * ly) / (lx * lx + ly * ly));
            float off = Mathf.Sqrt((x - ax - along * lx) * (x - ax - along * lx) + (y - ay - along * ly) * (y - ay - along * ly));
            if (off < 0.5f + 0.75f * along && !(along > 0.80f && along < 0.93f && off < 0.42f)) colour = new Color32(52, 60, 78, 255);
            return true;
        }

        static Color At(byte[] rgba, int width, int height, float x, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            Color One(int px, int py)
            {
                int i = (Mathf.Clamp(py, 0, height - 1) * width + Mathf.Clamp(px, 0, width - 1)) * 4;
                return new Color(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
            }
            return Color.LerpUnclamped(Color.LerpUnclamped(One(x0, y0), One(x0 + 1, y0), fx), Color.LerpUnclamped(One(x0, y0 + 1), One(x0 + 1, y0 + 1), fx), fy);
        }
    }
}

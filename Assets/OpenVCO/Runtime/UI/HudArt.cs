using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>Small HUD pictures: the chat channel icons (draw.ini Other_00000865_* in part001) and a generated
    /// heading arrow for the minimap.</summary>
    public static class HudArt
    {
        static Sprite _arrow;

        /// <summary>Channel icon by interface_main.ini [chat] index (0 normal, 1 private, 2 public, 3 team, 4 city,
        /// 5 guild, 6 guild notice, 7 dept, 8 dept notice, 9 GM, 10 system).</summary>
        public static Sprite ChatIcon(int index)
        {
            var s = VcoUi.Sprites;
            switch (index)
            {
                case 1: return s.Draw("Other_00000865_Other_00000480");
                case 2: return s.Draw("Other_00000865_Other_00000482");
                case 3: return s.Draw("Other_00000865_IDName00006520");
                case 4: return s.Draw("Other_00000865_Other_00000872");
                case 5: return s.Draw("Other_00000865_Other_00000871");
                case 6: return s.Draw("Other_00000865_Other_00000870");
                case 7: return s.Draw("Other_00000865_Other_00000869");
                case 8: return s.Draw("Other_00000865_Other_00000494");
                case 9: case 10: return s.Draw("Other_00000865_Other_00000873");
                default: return s.Draw("Other_00000865_Other_00000234");
            }
        }

        static Sprite _plantDot, _resourceDot;

        /// <summary>The dot of a plant or of ore, stone and timber on the maps (GatherDots); null for anything else.</summary>
        public static Sprite GatherDot(GatherDots.Kind kind)
        {
            if (kind == GatherDots.Kind.None) return null;
            if (kind == GatherDots.Kind.Plant) return _plantDot != null ? _plantDot : (_plantDot = Dot(kind));
            return _resourceDot != null ? _resourceDot : (_resourceDot = Dot(kind));
        }

        static Sprite Dot(GatherDots.Kind kind)
        {
            const int n = GatherDots.Pixels;
            // small on a small screen: mip maps keep the rim even
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "vco-gather-" + kind, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var (r, g, b, a) = GatherDots.Pixel(kind, x, y);
                    px[y * n + x] = new Color32(r, g, b, a);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Upward-pointing filled triangle (tinted green for the player on the minimap).</summary>
        public static Sprite Arrow
        {
            get
            {
                if (_arrow != null) return _arrow;
                const int w = 22, h = 28;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "vco-arrow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float t = y / (float)(h - 1);             // 0 bottom .. 1 tip
                    float half = (1f - t) * (w / 2f);
                    float notch = y < h * 0.25f ? (h * 0.25f - y) * 0.9f : 0f; // swallow-tail
                    float dx = Mathf.Abs(x + 0.5f - w / 2f);
                    bool inside = dx <= half && dx >= notch * 0.6f - 0.01f || dx <= half && notch == 0f;
                    byte a = inside ? (byte)255 : (byte)0;
                    bool edge = inside && (dx > half - 1.5f);
                    px[y * w + x] = edge ? new Color32(30, 90, 20, a) : new Color32(255, 255, 255, a);
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _arrow = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
                return _arrow;
            }
        }
    }
}

using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 2007 palette (navy panels, bronze/gold edges, parchment-gold text) and the procedural sprites drawn in it.
    /// They stand in for interface textures this install does not ship (pirateUI*, nfront*, ndljm*) and frame the windows
    /// whose background the original painted in code. Nothing here is copied from the client: every pixel is generated.
    /// </summary>
    public static class UiStyle
    {
        public static readonly Color32 Gold = new Color32(255, 210, 110, 255);
        /// <summary>Behind a ship in a window: a calm grey blue on which black, white and red hulls and pale sails all stand out.</summary>
        public static readonly Color32 ShipGround = new Color32(66, 88, 102, 255);
        public static readonly Color32 Text = new Color32(236, 224, 196, 255);
        public static readonly Color32 TextDim = new Color32(160, 150, 128, 255);
        /// <summary>interface_main.ini [Role] RoleAttrib.caption_color / value_color.</summary>
        public static readonly Color32 Caption = new Color32(178, 173, 138, 255);
        public static readonly Color32 Value = new Color32(223, 185, 67, 255);
        public static readonly Color32 Fill = new Color32(22, 22, 36, 238);
        public static readonly Color32 FillDark = new Color32(8, 8, 16, 235);
        public static readonly Color32 Edge = new Color32(184, 134, 52, 255);
        public static readonly Color32 EdgeLight = new Color32(236, 196, 110, 255);
        public static readonly Color32 EdgeDark = new Color32(40, 26, 10, 255);
        public static readonly Color32 RowHover = new Color32(255, 214, 120, 48);
        public static readonly Color32 RowSelected = new Color32(255, 200, 90, 90);
        public static readonly Color Hp = new Color(0.80f, 0.14f, 0.10f);
        public static readonly Color Sp = new Color(0.16f, 0.40f, 0.88f);
        public static readonly Color Stamina = new Color(0.25f, 0.70f, 0.25f);
        public static readonly Color Exp = new Color(0.86f, 0.70f, 0.20f);

        static Font _font;
        static Sprite _frame, _slot, _close, _circle, _white, _title, _track, _arrowL, _arrowR, _round, _destination;

        /// <summary>Tahoma: the audit screenshots of the English 1.21 client show a proportional Tahoma-like face for Latin text
        /// (fonts.ini window_fontname names SimSun, whose half-width Latin glyphs ran captions and chat tabs into each other);
        /// SimSun stays the fallback for Chinese glyphs.</summary>
        public static Font Font
        {
            get
            {
                if (_font != null) return _font;
                try { _font = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "SimSun", "NSimSun", "Microsoft YaHei", "Arial" }, 12); }
                catch (System.Exception) { _font = null; }
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        static Sprite _cellHover;
        /// <summary>The cell under the pointer: a thin gold rim over a faint warm tint, so the picture and the empty well stay
        /// visible. The old flat fill at 19 % drew an opaque-looking beige block in linear colour space, which a player took for
        /// an article (Soldier96 ITEM-06).</summary>
        public static Sprite CellHover => _cellHover != null ? _cellHover : (_cellHover = Make("vco-cell-hover", 34, 34, 4, (x, y, w, h) =>
        {
            int edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
            return edge == 0 ? new Color32(255, 214, 120, 190) : edge == 1 ? new Color32(255, 214, 120, 60) : new Color32(255, 214, 120, 5);
        }));

        static Sprite _paper;
        public static Sprite JournalPaper => _paper != null ? _paper : (_paper = Make("journal-paper", 418, 385, 0,
            (x, y, w, h) =>
            {
                int seed = unchecked((x * 19349663 ^ y * 73856093) * 83492791);
                float edge = Mathf.Min(Mathf.Min(x, w - x), Mathf.Min(y, h - y));
                int tone = (seed >> 28) - (int)(28f * Mathf.Exp(-edge * .08f)) - (int)(7f * Mathf.PerlinNoise(x * .034f, y * .034f));
                return new Color32((byte)(231 + tone), (byte)(207 + tone), (byte)(161 + tone), 255);
            }));

        public static Sprite White => _white != null ? _white : (_white = Make("vco-white", 4, 4, 0, (x, y, w, h) => new Color32(255, 255, 255, 255)));

        /// <summary>Window frame: dark rim, bevelled bronze edge, navy body with a faint vertical gradient (9-sliced).</summary>
        public static Sprite Frame => _frame != null ? _frame : (_frame = Make("vco-frame", 48, 48, 10, FramePixel));

        /// <summary>Item / skill cell like the bag grid's: black well with a thin bronze rim (9-sliced).</summary>
        public static Sprite Slot => _slot != null ? _slot : (_slot = Make("vco-slot", 36, 36, 4, SlotPixel));

        /// <summary>Title band: plum-to-navy gradient with a gold underline (9-sliced).</summary>
        public static Sprite TitleBar => _title != null ? _title : (_title = Make("vco-title", 16, 20, 4, TitlePixel));

        /// <summary>Close button: bronze-rimmed square with a gold cross (stands in for pirateUI1 CloseButton_*).</summary>
        public static Sprite Close => _close != null ? _close : (_close = Make("vco-close", 22, 21, 0, ClosePixel));

        /// <summary>Anti-aliased disc (minimap mask, round markers).</summary>
        public static Sprite Circle => _circle != null ? _circle : (_circle = Make("vco-circle", 128, 128, 0, CirclePixel));

        public static Sprite Destination => _destination != null ? _destination : (_destination = Make("map-destination", 29, 29, 0, DestinationPixel));

        // Open centre and dark keyline keep the goal legible over both streets and water.
        static Color32 DestinationPixel(int x, int y, int w, int h)
        {
            float dx = Mathf.Abs(x - w / 2), dy = Mathf.Abs(y - h / 2);
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float stroke = Mathf.Min(Mathf.Abs(r - 8.5f), r - 0.75f);
            if (Mathf.Max(dx, dy) >= 6) stroke = Mathf.Min(stroke, Mathf.Min(dx, dy));
            if (stroke <= 1f) return new Color32(255, 225, 77, 255);
            return new Color32(49, 21, 4, (byte)(255 * Mathf.Clamp01(2.6f - stroke)));
        }

        /// <summary>Thin scroll track / bar background (9-sliced).</summary>
        public static Sprite Track => _track != null ? _track : (_track = Make("vco-track", 12, 12, 3, TrackPixel));

        /// <summary>Rounded button face (9-sliced) for code-built buttons wider than the original 65 px button.</summary>
        public static Sprite Round => _round != null ? _round : (_round = Make("vco-round", 24, 22, 6, RoundPixel));

        public static Sprite ArrowLeft => _arrowL != null ? _arrowL : (_arrowL = Make("vco-arrow-l", 16, 16, 0, (x, y, w, h) => ArrowPixel(x, y, w, h, true)));
        public static Sprite ArrowRight => _arrowR != null ? _arrowR : (_arrowR = Make("vco-arrow-r", 16, 16, 0, (x, y, w, h) => ArrowPixel(x, y, w, h, false)));

        delegate Color32 Pixel(int x, int y, int w, int h);

        static Sprite Make(string name, int w, int h, int border, Pixel pixel)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            // y = 0 is the top row in the pixel functions; Unity rows go bottom-up.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[(h - 1 - y) * w + x] = pixel(x, y, w, h);
            t.SetPixels32(px);
            t.Apply(false, true);
            var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0, 1), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            s.name = name;
            return s;
        }

        static int EdgeDistance(int x, int y, int w, int h) => Mathf.Min(Mathf.Min(x, y), Mathf.Min(w - 1 - x, h - 1 - y));

        static Color32 Lerp(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);

        static Color32 FramePixel(int x, int y, int w, int h)
        {
            int d = EdgeDistance(x, y, w, h);
            if (d == 0) return EdgeDark;
            if (d <= 3)
            {
                var c = (x + y < w) ? EdgeLight : Edge; // light from the top-left
                return d == 2 ? Lerp(c, Edge, 0.5f) : c;
            }
            if (d == 4) return EdgeDark;
            float g = (float)y / h;
            return Lerp(new Color32(30, 30, 50, 240), new Color32(14, 14, 26, 244), g);
        }

        static Color32 SlotPixel(int x, int y, int w, int h)
        {
            int d = EdgeDistance(x, y, w, h);
            if (d == 0) return new Color32(132, 96, 42, 255);
            if (d == 1) return new Color32(36, 26, 14, 255);
            return FillDark;
        }

        static Color32 TitlePixel(int x, int y, int w, int h)
        {
            if (y >= h - 2) return y == h - 1 ? EdgeDark : Edge;
            return Lerp(new Color32(52, 30, 58, 250), new Color32(16, 14, 34, 250), (float)y / h);
        }

        static Color32 ClosePixel(int x, int y, int w, int h)
        {
            int d = EdgeDistance(x, y, w, h);
            if (d == 0) return EdgeDark;
            if (d == 1) return Edge;
            int cx = x - 4, cy = y - 4, n = w - 9;
            if (cx >= 0 && cy >= 0 && cx <= n && cy <= n && (Mathf.Abs(cx - cy) <= 1 || Mathf.Abs(cx + cy - n) <= 1)) return Gold;
            return Lerp(new Color32(92, 30, 20, 255), new Color32(48, 14, 10, 255), (float)y / h);
        }

        static Color32 CirclePixel(int x, int y, int w, int h)
        {
            float r = w * 0.5f, dx = x + 0.5f - r, dy = y + 0.5f - r;
            float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
            return new Color32(255, 255, 255, (byte)(a * 255));
        }

        static Color32 TrackPixel(int x, int y, int w, int h)
        {
            int d = EdgeDistance(x, y, w, h);
            if (d == 0) return new Color32(90, 70, 40, 255);
            return new Color32(6, 6, 12, 230);
        }

        static Color32 RoundPixel(int x, int y, int w, int h)
        {
            int d = EdgeDistance(x, y, w, h);
            bool corner = (x < 2 || x > w - 3) && (y < 2 || y > h - 3);
            if (corner) return new Color32(0, 0, 0, 0);
            if (d == 0) return EdgeDark;
            if (d == 1) return y < h / 2 ? EdgeLight : Edge;
            return Lerp(new Color32(70, 46, 22, 250), new Color32(30, 18, 8, 250), (float)y / h);
        }

        static Color32 ArrowPixel(int x, int y, int w, int h, bool left)
        {
            int ax = left ? w - 1 - x : x;
            int cy = Mathf.Abs(y * 2 + 1 - h) / 2;
            return ax >= 3 && ax <= w - 4 && cy <= (ax - 3) * 0.7f ? Gold : new Color32(0, 0, 0, 0);
        }
    }
}

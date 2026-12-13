using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Text in one of the client's bitmap fonts (resource/ini/fonts.ini, e.g. [INTERFACE]: Texture fonts\interface normal
    /// font rus.tga, char_X = left,top,width,height, Spacebar, Symbol_interval, Shadow_offsetx/y). The 0.70 minimap draws the
    /// player coordinates with the INTERFACE font (UILogic_Main dlgMap, "%4.1f"). Glyph pictures are cut from the user's
    /// install at runtime; a character the font lacks is skipped.
    /// </summary>
    public sealed class VcoBitmapText : MonoBehaviour
    {
        sealed class Font
        {
            public Texture2D Texture;
            public readonly Dictionary<char, Sprite> Glyphs = new Dictionary<char, Sprite>();
            public int Space = 8, Interval = 1, ShadowX, ShadowY;
            public bool Shadow;
        }

        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        Font _font;
        string _text = "";
        readonly List<Image> _glyphs = new List<Image>();
        readonly List<Image> _shadows = new List<Image>();
        public Color ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        Color _color = Color.white;

        /// <summary>Width of the laid-out text in pixels.</summary>
        public float Width { get; private set; }

        /// <summary>Glyph tint (the INTERFACE glyphs are cream with a baked black rim, tinted by the text colour as the
        /// original's floating combat text); its alpha also fades the shadow.</summary>
        public Color Color
        {
            get => _color;
            set
            {
                _color = value;
                foreach (var g in _glyphs) g.color = value;
                var sc = ShadowColor; sc.a *= value.a;
                foreach (var s in _shadows) s.color = sc;
            }
        }

        /// <summary>A bitmap text whose top-left corner sits at (x, y) in the parent; null when the install has no such font.</summary>
        public static VcoBitmapText Create(Transform parent, string name, float x, float y, string fontSection = "INTERFACE")
        {
            var font = Load(fontSection);
            if (font == null) return null;
            var rt = UiKit.Node(parent, name, x, y, 1, 1);
            var t = rt.gameObject.AddComponent<VcoBitmapText>();
            t._font = font;
            return t;
        }

        public string Text
        {
            get => _text;
            set
            {
                value = value ?? "";
                if (value == _text) return;
                _text = value;
                Layout();
            }
        }

        void Layout()
        {
            float x = 0f;
            int used = 0;
            var shadowRoot = transform;
            foreach (char ch in _text)
            {
                if (ch == ' ') { x += _font.Space; continue; }
                if (!_font.Glyphs.TryGetValue(ch, out var sprite)) continue;
                float w = sprite.rect.width, h = sprite.rect.height;
                var shadow = ShadowColor; shadow.a *= _color.a;
                if (_font.Shadow) Place(_shadows, used, sprite, x + _font.ShadowX, _font.ShadowY, w, h, shadow, "shadow");
                Place(_glyphs, used, sprite, x, 0f, w, h, _color, "glyph");
                used++;
                x += w + _font.Interval;
            }
            Width = Mathf.Max(0f, x - _font.Interval);
            for (int i = used; i < _glyphs.Count; i++) _glyphs[i].gameObject.SetActive(false);
            for (int i = used; i < _shadows.Count; i++) _shadows[i].gameObject.SetActive(false);
            // shadows first, glyphs over them
            foreach (var s in _shadows) s.transform.SetAsFirstSibling();
        }

        void Place(List<Image> pool, int index, Sprite sprite, float x, float y, float w, float h, Color color, string name)
        {
            while (pool.Count <= index) pool.Add(UiKit.Image(transform, name, 0, 0, 1, 1, null));
            var img = pool[index];
            img.gameObject.SetActive(true);
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static Font Load(string section)
        {
            if (Fonts.TryGetValue(section, out var cached)) return cached;
            Font font = null;
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find("ini/fonts.ini");
                var s = path != null ? IniFile.Load(path).GetSection(section) : null;
                string texName = s?.Get("Texture");
                var sheet = !string.IsNullOrEmpty(texName) ? VcoUi.Sprites.File("TEXTURES/" + texName.Replace('\\', '/')) : null;
                if (sheet != null)
                {
                    var tex = sheet.texture;
                    font = new Font
                    {
                        Texture = tex,
                        Space = s.GetInt("Spacebar", 8),
                        Interval = s.GetInt("Symbol_interval", 1),
                        Shadow = s.HasFlag("Shadow"),
                        ShadowX = s.GetInt("Shadow_offsetx", 2),
                        ShadowY = s.GetInt("Shadow_offsety", 2),
                    };
                    foreach (var e in s.Entries)
                    {
                        if (e.Value == null || !e.Key.StartsWith("char_")) continue;
                        string k = e.Key.Substring(5);
                        char ch;
                        if (k == "equ") ch = '=';
                        else if (k.Length == 1) ch = k[0];
                        else if (k.Length == 2 && k[1] == '_') ch = k[0]; // lower case letters are char_a_
                        else continue;
                        var p = e.Value.Split(',');
                        if (p.Length < 4 || !int.TryParse(p[0].Trim(), out int l) || !int.TryParse(p[1].Trim(), out int t)
                            || !int.TryParse(p[2].Trim(), out int w) || !int.TryParse(p[3].Trim(), out int h)) continue;
                        if (w <= 0 || h <= 0 || l + w > tex.width || t + h > tex.height) continue;
                        if (font.Glyphs.ContainsKey(ch)) continue;
                        var sp = Sprite.Create(tex, new Rect(l, tex.height - t - h, w, h), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                        sp.name = section + " " + ch;
                        font.Glyphs[ch] = sp;
                    }
                    if (font.Glyphs.Count == 0) font = null;
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[OpenVCO.UI] bitmap font " + section + ": " + ex.Message); font = null; }
            Fonts[section] = font;
            return font;
        }
    }
}

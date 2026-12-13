using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The "Voyage Century Online: Reborn" logo as a UI image, drawn crisply at any screen size: the 1729x873 source is
    /// area-averaged (alpha-weighted, so the transparent surround leaves no dark fringe) to the exact on-screen pixel size
    /// whenever that changes, and the image snapped to whole pixels. Larger than the source, the source itself is drawn.
    /// </summary>
    public sealed class BrandLogo : MonoBehaviour
    {
        static Texture2D _source;
        static Color32[] _pixels;

        Image _img;
        Vector2 _origin;
        Vector2Int _built;
        Texture2D _tex;
        Sprite _sprite;

        public static Texture2D Source => _source != null ? _source : (_source = Resources.Load<Texture2D>(Branding.LogoResource));

        /// <summary>The logo at x,y (1024x768 reference units, top-left), <paramref name="height"/> tall, aspect kept;
        /// null when the texture is missing.</summary>
        public static Image Create(Transform parent, string name, float x, float y, float height)
        {
            var src = Source;
            if (src == null) return null;
            float w = height * src.width / src.height;
            var img = UiKit.Image(parent, name, x, y, w, height, null);
            img.enabled = false;
            img.gameObject.AddComponent<BrandLogo>();
            return img;
        }

        /// <summary>The logo filling the anchor rectangle min..max of <paramref name="parent"/> (fractions; give it the
        /// logo's aspect), e.g. pinned to a spot on a picture that is scaled to the screen.</summary>
        public static Image CreateAnchored(RectTransform parent, string name, Vector2 min, Vector2 max)
        {
            if (Source == null) return null;
            var img = UiKit.Image(parent, name, 0, 0, 1, 1, null);
            var rt = img.rectTransform;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            img.enabled = false;
            img.gameObject.AddComponent<BrandLogo>();
            return img;
        }

        void Awake()
        {
            _img = GetComponent<Image>();
            _origin = ((RectTransform)transform).anchoredPosition;
        }

        void LateUpdate()
        {
            var canvas = _img != null ? _img.canvas : null;
            if (canvas == null) return;
            float s = canvas.rootCanvas.scaleFactor;
            if (s <= 0f) return;
            var rt = (RectTransform)transform;
            var size = new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(rt.rect.width * s)), Mathf.Max(1, Mathf.RoundToInt(rt.rect.height * s)));
            if (size == _built) return;
            _built = size;
            // whole screen pixels: no half-texel blur from a fractional position
            rt.anchoredPosition = new Vector2(Mathf.Round(_origin.x * s) / s, Mathf.Round(_origin.y * s) / s);
            Rebuild(size);
            _img.enabled = true;
        }

        void Rebuild(Vector2Int size)
        {
            var src = Source;
            if (_sprite != null) Destroy(_sprite);
            if (size.x >= src.width || !src.isReadable)
            {
                _sprite = Sprite.Create(src, new Rect(0, 0, src.width, src.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            else
            {
                _pixels ??= src.GetPixels32();
                var dst = Downsample(_pixels, src.width, src.height, size.x, size.y);
                if (_tex == null) _tex = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false) { name = "reborn logo", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                else _tex.Reinitialize(size.x, size.y);
                _tex.SetPixels32(dst);
                _tex.Apply(false, false);
                _sprite = Sprite.Create(_tex, new Rect(0, 0, size.x, size.y), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            _img.sprite = _sprite;
            _img.type = Image.Type.Simple;
            _img.preserveAspect = true;
        }

        void OnDestroy()
        {
            if (_sprite != null) Destroy(_sprite);
            if (_tex != null) Destroy(_tex);
        }

        /// <summary>Box filter over the exact source area of each target pixel, on premultiplied colour (rows bottom-up,
        /// as GetPixels32).</summary>
        static Color32[] Downsample(Color32[] src, int sw, int sh, int dw, int dh)
        {
            // horizontal pass: sw x sh -> dw x sh, premultiplied RGBA
            var tmp = new float[dw * sh * 4];
            float fx = (float)sw / dw;
            for (int x = 0; x < dw; x++)
            {
                float x0 = x * fx, x1 = x0 + fx;
                int i0 = (int)x0, i1 = Mathf.Min(sw - 1, Mathf.CeilToInt(x1) - 1);
                for (int y = 0; y < sh; y++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    int row = y * sw;
                    for (int i = i0; i <= i1; i++)
                    {
                        float w = Mathf.Min(x1, i + 1) - Mathf.Max(x0, i);
                        if (w <= 0f) continue;
                        var c = src[row + i];
                        float ca = c.a * w;
                        r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                    }
                    int o = (y * dw + x) * 4;
                    tmp[o] = r; tmp[o + 1] = g; tmp[o + 2] = b; tmp[o + 3] = a;
                }
            }
            // vertical pass: dw x sh -> dw x dh, then un-premultiply
            var dst = new Color32[dw * dh];
            float fy = (float)sh / dh, area = fx * fy;
            for (int y = 0; y < dh; y++)
            {
                float y0 = y * fy, y1 = y0 + fy;
                int j0 = (int)y0, j1 = Mathf.Min(sh - 1, Mathf.CeilToInt(y1) - 1);
                for (int x = 0; x < dw; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = j0; j <= j1; j++)
                    {
                        float w = Mathf.Min(y1, j + 1) - Mathf.Max(y0, j);
                        if (w <= 0f) continue;
                        int o = (j * dw + x) * 4;
                        r += tmp[o] * w; g += tmp[o + 1] * w; b += tmp[o + 2] * w; a += tmp[o + 3] * w;
                    }
                    if (a <= 0f) { dst[y * dw + x] = new Color32(0, 0, 0, 0); continue; }
                    dst[y * dw + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(r / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(g / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(b / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(a / area), 0, 255));
                }
            }
            return dst;
        }
    }
}

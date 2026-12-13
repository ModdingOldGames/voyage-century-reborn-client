using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original hover tip ("suspend" box, wn_3dwnd C3DSuspend). Box from ini/window/suspend/view/SuspendView.ini [public]
    /// (0.70: width 180, BackColor 200,25,25,25, BackLineColor 255,97,78,43, WidthOffset 4, HeightOffset 7, yoffset 3): a fixed
    /// width dark translucent box with a 1 px brown rim, 12 px text at a 15 px line pitch (font height + yoffset), 7 px above
    /// the first and below the last line, 4 px at the sides. Lines are left-aligned unless centred one by one (Suspend.ini
    /// "n.Center"); a line starting with <see cref="Center"/> or <see cref="Left"/> sets its alignment, and the marker
    /// of the first line becomes the default of the lines without one (unmarked tips are centred, as the HUD tips are).
    /// Default text colour 0xFFFFFBE7 (wn_3dwnd). Item tips hang under the slot, centred on it (1.21 audit: shop and bag
    /// cells); other tips sit to the right of the control, tops aligned, flipped / clamped to stay on screen.
    /// </summary>
    public sealed class UiTooltip : MonoBehaviour
    {
        public const int BoxWidth = 180, PadX = 4, PadY = 7, FontSize = 12, LinePitch = 15;
        public static readonly Color32 Back = new Color32(25, 25, 25, 200), Rim = new Color32(97, 78, 43, 255), TextColor = new Color32(255, 251, 231, 255);
        /// <summary>Line alignment markers (first character of a line).</summary>
        public const string Center = "\u0002", Left = "\u0004";

        static UiTooltip _instance;
        RectTransform _box;
        readonly List<Text> _rows = new List<Text>();
        RectTransform _anchor;
        bool _below;
        Vector2 _mouseAnchor;
        string _shown;
        int _quotes = -1;
        static Sprite _skin;

        /// <summary>Suspend.ini colours: 4292852035 gold (titles, names), 4278908932 green (keys, values), 4294967040 yellow.</summary>
        public static readonly string Yellow = "#dfb943", Green = "#0af804", Orange = "#f0a050", Bright = "#ffff00";

        /// <summary>HUD caption with its shortcut, e.g. Caption("Interaction", "Ctrl+X").</summary>
        public static string Caption(string title, string key) =>
            "<color=" + Yellow + ">" + title + "</color>" + (string.IsNullOrEmpty(key) ? "" : " <color=" + Yellow + ">(Shortcut Key </color><color=" + Green + ">" + key + "</color><color=" + Yellow + ">)</color>");

        public static void Show(string text) => Show(text, null, false);

        public static void Show(string text, RectTransform anchor) => Show(text, anchor, false);

        /// <summary>Shows a tip; <paramref name="below"/> hangs it under the anchor, centred (item cells).</summary>
        public static void Show(string text, RectTransform anchor, bool below)
        {
            var t = Ensure();
            if (t == null || string.IsNullOrEmpty(text)) return;
            t._anchor = anchor;
            t._below = below;
            var mouse = Mouse.current;
            t._mouseAnchor = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            t._box.gameObject.SetActive(true);
            if (text != t._shown) t.Fill(text);
            t.Place();
        }

        public static void Hide()
        {
            if (_instance != null && _instance._box != null) _instance._box.gameObject.SetActive(false);
        }

        /// <summary>Shows the tip while the pointer is over the control.</summary>
        public static void Attach(Component control, Func<string> text)
        {
            if (control == null) return;
            var g = control.GetComponent<Graphic>();
            if (g != null) g.raycastTarget = true;
            var trig = control.gameObject.GetComponent<TooltipTrigger>() ?? control.gameObject.AddComponent<TooltipTrigger>();
            trig.Text = text;
        }

        public static void Attach(Component control, string text) => Attach(control, () => text);

        /// <summary>Adds a tip only when the control has none yet (truncated captions show their full text).</summary>
        public static void AttachIfNone(Component control, Func<string> text)
        {
            if (control == null || control.GetComponent<TooltipTrigger>() != null) return;
            Attach(control, text);
        }

        static Sprite Skin
        {
            get
            {
                if (_skin != null) return _skin;
                const int n = 8;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "vco-suspend", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = x == 0 || y == 0 || x == n - 1 || y == n - 1 ? Rim : Back;
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _skin = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(1, 1, 1, 1));
                return _skin;
            }
        }

        static UiTooltip Ensure()
        {
            if (_instance != null) return _instance;
            if (VcoUi.Canvas == null) return null;
            var go = new GameObject("VcoTooltip", typeof(RectTransform));
            go.transform.SetParent(VcoUi.Canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var canvas = go.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 900;
            _instance = go.AddComponent<UiTooltip>();
            var box = UiKit.Node(rt, "box", 0, 0, BoxWidth, 40);
            var img = UiKit.Paint(box.gameObject, Skin, Color.white);
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            _instance._box = box;
            box.gameObject.SetActive(false);
            return _instance;
        }

        Text Row(int i)
        {
            while (_rows.Count <= i)
            {
                var go = new GameObject("line" + _rows.Count, typeof(RectTransform));
                go.transform.SetParent(_box, false);
                var t = UiKit.Text(go, "", FontSize, TextColor, TextAnchor.UpperLeft, true);
                t.raycastTarget = false;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                // the suspend box draws its text flat (no drop shadow)
                foreach (var fx in go.GetComponents<Shadow>()) Destroy(fx);
                var r = (RectTransform)go.transform;
                r.anchorMin = r.anchorMax = new Vector2(0, 1);
                r.pivot = new Vector2(0, 1);
                _rows.Add(t);
            }
            return _rows[i];
        }

        void Fill(string text)
        {
            _shown = text;
            // item tips carry a marker line for the market price (MarketQuotes), expanded here and redrawn when quotes arrive
            _quotes = MarketQuotes.Version;
            string[] lines = MarketQuotes.Expand(text).Replace("\r", "").Split('\n');
            bool defCenter = !(lines.Length > 0 && lines[0].StartsWith(Left, StringComparison.Ordinal));
            float inner = BoxWidth - 2 * PadX, y = PadY;
            int used = 0;
            foreach (string raw in lines)
            {
                string line = raw;
                bool center = defCenter;
                if (line.StartsWith(Center, StringComparison.Ordinal)) { center = true; line = line.Substring(1); }
                else if (line.StartsWith(Left, StringComparison.Ordinal)) { center = false; line = line.Substring(1); }
                var t = Row(used++);
                t.gameObject.SetActive(true);
                t.text = line;
                t.alignment = center ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
                // line count of the wrapped line at the box's inner width; every line takes one 15 px pitch
                var settings = t.GetGenerationSettings(new Vector2(inner, 0));
                settings.generateOutOfBounds = true;
                var gen = t.cachedTextGeneratorForLayout;
                gen.Populate(line.Length == 0 ? " " : line, settings);
                int count = Mathf.Max(1, gen.lineCount);
                float natural = count > 1 ? (gen.lines[1].topY - gen.lines[0].topY) : LinePitch;
                t.lineSpacing = count > 1 && Mathf.Abs(natural) > 0.01f ? LinePitch / Mathf.Abs(natural) * t.lineSpacing : t.lineSpacing;
                var r = t.rectTransform;
                r.sizeDelta = new Vector2(inner, count * LinePitch);
                r.anchoredPosition = new Vector2(PadX, -y);
                y += count * LinePitch;
            }
            for (int i = used; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);
            _box.sizeDelta = new Vector2(BoxWidth, Mathf.Round(y + PadY));
        }

        void LateUpdate()
        {
            transform.SetAsLastSibling();
            MarketQuotes.Pump();
            if (_box == null || !_box.gameObject.activeSelf) return;
            if (_quotes != MarketQuotes.Version && _shown != null && _shown.IndexOf(MarketQuotes.Marker) >= 0) Fill(_shown);
            if (_anchor != null && !_anchor.gameObject.activeInHierarchy) { Hide(); return; }
            Place();
        }

        void Place()
        {
            var root = (RectTransform)transform;
            var size = root.rect.size;
            var box = _box.sizeDelta;
            Rect r;
            if (_anchor != null)
            {
                var corners = new Vector3[4];
                _anchor.GetWorldCorners(corners);
                Vector2 a = root.InverseTransformPoint(corners[0]), b = root.InverseTransformPoint(corners[2]);
                // local space of the stretched root has its origin at the centre
                a += size * 0.5f; b += size * 0.5f;
                r = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            }
            else
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, _mouseAnchor, null, out var local);
                local += size * 0.5f;
                r = new Rect(local.x, local.y - 20, 16, 20);
            }
            // bottom-left origin coordinates
            float x, yTop;
            if (_below)
            {
                x = r.center.x - box.x * 0.5f;
                yTop = r.yMin;
                if (yTop - box.y < 0) yTop = r.yMax + box.y;
            }
            else
            {
                x = r.xMax - 1;
                if (x + box.x > size.x) x = r.xMin - box.x + 1;
                yTop = r.yMax + 2;
            }
            x = Mathf.Clamp(x, 0, Mathf.Max(0, size.x - box.x));
            yTop = Mathf.Clamp(yTop, Mathf.Min(box.y, size.y), size.y);
            _box.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(-(size.y - yTop)));
        }

        sealed class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Func<string> Text;
            public void OnPointerEnter(PointerEventData e)
            {
                string s = null;
                try { s = Text?.Invoke(); } catch (Exception) { }
                if (!string.IsNullOrEmpty(s)) Show(s, (RectTransform)transform);
            }
            public void OnPointerExit(PointerEventData e) => Hide();
            void OnDisable() => Hide();
        }
    }
}

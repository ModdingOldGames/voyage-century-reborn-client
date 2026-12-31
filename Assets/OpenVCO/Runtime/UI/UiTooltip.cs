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
    /// the first and below the last line, 4 px at the sides. The box is read from the install's SuspendView.ini at run
    /// time (constants below are the 0.70 values, used when the file is missing); its alpha is corrected for this linear
    /// project the way the original's D3D8 gamma-space blend shows it (1 - (1 - a)^2.2: 200 -&gt; ~246), else the box looks
    /// half see-through over bright scenes and windows. A tip taller than the screen widens (fewer wrapped lines) until it
    /// fits. Lines are left-aligned unless centred one by one (Suspend.ini
    /// "n.Center"); a line starting with <see cref="Center"/> or <see cref="Left"/> sets its alignment, and the marker
    /// of the first line becomes the default of the lines without one (unmarked tips are centred, as the HUD tips are).
    /// Default text colour 0xFFFFFBE7 (wn_3dwnd). Item tips hang under the slot, centred on it (1.21 audit: shop and bag
    /// cells); other tips sit to the right of the control, tops aligned, flipped / clamped to stay on screen.
    /// </summary>
    public sealed class UiTooltip : MonoBehaviour
    {
        public const int FontSize = 12;
        public static int BoxWidth = 180, PadX = 4, PadY = 7, LinePitch = 15;
        public static Color32 Back = new Color32(25, 25, 25, 200), Rim = new Color32(97, 78, 43, 255);
        public static readonly Color32 TextColor = new Color32(255, 251, 231, 255);
        /// <summary>Gap kept between a tip and the screen edge.</summary>
        const float Margin = 2f;
        /// <summary>Line alignment markers (first character of a line).</summary>
        public const string Center = "\u0002", Left = "\u0004";

        static UiTooltip _instance;
        RectTransform _box;
        readonly List<Text> _rows = new List<Text>();
        RectTransform _anchor;
        bool _below;
        Vector2 _mouseAnchor;
        string _shown;
        int _quotes = -1, _unlocks = -1;
        /// <summary>The picture before a large state line (SlotUnlocks: check mark or cross).</summary>
        Image _symbol;
        const int StateFontSize = 16, StatePitch = 20;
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

        // translated as a whole: the tip draws line by line, and the tables hold these explanations in one piece
        public static void Attach(Component control, string text) => Attach(control, () => Core.Loc.Tr(text));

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
                LoadView();
                const int n = 8;
                // gamma-space blend of the original (see summary); the rim is opaque
                var back = Back;
                back.a = (byte)Mathf.RoundToInt(255f * (1f - Mathf.Pow(1f - back.a / 255f, 2.2f)));
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "vco-suspend", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = x == 0 || y == 0 || x == n - 1 || y == n - 1 ? Rim : back;
                tex.SetPixels32(px);
                tex.Apply(false, true);
                _skin = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(1, 1, 1, 1));
                return _skin;
            }
        }

        /// <summary>ini/window/suspend/view/SuspendView.ini [public]: width, BackColor / BackLineColor (a,r,g,b), WidthOffset,
        /// HeightOffset, yoffset (line pitch = 12 px font + yoffset).</summary>
        static void LoadView()
        {
            var ini = World.VcoIni.Load("ini/window/suspend/view/SuspendView.ini");
            var s = ini?.GetSection("public");
            if (s == null) return;
            BoxWidth = Mathf.Clamp(World.VcoIni.I(s, "width", BoxWidth), 100, 600);
            PadX = Mathf.Clamp(World.VcoIni.I(s, "WidthOffset", PadX), 0, 40);
            PadY = Mathf.Clamp(World.VcoIni.I(s, "HeightOffset", PadY), 0, 40);
            LinePitch = Mathf.Clamp(FontSize + World.VcoIni.I(s, "yoffset", LinePitch - FontSize), FontSize, 40);
            Back = Argb(s.Get("BackColor"), Back);
            Rim = Argb(s.Get("BackLineColor"), Rim);
        }

        static Color32 Argb(string v, Color32 fallback)
        {
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            var p = v.Split(',');
            if (p.Length < 4) return fallback;
            var c = new byte[4];
            for (int i = 0; i < 4; i++) if (!byte.TryParse(p[i].Trim(), out c[i])) return fallback;
            return new Color32(c[1], c[2], c[3], c[0]);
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
            var skin = Skin; // reads SuspendView.ini before the box takes its width
            var box = UiKit.Node(rt, "box", 0, 0, BoxWidth, 40);
            var img = UiKit.Paint(box.gameObject, skin, Color.white);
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
            _unlocks = SlotUnlocks.Version;
            string[] lines = TipText.Localize(SlotUnlocks.Expand(MarketQuotes.Expand(text))).Replace("\r", "").Split('\n');
            // a tip taller than the screen (the per-level tables of the special skills) widens until it fits
            float room = ((RectTransform)transform).rect.height - 2 * Margin;
            float maxWidth = Mathf.Max(BoxWidth, ((RectTransform)transform).rect.width - 2 * Margin);
            float width = BoxWidth;
            while (Layout(lines, width) > room && width < maxWidth) width = Mathf.Min(maxWidth, width + BoxWidth / 2f);
            Layout(lines, width);
        }

        /// <summary>Lays the lines out at a box width; returns the box height.</summary>
        float Layout(string[] lines, float width)
        {
            bool defCenter = !(lines.Length > 0 && lines[0].StartsWith(Left, StringComparison.Ordinal));
            float inner = width - 2 * PadX, y = PadY;
            int used = 0;
            if (_symbol != null) _symbol.enabled = false;
            foreach (string raw in lines)
            {
                string line = raw;
                bool center = defCenter;
                // the state of a bag or ship chest: large, with its check mark or cross drawn before it
                bool state = line.Length > 0 && (line[0] == SlotUnlocks.Good || line[0] == SlotUnlocks.Bad);
                float indent = 0, pitch = LinePitch;
                if (state)
                {
                    y += 2;
                    ShowSymbol(line[0] == SlotUnlocks.Good, y);
                    line = line.Substring(1);
                    center = false;
                    indent = StatePitch + 1;
                    pitch = StatePitch;
                }
                if (line.StartsWith(Center, StringComparison.Ordinal)) { center = true; line = line.Substring(1); }
                else if (line.StartsWith(Left, StringComparison.Ordinal)) { center = false; line = line.Substring(1); }
                var t = Row(used++);
                t.gameObject.SetActive(true);
                t.fontSize = state ? StateFontSize : FontSize;
                t.text = line;
                t.alignment = center ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
                // line count of the wrapped line at the box's inner width; every line takes one 15 px pitch
                // (of what the row shows: LocSweep has put the translation into it by now, and that may take a line more)
                line = t.text;
                var settings = t.GetGenerationSettings(new Vector2(inner - indent, 0));
                settings.generateOutOfBounds = true;
                var gen = t.cachedTextGeneratorForLayout;
                gen.Populate(line.Length == 0 ? " " : line, settings);
                int count = Mathf.Max(1, gen.lineCount);
                float natural = count > 1 ? (gen.lines[1].topY - gen.lines[0].topY) : pitch;
                t.lineSpacing = count > 1 && Mathf.Abs(natural) > 0.01f ? pitch / Mathf.Abs(natural) * t.lineSpacing : t.lineSpacing;
                var r = t.rectTransform;
                r.sizeDelta = new Vector2(inner - indent, count * pitch);
                r.anchoredPosition = new Vector2(PadX + indent, -y);
                y += count * pitch;
            }
            for (int i = used; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);
            _box.sizeDelta = new Vector2(width, Mathf.Round(y + PadY));
            return _box.sizeDelta.y;
        }

        void ShowSymbol(bool ok, float y)
        {
            if (_symbol == null)
            {
                _symbol = UiKit.Image(_box, "state", 0, 0, StatePitch - 2, StatePitch - 2, null, Color.white);
                _symbol.raycastTarget = false;
            }
            _symbol.sprite = SlotUnlocks.Symbol(ok);
            _symbol.enabled = true;
            var r = _symbol.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.sizeDelta = new Vector2(StatePitch - 2, StatePitch - 2);
            r.anchoredPosition = new Vector2(PadX, -y);
        }

        void LateUpdate()
        {
            transform.SetAsLastSibling();
            MarketQuotes.Pump();
            if (_box == null || !_box.gameObject.activeSelf) return;
            if (_quotes != MarketQuotes.Version && _shown != null && _shown.IndexOf(MarketQuotes.Marker) >= 0) Fill(_shown);
            if (_unlocks != SlotUnlocks.Version && _shown != null && _shown.IndexOf(SlotUnlocks.Marker) >= 0) Fill(_shown);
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
            // stay on screen: a long tip near the bottom edge moves up, one near the right edge flips / moves left
            x = Mathf.Clamp(x, Margin, Mathf.Max(Margin, size.x - box.x - Margin));
            yTop = Mathf.Clamp(yTop, Mathf.Min(box.y + Margin, size.y), size.y - Margin);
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

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Layout kit of the OpenVCO script windows (Autopilot, Trade routes, Find NPC, Harvest, the Scripts menu): one grid and
    /// the 0.70 art for every control, so these windows read like the original sheets (Control Panel, Fleet, Find NPC).
    /// <list type="bullet">
    /// <item>Frame: the part7 sheet Other_00000251_Other_00000269 (349x511). Other sizes draw it 9-sliced: the rod's end
    /// fittings, the title band (y 24-47) and the bottom band (the last 28 px) keep their pixels, only the plain middle of the
    /// rod and the navy body stretch. The title sits centred in the title band and the close button at its right end, as
    /// in the 0.70 Control Panel; action buttons sit in the bottom band (the Control Panel's "Yes").</item>
    /// <item>Grid: 20 px margins, rows 20 px high on a 22 px pitch, labels left and vertically centred on their control,
    /// controls in a right-hand column of fixed width (<see cref="ControlW"/>), so values line up down the page.</item>
    /// <item>Controls: check box (CheckButton/Default: Other_00000254_Other_00000272_Other_00000234 / _273), spin box (part6
    /// input face and the scroll bar's up / down arrows Other_00000330 / Other_00000256), combo box (dark box, gold rim,
    /// btn_combox arrow) with a drop-down list, tabs (Other_00000254_Other_00000404 / 405), buttons on btn_custom_1 (other
    /// widths 9-sliced from it), lists with the part8 scroll bar (track, arrows, diamond thumb Other_000003311), section
    /// headers in gold over a thin rule. Text is ST12 (VcoFonts); a caption that does not fit ends in ".." and shows the
    /// whole text as a tooltip (FitText).</item>
    /// </list>
    /// Art missing from an install falls back to the generated 2007-palette pieces of <see cref="UiStyle"/>.
    /// </summary>
    public static class ScriptUi
    {
        public const float Margin = 20f, RowH = 20f, Pitch = 22f, ButtonW = 65f, ButtonH = 22f;
        /// <summary>Width of the right-hand control column (spin box with its unit, or combo box).</summary>
        public const float ControlW = 140f;
        /// <summary>The sheet's title band starts at y 24; the first body row sits under its gold rule.</summary>
        public const float TitleY = 24f, BodyTop = 54f;
        /// <summary>Last usable y of the body (above the bottom band).</summary>
        public static float BodyBottom(float h) => h - 34f;
        /// <summary>Top of a button in the sheet's bottom band.</summary>
        public static float BandY(float h) => h - 26f;

        public static readonly Color32 Rule = new Color32(184, 134, 52, 150);
        public static readonly Color32 BoxFill = new Color32(8, 8, 18, 225);
        public static readonly Color32 BoxRim = new Color32(150, 112, 50, 255);
        public static readonly Color32 TitleColour = new Color32(255, 244, 214, 255);
        public static readonly Color32 Running = new Color32(120, 235, 120, 255);

        static VcoUiSprites Art => VcoUi.Sprites;
        static readonly Dictionary<(Sprite, Vector4), Sprite> SlicedCache = new Dictionary<(Sprite, Vector4), Sprite>();

        /// <summary>A copy of an art piece drawn 9-sliced (border: left, bottom, right, top).</summary>
        public static Sprite Slice(Sprite s, Vector4 border)
        {
            if (s == null) return null;
            if (SlicedCache.TryGetValue((s, border), out var c) && c != null) return c;
            c = Sprite.Create(s.texture, s.rect, new Vector2(0, 1), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            c.name = s.name + "-sliced";
            SlicedCache[(s, border)] = c;
            return c;
        }

        static Sprite Draw(string name) => Art != null ? Art.Draw(name) : null;

        static void NoNavigation(Selectable s)
        {
            var nav = s.navigation;
            nav.mode = Navigation.Mode.None;
            s.navigation = nav;
        }

        // ---- frame -------------------------------------------------------------------------------------------------------

        /// <summary>The sheet frame, sliced for sizes other than 349x511.</summary>
        public static Sprite SheetSprite(float w, float h)
        {
            var art = Draw("Other_00000251_Other_00000269");
            if (art == null) return null;
            bool native = Mathf.Abs(art.rect.width - w) < 0.5f && Mathf.Abs(art.rect.height - h) < 0.5f;
            // left 110 (end fitting, knot), right 159 (clip and shackle), top 50 (rod, title band, rule), bottom 30 (band)
            return native ? art : Slice(art, new Vector4(110, 30, 159, 50));
        }

        /// <summary>A sheet window: frame, title in the title band, close button at its right end ("btnClose").</summary>
        public static VcoWindow Sheet(string name, string title, float w, float h, float? x = null, float? y = null)
        {
            var w0 = UiKit.Panel(name, null, w, h, x, y, false, SheetSprite(w, h));
            var t = UiKit.Label(w0.transform, 40, TitleY, w - 80, 23, title ?? "", 14, TitleColour, TextAnchor.MiddleCenter, "lblTitle");
            w0.Add("lblTitle", t.rectTransform);
            var close = CloseButton(w0.transform, w - 32, TitleY + 1, () => w0.RequestClose(), "btnClose");
            w0.Add("btnClose", (RectTransform)close.transform);
            UiTooltip.Attach(close, "Close");
            return w0;
        }

        /// <summary>A sheet drawn inside a window (pop-up pickers): frame, title, close; hidden by its close button.</summary>
        public static RectTransform SubSheet(Transform parent, string name, float x, float y, float w, float h, out Text title)
        {
            var rt = UiKit.Node(parent, name, x, y, w, h);
            UiKit.Paint(rt.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var under = UiKit.Stretch(rt, "underlay", 8, 8, 8, 8);
            UiKit.Paint(under.gameObject, UiStyle.White, new Color(0.05f, 0.05f, 0.09f, 0.92f));
            var bg = UiKit.Stretch(rt, "background");
            var sheet = SheetSprite(w, h);
            UiKit.Paint(bg.gameObject, sheet ?? UiStyle.Frame, Color.white);
            title = UiKit.Label(rt, 40, TitleY, w - 80, 23, "", 14, TitleColour, TextAnchor.MiddleCenter, "lblTitle");
            CloseButton(rt, w - 32, TitleY + 1, () => rt.gameObject.SetActive(false), "btnClose");
            return rt;
        }

        public static Button CloseButton(Transform parent, float x, float y, Action click, string name)
        {
            var b = UiKit.ArtButton(parent, x, y, "BTN_OUT_CLOSEWINDOW", "BTN_INTO_CLOSEWINDOW", "BTN_ENABLE_CLOSEWINDOW", null, "x", click, name);
            if (Draw("BTN_OUT_CLOSEWINDOW") == null)
            {
                var rt = (RectTransform)b.transform;
                rt.sizeDelta = new Vector2(22, 21);
                var img = b.GetComponent<Image>();
                img.sprite = UiStyle.Close;
                img.color = Color.white;
            }
            return b;
        }

        /// <summary>Dark box with a thin gold rim (list wells, combo boxes, the 0.70 list frames).</summary>
        public static Image Box(RectTransform rt, Color? fill = null, bool raycast = false)
        {
            var img = UiKit.Paint(rt.gameObject, UiStyle.White, fill ?? (Color)BoxFill, raycast);
            Rim(rt, BoxRim);
            return img;
        }

        public static void Rim(RectTransform rt, Color colour)
        {
            void Edge(string n, Vector2 min, Vector2 max, Vector2 size, Vector2 pivot)
            {
                var e = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
                e.SetParent(rt, false);
                e.anchorMin = min; e.anchorMax = max; e.pivot = pivot;
                e.sizeDelta = size; e.anchoredPosition = Vector2.zero;
                UiKit.Paint(e.gameObject, UiStyle.White, colour);
            }
            Edge("rim-top", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0.5f, 1));
            Edge("rim-bottom", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(0.5f, 0));
            Edge("rim-left", new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, 0.5f));
            Edge("rim-right", new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0), new Vector2(1, 0.5f));
        }

        // ---- text --------------------------------------------------------------------------------------------------------

        /// <summary>One-line caption, vertically centred in a row; cut with ".." (full text as tooltip) when too long.</summary>
        public static Text Label(Transform parent, float x, float y, float w, string text, Color? colour = null, TextAnchor anchor = TextAnchor.MiddleLeft, string name = "label", float h = RowH)
        {
            var t = UiKit.Label(parent, x, y, w, h, text, 12, colour ?? UiStyle.Text, anchor, name);
            FitText.Apply(t, w);
            return t;
        }

        /// <summary>Wrapped paragraph (hints, details).</summary>
        public static Text Paragraph(Transform parent, float x, float y, float w, float h, string text, Color? colour = null, string name = "text")
        {
            var t = UiKit.Label(parent, x, y, w, h, text, 12, colour ?? UiStyle.Text, TextAnchor.UpperLeft, name, true);
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.supportRichText = true;
            return t;
        }

        /// <summary>Section header: gold caption over a thin gold rule, 20 px.</summary>
        public static Text Header(Transform parent, float x, float y, float w, string text, string name = "hdr")
        {
            var t = UiKit.Label(parent, x, y, w, 18, text, 12, UiStyle.Gold, TextAnchor.MiddleLeft, name);
            UiKit.Image(parent, name + "-rule", x, y + 18, w, 1, UiStyle.White, Rule);
            return t;
        }

        /// <summary>Single-line input on the part6 input face (9-sliced when wider than the art).</summary>
        public static InputField Input(Transform parent, float x, float y, float w, string text = "", int limit = 0, string name = "input")
        {
            var input = UiKit.Input(parent, x, y, w, RowH, text, false, limit, name);
            var face = Draw("Other_00000323_Other_00000252");
            var img = input.GetComponent<Image>();
            if (face != null && img != null && Mathf.Abs(face.rect.width - w) > 0.5f)
            {
                img.sprite = Slice(face, new Vector4(4, 4, 4, 4));
                img.type = Image.Type.Sliced;
                img.color = Color.white;
            }
            return input;
        }

        // ---- buttons -----------------------------------------------------------------------------------------------------

        /// <summary>Text button on the btn_custom_1 face (65x22 as drawn; other sizes 9-sliced from it).</summary>
        public static Button Button(Transform parent, float x, float y, float w, string caption, Action click, string name, string tip = null, float h = ButtonH)
        {
            var b = UiKit.Button(parent, x, y, w, h, caption, click, name);
            if (Mathf.Abs(w - 65) > 0.5f || Mathf.Abs(h - 22) > 0.5f) CustomFace(b);
            var t = b.GetComponentInChildren<Text>();
            if (t != null) FitText.Apply(t, w - 6);
            if (!string.IsNullOrEmpty(tip)) UiTooltip.Attach(b, tip);
            return b;
        }

        /// <summary>Puts the btn_custom_1 states, 9-sliced, on a button of any size.</summary>
        public static void CustomFace(Button b)
        {
            Sprite n = Draw("btn_custom_1_out"), o = Draw("btn_custom_1_into"), d = Draw("btn_custom_1_into_enable"), off = Draw("btn_custom_1_into_disable");
            if (n == null) return;
            var border = new Vector4(6, 6, 6, 6);
            var img = b.GetComponent<Image>();
            img.sprite = Slice(n, border);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState
            {
                highlightedSprite = Slice(o ?? n, border),
                pressedSprite = Slice(d ?? o ?? n, border),
                selectedSprite = null,
                disabledSprite = Slice(off ?? n, border),
            };
        }

        /// <summary>The scroll bar's arrow (0.70 art) as a small button; dir 0 up, 1 down, 2 left, 3 right.</summary>
        public static Button Arrow(Transform parent, float x, float y, int dir, Action click, string name)
        {
            bool vertical = dir < 2;
            string key = dir == 1 || dir == 3 ? "Other_00000256" : "Other_00000330";
            var b = UiKit.ArtButton(parent, x, y, key + "_default1", key + "_mousein1", key + "_mousedwon1", null, dir switch { 0 => "^", 1 => "v", 2 => "<", _ => ">" }, click, name);
            var rt = (RectTransform)b.transform;
            if (Draw(key + "_default1") == null)
            {
                rt.sizeDelta = new Vector2(19, 13);
                var img = b.GetComponent<Image>();
                img.sprite = dir == 2 ? UiStyle.ArrowLeft : dir == 3 ? UiStyle.ArrowRight : UiStyle.Round;
            }
            if (!vertical)
            {
                // the up / down art turned a quarter: 13 wide, 19 high, the corner kept at x,y
                var art = rt.GetComponent<Image>();
                if (art.sprite != UiStyle.ArrowLeft && art.sprite != UiStyle.ArrowRight)
                {
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(x + 6.5f, -(y + 9.5f));
                    // up art turned a quarter left points left; the down art turned the same way points right
                    rt.localRotation = Quaternion.Euler(0, 0, 90f);
                }
            }
            return b;
        }

        // ---- check box ---------------------------------------------------------------------------------------------------

        /// <summary>Check box row (0.70 CheckButton art, caption right of it); returns its refresh.</summary>
        public static Action Check(Transform parent, float x, float y, float w, string label, Func<bool> get, Action<bool> set, string tip = null, string name = null)
        {
            var row = UiKit.Node(parent, name ?? "chk " + label, x, y, w, RowH);
            var hit = UiKit.Paint(row.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            Sprite off = Draw("Other_00000254_Other_00000272_Other_00000234"), on = Draw("Other_00000254_Other_00000272_Other_00000273");
            var box = UiKit.Image(row, "box", 0, 3, 15, 14, off ?? UiStyle.Slot);
            box.type = Image.Type.Simple;
            Image tick = null;
            if (off == null || on == null) tick = UiKit.Image(box.rectTransform, "tick", 3, 3, 9, 8, UiStyle.White, new Color(0.95f, 0.78f, 0.25f, 0.95f));
            var text = UiKit.Label(row, 21, 0, w - 21, RowH, label, 12, UiStyle.Text, TextAnchor.MiddleLeft, "lbl");
            var fit = FitText.Apply(text, w - 21);
            var b = row.gameObject.AddComponent<Button>();
            b.targetGraphic = hit;
            b.transition = Selectable.Transition.None;
            NoNavigation(b);
            void Show()
            {
                bool v = get();
                if (tick != null) tick.enabled = v;
                else box.sprite = v ? on : off;
            }
            b.onClick.AddListener(() =>
            {
                OpenVCO.Audio.VcoAudio.Click("SE3002");
                set(!get());
                Show();
            });
            UiTooltip.Attach(row, () => Tip(fit, tip));
            Show();
            return Show;
        }

        static string Tip(FitText fit, string tip)
        {
            string full = fit != null && fit.Truncated ? fit.Full : null;
            if (full == null) return tip;
            return string.IsNullOrEmpty(tip) ? full : "<color=" + UiTooltip.Yellow + ">" + full + "</color>\n" + tip;
        }

        /// <summary>Caption of a control row: left, vertically centred, cut to its width; the tooltip names the whole caption
        /// and explains the setting.</summary>
        public static Text RowLabel(Transform parent, float x, float y, float w, string label, string tip = null)
        {
            var host = UiKit.Node(parent, "row " + label, x, y, w, RowH);
            UiKit.Paint(host.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var t = UiKit.Label(host, 0, 0, w, RowH, label, 12, UiStyle.Text, TextAnchor.MiddleLeft, "lbl");
            var fit = FitText.Apply(t, w);
            UiTooltip.Attach(host, () => Tip(fit, tip));
            return t;
        }

        // ---- spin box ----------------------------------------------------------------------------------------------------

        public const float SpinBoxW = 54f, UnitW = 42f;

        /// <summary>
        /// Number box: the part6 input face (type a value), the scroll bar's up / down arrows (one step), the unit after them.
        /// <see cref="ControlW"/> wide in all, so the boxes of a page line up. Returns its refresh.
        /// </summary>
        public static Action Spin(Transform parent, float x, float y, Func<int> get, Action<int> set, int min, int max, int step, string unit = "", string name = "spin")
        {
            var root = UiKit.Node(parent, name, x, y, ControlW, RowH);
            var input = UiKit.Input(root, 0, 0, SpinBoxW, RowH, "", false, 9, "value");
            input.contentType = InputField.ContentType.IntegerNumber;
            input.textComponent.alignment = TextAnchor.MiddleRight;
            input.textComponent.color = UiStyle.Value;
            var trt = input.textComponent.rectTransform;
            trt.offsetMin = new Vector2(3, 0);
            trt.offsetMax = new Vector2(-5, 0);
            void Show() => input.SetTextWithoutNotify(get().ToString(System.Globalization.CultureInfo.InvariantCulture));
            void Put(int v) { set(Mathf.Clamp(v, min, max)); Show(); }
            input.onEndEdit.AddListener(s =>
            {
                if (int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v)) Put(v);
                else Show();
            });
            Arrow(root, SpinBoxW + 3, 4, 0, () => Put(get() + step), "up");
            Arrow(root, SpinBoxW + 23, 4, 1, () => Put(get() - step), "down");
            var u = UiKit.Label(root, SpinBoxW + 45, 0, ControlW - SpinBoxW - 45, RowH, (unit ?? "").Trim(), 12, UiStyle.Caption, TextAnchor.MiddleLeft, "unit");
            FitText.Apply(u, ControlW - SpinBoxW - 45);
            Show();
            return Show;
        }

        // ---- combo box ---------------------------------------------------------------------------------------------------

        /// <summary>Combo box: dark box with a gold rim, the value and the btn_combox arrow; a click drops the list down.
        /// Returns its refresh.</summary>
        public static Action Combo<T>(Transform parent, float x, float y, float w, T[] values, string[] names, Func<T> get, Action<T> set, string name = "combo")
        {
            Text caption = null;
            void Show()
            {
                int i = Array.IndexOf(values, get());
                caption.text = i >= 0 && i < names.Length ? names[i] : "?";
            }
            caption = ComboFace(parent, x, y, w, () => (names, Array.IndexOf(values, get())), i => { set(values[i]); Show(); }, name, out _);
            Show();
            return Show;
        }

        /// <summary>The combo box face (box, value, arrow) for choices made when the list opens; returns the value caption
        /// (the caller keeps it up to date). The tooltip shows a cut caption whole unless the caller attaches its own.</summary>
        public static Text ComboFace(Transform parent, float x, float y, float w, Func<(string[] Names, int Selected)> list, Action<int> pick, string name, out Button button)
        {
            var box = UiKit.Node(parent, name, x, y, w, RowH);
            var bg = Box(box, null, true);
            var caption = UiKit.Label(box, 5, 0, w - 24, RowH, "", 12, UiStyle.Text, TextAnchor.MiddleLeft, "value");
            var fit = FitText.Apply(caption, w - 24);
            var arrowArt = Draw("btn_combox_normal");
            float aw = arrowArt != null ? arrowArt.rect.width : 11, ah = arrowArt != null ? arrowArt.rect.height : 8;
            var arrow = UiKit.Image(box, "arrow", w - 6 - aw, (RowH - ah) / 2f, aw, ah, arrowArt ?? UiStyle.ArrowRight, null);
            if (arrowArt == null) arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f);
            var b = box.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            UiKit.Tint(b);
            NoNavigation(b);
            b.onClick.AddListener(() =>
            {
                OpenVCO.Audio.VcoAudio.Click("SE3018");
                var (names, selected) = list();
                if (names != null && names.Length > 0) DropDown(box, names, selected, pick);
            });
            UiTooltip.Attach(box, () => fit.Truncated ? fit.Full : null);
            button = b;
            return caption;
        }

        static RectTransform _dropBlocker;
        /// <summary>A longer list scrolls (a captain can hold dozens of titles).</summary>
        const int MostRows = 12;

        /// <summary>The list of a combo box: under the box (above it near the screen's bottom), over everything; a click on a
        /// row picks it, a click anywhere else closes it.</summary>
        public static void DropDown(RectTransform anchor, string[] names, int selected, Action<int> pick)
        {
            CloseDropDown();
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            _dropBlocker = UiKit.Stretch(canvas, "comboList");
            var blockImg = UiKit.Paint(_dropBlocker.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var close = _dropBlocker.gameObject.AddComponent<Button>();
            close.targetGraphic = blockImg;
            close.transition = Selectable.Transition.None;
            NoNavigation(close);
            close.onClick.AddListener(CloseDropDown);
            _dropBlocker.SetAsLastSibling();
            var corners = new Vector3[4];
            anchor.GetWorldCorners(corners);
            Vector2 bottomLeft = _dropBlocker.InverseTransformPoint(corners[0]);
            Vector2 topLeft = _dropBlocker.InverseTransformPoint(corners[1]);
            float w = anchor.rect.width, rowH = 18f, h = Mathf.Min(names.Length, MostRows) * rowH + 4f;
            bool scrolls = names.Length > MostRows;
            float canvasH = _dropBlocker.rect.height;
            // pivot top-left: local y runs negative downwards
            bool above = -bottomLeft.y + h > canvasH;
            var list = UiKit.Node(_dropBlocker, "list", 0, 0, w, h);
            list.anchoredPosition = above ? new Vector2(topLeft.x, topLeft.y + h) : new Vector2(bottomLeft.x, bottomLeft.y);
            Box(list, new Color32(6, 6, 14, 255), true);
            RectTransform rows = list;
            if (scrolls)
            {
                rows = UiKit.ScrollList(list, 0, 0, w, h, out var scroll, "rows");
                rows.GetComponent<VerticalLayoutGroup>().spacing = 0;
                scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01((selected - MostRows / 2f) / (names.Length - MostRows));
                w -= 12;
            }
            for (int i = 0; i < names.Length; i++)
            {
                int n = i;
                var row = UiKit.Node(rows, "item " + names[i], 2, 2 + i * rowH, w - 4, rowH);
                if (scrolls) row.gameObject.AddComponent<LayoutElement>().preferredHeight = rowH;
                var bg = UiKit.Paint(row.gameObject, UiStyle.White, Color.white, true);
                var rb = row.gameObject.AddComponent<Button>();
                rb.targetGraphic = bg;
                rb.transition = Selectable.Transition.ColorTint;
                var colours = rb.colors;
                colours.normalColor = i == selected ? new Color(1f, 0.8f, 0.4f, 0.18f) : new Color(1, 1, 1, 0);
                colours.highlightedColor = new Color(1f, 0.84f, 0.47f, 0.3f);
                colours.pressedColor = new Color(1f, 0.78f, 0.35f, 0.45f);
                colours.selectedColor = colours.normalColor;
                colours.colorMultiplier = 1f;
                rb.colors = colours;
                NoNavigation(rb);
                rb.onClick.AddListener(() => { CloseDropDown(); pick(n); });
                var t = UiKit.Label(row, 4, 0, w - 10, rowH, names[i], 12, i == selected ? UiStyle.Gold : UiStyle.Text, TextAnchor.MiddleLeft, "text");
                FitText.Apply(t, w - 10);
            }
        }

        public static void CloseDropDown()
        {
            if (_dropBlocker == null) return;
            UnityEngine.Object.Destroy(_dropBlocker.gameObject);
            _dropBlocker = null;
        }

        public static bool DropDownOpen => _dropBlocker != null;

        // ---- tabs --------------------------------------------------------------------------------------------------------

        /// <summary>Page tab on the 0.70 tab art (Other_00000254_Other_00000404 off / 405 on, 61x19; wider ones sliced).</summary>
        public static Button Tab(Transform parent, float x, float y, float w, string caption, Action click, string name)
        {
            var rt = UiKit.Node(parent, name, x, y, w, 19);
            var img = UiKit.Paint(rt.gameObject, TabSprite(false, w) ?? UiStyle.Round, null, true);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            UiKit.Tint(b);
            NoNavigation(b);
            b.onClick.AddListener(() => { OpenVCO.Audio.VcoAudio.Click("SE3001"); click(); });
            var t = UiKit.Label(rt, 2, 0, w - 4, 19, caption, 12, UiStyle.Text, TextAnchor.MiddleCenter, "text");
            FitText.Apply(t, w - 4);
            return b;
        }

        static Sprite TabSprite(bool on, float w)
        {
            var s = Draw(on ? "Other_00000254_Other_00000405" : "Other_00000254_Other_00000404");
            if (s == null) return null;
            return Mathf.Abs(s.rect.width - w) < 0.5f ? s : Slice(s, new Vector4(8, 4, 8, 4));
        }

        public static void SelectTab(Button tab, bool on)
        {
            if (tab == null) return;
            var rt = (RectTransform)tab.transform;
            var img = tab.GetComponent<Image>();
            var s = TabSprite(on, rt.rect.width);
            if (s != null) { img.sprite = s; img.type = s.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple; }
            var t = tab.GetComponentInChildren<Text>();
            if (t != null) t.color = on ? UiStyle.Gold : UiStyle.Text;
        }

        // ---- list --------------------------------------------------------------------------------------------------------

        /// <summary>A list well (dark box, gold rim) with the 0.70 scroll bar: part8 track, up / down arrows, diamond thumb;
        /// always shown, as in the original lists. Rows go into the returned content.</summary>
        public static RectTransform List(Transform parent, float x, float y, float w, float h, out ScrollRect scroll, string name = "list")
        {
            var content = UiKit.ScrollList(parent, x, y, w, h, out scroll, name, false);
            var rt = (RectTransform)scroll.transform;
            Box(rt, null, true);
            var viewport = scroll.viewport;
            viewport.offsetMin = new Vector2(3, 2);
            viewport.offsetMax = new Vector2(-23, -2);
            ScrollBar(scroll, rt, w, h);
            return content;
        }

        static void ScrollBar(ScrollRect scroll, RectTransform list, float w, float h)
        {
            var bar = scroll.verticalScrollbar;
            if (bar == null) return;
            var barRt = (RectTransform)bar.transform;
            barRt.anchoredPosition = new Vector2(w - 20, -1);
            barRt.sizeDelta = new Vector2(19, h - 2);
            var track = Draw("Other_00000266_Other_00000378");
            var barImg = barRt.GetComponent<Image>();
            if (track != null)
            {
                barImg.sprite = Slice(track, new Vector4(0, 6, 0, 6));
                barImg.type = Image.Type.Sliced;
                barImg.color = Color.white;
            }
            var slide = barRt.Find("slide") as RectTransform;
            if (slide != null)
            {
                slide.offsetMin = new Vector2(1, 13);
                slide.offsetMax = new Vector2(-1, -13);
            }
            var handleImg = bar.handleRect != null ? bar.handleRect.GetComponent<Image>() : null;
            var thumbArt = Draw("Other_000003311");
            if (handleImg != null && thumbArt != null && slide != null)
            {
                // the 0.70 thumb is a fixed 17 px diamond: it rides the track by the scroll position (ScrollThumb) and is
                // hidden while everything fits; the stretched handle stays as the invisible drag target
                handleImg.color = new Color(1, 1, 1, 0.001f);
                var thumb = UiKit.Node(slide, "thumb", 0, 0, 17, 17);
                thumb.anchorMin = thumb.anchorMax = new Vector2(0.5f, 1f);
                thumb.pivot = new Vector2(0.5f, 1f);
                var thumbImg = UiKit.Paint(thumb.gameObject, thumbArt, Color.white);
                thumbImg.raycastTarget = false;
                var follow = barRt.gameObject.AddComponent<ScrollThumb>();
                follow.Bar = bar;
                follow.Thumb = thumb;
                follow.Track = slide;
            }
            void Step(float dir)
            {
                var content = scroll.content;
                float room = content != null ? content.rect.height - scroll.viewport.rect.height : 0f;
                if (room <= 0f) return;
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + dir * 20f / room);
            }
            Arrow(barRt, 0, 0, 0, () => Step(1f), "up");
            var down = Arrow(barRt, 0, 0, 1, () => Step(-1f), "down");
            var drt = (RectTransform)down.transform;
            drt.anchorMin = drt.anchorMax = new Vector2(0, 0);
            drt.pivot = new Vector2(0, 0);
            drt.anchoredPosition = Vector2.zero;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }
    }

    /// <summary>Puts the fixed-size 0.70 scroll thumb of a <see cref="ScriptUi.List"/> where the scroll position is, and hides
    /// it while the whole list fits.</summary>
    public sealed class ScrollThumb : MonoBehaviour
    {
        public Scrollbar Bar;
        public RectTransform Thumb, Track;

        void LateUpdate()
        {
            if (Bar == null || Thumb == null || Track == null) return;
            bool show = Bar.size < 0.99f;
            if (Thumb.gameObject.activeSelf != show) Thumb.gameObject.SetActive(show);
            if (!show) return;
            float room = Mathf.Max(0f, Track.rect.height - Thumb.rect.height);
            Thumb.anchoredPosition = new Vector2(0f, -(1f - Bar.value) * room);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Builders for controls the game code adds to original windows (list rows, item cells, bars, buttons) and for the
    /// few windows whose frame the 1.21 client painted in code. Positions are top-left based, in the 1024x768 reference
    /// pixels of the original layouts. Buttons and inputs reuse the original primitives (btn_custom_1_*, the part6 input
    /// box) when the install has them.
    /// </summary>
    public static class UiKit
    {
        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static Image Image(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color? color = null, bool raycast = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            return Paint(rt.gameObject, sprite, color, raycast);
        }

        public static Image Paint(GameObject go, Sprite sprite, Color? color = null, bool raycast = false)
        {
            var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : UiStyle.White;
            img.type = sprite != null && sprite.border.sqrMagnitude > 0 ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color ?? Color.white;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text Label(Transform parent, float x, float y, float w, float h, string text, int size = 12, Color? color = null,
            TextAnchor anchor = TextAnchor.UpperLeft, string name = "label", bool wrap = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            return Text(rt.gameObject, text, size, color, anchor, wrap);
        }

        public static Text Text(GameObject go, string text, int size = 12, Color? color = null, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            var t = go.AddComponent<Text>();
            // one of the three 0.70 window faces by size (VcoFonts: ST12 up to 12 px, DIALOG 13-15, ST16 16+ or bold)
            VcoFonts.Apply(t, size);
            t.color = color ?? (Color)UiStyle.Text;
            t.alignment = anchor;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.text = text ?? "";
            // flat text: fonts.ini has the Shadow key commented out for all three window fonts. The Shadow component
            // stays (disabled) for code that reads it with GetComponent<Shadow>(); enabling it is an explicit choice.
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.85f);
            shadow.effectDistance = new Vector2(1, -1);
            shadow.enabled = false;
            return t;
        }

        /// <summary>Text button on the original btn_custom_1 face (65x22) or, for other sizes, a generated rounded face.</summary>
        public static Button Button(Transform parent, float x, float y, float w, float h, string caption, Action onClick, string name = "button")
        {
            var rt = Node(parent, name, x, y, w, h);
            var sprites = VcoUi.Sprites;
            Sprite normal = null, over = null, down = null, off = null;
            if (Mathf.Abs(w - 65) <= 12 && Mathf.Abs(h - 22) <= 3)
            {
                normal = sprites.Draw("btn_custom_1_out");
                over = sprites.Draw("btn_custom_1_into");
                down = sprites.Draw("btn_custom_1_into_enable");
                off = sprites.Draw("btn_custom_1_into_disable");
            }
            var img = Paint(rt.gameObject, normal ?? UiStyle.Round, null, true);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            if (normal != null && over != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = down ?? over, disabledSprite = off ?? normal };
            }
            else Tint(button);
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(() => Audio.VcoAudio.Click("SE3018"));
            if (onClick != null) button.onClick.AddListener(() => onClick());
            var label = Text(Stretch(rt, "text").gameObject, caption, 12, UiStyle.Gold, TextAnchor.MiddleCenter);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return button;
        }

        /// <summary>
        /// Button drawn with an original art set (draw primitives for normal / mouse-in / mouse-down / disabled; null = the
        /// normal one), sized to the normal art and placed top-left at x,y like a control.ini button: every state's art is
        /// drawn at that corner. Falls back to a gold caption when the install lacks the art.
        /// </summary>
        public static Button ArtButton(Transform parent, float x, float y, string normal, string over, string down, string disabled,
            string caption, Action onClick, string name = "button")
        {
            var sprites = VcoUi.Sprites;
            Sprite n = sprites.Draw(normal), o = over != null ? sprites.Draw(over) : null, d = down != null ? sprites.Draw(down) : null,
                off = disabled != null ? sprites.Draw(disabled) : null;
            float w = n != null ? PaintedCaptions.Size(n).x : 110, h = n != null ? PaintedCaptions.Size(n).y : 24;
            var rt = Node(parent, name, x, y, w, h);
            var img = Paint(rt.gameObject, n ?? UiStyle.White, n != null ? Color.white : new Color(0, 0, 0, 0.001f), true);
            img.type = UnityEngine.UI.Image.Type.Simple;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            if (n != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState { highlightedSprite = o, pressedSprite = d ?? o, disabledSprite = off };
                // a state picture of another width keeps the control's top-left corner (the original blits it there)
                void Fit(Sprite s) { if (s != null) rt.sizeDelta = PaintedCaptions.Size(s); }
                var states = rt.gameObject.AddComponent<ArtStates>();
                states.Init(img, Fit);
            }
            else
            {
                var t = Text(Stretch(rt, "text").gameObject, caption, 16, UiStyle.Gold, TextAnchor.MiddleCenter);
                t.raycastTarget = false;
            }
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(() => Audio.VcoAudio.Click("SE3018"));
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        /// <summary>Resizes an art button to the picture its current state shows (sprite swap keeps the rect otherwise).</summary>
        sealed class ArtStates : MonoBehaviour
        {
            Image _img;
            Action<Sprite> _fit;
            Sprite _last;
            public void Init(Image img, Action<Sprite> fit) { _img = img; _fit = fit; }
            void LateUpdate()
            {
                var s = _img != null ? _img.overrideSprite ?? _img.sprite : null;
                if (s == _last) return;
                _last = s;
                _fit?.Invoke(s);
            }
        }

        /// <summary>Clickable picture (arrow, icon) with a hover brighten.</summary>
        public static Button IconButton(Transform parent, float x, float y, float w, float h, Sprite sprite, Action onClick, string name = "icon")
        {
            var img = Image(parent, name, x, y, w, h, sprite, null, true);
            var button = img.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            Tint(button);
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(() => Audio.VcoAudio.Click("SE3027"));
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        public static void Tint(Selectable s)
        {
            s.transition = Selectable.Transition.ColorTint;
            var colors = s.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.3f, 1.2f, 0.95f, 1f);
            colors.pressedColor = new Color(0.75f, 0.7f, 0.6f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.8f);
            colors.colorMultiplier = 1f;
            s.colors = colors;
        }

        /// <summary>Single-line input on the original part6 input box (or a dark well).</summary>
        public static InputField Input(Transform parent, float x, float y, float w, float h, string text = "", bool password = false, int limit = 0, string name = "input")
        {
            var rt = Node(parent, name, x, y, w, h);
            var face = VcoUi.Sprites.Draw("Other_00000323_Other_00000252");
            var img = Paint(rt.gameObject, face != null && w <= 140 ? face : UiStyle.Track, null, true);
            var textRt = Stretch(rt, "text", 5, 3, 4, 2);
            var t = Text(textRt.gameObject, "", 12, UiStyle.Text, TextAnchor.MiddleLeft);
            t.supportRichText = false;
            var input = rt.gameObject.AddComponent<InputField>();
            input.textComponent = t;
            input.targetGraphic = img;
            input.characterLimit = limit;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.lineType = InputField.LineType.SingleLine;
            input.customCaretColor = true;
            input.caretColor = UiStyle.Gold;
            input.selectionColor = new Color(0.9f, 0.7f, 0.3f, 0.45f);
            var nav = input.navigation;
            nav.mode = Navigation.Mode.None;
            input.navigation = nav;
            input.text = text ?? "";
            return input;
        }

        /// <summary>Bar with a dark rimmed track; returns the fill image (set fillAmount 0..1) and its centred label.</summary>
        public static Image Bar(Transform parent, float x, float y, float w, float h, Color fill, out Text label, string name = "bar")
        {
            var rt = Node(parent, name, x, y, w, h);
            Paint(rt.gameObject, UiStyle.Track, new Color(1, 1, 1, 0.95f));
            var fillRt = Stretch(rt, "fill", 1, 1, 1, 1);
            var f = Paint(fillRt.gameObject, UiStyle.White, fill);
            f.type = UnityEngine.UI.Image.Type.Filled;
            f.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            f.fillOrigin = 0;
            f.fillAmount = 1f;
            var gloss = Stretch(fillRt, "gloss", 0, 0, 0, h * 0.5f);
            Paint(gloss.gameObject, UiStyle.White, new Color(1, 1, 1, 0.18f));
            label = Text(Stretch(rt, "text").gameObject, "", Mathf.Clamp(Mathf.RoundToInt(h) - 2, 9, 12), Color.white, TextAnchor.MiddleCenter);
            return f;
        }

        /// <summary>
        /// A window framed in code (for the windows whose 1.21 frame was painted by the client): generated frame, title band,
        /// close button "btnClose"; draggable; registered with <see cref="VcoUi"/>. Centred when no position is given.
        /// </summary>
        public static VcoWindow Panel(string windowName, string title, float w, float h, float? x = null, float? y = null, bool closable = true, Sprite background = null)
        {
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            float px = x ?? (VcoUiBuilder.ReferenceWidth - w) / 2f, py = y ?? (VcoUiBuilder.ReferenceHeight - h) / 2f;
            var rt = Node(canvas, windowName, px, py, w, h);
            if (x == null)
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(0, (VcoUiBuilder.ReferenceHeight / 2f - py - h / 2f));
            }
            if (background != null)
            {
                // the part7/part8 frames are partly transparent: a dark underlay (drawn first) keeps text readable
                Paint(rt.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
                var under = Stretch(rt, "underlay", 8, 8, 8, 8);
                Paint(under.gameObject, UiStyle.White, new Color(0.05f, 0.05f, 0.09f, 0.8f));
                var bg = Stretch(rt, "background");
                Paint(bg.gameObject, background, Color.white);
            }
            else Paint(rt.gameObject, UiStyle.Frame, null, true);
            var window = rt.gameObject.AddComponent<VcoWindow>();
            if (!string.IsNullOrEmpty(title))
            {
                var band = Image(rt, "titleBar", 6, 6, w - 12, 22, UiStyle.TitleBar);
                var t = Label(band.transform, 0, 0, w - 12, 22, title, 14, UiStyle.Gold, TextAnchor.MiddleCenter, "lblTitle");
                t.fontStyle = FontStyle.Bold;
                window.Add("lblTitle", t.rectTransform);
            }
            if (closable)
            {
                var close = IconButton(rt, w - 28, 6, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => window.RequestClose(), "btnClose");
                window.Add("btnClose", (RectTransform)close.transform);
            }
            VcoUi.Adopt(windowName, window);
            return window;
        }

        /// <summary>A transparent full-screen holder for screens composed in code (server select, loading).</summary>
        public static VcoWindow ScreenHolder(string windowName)
        {
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            var rt = Stretch(canvas, windowName);
            Paint(rt.gameObject, UiStyle.White, new Color(0, 0, 0, 0), true);
            var window = rt.gameObject.AddComponent<VcoWindow>();
            window.Draggable = false;
            VcoUi.Adopt(windowName, window);
            return window;
        }

        /// <summary>Vertical scrolling list (mouse wheel + slim bar); add rows to the returned content.</summary>
        public static RectTransform ScrollList(Transform parent, float x, float y, float w, float h, out ScrollRect scroll, string name = "list", bool background = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            var bg = Paint(rt.gameObject, background ? UiStyle.Track : UiStyle.White, background ? Color.white : new Color(0, 0, 0, 0.001f), true);
            var viewport = Stretch(rt, "viewport", 2, 2, 12, 2);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = new GameObject("content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0, 1);
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 1;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = rt.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24;
            scroll.inertia = false;
            // slim bar on the right
            var barRt = Node(rt, "scrollbar", w - 10, 2, 8, h - 4);
            Paint(barRt.gameObject, UiStyle.Track, null, true);
            var slide = Stretch(barRt, "slide", 1, 1, 1, 1);
            var handle = Stretch(slide, "handle");
            var handleImg = Paint(handle.gameObject, UiStyle.Round, new Color(1f, 0.85f, 0.55f, 1f), true);
            var bar = barRt.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            bar.targetGraphic = handleImg;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }

        /// <summary>List row: wrapped text, optional click with hover tint. Returns its text.</summary>
        public static Text Row(RectTransform content, string text, Action onClick = null, Color? color = null, int size = 12, float minHeight = 16)
        {
            var go = new GameObject("row", typeof(RectTransform));
            go.transform.SetParent(content, false);
            var bg = go.AddComponent<Image>();
            bg.sprite = UiStyle.White;
            bg.color = new Color(0, 0, 0, 0);
            bg.raycastTarget = onClick != null;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = minHeight;
            var hl = go.AddComponent<HorizontalLayoutGroup>();
            hl.childControlHeight = true;
            hl.childControlWidth = true;
            hl.childForceExpandWidth = true;
            hl.padding = new RectOffset(3, 3, 1, 1);
            var textGo = new GameObject("text", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var t = Text(textGo, text, size, color, TextAnchor.MiddleLeft, true);
            if (onClick != null)
            {
                var b = go.AddComponent<Button>();
                b.targetGraphic = bg;
                b.transition = Selectable.Transition.ColorTint;
                var colors = b.colors;
                colors.normalColor = new Color(1, 1, 1, 0);
                colors.highlightedColor = new Color(1f, 0.84f, 0.47f, 0.22f);
                colors.pressedColor = new Color(1f, 0.78f, 0.35f, 0.4f);
                colors.selectedColor = new Color(1, 1, 1, 0);
                colors.colorMultiplier = 1f;
                b.colors = colors;
                bg.color = Color.white;
                var nav = b.navigation;
                nav.mode = Navigation.Mode.None;
                b.navigation = nav;
                b.onClick.AddListener(() => onClick());
            }
            return t;
        }

        public static void Clear(Transform content)
        {
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                var child = content.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        public static ItemSlot Slot(Transform parent, float x, float y, float size = 36, bool frame = true, string name = "slot")
        {
            var rt = Node(parent, name, x, y, size, size);
            return ItemSlot.Create(rt, frame);
        }

        /// <summary>A cell over a picture that already shows one: it takes the place of the painted rim (<see cref="SlotFit.RimIn"/>).</summary>
        public static ItemSlot SlotOn(RectTransform picture, string name)
        {
            var (x, y, size) = SlotFit.RimIn(Mathf.RoundToInt(picture.rect.width), Mathf.RoundToInt(picture.rect.height));
            return Slot(picture, x, y, size, false, name);
        }

        static readonly System.Collections.Generic.Dictionary<Sprite, Sprite> Rims = new System.Collections.Generic.Dictionary<Sprite, Sprite>();

        /// <summary>A 0.70 cell picture cut to its rim, so that the well is in its middle.</summary>
        public static Sprite RimOf(Sprite picture)
        {
            if (picture == null) return null;
            if (Rims.TryGetValue(picture, out var cached) && cached != null) return cached;
            var r = picture.rect;
            var (x, y, size) = SlotFit.RimIn(Mathf.RoundToInt(r.width), Mathf.RoundToInt(r.height));
            var cut = picture;
            if (size == SlotFit.Rim && (r.width > size || r.height > size))
            {
                // texture rects count from the bottom
                cut = Sprite.Create(picture.texture, new Rect(r.x + x, r.yMax - y - size, size, size), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                cut.name = picture.name;
            }
            return Rims[picture] = cut;
        }

        /// <summary>Fit all artwork inside the actual parent. Startup uses a pixel canvas,
        /// while scene loading uses the scaled UI canvas. Both resize with the window.</summary>
        public static RawImage Backdrop(Transform parent, Sprite sprite, Color? tint = null)
        {
            var holder = Stretch(parent, "backdrop");
            holder.SetAsFirstSibling();
            var black = holder.gameObject.AddComponent<Image>();
            black.color = Color.black;
            black.raycastTarget = false;
            var rt = Stretch(holder, "picture");
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            SetBackdrop(img, sprite, tint ?? Color.white);
            return img;
        }

        public static void SetBackdrop(RawImage img, Sprite sprite, Color tint)
        {
            img.texture = sprite != null ? sprite.texture : null;
            img.color = sprite != null ? tint : Color.black;
            img.uvRect = new Rect(0, 0, 1, 1);
            var fitter = img.GetComponent<AspectRatioFitter>() ?? img.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = sprite != null ? (float)sprite.texture.width / sprite.texture.height : 4f / 3f;
            // the 0.70 loading pictures' painted-in title gives way to the Reborn logo
            LoadingRebrand.Apply(img, sprite);
        }
    }
}

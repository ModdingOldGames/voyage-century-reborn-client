using OpenVCO.Formats.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Turns a decoded <see cref="UiElement"/> tree into uGUI objects in the 1024x768 reference space: every control is a
    /// RectTransform anchored top-left of its parent (pixel X/Y/W/H as in the original); top-level windows with right /
    /// bottom anchors (tamode 8/64, 32/128) are anchored to that screen edge so they stay docked at other aspect ratios.
    /// </summary>
    public static class VcoUiBuilder
    {
        public const float ReferenceWidth = 1024f, ReferenceHeight = 768f;
        public static Font DefaultFont => UiStyle.Font;

        /// <summary>Builds a whole window: its root object carries the <see cref="VcoWindow"/> component.</summary>
        public static VcoWindow BuildWindow(UiElement root, string windowName, RectTransform parent, UiLibrary lib, VcoUiSprites sprites)
        {
            var go = new GameObject(windowName, typeof(RectTransform));
            var window = go.AddComponent<VcoWindow>();
            window.WindowName = windowName;
            window.Definition = root;
            Build(root, parent, window, lib, sprites, true, go);
            // The standard tall window (part7 162,0-511,511) is a 70%-alpha navy body; the original shows it nearly
            // opaque (audit: Command Window / Control Panel bodies are solid navy), so a navy fill sits under the controls.
            if (root.DrawDefault == "Other_00000251_Other_00000269" || HasTallBody(root))
            {
                var fill = new GameObject("body-fill", typeof(RectTransform));
                var frt = (RectTransform)fill.transform;
                frt.SetParent(go.transform, false);
                frt.SetSiblingIndex(0);
                frt.anchorMin = frt.anchorMax = new Vector2(0, 1);
                frt.pivot = new Vector2(0, 1);
                frt.anchoredPosition = new Vector2(10, -24);
                frt.sizeDelta = new Vector2(Mathf.Max(0, root.Width - 13), Mathf.Max(0, root.Height - 27));
                var img = fill.AddComponent<Image>();
                img.sprite = sprites.White;
                img.color = new Color(7 / 255f, 0, 26 / 255f, 0.6f);
                img.raycastTarget = false;
            }
            return window;
        }

        static bool HasTallBody(UiElement root)
        {
            foreach (var c in root.Children) if (c.DrawDefault == "Other_00000251_Other_00000269" && c.Width >= root.Width - 2) return true;
            return false;
        }

        public static RectTransform Build(UiElement e, RectTransform parent, VcoWindow window, UiLibrary lib, VcoUiSprites sprites, bool topLevel, GameObject existing = null)
        {
            var go = existing != null ? existing : new GameObject(string.IsNullOrEmpty(e.Name) ? e.ClassName : e.Name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Place(rt, e, topLevel);
            window.Register(e.Name, rt);

            var draw = lib.Draws.Get(e.DrawDefault);
            Image image = null;
            if (draw != null) image = Paint(go, draw, sprites, e.Width, e.Height);

            switch (e.Kind)
            {
                case UiControlKind.Button:
                case UiControlKind.RadioButton:
                case UiControlKind.CheckButton:
                    MakeButton(go, e, image, lib, sprites, window);
                    break;
                case UiControlKind.Label:
                    AddText(go, e, lib, e.Caption, (e.AlignMode & 1) != 0 ? TextAnchor.UpperCenter : TextAnchor.UpperLeft);
                    break;
                case UiControlKind.ProgressBar:
                    if (image != null) image.raycastTarget = false;
                    break;
                case UiControlKind.InputBox:
                case UiControlKind.Edit:
                    MakeInput(go, e, lib, window);
                    break;
                case UiControlKind.ListBox:
                    if (e.Properties.TryGetValue("list_default_text", out var list)) AddText(go, e, lib, list, TextAnchor.UpperLeft);
                    break;
            }
            // a picture lets the mouse through, but not the box one types into (UiInputs, checked over every window by tools/ClientChecks)
            if (image != null && !UiInputs.TakesMouse(e) && !topLevel) image.raycastTarget = false;
            if (topLevel && image == null)
            {
                // invisible hit area so the window can be dragged/raised by any empty part
                var hit = go.AddComponent<Image>();
                hit.sprite = sprites.White;
                hit.color = new Color(0, 0, 0, 0);
            }

            foreach (var child in e.Children) Build(child, rt, window, lib, sprites, false);
            if ((!e.Visible || UiInputs.IsSplitMoney(e)) && !topLevel) go.SetActive(false);
            return rt;
        }

        static void Place(RectTransform rt, UiElement e, bool topLevel)
        {
            float w = Mathf.Max(0, e.Width), h = Mathf.Max(0, e.Height);
            rt.sizeDelta = new Vector2(w, h);
            bool right = topLevel && e.AnchorRight, bottom = topLevel && e.AnchorBottom;
            float ax = right ? 1f : 0f, ay = bottom ? 0f : 1f;
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = new Vector2(ax, ay);
            float x = right ? -(ReferenceWidth - e.X - w) : e.X;
            float y = bottom ? ReferenceHeight - e.Y - h : -e.Y;
            rt.anchoredPosition = new Vector2(x, y);
        }

        static Image Paint(GameObject go, UiDraw draw, VcoUiSprites sprites, int w, int h)
        {
            if (draw.Kind == UiDrawKind.Texture)
            {
                var sprite = sprites.Get(draw);
                var img = go.AddComponent<Image>();
                if (sprite != null)
                {
                    img.sprite = sprite;
                    img.color = ToColor(draw.HasColor ? draw.Color : UiColor.White);
                }
                else
                {
                    // texture missing from this install (e.g. pirateUI*.tga): generated stand-in in the 2007 palette
                    img.sprite = VcoUiSprites.Fallback(draw, w, h);
                    img.type = img.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                    img.color = Color.white;
                }
                return img;
            }
            if (draw.Kind == UiDrawKind.Rect)
            {
                var img = go.AddComponent<Image>();
                img.sprite = sprites.White;
                img.color = ToColor(draw.Color);
                if ((draw.LineColor >> 24) != 0 && w > 1 && h > 1) AddBorder(go.transform, sprites, ToColor(draw.LineColor));
                return img;
            }
            return null;
        }

        static void AddBorder(Transform parent, VcoUiSprites sprites, Color color)
        {
            // four 1-pixel edges stretched along the parent
            void Edge(string name, Vector2 min, Vector2 max, Vector2 size)
            {
                var go = new GameObject(name, typeof(RectTransform));
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.anchorMin = min; rt.anchorMax = max; rt.pivot = new Vector2(0, 1);
                rt.sizeDelta = size; rt.anchoredPosition = Vector2.zero;
                var img = go.AddComponent<Image>();
                img.sprite = sprites.White; img.color = color; img.raycastTarget = false;
            }
            Edge("border-top", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1));
            Edge("border-bottom", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1));
            Edge("border-left", new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0));
            Edge("border-right", new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0));
        }

        static void MakeButton(GameObject go, UiElement e, Image image, UiLibrary lib, VcoUiSprites sprites, VcoWindow window)
        {
            if (image == null)
            {
                image = go.AddComponent<Image>();
                image.sprite = sprites.White;
                image.color = new Color(0, 0, 0, 0);
            }
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            var normal = lib.Draws.Get(e.DrawDefault);
            var over = lib.Draws.Get(e.DrawMouseIn);
            var down = lib.Draws.Get(e.DrawMouseDown);
            var disabled = lib.Draws.Get(e.DrawDisable);
            if (normal != null && normal.Kind == UiDrawKind.Texture && (over != null || down != null || disabled != null))
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    highlightedSprite = over != null ? sprites.Get(over) ?? image.sprite : null,
                    pressedSprite = down != null ? sprites.Get(down) ?? image.sprite : null,
                    selectedSprite = null,
                    disabledSprite = disabled != null ? sprites.Get(disabled) ?? image.sprite : null,
                };
            }
            else
            {
                // no state pictures (or a generated stand-in): brighten on hover like the original's mouse-in tint
                button.transition = Selectable.Transition.ColorTint;
                var colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.25f, 1.15f, 0.9f, 1f);
                colors.pressedColor = new Color(0.8f, 0.75f, 0.65f, 1f);
                colors.selectedColor = Color.white;
                colors.colorMultiplier = 1f;
                button.colors = colors;
            }
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            string name = e.Name;
            // control.ini sound_mouseDown (SE3001 tabs/pages, SE3002 state buttons); wn_3dwnd.dll plays SE3018 for plain buttons
            string sound = e.Get("sound_mouseDown") ?? e.Get("sound_mousedown") ?? e.Get("SOUND_MOUSEDOWN") ?? "SE3018";
            button.onClick.AddListener(() => { Audio.VcoAudio.Click(sound); window.RaiseClick(name); });
            if (e.Caption.Length > 0) AddText(go, e, lib, e.Caption, TextAnchor.MiddleCenter);
        }

        static void MakeInput(GameObject go, UiElement e, UiLibrary lib, VcoWindow window)
        {
            var image = go.GetComponent<Image>();
            if (image == null)
            {
                image = go.AddComponent<Image>();
                image.color = new Color(0, 0, 0, 0);
            }
            image.raycastTarget = true;
            var text = AddText(go, e, lib, string.Empty, e.Kind == UiControlKind.Edit ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft);
            text.supportRichText = false;
            var trt = text.rectTransform;
            trt.offsetMin = new Vector2(Mathf.Max(e.TextLeft, 4), 1);
            trt.offsetMax = new Vector2(-3, -Mathf.Max(e.TextTop, 1));
            if (e.Kind == UiControlKind.Edit) text.horizontalOverflow = HorizontalWrapMode.Wrap;
            var input = go.AddComponent<InputField>();
            input.textComponent = text;
            input.targetGraphic = image;
            input.characterLimit = e.MaxChars > 0 ? e.MaxChars : 0;
            input.contentType = e.Password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.lineType = e.Kind == UiControlKind.Edit ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            input.caretColor = text.color;
            input.customCaretColor = true;
            input.selectionColor = new Color(0.9f, 0.7f, 0.3f, 0.45f);
            string name = e.Name;
            input.onEndEdit.AddListener(value => window.RaiseSubmit(name, value));
        }

        static Text AddText(GameObject owner, UiElement e, UiLibrary lib, string content, TextAnchor anchor)
        {
            var go = new GameObject("text", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(owner.transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(e.TextLeft, 0);
            rt.offsetMax = new Vector2(0, -e.TextTop);
            var text = go.AddComponent<Text>();
            // the control's fonts.ini face (ST12 / DIALOG / ST16) rasterised as the original does (VcoFonts)
            VcoFonts.Apply(text, VcoFonts.FromName(e.Font));
            text.color = ToColor(e.CaptionColor);
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content ?? string.Empty;
            // no drop shadow: fonts.ini [ST12]/[ST16]/[DIALOG] have ";Shadow" commented out (component kept, disabled,
            // for code that looks it up)
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.85f);
            shadow.effectDistance = new Vector2(1, -1);
            shadow.enabled = false;
            // captions of sized controls are cut with ".." like the original (full text on hover)
            // static labels too (booth "Goods to be sold earn at l.."), not input text (MakeInput passes no content)
            if (e.Width > 8 && (anchor != TextAnchor.UpperLeft || (e.Kind == UiControlKind.Label && !string.IsNullOrEmpty(content))))
                FitText.Apply(text, e.Width - e.TextLeft - 2);
            return text;
        }

        public static Color ToColor(uint argb) =>
            new Color32((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));
    }
}

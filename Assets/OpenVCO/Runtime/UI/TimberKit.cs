using System;
using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// What the windows of ship's timber are made of: the carved frame, the wooden ground, the name board with the portrait, the
    /// sheet of parchment, and the letters on them (<see cref="ConversationView"/>, <see cref="TimberMarket"/>). The pictures are
    /// our own; the portrait and its frame come from the player's 0.70 install.
    /// </summary>
    static class TimberKit
    {
        public const float Inner = 17, Head = 58;

        /// <summary>The ground, its shadow, the name board and the frame around a window of this size.</summary>
        public static void Frame(RectTransform body, float width, float height, Entity npc, string place)
        {
            var ground = Picture(body, "ground", Inner, Inner, width - 2 * Inner, height - 2 * Inner, "panel");
            ground.uvRect = new Rect(0, 1 - (height - 2 * Inner) / 168f, 1, (height - 2 * Inner) / 168f);
            ground.transform.SetAsFirstSibling();
            var shadow = Sliced(body, "shadow", -20, -14, width + 44, height + 42, "OpenVCO/BountyBoard/shadow", 40);
            shadow.transform.SetAsFirstSibling();
            if (place != null) Header(body, width, npc, place);
        }

        static void Header(RectTransform body, float width, Entity npc, string place)
        {
            var face = npc != null ? VcoUi.Sprites.Icon(npc.Int("Photo", npc.Model)) : null;
            float px = Inner + 9, py = Inner + 1;
            UiKit.Image(body, "well", px + 4, py + 4, 48, 48, UiStyle.White, new Color32(24, 18, 14, 255));
            if (npc != null)
            {
                var portrait = UiKit.Image(body, "portrait", px + 5, py + 5, 46, 46, face, face != null ? Color.white : Color.clear);
                CreaturePortraits.Fill(portrait, npc.Int("Photo", npc.Model), npc.Model);
            }
            var frame = VcoUi.Sprites.Sub("part003", 4, 60, 58, 114);
            if (frame != null) UiKit.Image(body, "portraitFrame", px, py, 56, 56, frame);
            float nx = Inner + 69, nw = width - 140;
            Picture(body, "plank", nx, Inner + 6, nw, 46, "name");
            var name = Write(body, nx + 20, Inner + 9, nw - 40, 23, npc != null ? Loc.Tr(npc.Shown) : "", 21, Color.white, TextAnchor.MiddleCenter, true, "lblTitle", heading: true);
            Smaller(name, nw - 40, 14);
            name.gameObject.AddComponent<TextGradient>();
            Outlined(name);
            string trade = npc != null && npc.NpcTitle.Trim().Length > 0 ? Loc.Tr(npc.NpcTitle.Trim()) : "";
            if (trade == name.text) trade = "";
            var line = Write(body, nx + 14, Inner + 32, nw - 28, 16, trade.Length > 0 && place.Length > 0 && trade.IndexOf(place, System.StringComparison.OrdinalIgnoreCase) < 0 ? trade + ", " + place : trade.Length > 0 ? trade : place, 13, new Color32(236, 217, 172, 255), TextAnchor.MiddleCenter, false, "trade");
            if (line.preferredWidth > nw - 28 && trade.Length > 0) line.text = trade;
            Smaller(line, nw - 28, 10);
            Outlined(line);
        }

        /// <summary>A name board without a portrait, for windows that belong to nobody.</summary>
        public static void Title(RectTransform body, float width, string words)
        {
            const float x = Inner + 8;
            float w = width - 2 * x;
            Picture(body, "plank", x, Inner + 5, w, 42, "name");
            var name = Write(body, x + 20, Inner + 5, w - 40, 42, words, 20, Color.white, TextAnchor.MiddleCenter, true, "lblTitle", heading: true);
            Smaller(name, w - 40, 13);
            name.gameObject.AddComponent<TextGradient>();
            Outlined(name);
        }

        /// <summary>The beams with their carved corners, drawn over everything else.</summary>
        public static void Timber(RectTransform body, float width, float height)
        {
            float tall = height - 238;
            foreach (bool left in new[] { true, false })
                if (tall > 0) Picture(body, "side", left ? 0 : width - 17, 119, 17, tall, left ? "side-left" : "side-right").uvRect = new Rect(0, 1 - tall / 192f, 1, tall / 192f);
            Beam(body, "top", width, -30);
            Beam(body, "bottom", width, height - 120);
        }

        /// <summary>A beam with its two corners at their own size; only the plain middle is as long as the window needs.</summary>
        static void Beam(RectTransform body, string art, float width, float y)
        {
            const float Drawn = 556;
            float all = width + 60, end = Mathf.Min(Drawn / 2, all / 2), middle = all - 2 * end;
            Picture(body, art, -30, y, end, 150, art).uvRect = new Rect(0, 0, end / Drawn, 1);
            Picture(body, art, -30 + end + middle, y, end, 150, art).uvRect = new Rect(1 - end / Drawn, 0, end / Drawn, 1);
            if (middle > 0) Picture(body, art, -30 + end, y, middle, 150, art).uvRect = new Rect(0.5f - middle / 2 / Drawn, 0, middle / Drawn, 1);
        }

        /// <summary>The X at the end of the name board; after the frame, so that it lies on top.</summary>
        public static void Close(RectTransform body, float width, Action go, string tip)
        {
            var close = Picture(body, "btnClose", width - Inner - 32, Inner + 16, 26, 26, "close");
            close.raycastTarget = true;
            var x = close.gameObject.AddComponent<Button>();
            x.targetGraphic = close;
            x.navigation = new Navigation { mode = Navigation.Mode.None };
            x.onClick.AddListener(() => go());
            UiTooltip.Attach(close, () => Loc.Tr(tip));
        }

        /// <summary>A wooden board to click on, with room for words and pictures that move with it.</summary>
        public sealed class Plank
        {
            public RawImage Face;
            public RectTransform Words;
            public AnswerBoard Answer;
            public string Size;

            public void Lay(Text text, Text note, Action go)
            {
                Answer.Set(Face, null, Words, text, note, null, Size, false, Answer.Chosen); // a row is marked before its words are laid
                Answer.Hover = on => Answer.Lit = on;
                Answer.Go = go;
            }
        }

        public static Plank Board(RectTransform parent, string name, float x, float y, float w, float h, string size)
        {
            var face = Picture(parent, name, x, y, w, h, size);
            face.raycastTarget = true;
            return new Plank { Face = face, Words = UiKit.Stretch(face.transform, "words"), Answer = face.gameObject.AddComponent<AnswerBoard>(), Size = size };
        }

        /// <summary>A board with one word in its middle: Back, Yes, Cancel.</summary>
        public static Plank Button(RectTransform parent, string name, float x, float y, float w, float h, string words, Action go)
        {
            var board = Board(parent, name, x, y, w, h, "half");
            var word = Write(board.Words, 6, 0, w - 12, h, words, 17, new Color32(246, 230, 187, 255), TextAnchor.MiddleCenter);
            Smaller(word, w - 12, 11);
            Outlined(word);
            board.Lay(word, null, go);
            return board;
        }

        /// <summary>The boards of a window in the order the arrow keys go through them.</summary>
        public sealed class BoardKeys
        {
            readonly List<(AnswerBoard Board, Action Go)> _all = new List<(AnswerBoard, Action)>();
            public int At = -1;
            public int Count => _all.Count;

            int _laid;

            public void Clear() { _all.Clear(); At = -1; _laid++; }

            public void Add(AnswerBoard board, Action go)
            {
                int mine = _all.Count, laid = _laid;
                var before = board.Hover;
                board.Hover = on => { if (laid != _laid) return; /* a row of the page before, on its way out */ if (on) { if (At >= 0 && At < _all.Count && At != mine) _all[At].Board.Lit = false; At = mine; } before?.Invoke(on); if (!on && At == mine) At = -1; };
                _all.Add((board, go));
            }

            public void Light(int at)
            {
                if (At >= 0 && At < _all.Count) _all[At].Board.Hover?.Invoke(false);
                if (at >= 0 && at < _all.Count) { _all[at].Board.Hover?.Invoke(true); At = at; }
            }

            public bool Press(string key)
            {
                if (_all.Count == 0) return false;
                if (key == "enter")
                {
                    if (At < 0) return false; // the chat's key, as long as nothing is lit
                    _all[At].Go?.Invoke();
                    return true;
                }
                if (key != "up" && key != "down") return false;
                int step = key == "down" ? 1 : -1, at = At < 0 ? (step > 0 ? -1 : 0) : At;
                for (int i = 0; i < _all.Count; i++)
                {
                    at = (at + step + _all.Count) % _all.Count;
                    if (!_all[at].Board.Off) break;
                }
                Light(at);
                return true;
            }
        }

        /// <summary>A scroll bar in the timber; at runs from 0 (top) to 1.</summary>
        public static Scrollbar Track(RectTransform parent, float x, float y, float high, Action<float> at)
        {
            var track = Picture(parent, "track", x, y, 13, high, "track");
            track.uvRect = new Rect(0, 0, 1, high / 96f);
            track.raycastTarget = true;
            var slide = UiKit.Stretch(track.transform, "slide", 0, 2, 0, 2);
            var handle = UiKit.Image(slide, "handle", 0, 0, 0, 0, UiStyle.White, new Color32(176, 128, 48, 255), true);
            handle.rectTransform.offsetMin = new Vector2(2, 0);
            handle.rectTransform.offsetMax = new Vector2(-2, 0);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.TopToBottom;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            bar.onValueChanged.AddListener(v => at(v));
            return bar;
        }

        /// <summary>Shows where a list of so many rows stands; hidden when all of them are in sight.</summary>
        public static void Follow(Scrollbar bar, int row, int seen, int all)
        {
            if (bar == null) return;
            bar.gameObject.SetActive(all > seen);
            if (all <= seen) return;
            bar.size = seen / (float)all;
            bar.SetValueWithoutNotify(row / (float)(all - seen));
        }

        /// <summary>The mouse wheel over a window.</summary>
        public sealed class Wheel : MonoBehaviour, UnityEngine.EventSystems.IScrollHandler
        {
            public Action<int> Turn;
            public void OnScroll(UnityEngine.EventSystems.PointerEventData e) { if (e.scrollDelta.y != 0) Turn(e.scrollDelta.y > 0 ? -1 : 1); }
        }

        /// <summary>An empty window that takes the pointer; the timber is laid on it.</summary>
        public static VcoWindow Bare(string name, float width, float height, float x, float y)
        {
            var w = UiKit.Panel(name, "", width, height, x, y, false);
            foreach (Transform child in w.transform) child.gameObject.SetActive(false);
            // clicks on the window are not clicks on the world behind it
            UiKit.Paint(w.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            return w;
        }

        /// <summary>A box to type in, with letters as large as those around it.</summary>
        public static InputField Entry(RectTransform parent, string name, float x, float y, float w, bool number, int limit)
        {
            var input = UiKit.Input(parent, x, y, w, 30, limit: limit, name: name);
            if (number) input.contentType = InputField.ContentType.IntegerNumber;
            input.textComponent.fontSize = 17;
            // a dark well with a brass edge; the original's own box is too faint on timber
            if (input.targetGraphic is Image face) { face.sprite = UiStyle.White; face.type = Image.Type.Simple; face.color = new Color32(18, 12, 8, 255); }
            var c = input.colors;
            c.normalColor = c.highlightedColor = c.selectedColor = c.pressedColor = Color.white;
            input.colors = c;
            var edge = new Color32(160, 116, 40, 255);
            UiKit.Image(input.transform, "edge", 0, 0, w, 1.5f, UiStyle.White, edge);
            UiKit.Image(input.transform, "edge", 0, 28.5f, w, 1.5f, UiStyle.White, edge);
            UiKit.Image(input.transform, "edge", 0, 0, 1.5f, 30, UiStyle.White, edge);
            UiKit.Image(input.transform, "edge", w - 1.5f, 0, 1.5f, 30, UiStyle.White, edge);
            return input;
        }

        static int _entered = -9;
        /// <summary>Enter answered a box in this frame: it is no longer the chat's key, nor the answer to a question it opened.</summary>
        public static bool Entered => Time.frameCount - _entered <= 1;

        /// <summary>What Enter does in a box for typing.</summary>
        public static void OnEnter(InputField box, Action go) => box.onSubmit.AddListener(_ => { _entered = Time.frameCount; go(); });

        /// <summary>A whole row is its item cell: clicks, right clicks and dropped articles go to the cell.</summary>
        public sealed class RowCell : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler, UnityEngine.EventSystems.IDropHandler
        {
            public ItemSlot Cell;
            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData e) => Cell.OnPointerClick(e);
            public void OnDrop(UnityEngine.EventSystems.PointerEventData e) => Cell.OnDrop(e);
        }

        /// <summary>The parchment with its gilt edge.</summary>
        public static void Sheet(RectTransform paper, float w, float h)
        {
            var edge = UiKit.Node(paper, "edge", 0, 0, w, h);
            edge.SetAsFirstSibling();
            foreach (var (grow, colour) in new[] { (3.5f, new Color32(26, 13, 4, 255)), (2.5f, new Color32(168, 122, 34, 255)), (1f, new Color32(26, 13, 4, 255)) })
                UiKit.Image(edge, "line", -grow, -grow, w + 2 * grow, h + 2 * grow, UiStyle.White, colour);
            Picture(edge, "sheet", 0, 0, w, h, "paper").uvRect = new Rect(0, 1 - h / 256f, w / 462f, h / 256f);
            Sliced(edge, "shade", 0, 0, w, h, "OpenVCO/Conversation/shade", 24);
        }

        static readonly Dictionary<string, Texture2D> Art = new Dictionary<string, Texture2D>();
        internal static Texture2D Texture(string name)
        {
            if (Art.TryGetValue(name, out var t) && t != null) return t;
            return Art[name] = Resources.Load<Texture2D>(name.Contains("/") ? name : "OpenVCO/Conversation/" + name);
        }

        internal static RawImage Picture(Transform parent, string name, float x, float y, float w, float h, string art)
        {
            var img = UiKit.Node(parent, name, x, y, w, h).gameObject.AddComponent<RawImage>();
            img.texture = Texture(art);
            img.raycastTarget = false;
            return img;
        }

        static readonly Dictionary<string, Sprite> Slices = new Dictionary<string, Sprite>();
        internal static Image Sliced(Transform parent, string name, float x, float y, float w, float h, string art, float border)
        {
            var t = Texture(art);
            if (t != null && (!Slices.TryGetValue(art, out var s) || s == null))
                Slices[art] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * Mathf.Min(border, t.height / 2f - 2));
            return UiKit.Image(parent, name, x, y, w, h, t != null ? Slices[art] : null, t != null ? Color.white : new Color(0, 0, 0, 0));
        }

        static Font _serif, _roman, _sans, _brush;
        internal static Font Face(bool heading)
        {
            if (!Loc.Cjk)
            {
                if (heading) return _roman != null ? _roman : _roman = Font.CreateDynamicFontFromOSFont(new[] { "Palatino Linotype", "Georgia", "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 16);
                return _serif != null ? _serif : _serif = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Palatino Linotype", "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 16);
            }
            if (_sans == null) _sans = Resources.Load<Font>("OpenVCO/Fonts/NotoSansSC-Regular");
            if (_sans == null) _sans = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimSun", "Arial Unicode MS" }, 16);
            if (!heading) return _sans;
            if (_brush == null) _brush = Array.IndexOf(Font.GetOSInstalledFontNames(), "KaiTi") >= 0 ? Font.CreateDynamicFontFromOSFont("KaiTi", 16) : _sans;
            return _brush;
        }

        /// <summary>"40 %" is never torn onto two lines (German, French, Spanish and English put a blank before the sign).</summary>
        internal static string Unbroken(string words) => words == null ? "" : words.IndexOf(" %", System.StringComparison.Ordinal) < 0 ? words : words.Replace(" %", "\u00A0%");

        internal static Text Write(RectTransform parent, float x, float y, float w, float h, string words, int size, Color colour, TextAnchor anchor, bool bold = false,
            string name = "text", bool heading = false, float pitch = 0)
        {
            var go = UiKit.Node(parent, name, x, y, w, h).gameObject;
            go.AddComponent<LocDone>(); // every word here comes translated
            var t = go.AddComponent<Text>();
            t.font = Face(heading);
            t.fontSize = size;
            t.fontStyle = bold && !Loc.Cjk ? FontStyle.Bold : FontStyle.Normal;
            t.color = colour;
            t.alignment = anchor;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = pitch > 0 ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (pitch > 0) t.lineSpacing = pitch / (size * Mathf.Max(0.8f, t.font.lineHeight / (float)Mathf.Max(1, t.font.fontSize)));
            t.text = Unbroken(words);
            // dark letters on light paper come out thin and pale (the game blends in linear light): laid down again, they are ink
            if (colour.a > 0.5f && colour.grayscale < 0.45f)
                for (int i = bold ? 1 : 0; i < 2; i++)
                {
                    var again = go.AddComponent<Shadow>();
                    again.effectColor = colour;
                    again.effectDistance = Vector2.zero;
                }
            return t;
        }

        /// <summary>A paragraph as wide as given; returns the y below it.</summary>
        internal static float Wrapped(RectTransform p, float x, float y, float w, string words, int size, float pitch, Color colour, bool bold = false, string name = "text")
        {
            var t = Write(p, x, y, w, pitch, words, size, colour, TextAnchor.UpperLeft, bold, name, name == "heading", pitch);
            var gen = t.cachedTextGeneratorForLayout;
            gen.Populate(t.text.Length == 0 ? " " : t.text, t.GetGenerationSettings(new Vector2(w, 0)));
            float h = Mathf.Max(1, gen.lineCount) * pitch;
            t.rectTransform.sizeDelta = new Vector2(w, h);
            return y + h;
        }

        /// <summary>Makes a caption that is too wide smaller, by whole sizes and never below the least: a fixed number of steps.</summary>
        internal static void Smaller(Text t, float width, int least)
        {
            var fit = t.GetGenerationSettings(Vector2.zero);
            fit.horizontalOverflow = HorizontalWrapMode.Overflow;
            float wide = t.cachedTextGeneratorForLayout.GetPreferredWidth(t.text, fit) / t.pixelsPerUnit;
            if (wide > width) t.fontSize = Mathf.Max(least, Mathf.FloorToInt(t.fontSize * width / wide));
        }

        internal static void Outlined(Text t)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.07f, 0.03f, 0.01f, 0.85f);
            o.effectDistance = new Vector2(1, -1);
        }
    }
}

using System.Collections.Generic;
using OpenVCO.UI;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Speech bubbles over townsfolk (OpenVCO addition, docs/city-life.md): the look of the NPC / player bubbles of
    /// <see cref="WorldLabels"/> (white rounded part003 box with its tail, black 12 px text wrapped at ~100 px), but anchored to
    /// a transform, since townsfolk are no server entities. Own overlay canvas, one bubble per speaker.
    /// </summary>
    public sealed class TownBubbles : MonoBehaviour
    {
        sealed class Bubble { public Transform Anchor; public float Height; public RectTransform Box; public Text Text; public float Until; }

        static TownBubbles _instance;
        readonly List<Bubble> _bubbles = new List<Bubble>();
        Canvas _canvas;
        RectTransform _root;

        static TownBubbles Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("[OpenVCO TownBubbles]", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<TownBubbles>();
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 49;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(VcoUiBuilder.ReferenceWidth, VcoUiBuilder.ReferenceHeight);
            scaler.matchWidthOrHeight = 1f;
            _instance._canvas = canvas;
            _instance._root = (RectTransform)go.transform;
            return _instance;
        }

        /// <summary>Shows text over the anchor (height m above its origin) for seconds; replaces the anchor's bubble.</summary>
        public static void Say(Transform anchor, float height, string text, float seconds = 5f)
        {
            if (anchor == null || string.IsNullOrEmpty(text)) return;
            var w = Ensure();
            Bubble b = null;
            foreach (var x in w._bubbles) if (x.Anchor == anchor) b = x;
            if (b == null)
            {
                foreach (var x in w._bubbles) if (x.Anchor == null) { b = x; break; }
                if (b == null) { b = new Bubble(); w.Make(b); w._bubbles.Add(b); }
                b.Anchor = anchor;
            }
            b.Height = height;
            b.Text.text = text.Replace("<", "\u2039").Replace(">", "\u203a");
            var le = b.Text.GetComponent<LayoutElement>();
            le.preferredWidth = Mathf.Min(b.Text.preferredWidth, 100f);
            b.Text.horizontalOverflow = b.Text.preferredWidth > 100f ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            b.Until = Time.time + seconds;
            b.Box.gameObject.SetActive(false);
        }

        /// <summary>Drops every bubble (scene change).</summary>
        public static void Clear()
        {
            if (_instance == null) return;
            foreach (var b in _instance._bubbles) { b.Anchor = null; b.Box.gameObject.SetActive(false); }
        }

        void Make(Bubble b)
        {
            var box = UiKit.Node(_root, "town bubble", 0, 0, 120, 40);
            box.anchorMin = box.anchorMax = Vector2.zero;
            box.pivot = new Vector2(0.5f, 0f);
            var bg = UiKit.Paint(box.gameObject, BubbleSprite, Color.white);
            bg.type = Image.Type.Sliced;
            var tail = UiKit.Image(box, "tail", 0, 0, 10, 8, VcoUi.Sprites.Sub("part003", 349, 109, 359, 117), Color.white);
            tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            tail.rectTransform.pivot = new Vector2(0.5f, 1f);
            tail.rectTransform.anchoredPosition = new Vector2(0, 2);
            var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(7, 7, 5, 6);
            layout.childControlWidth = layout.childControlHeight = true;
            var fit = box.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var tgo = new GameObject("text", typeof(RectTransform));
            tgo.transform.SetParent(box, false);
            b.Text = UiKit.Text(tgo, "", 12, Color.black, TextAnchor.UpperLeft, true);
            var shadow = tgo.GetComponent<Shadow>();
            if (shadow != null) Destroy(shadow);
            b.Text.lineSpacing = 1.35f;
            tgo.AddComponent<LayoutElement>();
            tail.transform.SetParent(box, false);
            tail.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            b.Box = box;
            box.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            float scale = _canvas != null && _canvas.scaleFactor > 0 ? _canvas.scaleFactor : 1f;
            foreach (var b in _bubbles)
            {
                if (b.Anchor == null || Time.time > b.Until || cam == null || VcoUi.HudHidden || !b.Anchor.gameObject.activeInHierarchy)
                {
                    if (Time.time > b.Until) b.Anchor = null;
                    b.Box.gameObject.SetActive(false);
                    continue;
                }
                Vector3 sp = cam.WorldToScreenPoint(b.Anchor.position + Vector3.up * b.Height);
                bool show = sp.z > 0.5f && sp.z < 60f;
                b.Box.gameObject.SetActive(show);
                if (show) b.Box.anchoredPosition = new Vector2(Mathf.Round(sp.x / scale), Mathf.Round(sp.y / scale) + 8f);
            }
        }

        static Sprite _bubble;
        static Sprite BubbleSprite
        {
            get
            {
                if (_bubble != null) return _bubble;
                var s = VcoUi.Sprites.Sub("part003", 330, 46, 438, 105);
                if (s == null) return _bubble = UiStyle.White;
                _bubble = Sprite.Create(s.texture, s.rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
                return _bubble;
            }
        }
    }
}

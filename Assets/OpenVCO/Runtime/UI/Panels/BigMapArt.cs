using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Shared parts of the two full-screen maps (SceneMapPanel, WorldMapPanel), after DlgBigMap.xml wndOperate: the 0.70
    /// control cluster top-left (frame Other_00000782 = part9 0,0-142,134, the brass ring with the compass rose and the
    /// spyglass; btn_bigmapswitch, the red X, at 47,29 closes the map; btn_bigmapadd "+" at 0,72 and btn_bigmapsub "-" at
    /// 96,72 zoom), BBO 1.9's extra btn_bigmapmypos at 48,107 (bigmapmypos_* = BBO part9 370,395-442,419, a ship icon:
    /// back to the player; the 0.70 part9 is empty there, so it comes from the BBO install or is left out), the
    /// interface_main.ini [publicmap] marker shapes, and the wheel / drag input of the map area.
    /// </summary>
    public static class BigMapArt
    {
        /// <summary>The thin line from a mark to a name that stands apart from it (ChartLabels.Tied); a name beside its mark has
        /// none. Hangs on the name, so it is hidden with it. <paramref name="corner"/> is the name's lower left corner relative to
        /// the middle of the mark, <paramref name="dot"/> half the mark's size.</summary>
        public static void Tie(Text name, Vector2 corner, float width, float dot)
        {
            var end = new Vector2(Mathf.Clamp(0f, corner.x, corner.x + width), Mathf.Clamp(0f, corner.y + 2f, corner.y + 10f));
            var line = name.transform.Find("tie") as RectTransform;
            float length = end.magnitude - dot - 1f;
            bool wanted = end.magnitude > dot + OpenVCO.Formats.Ui.ChartLabels.Tied;
            if (line != null) line.gameObject.SetActive(wanted);
            if (!wanted) return;
            if (line == null)
            {
                line = UiKit.Image(name.rectTransform, "tie", 0, 0, 1, 1, UiStyle.White, new Color(1f, 0.93f, 0.75f, 0.65f)).rectTransform;
                line.anchorMin = line.anchorMax = new Vector2(0f, 1f);
                line.pivot = new Vector2(0f, 0.5f);
            }
            var way = end.normalized;
            // the name's node is 14 high with the 12 px of text in its middle: its top left corner is (corner.x, corner.y + 13)
            line.anchoredPosition = way * dot - new Vector2(corner.x, corner.y + 13f);
            line.sizeDelta = new Vector2(length, 1f);
            line.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
        }

        /// <summary>The control cluster on its own node (top-left corner of the parent), for a window built in code.</summary>
        public static RectTransform Cluster(Transform parent, Action close, Action zoomIn, Action zoomOut, Action myPosition)
        {
            var op = UiKit.Node(parent, "wndOperate", 0, 0, 142, 134);
            var frame = VcoUi.Sprites.Draw("Other_00000782");
            if (frame != null) UiKit.Paint(op.gameObject, frame, Color.white, true);
            Button(op, 47, 29, "bigmapswitch", "X", close, "btn_bigmapswitch", "Close the map");
            Button(op, 0, 72, "bigmapadd", "+", zoomIn, "btn_bigmapadd", "Zoom in");
            Button(op, 96, 72, "bigmapsub", "-", zoomOut, "btn_bigmapsub", "Zoom out");
            AddMyPosition(op, myPosition);
            return op;
        }

        static void Button(Transform parent, float x, float y, string art, string caption, Action onClick, string name, string tip)
        {
            var b = UiKit.ArtButton(parent, x, y, art + "_normal", art + "_into", art + "_down", art + "_normal", caption, onClick, name);
            UiTooltip.Attach(b, "<color=" + UiTooltip.Yellow + ">" + tip + "</color>");
        }

        /// <summary>BBO's "my position" button at 48,107 of the cluster (null when no BBO install has the picture).</summary>
        public static Button AddMyPosition(Transform cluster, Action onClick)
        {
            if (cluster == null) return null;
            var normal = VcoUi.Sprites.BboSub("part9", 370, 395, 394, 419);
            if (normal == null) return null;
            var over = VcoUi.Sprites.BboSub("part9", 394, 395, 418, 419);
            var down = VcoUi.Sprites.BboSub("part9", 418, 395, 442, 419);
            var img = UiKit.Image(cluster, "btn_bigmapmypos", 48, 107, 24, 24, normal, Color.white, true);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState { highlightedSprite = over ?? normal, pressedSprite = down ?? over ?? normal, disabledSprite = normal };
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            b.onClick.AddListener(() => Audio.VcoAudio.Click("SE3018"));
            if (onClick != null) b.onClick.AddListener(() => onClick());
            UiTooltip.Attach(b, "<color=" + UiTooltip.Yellow + ">My position</color>");
            return b;
        }

        /// <summary>Zoom steps of a map: 1x (the whole map) and doublings up to the map ini's MaxScale (2 when absent;
        /// 0.70 captures of a town map show two steps, fit and 2x, and the inis that set MaxScale set 4).</summary>
        public static int MaxLevel(int scene)
        {
            float max = UiText.IniOf("map/" + scene + ".ini")?.Global.GetFloat("MaxScale", 2f) ?? 2f;
            return Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(2f, max), 2f)), 1, 4);
        }

        public sealed class Shape { public Sprite Sprite; public float W = 6, H = 6; public Color Color = Color.white; public bool Rotate; }

        /// <summary>The dot of a plant, or of ore, stone and timber (GatherDots).</summary>
        public static Shape GatherShape(GatherDots.Kind kind) => new Shape { Sprite = HudArt.GatherDot(kind), W = GatherDots.Size, H = GatherDots.Size };

        static Dictionary<int, Shape> _shapes;

        /// <summary>interface_main.ini [publicmap] marker shapes by object kind (as the minimap draws them): a picture from
        /// an interface texture (turned with the heading when Eddy = 1) or a filled rect in an ARGB colour. Land NPCs are
        /// type 3 (6x6, 235,230,220: the white dots), players type 2 (6x6, 245,220,70).</summary>
        public static Dictionary<int, Shape> Shapes
        {
            get
            {
                if (_shapes != null) return _shapes;
                var shapes = new Dictionary<int, Shape>();
                var s = UiText.IniOf("interface_main.ini")?.GetSection("publicmap");
                if (s == null) return shapes; // the install is not loaded yet: try again next time
                int count = s.GetInt("shape_count", 0);
                for (int i = 0; i < count; i++)
                {
                    int? type = s.GetInt(i + ".type");
                    if (type == null) continue;
                    var rect = Ints(s.Get(i + ".rect"));
                    if (rect == null || rect.Length < 4) continue;
                    var shape = new Shape { W = rect[2] - rect[0], H = rect[3] - rect[1], Rotate = s.GetInt(i + ".Eddy", 0) != 0 };
                    string image = s.Get(i + ".image");
                    if (!string.IsNullOrEmpty(image))
                    {
                        shape.Sprite = InterfaceSprite(image, rect);
                        if (shape.Sprite == null) continue;
                    }
                    else
                    {
                        var c = Ints(s.Get(i + ".color"));
                        if (c == null || c.Length < 4) continue;
                        shape.Color = new Color32((byte)c[1], (byte)c[2], (byte)c[3], (byte)c[0]);
                    }
                    shapes[type.Value] = shape;
                }
                return _shapes = shapes;
            }
        }

        /// <summary>A sprite from an ini "interface\\part9.tga" style image name and a left,top,right,bottom rect.</summary>
        public static Sprite InterfaceSprite(string image, int[] rect)
        {
            if (string.IsNullOrEmpty(image) || rect == null || rect.Length < 4) return null;
            string tex = image.Replace("\\\\", "\\").Replace('\\', '/');
            int slash = tex.LastIndexOf('/');
            tex = slash >= 0 ? tex.Substring(slash + 1) : tex;
            int dot = tex.LastIndexOf('.');
            if (dot > 0) tex = tex.Substring(0, dot);
            return VcoUi.Sprites.Sub(tex, rect[0], rect[1], rect[2], rect[3]);
        }

        public static int[] Ints(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var p = v.Split(',');
            var r = new int[p.Length];
            for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i])) return null;
            return r;
        }
    }

    /// <summary>Mouse wheel and drag over a map area (a transparent raycast target): the wheel zooms about the cursor and
    /// a left drag pans a zoomed map. Clicks on marks below still go to their buttons.</summary>
    public sealed class BigMapInput : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        /// <summary>A click that was no drag: the place, and whether it was the right button.</summary>
        public Action<Vector2, bool> Click;
        public Action<Vector2, float> Wheel;
        public Action<Vector2, Vector2> Drag;
        bool _dragging;

        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) > 0.01f) Wheel?.Invoke(e.position, Mathf.Sign(e.scrollDelta.y));
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Middle || (e.position - e.pressPosition).sqrMagnitude > 64f) return;
            Click?.Invoke(e.position, e.button == PointerEventData.InputButton.Right);
        }

        public void OnBeginDrag(PointerEventData e) { _dragging = e.button == PointerEventData.InputButton.Left; }

        public void OnDrag(PointerEventData e)
        {
            if (_dragging) Drag?.Invoke(e.position - e.delta, e.position);
        }

        public void OnEndDrag(PointerEventData e) { _dragging = false; }
    }
}

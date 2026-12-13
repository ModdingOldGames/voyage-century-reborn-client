using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The treasure map window dlgTreasureMap (UI/main/dlg/dlgTreasureMap.xml, 250 x 232 at 388, 268): the parchment
    /// background draw.ini TreasureMap_N (part004.tga; 0..3 one per kind of map piece), the ImageBox
    /// "TreasureMap" 164 x 122 at (42, 55) showing the part of the scene map (interface/map/SCENE.bmp, extent from
    /// map/SCENE.ini centerx/centerz/width/height) around the treasure with the yellow mark Treasure_Point on it,
    /// lbllevel the map level and lbladdress the scene name - the latter only when the map tells its place (level 1, or
    /// read by an authenticator). UILogic_Main 0.70 names the same parts (TreasureMap_%d, MapMaterial, TreasureScene,
    /// TreasureX, TreasureZ, SceneName, lbllevel, lbladdress) [RE, strings only]; the server opens it with the script line
    /// "TreasureMap level material scene x z known" (vco-server-emulator ClientSession.Treasure).
    /// The crop is one map pixel per screen pixel [estimate: the original's zoom is not established].
    /// </summary>
    public sealed class TreasureMapPanel : UiPanel, IUiInit
    {
        const float BoxX = 42, BoxY = 55, BoxW = 164, BoxH = 122;

        public int Level { get; private set; }
        public int Material { get; private set; }
        public int Scene { get; private set; }
        public float X { get; private set; }
        public float Z { get; private set; }
        public bool Known { get; private set; }

        RawImage _map;
        Image _point;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb != "TreasureMap") return;
                Show(cmd.Int(0, 1), cmd.Int(1, 0), cmd.Int(2, 0), Float(cmd.Word(3)), Float(cmd.Word(4)), cmd.Int(5, 0) != 0);
            };
        }

        static float Float(string word)
            => float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        public void Show(int level, int material, int scene, float x, float z, bool known)
        {
            Level = level;
            Material = Mathf.Clamp(material, 0, 3);
            Scene = scene;
            X = x;
            Z = z;
            Known = known;
            Show();
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgTreasureMap", 388, 268);
            if (w == null) w = UiKit.Panel("dlgTreasureMap", "Treasure Map", 250, 232, 388, 268);
            var t = w.transform;
            var box = t.Find("TreasureMap") as RectTransform;
            if (box == null) box = UiKit.Node(t, "TreasureMap", BoxX, BoxY, BoxW, BoxH);
            var mapNode = UiKit.Node(box, "scenemap", 0, 0, BoxW, BoxH);
            _map = mapNode.gameObject.AddComponent<RawImage>();
            _map.raycastTarget = false;
            // the window's own Treasure_Point (at 0, 0 in the XML) is drawn on the map instead
            var xmlPoint = t.Find("Treasure_Point");
            if (xmlPoint != null) xmlPoint.gameObject.SetActive(false);
            var point = VcoUi.Sprites.Draw("Treasure_Point");
            var pointNode = UiKit.Node(box, "point", 0, 0, point != null ? point.rect.width : 16, point != null ? point.rect.height : 17);
            pointNode.pivot = new Vector2(0.5f, 0.5f);
            _point = pointNode.gameObject.AddComponent<Image>();
            _point.sprite = point;
            _point.color = point != null ? Color.white : new Color32(255, 220, 0, 255);
            _point.raycastTarget = false;
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var t = Window.transform;
            var background = VcoUi.Sprites.Draw("TreasureMap_" + Material);
            var image = Window.GetComponent<Image>();
            if (background != null && image != null) image.sprite = background;
            SetLabel(t, "lbllevel", Level.ToString(CultureInfo.InvariantCulture));
            SetLabel(t, "lbladdress", Known ? UiData.SceneName(Scene) : "");

            // the scene map around the treasure, the mark on the treasure (centred unless the map's edge is near)
            var ini = UiText.IniOf("map/" + Scene + ".ini");
            var sprite = VcoUi.Sprites.Map(Scene);
            Vector2 mark = new Vector2(BoxW / 2, BoxH / 2);
            if (ini != null && sprite != null)
            {
                var g = ini.Global;
                float cx = g.GetFloat("centerx", 0), cz = g.GetFloat("centerz", 0);
                float mw = Mathf.Max(1, g.GetFloat("width", 1)), mh = Mathf.Max(1, g.GetFloat("height", 1));
                Texture texture = sprite.texture;
                float su = Mathf.Min(1f, BoxW / Mathf.Max(1, texture.width)), sv = Mathf.Min(1f, BoxH / Mathf.Max(1, texture.height));
                Vector2 uv = UiData.MapUv(X, Z, cx, cz, mw, mh);
                float u0 = Mathf.Clamp(uv.x - su / 2, 0, 1 - su), v0 = Mathf.Clamp(uv.y - sv / 2, 0, 1 - sv);
                _map.texture = texture;
                _map.uvRect = new Rect(u0, v0, su, sv);
                _map.color = Color.white;
                mark = new Vector2((uv.x - u0) / su * BoxW, (1f - (uv.y - v0) / sv) * BoxH);
            }
            else
            {
                _map.texture = null;
                _map.color = new Color(0, 0, 0, 0);
            }
            var rt = _point.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(Mathf.Clamp(mark.x, 0, BoxW), -Mathf.Clamp(mark.y, 0, BoxH));
        }

        static void SetLabel(Transform t, string name, string text)
        {
            var node = t.Find(name);
            if (node == null) return;
            var label = node.GetComponentInChildren<Text>(true) ?? Interact.Caption(node, "", Color.white);
            label.text = text;
            if (name == "lbladdress")
            {
                // tamode 1: centred across the window
                var r = (RectTransform)node;
                r.anchoredPosition = new Vector2(0, r.anchoredPosition.y);
                r.sizeDelta = new Vector2(250, Mathf.Max(16, r.sizeDelta.y));
                label.alignment = TextAnchor.UpperCenter;
            }
        }
    }
}

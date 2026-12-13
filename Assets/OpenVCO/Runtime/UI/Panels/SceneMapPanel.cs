using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Overall map (Ctrl+M or the minimap scroll): as in the 2007 client, a full-screen orthographic top-down render of the
    /// current scene (a 768 px square with black bars, current lighting, so night maps are dark) with the scene's map marks
    /// (ini/window/map/&lt;scene&gt;.ini: exits and places, green), NPCs (orange, named when GAME FUNCTIONS "NPC names on
    /// the big map" is on), players (white squares) and the player (green arrow), a compass widget top-left with the red X
    /// and +/- (two zoom levels: fit and 2x around the player) and the coordinates at the bottom. Esc does not close it.
    /// The open ocean keeps the sea chart (WorldMapPanel).
    /// </summary>
    public sealed class SceneMapPanel : UiPanel
    {
        const int Size = 768;
        RawImage _image;
        RectTransform _content, _icons;
        Camera _cam;
        RenderTexture _rt;
        Bounds _bounds;
        int _scene;
        bool _zoomed;
        float _nextRender;
        Text _coords, _title;
        Image _self;
        readonly Dictionary<int, RectTransform> _dots = new Dictionary<int, RectTransform>();
        readonly List<(RectTransform Rt, Vector3 Pos)> _marks = new List<(RectTransform, Vector3)>();
        /// <summary>Set by the Find NPC picker's "Scene Map" button: the next NPC mark click starts Find NPC and closes the map.
        /// With the option on, a click on an NPC mark always starts it.</summary>
        public static bool PickNpc;
        Text _pickHint;

        /// <summary>Ctrl+M: the scene map on land and in ports, the sea chart on the open ocean.</summary>
        public static void Toggle(GameUi ui)
        {
            var c = UiData.Client;
            bool ocean = c != null && c.World.SceneId / 1000 == 1000;
            if (ocean) { ui.Panel<SceneMapPanel>().Hide(); ui.Panel<WorldMapPanel>().Toggle(); }
            else { ui.Panel<WorldMapPanel>().Hide(); ui.Panel<SceneMapPanel>().Toggle(); }
        }

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("sceneMap", "", 1024, 768, 0, 0, false);
            var rt = (RectTransform)w.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            w.Draggable = false;
            foreach (Transform child in w.transform) child.gameObject.SetActive(false); // no frame: black bars and the map
            UiKit.Paint(w.gameObject, UiStyle.White, Color.black, true);
            var view = UiKit.Stretch(w.transform, "viewport");
            view.gameObject.AddComponent<RectMask2D>();
            _content = UiKit.Node(view, "map", 0, 0, Size, Size);
            _content.anchorMin = _content.anchorMax = new Vector2(0.5f, 0.5f);
            _content.pivot = new Vector2(0.5f, 0.5f);
            _image = UiKit.Stretch(_content, "render").gameObject.AddComponent<RawImage>();
            _image.raycastTarget = false;
            _icons = UiKit.Stretch(_content, "icons");

            // compass widget (top-left): ring with N E S W, red X to close, red + / - for the two zoom levels
            var compass = UiKit.Node(w.transform, "compass", 14, 14, 110, 110);
            compass.anchorMin = compass.anchorMax = new Vector2(0, 1);
            UiKit.Image(compass, "ring", 0, 0, 110, 110, UiStyle.Circle, new Color(0.05f, 0.1f, 0.3f, 0.95f));
            UiKit.Image(compass, "inner", 18, 18, 74, 74, UiStyle.Circle, new Color(0.12f, 0.2f, 0.45f, 1f));
            string[] nesw = { "N", "E", "S", "W" };
            Vector2[] at = { new Vector2(47, 0), new Vector2(94, 46), new Vector2(47, 92), new Vector2(0, 46) };
            for (int i = 0; i < 4; i++) UiKit.Label(compass, at[i].x, at[i].y, 16, 16, nesw[i], 13, UiStyle.Gold, TextAnchor.MiddleCenter, nesw[i]);
            var red = new Color32(200, 30, 20, 255);
            Mini(compass, 44, 44, "X", () => w.RequestClose(), red, "btnClose");
            Mini(compass, 22, 76, "+", () => { _zoomed = true; _nextRender = 0; }, red, "btnAdd");
            Mini(compass, 66, 76, "-", () => { _zoomed = false; _nextRender = 0; }, red, "btnSub");
            _title = UiKit.Label(w.transform, 0, 10, 1024, 20, "", 15, UiStyle.Gold, TextAnchor.UpperCenter, "title");
            _title.rectTransform.anchorMin = new Vector2(0, 1); _title.rectTransform.anchorMax = new Vector2(1, 1);
            _title.rectTransform.sizeDelta = new Vector2(0, 20);
            _coords = UiKit.Label(w.transform, 0, 0, 300, 20, "", 15, Color.white, TextAnchor.MiddleCenter, "coords");
            _coords.rectTransform.anchorMin = _coords.rectTransform.anchorMax = new Vector2(0.5f, 0);
            _coords.rectTransform.pivot = new Vector2(0.5f, 0);
            _coords.rectTransform.anchoredPosition = new Vector2(0, 8);
            _pickHint = UiKit.Label(w.transform, 0, 34, 1024, 18, "Click an NPC mark: Find NPC walks there.", 13, new Color32(240, 220, 120, 255), TextAnchor.UpperCenter, "pickHint");
            _pickHint.rectTransform.anchorMin = new Vector2(0, 1); _pickHint.rectTransform.anchorMax = new Vector2(1, 1);
            _pickHint.rectTransform.sizeDelta = new Vector2(0, 18);
            _pickHint.raycastTarget = false;
            _self = UiKit.Image(_icons, "self", 0, 0, 16, 20, HudArt.Arrow, new Color(0.3f, 1f, 0.3f));
            _self.rectTransform.anchorMin = _self.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _self.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return w;
        }

        static void Mini(Transform parent, float x, float y, string caption, System.Action onClick, Color color, string name)
        {
            var b = UiKit.Button(parent, x, y, 22, 22, caption, onClick, name);
            var img = b.GetComponent<Image>();
            if (img != null) { img.sprite = UiStyle.Round; img.color = color; }
            var t = b.GetComponentInChildren<Text>();
            if (t != null) { t.color = Color.white; t.fontStyle = FontStyle.Bold; }
        }

        protected override void OnShow()
        {
            _scene = -1;
            _nextRender = 0;
        }

        protected override void OnHide()
        {
            PickNpc = false;
            if (_cam != null) _cam.enabled = false;
        }

        void Setup(GameClient c)
        {
            _scene = c.World.SceneId;
            // scene extent: the walk patch (what the player can reach), else 300 m around the player
            bool any = false;
            foreach (var ws in Object.FindObjectsByType<WalkSurface>())
            {
                var col = ws.GetComponent<Collider>();
                if (col == null) continue;
                if (!any) { _bounds = col.bounds; any = true; } else _bounds.Encapsulate(col.bounds);
            }
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            if (!any) _bounds = new Bounds(new Vector3(x, 0, z), new Vector3(600, 50, 600));
            foreach (var m in _marks) Object.Destroy(m.Rt.gameObject);
            _marks.Clear();
            var ini = UiText.IniOf("map/" + _scene + ".ini");
            if (ini != null)
            {
                var g = ini.Global;
                int count = g.GetInt("mark_count", 0);
                for (int i = 0; i < count; i++)
                {
                    float mx = g.GetFloat("mark" + i + ".x", float.NaN), mz = g.GetFloat("mark" + i + ".y", float.NaN);
                    if (float.IsNaN(mx) || float.IsNaN(mz)) continue;
                    string name = UiText.Get(g.Get("mark" + i + ".name") ?? "");
                    var mark = Icon("mark" + i, UiStyle.Circle, new Color(0.2f, 0.85f, 0.25f), 12, name, new Color32(120, 255, 120, 255));
                    _marks.Add((mark, new Vector3(mx, 0, mz)));
                }
            }
            _title.text = UiData.SceneName(_scene);
        }

        RectTransform Icon(string name, Sprite sprite, Color color, float size, string label, Color labelColor)
        {
            var rt = UiKit.Node(_icons, name, 0, 0, size, size);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            UiKit.Paint(rt.gameObject, sprite, color);
            if (!string.IsNullOrEmpty(label))
            {
                var t = UiKit.Label(rt, size + 2, -2, 200, 16, label, 11, labelColor, TextAnchor.UpperLeft, "label");
                t.gameObject.AddComponent<Shadow>().effectColor = Color.black;
            }
            return rt;
        }

        /// <summary>An NPC mark is a button (Find NPC, OpenVCO): a click walks there and opens his dialogue.</summary>
        void NpcClick(RectTransform dot, Entity e)
        {
            var img = dot.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            // a larger invisible hit area around the 10 px dot
            var hit = UiKit.Node(dot, "hit", -5, -5, 20, 20);
            UiKit.Paint(hit.gameObject, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
            var b = dot.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            int id = e.Id;
            b.onClick.AddListener(() =>
            {
                var c = UiData.Client;
                var target = c?.World.Find(id);
                if (target == null || !NpcFinderController.OptionOn) return;
                if (NpcFinderController.Instance.StartForEntity(target)) Hide();
            });
            string name = e.Name ?? "";
            UiTooltip.Attach(dot, () => NpcFinderController.OptionOn ? "<color=" + UiTooltip.Yellow + ">" + name + "</color>\nClick: Find NPC walks there" : name);
        }

        void EnsureCamera()
        {
            if (_cam != null) return;
            _rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "scene map" };
            var go = new GameObject("[OpenVCO scene map camera]");
            Object.DontDestroyOnLoad(go);
            _cam = go.AddComponent<Camera>();
            _cam.orthographic = true;
            _cam.targetTexture = _rt;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Color.black;
            _cam.cullingMask = ~((1 << 5) | (1 << 30)); // no UI, no paper doll
            _cam.enabled = false;
            _image.texture = _rt;
        }

        float Half => Mathf.Max(_bounds.extents.x, _bounds.extents.z) * (_zoomed ? 0.5f : 1f) + 2f;

        Vector3 Centre(GameClient c)
        {
            if (!_zoomed) return _bounds.center;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            return new Vector3(x, _bounds.center.y, z);
        }

        void Render(GameClient c)
        {
            EnsureCamera();
            var centre = Centre(c);
            _cam.orthographicSize = Half;
            _cam.transform.position = new Vector3(centre.x, _bounds.max.y + 300f, centre.z);
            // map up = north (+Z), like the minimap
            _cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _cam.nearClipPlane = 1f;
            _cam.farClipPlane = _bounds.size.y + 900f;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false; // the client's map is drawn without distance fog
            // nor the sky dome (the ground below the scene stays black)
            var sky = new List<Renderer>();
            foreach (var d in Object.FindObjectsByType<SkyDome>())
                foreach (var r in d.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; sky.Add(r); }
            try { _cam.Render(); }
            finally
            {
                RenderSettings.fog = fog;
                foreach (var r in sky) r.enabled = true;
            }
        }

        Vector2 ToMap(Vector3 world, Vector3 centre)
        {
            float half = Half;
            return new Vector2((world.x - centre.x) / half * (Size / 2f), (world.z - centre.z) / half * (Size / 2f));
        }

        public override void Tick()
        {
            var c = Client;
            if (c == null || Window == null) return;
            if (c.World.SceneId != _scene) { Setup(c); _nextRender = 0; }
            if (_pickHint != null) _pickHint.gameObject.SetActive(PickNpc && NpcFinderController.OptionOn);
            float size = Mathf.Min(((RectTransform)Window.transform).rect.height, Size);
            _content.sizeDelta = new Vector2(Size, Size);
            _content.localScale = Vector3.one * (size / Size);
            if (Time.unscaledTime >= _nextRender) { _nextRender = Time.unscaledTime + (_zoomed ? 0.5f : 2f); Render(c); }
            var centre = Centre(c);
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            _self.rectTransform.anchoredPosition = ToMap(new Vector3(x, 0, z), centre);
            var selfView = WorldController.Instance != null ? WorldController.Instance.ViewOf(c.World.Self.Id) : null;
            if (selfView != null) _self.rectTransform.localRotation = Quaternion.Euler(0, 0, -selfView.transform.eulerAngles.y);
            _self.rectTransform.SetAsLastSibling();
            foreach (var m in _marks) m.Rt.anchoredPosition = ToMap(m.Pos, centre);
            // NPCs and players
            var seen = new HashSet<int>();
            bool names = ClientConfig.Current.BigMapNames;
            foreach (var e in c.World.Entities.Values)
            {
                if (e.Id == c.World.Self.Id) continue;
                bool npc = e.Category == EntityCategory.Npc, player = e.Category == EntityCategory.Player;
                if (!npc && !player) continue;
                seen.Add(e.Id);
                if (!_dots.TryGetValue(e.Id, out var dot) || dot == null)
                {
                    dot = npc ? Icon("npc" + e.Id, UiStyle.Circle, new Color(1f, 0.55f, 0.1f), 10, names ? e.Name : null, new Color32(255, 200, 120, 255))
                              : Icon("pc" + e.Id, UiStyle.White, new Color(1f, 1f, 0.7f), 7, null, Color.white);
                    if (npc) NpcClick(dot, e);
                    _dots[e.Id] = dot;
                }
                var (ex, ez) = e.PositionAt(GameClient.Now);
                dot.anchoredPosition = ToMap(new Vector3(ex, 0, ez), centre);
            }
            var gone = new List<int>();
            foreach (var kv in _dots) if (!seen.Contains(kv.Key)) { if (kv.Value) Object.Destroy(kv.Value.gameObject); gone.Add(kv.Key); }
            foreach (int id in gone) _dots.Remove(id);
            _coords.text = x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " , " + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

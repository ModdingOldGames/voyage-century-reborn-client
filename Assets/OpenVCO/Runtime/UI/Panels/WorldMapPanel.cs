using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// World map (DlgBigMap.xml: full screen map with the 0.70 control cluster in the corner): the high-seas chart of the
    /// ocean the player is on (1000001 / 1000003 with their port marks from ini/window/map/&lt;id&gt;.ini; the west chart
    /// 1000001 elsewhere) under a fog of war that clears where the player has sailed and around the ports visited (kept per
    /// character). Player ship, btn_bigmapswitch (the red X) closes, + / - zoom in doublings up to the chart's MaxScale (4)
    /// around the player, BBO's "my position" goes back to him (BigMapArt). OpenVCO: the wheel zooms about the cursor and
    /// a left drag pans a zoomed chart.
    /// </summary>
    public sealed class WorldMapPanel : UiPanel, IUiInit
    {
        const int OceanMap = 1000001, Fog = 128;
        RectTransform _view, _content;
        RawImage _map, _fogImage;
        Image _self;
        RectTransform _bounty;
        Text _title;
        readonly List<RectTransform> _marks = new List<RectTransform>();
        readonly List<Vector2> _markUv = new List<Vector2>();
        readonly List<Text> _labels = new List<Text>();
        float _labelKey;
        // Auto Navigate: in pick mode a click on a port mark chooses the destination (name, chart, mark x / z)
        Action<string, int, float, float> _pick;
        int _pickMap;
        int _shownMap = -1;
        int _level, _maxLevel = 2;
        bool _follow = true;
        Vector2 _centreUv = new Vector2(0.5f, 0.5f);
        float _zoom = 1f;
        float _cx, _cz, _w = 1, _h = 1;
        float _ocx, _ocz, _ow = 1, _oh = 1;
        bool _oceanLoaded;
        Texture2D _fog;
        Color32[] _fogPixels;
        string _fogKey;
        bool _fogDirty;
        float _nextReveal, _nextSave;

        public void Init() { }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgBigMap");
            if (w == null) w = UiKit.Panel("dlgBigMap", "", 1024, 768, 0, 0, false);
            var rt = (RectTransform)w.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            w.Draggable = false;
            var dim = UiKit.Stretch(w.transform, "dim");
            dim.SetAsFirstSibling();
            UiKit.Paint(dim.gameObject, UiStyle.White, new Color(0.04f, 0.05f, 0.08f, 0.94f), true);
            _view = UiKit.Stretch(w.transform, "viewport");
            _view.SetSiblingIndex(1);
            _view.gameObject.AddComponent<RectMask2D>();
            UiKit.Paint(_view.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var input = _view.gameObject.AddComponent<BigMapInput>();
            input.Wheel = OnWheel;
            input.Drag = OnDrag;
            input.Click = OnClick;
            _content = UiKit.Node(_view, "chart", 0, 0, 760, 760);
            _content.anchorMin = _content.anchorMax = new Vector2(0.5f, 0.5f);
            _content.pivot = new Vector2(0.5f, 0.5f);
            _map = UiKit.Stretch(_content, "map").gameObject.AddComponent<RawImage>();
            _map.raycastTarget = false;
            _fogImage = UiKit.Stretch(_content, "fog").gameObject.AddComponent<RawImage>();
            _fogImage.raycastTarget = false;
            if (_fog != null) _fogImage.texture = _fog;
            // [publicmap] OT_OCEANROLE part9 185,131-194,155: the green ship, turned with the heading
            var ship = VcoUi.Sprites.Sub("part9", 185, 131, 194, 155);
            _self = ship != null ? UiKit.Image(_content, "self", 0, 0, 9, 24, ship, Color.white)
                : UiKit.Image(_content, "self", 0, 0, 12, 12, UiStyle.Circle, new Color(0.3f, 1f, 0.4f));
            _self.rectTransform.anchorMin = _self.rectTransform.anchorMax = Vector2.zero;
            _self.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _bounty = BountyMark.Make(_content, Vector2.zero);
            _wayRoot = UiKit.Node(_content, "way", 0, 0, 1, 1);
            _wayRoot.anchorMin = _wayRoot.anchorMax = Vector2.zero;
            var goal = UiKit.Image(_content, "voyageMark", 0, 0, 29, 29, UiStyle.Destination, new Color(0.45f, 1f, 0.5f), false);
            _goal = goal.rectTransform;
            _goal.anchorMin = _goal.anchorMax = Vector2.zero;
            _goal.pivot = new Vector2(0.5f, 0.5f);
            _goal.gameObject.SetActive(false);
            var op = w.Find("wndOperate");
            if (op != null) op.SetAsLastSibling();
            else op = BigMapArt.Cluster(w.transform, () => w.RequestClose(), () => Zoom(+1), () => Zoom(-1), () => _follow = true);
            // btn_bigmapswitch is the red X: it closes the map (0.70 / BBO); + / - one doubling around the player
            w.On("btn_bigmapadd", () => Zoom(+1));
            w.On("btn_bigmapsub", () => Zoom(-1));
            w.On("btn_bigmapswitch", () => w.RequestClose());
            if (op.Find("btn_bigmapmypos") == null) BigMapArt.AddMyPosition(op, () => _follow = true);
            foreach (var (n, tip) in new[] { ("btn_bigmapswitch", "Close the map"), ("btn_bigmapadd", "Zoom in"), ("btn_bigmapsub", "Zoom out") })
            {
                var b = w.Find(n);
                if (b != null) UiTooltip.AttachIfNone(b, () => "<color=" + UiTooltip.Yellow + ">" + tip + "</color>");
            }
            _title = UiKit.Label(w.transform, 0, 10, 1024, 20, "", 16, UiStyle.Gold, TextAnchor.UpperCenter, "title");
            _title.rectTransform.anchorMin = new Vector2(0, 1);
            _title.rectTransform.anchorMax = new Vector2(1, 1);
            _title.rectTransform.sizeDelta = new Vector2(0, 20);
            _other = UiKit.Button(w.transform, 20, 8, 150, 24, "The other ocean", OtherOcean, "btnOtherOcean");
            return w;
        }

        /// <summary>Opens the chart of this high-seas scene (the west chart elsewhere) for Auto Navigate: a click on a port
        /// mark calls back with its name, chart and position and closes the map.</summary>
        public void PickPort(int scene, Action<string, int, float, float> onPick)
        {
            _pick = onPick;
            _pickMap = scene / 1000 == 1000 && UiText.IniOf("map/" + scene + ".ini") != null ? scene : OceanMap;
            _shownMap = -1;
            _wish = 0;
            Show();
        }

        public bool Picking => _pick != null;

        void MarkClicked(string name, int map, float x, float z)
        {
            if (_pick == null) return;
            var callback = _pick;
            _pick = null;
            Hide();
            callback(name, map, x, z);
        }

        // ---- any point of the sea as Auto Navigate's destination ------------------------------------------------------

        const int EastMap = 1000003;
        RectTransform _wayRoot, _goal;
        Button _other;
        int _wish, _wishFrom;
        readonly List<Vector2> _line = new List<Vector2>();
        readonly List<RectTransform> _dots = new List<RectTransform>();

        /// <summary>West and east chart in turn, to choose a point on the ocean the ship is not on.</summary>
        void OtherOcean()
        {
            int to = _shownMap == EastMap ? OceanMap : EastMap;
            if (_pick != null) _pickMap = to;
            _wish = to;
            _wishFrom = Client?.World.SceneId ?? 0;
            _level = 0;
        }

        /// <summary>A right click on the chart, or any click on it while a destination is asked for: the ship sails there.</summary>
        void OnClick(Vector2 screen, bool right)
        {
            if (!right && _pick == null || _shownMap == 0 || !ToUv(screen, out var uv) || uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) return;
            // the inverse of Uv, which is a straight scale on each axis
            Vector2 zero = Uv(0f, 0f), one = Uv(1000f, 1000f);
            float x = (uv.x - zero.x) / (one.x - zero.x) * 1000f, z = (uv.y - zero.y) / (one.y - zero.y) * 1000f;
            int chart = _shownMap;
            if (!OpenVCO.Game.AutoNavigator.Instance.SetPoint(chart, x, z)) return;
            // the map stays open and shows the mark and the way
            _pick = null;
            _wish = chart;
            _wishFrom = Client?.World.SceneId ?? 0;
        }

        /// <summary>The voyage's mark and its way, as a row of dots.</summary>
        void PlaceWay(int chart, float s)
        {
            bool any = OpenVCO.Game.AutoNavigator.Instance.WayOn(chart, _line, out var at, out bool marked);
            if (_goal.gameObject.activeSelf != (any && marked)) _goal.gameObject.SetActive(any && marked);
            if (any && marked) { _goal.anchoredPosition = Uv(at.x, at.y) * s; _goal.SetAsLastSibling(); }
            int used = 0;
            const float Gap = 12f;
            float left = Gap;
            for (int i = 1; any && i < _line.Count; i++)
            {
                Vector2 a = Uv(_line[i - 1].x, _line[i - 1].y) * s, b = Uv(_line[i].x, _line[i].y) * s;
                float length = (b - a).magnitude;
                for (; left <= length && used < 600; left += Gap)
                {
                    if (used == _dots.Count)
                    {
                        var dot = UiKit.Image(_wayRoot, "dot", 0, 0, 4, 4, UiStyle.Circle, new Color(0.55f, 1f, 0.6f, 0.9f), false).rectTransform;
                        dot.anchorMin = dot.anchorMax = Vector2.zero;
                        dot.pivot = new Vector2(0.5f, 0.5f);
                        _dots.Add(dot);
                    }
                    _dots[used].anchoredPosition = a + (b - a) * (left / length);
                    if (!_dots[used].gameObject.activeSelf) _dots[used].gameObject.SetActive(true);
                    used++;
                }
                left -= length;
            }
            for (int i = used; i < _dots.Count && _dots[i].gameObject.activeSelf; i++) _dots[i].gameObject.SetActive(false);
        }

        int WantedMap()
        {
            if (_pick != null) return _pickMap;
            if (_wish != 0 && BountyMark.Chart == 0 && Client != null && Client.World.SceneId == _wishFrom) return _wish;
            if (BountyMark.Chart != 0) return BountyMark.Chart;
            var c = Client;
            int scene = c?.World.SceneId ?? 0;
            // on the high seas the chart of that ocean (1000003 east of 1000001)
            if (scene / 1000 == 1000 && UiText.IniOf("map/" + scene + ".ini") != null) return scene;
            return OceanMap;
        }

        void LoadMap(int id)
        {
            _shownMap = id;
            foreach (var m in _marks) UnityEngine.Object.Destroy(m.gameObject);
            _marks.Clear();
            _markUv.Clear();
            _labels.Clear();
            _labelKey = 0;
            var ini = UiText.IniOf("map/" + id + ".ini");
            var sprite = VcoUi.Sprites.Map(id);
            _map.texture = sprite != null ? sprite.texture : null;
            _map.color = sprite != null ? Color.white : new Color(0.2f, 0.25f, 0.3f);
            if (ini == null) return;
            var g = ini.Global;
            _cx = g.GetFloat("centerx", 0);
            _cz = g.GetFloat("centerz", 0);
            _w = Mathf.Max(1, g.GetFloat("width", 1));
            _h = Mathf.Max(1, g.GetFloat("height", 1));
            int count = g.GetInt("mark_count", 0);
            for (int i = 0; i < count; i++)
            {
                float mx = g.GetFloat("mark" + i + ".x", float.NaN), mz = g.GetFloat("mark" + i + ".y", float.NaN);
                if (float.IsNaN(mx) || float.IsNaN(mz)) continue;
                string name = UiText.Get(g.Get("mark" + i + ".name") ?? "");
                var uv = Uv(mx, mz);
                var mark = UiKit.Node(_content, "mark" + i, 0, 0, 160, 14);
                mark.anchorMin = mark.anchorMax = Vector2.zero;
                mark.pivot = new Vector2(0, 0.5f);
                {
                    // a click on the mark picks it while Auto Navigate asks for a destination
                    int map = id;
                    float px = mx, pz = mz;
                    var hit = UiKit.Image(mark, "hit", -6, -1, 90, 16, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
                    var pickButton = hit.gameObject.AddComponent<Button>();
                    pickButton.transition = Selectable.Transition.None;
                    string shown = name;
                    pickButton.onClick.AddListener(() => MarkClicked(shown, map, px, pz));
                }
                var dot = UiKit.Image(mark, "dot", -4, 3, 8, 8, UiStyle.Circle, new Color(0.9f, 0.25f, 0.15f));
                var label = UiKit.Label(mark, 6, 0, 150, 14, name, 11, new Color32(255, 236, 190, 255));
                mark.Find("hit")?.SetAsLastSibling();
                UiTooltip.Attach(dot, name);
                mark.gameObject.name = "mark " + (g.Get("mark" + i + ".name") ?? "");
                _marks.Add(mark);
                _labels.Add(label);
                _markUv.Add(uv);
            }
            _fogImage.enabled = id == OceanMap;
            _maxLevel = BigMapArt.MaxLevel(id);
            _level = Mathf.Min(_level, _maxLevel);
        }

        /// <summary>+ / -: one doubling (1x, 2x, 4x up to the chart's MaxScale), around the player, who is then followed.</summary>
        void Zoom(int step)
        {
            _level = Mathf.Clamp(_level + step, 0, _maxLevel);
            _follow = true;
        }

        bool ToUv(Vector2 screen, out Vector2 uv)
        {
            uv = default;
            var canvas = _content.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screen, cam, out var local)) return false;
            var size = _content.rect.size;
            if (size.x < 1f || size.y < 1f) return false;
            uv = new Vector2(local.x / size.x + 0.5f, local.y / size.y + 0.5f);
            return true;
        }

        /// <summary>Wheel (OpenVCO): one step in or out about the cursor.</summary>
        void OnWheel(Vector2 screen, float dir)
        {
            int to = Mathf.Clamp(_level + (dir > 0 ? 1 : -1), 0, _maxLevel);
            if (to == _level || !ToUv(screen, out var uv)) return;
            float from = 1 << _level, next = 1 << to;
            _centreUv = uv - (uv - _centreUv) * (from / next);
            _level = to;
            _follow = false;
        }

        /// <summary>Left drag (OpenVCO): pans a zoomed chart.</summary>
        void OnDrag(Vector2 a, Vector2 b)
        {
            if (_level == 0 || !ToUv(a, out var ua) || !ToUv(b, out var ub)) return;
            _centreUv -= ub - ua;
            _follow = false;
        }

        /// <summary>Every port name is shown, on the side of its dot with room for it (ChartLabels). They are placed again when the
        /// chart's size or a name's width changes (zoom, language).</summary>
        void PlaceLabels(float size)
        {
            int n = Mathf.Min(_labels.Count, _marks.Count);
            float key = size + n * 7919f;
            for (int i = 0; i < n; i++) key += (i + 1) * _labels[i].preferredWidth;
            if (key == _labelKey) return;
            _labelKey = key;
            var dots = new (float X, float Y)[n];
            var widths = new float[n];
            for (int i = 0; i < n; i++)
            {
                var p = _marks[i].anchoredPosition;
                dots[i] = (p.x, p.y);
                widths[i] = _labels[i].preferredWidth;
            }
            var spots = OpenVCO.Formats.Ui.ChartLabels.Place(dots, widths, size, size);
            for (int i = 0; i < n; i++)
            {
                // the mark's node is 14 high with its dot at the middle of the left edge; children hang from its top left corner
                var (x, y) = spots[i];
                _labels[i].rectTransform.anchoredPosition = new Vector2(x, y + 12 - 6);
                BigMapArt.Tie(_labels[i], new Vector2(x, y), widths[i], OpenVCO.Formats.Ui.ChartLabels.Dot);
                if (_marks[i].Find("hit") is RectTransform hit)
                {
                    float left = Mathf.Min(-6, x), right = Mathf.Max(6, x + widths[i]), low = Mathf.Min(-6, y), high = Mathf.Max(6, y + 12);
                    hit.anchoredPosition = new Vector2(left, high - 7);
                    hit.sizeDelta = new Vector2(right - left, high - low);
                }
            }
        }

        Vector2 Uv(float x, float z) => UiData.MapUv(x, z, _cx, _cz, _w, _h);

        void EnsureFog()
        {
            var self = UiData.Self;
            string key = "openvco.fog." + (self?.Name ?? "");
            if (_fog != null && key == _fogKey) return;
            SaveFog();
            _fogKey = key;
            if (_fog == null)
            {
                _fog = new Texture2D(Fog, Fog, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "vco-fog" };
                _fogPixels = new Color32[Fog * Fog];
            }
            var bits = new byte[Fog * Fog / 8];
            string saved = PlayerPrefs.GetString(key, "");
            if (saved.Length > 0)
            {
                try { var data = Convert.FromBase64String(saved); Array.Copy(data, bits, Math.Min(data.Length, bits.Length)); }
                catch (FormatException) { }
            }
            for (int i = 0; i < _fogPixels.Length; i++)
            {
                bool seen = (bits[i >> 3] & (1 << (i & 7))) != 0;
                _fogPixels[i] = seen ? new Color32(0, 0, 0, 0) : new Color32(18, 14, 10, 236);
            }
            _fog.SetPixels32(_fogPixels);
            _fog.Apply(false);
            if (_fogImage != null) _fogImage.texture = _fog;
        }

        void SaveFog()
        {
            if (_fog == null || _fogKey == null) return;
            var bits = new byte[Fog * Fog / 8];
            for (int i = 0; i < _fogPixels.Length; i++) if (_fogPixels[i].a < 128) bits[i >> 3] |= (byte)(1 << (i & 7));
            PlayerPrefs.SetString(_fogKey, Convert.ToBase64String(bits));
        }

        void Reveal(Vector2 uv, float radiusUv)
        {
            int cx = Mathf.RoundToInt(uv.x * Fog), cy = Mathf.RoundToInt(uv.y * Fog), r = Mathf.CeilToInt(radiusUv * Fog);
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || y < 0 || x >= Fog || y >= Fog) continue;
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Mathf.Max(1, r);
                    if (d > 1) continue;
                    int i = y * Fog + x;
                    byte a = (byte)Mathf.Min(_fogPixels[i].a, d < 0.75f ? 0 : (byte)(236 * (d - 0.75f) / 0.25f));
                    if (a != _fogPixels[i].a) { _fogPixels[i].a = a; _fogDirty = true; }
                }
        }

        /// <summary>Called every frame by the HUD tick path too (fog keeps clearing while the map is closed).</summary>
        public void Track()
        {
            var c = Client;
            if (c == null || c.World.SceneId == 0 || Time.unscaledTime < _nextReveal) return;
            _nextReveal = Time.unscaledTime + 1f;
            EnsureFog();
            if (!_oceanLoaded) LoadOceanMetrics();
            int scene = c.World.SceneId;
            if (scene / 1000 == 1000)
            {
                var (x, z) = c.World.Self.PositionAt(GameClient.Now);
                Reveal(OceanUv(x, z), 0.035f);
            }
            else
            {
                string city = c.World.SceneText("CityName");
                var ini = UiText.IniOf("map/" + OceanMap + ".ini");
                if (ini != null && city.Length > 0)
                {
                    var g = ini.Global;
                    int count = g.GetInt("mark_count", 0);
                    for (int i = 0; i < count; i++)
                        if (g.Get("mark" + i + ".name") == city) Reveal(OceanUv(g.GetFloat("mark" + i + ".x", 0), g.GetFloat("mark" + i + ".y", 0)), 0.06f);
                }
            }
            if (_fogDirty) { _fog.SetPixels32(_fogPixels); _fog.Apply(false); _fogDirty = false; }
            if (Time.unscaledTime > _nextSave) { _nextSave = Time.unscaledTime + 20f; SaveFog(); }
        }

        void LoadOceanMetrics()
        {
            var ini = UiText.IniOf("map/" + OceanMap + ".ini");
            if (ini == null) return;
            var g = ini.Global;
            _ocx = g.GetFloat("centerx", 0);
            _ocz = g.GetFloat("centerz", 0);
            _ow = Mathf.Max(1, g.GetFloat("width", 1));
            _oh = Mathf.Max(1, g.GetFloat("height", 1));
            _oceanLoaded = true;
        }

        Vector2 OceanUv(float x, float z) => UiData.MapUv(x, z, _ocx, _ocz, _ow, _oh);

        protected override void OnShow()
        {
            _shownMap = -1;
            EnsureFog();
        }

        protected override void OnHide()
        {
            SaveFog();
            _pick = null;
            _wish = 0;
            BountyMark.Clear();
        }

        public override void Tick()
        {
            var c = Client;
            if (c == null) return;
            int want = WantedMap();
            if (want != _shownMap) LoadMap(want);
            Track();
            _zoom = 1 << _level;
            float size = Mathf.Min(_view.rect.width, _view.rect.height) - 40;
            _content.sizeDelta = new Vector2(size * _zoom, size * _zoom);
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            // a bounty's chart may be another ocean's than the captain's
            bool high = c.World.SceneId / 1000 == 1000;
            bool onChart = high || BountyMark.Chart != 0 ? want == c.World.SceneId : want != OceanMap;
            Vector2 selfUv = Uv(x, z);
            if (!onChart)
            {
                // in port: put the marker on the port's chart mark
                string city = c.World.SceneText("CityName");
                for (int i = 0; i < _marks.Count; i++)
                    if (_marks[i].gameObject.name == "mark " + city) { selfUv = _markUv[i]; onChart = true; break; }
            }
            _self.enabled = onChart;
            float s = size * _zoom;
            _self.rectTransform.anchoredPosition = new Vector2(selfUv.x * s, selfUv.y * s);
            var selfView = OpenVCO.Game.WorldController.Instance != null ? OpenVCO.Game.WorldController.Instance.ViewOf(c.World.Self.Id) : null;
            _self.rectTransform.localEulerAngles = new Vector3(0, 0, selfView != null ? 180f - selfView.transform.eulerAngles.y : 0f);
            _self.rectTransform.SetAsLastSibling();
            for (int i = 0; i < _marks.Count; i++) _marks[i].anchoredPosition = new Vector2(_markUv[i].x * s, _markUv[i].y * s);
            bool wanted = BountyMark.OnChart(want, out var at);
            var markUv = wanted ? Uv(at.x, at.y) : Vector2.zero;
            BountyMark.Place(_bounty, wanted, markUv * s);
            PlaceLabels(s);
            PlaceWay(want, s);
            if (_other.gameObject.activeSelf != high) _other.gameObject.SetActive(high);
            if (_level == 0) _centreUv = new Vector2(0.5f, 0.5f);
            else
            {
                if (_follow) _centreUv = onChart ? selfUv : new Vector2(0.5f, 0.5f);
                float m = 0.5f / _zoom;
                _centreUv = new Vector2(Mathf.Clamp(_centreUv.x, m, 1f - m), Mathf.Clamp(_centreUv.y, m, 1f - m));
            }
            _content.anchoredPosition = new Vector2((0.5f - _centreUv.x) * s, (0.5f - _centreUv.y) * s);
            _title.text = _pick != null ? "Auto Navigate: click a port or any point of the sea to sail there" : high && OpenVCO.Game.AutoNavigator.OptionOn ? "Sea chart: right-click any point to sail there" : want == OceanMap ? "Sea chart" : UiData.SceneName(want);
        }
    }
}

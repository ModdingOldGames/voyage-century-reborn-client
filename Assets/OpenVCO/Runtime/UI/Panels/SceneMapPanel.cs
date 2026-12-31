using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.Protocol;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace OpenVCO.UI
{
    /// <summary>
    /// Overall map (Ctrl+M or the minimap scroll; CFullMap in DlgBigMap.xml): as in the original, the scene's map picture
    /// (TEXTURES/interface/map/&lt;scene&gt;.bmp, the minimap's picture: its dark edges and the turned layout of Athens or
    /// Alexandria against the straight one of Istanbul or Beirut are in the picture itself, BBO captures of all six), and
    /// for a scene without one (offshore waters) an orthographic top-down render of the scene. The view is the map
    /// ini's square (window/map/&lt;scene&gt;.ini centerx/centerz = its minimum corner, width/height), fitted to the screen
    /// height and centred, black at the sides, and turned as the minimap draws it: world +x to the left, +z down (checked
    /// against BBO captures of scenes 1024001, 1032001 and 1032002: the map marks sit on the icons at 954 px / 113.45 m).
    /// On it: the scene's map marks with their own icons (exits, services; names next to them when GAME FUNCTIONS "NPC
    /// names on the big map" is on, else on hover), the [publicmap] dots of NPCs (white) and players, plants and ore as on the
    /// minimap (GatherDots), and the player's green arrow; the 0.70 control cluster top-left (BigMapArt: X closes, + / - zoom in doublings up to the map's MaxScale,
    /// centred on the player and following him) with BBO's "my position" button; the coordinates in the INTERFACE bitmap
    /// font at the bottom centre ("11.2 , 17.6"). OpenVCO additions: the wheel zooms about the cursor, a left drag pans a
    /// zoomed map (then "my position" or + / - go back to following the player).
    /// Right-click sets a destination without closing the map. Esc does not close it. The open ocean keeps the sea chart (WorldMapPanel).
    /// </summary>
    public sealed class SceneMapPanel : UiPanel
    {
        /// <summary>Layout size of the map square (canvas units before scaling to the screen height); TexSize: render target.</summary>
        const int Size = 768, TexSize = 1024;
        RawImage _image;
        RectTransform _content, _icons;
        Camera _cam;
        RenderTexture _rt;
        Bounds _bounds;
        Rect _area;
        Texture _picture;
        int _scene, _level, _maxLevel;
        bool _follow = true, _dirty;
        Vector2 _centre;
        float _nextRender, _scale = 1f;
        VcoBitmapText _coordsBitmap;
        Text _coords;
        Image _self, _destination;
        RectTransform _bounty;
        Sprite _selfLand, _selfSea;
        readonly Dictionary<int, (RectTransform Rt, ObjectKind Kind, GatherDots.Kind Gather)> _dots = new Dictionary<int, (RectTransform, ObjectKind, GatherDots.Kind)>();
        readonly List<(RectTransform Rt, Vector2 Pos, Text Label)> _marks = new List<(RectTransform, Vector2, Text)>();
        /// <summary>The marks as the map file has them; what stands in _marks after them are our own rings (ExitRings).</summary>
        readonly List<(Formats.Ui.ExitRings.Icon Icon, float X, float Z, string Name)> _file = new List<(Formats.Ui.ExitRings.Icon, float, float, string)>();
        readonly MapGates _gates = new MapGates();
        readonly List<(RectTransform Rt, Vector2 Pos, Text Label)> _named = new List<(RectTransform, Vector2, Text)>();
        float _namesKey;
        readonly List<int> _gone = new List<int>();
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

        /// <summary>Zoom step (0 = the whole map), for QA.</summary>
        public int Level => _level;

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
            // the wheel / drag catcher (transparent), under the marks' buttons
            UiKit.Paint(view.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            var input = view.gameObject.AddComponent<BigMapInput>();
            input.Wheel = OnWheel;
            input.Drag = OnDrag;
            view.gameObject.AddComponent<SceneMapClick>().Move = OnMove;
            _content = UiKit.Node(view, "map", 0, 0, Size, Size);
            _content.anchorMin = _content.anchorMax = new Vector2(0.5f, 0.5f);
            _content.pivot = new Vector2(0.5f, 0.5f);
            _content.anchoredPosition = Vector2.zero;
            _content.gameObject.AddComponent<RectMask2D>();
            _image = UiKit.Stretch(_content, "render").gameObject.AddComponent<RawImage>();
            _image.raycastTarget = false;
            // the marks keep their own pixel size at every resolution: a layer over the render square, not scaled with it
            _icons = UiKit.Node(view, "icons", 0, 0, Size, Size);
            _icons.anchorMin = _icons.anchorMax = new Vector2(0.5f, 0.5f);
            _icons.pivot = new Vector2(0.5f, 0.5f);
            _icons.anchoredPosition = Vector2.zero;
            _icons.gameObject.AddComponent<RectMask2D>();

            // 0.70 control cluster top-left (DlgBigMap.xml wndOperate) with BBO's "my position"
            BigMapArt.Cluster(w.transform, () => w.RequestClose(), () => Zoom(+1), () => Zoom(-1), MyPosition);

            // coordinates at the bottom centre in the INTERFACE bitmap font ("11.2 , 17.6")
            _coordsBitmap = VcoBitmapText.Create(w.transform, "coords", 0, 0);
            if (_coordsBitmap != null)
            {
                var crt = (RectTransform)_coordsBitmap.transform;
                crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0f);
                crt.pivot = new Vector2(0f, 1f);
            }
            else
            {
                _coords = UiKit.Label(w.transform, 0, 0, 300, 24, "", 18, Color.white, TextAnchor.MiddleCenter, "coords");
                _coords.fontStyle = FontStyle.Bold;
                _coords.gameObject.AddComponent<Outline>().effectColor = Color.black;
                _coords.rectTransform.anchorMin = _coords.rectTransform.anchorMax = new Vector2(0.5f, 0);
                _coords.rectTransform.pivot = new Vector2(0.5f, 0);
                _coords.rectTransform.anchoredPosition = new Vector2(0, 40);
                _coords.raycastTarget = false;
            }
            _pickHint = UiKit.Label(w.transform, 0, 34, 1024, 18, "Click an NPC mark: Find NPC walks there.", 13, new Color32(240, 220, 120, 255), TextAnchor.UpperCenter, "pickHint");
            _pickHint.rectTransform.anchorMin = new Vector2(0, 1); _pickHint.rectTransform.anchorMax = new Vector2(1, 1);
            _pickHint.rectTransform.sizeDelta = new Vector2(0, 18);
            _pickHint.raycastTarget = false;
            _destination = UiKit.Image(_icons, "destination", 0, 0, 29, 29, UiStyle.Destination, Color.white, false);
            var marker = _destination.rectTransform;
            marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(0.5f, 0.5f);
            _destination.gameObject.SetActive(false);
            _bounty = BountyMark.Make(_icons, new Vector2(0.5f, 0.5f));
            // the player: [publicmap] OT_LANDROLE part9 197,135-211,155 (green arrow), OT_SEAROLE part9 185,131-194,155 (ship)
            _selfLand = VcoUi.Sprites.Sub("part9", 197, 135, 211, 155);
            _selfSea = VcoUi.Sprites.Sub("part9", 185, 131, 194, 155);
            _self = UiKit.Image(_icons, "self", 0, 0, 14, 20, _selfLand ?? HudArt.Arrow, _selfLand != null ? Color.white : new Color(0.3f, 1f, 0.3f));
            _self.rectTransform.anchorMin = _self.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _self.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return w;
        }

        protected override void OnShow()
        {
            _scene = -1;
            _nextRender = 0;
            _level = 0;
            _follow = true;
        }

        protected override void OnHide()
        {
            PickNpc = false;
            BountyMark.Clear();
            if (_cam != null) _cam.enabled = false;
        }

        void Setup(GameClient c)
        {
            _scene = c.World.SceneId;
            _level = 0;
            _follow = true;
            // height range (and the fallback extent): the walk patch, else 300 m around the player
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
            ClearCompanies();
            _file.Clear();
            _gates.Reset();
            _namesKey = 0;
            int mapScene = VcoUi.Sprites.MapSceneOf(_scene); // stand-in taverns / churches: the template's map
            var ini = UiText.IniOf("map/" + mapScene + ".ini");
            float mw = ini != null ? ini.Global.GetFloat("width", 0f) : 0f, mh = ini != null ? ini.Global.GetFloat("height", mw) : 0f;
            if (mw > 1f && mh > 1f)
                _area = new Rect(ini.Global.GetFloat("centerx", 0f), ini.Global.GetFloat("centerz", 0f), mw, mh);
            else
            {
                float side = Mathf.Max(_bounds.size.x, _bounds.size.z) + 4f;
                _area = new Rect(_bounds.center.x - side / 2f, _bounds.center.z - side / 2f, side, side);
            }
            _picture = mw > 1f && mh > 1f ? VcoUi.Sprites.Map(mapScene)?.texture : null;
            _maxLevel = BigMapArt.MaxLevel(_scene);
            _centre = _area.center;
            if (ini != null)
            {
                var g = ini.Global;
                int count = g.GetInt("mark_count", 0);
                for (int i = 0; i < count; i++)
                {
                    float mx = g.GetFloat("mark" + i + ".x", float.NaN), mz = g.GetFloat("mark" + i + ".y", float.NaN);
                    if (float.IsNaN(mx) || float.IsNaN(mz)) continue;
                    var rect = BigMapArt.Ints(g.Get("mark" + i + ".rect"));
                    if (mapScene != _scene && Formats.Ui.ExitRings.IconOf(g.Get("mark" + i + ".image"), rect) == Formats.Ui.ExitRings.Icon.Exit) continue; // a borrowed map names the other town's exit
                    var sprite = BigMapArt.InterfaceSprite(g.Get("mark" + i + ".image"), rect);
                    string name = UiText.Spaced(UiText.Get(MapGates.NameKey(_scene, g.Get("mark" + i + ".name"))).Replace('\u0003', ' ').Trim());
                    AddMark("mark" + i, sprite, rect, new Vector2(mx, mz), name);
                    _file.Add((Formats.Ui.ExitRings.IconOf(g.Get("mark" + i + ".image"), rect), mx, mz, Loc.English(name)));
                }
            }
            _dirty = true;
        }

        void AddMark(string node, Sprite sprite, int[] rect, Vector2 at, string name)
        {
            float w = sprite != null ? rect[2] - rect[0] : 12, h = sprite != null ? rect[3] - rect[1] : 12;
            var mark = UiKit.Node(_icons, node, 0, 0, w, h);
            mark.anchorMin = mark.anchorMax = new Vector2(0.5f, 0.5f);
            // the icon's top-left corner on the mark's point, not its centre (BBO captures of Alexander Port and
            // City: every icon sits about half its size right of and below its ini point)
            mark.pivot = new Vector2(0f, 1f);
            var img = UiKit.Paint(mark.gameObject, sprite ?? UiStyle.Circle, sprite != null ? Color.white : new Color(0.2f, 0.85f, 0.25f), true);
            Text label = null;
            if (name.Length > 0)
            {
                UiTooltip.Attach(img, name);
                label = UiKit.Label(mark, w + 2, (h - 14) / 2f, 220, 14, name, 12, new Color32(255, 241, 200, 255), TextAnchor.MiddleLeft, "label");
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.raycastTarget = false;
                label.gameObject.AddComponent<Shadow>().effectColor = Color.black;
            }
            _marks.Add((mark, at, label));
        }

        // ---- the companies' people and houses (OpenVCO)

        static readonly Color32 CompanyColor = new Color32(232, 184, 72, 255);
        readonly List<(RectTransform Rt, Vector2 Pos, Text Label)> _companies = new List<(RectTransform, Vector2, Text)>();
        string _companiesKey;
        float _nextCompanies;

        void ClearCompanies()
        {
            foreach (var m in _companies) if (m.Rt != null) Object.Destroy(m.Rt.gameObject);
            _companies.Clear();
            _companiesKey = null;
            _nextCompanies = 0;
        }

        /// <summary>A house at its door under its company's name, somebody in the open under his own; a click walks there
        /// (NpcDirectory.CompanyMarks). Looked at again every two seconds: some people come and go with the story.</summary>
        void PlaceCompanies()
        {
            if (Time.unscaledTime < _nextCompanies) return;
            _nextCompanies = Time.unscaledTime + 2f;
            var finder = NpcFinderController.Instance;
            var marks = finder == null ? new List<CompanyMark>() : NpcDirectory.CompanyMarks(AutoPilot.Instance.Atlas, _scene, finder.Listings());
            string key = string.Join(";", marks.Select(m => m.Company + ":" + string.Join(",", m.People.Select(n => n.Id + "@" + (int)n.X + "/" + (int)n.Z))));
            if (key == _companiesKey) return;
            ClearCompanies();
            _nextCompanies = Time.unscaledTime + 2f;
            _companiesKey = key;
            foreach (var m in marks)
            {
                string company = Core.Loc.Tr(m.Company), name = m.House ? company : m.People[0].Npc.Shown;
                var rt = UiKit.Node(_icons, "company " + m.Company, 0, 0, 11, 11);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 1f);
                UiKit.Image(rt, "rim", -1, -1, 13, 13, UiStyle.Circle, new Color32(40, 22, 8, 255));
                var dot = UiKit.Image(rt, "dot", 0, 0, 11, 11, UiStyle.Circle, CompanyColor);
                dot.raycastTarget = false;
                var hit = UiKit.Node(rt, "hit", -5, -5, 21, 21);
                var area = UiKit.Paint(hit.gameObject, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
                hit.gameObject.AddComponent<SceneMapClick>().Move = OnMove;
                var b = hit.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                int who = m.People[0].Id;
                b.onClick.AddListener(() =>
                {
                    var f = NpcFinderController.Instance;
                    if (!NpcFinderController.OptionOn || f.ById(who, f.Listings()) is not { } n) return;
                    if (f.Walk(n)) Hide();
                });
                string tip = "<color=" + UiTooltip.Yellow + ">" + company + "</color>\n" + string.Join("\n", m.People.Select(n =>
                    n.Npc.Shown + (n.Npc.Title.Length > 0 ? ", " + Core.Loc.Tr(n.Npc.Title) : "")));
                UiTooltip.Attach(area, () => NpcFinderController.OptionOn ? tip + "\n" + Core.Loc.Tr("Click: Find NPC walks there") : tip);
                var label = UiKit.Label(rt, 13, -1.5f, 220, 14, name, 12, CompanyColor, TextAnchor.MiddleLeft, "label");
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.raycastTarget = false;
                label.gameObject.AddComponent<Shadow>().effectColor = Color.black;
                _companies.Add((rt, new Vector2(m.X, m.Z), label));
            }
            _namesKey = 0;
        }

        /// <summary>Every gate the server sends has its ring where it stands (ExitRings).</summary>
        void PlaceGateRings()
        {
            for (int i = _file.Count; i < _marks.Count; i++) Object.Destroy(_marks[i].Rt.gameObject);
            _marks.RemoveRange(_file.Count, _marks.Count - _file.Count);
            for (int i = 0; i < _file.Count; i++) _marks[i] = (_marks[i].Rt, new Vector2(_file[i].X, _file[i].Z), _marks[i].Label);
            var cut = Formats.Ui.ExitRings.Ring;
            foreach (var (mark, x, z, name) in _gates.Arrange(_file))
                if (mark >= 0) _marks[mark] = (_marks[mark].Rt, new Vector2(x, z), _marks[mark].Label);
                else AddMark("gate", VcoUi.Sprites.Sub("part9", cut[0], cut[1], cut[2], cut[3]), cut, new Vector2(x, z), name);
            _namesKey = 0;
            _dirty = true;
        }

        /// <summary>The view's half side in metres: the map square at step 0, halved per zoom step.</summary>
        float Half => Mathf.Max(_area.width, _area.height) / 2f / (1 << _level);

        /// <summary>Map units (content, before scaling) per metre.</summary>
        float K => Size / 2f / Half;

        void Clamp()
        {
            if (_level == 0) { _centre = _area.center; return; }
            float half = Half;
            _centre.x = Mathf.Clamp(_centre.x, _area.xMin + half, _area.xMax - half);
            _centre.y = Mathf.Clamp(_centre.y, _area.yMin + half, _area.yMax - half);
        }

        /// <summary>+ / -: one doubling, around the player (who is then followed), as the original's buttons.</summary>
        void Zoom(int step)
        {
            int to = Mathf.Clamp(_level + step, 0, _maxLevel);
            if (to == _level) return;
            _level = to;
            _follow = true;
            _dirty = true;
        }

        /// <summary>BBO's "my position": back to the player and follow him (at step 0 the whole map already shows him).</summary>
        void MyPosition()
        {
            _follow = true;
            _dirty = true;
        }

        bool ToLocal(Vector2 screen, out Vector2 local)
        {
            var canvas = _content.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screen, cam, out local);
        }

        void OnMove(Vector2 screen)
        {
            if (Client == null || Client.World.SceneId != _scene || !ToLocal(screen, out var local)
                || !_content.rect.Contains(local)) return;
            // Inverse of ToMap. ToLocal has already undone the canvas and content scales.
            var point = _centre - local / K;
            if (_area.Contains(point)) WorldController.Instance?.MoveFromAreaMap(point);
        }

        /// <summary>Wheel (OpenVCO): one step in or out, keeping the ground under the cursor where it is.</summary>
        void OnWheel(Vector2 screen, float dir)
        {
            int to = Mathf.Clamp(_level + (dir > 0 ? 1 : -1), 0, _maxLevel);
            if (to == _level || !ToLocal(screen, out var local)) return;
            var ground = _centre - local / K;
            _level = to;
            _centre = ground + local / K;
            _follow = false;
            Clamp();
            _dirty = true;
        }

        /// <summary>Left drag (OpenVCO): pans a zoomed map; the player is no longer followed.</summary>
        void OnDrag(Vector2 from, Vector2 to)
        {
            if (_level == 0 || !ToLocal(from, out var a) || !ToLocal(to, out var b)) return;
            _centre += (b - a) / K;
            _follow = false;
            Clamp();
            _dirty = true;
        }

        void EnsureCamera()
        {
            if (_cam != null) return;
            _rt = new RenderTexture(TexSize, TexSize, 24, RenderTextureFormat.ARGB32) { name = "scene map" };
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

        void Render()
        {
            if (_picture != null)
            {
                // the view square's part of the map picture (UiData.MapUv: u = 1 - (x - cx) / w, v = 1 - (z - cz) / h)
                float half = Half;
                _image.texture = _picture;
                _image.uvRect = new Rect(1f - (_centre.x + half - _area.xMin) / _area.width, 1f - (_centre.y + half - _area.yMin) / _area.height,
                    2f * half / _area.width, 2f * half / _area.height);
                return;
            }
            EnsureCamera();
            _image.texture = _rt;
            _image.uvRect = new Rect(0, 0, 1, 1);
            _cam.orthographicSize = Half;
            _cam.transform.position = new Vector3(_centre.x, _bounds.max.y + 300f, _centre.y);
            // looking down with world -z at the top and -x to the right (the minimap's orientation)
            _cam.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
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

        /// <summary>The names of the marks, each on the side of its icon with room for it (ChartLabels): a name to the right ran off
        /// the map ("Go to Alexander City") or over the next one. Placed again when the zoom, the window or a name changes.</summary>
        void PlaceNames()
        {
            float whole = Size * _scale * (1 << _level); // the whole map at this zoom, in pixels
            float key = whole + _scene;
            _named.Clear();
            foreach (var m in _marks.Concat(_companies)) if (m.Label != null) { _named.Add(m); key += _named.Count * m.Label.preferredWidth; }
            if (key == _namesKey) return;
            _namesKey = key;
            var dots = new (float X, float Y)[_named.Count];
            var widths = new float[_named.Count];
            float half = 0f;
            for (int i = 0; i < dots.Length; i++)
            {
                var (rt, pos, label) = _named[i];
                var size = rt.sizeDelta;
                // the icon hangs from its top left corner; the names go round its middle
                dots[i] = (-(pos.x - _area.center.x) * (K * _scale) + whole / 2f + size.x / 2f, -(pos.y - _area.center.y) * (K * _scale) + whole / 2f - size.y / 2f);
                widths[i] = label.preferredWidth;
                half = Mathf.Max(half, size.x / 2f);
            }
            var spots = OpenVCO.Formats.Ui.ChartLabels.Place(dots, widths, whole, whole, 12f, half);
            for (int i = 0; i < dots.Length; i++)
            {
                var size = _named[i].Rt.sizeDelta;
                // the label is 14 high and hangs from the icon's top left corner
                _named[i].Label.rectTransform.anchoredPosition = new Vector2(size.x / 2f + spots[i].X, -size.y / 2f + spots[i].Y + 13f);
                BigMapArt.Tie(_named[i].Label, new Vector2(spots[i].X, spots[i].Y), widths[i], half);
            }
        }

        /// <summary>Position on the icon layer (screen-scaled map units) of a world point.</summary>
        Vector2 ToMap(float wx, float wz) => new Vector2(-(wx - _centre.x), -(wz - _centre.y)) * (K * _scale);

        RectTransform Dot(Entity e, BigMapArt.Shape shape)
        {
            var rt = UiKit.Node(_icons, "obj" + e.Id, 0, 0, shape.W, shape.H);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = UiKit.Paint(rt.gameObject, shape.Sprite ?? UiStyle.White, shape.Sprite != null ? Color.white : shape.Color, true);
            int id = e.Id;
            // an NPC as players know him: "Nico, Skill Tutor" (docs/npc-names.md)
            string name = (e.Kind == ObjectKind.Npc ? e.Label : e.Name) ?? "";
            if (e.Kind == ObjectKind.Npc)
            {
                // a larger invisible hit area around the 6 px dot; a click starts Find NPC (OpenVCO)
                var hit = UiKit.Node(rt, "hit", -5, -5, shape.W + 10, shape.H + 10);
                UiKit.Paint(hit.gameObject, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
                rt.gameObject.AddComponent<SceneMapClick>().Move = OnMove;
                var b = rt.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    var c = UiData.Client;
                    var target = c?.World.Find(id);
                    if (target == null || !NpcFinderController.OptionOn) return;
                    if (NpcFinderController.Instance.StartForEntity(target)) Hide();
                });
                // a plant, ore or timber says what kind of thing it is as well
                var gather = GatherDots.Of(e.Id, e.Int("SelectState", 0));
                string Tip() => gather != GatherDots.Kind.None ? HudScreen.GatherTip(e) : NpcFinderController.OptionOn ? "<color=" + UiTooltip.Yellow + ">" + name + "</color>" : name;
                UiTooltip.Attach(img, () => NpcFinderController.OptionOn ? Tip() + "\n" + Core.Loc.Tr("Click: Find NPC walks there") : Tip());
            }
            else if (name.Length > 0) UiTooltip.Attach(img, name);
            return rt;
        }

        public override void Tick()
        {
            var c = Client;
            if (c == null || Window == null) return;
            if (c.World.SceneId != _scene) { Setup(c); _nextRender = 0; }
            if (_picture != null && !WorldController.SelfAtSea && _gates.Changed(c)) PlaceGateRings();
            if (_pickHint != null) _pickHint.gameObject.SetActive(PickNpc && NpcFinderController.OptionOn);
            // the map square as high as the screen, centred
            float height = ((RectTransform)Window.transform).rect.height;
            _scale = height / Size;
            _content.localScale = Vector3.one * _scale;
            _icons.sizeDelta = new Vector2(Size * _scale, Size * _scale);
            var self = c.World.Self;
            var (x, z) = self.PositionAt(GameClient.Now);
            if (_follow && _level > 0)
            {
                var was = _centre;
                _centre = new Vector2(x, z);
                Clamp();
                if ((_centre - was).sqrMagnitude > 0.04f) _dirty = true;
            }
            else Clamp();
            if (_dirty || Time.unscaledTime >= _nextRender)
            {
                _dirty = false;
                _nextRender = Time.unscaledTime + (_level > 0 ? 0.5f : 2f);
                Render();
            }
            var wc = WorldController.Instance;
            bool shipSelf = self.Kind == ObjectKind.SeaSelf || self.Kind == ObjectKind.OceanSelf;
            var selfSprite = shipSelf ? _selfSea : _selfLand;
            if (selfSprite != null && _self.sprite != selfSprite)
            {
                _self.sprite = selfSprite;
                _self.rectTransform.sizeDelta = new Vector2(selfSprite.rect.width, selfSprite.rect.height);
            }
            _self.rectTransform.anchoredPosition = ToMap(x, z);
            var selfView = wc != null ? wc.ViewOf(self.Id) : null;
            if (selfView != null) _self.rectTransform.localEulerAngles = new Vector3(0, 0, 180f - selfView.transform.eulerAngles.y);
            bool names = ClientConfig.Current.BigMapNames;
            PlaceCompanies();
            foreach (var m in _marks.Concat(_companies))
            {
                m.Rt.anchoredPosition = ToMap(m.Pos.x, m.Pos.y);
                if (m.Label != null && m.Label.gameObject.activeSelf != names) m.Label.gameObject.SetActive(names);
            }
            if (names) PlaceNames();
            // NPCs and players: the [publicmap] shapes by object kind, as the minimap
            var shapes = BigMapArt.Shapes;
            _gone.Clear();
            foreach (var kv in _dots) _gone.Add(kv.Key);
            foreach (var e in c.World.Entities.Values)
            {
                if (e.Id == self.Id || e.Category == EntityCategory.Self) continue;
                if (!shapes.TryGetValue((int)e.Kind, out var shape)) continue;
                _gone.Remove(e.Id);
                var gather = GatherDots.Of(e.Id, e.Int("SelectState", 0));
                if (!_dots.TryGetValue(e.Id, out var dot) || dot.Rt == null || dot.Kind != e.Kind || dot.Gather != gather)
                {
                    if (dot.Rt != null) Object.Destroy(dot.Rt.gameObject);
                    dot = (Dot(e, gather != GatherDots.Kind.None ? BigMapArt.GatherShape(gather) : shape), e.Kind, gather);
                    // under the map marks (an NPC stands on his service's mark), the people over what can be gathered
                    if (gather != GatherDots.Kind.None) dot.Rt.SetAsFirstSibling();
                    else dot.Rt.SetSiblingIndex(_dots.Values.Count(d => d.Rt != null && d.Gather != GatherDots.Kind.None));
                    _dots[e.Id] = dot;
                }
                var (ex, ez) = e.PositionAt(GameClient.Now);
                dot.Rt.anchoredPosition = ToMap(ex, ez);
                var view = shape.Rotate && wc != null ? wc.ViewOf(e.Id) : null;
                dot.Rt.localEulerAngles = new Vector3(0, 0, view != null ? 180f - view.transform.eulerAngles.y : 0f);
            }
            foreach (int id in _gone)
            {
                if (_dots.TryGetValue(id, out var d) && d.Rt != null) Object.Destroy(d.Rt.gameObject);
                _dots.Remove(id);
            }
            var goal = wc != null && wc.LoadedScene == _scene ? wc.MoveDestination : null;
            _destination.gameObject.SetActive(goal.HasValue);
            if (goal.HasValue)
            {
                _destination.rectTransform.anchoredPosition = ToMap(goal.Value.x, goal.Value.z);
                _destination.rectTransform.SetAsLastSibling();
            }
            bool wanted = BountyMark.OnScene(_scene, out var at);
            BountyMark.Place(_bounty, wanted, wanted ? ToMap(at.x, at.y) : Vector2.zero);
            _self.rectTransform.SetAsLastSibling();
            string text = x.ToString("0.0", CultureInfo.InvariantCulture) + " , " + z.ToString("0.0", CultureInfo.InvariantCulture);
            if (_coordsBitmap != null)
            {
                _coordsBitmap.Text = text;
                // top edge 64 units above the bottom (BBO: the digits' top 78 px above the bottom of a 954 px window)
                ((RectTransform)_coordsBitmap.transform).anchoredPosition = new Vector2(-Mathf.Round(_coordsBitmap.Width / 2f), 64f);
            }
            else if (_coords != null) _coords.text = text;
        }
    }

    // NPC buttons receive pointer clicks before their parent. Listen on those buttons
    // as well as the viewport, leaving left clicks, drag and scroll to their usual handlers.
    public sealed class SceneMapClick : MonoBehaviour, IPointerClickHandler
    {
        public System.Action<Vector2> Move;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right && !e.dragging && e.eligibleForClick)
                Move?.Invoke(e.position);
        }
    }
}

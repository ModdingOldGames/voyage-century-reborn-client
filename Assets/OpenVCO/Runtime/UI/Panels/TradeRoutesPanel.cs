using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Game;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Trade routes" (OpenVCO feature), laid out like the Anno route editors: the player's routes on the left; across the
    /// top the selected route's name and how its captain behaves (rounds, silver reserve, repairs, auto battle, the answer
    /// to pirates); in the middle the high-seas chart with the ports as clickable marks (a click adds a stop) and the route
    /// as a numbered loop; along the bottom the stops as a strip of cards, each with its orders as coloured goods tiles
    /// (green buy, orange sell, violet quest) with their amounts, and "+ Buy / + Sell / + Quest" pickers that show the
    /// prices seen at the markets. Quests: carrying quests (Bring trade goods, handed in over several trips) are taken and
    /// handed in at their NPC's port and their goods bought where they are sold; the rest of the hold can carry trade goods
    /// for profit on the same voyage. Start / Stop / Resume run the route on the autopilot (<see cref="Captain"/>).
    /// Hotkey Ctrl+R. Drawn as a 0.70 sheet on the <see cref="ScriptUi"/> grid (title band, list wells with the part8 scroll
    /// bar, spin and combo boxes, btn_custom buttons in the bottom band); the goods pickers are a small sheet over the chart.
    /// </summary>
    public sealed class TradeRoutesPanel : UiPanel
    {
        // the ScriptUi grid on a 1000 x 600 sheet: routes column 20-196, route column 214-980
        const float W = 1000, H = 600, M = ScriptUi.Margin, ListW = 176, MapX = 214, MapW = 766, MapY = 128, MapH = 210, StripY = 344, StripH = 196,
            CardW = 240, StatusY = 546;
        static readonly Color BuyColour = new Color(0.25f, 0.55f, 0.28f), SellColour = new Color(0.78f, 0.46f, 0.16f),
            QuestColour = new Color(0.52f, 0.30f, 0.70f), TakeColour = new Color(0.22f, 0.42f, 0.72f), Dim = new Color(0, 0, 0, 0.45f);

        RectTransform _list, _mapArea, _mapContent, _strip, _popup, _popupList;
        Text _status, _popupTitle, _routeInfo;
        RawImage _map;
        InputField _name;
        int _sel = -1, _chart = 1000001;
        float _nextStatus;
        readonly List<SettingsForm> _forms = new List<SettingsForm>();
        RectTransform _settings;

        static Captain Cap => Captain.Instance;
        static AutopilotProfile Profile => Cap.Profile;
        TradeRoute Sel => Profile != null && _sel >= 0 && _sel < Profile.Routes.Count ? Profile.Routes[_sel] : null;
        static WorldAtlas Atlas => AutoPilot.Instance.Atlas;

        protected override VcoWindow Build()
        {
            var w = ScriptUi.Sheet("tradeRoutes", "Trade routes", W, H);
            // routes
            var hdr = ScriptUi.Header(w.transform, M, ScriptUi.BodyTop, ListW, "Routes", "lblRoutes");
            UiTooltip.Attach(hdr.rectTransform, "Your routes. Click a port on the chart to add a stop to the chosen route.\nOrders run at each stop: hand in, sell, take quests, buy.");
            hdr.raycastTarget = true;
            _list = ScriptUi.List(w.transform, M, ScriptUi.BodyTop + 24, ListW, StatusY - 4 - (ScriptUi.BodyTop + 24), out _, "routes");
            float lb = ScriptUi.BandY(H);
            foreach (var b in new[]
            {
                ScriptUi.Button(w.transform, M, lb, 56, "New", NewRoute, "btnNewRoute", "Make a new, empty route."),
                ScriptUi.Button(w.transform, M + 60, lb, 56, "Copy", CopyRoute, "btnCopyRoute", "Copy the chosen route."),
                ScriptUi.Button(w.transform, M + 120, lb, 56, "Delete", DeleteRoute, "btnDeleteRoute", "Delete the chosen route."),
            })
                w.Add(b.name, (RectTransform)b.transform);

            // route name and settings: two rows, two columns
            float y0 = ScriptUi.BodyTop;
            ScriptUi.RowLabel(w.transform, MapX, y0, 44, "Name");
            _name = UiKit.Input(w.transform, MapX + 48, y0, 200, ScriptUi.RowH, "", false, 40, "inRouteName");
            _name.onEndEdit.AddListener(v => { if (Sel != null) { Sel.Name = string.IsNullOrWhiteSpace(v) ? "Route" : v.Trim(); Cap.Touch(); RebuildList(); } });
            _routeInfo = ScriptUi.Label(w.transform, MapX + 260, y0, MapW - 260, "", UiStyle.TextDim, TextAnchor.MiddleLeft, "lblRouteInfo");
            _routeInfo.supportRichText = true;
            _settings = UiKit.Node(w.transform, "settings", MapX, y0 + 26, MapW, 2 * ScriptUi.Pitch);

            // chart
            _mapArea = UiKit.Node(w.transform, "chartArea", MapX, MapY, MapW, MapH);
            UiKit.Paint(_mapArea.gameObject, UiStyle.White, new Color(0.10f, 0.14f, 0.20f, 1f), true);
            _mapArea.gameObject.AddComponent<RectMask2D>();
            _mapContent = UiKit.Node(_mapArea, "chart", 0, 0, MapW, MapH);
            _map = UiKit.Stretch(_mapContent, "map").gameObject.AddComponent<RawImage>();
            _map.raycastTarget = false;
            var mapRim = UiKit.Node(w.transform, "chartRim", MapX, MapY, MapW, MapH);
            ScriptUi.Rim(mapRim, ScriptUi.BoxRim);
            var west = ScriptUi.Button(w.transform, MapX + MapW - 154, MapY + 4, 72, "West chart", () => { _chart = 1000001; RebuildMap(); }, "btnWestChart", "The chart of the Atlantic and the Mediterranean.");
            var east = ScriptUi.Button(w.transform, MapX + MapW - 78, MapY + 4, 72, "East chart", () => { _chart = 1000003; RebuildMap(); }, "btnEastChart", "The chart of the Indian Ocean and the Far East.");
            w.Add(west.name, (RectTransform)west.transform);
            w.Add(east.name, (RectTransform)east.transform);

            // stops strip
            var stripBox = UiKit.Node(w.transform, "stops", MapX, StripY, MapW, StripH);
            ScriptUi.Box(stripBox, null, true);
            var viewport = UiKit.Stretch(stripBox, "viewport", 3, 3, 3, 15);
            viewport.gameObject.AddComponent<RectMask2D>();
            _strip = new GameObject("content", typeof(RectTransform)).GetComponent<RectTransform>();
            _strip.SetParent(viewport, false);
            _strip.anchorMin = new Vector2(0, 0);
            _strip.anchorMax = new Vector2(0, 1);
            _strip.pivot = new Vector2(0, 1);
            _strip.sizeDelta = Vector2.zero;
            var hl = _strip.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6;
            hl.padding = new RectOffset(3, 3, 3, 3);
            hl.childControlWidth = hl.childControlHeight = true;
            hl.childForceExpandWidth = hl.childForceExpandHeight = false;
            _strip.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = stripBox.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _strip;
            scroll.vertical = false;
            scroll.horizontal = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            var barRt = UiKit.Node(stripBox, "scrollbar", 3, StripH - 13, MapW - 6, 10);
            UiKit.Paint(barRt.gameObject, UiStyle.Track, null, true);
            var handle = UiKit.Stretch(UiKit.Stretch(barRt, "slide", 1, 1, 1, 1), "handle");
            var hImg = UiKit.Paint(handle.gameObject, UiStyle.Round, new Color(1f, 0.85f, 0.55f, 1f), true);
            var bar = barRt.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.LeftToRight;
            bar.handleRect = handle;
            bar.targetGraphic = hImg;
            scroll.horizontalScrollbar = bar;
            scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            // run state and controls
            _status = ScriptUi.Label(w.transform, MapX, StatusY, MapW, "", new Color32(240, 220, 120, 255), TextAnchor.MiddleLeft, "lblStatus");
            _status.supportRichText = true;
            float by = ScriptUi.BandY(H), bx = MapX + MapW;
            foreach (var b in new[]
            {
                ScriptUi.Button(w.transform, bx - 238, by, 90, "Start route", StartRoute, "btnStartRoute", "Sail the chosen route from its first stop."),
                ScriptUi.Button(w.transform, bx - 144, by, 74, "Resume", () => { if (!Cap.ResumeRoute()) Say("No stopped route to resume."); }, "btnResumeRoute",
                    "Go on with the stopped route at the stop where it stopped."),
                ScriptUi.Button(w.transform, bx - 66, by, 66, "Stop", () => Cap.Stop("Route stopped"), "btnStopRoute", "Stop the route (Resume goes on from there)."),
            })
                w.Add(b.name, (RectTransform)b.transform);

            // goods / quest picker: a small sheet over the chart (hidden)
            _popup = ScriptUi.SubSheet(w.transform, "picker", (W - 420) / 2f, 70, 420, 440, out _popupTitle);
            _popupList = ScriptUi.List(_popup, ScriptUi.Margin, ScriptUi.BodyTop, 420 - 2 * ScriptUi.Margin, 440 - 34 - ScriptUi.BodyTop, out _, "items");
            ScriptUi.Button(_popup, 420 - ScriptUi.Margin - 65, ScriptUi.BandY(440), 65, "Cancel", () => _popup.gameObject.SetActive(false), "btnPickCancel");
            _popup.gameObject.SetActive(false);
            return w;
        }

        static void Say(string text) => GameUi.Instance?.Panel<MessageBoxPanel>().Info(text);

        protected override void OnHide() => ScriptUi.CloseDropDown();

        protected override void OnShow()
        {
            if (Profile == null) return;
            if (_sel < 0 && Profile.Routes.Count > 0) _sel = Math.Max(0, Profile.Routes.IndexOf(Cap.ActiveRoute));
            if (_sel >= Profile.Routes.Count) _sel = Profile.Routes.Count - 1;
            // start on the chart of the first stop (or the one the ship is on)
            int scene = Client?.World.SceneId ?? 0;
            if (scene == 1000003) _chart = 1000003;
            RebuildAll();
        }

        void RebuildAll()
        {
            ScriptUi.CloseDropDown();
            RebuildList();
            RebuildSettings();
            RebuildMap();
            RebuildStops();
        }

        // ---- routes list ------------------------------------------------------------------------------------------------

        void RebuildList()
        {
            if (_list == null || Profile == null) return;
            UiKit.Clear(_list);
            for (int i = 0; i < Profile.Routes.Count; i++)
            {
                int n = i;
                var r = Profile.Routes[i];
                bool running = Cap.Running && Cap.Mode == AutopilotMode.TradeRoute && Cap.ActiveRoute == r;
                var t = UiKit.Row(_list, (running ? "\u25B6 " : "") + r.Name + "  (" + r.Stops.Count + ")", () => { _sel = n; RebuildAll(); }, i == _sel ? UiStyle.Gold : UiStyle.Text, 12, 20);
                t.gameObject.name = "route " + r.Name;
            }
            if (Profile.Routes.Count == 0) UiKit.Row(_list, "No routes yet: press New.", null, UiStyle.TextDim, 11, 18);
            if (_name != null) _name.SetTextWithoutNotify(Sel?.Name ?? "");
        }

        void NewRoute()
        {
            if (Profile == null) return;
            Profile.Routes.Add(new TradeRoute { Name = string.Format(Core.Loc.Tr("Route {0}"), Profile.Routes.Count + 1) });
            _sel = Profile.Routes.Count - 1;
            Cap.Touch();
            RebuildAll();
        }

        void CopyRoute()
        {
            if (Sel == null) return;
            var copy = SettingsJson.Read<TradeRoute>(SettingsJson.Write(Sel));
            copy.Name = string.Format(Core.Loc.Tr("{0} (copy)"), Sel.Name);
            Profile.Routes.Add(copy);
            _sel = Profile.Routes.Count - 1;
            Cap.Touch();
            RebuildAll();
        }

        void DeleteRoute()
        {
            if (Sel == null) return;
            if (Cap.Running && Cap.ActiveRoute == Sel) Cap.Stop("Route deleted");
            Profile.Routes.RemoveAt(_sel);
            _sel = Math.Min(_sel, Profile.Routes.Count - 1);
            Cap.Touch();
            RebuildAll();
        }

        // ---- route settings ---------------------------------------------------------------------------------------------

        void RebuildSettings()
        {
            if (_settings == null) return;
            UiKit.Clear(_settings);
            _forms.Clear();
            var r = Sel;
            if (r == null) return;
            // left column: the run; right column: pirates and fighting (combo boxes 170 wide for the longer names)
            var a = new SettingsForm(_settings, 340, Cap.Touch);
            a.Column(0, 340);
            a.Stepper("Rounds (0 = until stopped)", () => r.Rounds, v => { r.Rounds = v; UpdateInfo(); }, 0, 999, 1, "", "How many times the route is sailed; 0 = until you stop it. With quests, a round ends when their goods are handed in.");
            a.Stepper("Keep silver", () => r.SilverReserve, v => r.SilverReserve = v, 0, 10000000, 1000, "silver", "Silver the captain never spends on goods.");
            var b = new SettingsForm(_settings, 300, Cap.Touch);
            b.Column(370, 300);
            b.Choice("Pirates", new[] { BribePolicy.Ask, BribePolicy.Fight, BribePolicy.Pay, BribePolicy.PayUpTo },
                new[] { "Ask me (route waits)", "Fight", "Pay the bribe", string.Format(Core.Loc.Tr("Pay up to {0}"), r.MaxBribe) }, () => r.Bribe, v => r.Bribe = v,
                "What the captain answers when pirates demand silver. Fighting uses the Sea battle settings of the Autopilot window.", 170);
            // -2: the route waits for the player; -1: the Autopilot window's sea strategy; else this route's own strategy
            b.Choice("Sea battle", new[] { -2, -1, (int)SeaStrategy.Broadside, (int)SeaStrategy.Kite, (int)SeaStrategy.Aggressive, (int)SeaStrategy.Boarding, (int)SeaStrategy.Defensive },
                new[] { "Wait for me", "Autopilot strategy", "Broadside duel", "Kite at long range", "Aggressive / ram", "Boarding", "Defensive" },
                () => !r.AutoBattle ? -2 : r.OwnStrategy ? (int)r.Strategy : -1,
                v =>
                {
                    r.AutoBattle = v != -2;
                    r.OwnStrategy = v >= 0;
                    if (v >= 0) r.Strategy = (SeaStrategy)v;
                },
                "How the route fights pirates and hostile ships: wait for you, the strategy of the Autopilot window's Sea tab, or one for this route (Boarding needs the Grappling stunt and a grappling hook).", 170);
            _forms.Add(a);
            _forms.Add(b);
            ScriptUi.Button(_settings, MapW - 90, ScriptUi.Pitch - 1, 90, "Battle settings", () => Ui.Panel<AutopilotPanel>().Show(), "btnSeaSettings",
                "Sea battle strategy, retreat and supplies: the Autopilot window (Ctrl+P).");
            UpdateInfo();
        }

        void UpdateInfo()
        {
            var r = Sel;
            if (_routeInfo == null) return;
            if (r == null) { _routeInfo.text = ""; return; }
            var problems = r.Check();
            _routeInfo.text = problems.Count > 0 ? "<color=#ff9a70>" + problems[0] + "</color>"
                : $"{r.Stops.Count} stops, repairs below {r.RepairBelow} % hull, {(r.Rounds == 0 ? "until stopped" : r.Rounds + " round(s)")}";
        }

        // ---- chart ------------------------------------------------------------------------------------------------------

        float _cx, _cz, _cw = 1, _ch = 1;
        Vector2 _offset;

        void RebuildMap()
        {
            if (_mapContent == null) return;
            for (int i = _mapContent.childCount - 1; i >= 0; i--)
            {
                var ch = _mapContent.GetChild(i);
                if (ch != _map.transform) UnityEngine.Object.Destroy(ch.gameObject);
            }
            var sprite = VcoUi.Sprites.Map(_chart);
            _map.texture = sprite != null ? sprite.texture : null;
            _map.color = sprite != null ? Color.white : new Color(0.2f, 0.25f, 0.3f);
            float aspect = sprite != null ? sprite.texture.width / (float)Mathf.Max(1, sprite.texture.height) : 1f;
            float h = MapH, w = h * aspect;
            if (w < MapW) { w = MapW; h = w / aspect; }
            _mapContent.sizeDelta = new Vector2(w, h);
            var ini = UiText.IniOf("map/" + _chart + ".ini");
            if (ini == null) return;
            var g = ini.Global;
            _cx = g.GetFloat("centerx", 0);
            _cz = g.GetFloat("centerz", 0);
            _cw = Mathf.Max(1, g.GetFloat("width", 1));
            _ch = Mathf.Max(1, g.GetFloat("height", 1));
            // centre the view on the route's stops on this chart (else on the chart's middle)
            var stops = StopPoints();
            Vector2 focus = stops.Count > 0 ? stops.Aggregate(Vector2.zero, (s, p) => s + p.Point) / stops.Count : new Vector2(w / 2, h / 2);
            float ox = Mathf.Clamp(MapW / 2 - focus.x, MapW - w, 0), oy = Mathf.Clamp(MapH / 2 - (h - focus.y), MapH - h, 0);
            _mapContent.anchoredPosition = new Vector2(ox, -oy);
            _offset = new Vector2(ox, oy);
            // ports
            foreach (var port in AutoNavigator.Instance.Ports.Where(p => p.OceanScene == _chart))
            {
                var pt = Point(port.X, port.Z);
                var mark = UiKit.Node(_mapContent, "port " + port.Name, 0, 0, 120, 14);
                mark.anchorMin = mark.anchorMax = Vector2.zero;
                mark.pivot = new Vector2(0, 0.5f);
                mark.anchoredPosition = pt;
                bool inRoute = Sel != null && Sel.Stops.Any(s => s.Port == WorldAtlas.PortOf(port.DockScene));
                UiKit.Image(mark, "dot", -4, 3, 8, 8, UiStyle.Circle, inRoute ? new Color(1f, 0.85f, 0.3f) : new Color(0.9f, 0.3f, 0.2f));
                var label = UiKit.Label(mark, 6, 0, 110, 14, port.Name, 10, new Color32(255, 236, 190, 255));
                label.raycastTarget = false;
                var hit = UiKit.Image(mark, "hit", -8, -2, 80, 18, UiStyle.White, new Color(1, 1, 1, 0.001f), true);
                var b = hit.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                var p = port;
                b.onClick.AddListener(() => AddStop(p));
                UiTooltip.Attach(hit.rectTransform, () => PortTip(p));
            }
            DrawRoute(stops);
        }

        Vector2 Point(float x, float z)
        {
            var uv = UiData.MapUv(x, z, _cx, _cz, _cw, _ch);
            return new Vector2(uv.x * _mapContent.sizeDelta.x, uv.y * _mapContent.sizeDelta.y);
        }

        List<(int Index, Vector2 Point)> StopPoints()
        {
            var list = new List<(int, Vector2)>();
            if (Sel == null || _mapContent == null) return list;
            for (int i = 0; i < Sel.Stops.Count; i++)
            {
                var port = PortOf(Sel.Stops[i].Port);
                if (port == null || port.OceanScene != _chart) continue;
                list.Add((i, Point(port.X, port.Z)));
            }
            return list;
        }

        void DrawRoute(List<(int Index, Vector2 Point)> stops)
        {
            if (stops.Count == 0) return;
            var colour = new Color(1f, 0.82f, 0.3f, 0.9f);
            for (int i = 0; i < stops.Count && stops.Count > 1; i++)
            {
                Vector2 a = stops[i].Point, b = stops[(i + 1) % stops.Count].Point;
                // dashed leg
                Vector2 d = b - a;
                float len = d.magnitude;
                float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                for (float s = 6; s < len - 6; s += 9)
                {
                    var dash = UiKit.Image(_mapContent, "leg", 0, 0, 5, 2, UiStyle.White, colour);
                    var rt = dash.rectTransform;
                    rt.anchorMin = rt.anchorMax = Vector2.zero;
                    rt.pivot = new Vector2(0, 0.5f);
                    rt.anchoredPosition = a + d / len * s;
                    rt.localRotation = Quaternion.Euler(0, 0, angle);
                }
                // arrow head at the middle of the leg
                var mid = UiKit.Label(_mapContent, 0, 0, 14, 14, "\u25B6", 10, colour, TextAnchor.MiddleCenter, "arrow");
                var mrt = mid.rectTransform;
                mrt.anchorMin = mrt.anchorMax = Vector2.zero;
                mrt.pivot = new Vector2(0.5f, 0.5f);
                mrt.anchoredPosition = a + d * 0.5f;
                mrt.localRotation = Quaternion.Euler(0, 0, angle);
                mid.raycastTarget = false;
            }
            foreach (var (index, p) in stops)
            {
                var pin = UiKit.Image(_mapContent, "stop" + (index + 1), 0, 0, 18, 18, UiStyle.Circle, new Color(0.15f, 0.12f, 0.05f, 0.95f));
                var rt = pin.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = p + new Vector2(0, 12);
                var n = UiKit.Label(rt, 0, 0, 18, 18, (index + 1).ToString(CultureInfo.InvariantCulture), 11, UiStyle.Gold, TextAnchor.MiddleCenter, "n");
                n.fontStyle = FontStyle.Bold;
                n.raycastTarget = false;
            }
        }

        static PortDestination PortOf(int port) => AutoNavigator.Instance.Ports.FirstOrDefault(p => WorldAtlas.PortOf(p.DockScene) == port);

        static string PortName(int port) => PortOf(port)?.Name ?? UiData.SceneName(port > 9999 ? port : port * 1000 + 1);

        string PortTip(PortDestination p)
        {
            int port = WorldAtlas.PortOf(p.DockScene);
            var sb = new System.Text.StringBuilder("<color=" + UiTooltip.Yellow + ">" + Core.Loc.Tr(p.Name) + "</color>  (" + Core.Loc.Tr(p.Region) + ")\nClick: add as the next stop");
            var stock = Stock(port);
            if (stock.Count > 0)
            {
                sb.Append("\n").Append(Core.Loc.Tr("Market:")).Append(' ');
                sb.Append(string.Join(", ", stock.Take(8).Select(g => Priced(port, g, true))));
                if (stock.Count > 8) sb.Append(", ...");
            }
            return sb.ToString();
        }

        void AddStop(PortDestination p)
        {
            if (Sel == null) NewRoute();
            var r = Sel;
            if (r == null) return;
            r.Stops.Add(new RouteStop { Port = WorldAtlas.PortOf(p.DockScene), Name = p.Name });
            Cap.Touch();
            RebuildList();
            RebuildMap();
            RebuildStops();
            UpdateInfo();
        }

        // ---- stop cards -------------------------------------------------------------------------------------------------

        void RebuildStops()
        {
            if (_strip == null) return;
            UiKit.Clear(_strip);
            var r = Sel;
            if (r == null)
            {
                Card(null, -1);
                return;
            }
            for (int i = 0; i < r.Stops.Count; i++) Card(r.Stops[i], i);
            if (r.Stops.Count == 0) Card(null, -1);
        }

        void Card(RouteStop s, int index)
        {
            const float CardH = StripH - 24;
            var card = new GameObject(s != null ? "stop " + (index + 1) : "empty", typeof(RectTransform)).GetComponent<RectTransform>();
            card.SetParent(_strip, false);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = s != null ? CardW : 420;
            le.preferredHeight = CardH;
            ScriptUi.Box(card, new Color32(24, 20, 30, 240), true);
            if (s == null)
            {
                ScriptUi.Paragraph(card, 10, 10, 400, 60, Sel == null ? "Press New to make a route." : "Click ports on the chart to add the stops of this route.", UiStyle.TextDim, "hint");
                return;
            }
            var r = Sel;
            bool current = Cap.Running && Cap.Mode == AutopilotMode.TradeRoute && Cap.ActiveRoute == r && Cap.Pilot.Route.StopIndex == index;
            ScriptUi.Label(card, 8, 3, CardW - 84, (index + 1) + ". " + Core.Loc.Tr(s.Name), current ? ScriptUi.Running : (Color)UiStyle.Gold, TextAnchor.MiddleLeft, "title");
            int i = index;
            UiTooltip.Attach(ScriptUi.Arrow(card, CardW - 66, 3, 2, () => MoveStop(i, -1), "left"), "Move this stop earlier");
            UiTooltip.Attach(ScriptUi.Arrow(card, CardW - 50, 3, 3, () => MoveStop(i, 1), "right"), "Move this stop later");
            UiTooltip.Attach(ScriptUi.CloseButton(card, CardW - 28, 2, () => RemoveStop(i), "remove"), "Remove this stop");
            UiKit.Image(card, "rule", 6, 24, CardW - 12, 1, UiStyle.White, ScriptUi.Rule);
            float y = 29, by = CardH - 26;
            var orders = s.Orders.OrderBy(o => Order(o.Kind)).ToList();
            foreach (var o in orders)
            {
                if (y > by - 24) { ScriptUi.Label(card, 8, y - 2, CardW - 16, "...", UiStyle.TextDim, TextAnchor.MiddleLeft, "more"); break; }
                Tile(card, s, o, y);
                y += 24;
            }
            if (orders.Count == 0) ScriptUi.Paragraph(card, 8, y, CardW - 16, 30, "No orders: the ship only calls here.", UiStyle.TextDim, "none");
            float bw = (CardW - 12 - 8) / 3f;
            ScriptUi.Button(card, 6, by, bw, "+ Buy", () => PickBuy(s), "addBuy", "Buy trade goods at this stop.");
            ScriptUi.Button(card, 6 + bw + 4, by, bw, "+ Sell", () => PickSell(s), "addSell", "Sell trade goods at this stop.");
            ScriptUi.Button(card, 6 + 2 * (bw + 4), by, bw, "+ Quest", () => PickQuest(s), "addQuest", "Take, carry and hand in a carrying quest at this stop.");
        }

        static int Order(OrderKind k) => k switch
        {
            OrderKind.DeliverQuest => 0,
            OrderKind.Sell => 1,
            OrderKind.AcceptQuest => 2,
            OrderKind.BuyForQuest => 3,
            _ => 4,
        };

        void Tile(RectTransform card, RouteStop s, RouteOrder o, float y)
        {
            var row = UiKit.Node(card, "order", 6, y, CardW - 12, 22);
            UiKit.Paint(row.gameObject, UiStyle.White, Dim, true);
            (string tag, Color colour) = o.Kind switch
            {
                OrderKind.Buy => ("BUY", BuyColour),
                OrderKind.Sell => ("SELL", SellColour),
                OrderKind.AcceptQuest => ("TAKE", TakeColour),
                OrderKind.DeliverQuest => ("HAND IN", QuestColour),
                _ => ("QUEST", BuyColour),
            };
            var chip = UiKit.Image(row, "tag", 1, 1, 52, 20, UiStyle.White, colour);
            ScriptUi.Label(chip.rectTransform, 0, 0, 52, Core.Loc.Tr(tag), Color.white, TextAnchor.MiddleCenter, "t").raycastTarget = false;
            string what;
            switch (o.Kind)
            {
                case OrderKind.AcceptQuest:
                case OrderKind.DeliverQuest:
                    what = QuestName(o.QuestId) + QuestProgressText(o.QuestId);
                    break;
                case OrderKind.BuyForQuest:
                    what = Core.Loc.Tr(GoodsName(QuestGoods(o.QuestId))) + " (" + Core.Loc.Tr(QuestName(o.QuestId)) + ")";
                    break;
                default:
                    what = Priced(s.Port, o.Goods, o.Kind == OrderKind.Buy);
                    break;
            }
            float rw = CardW - 12;
            bool amount = o.Kind == OrderKind.Buy || o.Kind == OrderKind.Sell || o.Kind == OrderKind.BuyForQuest;
            // amount: down arrow, value, up arrow (as the spin boxes); x removes the order; the whole tile has the details
            float ax = rw - 18 - 66;
            var label = ScriptUi.Label(row, 56, 1, (amount ? ax : rw - 18) - 58, what, UiStyle.Text, TextAnchor.MiddleLeft, "what");
            label.raycastTarget = false;
            UiTooltip.Attach(row, () => Describe(s, o));
            if (amount)
            {
                string shown = o.Amount > 0 ? o.Amount.ToString(CultureInfo.InvariantCulture) : o.Kind == OrderKind.Buy ? "fill" : "all";
                ScriptUi.Arrow(row, ax, 4.5f, 1, () => { o.Amount = Mathf.Max(0, o.Amount - 10); Cap.Touch(); RebuildStops(); }, "minus");
                ScriptUi.Label(row, ax + 19, 1, 28, Core.Loc.Tr(shown), UiStyle.Value, TextAnchor.MiddleCenter, "amount");
                ScriptUi.Arrow(row, ax + 47, 4.5f, 0, () => { o.Amount += 10; Cap.Touch(); RebuildStops(); }, "plus");
            }
            ScriptUi.Button(row, rw - 17, 2, 16, "x", () => { s.Orders.Remove(o); Cap.Touch(); RebuildStops(); RebuildMap(); }, "remove", "Remove this order", 18);
        }

        string Describe(RouteStop s, RouteOrder o)
        {
            switch (o.Kind)
            {
                case OrderKind.Buy:
                    return "<color=" + UiTooltip.Yellow + ">" + Head("Buy", GoodsName(o.Goods)) + "</color>\n" + (o.Amount > 0 ? "until " + o.Amount + " are aboard" : "fill the hold") + PriceLines(o.Goods);
                case OrderKind.Sell:
                    return "<color=" + UiTooltip.Yellow + ">" + Head("Sell", GoodsName(o.Goods)) + "</color>\n" + (o.Amount > 0 ? "Amount: " + o.Amount : "all that is aboard") + PriceLines(o.Goods);
                case OrderKind.AcceptQuest:
                    return "<color=" + UiTooltip.Yellow + ">" + Head("Take the quest", QuestName(o.QuestId)) + "</color>\n" + QuestLine(o.QuestId);
                case OrderKind.DeliverQuest:
                    return "<color=" + UiTooltip.Yellow + ">" + Head("Hand in", QuestName(o.QuestId)) + "</color>\nThe goods aboard are handed in; a carrying quest counts every delivery.\n" + QuestLine(o.QuestId);
                default:
                    return "<color=" + UiTooltip.Yellow + ">" + Head("Buy goods for the quest", QuestName(o.QuestId)) + "</color>\nBuys what the quest still needs (minus what was delivered and is aboard)" + (o.Amount > 0 ? ", at most " + o.Amount + " per visit" : "") + ".\n" + QuestLine(o.QuestId);
            }
        }

        /// <summary>The head of an order's tip: what is done and with what, each translated by itself.</summary>
        static string Head(string deed, string with) => Core.Loc.Tr(deed) + ": " + Core.Loc.Tr(with);

        void MoveStop(int i, int by)
        {
            var r = Sel;
            int j = i + by;
            if (r == null || j < 0 || j >= r.Stops.Count) return;
            (r.Stops[i], r.Stops[j]) = (r.Stops[j], r.Stops[i]);
            Cap.Touch();
            RebuildMap();
            RebuildStops();
        }

        void RemoveStop(int i)
        {
            var r = Sel;
            if (r == null || i < 0 || i >= r.Stops.Count) return;
            r.Stops.RemoveAt(i);
            Cap.Touch();
            RebuildList();
            RebuildMap();
            RebuildStops();
            UpdateInfo();
        }

        // ---- pickers ----------------------------------------------------------------------------------------------------

        void OpenPicker(string title)
        {
            _popupTitle.text = title;
            UiKit.Clear(_popupList);
            _popup.gameObject.SetActive(true);
            _popup.SetAsLastSibling();
        }

        void Pick(string text, Action chosen, Color? colour = null)
        {
            UiKit.Row(_popupList, text, () =>
            {
                _popup.gameObject.SetActive(false);
                chosen();
                Cap.Touch();
                RebuildStops();
                RebuildMap();
                UpdateInfo();
            }, colour ?? UiStyle.Text, 12, 20);
        }

        static List<string> Stock(int port) => Atlas.Shops(ViewId.TradeGoods, port).SelectMany(n => n.Shop[ViewId.TradeGoods]).Distinct().ToList();

        void PickBuy(RouteStop s)
        {
            OpenPicker(string.Format(Core.Loc.Tr("Buy at {0}"), Core.Loc.Tr(s.Name)));
            var stock = Stock(s.Port);
            if (stock.Count == 0) UiKit.Row(_popupList, "No trade-goods market is known in this port.", null, UiStyle.TextDim, 11, 18);
            int next = NextPort(s);
            foreach (string g in stock.OrderBy(ShownGoods, StringComparer.CurrentCultureIgnoreCase))
            {
                string goods = g;
                int? margin = Cap.Pilot?.Prices.Margin(s.Port, next, g);
                string text = margin != null ? string.Format(Core.Loc.Tr("{0}  buy {1}   next stop {2}"), ShownGoods(g), Cap.Pilot.Prices.Get(s.Port, g)?.Buy ?? 0, (margin >= 0 ? "+" : "") + margin) : Priced(s.Port, g, true);
                Pick(text, () => s.Orders.Add(new RouteOrder { Kind = OrderKind.Buy, Goods = goods }), margin > 0 ? new Color32(170, 240, 150, 255) : (Color?)null);
            }
        }

        void PickSell(RouteStop s)
        {
            OpenPicker(string.Format(Core.Loc.Tr("Sell at {0}"), Core.Loc.Tr(s.Name)));
            var r = Sel;
            var goods = new List<string>();
            // what the route buys elsewhere first, then the cargo aboard, then every known trade good
            foreach (var st in r.Stops) foreach (var o in st.Orders) if (o.Kind == OrderKind.Buy && st != s && !goods.Contains(o.Goods)) goods.Add(o.Goods);
            if (Cap.Pilot != null) foreach (var slot in Cap.Pilot.Context.See.Cargo) if (!goods.Contains(slot.Name) && Atlas.IsTradeGood(slot.Name)) goods.Add(slot.Name);
            int first = goods.Count;
            foreach (string g in Atlas.Shops(ViewId.TradeGoods).SelectMany(n => n.Shop[ViewId.TradeGoods]).Distinct().OrderBy(ShownGoods, StringComparer.CurrentCultureIgnoreCase)) if (!goods.Contains(g)) goods.Add(g);
            var local = new HashSet<string>(Stock(s.Port));
            for (int i = 0; i < goods.Count; i++)
            {
                string g = goods[i];
                if (i == first && first > 0) UiKit.Row(_popupList, "Other trade goods", null, UiStyle.Gold, 11, 18);
                string text = Priced(s.Port, g, false);
                if (local.Contains(g)) text = string.Format(Core.Loc.Tr("{0}   (sold here: low price)"), text);
                Pick(text, () => s.Orders.Add(new RouteOrder { Kind = OrderKind.Sell, Goods = g }), local.Contains(g) ? (Color?)UiStyle.TextDim : null);
            }
        }

        void PickQuest(RouteStop s)
        {
            OpenPicker(string.Format(Core.Loc.Tr("Quests at {0}"), Core.Loc.Tr(s.Name)));
            var ctx = Cap.Pilot?.Context;
            var accepted = ctx != null ? TradeRouteBehaviour.Accepted(ctx) : new HashSet<int>();
            var completed = ctx != null ? TradeRouteBehaviour.Completed(ctx) : new HashSet<int>();
            var stock = new HashSet<string>(Stock(s.Port));
            int rows = 0;
            // carrying quests whose NPC is in this port: take + hand in here
            UiKit.Row(_popupList, "Take and hand in here (carrying quests)", null, UiStyle.Gold, 11, 18);
            foreach (var q in Atlas.Quests.Values.Where(q => q.Kind == "Bring" && q.Item.Length > 0 && q.Count > 1 && Atlas.IsTradeGood(q.Item))
                         .Where(q => NpcPort(q.Giver) == s.Port || NpcPort(q.ReturnTo) == s.Port).Where(q => !completed.Contains(q.Id)).OrderBy(q => QuestName(q.Id), StringComparer.CurrentCultureIgnoreCase))
            {
                var quest = q;
                bool mine = accepted.Contains(q.Id);
                string offer = mine ? string.Format(Core.Loc.Tr("{0}  {1} x {2}  (accepted)"), QuestName(q.Id), q.Count, Core.Loc.Tr(GoodsName(q.Item)))
                    : QuestName(q.Id) + "  " + q.Count + " x " + Core.Loc.Tr(GoodsName(q.Item));
                Pick(offer, () => AddQuest(s, quest), mine ? new Color32(150, 220, 255, 255) : (Color?)null);
                rows++;
            }
            // goods of a quest (accepted, or in this route) sold here: buy them here
            var wanted = Atlas.Quests.Values.Where(q => q.Item.Length > 0 && stock.Contains(q.Item) && (accepted.Contains(q.Id) || Sel.QuestIds.Contains(q.Id))).ToList();
            if (wanted.Count > 0)
            {
                UiKit.Row(_popupList, "Buy quest goods here", null, UiStyle.Gold, 11, 18);
                foreach (var q in wanted)
                {
                    var quest = q;
                    int price = Captain.Instance.Pilot?.Prices.Get(s.Port, q.Item)?.Buy ?? 0;
                    string goods = Core.Loc.Tr(GoodsName(q.Item));
                    Pick(price > 0 ? string.Format(Core.Loc.Tr("{0}  buy {1} for {2}"), goods, price, QuestName(q.Id)) : goods + " (" + QuestName(q.Id) + ")", () => s.Orders.Add(new RouteOrder { Kind = OrderKind.BuyForQuest, QuestId = quest.Id, Goods = quest.Item }));
                    rows++;
                }
            }
            if (rows == 0) UiKit.Row(_popupList, "No carrying quest here, and no quest goods on sale.", null, UiStyle.TextDim, 11, 18);
        }

        /// <summary>A carrying quest: taken and handed in at its NPC's stop(s); its goods bought at the route's stops that sell them.</summary>
        void AddQuest(RouteStop s, AtlasQuest q)
        {
            var r = Sel;
            RouteStop giverStop = r.Stops.FirstOrDefault(x => x.Port == NpcPort(q.Giver)) ?? s;
            RouteStop handStop = r.Stops.FirstOrDefault(x => x.Port == NpcPort(q.ReturnTo)) ?? s;
            if (!giverStop.Orders.Any(o => o.Kind == OrderKind.AcceptQuest && o.QuestId == q.Id))
                giverStop.Orders.Add(new RouteOrder { Kind = OrderKind.AcceptQuest, QuestId = q.Id, Goods = q.Item });
            if (!handStop.Orders.Any(o => o.Kind == OrderKind.DeliverQuest && o.QuestId == q.Id))
                handStop.Orders.Add(new RouteOrder { Kind = OrderKind.DeliverQuest, QuestId = q.Id, Goods = q.Item });
            bool buying = false;
            foreach (var st in r.Stops)
                if (Stock(st.Port).Contains(q.Item) && !st.Orders.Any(o => o.Kind == OrderKind.BuyForQuest && o.QuestId == q.Id))
                {
                    st.Orders.Add(new RouteOrder { Kind = OrderKind.BuyForQuest, QuestId = q.Id, Goods = q.Item });
                    buying = true;
                    break;
                }
            if (!buying && !r.Stops.Any(st => st.Orders.Any(o => o.Kind == OrderKind.BuyForQuest && o.QuestId == q.Id)))
            {
                var markets = Atlas.Shops(ViewId.TradeGoods).Where(n => n.Shop[ViewId.TradeGoods].Contains(q.Item)).Select(n => WorldAtlas.PortOf(n.Scene)).Distinct()
                    .Select(p => Core.Loc.Tr(PortName(p))).Take(6).ToList();
                // whole sentences, the names put in translated: a list of ports inside a sentence is not looked up
                Say(markets.Count > 0
                    ? string.Format(Core.Loc.Tr("{0} is not sold at the stops of this route. Add a stop where it is sold ({1}) and use + Quest there."), ShownGoods(q.Item), string.Join(", ", markets))
                    : string.Format(Core.Loc.Tr("{0} is not sold at the stops of this route. Add a stop where it is sold and use + Quest there."), ShownGoods(q.Item)));
            }
        }

        static int NpcPort(int npc)
        {
            var n = npc == 0 ? null : Atlas.Npcs.FirstOrDefault(x => x.Id == npc);
            return n != null ? WorldAtlas.PortOf(n.Scene) : 0;
        }

        int NextPort(RouteStop s)
        {
            var r = Sel;
            int i = r.Stops.IndexOf(s);
            return r.Stops.Count > 1 ? r.Stops[(i + 1) % r.Stops.Count].Port : 0;
        }

        // ---- names and prices ----------------------------------------------------------------------------------------------

        static string GoodsName(string key) => string.IsNullOrEmpty(key) ? "?" : UiText.Get(key) ?? key;

        /// <summary>The name as the player reads it; lists are sorted by it.</summary>
        static string ShownGoods(string key) => Core.Loc.Tr(GoodsName(key));

        static string QuestGoods(int id) => Atlas.Quests.TryGetValue(id, out var q) ? q.Item : "";

        /// <summary>In the player's language, as in his journal: a long name inside a longer line would not be looked up.</summary>
        static string QuestName(int id) => Atlas.Quests.TryGetValue(id, out var q) && q.Name.Length > 0 ? Core.Loc.Tr(q.Name) : "quest " + id;

        static string QuestProgressText(int id)
        {
            var ctx = Captain.Instance.Pilot?.Context;
            if (ctx == null || !TradeRouteBehaviour.Accepted(ctx).Contains(id)) return "";
            return "  " + TradeRouteBehaviour.QuestProgress(ctx, id) + "/" + TradeRouteBehaviour.QuestCount(ctx, id);
        }

        static string QuestLine(int id)
        {
            if (!Atlas.Quests.TryGetValue(id, out var q)) return "";
            var ctx = Captain.Instance.Pilot?.Context;
            string state = ctx == null ? "" : TradeRouteBehaviour.Completed(ctx).Contains(id) && !TradeRouteBehaviour.Accepted(ctx).Contains(id) ? "completed"
                : TradeRouteBehaviour.Accepted(ctx).Contains(id) ? "delivered " + TradeRouteBehaviour.QuestProgress(ctx, id) + " of " + q.Count : "not taken yet";
            return q.Count + " x " + GoodsName(q.Item) + " to " + (Atlas.Npcs.FirstOrDefault(n => n.Id == q.ReturnTo)?.Called ?? "?") + " in " + PortName(NpcPort(q.ReturnTo)) + (state.Length > 0 ? "  (" + state + ")" : "");
        }

        /// <summary>A good with the price seen in this port, in the player's language ("Silver  buy 26" as a whole was not looked up).</summary>
        static string Priced(int port, string goods, bool buy)
        {
            var n = Captain.Instance.Pilot?.Prices.Get(port, goods);
            int v = n == null ? 0 : buy ? n.Buy : n.Sell;
            return v > 0 ? string.Format(Core.Loc.Tr(buy ? "{0}  buy {1}" : "{0}  sells {1}"), ShownGoods(goods), v) : ShownGoods(goods);
        }

        string PriceLines(string goods)
        {
            var r = Sel;
            var pb = Cap.Pilot?.Prices;
            if (r == null || pb == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var st in r.Stops)
            {
                var n = pb.Get(st.Port, goods);
                if (n == null) continue;
                sb.Append("\n").Append(st.Name).Append(": ");
                if (n.Buy > 0) sb.Append("buy ").Append(n.Buy).Append(' ');
                if (n.Sell > 0) sb.Append("sells ").Append(n.Sell);
            }
            return sb.Length > 0 ? "\nPrices seen:" + sb : "\nNo prices seen yet (they are noted at each market visit).";
        }

        // ---- run ----------------------------------------------------------------------------------------------------------

        void StartRoute()
        {
            var r = Sel;
            if (r == null) { Say("Make a route first."); return; }
            var problems = r.Check();
            if (problems.Count > 0) { Say(problems[0]); return; }
            if (Cap.StartRoute(r)) RebuildList();
        }

        public override void Tick()
        {
            if (Time.unscaledTime < _nextStatus) return;
            _nextStatus = Time.unscaledTime + 0.5f;
            if (_status == null) return;
            var route = Cap.Pilot?.Route;
            string s = Cap.Status;
            string last = route != null && route.Journal.Count > 0 ? route.Journal[route.Journal.Count - 1] : "";
            bool mine = Cap.Mode == AutopilotMode.TradeRoute;
            // the parts are translated one by one (no table knows the line as a whole); the journal names goods by their keys
            last = System.Text.RegularExpressions.Regex.Replace(last, "\\bIDName\\w+", m => GoodsName(m.Value));
            string line = (mine ? string.Format(Core.Loc.Tr("Running: {0}"), Core.Loc.Tr(s)) : s.Length > 0 ? string.Format(Core.Loc.Tr("Last: {0}"), Core.Loc.Tr(s)) : Core.Loc.Tr("Not running."))
                + (last.Length > 0 && mine ? "  <color=#c8c0a8>(" + Core.Loc.Tr(last) + ")</color>" : "");
            if (_status.text != line) _status.text = line;
        }

        // ---- QA (AgentBridge) ------------------------------------------------------------------------------------------------

        public void Select(int index)
        {
            _sel = index;
            RebuildAll();
        }

        public string QaAddStop(string portName)
        {
            var p = AutoNavigator.Instance.PortByName(portName);
            if (p == null) return "no port " + portName;
            AddStop(p);
            return "stop " + Sel.Stops.Count + " " + p.Name;
        }

        public string QaOrder(int stop, string kind, string goodsOrQuest, int amount)
        {
            var r = Sel;
            if (r == null || stop < 1 || stop > r.Stops.Count) return "no stop";
            var s = r.Stops[stop - 1];
            if (!Enum.TryParse(kind, true, out OrderKind k)) return "kind?";
            var o = new RouteOrder { Kind = k, Amount = amount };
            if (int.TryParse(goodsOrQuest, out int q)) { o.QuestId = q; o.Goods = QuestGoods(q); }
            else
            {
                // a shown name or a key
                string key = Atlas.Shops(ViewId.TradeGoods).SelectMany(n => n.Shop[ViewId.TradeGoods]).Distinct()
                    .FirstOrDefault(g => g == goodsOrQuest || string.Equals(GoodsName(g), goodsOrQuest, StringComparison.OrdinalIgnoreCase));
                if (key == null) return "no goods " + goodsOrQuest;
                o.Goods = key;
            }
            if (k == OrderKind.AcceptQuest || k == OrderKind.DeliverQuest) AddQuest(s, Atlas.Quests[o.QuestId]);
            else s.Orders.Add(o);
            Cap.Touch();
            RebuildStops();
            RebuildMap();
            UpdateInfo();
            return o.ToString();
        }

        public void QaStart() => StartRoute();
    }
}

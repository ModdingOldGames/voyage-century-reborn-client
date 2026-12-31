using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Bots.Navigation;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Auto Navigate" port picker (OpenVCO feature): the original sheet frame (part7/part8 Other_00000251_Other_00000269,
    /// as the fleet / team / guild sheets), a search box, the recent destinations, then the chart's ports grouped by region
    /// with the rough distance and ETA from the ship (atlas route, measured ship speed); "World Map" opens the chart to
    /// click a port mark instead. A row click selects, "Set Sail" (or a second click) starts.
    /// </summary>
    public sealed class AutoNavigatePanel : UiPanel
    {
        const float W = 349, H = 511;
        RectTransform _list;
        ScrollRect _scroll;
        InputField _search;
        Text _detail;
        PortDestination _selected;
        string _filter = "";
        float _nextRefresh;
        readonly List<(PortDestination Port, Text Info, Text Name)> _rows = new List<(PortDestination, Text, Text)>();

        protected override VcoWindow Build()
        {
            var bg = VcoUi.Sprites.Draw("Other_00000251_Other_00000269");
            var w = UiKit.Panel("autoNavigate", null, W, H, 337, 120, false, bg);
            var title = UiKit.Label(w.transform, 0, 14, W, 20, "Auto Navigate", 14, UiStyle.Gold, TextAnchor.MiddleCenter, "lblTitle");
            title.fontStyle = FontStyle.Bold;
            var close = UiKit.IconButton(w.transform, W - 34, 12, 22, 21, VcoUi.Sprites.Draw("BTN_OUT_CLOSEWINDOW") ?? UiStyle.Close, () => w.RequestClose(), "btnClose");
            w.Add("btnClose", (RectTransform)close.transform);
            UiKit.Label(w.transform, 22, 44, 60, 18, "Find port:", 12, UiStyle.Text, TextAnchor.MiddleLeft, "lblSearch");
            _search = UiKit.Input(w.transform, 88, 42, 230, 22, "", false, 24, "inSearch");
            w.Add("inSearch", (RectTransform)_search.transform);
            _search.onValueChanged.AddListener(v => { _filter = (v ?? "").Trim(); Rebuild(); });
            _list = UiKit.ScrollList(w.transform, 18, 70, W - 36, 304, out _scroll, "ports", true);
            _detail = UiKit.Label(w.transform, 22, 380, W - 44, 34, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "lblDetail", true);
            // the 0.70 auto-track window's X / Z boxes and Move button (dlgAutoPath inputboxX / inputboxZ / btnMove)
            UiKit.Label(w.transform, 22, 422, 50, 22, "Sail to X", 12, UiStyle.Text, TextAnchor.MiddleLeft, "lblSailTo");
            _x = UiKit.Input(w.transform, 78, 422, 60, 22, "", false, 6, "inputboxX");
            UiKit.Label(w.transform, 146, 422, 14, 22, "Z", 12, UiStyle.Text, TextAnchor.MiddleLeft, "lblZ");
            _z = UiKit.Input(w.transform, 162, 422, 60, 22, "", false, 6, "inputboxZ");
            var move = UiKit.Button(w.transform, 256, 422, 72, 22, "Move", GoToSpot, "btnMove");
            w.Add("inputboxX", (RectTransform)_x.transform);
            w.Add("inputboxZ", (RectTransform)_z.transform);
            w.Add("btnMove", (RectTransform)move.transform);
            foreach (var b in new[]
            {
                UiKit.Button(w.transform, 22, 452, 72, 22, "World Map", PickOnMap, "btnWorldMap"),
                UiKit.Button(w.transform, 139, 452, 72, 22, "Set Sail", () => Go(_selected), "btnSetSail"),
                UiKit.Button(w.transform, 256, 452, 72, 22, "Close", () => w.RequestClose(), "btnCancel"),
            })
                w.Add(b.name, (RectTransform)b.transform);
            UiKit.Label(w.transform, 22, 480, W - 44, 16, "Stops at once on pirates, a hit or your own orders.  Ctrl+N", 11, UiStyle.TextDim, TextAnchor.MiddleLeft, "lblHint");
            return w;
        }

        InputField _x, _z;

        /// <summary>"Move": sail to the typed spot of this sea (the 0.70 auto path's btnMove); a hit makes the guns answer
        /// first, then the voyage goes on.</summary>
        void GoToSpot()
        {
            if (!float.TryParse(_x.text, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(_z.text, NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                Ui.Panel<MessageBoxPanel>().Info("Type the X and Z coordinates first.");
                return;
            }
            AutoNavigator.Instance.Cancel();
            if (AutoPilot.Instance.SeekTo(x, z)) Hide();
        }

        protected override void OnShow()
        {
            if (_search != null) _search.text = "";
            _filter = "";
            Rebuild();
        }

        public override void Tick()
        {
            // the voyage may only be set on the high seas: the picker closes when the ship leaves them
            if (!AutoNavigator.OnHighSeas(Client) || !AutoNavigator.OptionOn) { Hide(); return; }
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 1f;
            foreach (var r in _rows) if (r.Info != null) r.Info.text = Info(r.Port, out _);
            ShowDetail();
        }

        string Info(PortDestination p, out bool reachable)
        {
            float d = AutoNavigator.Instance.Estimate(p, out float eta);
            reachable = d >= 0f;
            if (!reachable) return "no route";
            return Mathf.RoundToInt(d).ToString(CultureInfo.InvariantCulture) + "  ~" + Core.Loc.Tr(VoyagePilot.Eta(eta));
        }

        bool Match(PortDestination p) => _filter.Length == 0 || Core.Loc.Holds(p.Name, _filter)
            || Core.Loc.Holds(p.Region, _filter);

        void Rebuild()
        {
            if (_list == null) return;
            UiKit.Clear(_list);
            _rows.Clear();
            var nav = AutoNavigator.Instance;
            int scene = Client?.World.SceneId ?? 0;
            var recent = nav.Recent.FindAll(Match);
            if (recent.Count > 0)
            {
                Header("Recent destinations");
                foreach (var p in recent) PortRow(p);
            }
            // this chart's ports first, then the other chart's (reached through the ocean link between them)
            var ports = new List<PortDestination>(nav.Ports.FindAll(Match));
            ports.Sort((a, b) =>
            {
                int ca = a.OceanScene == scene ? 0 : 1, cb = b.OceanScene == scene ? 0 : 1;
                if (ca != cb) return ca.CompareTo(cb);
                int r = string.Compare(a.Region, b.Region, StringComparison.Ordinal);
                return r != 0 ? r : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            string region = null;
            foreach (var p in ports)
            {
                if (p.Region != region) { region = p.Region; Header(Core.Loc.Tr(region) + (p.OceanScene != scene ? "  (" + Core.Loc.Tr("other chart") + ")" : "")); }
                PortRow(p);
            }
            if (_rows.Count == 0) UiKit.Row(_list, "No port matches \"" + _filter + "\".", null, UiStyle.TextDim, 12, 18);
            if (_selected != null && !Match(_selected)) _selected = null;
            ShowDetail();
        }

        void Header(string text)
        {
            var t = UiKit.Row(_list, text, null, UiStyle.Gold, 12, 18);
            t.fontStyle = FontStyle.Bold;
        }

        void PortRow(PortDestination p)
        {
            var port = p;
            string info = Info(p, out bool reachable);
            var name = UiKit.Row(_list, "   " + p.Name, () => Click(port), reachable ? UiStyle.Text : UiStyle.TextDim, 12, 18);
            name.gameObject.name = "port " + p.Name;
            var row = name.transform.parent;
            var nle = name.gameObject.AddComponent<LayoutElement>();
            nle.flexibleWidth = 1;
            var infoGo = new GameObject("info", typeof(RectTransform));
            infoGo.transform.SetParent(row, false);
            var t = UiKit.Text(infoGo, info, 11, reachable ? new Color32(200, 220, 170, 255) : UiStyle.TextDim, TextAnchor.MiddleRight);
            t.raycastTarget = false;
            var le = infoGo.AddComponent<LayoutElement>();
            le.preferredWidth = 110;
            le.flexibleWidth = 0;
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            _rows.Add((p, t, name));
        }

        float _lastClick;
        PortDestination _lastClicked;

        void Click(PortDestination p)
        {
            // a second click on the same row sets sail (the original lists act on a double click)
            if (_lastClicked == p && Time.unscaledTime - _lastClick < 0.4f) { Go(p); return; }
            _lastClicked = p;
            _lastClick = Time.unscaledTime;
            _selected = p;
            foreach (var r in _rows) if (r.Name != null) r.Name.color = r.Port == p ? UiStyle.Gold : UiStyle.Text;
            ShowDetail();
        }

        void ShowDetail()
        {
            if (_detail == null) return;
            if (_selected == null) { _detail.text = "Choose a port, or click one on the World Map."; return; }
            string info = Info(_selected, out bool reachable);
            _detail.text = "<color=#f0d060>" + Core.Loc.Tr(_selected.Name) + "</color>  (" + Core.Loc.Tr(_selected.Region) + ")\n"
                + (reachable ? string.Format(Core.Loc.Tr("Distance {0} left  - berth beside the Docker"), info.Replace("  ~", ", ~")) : Core.Loc.Tr("No known route from here."));
        }

        void PickOnMap()
        {
            Hide();
            Ui.Panel<WorldMapPanel>().PickPort(Client?.World.SceneId ?? 0, (name, map, x, z) =>
            {
                PortDestination best = null;
                float bd = 12f * 12f;
                foreach (var p in AutoNavigator.Instance.Ports)
                {
                    if (p.OceanScene != map) continue;
                    float d = (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z);
                    if (d < bd) { bd = d; best = p; }
                }
                if (best == null) best = AutoNavigator.Instance.PortByName(name);
                if (best == null) { Ui.Panel<MessageBoxPanel>().Info("Auto Navigate knows no berth at " + name + "."); return; }
                Go(best);
            });
        }

        void Go(PortDestination p)
        {
            if (p == null) { Ui.Panel<MessageBoxPanel>().Info("Choose a port first."); return; }
            if (AutoNavigator.Instance.SetCourse(p)) Hide();
        }

        /// <summary>QA: selects a port row by name (as a click).</summary>
        public bool Select(string name)
        {
            var p = AutoNavigator.Instance.PortByName(name);
            if (p == null) return false;
            if (_search != null) _search.text = name;
            Click(p);
            return true;
        }
    }
}

using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Logbook (Ctrl+F, DlgLog.xml, parchment 348 x 512 from part4). The XML says (0, 185); the client moves it into the
    /// right-hand column: the 1.21 capture 13-windows/logbook.png has the frame's gold edge at x 682 and the navy band at
    /// y 137, i.e. the window at (675, 115) like the Control Panel. Docked to the right edge like the other column windows.
    /// Tabs rbtnfinding / rbtnmemorabilia / rbtncurjob show wndLogBook0 / 1 / 2 (each 315 x 412 at 26, 82):
    ///   0 Discoveries: nine 82 x 96 tiles (user/dlgLog/Finding/Tile: imgfront finding_tile, lblName 20, 83) showing the
    ///     discoveries made (task_finding rows: the finding's name key) of the category picked on the right (rbtnNatural /
    ///     rbtnAnimal / rbtnPlant / rbtnFerly / rbtnConch) and the level picked below (rbtnlevel1-10; rbtnlevel0 = all),
    ///     each with its 64 x 64 finding_*.ini image; a click opens its card (dlgFinding). btnLeft / btnRight page,
    ///     lblFindingInfo "page/pages";
    ///   1 Memorabilia: lblMemoryName (centred), mlbMemorabilia (33, 39, 260 x 156) over mlbMemorabiliaIntro (33, 229),
    ///     each under a PART5 rule (Memory rows);
    ///   2 Current Mission: lblTitle (the selected mission), mlbTask (accepted missions; a click picks, a second click
    ///     watches it) over mlbTaskComplete (the picked mission's records and the RW_LIST log).
    /// List text: ST12, wrapped by character at the list's text width (the scroll bar column, 20 px, excluded), paged by
    /// the list's own scroll arrows.
    /// </summary>
    public sealed class VoyageArchivePanel : UiPanel, IUiInit
    {
        public override bool RightSlot => true;
        int _tab = 0, _page, _picked = -1, _findingCategory = 1, _findingLevel;
        static readonly string[] FindingRadios = { "rbtnNatural", "rbtnAnimal", "rbtnPlant", "rbtnFerly", "rbtnConch" };
        readonly List<FindingEntry> _shownFindings = new List<FindingEntry>();
        static readonly Color Ink = new Color32(58, 34, 14, 255);
        static readonly Color InkLight = new Color32(110, 70, 30, 255);
        readonly Dictionary<string, TextBox> _boxes = new Dictionary<string, TextBox>();
        readonly List<int> _missions = new List<int>();

        public void Init() => Ui.Table += t => { if (IsOpen) Refresh(); };

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgLog");
            if (w == null) return UiKit.Panel("dlgLog", "Logbook", 348, 512, 675, 115);
            var rt = (RectTransform)w.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(675 - VcoUiBuilder.ReferenceWidth, -115);
            w.On("rbtnfinding", () => { _tab = 0; Refresh(); });
            w.On("rbtnmemorabilia", () => { _tab = 1; Refresh(); });
            w.On("rbtncurjob", () => { _tab = 2; Refresh(); });
            w.On("btnLeft", () => { _page = Mathf.Max(0, _page - 1); Refresh(); });
            w.On("btnRight", () => { _page++; Refresh(); });
            for (int i = 0; i < FindingRadios.Length; i++)
            {
                int category = i;
                w.On(FindingRadios[i], () => { _findingCategory = category; _page = 0; Refresh(); });
            }
            for (int i = 0; i <= 10; i++)
            {
                int level = i;
                w.On("rbtnlevel" + i, () => { _findingLevel = level; _page = 0; Refresh(); });
            }
            var t = w.transform;
            foreach (var (page, list) in new[] { ("wndLogBook1", "mlbMemorabilia"), ("wndLogBook1", "mlbMemorabiliaIntro"), ("wndLogBook2", "mlbTask"), ("wndLogBook2", "mlbTaskComplete") })
            {
                var area = t.Find(page + "/" + list) as RectTransform;
                if (area != null) _boxes[list] = new TextBox(area);
            }
            if (_boxes.TryGetValue("mlbTask", out var tasks)) tasks.Clicked = line => PickMission(line);
            return w;
        }

        static string Task(int id)
        {
            string s = OpenVCO.Formats.I18n.TextFixes.Title(id) ?? UiText.Ini("task.ini", id.ToString());
            if (string.IsNullOrEmpty(s))
            {
                string t = UiText.Get(id.ToString());
                s = t != id.ToString() ? t : "Task " + id;
            }
            return s.Replace("#", " - ");
        }

        void PickMission(int line)
        {
            int i = _boxes["mlbTask"].EntryAt(line);
            if (i < 0 || i >= _missions.Count) return;
            if (_picked == i) Client?.WatchQuest(_missions[i]);
            _picked = i;
            Refresh();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var t = Window.transform;
            string[] tabs = { "rbtnfinding", "rbtnmemorabilia", "rbtncurjob" };
            for (int i = 0; i < 3; i++)
            {
                Interact.Select(t.Find(tabs[i]), i == _tab);
                var page = t.Find("wndLogBook" + i);
                if (page != null) page.gameObject.SetActive(i == _tab);
            }
            var newPage = t.Find("wndLogBook3");
            if (newPage != null) newPage.gameObject.SetActive(false);
            if (_tab == 0) Findings(t.Find("wndLogBook0"));
            else if (_tab == 1) Memorabilia(t.Find("wndLogBook1"));
            else Missions(t.Find("wndLogBook2"));
        }

        void Findings(Transform p)
        {
            if (p == null) return;
            var made = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var table = UiData.Table("task_finding");
            if (table != null) foreach (var row in table.Rows) made.Add(UiData.Cell(row, table, "Name"));
            for (int i = 0; i < FindingRadios.Length; i++) Interact.Select(p.Find(FindingRadios[i]), i == _findingCategory);
            for (int i = 0; i <= 10; i++) Interact.Select(p.Find("wndLevel/rbtnlevel" + i), i == _findingLevel);
            string catalogue = FindingCatalog.Catalogues[_findingCategory];
            _shownFindings.Clear();
            foreach (var e in FindingCatalog.All)
                if (e.Catalogue == catalogue && made.Contains(e.NameKey) && (_findingLevel == 0 || e.Grade == _findingLevel)) _shownFindings.Add(e);
            int pages = Mathf.Max(1, (_shownFindings.Count + 8) / 9);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            for (int i = 0; i < 9; i++)
            {
                int k = _page * 9 + i;
                var tile = p.Find("wndFinding/imageElement" + i);
                if (tile == null) continue;
                FindingEntry entry = k < _shownFindings.Count ? _shownFindings[k] : null;
                var label = tile.Find("lblName");
                if (label != null)
                {
                    var text = label.GetComponentInChildren<Text>(true) ?? Interact.Caption(label, "", Ink, TextAnchor.UpperCenter);
                    text.alignment = TextAnchor.UpperCenter;
                    text.horizontalOverflow = HorizontalWrapMode.Overflow;
                    text.color = Ink;
                    text.text = entry != null ? entry.Name : "";
                    // the 42-wide label (left 20) centred under the 82-wide tile
                    var lrt = (RectTransform)label;
                    lrt.anchoredPosition = new Vector2(0, lrt.anchoredPosition.y);
                    lrt.sizeDelta = new Vector2(82, Mathf.Max(14, lrt.sizeDelta.y));
                }
                // the 64 x 64 picture inside the tile's finding_tile frame (imgfront is drawn over it)
                var pic = tile.Find("picture") as RectTransform;
                if (pic == null)
                {
                    pic = UiKit.Image(tile, "picture", 9, 9, 64, 64, null, new Color(0, 0, 0, 0), true).rectTransform;
                    pic.SetSiblingIndex(0);
                    var hit = pic.gameObject.AddComponent<Button>();
                    hit.transition = Selectable.Transition.None;
                    var nav = hit.navigation; nav.mode = Navigation.Mode.None; hit.navigation = nav;
                    int slot = i;
                    hit.onClick.AddListener(() => OpenFinding(slot));
                    var front = tile.Find("imgfront")?.GetComponent<Image>();
                    if (front != null) front.raycastTarget = false;
                }
                var img = pic.GetComponent<Image>();
                Sprite sprite = FindingCatalog.Picture(entry, thumbnail: true);
                img.sprite = sprite != null ? sprite : UiStyle.White;
                img.color = sprite != null ? Color.white : new Color(0, 0, 0, entry != null ? 0.35f : 0f);
            }
            Interact.Set(p, "lblFindingInfo", (_page + 1) + "/" + pages);
        }

        void OpenFinding(int slot)
        {
            int k = _page * 9 + slot;
            if (k >= 0 && k < _shownFindings.Count) Ui.Panel<FindingPanel>().Show(_shownFindings[k]);
        }

        void Memorabilia(Transform p)
        {
            if (p == null) return;
            var titles = new List<(string, Color)>();
            var t = UiData.Table("Memory");
            if (t != null)
                foreach (var row in t.Rows)
                    titles.Add((UiData.CellInt(row, t, "Year") + "-" + UiData.CellInt(row, t, "Month") + "-" + UiData.CellInt(row, t, "Day") + "  " + Task(UiData.CellInt(row, t, "Text")), Ink));
            Fill("mlbMemorabilia", titles);
            Fill("mlbMemorabiliaIntro", new List<(string, Color)>());
        }

        void Missions(Transform p)
        {
            if (p == null) return;
            _missions.Clear();
            var accepted = UiData.Table("Task_Accepted");
            var record = UiData.Table("Task_Record");
            int watched = UiData.Self?.Int("SeeRw_ListNum") ?? 0;
            var lines = new List<(string, Color)>();
            if (accepted != null)
                foreach (var row in accepted.Rows)
                {
                    int id = UiData.CellInt(row, accepted, "Id");
                    _missions.Add(id);
                    lines.Add(((id == watched ? "> " : "") + Task(id), _missions.Count - 1 == _picked ? (Color)new Color32(150, 40, 10, 255) : Ink));
                }
            if (_picked >= _missions.Count) _picked = -1;
            if (_picked < 0 && _missions.Count > 0) _picked = 0;
            Fill("mlbTask", lines, _missions.Count > 0);
            Interact.Set(p, "lblTitle", _picked >= 0 ? Task(_missions[_picked]) : "");

            var detail = new List<(string, Color)>();
            if (_picked >= 0 && record != null)
            {
                int id = _missions[_picked];
                foreach (var r in record.Rows)
                {
                    if (UiData.CellInt(r, record, "Id") != id) continue;
                    string target = UiData.Cell(r, record, "Target");
                    detail.Add(((target.Length > 0 ? UiText.Get(target) + ": " : "") + UiData.CellInt(r, record, "Amount") + " / " + UiData.CellInt(r, record, "Total"), Ink));
                }
                string date = UiData.Cell(accepted.Rows[_picked], accepted, "Date");
                if (date.Length > 0) detail.Add(("Accepted " + date, InkLight));
            }
            var log = UiData.Table("RW_LIST");
            if (log != null)
                foreach (var row in log.Rows)
                    detail.Add((UiData.CellInt(row, log, "Year") + "-" + UiData.CellInt(row, log, "Month") + "-" + UiData.CellInt(row, log, "Day") + "  " + Task(UiData.CellInt(row, log, "Text")), InkLight));
            Fill("mlbTaskComplete", detail);
        }

        void Fill(string list, List<(string Text, Color Color)> entries, bool clickable = false)
        {
            if (_boxes.TryGetValue(list, out var box)) box.Set(entries, clickable);
        }

        /// <summary>A decoded list box as lines of ST12 text, wrapped by character to its text width and paged by the
        /// list's btn_sub / btn_add arrows (16-pixel lines from its top-left).</summary>
        sealed class TextBox
        {
            const float Line = 16, Left = 2;
            readonly RectTransform _area;
            readonly List<Text> _rows = new List<Text>();
            readonly List<(string Text, Color Color, int Entry)> _lines = new List<(string, Color, int)>();
            readonly float _width;
            int _top;
            public System.Action<int> Clicked;

            public TextBox(RectTransform area)
            {
                _area = area;
                var bar = area.Find("scrollbar") as RectTransform;
                _width = (bar != null ? bar.anchoredPosition.x : area.rect.width) - Left - 2;
                int count = Mathf.Max(1, Mathf.FloorToInt(area.rect.height / Line));
                for (int i = 0; i < count; i++)
                {
                    int line = i;
                    var t = UiKit.Label(area, Left, 2 + i * Line, _width, Line, "", 12, Ink, TextAnchor.UpperLeft, "line" + i);
                    t.raycastTarget = true;
                    var b = t.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
                    b.onClick.AddListener(() => Clicked?.Invoke(_top + line));
                    _rows.Add(t);
                }
                Interact.Click(area, "scrollbar/btn_sub", () => { _top = Mathf.Max(0, _top - 1); Show(); });
                Interact.Click(area, "scrollbar/btn_add", () => { _top = Mathf.Max(0, Mathf.Min(_top + 1, _lines.Count - _rows.Count)); Show(); });
                var img = area.GetComponent<Image>();
                if (img != null) img.raycastTarget = false;
            }

            public int EntryAt(int line) => line >= 0 && line < _lines.Count ? _lines[line].Entry : -1;

            public void Set(List<(string Text, Color Color)> entries, bool clickable)
            {
                _lines.Clear();
                var font = _rows.Count > 0 ? _rows[0].font : null;
                for (int e = 0; e < entries.Count; e++)
                    foreach (string l in VcoFonts.CharWrap(entries[e].Text ?? "", font, Mathf.FloorToInt(_width)).Split('\n'))
                        _lines.Add((l, entries[e].Color, clickable ? e : -1));
                _top = Mathf.Clamp(_top, 0, Mathf.Max(0, _lines.Count - _rows.Count));
                // the scroll bar only shows when the text overflows (1.21 capture 13-windows/logbook-tab3.png: none)
                var bar = _area.Find("scrollbar");
                if (bar != null) bar.gameObject.SetActive(_lines.Count > _rows.Count);
                Show();
            }

            void Show()
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    int k = _top + i;
                    _rows[i].text = k < _lines.Count ? _lines[k].Text : "";
                    _rows[i].color = k < _lines.Count ? _lines[k].Color : Ink;
                }
            }
        }
    }
}

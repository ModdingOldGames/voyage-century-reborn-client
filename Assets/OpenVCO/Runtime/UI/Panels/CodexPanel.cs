using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Game;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Codex (OpenVCO addition; server docs/codex.md): guides, items, monsters, NPCs, places, quests, ships, skills and
    /// pets of the connected server, searchable, with links between pages and "Go there" buttons that start the Voyage Log's
    /// autonavigation (walk, Docker, sea lanes). Opened by the "?" button of the lower-right button group and Ctrl+G.
    /// Everything comes from the server ("Codex Home / Search / Page / List" -> "Codex Page|Found|List" JSON in base64
    /// pieces), so a remote server's world shows as it is there and no extra client files are needed.
    /// </summary>
    public sealed class CodexPanel : UiPanel, IUiInit
    {
        const float W = 780, H = 540, NavW = 158, Top = 66;
        const float SearchDelay = 0.3f, BusyRetry = 1.5f;
        const int Body = 13;

#pragma warning disable 0649 // filled by JsonUtility
        [Serializable] sealed class Hit { public string Kind, Id, Name, Sub; public int Icon; }
        [Serializable] sealed class Group { public string Kind, Label; public int Total; public Hit[] Hits; }
        [Serializable] sealed class Found { public string Query; public Group[] Groups; }
        [Serializable] sealed class Listing { public string Kind, Group; public string[] Groups, Labels; public int[] Counts; public Hit[] Hits; }
        [Serializable] sealed class Row { public string[] Cells; }
        [Serializable] sealed class Go
        {
            public string Name; public int Id, Scene; public float X, Z;
            public NpcFinderController.SpawnPoint[] Spots;
        }
        [Serializable] sealed class Block { public string T, Text, Value, Mark; public Row[] Rows; public Go Go; }
        [Serializable] sealed class Prop { public string N; public int V; }
        [Serializable] sealed class View { public string Label, Kind, Slot; public int Model; public Prop[] Props; }
        [Serializable] sealed class Page { public string Kind, Id, Title, Sub; public int Icon; public bool Missing; public Block[] Blocks; public View[] Views; }
#pragma warning restore 0649

        static readonly (string Kind, string Label)[] Kinds =
        {
            ("home", "Start page"), ("guide", "Guides"), ("item", "Items"), ("monster", "Monsters"), ("npc", "NPCs"), ("scene", "Places"),
            ("quest", "Quests"), ("ship", "Ships"), ("skill", "Skills"), ("pet", "Pets"),
        };

        static readonly Color Gold = UiStyle.Gold, Bone = new Color32(237, 232, 214, 255), Dim = new Color32(170, 160, 140, 255),
            LinkBlue = new Color32(132, 201, 252, 255), Rule = new Color32(120, 96, 52, 160), Stripe = new Color32(131, 115, 80, 36),
            Head = new Color32(255, 214, 110, 255);

        /// <summary>One place in the history: a page (kind, id), a list (kind, group) or a search (query).</summary>
        sealed class Stop { public string Mode, Kind, Id; }

        InputField _search;
        RectTransform _nav, _content;
        ScrollRect _scroll;
        Text _status, _probe;
        Button _back, _forward;
        readonly Dictionary<string, StringBuilder> _incoming = new Dictionary<string, StringBuilder>();
        readonly List<Stop> _history = new List<Stop>();
        int _at = -1;
        string _navKind = "home", _navGroup = "", _pendingSearch;
        Listing _navList;
        float _searchAt = -1f, _retryAt = -1f;
        bool _typing;
        // the page's 3D picture (CodexPreview): rendered only while a page with a model is shown
        CodexPreview _preview;
        RawImage _modelImage;
        Text _modelNote;
        View[] _views;
        int _view;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb == "CodexBusy") { _retryAt = Time.unscaledTime + BusyRetry; Status("The codex is being prepared..."); return; }
                if (cmd.Verb != "Codex" || cmd.Words.Length != 4) return;
                var w = cmd.Words;
                if (!int.TryParse(w[1], out int offset) || !int.TryParse(w[2], out int length)) return;
                if (!_incoming.TryGetValue(w[0], out var sb)) _incoming[w[0]] = sb = new StringBuilder();
                if (offset == 0) sb.Clear();
                if (offset != sb.Length || offset + w[3].Length > length) return;
                sb.Append(w[3]);
                if (sb.Length != length) return;
                string json;
                try { json = Encoding.UTF8.GetString(Convert.FromBase64String(sb.ToString())); }
                catch (FormatException) { return; }
                finally { sb.Clear(); }
                OnReply(w[0], json);
            };
        }

        // ---- opening ---------------------------------------------------------------------------------------------

        /// <summary>Opens the codex on a page (kind "home" = the start page).</summary>
        public void Open(string kind, string id)
        {
            Show();
            Visit(new Stop { Mode = "Page", Kind = kind, Id = id });
        }

        /// <summary>Opens the codex on what it finds for a name.</summary>
        public void Find(string name)
        {
            Show();
            Visit(new Stop { Mode = "Found", Id = name });
        }

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("codex", "Codex", W, H);
            var t = w.transform;
            UiKit.Label(t, 18, 38, 50, 22, "Search:", 12, UiStyle.Caption, TextAnchor.MiddleLeft, "lblSearch");
            _search = UiKit.Input(t, 70, 38, 260, 22, "", false, 60, "inSearch");
            w.Add("inSearch", (RectTransform)_search.transform);
            _search.onValueChanged.AddListener(v =>
            {
                if (_typing) return;
                _pendingSearch = (v ?? "").Trim();
                _searchAt = Time.unscaledTime + SearchDelay;
            });
            _back = UiKit.Button(t, 340, 38, 30, 22, "<", () => Step(-1), "btnBack");
            _forward = UiKit.Button(t, 374, 38, 30, 22, ">", () => Step(1), "btnForward");
            UiTooltip.Attach((RectTransform)_back.transform, "Back");
            UiTooltip.Attach((RectTransform)_forward.transform, "Forward");
            var home = UiKit.Button(t, 410, 38, 65, 22, "Start page", () => Open("home", "home"), "btnHome");
            w.Add("btnHome", (RectTransform)home.transform);
            var keys = UiKit.Button(t, W - 18 - 65, 38, 65, 22, "Controls", () => Ui.Panel<ControlsHelpPanel>().Show(), "btnControls");
            UiTooltip.Attach((RectTransform)keys.transform, "Mouse, keys and hotkeys");
            _status = UiKit.Label(t, 484, 38, W - 18 - 65 - 490, 22, "", 11, Dim, TextAnchor.MiddleRight, "lblStatus");
            _nav = UiKit.ScrollList(t, 18, Top, NavW, H - Top - 18, out _, "nav", true);
            _content = UiKit.ScrollList(t, 18 + NavW + 8, Top, W - 36 - NavW - 8, H - Top - 18, out _scroll, "page", true);
            // the page is laid out by hand (word flow, tables): no layout group on it
            UnityEngine.Object.DestroyImmediate(_content.GetComponent<ContentSizeFitter>());
            UnityEngine.Object.DestroyImmediate(_content.GetComponent<VerticalLayoutGroup>());
            _probe = UiKit.Label(t, -2000, 0, 10, 10, "", Body, Bone, TextAnchor.UpperLeft, "probe");
            _probe.gameObject.SetActive(true);
            Nav();
            return w;
        }

        protected override void OnShow()
        {
            if (_at < 0) Visit(new Stop { Mode = "Page", Kind = "home", Id = "home" });
            else if (_views != null && _preview == null && _modelImage != null) ShowView(_view);
        }

        protected override void OnHide() => DropPreview();

        public override void Tick()
        {
            if (Window == null || !IsOpen) { DropPreview(); return; }
            if (_preview != null && _modelNote != null)
            {
                string note = _preview.Failed ? "No model" : _preview.Loading ? "Loading..." : "";
                if (_modelNote.text != note) _modelNote.text = note;
            }
            if (_searchAt > 0f && Time.unscaledTime >= _searchAt)
            {
                _searchAt = -1f;
                // one Chinese character is a word
                if (_pendingSearch.Length >= 2 || (_pendingSearch.Length == 1 && _pendingSearch[0] >= '\u3400')) Visit(new Stop { Mode = "Found", Id = _pendingSearch });
            }
            if (_retryAt > 0f && Time.unscaledTime >= _retryAt)
            {
                _retryAt = -1f;
                Ask();
                if (_navKind != "home" && _navList == null) Client?.Command("Codex List " + _navKind);
            }
            if (_back != null) _back.interactable = _at > 0;
            if (_forward != null) _forward.interactable = _at < _history.Count - 1;
        }

        // ---- history and requests ----------------------------------------------------------------------------------

        Stop Current => _at >= 0 && _at < _history.Count ? _history[_at] : null;

        void Visit(Stop stop)
        {
            var now = Current;
            if (now != null && now.Mode == stop.Mode && now.Kind == stop.Kind && now.Id == stop.Id) { Ask(); return; }
            // a search replaces the search before it, so typing does not fill the history
            if (now != null && now.Mode == "Found" && stop.Mode == "Found") _history.RemoveAt(_at--);
            if (_at < _history.Count - 1) _history.RemoveRange(_at + 1, _history.Count - _at - 1);
            _history.Add(stop);
            if (_history.Count > 60) _history.RemoveAt(0);
            _at = _history.Count - 1;
            Ask();
        }

        void Step(int by)
        {
            int to = _at + by;
            if (to < 0 || to >= _history.Count) return;
            _at = to;
            Ask();
        }

        void Ask()
        {
            var s = Current;
            if (s == null) return;
            Status("Reading...");
            if (s.Mode == "Found") Client?.Command("Codex Search " + s.Id);
            else if (s.Mode == "List") Client?.Command("Codex List " + s.Kind + (string.IsNullOrEmpty(s.Id) ? "" : " " + s.Id));
            else if (s.Kind == "home") Client?.Command("Codex Home");
            else Client?.Command("Codex Page " + s.Kind + " " + s.Id);
        }

        void Status(string text) { if (_status != null) _status.text = text; }

        void OnReply(string kind, string json)
        {
            var s = Current;
            Status("");
            try
            {
                switch (kind)
                {
                    case "Page":
                        var page = JsonUtility.FromJson<Page>(json);
                        if (s == null || s.Mode != "Page") return;
                        if (s.Kind != page.Kind && !(s.Kind == "home" && page.Kind == "home")) return;
                        DrawPage(page);
                        if (page.Kind != "home" && page.Kind != _navKind) { _navKind = page.Kind; _navGroup = ""; _navList = null; Client?.Command("Codex List " + _navKind); }
                        break;
                    case "Found":
                        var found = JsonUtility.FromJson<Found>(json);
                        if (s == null || s.Mode != "Found" || !string.Equals(found.Query, s.Id, StringComparison.Ordinal)) return;
                        DrawFound(found);
                        break;
                    case "List":
                        var list = JsonUtility.FromJson<Listing>(json);
                        if (list.Kind == _navKind) { _navList = list; _navGroup = list.Group; Nav(); }
                        if (s != null && s.Mode == "List" && s.Kind == list.Kind) DrawList(list);
                        break;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Codex] " + kind + ": " + e.Message); }
        }

        // ---- navigation column ---------------------------------------------------------------------------------------

        void Nav()
        {
            if (_nav == null) return;
            UiKit.Clear(_nav);
            foreach (var (kind, label) in Kinds)
            {
                bool on = kind == _navKind;
                string k = kind;
                var row = UiKit.Row(_nav, (on ? "- " : "+ ") + Core.Loc.Tr(label), () =>
                {
                    if (k == "home") { _navKind = "home"; _navList = null; Nav(); Open("home", "home"); return; }
                    _navKind = k; _navGroup = ""; _navList = null; Nav();
                    Visit(new Stop { Mode = "List", Kind = k, Id = "" });
                }, on ? Head : Gold, 13, 20);
                row.name = "Kind_" + kind;
                if (!on || _navList == null || _navList.Groups == null) continue;
                for (int i = 0; i < _navList.Groups.Length; i++)
                {
                    string g = _navList.Groups[i];
                    int count = _navList.Counts != null && i < _navList.Counts.Length ? _navList.Counts[i] : 0;
                    bool sel = g == _navGroup && Current?.Mode == "List";
                    UiKit.Row(_nav, "    " + GroupLabel(_navList, g) + " <color=#8c8270>" + count + "</color>", () =>
                    {
                        _navGroup = g;
                        Visit(new Stop { Mode = "List", Kind = k, Id = g });
                        Nav();
                    }, sel ? Head : Bone, 12, 17).name = "Group_" + i;
                }
            }
        }

        // ---- drawing ------------------------------------------------------------------------------------------------

        float ContentWidth => _content.rect.width > 10 ? _content.rect.width - 8 : W - 36 - NavW - 8 - 22;

        void Begin()
        {
            DropPreview();
            _views = null;
            _modelImage = null;
            _modelNote = null;
            UiKit.Clear(_content);
            _content.anchoredPosition = Vector2.zero;
        }

        void End(float height)
        {
            _content.sizeDelta = new Vector2(0, height + 12);
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        static Sprite IconOf(string kind, string id, int icon)
        {
            if (kind == "item" && (ItemModels.OwnItemIcons.Get(id, UiData.IsFemale) ?? StarterClothes.Icon(id)) is Sprite own) return own;
            if (icon <= 0) return null;
            return kind == "monster" || kind == "pet" ? VcoUi.Sprites.PetPortrait(icon) : VcoUi.Sprites.Icon(icon);
        }

        /// <summary>A creature or person 0.70 has no picture of: its number is the model's, which gives the portrait.</summary>
        static bool Drawn(string kind, int icon) => (kind == "monster" || kind == "npc" || kind == "pet") && CreaturePortraits.Creature(icon);

        float Title(float y, string kind, string title, string sub, int icon, string id = null)
        {
            float x = 6;
            var sprite = IconOf(kind, id, icon);
            if (sprite != null || Drawn(kind, icon))
            {
                var picture = UiKit.Image(_content, "icon", 6, y + 2, 40, 40, sprite, sprite != null ? Color.white : Color.clear);
                if (sprite == null) CreaturePortraits.Fill(picture, icon, icon);
                x = 54;
            }
            var t = UiKit.Label(_content, x, y, ContentWidth - x, 24, title, 17, Head, TextAnchor.MiddleLeft, "title");
            t.fontStyle = FontStyle.Bold;
            Fit(t, ContentWidth - x - 4);
            if (t.text != title) { t.raycastTarget = true; UiTooltip.Attach(t.rectTransform, title); }
            if (!string.IsNullOrEmpty(sub))
            {
                var s = UiKit.Label(_content, x, y + 24, ContentWidth - x, 18, sub, 12, Dim, TextAnchor.MiddleLeft, "sub");
                Fit(s, ContentWidth - x - 4);
                if (s.text != sub) { s.raycastTarget = true; UiTooltip.Attach(s.rectTransform, sub); }
            }
            y += sprite != null ? 48 : (string.IsNullOrEmpty(sub) ? 30 : 46);
            Line(y - 4);
            return y + 4;
        }

        void Line(float y) => UiKit.Image(_content, "rule", 6, y, ContentWidth - 6, 1, UiStyle.White, Rule);

        void DrawPage(Page page)
        {
            Begin();
            float y = 4;
            if (page.Kind != "home" || !string.IsNullOrEmpty(page.Title)) y = Title(y, page.Kind, page.Title, page.Sub, page.Icon, page.Id);
            float full = ContentWidth;
            // the model picture stands at the right of the page's first blocks; text beside it is narrower
            float modelBottom = page.Views != null && page.Views.Length > 0 ? ModelBox(y, page) : -1f;
            float width = full;
            // a bag or ship chest: what it does for this character, first
            if (page.Kind == "item" && SlotUnlocks.Of(page.Id) is SlotUnlocks.Entry unlock)
            {
                bool ok = unlock.State == "ok";
                ColorUtility.TryParseHtmlString(ok ? SlotUnlocks.GoodColor : SlotUnlocks.BadColor, out var color);
                UiKit.Image(_content, "state", 6, y, 20, 20, SlotUnlocks.Symbol(ok), Color.white);
                y = Flow(32, y, width - 32 - (modelBottom > 0 ? ModelWidth(page) + 12 : 0), SlotUnlocks.Headline(unlock), 16, color, true);
                y = Flow(6, y, width - 6 - (modelBottom > 0 ? ModelWidth(page) + 12 : 0), SlotUnlocks.Reason(unlock), Body, color) + 6;
            }
            foreach (var b in page.Blocks ?? Array.Empty<Block>())
            {
                width = y < modelBottom ? full - ModelWidth(page) - 12 : full;
                switch (b.T)
                {
                    case "h1": case "h2": case "h3":
                        if (b.T == "h1" && b.Text == page.Title) break;
                        y += 6;
                        y = Flow(6, y, width - 6, b.Text, b.T == "h3" ? 14 : 15, Head, true);
                        if (b.T != "h3") { Line(y); y += 4; }
                        break;
                    case "li":
                        string mark = string.IsNullOrEmpty(b.Mark) ? "•" : b.Mark.Trim();
                        float indent = 14 + (b.Mark != null ? (b.Mark.Length - b.Mark.TrimStart().Length) * 6 : 0);
                        UiKit.Label(_content, indent - 10, y, 22, 18, mark, Body, Gold, TextAnchor.UpperLeft, "mark");
                        y = Flow(indent + (mark.Length > 1 ? 12 : 2), y, width - indent - 12, b.Text, Body, Bone) + 1;
                        break;
                    case "kv":
                        var key = UiKit.Label(_content, 6, y, 150, 18, b.Text, 12, Dim, TextAnchor.UpperLeft, "key");
                        key.horizontalOverflow = HorizontalWrapMode.Wrap;
                        y = Mathf.Max(y + 18, Flow(162, y, width - 162, b.Value, Body, Bone));
                        break;
                    case "quote":
                        float top = y;
                        y = Flow(16, y + 2, width - 20, b.Text, 12, Dim, false, true) + 2;
                        UiKit.Image(_content, "bar", 6, top, 2, y - top, UiStyle.White, Rule);
                        y += 4;
                        break;
                    case "code":
                        float ct = y;
                        var code = UiKit.Label(_content, 12, y + 3, width - 18, 18, b.Text, 12, LinkBlue, TextAnchor.UpperLeft, "code", true);
                        y += code.preferredHeight + 8;
                        UiKit.Image(_content, "codeBack", 6, ct, width - 6, y - ct - 2, UiStyle.White, new Color(0, 0, 0, 0.25f)).transform.SetAsFirstSibling();
                        break;
                    case "shot":
                        y = Flow(6, y, width - 6, "<i>Screenshot: " + b.Text + "</i>", 12, Dim) + 4;
                        break;
                    case "table":
                        y = Table(y, width, b.Rows) + 6;
                        break;
                    case "go":
                        var go = b.Go;
                        if (go == null || (go.Scene == 0 && (go.Spots == null || go.Spots.Length == 0))) break;
                        string caption = string.IsNullOrEmpty(b.Text) ? "Go there" : b.Text;
                        Probe(12); _probe.text = caption;
                        float bw = Mathf.Max(90, Mathf.Ceil(_probe.preferredWidth) + 24);
                        var button = UiKit.Button(_content, 6, y + 2, bw, 22, caption, () => Travel(go), "btnGo");
                        UiTooltip.Attach((RectTransform)button.transform, "Autonavigate: walk, take the Docker and sail there");
                        y += 28;
                        break;
                    case "rule":
                        y += 4; Line(y); y += 6;
                        break;
                    default:
                        y = Flow(6, y, width - 6, b.Text, Body, Bone) + 5;
                        break;
                }
            }
            if (page.Missing) Status("Not in this world");
            End(Mathf.Max(y, modelBottom));
        }

        // ---- model picture -------------------------------------------------------------------------------------------

        static bool ShipPage(Page page) => page.Views != null && page.Views.Length > 0 && page.Views[0].Kind == "ship";
        static float ModelWidth(Page page) => ShipPage(page) ? 250 : 190;
        static float ModelHeight(Page page) => ShipPage(page) ? 160 : page.Views[0].Slot == "Hat" ? 170 : 250;

        /// <summary>The picture box of a page with models (server CodexView): the RawImage the preview renders into, a
        /// button per look (Men / Women) and the drag hint. Returns the y under it.</summary>
        float ModelBox(float y, Page page)
        {
            float w = ModelWidth(page), h = ModelHeight(page);
            float x = ContentWidth - w;
            UiKit.Image(_content, "modelFrame", x - 1, y - 1, w + 2, h + 2, UiStyle.White, Rule);
            _modelImage = new GameObject("model", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var rt = (RectTransform)_modelImage.transform;
            rt.SetParent(_content, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            _modelImage.raycastTarget = true;
            _modelImage.color = new Color(1, 1, 1, 0);
            PreviewDrag.Attach(_modelImage.gameObject, deg => { if (_preview != null) _preview.Turn(deg); });
            _modelNote = UiKit.Label(_content, x, y + h * 0.5f - 9, w, 18, "", 11, Dim, TextAnchor.MiddleCenter, "modelNote");
            _views = page.Views;
            float bottom = y + h + 4;
            if (_views.Length > 1)
            {
                float bw = (w - 4 * (_views.Length - 1)) / _views.Length;
                for (int i = 0; i < _views.Length; i++)
                {
                    int index = i;
                    UiKit.Button(_content, x + i * (bw + 4), bottom, bw, 20, string.IsNullOrEmpty(_views[i].Label) ? "View " + (i + 1) : _views[i].Label,
                        () => ShowView(index), "btnView" + i);
                }
                bottom += 24;
            }
            UiKit.Label(_content, x, bottom, w, 14, "Drag to turn", 10, Dim, TextAnchor.UpperCenter, "modelHint");
            ShowView(0);
            return bottom + 18;
        }

        void ShowView(int index)
        {
            if (_views == null || _modelImage == null || index < 0 || index >= _views.Length) return;
            _view = index;
            var rt = _modelImage.rectTransform;
            if (_preview == null) _preview = CodexPreview.Create(rt.sizeDelta.x, rt.sizeDelta.y);
            var v = _views[index];
            var props = new Dictionary<string, int>();
            if (v.Props != null) foreach (var p in v.Props) if (!string.IsNullOrEmpty(p.N)) props[p.N] = p.V;
            _preview.Show(v.Kind, v.Model, props, v.Slot);
            _modelImage.texture = _preview.Texture;
            _modelImage.color = Color.white;
        }

        /// <summary>Destroys the preview (its model, camera and RenderTexture): a new page, or the window closed.</summary>
        void DropPreview()
        {
            if (_preview != null) UnityEngine.Object.Destroy(_preview.gameObject);
            _preview = null;
            if (_modelImage != null) { _modelImage.texture = null; _modelImage.color = new Color(1, 1, 1, 0); }
        }

        void HitRow(ref float y, Hit h, float width)
        {
            var row = UiKit.Image(_content, "hit_" + h.Kind + "_" + h.Id, 4, y, width - 4, 30, UiStyle.White, new Color(0, 0, 0, 0), true);
            var hit = h;
            Click(row, () => Open(hit.Kind, hit.Id), true);
            float x = 8;
            var sprite = IconOf(h.Kind, h.Id, h.Icon);
            if (sprite != null || Drawn(h.Kind, h.Icon))
            {
                var picture = UiKit.Image(row.transform, "icon", 4, 3, 24, 24, sprite, sprite != null ? Color.white : Color.clear);
                if (sprite == null) CreaturePortraits.Fill(picture, h.Icon, h.Icon);
                x = 34;
            }
            var name = UiKit.Label(row.transform, x, 0, width - x - 8, 16, h.Name, Body, LinkBlue, TextAnchor.MiddleLeft, "name");
            Fit(name, width - x - 12);
            var sub = UiKit.Label(row.transform, x, 15, width - x - 8, 15, h.Sub, 11, Dim, TextAnchor.MiddleLeft, "sub");
            Fit(sub, width - x - 12);
            y += 31;
        }

        void DrawFound(Found found)
        {
            Begin();
            float y = Title(4, "", "Search: " + found.Query, "", 0);
            float width = ContentWidth;
            if (found.Groups == null || found.Groups.Length == 0)
                y = Flow(6, y, width - 6, "Nothing found. Try another word, or fewer words.", Body, Dim);
            foreach (var g in found.Groups ?? Array.Empty<Group>())
            {
                y += 4;
                UiKit.Label(_content, 6, y, width - 6, 20, g.Label + "  <color=#8c8270>" + g.Total + "</color>", 14, Head, TextAnchor.MiddleLeft, "group").fontStyle = FontStyle.Bold;
                y += 22;
                foreach (var h in g.Hits ?? Array.Empty<Hit>()) HitRow(ref y, h, width);
                if (g.Total > (g.Hits?.Length ?? 0))
                {
                    UiKit.Label(_content, 12, y, width - 12, 16, "... " + (g.Total - g.Hits.Length) + " more: add a word to narrow the search.", 11, Dim, TextAnchor.MiddleLeft, "more");
                    y += 18;
                }
            }
            End(y);
        }

        /// <summary>A group in the player's language; the group itself is the English word the server knows it by.</summary>
        static string GroupLabel(Listing list, string group)
        {
            int i = Array.IndexOf(list.Groups ?? Array.Empty<string>(), group);
            return i >= 0 && list.Labels != null && i < list.Labels.Length ? list.Labels[i] : group;
        }

        void DrawList(Listing list)
        {
            Begin();
            string label = Kinds.FirstOrDefault(k => k.Kind == list.Kind).Label ?? list.Kind;
            float y = Title(4, "", Core.Loc.Tr(label) + (string.IsNullOrEmpty(list.Group) ? "" : ": " + GroupLabel(list, list.Group)), (list.Hits?.Length ?? 0) + " entries", 0);
            float width = ContentWidth;
            foreach (var h in list.Hits ?? Array.Empty<Hit>()) HitRow(ref y, h, width);
            End(y);
        }

        // ---- inline text ---------------------------------------------------------------------------------------------

        static readonly Regex Inline = new Regex(@"\[\[(?<kind>[a-z]+):(?<id>[^\]|]+)(\|(?<label>[^\]]*))?\]\]|\*\*(?<b>.+?)\*\*|(?<![\w*])\*(?<i>[^*\s][^*]*?)\*(?![\w*])|`(?<c>[^`]+)`", RegexOptions.CultureInvariant);

        sealed class Atom { public string Text; public bool Space; public string Style; public string Kind, Id; }

        /// <summary>Chinese has no spaces: a line may break beside any of its characters, but never before a closing mark or
        /// after an opening one.</summary>
        static bool BreaksBetween(char before, char after)
            => (before >= 0x2E80 || after >= 0x2E80)
               && "，。、；：！？）》」』】〉”’…·,.;:!?)]%›".IndexOf(after) < 0 && "（《「『【〈“‘([‹".IndexOf(before) < 0;

        static IEnumerable<Atom> Atoms(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            int last = 0;
            bool pendingSpace = false;
            IEnumerable<Atom> Words(string s, string style, string kind, string id)
            {
                int i = 0;
                bool space = pendingSpace;
                while (i < s.Length)
                {
                    if (char.IsWhiteSpace(s[i])) { space = true; i++; continue; }
                    int j = i + 1;
                    while (j < s.Length && !char.IsWhiteSpace(s[j]) && !BreaksBetween(s[j - 1], s[j])) j++;
                    yield return new Atom { Text = s.Substring(i, j - i), Space = space, Style = style, Kind = kind, Id = id };
                    space = false;
                    i = j;
                }
                pendingSpace = s.Length > 0 && char.IsWhiteSpace(s[s.Length - 1]);
            }
            foreach (Match m in Inline.Matches(text))
            {
                if (m.Index > last) foreach (var a in Words(text.Substring(last, m.Index - last), "", null, null)) yield return a;
                else pendingSpace = false;
                if (m.Groups["kind"].Success)
                {
                    string label = m.Groups["label"].Success && m.Groups["label"].Value.Length > 0 ? m.Groups["label"].Value : m.Groups["id"].Value;
                    foreach (var a in Words(label, "", m.Groups["kind"].Value, m.Groups["id"].Value)) yield return a;
                }
                else if (m.Groups["b"].Success) foreach (var a in Words(m.Groups["b"].Value, "b", null, null)) yield return a;
                else if (m.Groups["i"].Success) foreach (var a in Words(m.Groups["i"].Value, "i", null, null)) yield return a;
                else foreach (var a in Words(m.Groups["c"].Value, "c", null, null)) yield return a;
                pendingSpace = false;
                last = m.Index + m.Length;
                if (last < text.Length && char.IsWhiteSpace(text[last])) pendingSpace = true;
            }
            if (last < text.Length) foreach (var a in Words(text.Substring(last), "", null, null)) yield return a;
        }

        static string Styled(Atom a) => a.Style switch
        {
            "b" => "<color=#ffe2a0>" + a.Text + "</color>",
            "i" => "<i>" + a.Text + "</i>",
            "c" => "<color=#9ccff5>" + a.Text + "</color>",
            _ => a.Text,
        };

        /// <summary>The probe in the face and size a label of that size gets: the Chinese letters are larger than asked.</summary>
        void Probe(int size)
        {
            if (_probeSize == size && _probeFont == _probe.font) return;
            VcoFonts.Apply(_probe, size);
            _probeSize = size;
            _probeFont = _probe.font;
        }

        int _probeSize;
        Font _probeFont;

        float Measure(string rich, int size)
        {
            Probe(size);
            _probe.text = rich;
            return Mathf.Ceil(_probe.preferredWidth);
        }

        /// <summary>Lays out text with inline markup and links, word by word, from (x, y) within width; returns the y under it.</summary>
        float Flow(float x, float y, float width, string text, int size, Color colour, bool bold = false, bool italic = false)
        {
            if (string.IsNullOrEmpty(text)) return y;
            text = text.Replace("<", "‹").Replace(">", "›");
            // our own screenshot tag survives the escaping
            text = text.Replace("‹i›", "<i>").Replace("‹/i›", "</i>");
            float pitch = size + 5, cursor = 0;
            var run = new StringBuilder();
            string runKind = null, runId = null;
            void Flush()
            {
                if (run.Length == 0) return;
                string s = run.ToString();
                if (italic) s = "<i>" + s + "</i>";
                float len = Measure(s, size);
                bool link = runKind != null;
                var label = UiKit.Label(_content, x + cursor, y, len + 2, pitch, s, size, link ? LinkBlue : colour, TextAnchor.MiddleLeft, link ? "link_" + runKind + "_" + runId : "text");
                if (bold) label.fontStyle = FontStyle.Bold;
                if (link)
                {
                    UiKit.Image(label.transform, "underline", 0, pitch - 2, len, 1, UiStyle.White, LinkBlue);
                    string k = runKind, id = runId;
                    label.raycastTarget = true;
                    Click(label, () => Open(k, id), false);
                }
                cursor += len;
                run.Clear();
            }
            foreach (var a in Atoms(text))
            {
                bool sameRun = a.Kind == runKind && a.Id == runId;
                string piece = Styled(a);
                string space = a.Space && (cursor > 0 || run.Length > 0) ? " " : "";
                if (!sameRun)
                {
                    Flush();
                    if (space.Length > 0) { cursor += Measure(" ", size); space = ""; }
                    runKind = a.Kind; runId = a.Id;
                }
                if (cursor + Measure(run + space + piece, size) > width && (cursor > 0 || run.Length > 0))
                {
                    Flush();
                    cursor = 0; y += pitch; space = "";
                }
                run.Append(space).Append(piece);
            }
            Flush();
            return y + pitch;
        }

        float Table(float y, float width, Row[] rows)
        {
            if (rows == null || rows.Length == 0) return y;
            int cols = rows.Max(r => r.Cells?.Length ?? 0);
            if (cols == 0) return y;
            var natural = new float[cols];
            foreach (var r in rows)
                for (int c = 0; c < (r.Cells?.Length ?? 0); c++)
                    natural[c] = Mathf.Max(natural[c], Mathf.Min(320, Measure(Plain(r.Cells[c]), 12) + 14));
            // a table too wide for the page: narrow columns (chance, amount) keep their width, the wide ones wrap; the last
            // column ran over the edge while all of them were scaled
            float cap = 320, room = width - 10;
            while (cap > 50 && natural.Sum(n => Mathf.Min(n, cap)) > room) cap -= 2;
            var widths = natural.Select(n => Mathf.Min(n, cap)).ToArray();
            for (int i = 0; i < rows.Length; i++)
            {
                float x = 8, h = 18;
                float top = y;
                for (int c = 0; c < cols; c++)
                {
                    string cell = c < (rows[i].Cells?.Length ?? 0) ? rows[i].Cells[c] : "";
                    float bottom = Flow(x + 2, y, widths[c] - 8, cell, 12, i == 0 ? Head : Bone, i == 0);
                    h = Mathf.Max(h, bottom - y);
                    x += widths[c];
                }
                if (i == 0) UiKit.Image(_content, "head", 6, top + h, widths.Sum() + 2, 1, UiStyle.White, Rule);
                else if (i % 2 == 0) UiKit.Image(_content, "stripe", 6, top, widths.Sum() + 2, h, UiStyle.White, Stripe).transform.SetAsFirstSibling();
                y += h + (i == 0 ? 2 : 0);
            }
            return y;
        }

        static string Plain(string s) => string.IsNullOrEmpty(s) ? "" : Inline.Replace(s, m =>
            m.Groups["kind"].Success ? (m.Groups["label"].Success && m.Groups["label"].Value.Length > 0 ? m.Groups["label"].Value : m.Groups["id"].Value)
            : m.Groups["b"].Success ? m.Groups["b"].Value : m.Groups["i"].Success ? m.Groups["i"].Value : m.Groups["c"].Value);

        static void Fit(Text label, float max)
        {
            if (label.preferredWidth <= max) return;
            string text = label.text;
            while (text.Length > 1 && label.preferredWidth > max)
            {
                text = text.Substring(0, text.Length - 1);
                label.text = text.TrimEnd() + "...";
            }
        }

        static void Click(Graphic g, Action action, bool tint)
        {
            g.raycastTarget = true;
            var b = g.gameObject.AddComponent<Button>();
            b.targetGraphic = g;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            if (tint)
            {
                b.transition = Selectable.Transition.ColorTint;
                var colors = b.colors;
                colors.normalColor = new Color(1, 1, 1, 0);
                colors.highlightedColor = new Color(1f, 0.84f, 0.47f, 0.22f);
                colors.pressedColor = new Color(1f, 0.78f, 0.35f, 0.4f);
                colors.selectedColor = new Color(1, 1, 1, 0);
                colors.colorMultiplier = 1f;
                b.colors = colors;
                g.color = Color.white;
            }
            else
            {
                b.transition = Selectable.Transition.ColorTint;
                var colors = b.colors;
                colors.highlightedColor = new Color(1f, 0.95f, 0.8f, 1f);
                colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
                b.colors = colors;
            }
            b.onClick.AddListener(() => { Audio.VcoAudio.Click("SE3018"); action(); });
        }

        // ---- autonavigation ------------------------------------------------------------------------------------------

        void Travel(Go go)
        {
            var finder = NpcFinderController.Instance;
            if (finder == null) return;
            bool started = go.Spots != null && go.Spots.Length > 0
                ? finder.TravelToHunt(go.Name, go.Spots)
                : finder.TravelToContact(go.Id, go.Name, go.Scene, go.X, go.Z);
            if (started) Hide();
            else Status("No route from here.");
        }
    }
}

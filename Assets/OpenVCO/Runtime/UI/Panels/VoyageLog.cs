using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>The voyage log and the HUD share a single snapshot, link layout and tracking list.</summary>
    public sealed partial class QuestLogPanel : UiPanel, IUiInit
    {
#pragma warning disable 0649 // Filled by JsonUtility from the VoyageLog reply
        // Name: the 0.70 name; PersonalName, Title and Label ("Nico, Skill Tutor"): as players know him (docs/npc-names.md)
        [Serializable] internal sealed class Contact { public int Id, Scene; public float X, Z; public string Name, PersonalName, Title, Label, Said; public bool Named; }

        /// <summary>How the server's quest texts name a contact (NpcNames.Personalize): "Nico the Skill Tutor", else his 0.70 name.</summary>
        static string Called(Contact n)
        {
            if (string.IsNullOrEmpty(n.PersonalName)) return n.Name ?? "";
            return string.IsNullOrEmpty(n.Title) || string.Equals(n.Title, n.PersonalName, StringComparison.OrdinalIgnoreCase) ? n.PersonalName : n.PersonalName + " the " + n.Title;
        }
        /// <summary>How the texts name him in the player's language ("Verne (Berufsmentor)"): the server says it.</summary>
        internal static string Said(Contact n) => string.IsNullOrEmpty(n.Said) ? Called(n) : n.Said;

        /// <summary>"Come back in 34 minutes" (real time), in the player's language.</summary>
        internal static string WaitText(int seconds)
        {
            if (seconds < 60) return Core.Loc.Tr("Come back in less than a minute");
            int minutes = (seconds + 59) / 60;
            if (minutes < 60) return minutes == 1 ? Core.Loc.Tr("Come back in 1 minute") : string.Format(Core.Loc.Tr("Come back in {0} minutes"), minutes);
            return minutes % 60 == 0 ? string.Format(Core.Loc.Tr("Come back in {0} h"), minutes / 60)
                : string.Format(Core.Loc.Tr("Come back in {0} h {1} min"), minutes / 60, minutes % 60);
        }

        /// <summary>State of a task in a word or two: ready, how long still, or how much is done.</summary>
        static string State(Mission t, string open) => t.Ready ? Core.Loc.Tr("Ready to turn in") : t.WaitLeft > 0 ? WaitText(t.WaitLeft) : open;

        static bool Has(string text, string name) => !string.IsNullOrEmpty(name) && text.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;

        [Serializable] internal sealed class Hunt
        {
            public string Name;
            public int Amount, Goal;
            /// <summary>Wild plants to pick (task 746), not creatures.</summary>
            public bool Plant;
            /// <summary>A ship to be boarded, not sunk; Key is her English name, as the sea shows it.</summary>
            public bool Board;
            public string Key;
            /// <summary>Something to get before the task's own work (a grappling hook, a stunt), not a creature.</summary>
            public bool Errand;
            /// <summary>The tracker's line, in the player's language ("Board: Crete Iron Hand Armed Ship"); empty from an older server.</summary>
            public string Line;
            public NpcFinderController.SpawnPoint[] Spots;
        }
        [Serializable] internal sealed class Article { public string Name; public int Amount, Goal; }
        [Serializable] internal sealed class Mission
        {
            public int Id, Tab, Amount, Goal, MinLevel;
            public string Title, Category, Heading, Description, Objective, Short, Reward, Date;
            public bool Ready, Abandon;
            /// <summary>Real seconds until the step can be handed in, as the server sent them ("come back in two days"); 0 = no
            /// wait. Counted down here from <see cref="Got"/>: the server does not repeat a task because time passes.</summary>
            public int Wait;
            [NonSerialized] public float Got = -1;
            public int WaitLeft
            {
                get
                {
                    if (Wait <= 0 || Ready) return 0;
                    if (Got < 0) Got = Time.realtimeSinceStartup;
                    return Mathf.Max(1, Mathf.CeilToInt(Wait - (Time.realtimeSinceStartup - Got)));
                }
            }
            public Contact[] Contacts;
            public int ReturnTo;
            public Hunt[] Hunts;
            public string[] Steps;
            /// <summary>The articles the task asks for, those already handed in included; null from an older server.</summary>
            public Article[] Articles;
            /// <summary>The Codex guide of a low-level quest (server CodexQuestLinks), "" when none.</summary>
            public string Codex, CodexTitle;
        }
        [Serializable] sealed class Page { public Mission[] Tasks; }
        [Serializable] sealed class Entry { public int Group, Amount, Goal, Points, Site; public string Label; }
        [Serializable] sealed class Prize { public int Goal; public string Label; public bool Claimed; }
        [Serializable] sealed class Region
        {
            public string[] Regions;
            public int Index, Points;
            public Entry[] Entries;
            public Prize[] Rewards;
            public NpcFinderController.SpawnPoint[] Agents;
        }
        /// <summary>A finished story chain (server ClientSession.FinishedStories): its journal lines and the 0.70 ending.</summary>
        [Serializable] sealed class Story { public int Id; public string Title, Ending; public string[] Steps; }
        [Serializable] sealed class StoryShelf { public Story[] Stories; }
        /// <summary>A company with this captain's post and standing in it, and what the next post asks for (server ClientSession.CompaniesPage).</summary>
        [Serializable] sealed class House { public string Key, Name, Title, Next, Hint; public int Rank, Standing; public ConversationView.Need[] Needs; }
        [Serializable] sealed class Houses { public House[] Companies; }
#pragma warning restore 0649

        static readonly Color Gold = new Color32(248, 208, 112, 255), Bone = new Color32(237, 232, 214, 255),
            Sea = new Color32(15, 32, 49, 255), Deep = new Color32(8, 19, 32, 255),
            Brass = new Color32(143, 111, 58, 255), Jade = new Color32(107, 230, 169, 255),
            Muted = new Color32(158, 185, 202, 255), Ink = new Color32(61, 43, 26, 255),
            Green = new Color32(11, 92, 75, 255), Blue = new Color32(132, 201, 252, 255);
        const int W = 772, H = 534, Width = 206;
        Text _title;
        readonly string[] _tabs = { "Main", "Branch", "Daily" };
        readonly StringBuilder _incoming = new StringBuilder();
        readonly HashSet<string> _folded = new HashSet<string>();
        readonly HashSet<int> _tracked = new HashSet<int>();
        readonly Dictionary<string, float> _offset = new Dictionary<string, float>();
        Mission[] _tasks = Array.Empty<Mission>();

        /// <summary>An open task wants this ship boarded (the mark in the target window).</summary>
        public bool WantsBoarded(string ship)
        {
            if (string.IsNullOrEmpty(ship)) return false;
            foreach (var task in _tasks)
                foreach (var hunt in task.Hunts ?? Array.Empty<Hunt>())
                    if (hunt.Board && hunt.Amount < Mathf.Max(1, hunt.Goal)
                        && (string.Equals(hunt.Key, ship, StringComparison.OrdinalIgnoreCase) || string.Equals(hunt.Name, ship, StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        Region _chart;
        RectTransform _body, _tracker;
        GameClient _session;
        int _tab, _picked, _region, _abandon, _requests, _requestedSite;
        float _poll, _survey, _trackerHeight;
        readonly Vector3[] _historyCorners = new Vector3[4];
        bool _expanded = true, _visible = true, _auto = true, _loaded, _exploring, _redraw, _onlyTracked, _reading, _serving;
        Story[] _stories;
        House[] _houses;
        string _house = "";
        int _story;
        // Paragraph() links contacts and hunts of a task; a story page has none
        static readonly Mission NoLinks = new Mission { Contacts = Array.Empty<Contact>(), Hunts = Array.Empty<Hunt>(), Steps = Array.Empty<string>() };
        string _key;
        string Key(string field) => "Journal." + _key + "." + field;

        public void Init()
        {
            Ui.Script += (cmd, msg) =>
            {
                if (cmd.Verb != "VoyageLog" || cmd.Words.Length != 4) return;
                var w = cmd.Words;
                if (!int.TryParse(w[1], out int offset) || !int.TryParse(w[2], out int length)) return;
                if (offset == 0) _incoming.Clear();
                if (offset != _incoming.Length || offset + w[3].Length > length) return;
                _incoming.Append(w[3]);
                if (_incoming.Length != length) return;
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(_incoming.ToString()));
                if (DeedsArrived(w[0], json)) return;
                if (w[0] == "Tasks")
                {
                    var previous = _tasks;
                    _tasks = JsonUtility.FromJson<Page>(json).Tasks;
                    foreach (var t in _tasks) t.Got = Time.realtimeSinceStartup;
                    _waits = Waits();
                    foreach (var t in _tasks)
                        if (!previous.Any(p => p.Id == t.Id) && PlayerPrefs.GetInt(Key("track" + t.Id), _auto ? 1 : 0) == 1) _tracked.Add(t.Id);
                    _tracked.RemoveWhere(id => !_tasks.Any(t => t.Id == id));
                    if (!_loaded && _tasks.Length > 0) _tab = _tasks.Min(t => t.Tab);
                    _loaded = true;
                    _redraw = true;
                    if (IsOpen) Refresh();
                }
                else if (w[0] == "Course")
                {
                    var site = JsonUtility.FromJson<NpcFinderController.SpawnPoint>(json);
                    if (!IsOpen || !_exploring || site.Id != _requestedSite) return;
                    _requestedSite = 0;
                    if (NpcFinderController.Instance.TravelToDiscovery(site)) Hide();
                }
                else if (w[0] == "Stories")
                {
                    _stories = JsonUtility.FromJson<StoryShelf>(json).Stories ?? Array.Empty<Story>();
                    if (IsOpen && _reading) Refresh();
                }
                else if (w[0] == "Companies")
                {
                    _houses = JsonUtility.FromJson<Houses>(json).Companies ?? Array.Empty<House>();
                    if (IsOpen && _serving) Refresh();
                }
                else if (w[0] == "Region")
                {
                    var chart = JsonUtility.FromJson<Region>(json);
                    if (chart.Index != _region) return;
                    _chart = chart;
                    _survey = Time.unscaledTime + 10f;
                    if (IsOpen && _exploring) Refresh();
                }
            };
            Ui.Table += t =>
            {
                if (t.Name == "Task_Accepted" || t.Name == "Task_Record" || t.Name == "Task_Completed")
                    _poll = Mathf.Min(_poll, Time.unscaledTime + 0.25f);
                if (t.Name == "task_finding") _survey = 0;
            };
        }

        public void UpdateHud(Transform hud, GameClient c, GainNotices notices)
        {
            if (!c.World.InScene) return;
            if (_session != c || _key != c.World.Self.Name)
            {
                _session = c;
                _key = c.World.Self.Name;
                _tasks = Array.Empty<Mission>();
                _tracked.Clear();
                _folded.Clear();
                _offset.Clear();
                _chart = null;
                _houses = null;
                _loaded = _exploring = _onlyTracked = false;
                _picked = _abandon = _tab = _region = 0;
                _poll = _survey = 0;
                _requests = 0;
                ForgetDeeds();
                _visible = PlayerPrefs.GetInt(Key("visible"), 1) == 1;
                _auto = PlayerPrefs.GetInt(Key("auto"), 1) == 1;
                _expanded = PlayerPrefs.GetInt(Key("expand"), 1) == 1;
                _redraw = true;
            }
            if (Time.unscaledTime >= _poll && (_loaded || _requests < 3))
            {
                c.Command(_loaded ? "VoyageLog tasks" : "VoyageLog refresh");
                if (!_loaded && ++_requests == 3 && IsOpen) Refresh();
                _poll = Time.unscaledTime + (_loaded ? 4f : 1.5f);
            }
            if (_loaded && IsOpen && _exploring && Time.unscaledTime >= _survey) RequestRegion();
            // a wait shows whole minutes: draw again when one of them has changed
            if (_loaded && Time.unscaledTime >= _waitsAt)
            {
                _waitsAt = Time.unscaledTime + 1f;
                string waits = Waits();
                if (waits != _waits)
                {
                    _waits = waits;
                    _redraw = true;
                    if (IsOpen && !_exploring && !_reading && !_serving && !_achieving) Refresh();
                }
            }
            if (_tracker == null || _tracker.parent != hud)
            {
                if (_tracker != null) UnityEngine.Object.Destroy(_tracker.gameObject);
                _tracker = UiKit.Node(hud, "QuestTracker", 0, 0, Width, 1);
                _tracker.anchorMin = _tracker.anchorMax = _tracker.pivot = Vector2.one;
                _tracker.anchoredPosition = new Vector2(-14, -187);
                _redraw = true;
            }
            TellNews(notices);
            PositionTracker();
            if (_redraw) { _redraw = false; Tracker(); }
        }

        // The bulletin history intercepts clicks even when its background is
        // transparent. Respect its saved position, resizing and show/hide state.
        void PositionTracker()
        {
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            float right = canvas.rect.xMax - 14, top = canvas.rect.yMax - 187;
            float room = Mathf.Min(300, top - canvas.rect.yMin - 198);
            var history = Ui.Panel<SysHistoryPanel>();
            // an empty history draws nothing (SysHistoryPanel.ShowChrome): the tracker keeps its place
            if (history.Drawn)
            {
                ((RectTransform)history.Window.transform).GetWorldCorners(_historyCorners);
                var bottomLeft = canvas.InverseTransformPoint(_historyCorners[0]);
                var topRight = canvas.InverseTransformPoint(_historyCorners[2]);
                if (bottomLeft.x < right && topRight.x > right - Width && bottomLeft.y < top && topRight.y > top - room)
                {
                    float above = top - topRight.y - 6;
                    if (above >= 135) room = above;
                    else right = bottomLeft.x - 6;
                }
            }
            _tracker.anchoredPosition = new Vector2(right - canvas.rect.xMax, -187);
            float height = Mathf.Floor(room);
            if (height != _trackerHeight) { _trackerHeight = height; _redraw = true; }
            Covered = UnderWindow(canvas, right, top, room);
        }

        bool _covered;

        /// <summary>A window of the right column stands over the tracker: its words shone through the 0.70 windows, which are
        /// half transparent (UI-08 "overlapped"). It comes back when the window closes.</summary>
        bool Covered { set { if (_covered != value) { _covered = value; _redraw = true; } } }

        bool UnderWindow(RectTransform canvas, float right, float top, float room)
        {
            foreach (var panel in Ui.Panels)
            {
                if (!panel.IsOpen || !panel.RightSlot) continue;
                ((RectTransform)panel.Window.transform).GetWorldCorners(_historyCorners);
                var low = canvas.InverseTransformPoint(_historyCorners[0]);
                var high = canvas.InverseTransformPoint(_historyCorners[2]);
                if (low.x < right && high.x > right - Width && low.y < top - 25 && high.y > top - Mathf.Min(room, 160)) return true;
            }
            return false;
        }

        string _waits = "";
        float _waitsAt;

        /// <summary>The waits as they are shown, to see when one changes.</summary>
        string Waits() => string.Join("|", _tasks.Where(t => t.WaitLeft > 0).Select(t => t.Id + WaitText(t.WaitLeft)));

        void RequestRegion()
        {
            Client?.Command("VoyageLog " + (_chart != null && _chart.Index == _region ? "changes " : "region ") + _region);
            _survey = Time.unscaledTime + (_chart != null && _chart.Index == _region ? 10f : 1f);
        }

        protected override VcoWindow Build()
        {
            var window = ScriptUi.Sheet("voyageLog", "Voyage Log", W, H);
            _title = window.transform.Find("lblTitle").GetComponent<Text>();
            _body = UiKit.Node(window.transform, "Journal", 0, 0, W, H);
            window.transform.Find("btnClose")?.SetAsLastSibling();
            return window;
        }

        protected override void OnHide() => _requestedSite = 0;

        protected override void OnShow() { _poll = _survey = 0; _abandon = 0; }

        static Image Fill(Transform p, string name, float x, float y, float w, float h, Color color, bool hit = false)
            => UiKit.Image(p, name, x, y, w, h, UiStyle.White, color, hit);

        static Text Label(Transform p, float x, float y, float w, float h, string s, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool shade = false)
        {
            var t = UiKit.Label(p, x, y, w, h, s, size, color, align);
            t.supportRichText = false;
            t.GetComponent<Shadow>().enabled = false;
            if (shade)
            {
                var outline = t.gameObject.AddComponent<Outline>();
                outline.effectDistance = new Vector2(1, -1);
                outline.effectColor = new Color(0, 0, 0, 0.9f);
            }
            return t;
        }

        static void Click(Graphic g, Action action)
        {
            g.raycastTarget = true;
            var b = g.gameObject.AddComponent<Button>();
            b.targetGraphic = g;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = b.colors;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f);
            b.colors = colors;
            b.onClick.AddListener(() => action());
        }

        static void Tab(Transform p, string name, float x, float y, float w, string caption, Action action, bool active)
        {
            var tab = ScriptUi.Tab(p, x, y, w, caption, action, name);
            ScriptUi.SelectTab(tab, active);
        }

        // A single, manually typeset page inside the standard scrolling list.
        void PageList(string key, float x, float y, float width, float height, Func<RectTransform, float> draw, bool paper = false)
        {
            var content = ScriptUi.List(_body, x, y, width, height, out var scroll, key);
            if (paper)
            {
                var face = scroll.GetComponent<Image>();
                face.sprite = UiStyle.JournalPaper;
                face.color = Color.white;
                scroll.viewport.offsetMin = new Vector2(12, 9);
                scroll.viewport.offsetMax = new Vector2(-24, -9);
            }
            var page = UiKit.Node(content, "page", 0, 0, width - 26, 0);
            float total = draw(page);
            page.gameObject.AddComponent<LayoutElement>().preferredHeight = total;
            _offset.TryGetValue(key, out float top);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(top, 0, Mathf.Max(0, total - scroll.viewport.rect.height)));
            scroll.onValueChanged.AddListener(v => _offset[key] = content.anchoredPosition.y);
        }

        RectTransform Scroll(Transform p, string key, float x, float y, float width, float height, Func<RectTransform, float> draw)
        {
            var view = Fill(p, key, x, y, width, height, Color.clear, true).rectTransform;
            view.gameObject.AddComponent<RectMask2D>();
            var content = UiKit.Node(view, "rows", 0, 0, width - 7, height);
            float total = draw(content);
            content.sizeDelta = new Vector2(width - 7, Mathf.Max(height, total));
            if (total <= height)
            {
                view.GetComponent<Image>().raycastTarget = false;
                return view;
            }
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = view;
            scroll.content = content;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 26;
            var bar = Fill(view, "track", width - 6, 0, 6, height, new Color(0,0,0,0.28f));
            var handle = Fill(bar.transform, "thumb", 0, 0, 0, 0, Brass, true);
            var sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle.rectTransform;
            sb.targetGraphic = handle;
            sb.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = sb;
            _offset.TryGetValue(key, out float top);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(top, 0, total - height));
            scroll.onValueChanged.AddListener(v => _offset[key] = content.anchoredPosition.y);
            return view;
        }

        // Keep a link together when possible. Each fragment of a long name
        // is independently clickable if it must wrap in the narrow HUD.
        float Paragraph(RectTransform p, float x, float y, float width, string text, Mission task, bool hud = false, int size = 14)
        {
            if (string.IsNullOrWhiteSpace(text)) return y;
            var links = new Dictionary<string, LinkedText.Link>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in task.Contacts)
                if (!string.IsNullOrEmpty(n.Name))
                {
                    var link = new LinkedText.Link { Id = "Contact" + n.Id, Tip = Core.Loc.Tr("Travel to ") + Said(n), Colour = hud ? Gold : Green, Go = () =>
                    {
                        if (NpcFinderController.Instance.TravelToContact(n.Id, n.Name, n.Scene, n.X, n.Z)) Hide();
                    } };
                    links[Said(n)] = link;
                    // a translated text has the name alone too: "Lehrer der Fertigkeiten (Andreas)"
                    if (!Core.Loc.IsEnglish && !string.IsNullOrEmpty(n.PersonalName)) links[n.PersonalName] = link;
                }
            foreach (var h in task.Hunts ?? Array.Empty<Hunt>())
            {
                if (string.IsNullOrWhiteSpace(h.Name)) continue;
                string tip = h.Spots == null || h.Spots.Length == 0 ? string.Format(Core.Loc.Tr("No known spawn for {0} is available."), h.Name)
                    : h.Spots[0].Encounter ? "Search nearby waters for " + h.Name + " (random encounter)"
                    : h.Errand ? "Go to the nearest place for this: " + h.Name
                    : h.Plant ? "Go to the nearest plant: " + h.Name
                    : "Go to the nearest " + h.Name + " spawn";
                var link = new LinkedText.Link { Id = "Hunt" + task.Id + "_" + Array.IndexOf(task.Hunts, h), Tip = tip, Colour = hud ? Jade : (Color)new Color32(30, 71, 133, 255), Go = () =>
                {
                    if (NpcFinderController.Instance.TravelToHunt(h.Name, h.Spots)) Hide();
                } };
                links[h.Name] = link;
                // The objective uses the singular while the offer may say e.g. "Bellwethers".
                if (!h.Name.EndsWith("s", StringComparison.OrdinalIgnoreCase)) links[h.Name + "s"] = link;
            }
            float pitch = size + (hud ? 2 : 5);
            return LinkedText.Lay(p, x, y, width, pitch, text, links, hud ? Bone : Ink, 4,
                (parent, lx, ly, w, h, words, colour) => Label(parent, lx, ly, w, h, words, size, colour, TextAnchor.MiddleLeft, hud),
                (label, link, length) =>
                {
                    Fill(label.transform, "underline", 0, pitch - 1, length, 1, link.Colour);
                    Click(label, link.Go);
                    UiTooltip.Attach(label.rectTransform, link.Tip);
                });
        }

        void Track(Mission t)
        {
            if (!_tracked.Add(t.Id)) _tracked.Remove(t.Id);
            PlayerPrefs.SetInt(Key("track" + t.Id), _tracked.Contains(t.Id) ? 1 : 0);
            _redraw = true;
            Refresh();
        }

        public override void Refresh()
        {
            if (!IsOpen || _body == null) return;
            UiKit.Clear(_body);
            _title.text = _exploring ? "Exploration Log" : _reading ? "Finished Stories" : _serving ? "Companies" : _achieving ? "Achievements" : "Voyage Log";
            Fill(_body, "rule", 20, 72, W - 40, 1, ScriptUi.Rule);
            Tab(_body, "Tasks", 20, 54, 118, "Tasks (" + _tasks.Length + ")", () => { _requestedSite = 0; _exploring = _reading = _serving = _achieving = false; Refresh(); }, !_exploring && !_reading && !_serving && !_achieving);
            Tab(_body, "Discoveries", 138, 54, 118, "Discoveries", () =>
            {
                _exploring = true; _reading = _serving = _achieving = false; RequestRegion(); Refresh();
            }, _exploring);
            Tab(_body, "Stories", 256, 54, 118, "Finished stories", () =>
            {
                _reading = true; _exploring = _serving = _achieving = false; _stories = null; Client?.Command("VoyageLog stories"); Refresh();
            }, _reading);
            Tab(_body, "Companies", 374, 54, 118, "Companies", () =>
            {
                _serving = true; _exploring = _reading = _achieving = false; Client?.Command("VoyageLog companies"); Refresh();
            }, _serving);
            Tab(_body, "Archive", 492, 54, 100, "Archive", () => { Hide(); Ui.Panel<VoyageArchivePanel>().Show(); }, false);
            Tab(_body, "Achievements", 592, 54, 140, "Achievements", () =>
            {
                _achieving = true; _exploring = _reading = _serving = false; AskDeeds(); Refresh();
            }, _achieving);
            ScriptUi.Button(_body, 664, ScriptUi.BandY(H), 84, "Exit", Hide, "Exit");
            if (!_loaded && _requests >= 3)
            {
                Label(_body, 20, 200, 720, 30, "The server did not return a Voyage Log. The original task list is available in Archive.", 14, Bone, TextAnchor.MiddleCenter);
                ScriptUi.Button(_body, 330, 244, 100, "Retry", () => { _requests = 0; _poll = 0; Refresh(); }, "Retry");
                return;
            }
            if (_exploring) { Exploration(); return; }
            if (_reading) { FinishedStories(); return; }
            if (_serving) { ServedCompanies(); return; }
            if (_achieving) { Achievements(); return; }

            ScriptUi.Check(_body, 20, 79, 144, "Show tracker", () => _visible, value =>
            {
                _visible = value; PlayerPrefs.SetInt(Key("visible"), value ? 1 : 0); _redraw = true;
            }, name: "ShowTracker");
            ScriptUi.Check(_body, 169, 79, 140, "Tracked only", () => _onlyTracked, value =>
            {
                _onlyTracked = value; Refresh();
            }, name: "DisplayTasks");
            ScriptUi.Check(_body, 332, 79, 194, "Auto-track new tasks", () => _auto, value =>
            {
                _auto = value; PlayerPrefs.SetInt(Key("auto"), value ? 1 : 0);
            }, name: "AutoTrack");
            ScriptUi.Label(_body, 550, 79, 200, _tracked.Count + " of " + _tasks.Length + " tracked", Gold, TextAnchor.MiddleRight);
            for (int i = 0; i < _tabs.Length; ++i)
            {
                int tab = i;
                Tab(_body, _tabs[i], 20 + i * 100, 108, 100, Core.Loc.Tr(_tabs[i]) + "  " + _tasks.Count(t => t.Tab == tab),
                    () => { _tab = tab; _abandon = 0; Refresh(); }, _tab == tab);
            }
            var shown = _tasks.Where(t => t.Tab == _tab && (!_onlyTracked || _tracked.Contains(t.Id))).ToArray();
            var active = shown.FirstOrDefault(t => t.Id == _picked) ?? shown.FirstOrDefault();
            _picked = active?.Id ?? 0;
            PageList("Tasks" + _tab, 20, 127, 300, 367, content =>
            {
                float y = 0;
                foreach (var group in shown.GroupBy(t => t.Category))
                {
                    bool folded = _folded.Contains(group.Key);
                    var head = Fill(content, "Group", 0, y, 274, 24, new Color32(78, 55, 27, 128));
                    var name = ScriptUi.Header(head.rectTransform, 6, 2, 262, (folded ? "+   " : "-   ") + (string.IsNullOrEmpty(group.First().Heading) ? Core.Loc.Tr(group.Key) : group.First().Heading));
                    Fit(name, 262);
                    Click(head, () => { if (!_folded.Add(group.Key)) _folded.Remove(group.Key); Refresh(); });
                    y += 25;
                    if (folded) continue;
                    foreach (var t in group)
                    {
                        bool selected = t.Id == _picked;
                        var row = Fill(content, "Task" + t.Id, 0, y, 274, 38, selected ? new Color32(52, 74, 91, 220) : Color.clear);
                        if (selected) Fill(row.transform, "selection", 0, 0, 2, 38, Gold);
                        var title = Label(row.transform, 11, 1, 230, 19, t.Title, 13, selected ? Gold : Bone);
                        Fit(title, 230);
                        if (title.text != t.Title) UiTooltip.Attach(row.rectTransform, t.Title);
                        Label(row.transform, 11, 19, 229, 17, State(t, Core.Loc.Tr("In progress") + "     " + t.Amount + " / " + t.Goal),
                            12, t.Ready ? Jade : Muted);
                        Click(row, () => { _picked = t.Id; _abandon = 0; Client?.WatchQuest(t.Id); Refresh(); });
                        ScriptUi.Check(row.transform, 248, 9, 24, "", () => _tracked.Contains(t.Id), _ => Track(t),
                            "Track " + t.Title, "Pin" + t.Id);
                        y += 39;
                    }
                }
                if (shown.Length == 0) Label(content, 10, 10, 275, 32, _onlyTracked ? "No tracked tasks in this section." : "No tasks in this section.", 13, Muted);
                return y;
            });
            PageList("Page" + _picked, 330, 107, 422, 387, content =>
            {
                if (active != null) return Details(content, active);
                Label(content, 0, 145, 382, 52, _loaded ? "No task selected" : "Reading your voyage log...", 14, Ink, TextAnchor.MiddleCenter);
                return 205;
            }, true);
            if (active == null) return;
            ScriptUi.Button(_body, 24, ScriptUi.BandY(H), 132, _tracked.Contains(active.Id) ? "Stop tracking" : "Track task",
                () => Track(active), "ToggleTracking");
            if (active.Abandon)
                ScriptUi.Button(_body, 168, ScriptUi.BandY(H), 144, _abandon == active.Id ? "Confirm abandon" : "Abandon", () =>
                {
                    if (_abandon == active.Id) { Client?.Command("VoyageLog abandon " + active.Id); _abandon = 0; _poll = 0; }
                    else _abandon = active.Id;
                    Refresh();
                }, "Abandon");
        }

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

        float Details(RectTransform p, Mission t)
        {
            float y = 1;
            void Heading(string caption)
            {
                y += 12;
                Label(p, 4, y, 370, 19, caption, 13, Green);
                Fill(p, "rule", 4, y + 20, 373, 1, new Color(.36f,.25f,.11f,.3f));
                y += 25;
            }
            y = Paragraph(p, 4, y, 377, t.Title, t, false, 17);
            Label(p, 4, y, 377, 19, (t.MinLevel > 0 ? Core.Loc.Tr("Lv") + " " + t.MinLevel + "     " : "") +
                State(t, t.Amount + " / " + t.Goal) + Core.Loc.Tr("     Accepted ") + t.Date, 12, Ink);
            y += 18;
            Heading("OBJECTIVE");
            y = Paragraph(p, 4, y, 377, t.Objective, t);
            foreach (string step in t.Steps) y = Paragraph(p, 4, y, 377, step, t);
            if (t.Description.Length > 0) { Heading("DESCRIPTION"); y = Paragraph(p, 4, y, 377, t.Description, t); }
            if (t.Reward.Length > 0) { Heading("REWARDS"); y = Paragraph(p, 4, y, 377, t.Reward, t); }
            if (t.Contacts.Length > 0)
            {
                Heading("CONTACTS");
                foreach (var n in t.Contacts)
                    y = Paragraph(p, 4, y, 377, (string.IsNullOrEmpty(n.Label) ? n.Name : n.Label) + "   -   " + Core.Loc.Tr(UiData.SceneName(n.Scene)), t);
            }
            if (!string.IsNullOrEmpty(t.Codex))
            {
                // an extra line under the 0.70 text: the guide this quest teaches
                y += 8;
                string caption = "Codex: " + (string.IsNullOrEmpty(t.CodexTitle) ? t.Codex : t.CodexTitle);
                var link = Label(p, 4, y, 377, 19, caption, 13, Green);
                link.name = "CodexLink";
                float len = Mathf.Min(377, Mathf.Ceil(link.preferredWidth));
                Fill(link.transform, "underline", 0, 18, len, 1, Green);
                string guide = t.Codex;
                Click(link, () => Ui.Panel<CodexPanel>().Open("guide", guide));
                UiTooltip.Attach(link.rectTransform, "Open the guide in the Codex");
                y += 20;
            }
            return y + 10;
        }

        /// <summary>
        /// The "Finished stories" page: the stories whose last step was turned in (newest first) on the left, and on the paper page
        /// every journal line of the chosen story in order, then its ending, which the turn-in showed only as a chat line.
        /// </summary>
        void FinishedStories()
        {
            var stories = _stories ?? Array.Empty<Story>();
            var active = stories.FirstOrDefault(s => s.Id == _story) ?? stories.FirstOrDefault();
            _story = active?.Id ?? 0;
            ScriptUi.Label(_body, 20, 79, 500, stories.Length + (stories.Length == 1 ? " story finished" : " stories finished"), Gold, TextAnchor.MiddleLeft);
            PageList("Stories", 20, 107, 300, 387, content =>
            {
                float y = 0;
                foreach (var s in stories)
                {
                    bool selected = s.Id == _story;
                    var row = Fill(content, "Story" + s.Id, 0, y, 274, 38, selected ? new Color32(52, 74, 91, 220) : Color.clear);
                    if (selected) Fill(row.transform, "selection", 0, 0, 2, 38, Gold);
                    var title = Label(row.transform, 11, 1, 255, 19, s.Title, 13, selected ? Gold : Bone);
                    Fit(title, 255);
                    if (title.text != s.Title) UiTooltip.Attach(row.rectTransform, s.Title);
                    int steps = s.Steps?.Length ?? 0;
                    Label(row.transform, 11, 19, 255, 17, steps + (steps == 1 ? " entry" : " entries") + (string.IsNullOrEmpty(s.Ending) ? "" : "     Ending"), 12, Muted);
                    int id = s.Id;
                    Click(row, () => { _story = id; Refresh(); });
                    y += 39;
                }
                if (stories.Length == 0)
                    Label(content, 10, 10, 275, 52, _stories == null ? "Reading your voyage log..." : "No story finished yet. Stories end when their last task is turned in.", 13, Muted);
                return y;
            });
            PageList("StoryPage" + _story, 330, 107, 422, 387, content =>
            {
                if (active == null)
                {
                    Label(content, 0, 145, 382, 52, "No story selected", 14, Ink, TextAnchor.MiddleCenter);
                    return 205;
                }
                float y = Paragraph(content, 4, 1, 377, active.Title, NoLinks, false, 17);
                void Heading(string caption)
                {
                    y += 12;
                    Label(content, 4, y, 370, 19, caption, 13, Green);
                    Fill(content, "rule", 4, y + 20, 373, 1, new Color(.36f, .25f, .11f, .3f));
                    y += 25;
                }
                Heading("JOURNAL");
                foreach (string line in active.Steps ?? Array.Empty<string>()) { y = Paragraph(content, 4, y, 377, line, NoLinks); y += 6; }
                if (!string.IsNullOrEmpty(active.Ending)) { Heading("ENDING"); y = Paragraph(content, 4, y, 377, active.Ending, NoLinks); }
                return y + 10;
            }, true);
        }

        /// <summary>The companies: on the left each house with the captain's post, on the right the chosen one with his standing and
        /// what the next post asks for.</summary>
        void ServedCompanies()
        {
            var houses = _houses ?? Array.Empty<House>();
            var active = houses.FirstOrDefault(h => h.Key == _house) ?? houses.FirstOrDefault(h => h.Rank > 0) ?? houses.FirstOrDefault();
            _house = active?.Key ?? "";
            PageList("Companies", 20, 84, 300, 410, content =>
            {
                float y = 0;
                foreach (var h in houses)
                {
                    bool selected = h.Key == _house;
                    var row = Fill(content, "Company" + h.Key, 0, y, 274, 42, selected ? new Color32(52, 74, 91, 220) : Color.clear);
                    if (selected) Fill(row.transform, "selection", 0, 0, 2, 42, Gold);
                    Fit(Label(row.transform, 11, 2, 255, 20, h.Name, 14, selected ? Gold : Bone), 255);
                    Fit(Label(row.transform, 11, 21, 255, 18, h.Rank > 0 ? h.Title : "Not a member", 12, h.Rank > 0 ? Jade : Muted), 255);
                    string key = h.Key;
                    Click(row, () => { _house = key; Client?.Command("VoyageLog companies"); Refresh(); });
                    y += 43;
                }
                if (houses.Length == 0) Label(content, 10, 10, 260, 30, "Reading your voyage log...", 13, Muted);
                return y;
            });
            PageList("CompanyPage" + _house, 330, 84, 422, 410, content =>
            {
                if (active == null) return 0;
                float y = Paragraph(content, 4, 1, 377, active.Name, NoLinks, false, 17);
                void Heading(string caption)
                {
                    y += 12;
                    Label(content, 4, y, 370, 19, caption, 13, Green);
                    Fill(content, "rule", 4, y + 20, 373, 1, new Color(.36f, .25f, .11f, .3f));
                    y += 25;
                }
                void Row(string name, string value, Color color)
                {
                    Fit(Label(content, 4, y, 255, 21, name, 14, Ink), 255);
                    Label(content, 264, y, 113, 21, value, 14, color, TextAnchor.MiddleRight);
                    y += 22;
                }
                Heading("YOUR POST");
                if (active.Rank > 0) { Row(active.Title, "", Ink); Row("Standing", active.Standing.ToString(), Ink); }
                else Row("Not a member", "", Ink);
                if (!string.IsNullOrEmpty(active.Next))
                {
                    Heading("NEXT POST");
                    Row(active.Next, "", Ink);
                    foreach (var need in active.Needs ?? Array.Empty<ConversationView.Need>())
                        Row(need.Text, need.Have + " / " + need.Want, need.Met ? Green : new Color32(138, 28, 20, 255));
                }
                if (!string.IsNullOrEmpty(active.Hint)) y = Paragraph(content, 4, y + 12, 377, active.Hint, NoLinks);
                return y + 10;
            }, true);
        }

        float TrackerLines(RectTransform card, Mission t)
        {
            float y = 19;
            void Line(string text) => y = Paragraph(card, 6, y, Width - 15, text, t, true, 13);
            var turnIn = t.Contacts.FirstOrDefault(n => n.Id == t.ReturnTo);
            if (t.Ready && turnIn != null) Line(Said(turnIn));
            else if (t.Hunts != null && t.Hunts.Length > 0)
            {
                foreach (var target in t.Hunts)
                {
                    string words = string.IsNullOrEmpty(target.Line) ? target.Name : target.Line;
                    Line(target.Errand ? words : $"{target.Amount}/{target.Goal}  {words}");
                }
                // a hunt can ask for articles too: 745 wants 5 Fine Wool and 10 Wool beside its goats
                foreach (var a in t.Articles ?? Array.Empty<Article>()) Line($"{a.Amount}/{a.Goal}  {a.Name}");
            }
            else if (t.Steps.Length > 0)
            {
                foreach (var step in t.Steps) Line(step);
            }
            else
            {
                string objective = !string.IsNullOrEmpty(t.Short) ? t.Short.TrimEnd('.', '。') : Regex.Split(t.Objective, ", then (?:return to|speak with) ", RegexOptions.IgnoreCase)[0].TrimEnd('.');
                Line(t.Goal > 1 && !t.Ready ? $"{t.Amount}/{t.Goal}  {objective}" : objective);
            }
            if (t.WaitLeft > 0) Line(WaitText(t.WaitLeft));
            if (t.Hunts != null && t.Hunts.Length > 0) return y;
            foreach (var n in t.Contacts)
                if ((n.Named || Has(t.Description, Called(n))) && !Has(t.Objective, Said(n)))
                    Line(Said(n));
            return y;
        }

        static void FoldArrow(Transform parent, float y, bool expanded, Action toggle, string name)
        {
            // Keep the click area comfortable without enlarging the original art.
            var arrow = ScriptUi.Arrow(parent, Width - 21, y + 5, expanded ? 0 : 1, toggle, name);
            arrow.transform.localScale = new Vector3(.55f, .55f, 1);
            Fill(arrow.transform, "hit", -7, -9, 33, 31, Color.clear, true);
        }

        bool _giveWay;

        /// <summary>The objectives tracker steps aside while another HUD part holds its corner (the boarding deck's crew
        /// panel, HudScreen.TickCrew); it comes back as it was.</summary>
        public bool GiveWay
        {
            get => _giveWay;
            set
            {
                if (_giveWay == value) return;
                _giveWay = value;
                _redraw = true;
            }
        }

        void Tracker()
        {
            UiKit.Clear(_tracker);
            var watched = _tasks.Where(t => _tracked.Contains(t.Id)).ToList();
            bool show = _visible && watched.Count > 0 && !_giveWay && !_covered;
            _tracker.gameObject.SetActive(show);
            if (!show) return;
            float top = 0;
            var header = Label(_tracker, 1, top, Width - 28, 22, "Objectives (" + watched.Count + ")", 15, Gold, TextAnchor.MiddleLeft, true);
            header.name = "TrackerHeader";
            Click(header, () => { _exploring = false; Toggle(); });
            FoldArrow(_tracker, top + 2, _expanded, () =>
            {
                _expanded = !_expanded; PlayerPrefs.SetInt(Key("expand"), _expanded ? 1 : 0); _redraw = true;
            }, "CollapseTracker");
            if (!_expanded) return;
            top += 25;
            float max = Mathf.Max(70, _trackerHeight - top);
            float total = 0;
            var area = Scroll(_tracker, "Tracked", 0, top, Width, max, content =>
            {
                foreach (var t in watched)
                {
                    bool folded = PlayerPrefs.GetInt(Key("fold" + t.Id)) == 1;
                    void Fold()
                    {
                        PlayerPrefs.SetInt(Key("fold" + t.Id), folded ? 0 : 1);
                        _redraw = true;
                    }
                    var card = UiKit.Node(content, "Objective" + t.Id, 0, total, Width - 7, 1);
                    string title = (t.MinLevel > 0 ? "[" + t.MinLevel + "] " : "") + t.Title;
                    var label = Label(card, 1, 0, Width - 29, 18, title, 14, t.Ready ? Gold : Blue, TextAnchor.MiddleLeft, true);
                    Fit(label, Width - 29);
                    UiTooltip.Attach(label.rectTransform, title + (t.Ready ? "  (" + Core.Loc.Tr("Ready to turn in") + ")" : ""));
                    Click(label, () => { _exploring = _reading = _serving = false; _picked = t.Id; _tab = t.Tab; _folded.Remove(t.Category); Show(); });
                    FoldArrow(card, 0, !folded, Fold, "Fold" + t.Id);
                    float h = folded ? 18 : TrackerLines(card, t);
                    card.sizeDelta = new Vector2(Width - 7, h);
                    total += h + 5;
                }
                return total;
            });
            area.sizeDelta = new Vector2(Width, Mathf.Min(max, total));
        }

        void Exploration()
        {
            if (_chart == null || _chart.Index != _region)
            {
                Label(_body, 20, 84, 505, 26, "Reading exploration records...", 14, Bone);
                return;
            }
            string[] headings = { "Biology", "Industry", "Culture" };
            for (int i = 0; i < 3; i++)
            {
                float y = 81 + i * 139;
                var rows = _chart.Entries.Where(r => r.Group == i).ToList();
                var points = rows.Where(r => r.Amount >= r.Goal).Sum(r => r.Points);
                ScriptUi.Header(_body, 20, y, 508, headings[i] + " exploration");
                ScriptUi.Label(_body, 300, y, 226, points + " points", Gold, TextAnchor.MiddleRight, h: 18);
                PageList("Exploration" + i + "_" + _region, 20, y + 22, 508, 112, content =>
                {
                    float top = 0;
                    foreach (var r in rows)
                    {
                        bool done = r.Amount >= r.Goal;
                        if (top % 42 == 0) Fill(content, "stripe", 0, top, 482, 21, new Color32(131, 115, 80, 31));
                        Fit(Label(content, 8, top, 241, 21, r.Label, 13, done ? Jade : Bone), 241);
                        Label(content, 251, top, 60, 21, r.Points + " pts", 12, Muted, TextAnchor.MiddleRight);
                        var meter = UiKit.Image(content, "meter", 322, top + 3, 93, 15, UiStyle.Track);
                        Fill(meter.transform, "score", 2, 2, 89 * Mathf.Clamp01((float)r.Amount / r.Goal), 11, done ? Green : Sea);
                        Label(content, 322, top, 93, 21, r.Amount + " / " + r.Goal, 12, Bone, TextAnchor.MiddleCenter);
                        if (r.Site > 0)
                            ScriptUi.Button(content, 422, top + 1, 56, "Go to", () =>
                            {
                                _requestedSite = r.Site;
                                Client?.Command("VoyageLog course " + r.Site);
                            }, "GoTo" + r.Site, "Sail to " + r.Label, 19);
                        top += 21;
                    }
                    if (rows.Count == 0) Label(content, 9, 6, 460, 24, "No fieldwork in this category.", 13, Muted);
                    return top;
                });
            }
            ScriptUi.Combo(_body, 542, 81, 210, Enumerable.Range(0, _chart.Regions.Length).ToArray(), _chart.Regions,
                () => _region, n => { _requestedSite = 0; _region = n; RequestRegion(); Refresh(); }, "Region");
            var paper = UiKit.Image(_body, "region", 542, 109, 210, 384, UiStyle.JournalPaper).rectTransform;
            ScriptUi.Rim(paper, ScriptUi.BoxRim);
            Label(paper, 8, 14, 194, 22, "Region total", 14, Ink, TextAnchor.MiddleCenter);
            Label(paper, 8, 35, 194, 30, _chart.Points + " points", 18, Green, TextAnchor.MiddleCenter);
            Label(paper, 16, 79, 45, 20, "Points", 13, Green);
            Label(paper, 81, 79, 112, 20, "Reward", 13, Green);
            Fill(paper, "rule", 16, 100, 178, 1, Brass);
            bool available = false;
            float yPrize = 105;
            foreach (var r in _chart.Rewards)
            {
                bool next = !r.Claimed && !available;
                var color = r.Claimed ? Green : Ink;
                if (!r.Claimed && _chart.Points >= r.Goal) available = true;
                if (next) Fill(paper, "next", 13, yPrize, 184, 24, new Color(.45f,.25f,.05f,.15f));
                Label(paper, 16, yPrize, 45, 24, r.Goal.ToString(), 13, color);
                Label(paper, 81, yPrize, 116, 24, r.Claimed ? "Claimed" : next || r.Goal <= _chart.Points ? r.Label : "???", 13, color);
                yPrize += 26;
            }
            Fill(paper, "rule", 16, yPrize, 178, 1, Brass);
            var tip = Label(paper, 16, 252, 178, 82, available ? "Visit a findings authenticator and choose Exploration rewards to collect your prize." :
                "Find specimens, collect materials and authenticate discoveries to earn points.", 13, Ink, TextAnchor.UpperLeft);
            tip.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (available)
                ScriptUi.Button(paper, 25, 341, 160, "Claim reward", () =>
                {
                    if (NpcFinderController.Instance.TravelToAuthenticator(_chart.Agents)) Hide();
                }, "Claim", "Travel to the nearest findings authenticator");
            else Label(paper, 10, 340, 190, 24, _chart.Rewards.All(r => r.Claimed) ? "All rewards claimed" : "No reward ready", 13, Green, TextAnchor.MiddleCenter);
        }
    }
}

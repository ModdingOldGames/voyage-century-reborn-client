using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ui;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 dialogs bound to the server's window feeds (vco-server-emulator docs/systems-070.md "Window feeds"): the
    /// script verbs that open and fill them (PopSelectWorkWnd, ShowDLMap, ShowCSCBox, ShowFleetList, FleetInfo,
    /// POSTSELL_PAYTYPE, scOpenMatch*, scQuiz*, _Ask*List ...), the wn_3dwnd text tables (ut/dt/ct; 11, 12, 16, 19-43) and
    /// the client tables / item views they read (UniqueSkill, Top10List, OneKeySuit; views 39-41). Every window is the
    /// original XML dialog; data goes into its own controls, lists are drawn over its grids. The words the windows send
    /// are the client's own (RE of UILogic_Main 0.70).
    /// </summary>
    public static class Feeds
    {
        public static IReadOnlyList<TextRow> Rows(int table)
        {
            var c = UiData.Client;
            var all = new List<TextRow>();
            if (c == null) return all;
            foreach (int owner in new List<int>(c.World.TextTables.Owners(table))) all.AddRange(c.World.TextTables.Rows(table, owner));
            return all;
        }

        public static void Send(string line) => UiData.Client?.Command(line);

        public static int SelfInt(string name) => UiText.Int(UiData.Self?.Properties, name);

        /// <summary>A feed cell as shown: 0x03 word joints become spaces (names are never re-segmented).</summary>
        public static string Text(string s) => (s ?? "").Replace('\u0003', ' ').Trim();

        /// <summary>Opens the first of several window names that the install has (dlgload names differ in case).</summary>
        public static VcoWindow Open(params string[] names)
        {
            foreach (string n in names)
            {
                var w = VcoUi.Open(n);
                if (w != null)
                {
                    foreach (string close in new[] { "btnClose", "CloseWnd", "btnCancel" })
                        if (w.Find(close) != null) w.On(close, () => w.RequestClose());
                    return w;
                }
            }
            return null;
        }

        public static void Centre(VcoWindow w)
        {
            if (w == null) return;
            var rt = (RectTransform)w.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
        }

        /// <summary>One list row of several cells (widths in pixels; the last takes the rest).</summary>
        public static Text[] CellsRow(RectTransform content, string[] cells, float[] widths, Action onClick = null, Color? color = null, int size = 12)
        {
            var first = UiKit.Row(content, "", onClick, color, size, 18);
            var row = first.transform.parent;
            UnityEngine.Object.Destroy(first.gameObject);
            var texts = new Text[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                var go = new GameObject("cell" + i, typeof(RectTransform));
                go.transform.SetParent(row, false);
                var t = UiKit.Text(go, cells[i] ?? "", size, color ?? UiStyle.Text, TextAnchor.MiddleLeft);
                t.raycastTarget = false;
                var le = go.AddComponent<LayoutElement>();
                if (i < widths.Length) { le.preferredWidth = widths[i]; le.flexibleWidth = 0; }
                else le.flexibleWidth = 1;
                texts[i] = t;
            }
            var hl = row.GetComponent<HorizontalLayoutGroup>();
            if (hl != null) { hl.childForceExpandWidth = false; hl.spacing = 4; }
            return texts;
        }

        public static IEnumerable<UiElement> Elements(VcoWindow w)
        {
            if (w?.Definition == null) yield break;
            foreach (var e in w.Definition.Descendants()) yield return e;
        }

        /// <summary>Text field of an input box control.</summary>
        public static string Input(VcoWindow w, string name)
        {
            var rt = w?.Find(name);
            var f = rt != null ? rt.GetComponentInChildren<InputField>(true) : null;
            return f != null ? f.text : w?.GetText(name) ?? "";
        }
    }

    /// <summary>Refreshes a feed window once a second while it is open (countdowns, pet HP).</summary>
    public sealed class FeedTicker : MonoBehaviour
    {
        public UiPanel Panel;
        float _next;
        void Update()
        {
            if (Time.unscaledTime < _next || Panel == null) return;
            _next = Time.unscaledTime + 1f;
            try { Panel.Refresh(); } catch (Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>Marks the windows the hub refreshes when a table or view they read changes.</summary>
    public interface IFeedPanel { }

    /// <summary>Routes the feed verbs to their windows (created by GameUi when a client is hooked).</summary>
    public sealed class Feeds070Hub : UiPanel, IUiInit
    {
        protected override VcoWindow Build() => null;

        public void Init()
        {
            Ui.Script += OnScript;
            Ui.TextTable += (t, o) => RefreshOpen();
            Ui.Table += t => RefreshOpen();
            Ui.Items += v => { if (v.Id >= 39 && v.Id <= 41 || v.Id == 4) RefreshOpen(); };
        }

        void RefreshOpen()
        {
            foreach (var p in Ui.Panels) if (p is IFeedPanel && p.IsOpen) p.Refresh();
        }

        void OnScript(ScriptCommand cmd, ScriptMessage m)
        {
            switch (cmd.Verb)
            {
                case "usRoute":
                case "usRoute+":
                    RouteWindowPanel.ReadTree(cmd.Words, cmd.Verb == "usRoute");
                    break;
                case "PopSelectWorkWnd":
                    switch (Feeds.SelfInt("WorkType"))
                    {
                        case 1: Ui.Panel<RegiusRoutePanel>().Show(); break;
                        case 2: Ui.Panel<CrossRoutePanel>().Show(); break;
                        case 3: Ui.Panel<SeaRoverRoutePanel>().Show(); break;
                        case 4: Ui.Panel<HunterRoutePanel>().Show(); break;
                        case 5: Ui.Panel<WeaponDealerRoutePanel>().Show(); break;
                        default: Ui.Panel<SelectWorkPanel>().Show(); break;
                    }
                    break;
                case "ShowCSCBox": Ui.Panel<ColonyStylePanel>().Show(); break;
                case "InputCityName": Ui.Panel<CityNamePanel>().Show(); break;
                case "ShowDLMap":
                case "UpdataDLMap":
                    switch (cmd.Int(0, -1))
                    {
                        case 0: Ui.Panel<IndustryRoutePanel>().Apply(cmd); break;
                        case 1: Ui.Panel<TradeRoutePanel>().Apply(cmd); break;
                        case 2: Ui.Panel<GatheringRoutePanel>().Apply(cmd); break;
                        case 3: Ui.Panel<MilitaryRoutePanel>().Apply(cmd); break;
                    }
                    break;
                case "ShowNewTask": Ui.Panel<TaskNavigationPanel>().ShowNew(cmd.Int(0, 0), cmd.Int(1, 0), cmd.Int(2, 0)); break;
                case "NewTaskFlash": Ui.Panel<TaskNavigationPanel>().Flash(cmd.Int(0, 0)); break;
                case "scPackTrain":
                case "scPackStable": PackTrain.Route(Ui, cmd, m); break;
                case "OpenPetWnd":
                case "scPetRoster":
                case "scPetInfo":
                case "scPetCatch":
                case "scPetCatchEnd":
                case "scPetSense":
                case "scUseTarget":
                    PetFeeds.Route(Ui, cmd, m);
                    break;
                case "scPetShow": Ui.Panel<PetBarPanel>().ShowFor(m.ObjectId); break;
                // ours: Swift Stride on / off (server ClientSession.SwiftStride.cs)
                case "SwiftStride": OpenVCO.Game.SwiftStride.FromServer(cmd.Int(0, 0)); break;
                case "scPetHide": Ui.Panel<PetBarPanel>().Hide(); break;
                case "scSkillUpdate": Ui.Panel<PetBarPanel>().SetSlots(cmd.Rest); break;
                case "scSkillSet": Ui.Panel<PetBarPanel>().Confirm(cmd.Int(0) == 1); break;
                case "ShowFleetList": Ui.Panel<FleetListPanel>().Show(); break;
                case "FleetInfo": Ui.Panel<FleetGroupPanel>().SetInfo(cmd.Rest); break;
                case "Bulletin": Ui.Panel<FleetGroupPanel>().SetBulletin(cmd.Rest); break;
                case "FleetMemberInfo": Ui.Panel<FleetGroupPanel>().SetMemberInfo(cmd.Rest); break;
                case "POSTSELL_PAYTYPE": Ui.Panel<AuctionPanel>().SetPayType(cmd.Int(0, 3)); break;
                case "scOpenMatchHistry": Ui.Panel<BattleQueryPanel>().Open(cmd.Int(0)); break;
                case "scOpenMatchTop": Ui.Panel<HeroQueryPanel>().Open(cmd.Int(0)); break;
                case "scOpenMatchLay": Ui.Panel<ConfrontPanel>().Open(cmd.Int(0), cmd.Word(2)); break;
                case "scMatchLayUnit": Ui.Panel<ConfrontPanel>().Unit(cmd.Fields); break;
                case "scOpenMatchPlayers":
                    if (cmd.Int(0, -1) >= 0 && cmd.Int(0, -1) <= 3) Ui.Panel<MatchActorPanel>().Open(cmd.Int(0));
                    else Ui.Panel<MatchActorPanel>().Hide();
                    break;
                case "scMatchStart": Ui.Panel<MatchActorPanel>().Type = cmd.Int(0); break;
                case "scOpenMatchLeaderWnd": Ui.Panel<AppointCaptainPanel>().Open(); break;
                case "scMatchLeader": Ui.Panel<AppointCaptainPanel>().SetRow(cmd.Int(0), cmd.Word(1), cmd.Word(2)); break;
                case "scSetMatchLeader": Ui.Panel<AppointCaptainPanel>().Result(cmd.Int(0) == 1); break;
                case "scOpenQuizMatch":
                case "scQuizText":
                case "scQuizResult":
                case "scQuizOver":
                case "scQuizExp":
                case "scShipMatchInfo":
                case "scShipMatchStart":
                case "scShipMatchArrive":
                    Ui.Panel<SailorBarPanel>().OnVerb(cmd);
                    break;
                default:
                    if (cmd.Verb.StartsWith("_Ask", StringComparison.Ordinal) && cmd.Verb.EndsWith("List", StringComparison.Ordinal))
                        Ui.Panel<CelebritiesPanel>().Open(cmd.Verb.Substring(1));
                    break;
            }
        }
    }

    // ---- skill development routes -------------------------------------------------------------------------------------

    /// <summary>dlgSelectWork: five routes; btnSelect0-4 send "SelectWork 1..5" (the server sets WorkType and opens the route).</summary>
    public sealed class SelectWorkPanel : UiPanel
    {
        static readonly string[] Names = { "Regius Army", "Cross Army", "Sea Rover", "Hunter", "Weapon Dealer" };
        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgSelectWork");
            Feeds.Centre(w);
            if (w == null) return null;
            for (int i = 0; i < 5; i++)
            {
                int n = i + 1;
                w.On("btnSelect" + i, () => { Feeds.Send("SelectWork " + n); Hide(); });
                var b = w.Find("btnSelect" + i);
                if (b != null) UiTooltip.Attach(b, "<color=" + UiTooltip.Yellow + ">" + Names[i] + "</color>\n" + Core.Loc.Tr("Choose this development route"));
            }
            return w;
        }
    }

    /// <summary>
    /// The five route windows (WorkType 1-5). Each button's XML suspend name is a WORK_USKILL_* / WORK_MAKE_* key (tooltip
    /// variants end in a digit, the key does not); the level comes from the UniqueSkill table (Name, Level), the highest
    /// level from the key's Suspend.ini tree text, free points from SeaPoints / LandPoints / MakePoints by page. A click
    /// adds a level locally, btnSure sends "WorkUSKill KEY n KEY n ..." (RE 0x10109610), btnCancel drops the changes.
    /// </summary>
    public abstract class RouteWindowPanel : UiPanel, IFeedPanel
    {
        protected abstract string Xml { get; }
        sealed class Cell
        {
            public string Key, Button, DimButton, Label;
            public int Page, Max, Pending;
        }
        readonly List<Cell> _cells = new List<Cell>();
        static readonly string[] Pages = { "SeaWnd", "LandWnd", "ProduceWnd" };
        int _page;
        Text _resetHint;
        /// <summary>The stunt the handbook capture is drawing (CaptureCell): shown coloured, without its level label.</summary>
        string _capture;
        /// <summary>The handbook capture of a whole page (CapturePage): every button coloured.</summary>
        bool _captureAll;
        static readonly string[] PagePoints = { "SeaPoints", "LandPoints", "MakePoints" };

        /// <summary>One skill in the tree of the player's profession: highest level, points to spend on its page first, other skills.</summary>
        sealed class Node
        {
            public int Max, Points;
            public readonly List<(string Key, int Level)> Requires = new List<(string, int)>();
        }
        static readonly Dictionary<string, Node> _tree = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Reads "usRoute key max points key=level,..|- ..." (server ClientSession.SendRouteTree). An older server sends
        /// none: the window then locks nothing and takes the highest levels from the tips.</summary>
        public static void ReadTree(string[] w, bool first)
        {
            if (first) _tree.Clear();
            for (int i = 0; i + 3 < w.Length; i += 4)
            {
                var node = new Node();
                int.TryParse(w[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out node.Max);
                int.TryParse(w[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out node.Points);
                if (w[i + 3] != "-")
                    foreach (string need in w[i + 3].Split(','))
                    {
                        int eq = need.IndexOf('=');
                        if (eq > 0 && int.TryParse(need.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
                            node.Requires.Add((need.Substring(0, eq), level));
                    }
                _tree[w[i]] = node;
            }
        }

        static int Highest(Cell c) => _tree.TryGetValue(c.Key, out var node) ? node.Max : c.Max;

        /// <summary>A skill's level with the points clicked but not yet confirmed.</summary>
        int Planned(string key)
        {
            var cell = _cells.Find(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
            return Level(key) + (cell == null ? 0 : cell.Pending);
        }

        /// <summary>What the tree still asks for before this skill's next level (the server checks the same), null when open.</summary>
        string Locked(Cell c)
        {
            if (!_tree.TryGetValue(c.Key, out var node)) return null;
            foreach (var need in node.Requires)
                if (Planned(need.Key) < need.Level) return Core.Loc.Tr($"Needs {UiText.Skill(need.Key)} level {need.Level} first.");
            if (node.Points == 0) return null;
            int spent = 0;
            foreach (var other in _cells) if (other.Page == c.Page) spent += Level(other.Key) + other.Pending;
            return spent >= node.Points ? null : Core.Loc.Tr($"Needs {node.Points} points spent on this page first ({spent} so far).");
        }

        /// <summary>The red line under the tip of a locked skill.</summary>
        string LockLine(Cell c)
        {
            string why = Planned(c.Key) < Highest(c) ? Locked(c) : null;
            return why == null ? "" : "\n" + UiTooltip.Left + "<color=#e06050>" + why + "</color>";
        }

        public static string KeyOf(string suspend)
        {
            if (string.IsNullOrEmpty(suspend)) return null;
            return suspend.StartsWith("WORK_USKILL_", StringComparison.Ordinal) ? suspend.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') : suspend;
        }

        /// <summary>Highest level of a route cell: the "Highest level" line of the key's Suspend.ini tree text (KEY1, the
        /// button's own suspend name, the key, then the other numbered variants KEY2..KEY9 - CS / SESHANG / CTQH only have
        /// those); a "Level n:" table counts too. Knowledge cells (WORK_MAKE_*) are level 1 in every text that states it;
        /// the few cells without any text (JS, SXSJ, WORK_MAKE_WOOD_CORK) take 5 / 1, the most common values [assumed].</summary>
        public static int MaxOf(string key, string suspend)
        {
            var names = new List<string> { key + "1", suspend, key };
            for (int i = 2; i <= 9; i++) names.Add(key + i.ToString(CultureInfo.InvariantCulture));
            int table = 0;
            foreach (string s in names)
            {
                if (string.IsNullOrEmpty(s)) continue;
                string tip = SuspendTips.Render(s, null, english: true);
                if (tip == null) continue;
                string plain = Regex.Replace(tip, "<[^>]+>", "").Replace('\u0003', ' ');
                var m = Regex.Match(plain, @"[Hh]ighest\s*[Ll]evel\s*[:ï¼š]?\s*(\d+)");
                if (m.Success) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                foreach (Match lv in Regex.Matches(plain, @"\bLevel\s*(\d+)\s*:"))
                    table = Math.Max(table, int.Parse(lv.Groups[1].Value, CultureInfo.InvariantCulture));
            }
            if (table > 0) return table;
            return key.StartsWith("WORK_MAKE_", StringComparison.Ordinal) ? 1 : 5;
        }

        /// <summary>The page tabs: btnPage0-2, in the Imperial Guardian's window (dlgCrossArmySkillRoute.xml) rbPage_0-2.</summary>
        static string TabName(VcoWindow w, int page) => w.Find("btnPage" + page) != null ? "btnPage" + page : "rbPage_" + page;

        protected override VcoWindow Build()
        {
            var w = Feeds.Open(Xml);
            Feeds.Centre(w);
            if (w == null) return null;
            _cells.Clear();
            foreach (var e in Feeds.Elements(w))
            {
                if (string.IsNullOrEmpty(e.Name) || !e.Name.StartsWith("btnSkill_", StringComparison.Ordinal) || e.Name.Contains("_b_")) continue;
                int page = Array.IndexOf(Pages, e.Parent?.Name);
                string suspend = e.Get("suspend");
                string key = KeyOf(suspend);
                if (key == null || page < 0) continue;
                // 0.70 stacks a grey button directly over the coloured one, e.g.
                // btnSkill_1_b_22 and btnSkill_1_22. Both represent the same skill.
                var cell = new Cell { Key = key, Page = page, Button = e.Name, DimButton = e.Name.Insert(e.Name.LastIndexOf('_'), "_b"),
                    Label = "lbl" + e.Name.Substring(3), Max = MaxOf(key, suspend) };
                _cells.Add(cell);
                w.On(cell.Button, () => Add(cell));
                w.On(cell.DimButton, () => Add(cell));
                // hover: the 0.70 Suspend.ini text (requirement, highest level, type, per-level table) with what the current
                // and the next level do (Soldier96 rc6 SKILL-03: the route windows showed no effect at all)
                foreach (string button in new[] { cell.Button, cell.DimButton })
                {
                    var rt = w.Find(button);
                    if (rt != null) UiTooltip.Attach(rt, () => SuspendTips.Special(cell.Key, Level(cell.Key) + cell.Pending, Highest(cell), suspend) + LockLine(cell)
                        + "\n" + UiTooltip.Left + "<color=#8a8070>" + Core.Loc.Tr(PointHints[cell.Page]) + "</color>");
                }
            }
            // The original translated caption overlaps the number at the XML width.
            w.SetText("CreditRestInfo", "Points");
            // where spent points come back: the tutor's Reset tab (our own, 0.70 has none)
            // on a strip under the frame: the Land Battle page fills the window
            var strip = UiKit.Image(w.transform, "resetHintBack", 29, 508, 320, 18, UiStyle.White, new Color32(12, 12, 24, 210));
            _resetHint = UiKit.Label(strip.transform, 0, 0, 320, 18, "Spent points come back at a Skill Tutor.", 12, new Color32(178, 173, 138, 255), TextAnchor.MiddleCenter, "resetHint");
            for (int i = 0; i < Pages.Length; i++) { int p = i; w.On(TabName(w, i), () => { _page = p; Refresh(); }); }
            w.On("btnSure", Commit);
            w.On("btnCancel", () => { ClearPending(); Refresh(); });
            w.Gameobject().AddComponent<FeedTicker>().Panel = this;
            return w;
        }

        protected override void OnShow()
        {
            Ui?.Panel<SelectWorkPanel>().Hide();
            if (Remaining(_page) == 0)
                for (int i = 0; i < Pages.Length; i++)
                    if (Remaining(i) > 0) { _page = i; break; }
        }

        protected override void OnHide() => ClearPending();

        void ClearPending() { foreach (var cell in _cells) cell.Pending = 0; }

        /// <summary>The grey line under a skill's tip, by page.</summary>
        static readonly string[] PointHints =
        {
            "Click: add a point (sea points), OK: learn.", "Click: add a point (land points), OK: learn.", "Click: add a point (production points), OK: learn."
        };

        int Level(string key)
        {
            var t = UiData.Table("UniqueSkill");
            if (t == null) return 0;
            int name = Math.Max(0, t.ColumnIndex("Name")), level = t.ColumnIndex("Level") >= 0 ? t.ColumnIndex("Level") : 1;
            foreach (var row in t.Rows)
                if (name < row.Length && string.Equals(Convert.ToString(row[name], CultureInfo.InvariantCulture), key, StringComparison.OrdinalIgnoreCase))
                    return level < row.Length ? Convert.ToInt32(row[level], CultureInfo.InvariantCulture) : 0;
            return 0;
        }

        int Remaining(int page)
        {
            int free = Feeds.SelfInt(PagePoints[page]);
            foreach (var c in _cells) if (c.Page == page) free -= c.Pending;
            return Math.Max(0, free);
        }

        void Add(Cell c)
        {
            if (c.Page != _page || Level(c.Key) + c.Pending >= Highest(c)) return;
            string why = Locked(c);
            if (why != null) { Ui.Panel<MessageBoxPanel>().Info(why); return; }
            if (Remaining(c.Page) == 0) { Ui.Panel<MessageBoxPanel>().Info("You have no free points left on this page."); return; }
            c.Pending++;
            Refresh();
        }

        void Commit()
        {
            var sb = new System.Text.StringBuilder("WorkUSKill");
            foreach (var c in _cells)
                if (c.Pending > 0) sb.Append(' ').Append(c.Key).Append(' ').Append(c.Pending);
            if (sb.Length == "WorkUSKill".Length) return;
            Feeds.Send(sb.ToString());
            ClearPending();
            Refresh();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            for (int i = 0; i < Pages.Length; i++)
            {
                Window.SetVisible(Pages[i], i == _page);
                var tab = Window.Find(TabName(Window, i));
                if (tab != null) Interact.Select(tab, i == _page);
            }
            foreach (var c in _cells)
            {
                if (c.Page != _page) continue;
                int level = Level(c.Key) + c.Pending;
                bool dim = level == 0 && c.Key != _capture && !_captureAll && Window.Find(c.DimButton) != null;
                Window.SetVisible(c.Button, !dim);
                Window.SetVisible(c.DimButton, dim);
                Window.SetText(c.Label, c.Key == _capture ? "" : level + "/" + Highest(c));
                bool locked = _capture == null && !_captureAll && level < Highest(c) && Locked(c) != null;
                var grey = Window.Find(c.DimButton);
                if (grey != null)
                {
                    var fade = grey.GetComponent<CanvasGroup>();
                    if (fade == null) fade = grey.gameObject.AddComponent<CanvasGroup>();
                    fade.alpha = locked ? 0.4f : 1f;
                }
                var label = Window.Get<Text>(c.Label);
                if (label != null) label.color = c.Pending > 0 ? Color.green : locked ? new Color32(128, 124, 112, 255) : new Color32(255, 128, 0, 255);
            }
            if (_resetHint != null) _resetHint.transform.parent.gameObject.SetActive(_capture == null && !_captureAll && _cells.Exists(c => Level(c.Key) > 0));
            Window.SetText("CreditRest", Remaining(_page).ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Handbook capture (ItemCapture): shows the page holding the stunt with its coloured button, as for a learned stunt,
        /// and returns that button; null when this route window has no such stunt.
        /// </summary>
        public RectTransform CaptureCell(string key)
        {
            var cell = _cells.Find(c => c.Key == key);
            if (Window == null || cell == null) return null;
            _capture = key;
            _captureAll = false;
            _page = cell.Page;
            Refresh();
            return Window.Find(cell.Button);
        }

        /// <summary>Handbook capture (ItemCapture): one page of the window (SeaWnd, LandWnd, ProduceWnd), every stunt button
        /// coloured with its level label; returns the window, null when it has no such page.</summary>
        public RectTransform CapturePage(string page)
        {
            int p = Array.IndexOf(Pages, page);
            if (Window == null || p < 0) return null;
            _capture = null;
            _captureAll = true;
            _page = p;
            Refresh();
            return Window.transform as RectTransform;
        }

        /// <summary>A route window by its 0.70 name (RegiusArmy, CrossArmy, SeaRover, Hunter, WeaponDealer), for the capture.</summary>
        public static RouteWindowPanel ForWindow(string window)
        {
            switch (window)
            {
                case "RegiusArmy": return new RegiusRoutePanel();
                case "CrossArmy": return new CrossRoutePanel();
                case "SeaRover": return new SeaRoverRoutePanel();
                case "Hunter": return new HunterRoutePanel();
                case "WeaponDealer": return new WeaponDealerRoutePanel();
                default: return null;
            }
        }
    }

    public sealed class RegiusRoutePanel : RouteWindowPanel { protected override string Xml => "dlgRegiusArmySkillRoute"; }
    public sealed class CrossRoutePanel : RouteWindowPanel { protected override string Xml => "dlgCrossArmySkillRoute"; }
    public sealed class SeaRoverRoutePanel : RouteWindowPanel { protected override string Xml => "dlgSeaRoverSkillRoute"; }
    public sealed class HunterRoutePanel : RouteWindowPanel { protected override string Xml => "dlgHunterSkillRoute"; }
    public sealed class WeaponDealerRoutePanel : RouteWindowPanel { protected override string Xml => "dlgWeaponDealerSkillRoute"; }

    // ---- colony ---------------------------------------------------------------------------------------------------------

    /// <summary>DlgChooseColonieHafenStyle (verb ShowCSCBox): Idyllic / Industrial / Piratic -> confirm -> "ChooseCityStyle 0|1|2".</summary>
    public sealed class ColonyStylePanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgChooseColonieHafenStyle", "DlgChooseColonieHafenStyle");
            Feeds.Centre(w);
            if (w == null) return null;
            string[] names = { "Idyllic", "Industrial", "Piratic" };
            for (int i = 0; i < 3; i++)
            {
                int style = i;
                string n = names[i];
                w.On(n, () => Ui.Panel<MessageBoxPanel>().Ask("Build a " + n.ToLowerInvariant() + " port?", () => { Feeds.Send("ChooseCityStyle " + style); Hide(); }));
                var b = w.Find(n);
                if (b != null) UiTooltip.Attach(b, "<color=" + UiTooltip.Yellow + ">" + n + "</color> port style");
            }
            return w;
        }
    }

    /// <summary>DlgChooseCityName (verb InputCityName): CityName (16 letters) -> "SetCityName &lt;name&gt;".</summary>
    public sealed class CityNamePanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgChooseCityName", "DlgChooseCityName");
            Feeds.Centre(w);
            if (w == null) return null;
            w.On("OkButton", () =>
            {
                string name = Feeds.Input(w, "CityName").Trim();
                if (name.Length == 0) return;
                if (name.Length > 16) name = name.Substring(0, 16);
                Feeds.Send("SetCityName " + name.Replace(' ', '\u0003'));
                Hide();
            });
            return w;
        }
    }

    /// <summary>
    /// The colony development route windows (verbs ShowDLMap / UpdataDLMap "route points item0 item1 ...", items
    /// "enabled,level,max"); a click on item i sends "SetDLMap i" while level + 1 &lt;= max (RE 0x100d9d50).
    /// </summary>
    public abstract class DevRouteWindowPanel : UiPanel
    {
        protected abstract string Xml { get; }
        protected abstract string[] Items { get; }
        readonly List<(bool On, int Level, int Max)> _state = new List<(bool, int, int)>();
        string _points = "";

        protected override VcoWindow Build()
        {
            var w = Feeds.Open(Xml, char.ToUpperInvariant(Xml[0]) + Xml.Substring(1));
            Feeds.Centre(w);
            if (w == null) return null;
            // the other languages need the free room beside the two captions ("Ausbauweg des Kol..")
            if (!Core.Loc.IsEnglish)
            {
                Widen(w, "Title", 98, 98, TextAnchor.MiddleCenter);
                Widen(w, "Info", 80, 10, TextAnchor.MiddleLeft);
            }
            for (int i = 0; i < Items.Length; i++)
            {
                int item = i;
                Action click = () =>
                {
                    if (item < _state.Count && _state[item].On && _state[item].Level + 1 <= _state[item].Max) Feeds.Send("SetDLMap " + item);
                };
                w.On(Items[i], click);
                w.On(Items[i] + "Inv", click);
            }
            return w;
        }

        static void Widen(VcoWindow w, string name, float left, float right, TextAnchor anchor)
        {
            var rt = w.Find(name);
            var text = rt != null ? rt.GetComponentInChildren<Text>(true) : null;
            if (text == null) return;
            var fit = text.GetComponent<FitText>();
            string full = fit != null && !string.IsNullOrEmpty(fit.Full) ? fit.Full : text.text;
            float width = rt.rect.width + left + right;
            rt.offsetMin = new Vector2(rt.offsetMin.x - left, rt.offsetMin.y);
            rt.offsetMax = new Vector2(rt.offsetMax.x + right, rt.offsetMax.y);
            var own = text.rectTransform;
            if (own != rt && own.anchorMin.x == own.anchorMax.x) own.sizeDelta = new Vector2(width, own.sizeDelta.y);
            text.alignment = anchor;
            text.text = full;
            FitText.Apply(text, width);
        }

        public void Apply(ScriptCommand cmd)
        {
            _points = cmd.Word(1);
            _state.Clear();
            for (int i = 2; i < cmd.Words.Length; i++)
            {
                var p = cmd.Words[i].Split(',');
                int Num(int k) => k < p.Length && int.TryParse(p[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
                _state.Add((Num(0) != 0, Num(1), Num(2)));
            }
            Show();
        }

        public override void Refresh()
        {
            if (Window == null) return;
            Window.SetText("CreditRest", _points);
            for (int i = 0; i < Items.Length; i++)
            {
                bool known = i < _state.Count;
                string text = known ? _state[i].Level + "/" + _state[i].Max : "";
                if (!Window.SetText(Items[i] + "Lab", text)) Window.SetText(Items[i] + "Inv", text);
                Window.SetInteractable(Items[i], known && _state[i].On);
            }
        }
    }

    public sealed class IndustryRoutePanel : DevRouteWindowPanel
    {
        protected override string Xml => "dlgIndustryDevRoute";
        protected override string[] Items => new[] { "DevPaper", "AdvRandD", "Pistol", "Axe", "Sword", "Glaive", "Helmet", "Leder", "Armor", "LederHut", "Garment", "Chapeau" };
    }
    public sealed class TradeRoutePanel : DevRouteWindowPanel
    {
        protected override string Xml => "dlgTradeDevRoute";
        protected override string[] Items => new[] { "TradeOpen", "GoodSupply", "TaxDes", "Profit", "CommIncorp" };
    }
    public sealed class GatheringRoutePanel : DevRouteWindowPanel
    {
        protected override string Xml => "dlgGatheringDevRoute";
        protected override string[] Items => new[] { "Ore", "Timber", "Fishing", "Crop" };
    }
    public sealed class MilitaryRoutePanel : DevRouteWindowPanel
    {
        protected override string Xml => "dlgMilitaryDevRoute";
        protected override string[] Items => new[] { "Artillery", "ArtiExpert", "FlagShip", "GunShip", "MerchantShip", "YachtShip", "Navy", "ShipHorn", "ShipHook", "ShipSymbol", "ShipArmor" };
    }

    // ---- pet shortcut bar -----------------------------------------------------------------------------------------------

    /// <summary>
    /// dlgPetShortcut (scPetShow on the pet's object id / scPetHide): the pet's Photo, HP bar, dictate, AutoSkillLock and
    /// AutoSkillList (4 auto slots); scSkillUpdate sets the slots, scSkillSet 1 confirms a change. Right-click an auto slot
    /// sends "csRemoveAutoSkill n"; btnPetAttack / btnPetDefend / btnPetFollow send PetCmd, the photo opens dlgPet.
    /// </summary>
    public sealed class PetBarPanel : UiPanel, IFeedPanel
    {
        int _pet;
        string[] _slots = { "", "", "", "" };
        Image _hp, _photo;

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgPetShortcut", "dlgPetShortCut");
            if (w == null) return null;
            // the 0.70 bar sits right-aligned over the shortcut bar (capture 30-petbar: x 612..856, y 645..715 of 1024x768)
            var prt = (RectTransform)w.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(1f, 0f);
            prt.anchoredPosition = new Vector2(-168f, 53f);
            var bar = w.Find("ProgressBarPetHP");
            if (bar != null)
            {
                // 0.70's own strip, 50 x 4 at offset 2,2 of the control: inside the gold rim of the frame's upper slot
                var strip = VcoUi.Sprites.Draw("petShorcut_HPValue");
                _hp = UiKit.Image(bar, "fill", 2, 2, 50, 4, strip, strip != null ? Color.white : new Color(0.7f, 0f, 0.1f));
                _hp.type = Image.Type.Filled; _hp.fillMethod = Image.FillMethod.Horizontal;
            }
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                var back = w.Find("AutoUseBack" + i);
                if (back == null) continue;
                var s = UiKit.Slot(back, 0, 0, Mathf.Min(back.rect.width, back.rect.height), false, "auto" + i);
                s.RightClick = _ => Feeds.Send("csRemoveAutoSkill " + slot);
            }
            // the orders (PetCmd [Suspend.ini]); the photo opens the pet window (dlgPet)
            w.On("btnPetAttack", () => Feeds.Send("PetCmd Pet_Attack"));
            w.On("btnPetDefend", () => Feeds.Send("PetCmd Pet_Defend"));
            w.On("btnPetFollow", () => Feeds.Send("PetCmd Pet_Follow"));
            var photoBox = w.Find("imgPetPhoto");
            if (photoBox != null)
            {
                // the frame's opening is x 20..73, y 18..71; 0.70's layout puts the 54 x 54 picture at x 22, over the gold rim
                photoBox.anchoredPosition += new Vector2(-2f, 0f);
                if (photoBox.GetComponent<Image>() is Image own) own.enabled = false;
                _photo = UiKit.Image(photoBox, "pet", 0, 0, photoBox.rect.width, photoBox.rect.height, null);
                _photo.enabled = false;
                var open = UiKit.Button(photoBox, 0, 0, photoBox.rect.width, photoBox.rect.height, "", () => Feeds.Send("PetWindow"), "btnPetWindow");
                foreach (var g in open.GetComponentsInChildren<Graphic>()) if (g.gameObject != open.gameObject) g.enabled = false;
                if (open.targetGraphic != null) open.targetGraphic.color = new Color(0, 0, 0, 0);
            }
            w.Gameobject().AddComponent<FeedTicker>().Panel = this;
            return w;
        }

        public void ShowFor(int pet)
        {
            _pet = pet;
            Show();
            if (Window == null || Ui == null) return;
            // a pet that comes while a window is open: its bar goes under the window, not over the window's buttons
            int under = Window.transform.GetSiblingIndex();
            foreach (var p in Ui.Panels)
                if (p != this && p.IsOpen && p.Window.transform.parent == Window.transform.parent) under = Mathf.Min(under, p.Window.transform.GetSiblingIndex());
            Window.transform.SetSiblingIndex(under);
        }

        /// <summary>The first empty auto slot (0..3), else the last.</summary>
        public int FreeSlot()
        {
            for (int i = 0; i < 4; i++) if (_slots[i].Length == 0) return i;
            return 3;
        }
        public void SetSlots(string list)
        {
            var p = (list ?? "").Split(',');
            for (int i = 0; i < 4; i++) _slots[i] = i < p.Length ? p[i].Trim() : "";
            Refresh();
        }
        public void Confirm(bool ok) { if (ok) Refresh(); }

        public override void Refresh()
        {
            if (Window == null) return;
            var pet = _pet != 0 ? UiData.Client?.World.Find(_pet) : null;
            if (pet == null) return;
            string list = UiText.Get(pet.Text("AutoSkillList"));
            if (!string.IsNullOrEmpty(pet.Text("AutoSkillList"))) SetSlotsQuiet(pet.Text("AutoSkillList"));
            int photo = pet.Int("Photo");
            if (_photo != null && photo != 0) Fit(_photo, VcoUi.Sprites.PetPortrait(photo));
            if (_hp != null)
            {
                float max = pet.Int("MaxHP"), hp = pet.Int("HP");
                _hp.fillAmount = max > 0 ? Mathf.Clamp01(hp / max) : pet.Int("RatioHP", 100) / 100f;
            }
            int unlocked = pet.Int("AutoSkillLock", 15);
            for (int k = 0; k < 4; k++)
            {
                var slot = Window.Find("AutoUseBack" + k)?.Find("auto" + k)?.GetComponent<ItemSlot>();
                if (slot == null) continue;
                if (_slots[k].Length > 0) slot.Set(PetPanel.SkillArt(_slots[k]), 0, null, UiText.Skill(_slots[k]) + TipText.Hint("Right-click: remove"));
                else slot.Clear();
                Window.SetInteractable("btnAutoSkill" + k, (unlocked & (1 << k)) != 0);
            }
            int dictate = pet.Int("dictate");
            Window.SetInteractable("btnPetAttack", !UiData.AtSea && dictate != 1);
            Window.SetInteractable("btnPetDefend", !UiData.AtSea && dictate != 2);
            Window.SetInteractable("btnPetFollow", !UiData.AtSea && dictate != 0);
        }

        /// <summary>The picture in its own proportions and size in the middle of the box: never enlarged, only made smaller to fit.</summary>
        static void Fit(Image picture, Sprite sprite)
        {
            picture.enabled = sprite != null;
            if (sprite == null || picture.sprite == sprite) return;
            picture.sprite = sprite;
            var box = ((RectTransform)picture.transform.parent).rect.size;
            var size = sprite.rect.size;
            size *= Mathf.Min(1f, box.x / size.x, box.y / size.y);
            var rt = picture.rectTransform;
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2((box.x - size.x) / 2f, (size.y - box.y) / 2f);
        }

        void SetSlotsQuiet(string list)
        {
            var p = list.Split(',');
            for (int i = 0; i < 4; i++) _slots[i] = i < p.Length ? p[i].Trim() : "";
        }
    }

    // ---- fleets ---------------------------------------------------------------------------------------------------------

    /// <summary>dlgMarineList (verb ShowFleetList): table 16 fleets; selecting one fills glory / fund / captains / bulletin, OK
    /// sends "JoinFleet &lt;fleet&gt;" when it recruits and has room.</summary>
    public sealed class FleetListPanel : UiPanel, IFeedPanel
    {
        RectTransform _rows;
        TextRow _sel;

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgMarineList");
            Feeds.Centre(w);
            if (w == null) return null;
            _rows = Client070Dialogs.ListOver(w, "tgMarineList", out _);
            w.On("btnOK", () =>
            {
                if (_sel == null) return;
                if (_sel.Cell(1) != "1") { Ui.Panel<MessageBoxPanel>().Info("This fleet is not recruiting."); return; }
                if (_sel.Cell(2) == _sel.Cell(3)) { Ui.Panel<MessageBoxPanel>().Info("This fleet is full."); return; }
                Feeds.Send("JoinFleet " + _sel.Key);
                Hide();
            });
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_rows);
            var rows = Feeds.Rows(16);
            if (rows.Count == 0) UiKit.Row(_rows, "No fleets.", null, UiStyle.TextDim, 12);
            foreach (var r in rows)
            {
                var row = r;
                Feeds.CellsRow(_rows, new[] { Feeds.Text(r.Key), r.Cell(2) + "/" + r.Cell(3), r.Cell(1) == "1" ? "No" : "Yes" }, new[] { 150f, 60f }, () => Select(row), row == _sel ? UiStyle.Gold : (Color?)null);
            }
        }

        void Select(TextRow r)
        {
            _sel = r;
            Window.SetText("inGlory", r.Cell(4));
            Window.SetText("inMoney", r.Cell(5));
            Window.SetText("inAdmiral", Feeds.Text(r.Cell(6)));
            Window.SetText("inSemiAdmiral", Feeds.Text(r.Cell(7)));
            Window.SetText("editPublic", Feeds.Text(r.Cell(8)));
            Refresh();
        }
    }

    /// <summary>
    /// The captain fleet pages (DlgConsortia fleet tabs in the original): FleetInfo "captain,vice,fund,glory,members,max",
    /// Bulletin, members from table 11 (name, position, job 0/1/2, online), FleetMemberInfo, applicants from table 12 (key
    /// column 7). Affairs buttons send AskFleetOpen / Quit / Dismiss / Kick / Instate / Join with the fleet name.
    /// </summary>
    public sealed class FleetGroupPanel : UiPanel, IFeedPanel
    {
        Text _info, _bulletin, _member;
        RectTransform _members, _applicants;
        string _selected;
        bool _offline;

        string Fleet => UiData.Self?.Text("FleetName") ?? "";

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("fleetGroup", "Fleet", 420, 420, 300, 120);
            _info = UiKit.Label(w.transform, 14, 32, 392, 52, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "info", true);
            UiKit.Label(w.transform, 14, 86, 120, 16, "Bulletin", 12, UiStyle.Gold);
            _bulletin = UiKit.Label(w.transform, 14, 102, 392, 34, "", 12, UiStyle.Text, TextAnchor.UpperLeft, "bulletin", true);
            UiKit.Label(w.transform, 14, 140, 200, 16, "Members", 12, UiStyle.Gold);
            _members = UiKit.ScrollList(w.transform, 14, 158, 250, 150, out _, "members", true);
            UiKit.Label(w.transform, 272, 140, 140, 16, "Applicants", 12, UiStyle.Gold);
            _applicants = UiKit.ScrollList(w.transform, 272, 158, 134, 150, out _, "applicants", true);
            _member = UiKit.Label(w.transform, 14, 312, 392, 34, "", 11, UiStyle.TextDim, TextAnchor.UpperLeft, "member", true);
            float y = 352;
            UiKit.Button(w.transform, 14, y, 74, 22, "Recruit", () => Feeds.Send("AskFleetOpen " + Fleet), "btnOpen");
            UiKit.Button(w.transform, 92, y, 74, 22, "Vice", () => { if (_selected != null) Feeds.Send("AskFleetInstate " + Fleet + " " + _selected + " 1"); }, "btnVice");
            UiKit.Button(w.transform, 170, y, 74, 22, "Kick", () => { if (_selected != null) Feeds.Send("AskFleetKick " + Fleet + " " + _selected); }, "btnKick");
            UiKit.Button(w.transform, 248, y, 74, 22, "Quit", () => Ui.Panel<MessageBoxPanel>().Ask("Leave the fleet?", () => Feeds.Send("AskFleetQuit " + Fleet)), "btnQuit");
            UiKit.Button(w.transform, 326, y, 80, 22, "Dismiss", () => Ui.Panel<MessageBoxPanel>().Ask("Dismiss the fleet?", () => Feeds.Send("AskFleetDismiss " + Fleet)), "btnDismiss");
            UiKit.Button(w.transform, 14, y + 28, 120, 22, "Show offline", () => { _offline = !_offline; Refresh(); }, "btnOffline");
            UiKit.Button(w.transform, 140, y + 28, 120, 22, "Fleet list", () => Feeds.Send("AskFleetState"), "btnList");
            return w;
        }

        protected override void OnShow()
        {
            string f = Fleet;
            if (f.Length == 0) return;
            Feeds.Send("AskFleetInfo " + f);
            Feeds.Send("AskFleetQueryBulletin " + f + " " + (UiData.Self?.Name ?? ""));
            Feeds.Send("AskFleetMemberList " + f);
            Feeds.Send("AskFleetApplyerList " + f);
        }

        public void SetInfo(string rest)
        {
            var p = (rest ?? "").Split(',');
            string P(int i) => i < p.Length ? Feeds.Text(p[i]) : "";
            if (Window == null || !IsOpen) Show();
            _info.text = "<color=" + UiTooltip.Yellow + ">" + Fleet + "</color>   Captain: " + P(0) + "   Vice: " + P(1) + "\nFund: " + P(2) + "   Glory: " + P(3) + "   Members: " + P(4) + "/" + P(5)
                + "\nRecruiting: " + (Feeds.SelfInt("FleetOpen") != 0 ? "yes" : "no");
        }

        public void SetBulletin(string text) { if (_bulletin != null) _bulletin.text = Feeds.Text(text); }

        public void SetMemberInfo(string rest)
        {
            var p = (rest ?? "").Split(',');
            string P(int i) => i < p.Length ? Feeds.Text(p[i]) : "";
            if (_member != null) _member.text = P(6) + ": profession " + P(0) + ", level " + P(1) + ", " + UiText.Get(P(2)) + ", " + P(3) + ", total skill " + P(4);
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_members);
            string[] jobs = { "Member", "Vice captain", "Captain" };
            foreach (var r in Feeds.Rows(11))
            {
                if (r.Cell(3) == "0" && !_offline) continue;
                string name = r.Key;
                int job = r.IntCell(2);
                Feeds.CellsRow(_members, new[] { Feeds.Text(name), job >= 0 && job < 3 ? jobs[job] : r.Cell(1), r.Cell(3) == "1" ? "online" : "offline" }, new[] { 100f, 80f },
                    () => { _selected = name; Feeds.Send("AskFleetMemberInfo " + Fleet + " " + name); }, name == _selected ? UiStyle.Gold : (Color?)null, 11);
            }
            UiKit.Clear(_applicants);
            foreach (var r in Feeds.Rows(12))
            {
                string name = r.Cell(7);
                UiKit.Row(_applicants, Feeds.Text(name) + "  " + Core.Loc.Tr("[admit]"), () => Feeds.Send("AskFleetJoin " + Fleet + " " + name + " 1"), UiStyle.Text, 11);
                UiKit.Row(_applicants, "      " + Core.Loc.Tr("[refuse]"), () => Feeds.Send("AskFleetJoin " + Fleet + " " + name + " 0"), UiStyle.TextDim, 11);
            }
        }
    }

    // ---- auction house --------------------------------------------------------------------------------------------------

    /// <summary>
    /// dlgLeaveExchange: own lots (table 41 + view 41 icons by Index), search results (table 40 + view 39), the consigned
    /// item (view 40 slot 1, filled by "Select 40 0 1" after picking a bag item), POSTSELL_PAYTYPE 3 silver / 4 points,
    /// PsSearchPage. Words: AskPostSellOpen / PageSell / PageSearch / Close, AskPostSellSell payType price 24|48 [pwd],
    /// AskPostSellModify Index, AskPostSellUnSell Index, AskPostSellBuy Index n, AskPostSellSearch 0 name /
    /// 1 quality from to name, AskPostSellPrev / Next with the same criteria.
    /// </summary>
    public sealed partial class AuctionPanel : UiPanel, IFeedPanel
    {
        int _payType = 3, _hours = 24, _quality;
        bool _sell = true;
        int _selSell, _selBuy;
        ItemSlot _consign;
        readonly List<ItemSlot> _sellIcons = new List<ItemSlot>(), _buyIcons = new List<ItemSlot>();

        public void SetPayType(int t) { _payType = t; if (!IsOpen) Show(); else Refresh(); }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            if (_wood) return BuildTimber();
            var w = Feeds.Open("dlgLeaveExchange");
            if (w == null) return null;
            w.On("radioSell", () => { _sell = true; Feeds.Send("AskPostSellPageSell"); Refresh(); });
            w.On("radioBuy", () => { _sell = false; Feeds.Send("AskPostSellPageSearch"); Refresh(); });
            w.On("radioOneDay", () => _hours = 24);
            w.On("radioTwoDay", () => _hours = 48);
            for (int q = 0; q < 5; q++) { int k = q; w.On("radioQuality" + q, () => _quality = k); }
            var bk = w.Find("bkCurSellGoods");
            if (bk != null)
            {
                _consign = UiKit.Slot(bk, 0, 0, Mathf.Min(bk.rect.width, bk.rect.height), false, "consign");
                _consign.View = 40; _consign.Index = 1;
                // the sale slot only shows the article (it stays in the bag until sold): never picked up from here
                _consign.Draggable = false;
                // A bag article dropped (sticky: clicked) on the sale slot. "AskPostSellPut view index" names the bag cell
                // itself; the old ClickItem + "Select 40 0 1" pair toggled the server's hand, so a hand already set by an
                // earlier click cleared it and the slot stayed empty (rc10: "I can't sell").
                _consign.Dropped = (target, source) =>
                {
                    if (!source.HasItem) return;
                    Feeds.Send("AskPostSellPut " + source.View + " " + source.Index);
                };
                _consign.RightClick = s => { if (s.HasItem) Feeds.Send("Select 40 0 1"); };
            }
            for (int i = 0; i < 10; i++)
            {
                int k = i;
                var pic = w.Find("imgBKSellTGPic" + i);
                if (pic != null)
                {
                    var s = UiKit.Slot(pic, 0, 0, Mathf.Min(pic.rect.width, pic.rect.height), false, "lot" + i);
                    s.Index = i + 1; s.Draggable = false;
                    _sellIcons.Add(s);
                    s.LeftClick = _ => SelectSell(k + 1);
                    s.RightClick = _ => Unsell(k + 1);
                }
                // The row pictures and labels are C3DImageBox / C3DLabel, not buttons: w.On never fired for them and no row
                // could be chosen (rc10). A transparent hit area over each row picture selects it.
                foreach (string n in new[] { "imgBKSellTGName" + i, "imgBKSellTGPrice" + i, "imgBKSellTGTimeLeft" + i, "imgBKSellTGEncrpt" + i })
                    Interact.Hit(w.Find(n), () => SelectSell(k + 1));
            }
            for (int i = 0; i < 7; i++)
            {
                int k = i;
                var pic = w.Find("imgBKBuyTGPic" + i);
                if (pic != null)
                {
                    var s = UiKit.Slot(pic, 0, 0, Mathf.Min(pic.rect.width, pic.rect.height), false, "res" + i);
                    s.Index = i + 1; s.Draggable = false;
                    _buyIcons.Add(s);
                    s.LeftClick = _ => SelectBuy(k + 1);
                    s.DoubleClick = _ => { SelectBuy(k + 1); Buy(); };
                }
                foreach (string n in new[] { "imgBKBuyTGName" + i, "imgBKBuyTGPrice" + i, "imgBKBuyTGAmountLeft" + i, "imgBKBuyTGConsigner" + i, "imgBKBuyTGEncrpt" + i })
                    Interact.Hit(w.Find(n), () => SelectBuy(k + 1), () => { SelectBuy(k + 1); Buy(); });
            }
            w.On("btnLeaveSell", Offer);
            w.On("btnChangePrice", ChangePrice);
            w.On("btnLeaveBuy", Buy);
            w.On("btnBuySearch", () => { _selBuy = 0; Feeds.Send("AskPostSellSearch " + Criteria()); });
            w.On("btnPrePage", () => { _selBuy = 0; Feeds.Send("AskPostSellPrev " + Criteria()); });
            w.On("btnNextPage", () => { _selBuy = 0; Feeds.Send("AskPostSellNext " + Criteria()); });
            return w;
        }

        void Offer()
        {
                var w = Window;
                if (_consign != null && !_consign.HasItem)
                {
                    Ui.Panel<MessageBoxPanel>().Info("Put an article into the sale slot first: pick it up in your bag and click the slot.");
                    return;
                }
                string price = Feeds.Input(w, _payType == 4 ? "inputPoint" : "inputMoney").Trim().Replace(",", "").Replace(".", "").Replace(" ", "");
                string pwd = Feeds.Input(w, "inputPwd").Trim();
                if (price.Length == 0) { Ui.Panel<MessageBoxPanel>().Info("Enter a price in silver coins."); return; }
                if (!long.TryParse(price, NumberStyles.None, CultureInfo.InvariantCulture, out long silver) || silver <= 0)
                {
                    Ui.Panel<MessageBoxPanel>().Info("Enter the price as a whole number of silver coins.");
                    return;
                }
                if (pwd.IndexOf(' ') >= 0) { Ui.Panel<MessageBoxPanel>().Info("The password cannot contain spaces."); return; }
                Feeds.Send("AskPostSellSell " + _payType + " " + silver.ToString(CultureInfo.InvariantCulture) + " " + _hours + (pwd.Length > 0 ? " " + pwd : ""));
        }

        void ChangePrice()
        {
                if (_selSell <= 0 || Find(41, _selSell) == null) { Ui.Panel<MessageBoxPanel>().Info("Choose one of your lots in the list first."); return; }
                Feeds.Send("AskPostSellModify " + _selSell);
        }

        void SelectSell(int index)
        {
            _selSell = Find(41, index) != null ? index : 0;
            Refresh();
        }

        void SelectBuy(int index)
        {
            _selBuy = Find(40, index) != null ? index : 0;
            Refresh();
        }

        void Buy()
        {
            var w = Window;
            if (w == null) return;
            var row = _selBuy > 0 ? Find(40, _selBuy) : null;
            if (row == null) { Ui.Panel<MessageBoxPanel>().Info("Choose a lot in the list first (click its name or picture)."); return; }
            string pwd = row.Cell(5).Trim();
            if (pwd.Length > 0 && pwd != Feeds.Input(w, "inputBuyPwd").Trim())
            {
                Ui.Panel<MessageBoxPanel>().Info(Feeds.Input(w, "inputBuyPwd").Trim().Length == 0 ? "This lot is locked: type its password first." : "Wrong password.");
                return;
            }
            string amount = Feeds.Input(w, "inputBuyAmount").Trim();
            int n = int.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out int typed) && typed > 0 ? typed : 1;
            Feeds.Send("AskPostSellBuy " + _selBuy + " " + n);
        }

        bool _advanced;
        string Criteria()
        {
            string name = Feeds.Input(Window, "inputNameSearch").Trim().Replace(' ', '\u0003');
            if (!_advanced) return "0 " + name;
            string from = Feeds.Input(Window, "inputLevelFrom").Trim(), to = Feeds.Input(Window, "inputLevelEnd").Trim();
            return "1 " + _quality + " " + (from.Length > 0 ? from : "0") + " " + (to.Length > 0 ? to : "0") + " " + name;
        }

        /// <summary>However the window closes (its X, Esc, another window in its place): the server lets go of the article in
        /// the sale slot, which else could not be moved in the bag any more (UI-06).</summary>
        protected override void OnHide() => Feeds.Send("AskPostSellClose");

        void Unsell(int index) => Ui.Panel<MessageBoxPanel>().Ask("Take this item back from the auction house?", () => Feeds.Send("AskPostSellUnSell " + index));

        protected override void OnShow()
        {
            if (_wood) TieToDialogueNpc();
            ShowBag();
            Feeds.Send("AskPostSellOpen");
            Feeds.Send("AskPostSellPageSell");
            if (Window != null && Window.Find("ckAdvanceSearch") != null) Window.On("ckAdvanceSearch", () => _advanced = !_advanced);
        }

        static TextRow Find(int table, int index)
        {
            foreach (var r in Feeds.Rows(table)) if (r.IntCell(0) == index) return r;
            return null;
        }

        static Dictionary<string, object> ItemAt(int view, int index)
        {
            foreach (var kv in UiData.Items(view)) if (UiText.Int(kv.Value, "Index", kv.Key) == index) return kv.Value;
            return null;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            if (_wood) { RefreshTimber(); return; }
            Window.SetVisible("wndLeaveSell", _sell);
            Window.SetVisible("wndLeaveBuy", !_sell);
            Window.SetInteractable("inputMoney", _payType != 4);
            Window.SetInteractable("inputPoint", _payType == 4);
            int page = Feeds.SelfInt("PsSearchPage");
            Window.SetText("lblCurPage", page > 0 ? page.ToString(CultureInfo.InvariantCulture) : "");
            var held = UiData.Item(40, 1) ?? ItemAt(40, 1);
            if (_consign != null)
            {
                if (held != null) _consign.Set(UiData.ItemIcon(held), UiText.Int(held, "Amount", 1), held, UiText.ItemTooltip(held) + TipText.Hint("Right-click: take it out of the sale slot"));
                else { _consign.Clear(); _consign.Tooltip = "Sale slot: pick an article up in your bag and click here,\nthen enter a price and press Sell."; }
            }            for (int i = 0; i < 10; i++)
            {
                var r = Find(41, i + 1);
                Color c = _selSell == i + 1 ? UiStyle.Gold : UiStyle.Text;
                Window.SetText("lblSellName" + i, r != null ? Feeds.Text(r.Cell(1)) : "");
                Window.SetText("lblSellPrice" + i, r != null ? r.Cell(3) : "");
                Window.SetText("lblSellTimeLeft" + i, r != null ? Feeds.Text(r.Cell(4)) : "");
                Window.SetVisible("imgSellEncrypt" + i, r != null && r.Cell(5).Trim().Length > 0);
                var lbl = Window.Find("lblSellName" + i)?.GetComponentInChildren<Text>();
                if (lbl != null) lbl.color = c;
                if (i < _sellIcons.Count) { var it = ItemAt(41, i + 1); if (it != null) _sellIcons[i].Set(UiData.ItemIcon(it), UiText.Int(it, "Amount", 1), it, UiText.ItemTooltip(it) + TipText.Hint("Right-click: take back")); else _sellIcons[i].Clear(); }
            }
            for (int i = 0; i < 7; i++)
            {
                var r = Find(40, i + 1);
                Window.SetText("lblBuyName" + i, r != null ? Feeds.Text(r.Cell(1)) : "");
                Window.SetText("lblBuyPrice" + i, r != null ? r.Cell(3) : "");
                Window.SetText("lblBuyAmountLeft" + i, r != null ? r.Cell(4) : "");
                Window.SetText("lblBuyConsigner" + i, r != null ? Feeds.Text(r.Cell(6)) : "");
                Window.SetVisible("imgBuyEncrypt" + i, r != null && r.Cell(5).Trim().Length > 0);
                var lbl = Window.Find("lblBuyName" + i)?.GetComponentInChildren<Text>();
                if (lbl != null) lbl.color = _selBuy == i + 1 ? UiStyle.Gold : UiStyle.Text;
                if (i < _buyIcons.Count) { var it = ItemAt(39, i + 1); if (it != null) _buyIcons[i].Set(UiData.ItemIcon(it), UiText.Int(it, "Amount", 1), it, UiText.ItemTooltip(it)); else _buyIcons[i].Clear(); }
            }
        }
    }

    // ---- arena query windows --------------------------------------------------------------------------------------------

    /// <summary>dlgBattleQuery (scOpenMatchHistry type): table 31+type (name, win, loss, KO, wins); a player row sends
    /// "scQueryMatchPlayerHonor type name" -> side list tables 35-38, team labels table 43; a side row sends
    /// "csQueryMatchLay type col0 player" (the bracket window answers).</summary>
    public sealed class BattleQueryPanel : UiPanel, IFeedPanel
    {
        int _type;
        string _player = "";
        RectTransform _main, _alone, _team;

        public void Open(int type) { _type = Mathf.Clamp(type, 0, 3); Show(); }

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgBattleQuery");
            Feeds.Centre(w);
            if (w == null) return null;
            _main = Client070Dialogs.ListOver(w, "BattleQuery", out _);
            _alone = Client070Dialogs.ListOver(w, "AloneBattleQuery", out _);
            _team = Client070Dialogs.ListOver(w, "TeamBattleQuery", out _);
            w.On("btnPageUp", () => Feeds.Send("csMatchHistryPrevPage " + _type + " "));
            w.On("btnPageDown", () => Feeds.Send("csMatchHistryNextPage " + _type + " "));
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            bool team = _type >= 2;
            Window.SetVisible("PrivateBattle", !team);
            Window.SetVisible("TeamBattle", team);
            UiKit.Clear(_main);
            foreach (var r in Feeds.Rows(31 + _type))
            {
                string name = r.Key;
                Feeds.CellsRow(_main, new[] { Feeds.Text(name), r.Cell(1), r.Cell(2), r.Cell(3), r.Cell(4) }, new[] { 110f, 40f, 40f, 40f },
                    () => { _player = name; Feeds.Send("scQueryMatchPlayerHonor " + _type + " " + name); }, name == _player ? UiStyle.Gold : (Color?)null, 11);
            }
            var side = team ? _team : _alone;
            UiKit.Clear(side);
            foreach (var r in Feeds.Rows(team ? 35 + _type : 35 + _type))
            {
                string id = r.Key;
                UiKit.Row(side, Feeds.Text(r.Key) + " " + Feeds.Text(r.Cell(1)), () => Feeds.Send("csQueryMatchLay " + _type + " " + id + " " + _player), UiStyle.Text, 11);
            }
            var labels = Feeds.Rows(43);
            Window.SetText("Captain", labels.Count > 0 ? Feeds.Text(labels[0].Key) : "");
            for (int i = 0; i < 4; i++) Window.SetText("Member" + i, i + 1 < labels.Count ? Feeds.Text(labels[i + 1].Key) : "");
        }
    }

    /// <summary>dlgHeroQuery (scOpenMatchTop type; opened by the client with "ASkTable39"): table 39 (time, winner); a row
    /// sends "csQueryMatchLay type time winner".</summary>
    public sealed class HeroQueryPanel : UiPanel, IFeedPanel
    {
        int _type;
        RectTransform _rows;
        public void Open(int type) { _type = Mathf.Clamp(type, 0, 3); Show(); }
        public void Ask() => Feeds.Send("ASkTable39");

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgHeroQuery");
            Feeds.Centre(w);
            if (w == null) return null;
            _rows = Client070Dialogs.ListOver(w, "HeroQuery", out _);
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_rows);
            var rows = Feeds.Rows(39);
            if (rows.Count == 0) UiKit.Row(_rows, "No champions yet.", null, UiStyle.TextDim, 12);
            foreach (var r in rows)
            {
                string time = r.Key, winner = r.Cell(1);
                Feeds.CellsRow(_rows, new[] { Feeds.Text(time), Feeds.Text(winner) }, new[] { 160f }, () => Feeds.Send("csQueryMatchLay " + _type + " " + time + " " + winner), null, 12);
            }
        }
    }

    /// <summary>dlgConfrontQuery (scOpenMatchLay t x ownName + scMatchLayUnit N\bA\bscoreA\bB\bscoreB): bracket buttons
    /// btnGroup(2N-1)/(2N) and scores btnImage; N=0 champion / runner-up (btnGroup0, btnForth0/1), N=16 3rd / 4th.</summary>
    public sealed class ConfrontPanel : UiPanel
    {
        string _own = "";
        public void Open(int t, string own) { _own = own ?? ""; Show(); Clear(); }

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgConfrontQuery");
            Feeds.Centre(w);
            return w;
        }

        void Clear()
        {
            if (Window == null) return;
            for (int i = 0; i <= 30; i++) { Window.SetText("btnGroup" + i, ""); Window.SetText("btnImage" + i, ""); }
            for (int i = 0; i < 4; i++) Window.SetText("btnForth" + i, "");
        }

        void Name(string control, string name, string score)
        {
            if (Window == null) return;
            Window.SetText(control, Feeds.Text(name));
            var t = Window.Find(control)?.GetComponentInChildren<Text>();
            if (t != null) t.color = name == _own ? Color.red : string.IsNullOrWhiteSpace(score) ? Color.green : Color.yellow;
        }

        public void Unit(string[] f)
        {
            if (!IsOpen) Show();
            if (f.Length < 2 || !int.TryParse(f[0].Trim(), out int n)) return;
            string F(int i) => i < f.Length ? f[i] : "";
            if (n == 0) { Name("btnGroup0", F(1), "x"); Window.SetText("btnForth0", Feeds.Text(F(1))); Window.SetText("btnForth1", Feeds.Text(F(3))); return; }
            if (n == 16) { Window.SetText("btnForth2", Feeds.Text(F(1))); Window.SetText("btnForth3", Feeds.Text(F(3))); return; }
            Name("btnGroup" + (2 * n - 1), F(1), F(2));
            Name("btnGroup" + (2 * n), F(3), F(4));
            Window.SetText("btnImage" + (2 * n - 1), F(2).Trim());
            Window.SetText("btnImage" + (2 * n), F(4).Trim());
        }
    }

    /// <summary>dlgMatchActorQuery (scOpenMatchPlayers type): table 25+type (name, fighting ability, win, loss, team).</summary>
    public sealed class MatchActorPanel : UiPanel, IFeedPanel
    {
        public int Type;
        RectTransform _rows;
        public void Open(int type) { Type = type; Show(); }

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgMatchActorQuery");
            Feeds.Centre(w);
            if (w == null) return null;
            _rows = Client070Dialogs.ListOver(w, "MatchActorQuery", out _);
            w.On("btnPageUp", () => Feeds.Send("csMatchPlayersPrevPage " + Type));
            w.On("btnPageDown", () => Feeds.Send("csMatchPlayersNextPage " + Type));
            return w;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_rows);
            foreach (var r in Feeds.Rows(25 + Mathf.Clamp(Type, 0, 3)))
                Feeds.CellsRow(_rows, new[] { Feeds.Text(r.Key), r.Cell(1), r.Cell(2), r.Cell(3), r.IntCell(4) == 0 ? "---" : r.Cell(4) }, new[] { 120f, 70f, 40f, 40f }, null, null, 11);
        }
    }

    /// <summary>dlgAppointCaptian (scOpenMatchLeaderWnd / scMatchLeader row team [leader] / scSetMatchLeader 0|1): four team
    /// rows, leaders picked from table 1 (guild members); OK sends "csSetMatchLeader team leader" (or old leader new).</summary>
    public sealed class AppointCaptainPanel : UiPanel
    {
        readonly string[] _team = new string[4], _leader = new string[4], _stored = new string[4];
        int _pending = -1;

        public void Open() { for (int i = 0; i < 4; i++) { _team[i] = _leader[i] = _stored[i] = ""; } Show(); Refresh(); }

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgAppointCaptian", "dlgAppointCaptain");
            Feeds.Centre(w);
            if (w == null) return null;
            for (int i = 0; i < 4; i++)
            {
                int row = i;
                var combo = w.Find("ComboBox" + i);
                if (combo != null)
                {
                    var hit = UiKit.Image(combo, "pick", 0, 0, combo.rect.width, combo.rect.height, UiStyle.White, new Color(0, 0, 0, 0.01f), true);
                    hit.gameObject.AddComponent<Button>().onClick.AddListener(() => Cycle(row));
                }
                w.On("btnOk" + i, () =>
                {
                    string team = Feeds.Input(w, "InputBox" + row).Trim().Replace(' ', '\u0003');
                    if (team.Length == 0 || string.IsNullOrEmpty(_leader[row])) return;
                    _pending = row;
                    Feeds.Send(!string.IsNullOrEmpty(_stored[row]) && _stored[row] != team ? "csSetMatchLeader " + _stored[row] + " " + _leader[row] + " " + team : "csSetMatchLeader " + team + " " + _leader[row]);
                });
            }
            return w;
        }

        void Cycle(int row)
        {
            var names = new List<string>();
            foreach (var r in Feeds.Rows(1)) names.Add(r.Key);
            if (names.Count == 0) return;
            int i = names.IndexOf(_leader[row] ?? "");
            _leader[row] = names[(i + 1) % names.Count];
            Refresh();
        }

        public void SetRow(int row, string team, string leader)
        {
            if (row < 0 || row > 3) return;
            if (!IsOpen) Show();
            _team[row] = _stored[row] = team ?? "";
            _leader[row] = leader ?? "";
            Window.SetText("InputBox" + row, Feeds.Text(team));
            Window.SetInteractable("btnOk" + row, string.IsNullOrEmpty(leader));
            Refresh();
        }

        public void Result(bool ok)
        {
            if (_pending >= 0 && Window != null) Window.SetInteractable("btnOk" + _pending, !ok);
            Ui.Panel<MessageBoxPanel>().Info(ok ? "The team leader has been appointed." : "The team leader could not be appointed.");
            _pending = -1;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            for (int i = 0; i < 4; i++)
            {
                var combo = Window.Find("ComboBox" + i);
                if (combo == null) continue;
                var t = combo.Find("pick")?.GetComponentInChildren<Text>() ?? UiKit.Label(combo.Find("pick"), 4, 2, combo.rect.width - 8, combo.rect.height - 4, "", 12, Color.white, TextAnchor.MiddleLeft, "value");
                t.text = Feeds.Text(_leader[i]);
            }
        }
    }

    // ---- rankings -------------------------------------------------------------------------------------------------------

    /// <summary>dlgCelebrityList: the nine ranking buttons send AskConsList, AskLandList ... (RE 0x10113f50).</summary>
    public sealed class CelebrityListPanel : UiPanel
    {
        public static readonly string[,] Buttons =
        {
            { "btnConsortiaKing", "AskConsList", "Guild ranking" }, { "btnLandKing", "AskLandList", "Land warriors" }, { "btnSeaKing", "AskSeaList", "Sea captains" },
            { "btnRichKing", "AskRichList", "Richest" }, { "btnDetectKing", "AskTreasureList", "Treasure hunters" }, { "btnFishKing", "AskFishingList", "Fishermen" },
            { "btnLucyDay", "AskLuckDayList", "Lucky of the day" }, { "btnLuckWeek", "AskLuckWeekList", "Lucky of the week" }, { "btnLuckMonth", "AskLuckMonthList", "Lucky of the month" },
        };

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgCelebrityList");
            Feeds.Centre(w);
            if (w == null) return null;
            for (int i = 0; i < Buttons.GetLength(0); i++)
            {
                string word = Buttons[i, 1];
                w.On(Buttons[i, 0], () => Feeds.Send(word));
                var b = w.Find(Buttons[i, 0]);
                if (b != null) UiTooltip.Attach(b, "<color=" + UiTooltip.Yellow + ">" + Buttons[i, 2] + "</color>");
            }
            return w;
        }
    }

    /// <summary>dlgCelebrities (reply "_AskXxxList"): client table Top10List (rank, name, low, high: value = high x 0x7FFFFFFF
    /// + low); rank 0 = the player's own row.</summary>
    public sealed class CelebritiesPanel : UiPanel, IFeedPanel
    {
        string _word = "";
        RectTransform _rows;

        public void Open(string word) { _word = word; Show(); }

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgCelebrities");
            Feeds.Centre(w);
            if (w == null) return null;
            _rows = Client070Dialogs.ListOver(w, "gridCelebrities", out _);
            w.On("btnReturn", () => { Hide(); Ui.Panel<CelebrityListPanel>().Show(); });
            return w;
        }

        static long Num(object o) { try { return Convert.ToInt64(o, CultureInfo.InvariantCulture); } catch (Exception) { return 0; } }

        /// <summary>Per list: the title picture drawn on the banner (draw.ini title_* on celebrityTitleBK, at TitleBK 335,88) and
        /// the description of the left scroll (TextList CtrlT00000482-489; mapping by content [data]); the name column reads
        /// "Guild Name" (CtrlT00000043) for the guild list, else "Players' Names" (CtrlT00000473) as in the 0.70 capture.</summary>
        static readonly Dictionary<string, (string Title, string[] Texts)> Headers = new Dictionary<string, (string, string[])>
        {
            ["AskConsList"] = ("title_ConsortiaKing", new[] { "CtrlT00000482", "CtrlT000004821" }),
            ["AskLandList"] = ("title_LandKing", new[] { "CtrlT00000483" }),
            ["AskSeaList"] = ("title_SeaKing", new[] { "CtrlT00000484" }),
            ["AskRichList"] = ("title_RichKing", new[] { "CtrlT00000485" }),
            ["AskTreasureList"] = ("title_DetectKing", new[] { "CtrlT00000486", "CtrlT000004861", "CtrlT000004862", "CtrlT000004863", "CtrlT000004864", "CtrlT000004865", "CtrlT00000489" }),
            ["AskFishingList"] = ("title_FishKing", new[] { "CtrlT00000487", "CtrlT00000489" }),
            ["AskLuckDayList"] = ("title_Luck", new[] { "CtrlT00000488", "CtrlT000004881", "CtrlT00000489" }),
            ["AskLuckWeekList"] = ("title_Luck", new[] { "CtrlT00000488", "CtrlT000004882", "CtrlT00000489" }),
            ["AskLuckMonthList"] = ("title_Luck", new[] { "CtrlT00000488", "CtrlT000004883", "CtrlT00000489" }),
        };

        Image _banner, _bannerTitle;
        static readonly Dictionary<string, int> TitleRight = new Dictionary<string, int>
        {
            ["title_ConsortiaKing"] = 998, ["title_LandKing"] = 946, ["title_SeaKing"] = 934, ["title_RichKing"] = 1005,
            ["title_DetectKing"] = 945, ["title_FishKing"] = 908, ["title_Luck"] = 884,
        };

        void ShowHeader()
        {
            string word = _word.StartsWith("_", StringComparison.Ordinal) ? _word.Substring(1) : _word;
            Headers.TryGetValue(word, out var h);
            var bk = Window.Find("TitleBK");
            if (bk != null && _banner == null)
            {
                var bs = VcoUi.Sprites.Draw("celebrityTitleBK");
                _banner = UiKit.Image(bk, "banner", 0, 0, bs != null ? bs.rect.width : 423, bs != null ? bs.rect.height : 42, bs, bs != null ? Color.white : new Color(0, 0, 0, 0), false);
                _banner.type = Image.Type.Simple;
                _bannerTitle = UiKit.Image(_banner.transform, "title", 0, 0, 1, 1, null, Color.white, false);
                _bannerTitle.type = Image.Type.Simple;
            }
            if (_bannerTitle != null)
            {
                // draw.ini cuts most titles short (title_RichKing 134 px: "Wealthiest und"); the 0.70 banner shows the whole
                // line, so each strip ends at the last opaque column of its line on celebrity.tga (measured from the texture)
                var td = h.Title != null ? VcoUi.Library.Draws.Get(h.Title) : null;
                int right = h.Title != null && TitleRight.TryGetValue(h.Title, out int rr) ? rr : 0;
                var ts = td != null && td.Texture != null && right > td.Rect.Left
                    ? VcoUi.Sprites.Sub(System.IO.Path.GetFileNameWithoutExtension(td.Texture.Replace('\\', '/')), td.Rect.Left, td.Rect.Top, right, td.Rect.Bottom)
                    : null;
                if (ts == null && h.Title != null) ts = VcoUi.Sprites.Draw(h.Title);
                _bannerTitle.sprite = ts;
                _bannerTitle.color = ts != null ? Color.white : new Color(0, 0, 0, 0);
                if (ts != null)
                {
                    var rt = _bannerTitle.rectTransform;
                    var br = _banner.rectTransform.sizeDelta;
                    var size = PaintedCaptions.Size(ts);
                    rt.sizeDelta = size;
                    rt.anchoredPosition = new Vector2((br.x - size.x) / 2f, -(br.y - size.y) / 2f);
                }
            }
            var sb = new System.Text.StringBuilder();
            if (h.Texts != null)
                foreach (string key in h.Texts)
                {
                    string t = UiText.Get(key);
                    if (string.IsNullOrEmpty(t) || t == key) continue;
                    if (sb.Length > 0) sb.Append("\n\n");
                    sb.Append(Feeds.Text(t));
                }
            Window.SetText("lblDescript", sb.ToString());
            var desc = Window.Find("lblDescript")?.GetComponentInChildren<Text>(true);
            if (desc != null) { desc.color = new Color32(40, 22, 8, 255); desc.fontSize = 11; desc.horizontalOverflow = HorizontalWrapMode.Wrap; }
            string name = UiText.Get(word == "AskConsList" ? "CtrlT00000043" : "CtrlT00000473");
            Window.SetText("lblDepartment", Feeds.Text(name));
        }

        public override void Refresh()
        {
            if (Window == null) return;
            ShowHeader();
            UiKit.Clear(_rows);
            Window.SetText("lblIndexRole", ""); Window.SetText("lblNameRole", ""); Window.SetText("lblPowerRole", "");
            var t = UiData.Table("Top10List");
            if (t == null) { UiKit.Row(_rows, "No ranking.", null, UiStyle.TextDim, 12); return; }
            foreach (var row in t.Rows)
            {
                long rank = row.Length > 0 ? Num(row[0]) : 0;
                string name = row.Length > 1 ? Feeds.Text(Convert.ToString(row[1], CultureInfo.InvariantCulture)) : "";
                ulong value = (ulong)(row.Length > 2 ? Num(row[2]) : 0) + (ulong)(row.Length > 3 ? Num(row[3]) : 0) * 0x7FFFFFFFUL;
                if (rank == 0)
                {
                    Window.SetText("lblIndexRole", ""); Window.SetText("lblNameRole", name); Window.SetText("lblPowerRole", value.ToString(CultureInfo.InvariantCulture));
                    continue;
                }
                Feeds.CellsRow(_rows, new[] { rank.ToString(CultureInfo.InvariantCulture), name, value.ToString(CultureInfo.InvariantCulture) }, new[] { 130f, 130f }, null, new Color32(70, 40, 15, 255), 12);
            }
        }
    }

    // ---- one-key outfits ------------------------------------------------------------------------------------------------

    /// <summary>
    /// dlgChangeArm: client table OneKeySuit (rows = suits 0-2, cells 0-10 = ItemID of the item for equipment slot 0-10,
    /// looked up in views 4, 1, 3, 2, 5). btnFirst/Second/Third pick a suit, btnChangeSuit sends "Suit n", a bag item
    /// dropped on imageArm&lt;slot&gt; sends "SuitOne n slot ItemID", a right-click "_SuitOne n slot".
    /// </summary>
    public sealed class ChangeArmPanel : UiPanel, IFeedPanel
    {
        int _suit;
        readonly ItemSlot[] _cells = new ItemSlot[11];

        protected override VcoWindow Build()
        {
            var w = Feeds.Open("dlgChangeArm", "DlgChangeArm");
            if (w == null) return null;
            string[] tabs = { "btnFirst", "btnSecond", "btnThird" };
            for (int i = 0; i < 3; i++) { int s = i; w.On(tabs[i], () => { _suit = s; Refresh(); }); }
            w.On("btnChangeSuit", () => Feeds.Send("Suit " + _suit));
            for (int i = 0; i < 11; i++)
            {
                int slot = i;
                var img = w.Find("imageArm" + i);
                if (img == null) continue;
                var cell = UiKit.Slot(img, 0, 0, Mathf.Min(img.rect.width, img.rect.height), false, "arm" + i);
                cell.Dropped = (target, source) =>
                {
                    var item = source.Payload as Dictionary<string, object>;
                    if (item == null) return;
                    string id = UiText.Int(item, "ItemID", 0) != 0 ? UiText.Int(item, "ItemID", 0).ToString(CultureInfo.InvariantCulture) : Convert.ToString(item.TryGetValue("Name", out var n) ? n : "", CultureInfo.InvariantCulture);
                    Feeds.Send("SuitOne " + _suit + " " + slot + " " + id);
                };
                cell.RightClick = _ => Feeds.Send("_SuitOne " + _suit + " " + slot);
                _cells[i] = cell;
            }
            return w;
        }

        static Dictionary<string, object> FindItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (int view in new[] { 4, 1, 3, 2, 5 })
                foreach (var kv in UiData.Items(view))
                {
                    var it = kv.Value;
                    if (UiText.Int(it, "ItemID", -1).ToString(CultureInfo.InvariantCulture) == id) return it;
                    if (it.TryGetValue("Name", out var n) && Convert.ToString(n, CultureInfo.InvariantCulture) == id) return it;
                }
            return null;
        }

        public override void Refresh()
        {
            if (Window == null) return;
            var t = UiData.Table("OneKeySuit");
            object[] row = t != null && _suit < t.Rows.Count ? t.Rows[_suit] : null;
            for (int i = 0; i < 11; i++)
            {
                if (_cells[i] == null) continue;
                string id = row != null && i < row.Length ? Convert.ToString(row[i], CultureInfo.InvariantCulture) : "";
                var it = FindItem(id);
                if (it != null) _cells[i].Set(UiData.ItemIcon(it), 0, it, UiText.ItemTooltip(it) + TipText.Hint("Right-click: remove from the outfit"));
                else _cells[i].Clear();
            }
        }
    }

    static class VcoWindowExtensions
    {
        public static GameObject Gameobject(this VcoWindow w) => w.gameObject;
    }
}

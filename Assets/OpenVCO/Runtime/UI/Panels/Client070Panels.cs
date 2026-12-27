using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The XML dialogs the 0.70 client (2009) added (vco-server-emulator docs/client-070-diff.md "UI"): 59 new files under
    /// resource/UI/main/dlg. Windows with a client-side function are wired here (e-book, task navigation, system message
    /// history, sailor bar); the rest open as the original window (QA, <see cref="Open"/>) until the server implements the
    /// feature behind them (fleets, unions, auction, arenas, colonies, work stunts: docs/protocol.md section 12.5).
    /// </summary>
    public static class Client070Dialogs
    {
        /// <summary>Window names (dlgload.xml) of the dialogs 0.70 added, with what drives them in OpenVCO.</summary>
        public static readonly string[,] Catalogue =
        {
            { "dlgEbook", "e-book (Ctrl+E): ebooktask.ini tree + text, search" },
            { "dlgTaskNavigation", "task navigation (Ctrl+T): Tasks.ini journal by main / side / daily / special" },
            { "dlgSysHistory", "system message history (HUD button)" },
            { "dlgSailorBar", "sailor bar: online time; the games need csShowSailorBarWnd (no server side)" },
            { "dlgSelectWork", "colony work selection: SelectWork n (no server side)" },
            { "dlgSkillDevRoute", "skill development route (static)" },
            { "dlgMilitaryDevRoute", "military route (static)" },
            { "dlgTradeDevRoute", "trade route (static)" },
            { "dlgIndustryDevRoute", "industry route (static)" },
            { "dlgGatheringDevRoute", "gathering route (static)" },
            { "dlgHunterSkillRoute", "hunter route (static)" },
            { "dlgSeaRoverSkillRoute", "sea rover route (static)" },
            { "dlgRegiusArmySkillRoute", "regius army route (static)" },
            { "dlgCrossArmySkillRoute", "cross army route (static)" },
            { "dlgWeaponDealerSkillRoute", "weapon dealer route (static)" },
            { "dlgAutoRecover", "auto recover (no server side)" },
            { "dlgAutoPlay", "auto play: replaced by the Scripts list (Autopilot settings: Killing Monsters / Recovery / Pick Up)" },
            { "dlgAutoPath", "auto path: replaced by Find NPC and Auto navigate (their X / Z Move boxes; AutoPilot.SeekTo)" },
            { "dlgAutoCollect", "auto collect (no server side)" },
            { "dlgChooseColonieHafenStyle", "colony style (no server side)" },
            { "dlgChooseCityName", "colony name (no server side)" },
            { "dlgBattleQuery", "arena battle query (csQueryMatchLay, no server side)" },
            { "dlgHeroQuery", "arena hero query (no server side)" },
            { "dlgConfrontQuery", "arena confrontation (no server side)" },
            { "dlgMatchActorQuery", "arena players (no server side)" },
            { "dlgCelebrities", "celebrities (no server side)" },
            { "dlgCelebrityList", "celebrity list (no server side)" },
            { "dlgChanelManager", "chat channel manager" },
            { "dlgSpecialChat", "special chat" },
            { "dlgFindBooth", "booth finder (FindBoothPanel: FindSellItem / FindBuyItem)" },
            { "dlgPortBrowser", "port browser" },
            { "dlgTryOnRoom", "try-on room (no server side)" },
            { "dlgAppointCaptain", "fleet captain (ChangeCaptain, no server side)" },
            { "dlgWar", "war" },
            { "dlgMarineList", "marines" },
            { "dlgPetShortCut", "pet shortcuts" },
            { "dlgPrelude", "prelude" },
            { "dlgFirstEnterGame", "first entry" },
            { "dlgLoginPassword", "login password" },
            { "dlgCreatePassword", "create password" },
            { "dlgModifyPassword", "modify password (NpcPassWord_Change, no server side)" },
        };

        /// <summary>Opens any original window by name (0.70 or not) at its own place; close buttons hide it.</summary>
        public static VcoWindow Open(string name)
        {
            var w = VcoUi.Open(name);
            if (w == null) return null;
            foreach (string n in new[] { "btnClose", "btnQuit", "btnCancel", "btnExit", "BtnClose" })
                if (w.Find(n) != null) w.On(n, () => VcoUi.Close(name));
            return w;
        }

        /// <summary>A scrolling text list laid over an original list box (its own scroll bar pieces hidden).</summary>
        public static RectTransform ListOver(VcoWindow w, string control, out ScrollRect scroll, float fallbackX = 20, float fallbackY = 40, float fallbackW = 200, float fallbackH = 300)
        {
            var box = w.Find(control);
            if (box != null)
            {
                var bar = box.Find("scrollbar");
                if (bar != null) bar.gameObject.SetActive(false);
                return UiKit.ScrollList(box, 0, 0, box.rect.width, box.rect.height, out scroll, control + "-rows");
            }
            return UiKit.ScrollList(w.transform, fallbackX, fallbackY, fallbackW, fallbackH, out scroll, control + "-rows", true);
        }

        /// <summary>True when the configured install has the 0.70 dialogs.</summary>
        public static bool Available
        {
            get
            {
                try { return Rendering.VcoAssets.Instance.Locator.Find("UI/main/dlg/DlgEbook.xml") != null; }
                catch (Exception) { return false; }
            }
        }
    }

    /// <summary>
    /// The 0.70 e-book (dlgEbook, Ctrl+E): the chapter tree of dlgEbookStruct.xml (D01, D0101, ...) titled by
    /// ini/window/ebooktask.ini [Dxx] info, the page text in [EBxx] info (lost spaces restored). Left list = tree
    /// (click a chapter to open / close it), right list = the page; Go searches titles and pages, Back returns.
    /// </summary>
    public sealed class EbookPanel : UiPanel
    {
        sealed class Node { public string Id, Title; public int Depth; public List<Node> Children = new List<Node>(); public bool Open; }

        readonly List<Node> _roots = new List<Node>();
        readonly Dictionary<string, Node> _byId = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        readonly Stack<string> _history = new Stack<string>();
        RectTransform _tree, _page;
        ScrollRect _pageScroll;
        string _current;
        IniFile _ini;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgEbook");
            if (w == null) return null;
            w.On("btnClose", Hide);
            w.On("btnOk", Search);
            w.On("btnPrevious", Back);
            _tree = Client070Dialogs.ListOver(w, "mlbNodeList", out _);
            _page = Client070Dialogs.ListOver(w, "mlbDetailList", out _pageScroll);
            UiKit.Label(w.transform, 26, 64, 185, 18, "Contents", 12, UiStyle.Gold, TextAnchor.MiddleLeft, "lblContents");
            LoadTree();
            return w;
        }

        void LoadTree()
        {
            _roots.Clear();
            _byId.Clear();
            _ini = UiText.IniOf("ebooktask.ini");
            UiElement root = null;
            try { root = VcoUi.Library.Open("dlgEbookStruct"); } catch (Exception) { }
            if (root != null)
                foreach (var c in root.Children) _roots.Add(Make(c, 0));
            else if (_ini != null)
            {
                // no structure file: chapters by id length (D01, D0101, D010101)
                foreach (var s in _ini.Sections)
                {
                    if (!s.Name.StartsWith("D", StringComparison.Ordinal)) continue;
                    var n = new Node { Id = s.Name, Title = Title(s.Name), Depth = (s.Name.Length - 3) / 2 };
                    _byId[n.Id] = n;
                    string parent = s.Name.Length > 3 ? s.Name.Substring(0, s.Name.Length - 2) : null;
                    if (parent != null && _byId.TryGetValue(parent, out var p)) p.Children.Add(n); else _roots.Add(n);
                }
            }
        }

        Node Make(UiElement e, int depth)
        {
            var n = new Node { Id = e.Name, Title = Title(e.Name), Depth = depth };
            _byId[n.Id] = n;
            foreach (var c in e.Children) n.Children.Add(Make(c, depth + 1));
            return n;
        }

        string Title(string id)
        {
            string v = _ini?.Get(id, "info");
            if (string.IsNullOrEmpty(v)) return id;
            v = v.Replace('>', ' ');
            // one space between words: the file has some titles with two, or with one behind the last word
            return System.Text.RegularExpressions.Regex.Replace(UiText.Readable(v.Trim()), " +", " ").Trim();
        }

        string PageText(string id)
        {
            string key = "EB" + (id.Length > 1 ? id.Substring(1) : id);
            string v = _ini?.Get(key, "info");
            if (string.IsNullOrEmpty(v)) return null;
            string text = UiText.Readable(v.Trim());
            // Pages whose numbers disagree with the server (and the skill's own 0.70 tooltip): Revival raises with 20% of the
            // maximum HP (Suspend.ini WORK_USKILL_FH), not the "100 HP" of the 0.70 handbook page.
            if (PageFixes.TryGetValue(key, out var fix)) text = System.Text.RegularExpressions.Regex.Replace(text, fix.From, fix.To);
            return text;
        }

        static readonly Dictionary<string, (string From, string To)> PageFixes = new Dictionary<string, (string From, string To)>
        {
            { "EB040456", (@"100\s*HP", "20% of the maximum HP") },
        };

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_tree);
            foreach (var n in _roots) AddRow(n);
            if (_current == null && _roots.Count > 0) ShowPage(_roots[0].Id, false);
        }

        /// <summary>"2. Geographic Conditions": the number stays, the title in the player's language.</summary>
        static string Said(string title)
        {
            int at = 0;
            while (at < title.Length && (char.IsDigit(title[at]) || title[at] == '.' || title[at] == ' ')) at++;
            return title.Substring(0, at) + Core.Loc.Tr(title.Substring(at));
        }

        void AddRow(Node n)
        {
            string mark = n.Children.Count == 0 ? "  " : n.Open ? "- " : "+ ";
            var color = n.Id == _current ? (Color)UiStyle.Gold : n.Depth == 0 ? (Color)UiStyle.Value : (Color)UiStyle.Text;
            UiKit.Row(_tree, new string(' ', n.Depth * 3) + mark + Said(n.Title), () => Click(n), color, 12);
            if (n.Open) foreach (var c in n.Children) AddRow(c);
        }

        void Click(Node n)
        {
            if (n.Children.Count > 0) n.Open = !n.Open;
            ShowPage(n.Id, true);
            Refresh();
        }

        void ShowPage(string id, bool remember)
        {
            if (remember && _current != null && _current != id) _history.Push(_current);
            _current = id;
            UiKit.Clear(_page);
            if (!_byId.TryGetValue(id, out var n)) return;
            UiKit.Row(_page, Said(n.Title), null, UiStyle.Gold, 13);
            string text = PageText(id);
            if (text != null)
                foreach (string para in text.Split('\n')) UiKit.Row(_page, para.Length == 0 ? " " : para, null, UiStyle.Text, 12, 6);
            else
                foreach (var c in n.Children) UiKit.Row(_page, "  " + Said(c.Title), () => { var p = c; while (p != null) { p.Open = true; p = null; } n.Open = true; ShowPage(c.Id, true); Refresh(); }, UiStyle.Value, 12);
            if (_pageScroll != null) _pageScroll.verticalNormalizedPosition = 1f;
        }

        void Back()
        {
            if (_history.Count == 0) return;
            ShowPage(_history.Pop(), false);
            Refresh();
        }

        void Search()
        {
            string q = (Window.GetText("inputbox") ?? "").Trim();
            if (q.Length == 0) { Refresh(); return; }
            UiKit.Clear(_tree);
            int hits = 0;
            foreach (var n in _byId.Values)
            {
                string page = PageText(n.Id) ?? "";
                if (!OpenVCO.Formats.I18n.SearchText.Contains(n.Title, Said(n.Title), q) && page.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                    && page.Replace(" ", "").IndexOf(q.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) < 0
                    && !Array.Exists(page.Split('\n'), line => Core.Loc.Holds(line, q))) continue;
                var hit = n;
                UiKit.Row(_tree, Said(hit.Title), () => ShowPage(hit.Id, true), UiStyle.Text, 12);
                hits++;
            }
            if (hits == 0) UiKit.Row(_tree, "Nothing found for \"" + q + "\".", null, UiStyle.TextDim, 12);
        }
    }

    /// <summary>
    /// 0.70 Quest Guide (dlgTaskNavigation, Ctrl+T / the scroll above the wheel), as the original lists it [RE: UILogic_Main
    /// 0x1015c330-0x101616e0; server docs/systems-070.md "Quest Guide"]: only what the server's guide table offers - the
    /// Task_Accepted rows whose State is a guide code "D KK 00 G.." (D 1 open / 2 objective done, KK 11 Main, 12 or 0 Branch,
    /// 13 Daily, 14 Events, G the NewTask.idres group) and the task offered by "ShowNewTask 1 task group". The upper list
    /// shows each group's [NewTask-G] name (the selected one red, as linksel_color), a click opens its tasks; a task row shows
    /// its -T / -N / -B texts in the lower list. btnOk ("Accept Task", UITEXT229) accepts the offer with "NewTaskOk 1 group";
    /// opened by "ShowNewTask 0" it is UITEXT230 and sends "NewTaskOk 0 group" for the selected group. "NewTaskFlash n"
    /// blinks the HUD scroll. A new 0.70 character therefore sees only "Profession Quest" (audit 82, capture 70-v-world).
    /// "ShowNewTask" does not open the window by itself (OpenVCO choice: the 0.70 client has no auto-open of its own, the
    /// window only opens on the server's verb, and the server repeats the offer on every entry): it stores the offer and
    /// blinks the scroll until the player opens the guide.
    /// </summary>
    public sealed class TaskNavigationPanel : UiPanel, IFeedPanel
    {
        sealed class Entry { public int Task, Group, Tab; public bool Done, Offer; }
        static readonly string[] TabNames = { "Main", "Branch", "Daily", "Events" };
        static readonly Color Selected = new Color32(255, 0, 0, 255);
        static UiTextTable _texts;
        RectTransform _list, _details;
        int _tab, _selGroup, _selTask, _offerTask, _offerGroup, _mode = -1;
        readonly HashSet<int> _open = new HashSet<int>();

        /// <summary>"NewTaskFlash n" (n &gt; 0) until the guide is opened.</summary>
        public static bool Flashing { get; private set; }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgTaskNavigation");
            if (w == null) return null;
            // the 0.70 guide opens at its XML place (570,114: capture 93-v070-partB/70-v-world), not centred like the other
            // movetype-3 windows
            var wrt = (RectTransform)w.transform;
            wrt.anchorMin = wrt.anchorMax = new Vector2(0f, 1f);
            wrt.pivot = new Vector2(0f, 1f);
            wrt.anchoredPosition = new Vector2(570f, -114f);
            w.On("btnClose", Hide);
            w.On("btnOk", Ok);
            for (int i = 0; i < 4; i++)
            {
                int t = i;
                w.On("radioTaskType" + i, () => { _tab = t; Refresh(); });
                var rt = w.Find("radioTaskType" + i);
                if (rt != null) UiTooltip.Attach(rt, TabNames[i]);
            }
            _list = Client070Dialogs.ListOver(w, "taskList", out _);
            _details = Client070Dialogs.ListOver(w, "taskListDetails", out _);
            return w;
        }

        /// <summary>The server's "ShowNewTask mode [task group]".</summary>
        public void ShowNew(int mode, int task, int group)
        {
            _mode = mode;
            if (mode == 1 && task > 0)
            {
                _offerTask = task;
                _offerGroup = group > 0 ? group : GroupOf(task);
                _selGroup = _offerGroup;
                _selTask = 0;
                _tab = 0;
                foreach (var e in Entries()) if (e.Offer) _tab = e.Tab;
            }
            // Never pops up on its own (the server sends the offer on every world entry until it is taken): the offer waits
            // in the guide and the HUD scroll blinks until the player opens it (button / Ctrl+T); an open guide shows it now.
            if (IsOpen) Refresh();
            else Flashing = true;
        }

        public void Flash(int n) => Flashing = n > 0 && !IsOpen;

        public override void Refresh()
        {
            if (Window == null) return;
            if (IsOpen) Flashing = false;
            UiKit.Clear(_list);
            UiKit.Clear(_details);
            var groups = new List<int>();
            var byGroup = new Dictionary<int, List<Entry>>();
            foreach (var e in Entries())
            {
                if (e.Tab != _tab) continue;
                if (!byGroup.TryGetValue(e.Group, out var l)) { byGroup[e.Group] = l = new List<Entry>(); groups.Add(e.Group); }
                if (!l.Exists(x => x.Task == e.Task)) l.Add(e);
            }
            foreach (int g in groups)
            {
                int group = g;
                UiKit.Row(_list, Name("NewTask-" + g, "Quest group " + g), () =>
                {
                    _selGroup = group; _selTask = 0;
                    if (!_open.Add(group)) _open.Remove(group);
                    Refresh();
                }, group == _selGroup ? Selected : UiStyle.Gold, 12, 15);
                if (!_open.Contains(g)) continue;
                foreach (var e in byGroup[g])
                {
                    var entry = e;
                    string caption = "    " + Name("NewTask-" + g + "-" + e.Task, "Task " + e.Task) + (e.Done ? "  (done)" : "");
                    UiKit.Row(_list, caption, () => { _selGroup = entry.Group; _selTask = entry.Task; Refresh(); },
                        e.Task == _selTask ? Selected : e.Done ? UiStyle.TextDim : UiStyle.Text, 12, 15);
                }
            }
            if (_selTask > 0)
            {
                string key = "NewTask-" + _selGroup + "-" + _selTask;
                UiKit.Row(_details, Name(key, "Task " + _selTask), null, UiStyle.Gold, 13);
                foreach (string part in new[] { "-T", "-N", "-B" })
                {
                    string t = Text(key + part);
                    if (t.Length == 0) continue;
                    foreach (string para in t.Split('\n')) UiKit.Row(_details, para.Length == 0 ? " " : para, null, part == "-B" ? UiStyle.Value : UiStyle.Text, 12, 15);
                    UiKit.Row(_details, " ", null, UiStyle.Text, 6, 6);
                }
            }
            bool offer = _offerTask > 0;
            bool listOk = !offer && _mode == 0 && _selGroup > 0;
            Window.SetVisible("btnOk", offer || listOk);
            if (offer || listOk) Window.SetText("btnOk", UiText.Get(offer ? "UITEXT229" : "UITEXT230"));
        }

        void Ok()
        {
            if (_offerTask > 0)
            {
                Feeds.Send("NewTaskOk 1 " + _offerGroup.ToString(CultureInfo.InvariantCulture));
                _offerTask = 0;
                _mode = -1;
                Refresh();
                return;
            }
            if (_mode == 0 && _selGroup > 0) Feeds.Send("NewTaskOk 0 " + _selGroup.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The guide rows: Task_Accepted guide codes plus the pending offer.</summary>
        List<Entry> Entries()
        {
            var list = new List<Entry>();
            var t = UiData.Table("Task_Accepted");
            if (t != null)
                foreach (var row in t.Rows)
                {
                    int id = UiData.CellInt(row, t, "Id");
                    string state = UiData.Cell(row, t, "State");
                    if (id == _offerTask) _offerTask = 0; // accepted meanwhile
                    if (state == null || state.Length < 6 || !int.TryParse(state.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) || g <= 0) continue;
                    int kind = state[1] == '0' && state[2] == '0' ? 12 : int.Parse(state.Substring(1, 2), CultureInfo.InvariantCulture);
                    list.Add(new Entry { Task = id, Group = g, Tab = kind == 11 ? 0 : kind == 13 ? 2 : kind == 14 ? 3 : 1, Done = state[0] == '2' });
                }
            if (_offerTask > 0) list.Insert(0, new Entry { Task = _offerTask, Group = _offerGroup, Tab = 0, Offer = true });
            return list;
        }

        static UiTextTable Texts()
        {
            if (_texts != null) return _texts;
            _texts = new UiTextTable();
            try
            {
                string p = Rendering.VcoAssets.Instance.Locator.Find("UI/lang/china/mapped/NewTask.idres");
                if (p != null) _texts.LoadIdres(p);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] NewTask.idres: " + e.Message); }
            return _texts;
        }

        static int GroupOf(int task)
        {
            foreach (var kv in Texts().Entries)
            {
                var p = kv.Key.Split('-');
                if (p.Length == 3 && p[0] == "NewTask" && p[2] == task.ToString(CultureInfo.InvariantCulture) && int.TryParse(p[1], out int g)) return g;
            }
            return 0;
        }

        static string Name(string key, string fallback)
        {
            string t = Text(key);
            return t.Length > 0 ? t : fallback;
        }

        /// <summary>A NewTask.idres text without its markup (\1c&lt;argb&gt;# colour runs, \L&lt;verb&gt;#text\E\# links), spaces restored.</summary>
        static string Text(string key)
        {
            if (!Texts().TryGet(key, out string raw) || string.IsNullOrEmpty(raw)) return "";
            string s = System.Text.RegularExpressions.Regex.Replace(raw, @"\\L[^#]*#(.*?)\\E\\#", "$1");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\\1c-?\d+#", "");
            return UiText.Readable(s).Replace("\\n", "\n").Trim();
        }
    }

    /// <summary>Mouse-wheel scrolling for a list whose drags move its window instead (ScrollRect.vertical off).</summary>
    public sealed class WheelScroll : MonoBehaviour, UnityEngine.EventSystems.IScrollHandler
    {
        public ScrollRect Rect;
        public void OnScroll(UnityEngine.EventSystems.PointerEventData e)
        {
            if (Rect == null || Rect.content == null || Rect.viewport == null) return;
            float overflow = Rect.content.rect.height - Rect.viewport.rect.height;
            if (overflow <= 0f) return;
            Rect.verticalNormalizedPosition = Mathf.Clamp01(Rect.verticalNormalizedPosition + e.scrollDelta.y * 36f / overflow);
        }
    }

    /// <summary>Blinks the HUD Quest Guide scroll while the server's "NewTaskFlash" is pending.</summary>
    public sealed class GuideFlash : MonoBehaviour
    {
        Image _img;
        void Update()
        {
            if (_img == null) _img = GetComponent<Image>();
            if (_img == null) return;
            float a = TaskNavigationPanel.Flashing ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) : 1f;
            var c = _img.color; c.a = a; _img.color = c;
        }
    }

    /// <summary>
    /// 0.70 system message history (dlgSysHistory). wn_3dwnd builds it in code, not from DlgSysHistory.xml (that file is
    /// never loaded): a 300 x 400 window whose list is the control.ini template Other_00000241_Other_00000367 (RectWork
    /// 0,0,280,150; background colour 60,0,0,0 = black at 60/255; LineHeight 23; buttons Stop (OTHER_00000504, "chat
    /// scroll"), Clear (Other_00000502, "chat clear") and DownEnd (Other_00000499_Other_00000234, "to the end") stacked
    /// from the bottom of the right edge; DragBox Other_00000251_Other_00000373 at the upper-left corner, MoveType 2 = it
    /// resizes the list upwards). Its right edge lines up with the quest-guide button's right edge and its bottom with
    /// that button's top (dlgSysHistory OnCreate / FUN_101186c0). Only the [Bulletin] kind (40) goes to it: the system
    /// message handler (FUN_1016afxx) sends kind 40 here instead of the chat, as "[Bulletin]" + text in gold
    /// (0xFFE8C312), without the kind's sound; a bulletin arriving while the window is closed opens it for 5 s
    /// (FUN_10118650 / FUN_10118600). The 0.70 client creates it hidden; OpenVCO shows it at the start (the BBO client
    /// keeps it open), and the HUD "!" button (btnSysHistory) toggles it. Stop freezes the list, Clear empties it.
    /// </summary>
    public sealed class SysHistoryPanel : UiPanel, IUiInit
    {
        /// <summary>systeminfo.ini kind 40 "[Bulletin]".</summary>
        public const int BulletinKind = 40;
        const float Width = 300f, ListWidth = 280f, DefaultHeight = 150f, LineHeight = 23f, MaxHeight = 400f;
        // the list's buttons (Clear 22 + Stop 21 + DownEnd 22) and the scroll bar's two arrows (22 + 23): FUN_1008e740
        const float MinHeight = 22f + 21f + 22f + 22f + 23f;
        const string PlaceKey = "sysHistory", SizeKey = "sysHistory.size";
        static readonly Color32 Gold = new Color32(0xE8, 0xC3, 0x12, 0xFF);

        readonly List<string> _lines = new List<string>();
        RectTransform _root, _view, _rows, _stop, _clear, _end, _grip;
        ScrollRect _scroll;
        bool _frozen, _closedByPlayer, _quiet, _hover;
        Image _back, _viewBack;
        float _height = DefaultHeight, _autoHideAt = -1f;

        protected override string OpenSound => _quiet ? null : base.OpenSound;
        protected override string CloseSound => _quiet ? null : base.CloseSound;

        public void Init()
        {
            Ui.SystemMessage += m =>
            {
                if (m == null || string.IsNullOrEmpty(m.Text) || (int)m.Kind != BulletinKind) return;
                string prefix = UiText.IniOf("systeminfo.ini")?.GetSection("config")?.Get(BulletinKind.ToString(CultureInfo.InvariantCulture))?.Trim() ?? "[Bulletin]";
                _lines.Add(prefix + m.Text.Replace('\u0003', ' '));
                if (_lines.Count > 100) _lines.RemoveAt(0);
                if (IsOpen) Refresh();
                else if (Client070Dialogs.Available)
                {
                    // closed: it opens for 5 s
                    _quiet = true;
                    try { Show(); } finally { _quiet = false; }
                    _autoHideAt = Time.unscaledTime + 5f;
                }
            };
        }

        /// <summary>The HUD start: open unless the player closed it this session.</summary>
        public void ShowDefault()
        {
            if (_closedByPlayer || IsOpen) return;
            _quiet = true;
            try { Show(); } finally { _quiet = false; }
        }

        /// <summary>The HUD goes (log-out, loading): hide without a sound and without counting as the player's choice.</summary>
        public void HideQuiet()
        {
            _quiet = true;
            try { Hide(); } finally { _quiet = false; }
        }

        /// <summary>The list has lines, so the window is drawn (the hover alone does not count): the quest tracker makes
        /// room for it only then.</summary>
        public bool Drawn => IsOpen && _lines.Count > 0;

        /// <summary>Esc closes it as the player's choice, like btnSysHistory, when it had lines the player could see: the
        /// next HUD start leaves it closed. An Esc that hides the empty, undrawn window counts for nothing.</summary>
        internal override void Dismiss()
        {
            _autoHideAt = -1f;
            if (_lines.Count > 0) _closedByPlayer = true;
            base.Dismiss();
        }

        /// <summary>btnSysHistory: open / close by the player.</summary>
        public void PlayerToggle()
        {
            _autoHideAt = -1f;
            if (IsOpen) { _closedByPlayer = true; Hide(); }
            else { _closedByPlayer = false; Show(); }
        }

        protected override VcoWindow Build()
        {
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            var saved = OpenVCO.Core.ClientConfig.Current.WindowPlace(SizeKey);
            if (saved != null) _height = Mathf.Clamp(saved.Y, MinHeight, MaxHeight);
            _root = UiKit.Node(canvas, "dlgSysHistory", 0, 0, Width, _height);
            // bottom-right docked: right edge at the quest guide button's right edge (HUD x 978 + 45 = 1023), bottom at its
            // top (HUD y 584, i.e. 184 above the screen bottom)
            _root.anchorMin = _root.anchorMax = new Vector2(1f, 0f);
            _root.pivot = new Vector2(1f, 0f);
            _root.anchoredPosition = new Vector2(-1f, 184f);
            // control.ini colour 60,0,0,0; the BBO capture of this list (and of the chat list, same colour) darkens the scene
            // behind it to 0.39, i.e. black at about 61 % - the engine does not draw the 60 as a plain 60/255 alpha
            _back = UiKit.Paint(_root.gameObject, UiStyle.White, new Color(0f, 0f, 0f, 0.61f), true);
            // OpenVCO (the window stands open from the start, which 0.70 never did): while the list is empty and the pointer is
            // not over it, the background, buttons and grip are not drawn, so an empty window leaves no dark box over the sea
            _root.gameObject.AddComponent<HoverProbe>().Changed = on => { _hover = on; ShowChrome(); };
            var w = _root.gameObject.AddComponent<VcoWindow>();
            w.Draggable = false;
            VcoUi.Adopt("dlgSysHistory", w);

            _view = UiKit.Node(_root, "list", 0, 0, ListWidth, _height);
            _view.gameObject.AddComponent<RectMask2D>();
            _viewBack = UiKit.Paint(_view.gameObject, UiStyle.White, new Color(0, 0, 0, 0), true);
            _rows = UiKit.Node(_view, "content", 0, 0, ListWidth, 10);
            _rows.anchorMin = new Vector2(0, 0); _rows.anchorMax = new Vector2(1, 0); _rows.pivot = new Vector2(0, 0);
            _rows.anchoredPosition = Vector2.zero;
            var layout = _rows.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.LowerLeft;
            _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll = _view.gameObject.AddComponent<ScrollRect>();
            _scroll.content = _rows;
            _scroll.viewport = _view;
            _scroll.horizontal = false;
            _scroll.vertical = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _view.gameObject.AddComponent<WheelScroll>().Rect = _scroll;

            var sprites = VcoUi.Sprites;
            _clear = (RectTransform)UiKit.IconButton(_root, Width - 22f, 0, 22, 22, sprites.Draw("Other_00000502"), () => { _lines.Clear(); Refresh(); }, "BtnClean").transform;
            _stop = (RectTransform)UiKit.IconButton(_root, Width - 21f, 0, 21, 21, sprites.Draw("OTHER_00000504"), () => _frozen = !_frozen, "BtnScroll").transform;
            _end = (RectTransform)UiKit.IconButton(_root, Width - 22f, 0, 22, 22, sprites.Draw("Other_00000499_Other_00000234"), () => { _frozen = false; ScrollToEnd(); }, "BtnDownEnd").transform;
            SwapOnPress(_clear, "Other_00000503");
            SwapOnPress(_stop, "OTHER_00000505");
            UiTooltip.Attach(_clear, "Clear screen");
            UiTooltip.Attach(_stop, () => _frozen ? "Resume screen scroll" : "Stop screen scroll");
            UiTooltip.Attach(_end, "To the latest message");
            // control.ini names Other_00000251_Other_00000373 ("drag chat, left"), but its part14 cell (349,5-370,27) is empty
            // in the 0.70 install: the chat's grip art (Other_00000251_Other_00000372, the striped corner) stands in
            _grip = UiKit.Image(_root, "DragBox", 0, 0, 21, 22, sprites.Draw("Other_00000251_Other_00000372") ?? sprites.Draw("Other_00000251_Other_00000373"), null, true).rectTransform;
            // that art is the chat's upper-right grip (its right angle in the top-right corner): mirrored left-right here so the
            // right angle sits in this window's top-left corner. Pivot (1, 1) with scale -1 keeps the cell at x 0..21.
            _grip.pivot = new Vector2(1f, 1f);
            _grip.localScale = new Vector3(-1f, 1f, 1f);
            UiResizeGrip.Attach(_grip.gameObject, MinHeight, MaxHeight, () => _height, SetHeight, () =>
            {
                OpenVCO.Core.ClientConfig.Current.SetWindowPlace(SizeKey, new Vector2(0f, _height));
                OpenVCO.Core.ClientConfig.Current.SetWindowPlace(PlaceKey, _root.anchoredPosition);
                OpenVCO.Core.ClientConfig.Current.Save();
            });
            UiTooltip.Attach(_grip, "Drag to resize");
            // OpenVCO: a drag on the list (not with the camera button) moves the window; the place is remembered
            UiDragHandle.Attach(_view.gameObject, _root, PlaceKey);
            Layout();
            return w;
        }

        static void SwapOnPress(RectTransform rt, string pressed)
        {
            var b = rt != null ? rt.GetComponent<Button>() : null;
            var s = VcoUi.Sprites.Draw(pressed);
            if (b == null || s == null) return;
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState { highlightedSprite = s, pressedSprite = s };
        }

        void SetHeight(float h)
        {
            // the bottom stays: the pivot is the bottom edge
            _height = h;
            Layout();
            if (!_frozen) ScrollToEnd();
        }

        void Layout()
        {
            if (_root == null) return;
            _root.sizeDelta = new Vector2(Width, _height);
            _view.sizeDelta = new Vector2(ListWidth, _height);
            // stacked from the bottom of the right edge: Clear, Stop above it, DownEnd above that (FUN_1008c9xx)
            _clear.anchoredPosition = new Vector2(Width - 22f, -(_height - 22f));
            _stop.anchoredPosition = new Vector2(Width - 21f, -(_height - 43f));
            _end.anchoredPosition = new Vector2(Width - 22f, -(_height - 65f));
            _grip.anchoredPosition = Vector2.zero;
            ShowChrome();
        }

        void ShowChrome()
        {
            if (_back == null) return;
            bool on = _hover || _lines.Count > 0;
            var c = _back.color; c.a = on ? 0.61f : 0f; _back.color = c;
            // an empty window that draws nothing does not catch the pointer either: the quest tracker under it stays
            // clickable, and the pointer passing over it does not light it up
            _back.raycastTarget = on;
            if (_viewBack != null) _viewBack.raycastTarget = on;
            _clear.gameObject.SetActive(on);
            _stop.gameObject.SetActive(on);
            _grip.gameObject.SetActive(on);
        }

        void ScrollToEnd()
        {
            if (_scroll == null) return;
            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = 0f;
        }

        protected override void OnHide()
        {
            _autoHideAt = -1f;
        }

        public override void Tick()
        {
            if (_autoHideAt > 0f && Time.unscaledTime > _autoHideAt)
            {
                _autoHideAt = -1f;
                HideQuiet();
                return;
            }
            // DownEnd only while the list is not at its end
            if (_end != null && _scroll != null)
            {
                bool away = _rows.rect.height > _view.rect.height + 1f && _scroll.verticalNormalizedPosition > 0.001f;
                if (_end.gameObject.activeSelf != away) _end.gameObject.SetActive(away);
            }
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_rows);
            foreach (string l in _lines)
            {
                var row = UiKit.Node(_rows, "line", 0, 0, ListWidth, LineHeight);
                var le = row.gameObject.AddComponent<LayoutElement>();
                var t = UiKit.Label(row, 4, 4, ListWidth - 8, LineHeight, l, 12, Gold, TextAnchor.UpperLeft, "text", true);
                t.lineSpacing = 1.62f;
                t.raycastTarget = false;
                float h = Mathf.Max(LineHeight, Mathf.Ceil(t.preferredHeight / LineHeight) * LineHeight);
                le.preferredHeight = h;
                le.minHeight = h;
            }
            if (!_frozen) ScrollToEnd();
            ShowChrome();
        }
    }

    /// <summary>
    /// 0.70 sailor bar (dlgSailorBar; game type 0 boat race, 1 quiz), driven entirely through the original window: the game
    /// combo cbxGameType (SailorBarGame01 "VCO-Dragon boat race", SailorBarGame02 "VCO-Q &amp; A"; before a choice the bar art
    /// and "Please choose the game you want to play!") switches with "csShowSailorBarWnd new old"; closing sends
    /// "csHideSailorBarWnd type". Quiz: scOpenQuizMatch 0 shows the difficulty cards (wndRiddleSelect, RiddleDiffcult1-6,
    /// Confirm), Start Game / Confirm ask for a run ("csQuizSubject"), scOpenQuizMatch 2 the answer page (wndRiddleAnswer):
    /// the welcome scroll (questions left in QUIZLEFTNUM digits) or the previous question with its right answer circled
    /// (wndRiddlePre, PrevRightAnswer, the "Answer" tag), the current question (wndRiddleCur: CurTitle, CurAnswer0-3 check
    /// boxes RiddleCheckBtnNO/YES, CurAnswerBody0-3), the countdown (lblDJSHSecond) and Confirm, which sends
    /// "csQuizAnswer qno choice secondsUsed" (timeout: "qno -1"); scQuizOver shows wndRiddleFinish with the gain in
    /// QUIZFINISHNUM digits (audit 74.2, captures 04-sailorbar 03-05). Rankings in gridWinner: table 42 (quiz), 22 / 23
    /// (races). Boat race: scShipMatchInfo phase seconds, scShipMatchStart, scShipMatchArrive winner, boats from table 19.
    /// </summary>
    public sealed class SailorBarPanel : UiPanel, IFeedPanel
    {
        Text _time;
        RectTransform _winners, _boats, _answerPage, _selectPage, _gameList;
        int _type = -1, _qno, _choice = -1, _phase, _raceWinner = -1;
        float _deadline, _raceEnd;
        // quiz state: the open question, the previous one with its right answer, the run's gain once over
        int _picked, _prevRight, _prevYours, _gain = -1, _difficulty = 1;
        string _question = "", _prevQuestion = "";
        readonly string[] _texts = new string[4], _prevTexts = new string[4];
        bool _hasPrev, _over;
        // boat race page (wndLongBoat): betting sub-page wndLongChipIn / race sub-page wndLongGame, chosen lane and points
        int _lane, _points = 20, _racePage = -1;
        Text _laneText, _pointsText, _gameText;
        readonly RectTransform[] _boatImgs = new RectTransform[8];
        readonly Vector2[] _boatHome = new Vector2[8];
        readonly float[] _boatShown = new float[8];
        static readonly int[] PointSteps = { 20, 40, 60, 80, 100, 200, 300, 500, 1000 };
        /// <summary>Length of the race course on the wndLongGame art (boats start at x 72, the finish post is near 525).</summary>
        const float CourseWidth = 400f, CourseLength = 300f;
        Vector2 _wayHome;
        const int QuizQuestions = 20, QuizSeconds = 15;

        /// <summary>A descendant control by name (the window registers only the first of a repeated name: lblDJSHSecond,
        /// RiddleBtnOk and setCheckButton exist in several pages).</summary>
        static RectTransform Deep(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<RectTransform>(true)) if (t.name == name) return t;
            return null;
        }

        static Text LabelIn(RectTransform rt, float w, float h, int size, Color color)
        {
            if (rt == null) return null;
            var t = rt.Find("text") != null ? rt.Find("text").GetComponent<Text>() : null;
            if (t == null) t = rt.GetComponentInChildren<Text>(true);
            if (t == null)
            {
                t = UiKit.Label(rt, 0, 0, w, h, "", size, color, TextAnchor.UpperLeft, "text", true);
                t.raycastTarget = false;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            t.color = color;
            return t;
        }

        static void SetSprite(RectTransform rt, string draw)
        {
            if (rt == null) return;
            var s = VcoUi.Sprites.Draw(draw);
            var img = rt.GetComponent<Image>() ?? rt.gameObject.AddComponent<Image>();
            img.sprite = s;
            img.color = s != null ? Color.white : new Color(0, 0, 0, 0);
            img.type = Image.Type.Simple;
            if (s != null) rt.sizeDelta = PaintedCaptions.Size(s);
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgSailorBar");
            if (w == null) return null;
            w.On("btnClose", Hide);
            w.On("btnStartGame", StartQuiz);
            w.On("radioSingleWinner", () => Refresh());
            w.On("radioTotalWinner", () => Refresh());
            _time = UiKit.Label(w.transform, 40, 590, 500, 20, "", 12, UiStyle.Gold, TextAnchor.MiddleLeft, "lblOnlineTime");
            _winners = Client070Dialogs.ListOver(w, "gridWinner", out _);
            _boats = Client070Dialogs.ListOver(w, "gridChipIn", out _);
            _answerPage = w.Find("wndRiddleAnswer");
            _selectPage = w.Find("wndRiddleSelect");
            BuildGameCombo(w);
            BuildQuizPages(w);
            BuildRacePage(w);
            w.Gameobject().AddComponent<FeedTicker>().Panel = this;
            w.Gameobject().AddComponent<RaceAnimator>().Panel = this;
            return w;
        }

        /// <summary>cbxGameType: the input box shows the chosen game, its arrow button drops the two-line list.</summary>
        void BuildGameCombo(VcoWindow w)
        {
            var combo = w.Find("cbxGameType");
            if (combo == null) return;
            var list = Deep(combo, "listbox");
            if (list != null) list.gameObject.SetActive(false);
            var input = Deep(combo, "inputbox");
            var field = input != null ? input.GetComponentInChildren<InputField>(true) : null;
            if (field != null) { field.interactable = false; field.textComponent.text = ""; }
            _gameText = UiKit.Label(input != null ? input : combo, 8, 6, 132, 18, "", 11, new Color32(178, 173, 138, 255), TextAnchor.UpperLeft, "gameText");
            _gameText.raycastTarget = false;
            _gameList = UiKit.Node(combo, "games", 10, 30, 140, 32);
            UiKit.Image(_gameList, "bg", 0, 0, 140, 32, UiStyle.White, new Color(0.05f, 0.04f, 0.08f, 0.95f));
            string[] keys = { "SailorBarGame01", "SailorBarGame02" };
            for (int i = 0; i < 2; i++)
            {
                int type = i == 0 ? 0 : 1;
                var row = UiKit.Button(_gameList, 0, i * 16, 140, 16, Feeds.Text(UiText.Get(keys[i])), () => { _gameList.gameObject.SetActive(false); SwitchGame(type); }, "game" + i);
                var t = row.GetComponentInChildren<Text>();
                if (t != null) { t.fontSize = 11; t.alignment = TextAnchor.MiddleLeft; t.color = new Color32(178, 173, 138, 255); }
                var img = row.GetComponent<Image>();
                if (img != null) img.color = new Color(0, 0, 0, 0);
            }
            _gameList.gameObject.SetActive(false);
            var arrow = Deep(combo, "button");
            if (arrow != null)
            {
                var b = arrow.GetComponent<Button>() ?? arrow.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => _gameList.gameObject.SetActive(!_gameList.gameObject.activeSelf));
            }
        }

        /// <summary>Difficulty cards, answer check boxes and both Confirm buttons of the quiz pages.</summary>
        void BuildQuizPages(VcoWindow w)
        {
            for (int i = 1; i <= 6; i++) { int d = i; w.On("RiddleDiffcult" + i, () => { _difficulty = d; Refresh(); }); }
            foreach (var page in new[] { _selectPage, _answerPage })
            {
                var ok = Deep(page, "RiddleBtnOk");
                if (ok == null) continue;
                bool select = page == _selectPage;
                var b = ok.GetComponent<Button>() ?? ok.gameObject.AddComponent<Button>();
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => { if (select) StartQuiz(); else Answer(_picked); });
            }
            // RiddleBtnOk is registered once (the select page's); the window's own click goes through the page shown
            w.On("RiddleBtnOk", () => { });
            for (int i = 0; i < 4; i++)
            {
                int choice = i + 1;
                foreach (string n in new[] { "CurAnswer" + i, "CurAnswerBody" + i })
                {
                    var rt = Deep(_answerPage, n);
                    if (rt == null) continue;
                    if (n.StartsWith("CurAnswerBody", StringComparison.Ordinal)) rt.sizeDelta = new Vector2(220, 18);
                    else SetSprite(rt, "RiddleCheckBtnNONormale");
                    var img = rt.GetComponent<Image>() ?? rt.gameObject.AddComponent<Image>();
                    if (img.sprite == null) img.color = new Color(0, 0, 0, 0);
                    img.raycastTarget = true;
                    var b = rt.GetComponent<Button>() ?? rt.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => { if (_choice < 0 && _qno > 0) { _picked = choice; Refresh(); } });
                }
                SetSprite(Deep(_answerPage, "PreAnswer" + i), "RiddleCheckBtnNONormale");
            }
            // the hidden radio-group anchors (setCheckButton at -101,-101) stay out of sight in both halves
            if (_answerPage != null)
                foreach (var t in _answerPage.GetComponentsInChildren<RectTransform>(true)) if (t.name == "setCheckButton") t.gameObject.SetActive(false);
        }

        /// <summary>The boat race page of the original window (wndLongBoat, hidden in the XML until the game type is 0): the
        /// "Support" sub-page (gridChipIn, lane and points pickers over the cbxLongIndex / cbxChipInPoint combos, btnChipIn)
        /// and the "Game" sub-page (eight imgLongBoat lanes on SailorBar02, moved by table 24, the winner's flag).</summary>
        void BuildRacePage(VcoWindow w)
        {
            w.On("radioChipIn", () => { _racePage = 1; Refresh(); });
            w.On("radioGame", () => { _racePage = 2; Refresh(); });
            w.On("btnChipIn", () => Client?.Command("csGuessWinShip " + _lane + " " + _points));
            var lane = w.Find("cbxLongIndex");
            if (lane != null)
            {
                var b = UiKit.Button(lane, 0, 0, 70, 24, "", () => { _lane = (_lane + 1) % 8; Refresh(); }, "lanePick");
                _laneText = b.GetComponentInChildren<Text>();
            }
            var pts = w.Find("cbxChipInPoint");
            if (pts != null)
            {
                var b = UiKit.Button(pts, 0, 0, 70, 24, "", () => { _points = PointSteps[(System.Array.IndexOf(PointSteps, _points) + 1) % PointSteps.Length]; Refresh(); }, "pointsPick");
                _pointsText = b.GetComponentInChildren<Text>();
            }
            for (int i = 0; i < 8; i++)
            {
                var rt = w.Find("imgLongBoat" + i);
                if (rt == null) continue;
                _boatImgs[i] = rt;
                _boatHome[i] = rt.anchoredPosition;
                rt.sizeDelta = new Vector2(69, 35);
                if (rt.GetComponent<Image>() == null) rt.gameObject.AddComponent<Image>().raycastTarget = false;
            }
            var way = w.Find("imgWinnerWay");
            if (way != null) _wayHome = way.anchoredPosition;
            var winner = w.Find("imgWinner");
            if (winner != null)
            {
                winner.sizeDelta = new Vector2(32, 30);
                if (winner.GetComponent<Image>() == null) winner.gameObject.AddComponent<Image>().raycastTarget = false;
            }
            for (int i = 0; i < 8; i++) w.SetVisible("imgCheerText" + i, false);
        }

        /// <summary>Every frame while the window is open: boat sprites (LongBoat_0p_01..15 by the picture of table 19)
        /// rowing along their lanes toward the table 24 positions; the winner flag flutters.</summary>
        internal void AnimateRace()
        {
            if (Window == null || _type != 0) return;
            int frame = (int)(Time.unscaledTime * 12f) % 15 + 1;
            var pictures = new Dictionary<int, int>();
            foreach (var r in Feeds.Rows(19)) pictures[r.IntCell(0)] = Mathf.Clamp(r.IntCell(1, 1), 1, 3);
            var positions = new Dictionary<int, float>();
            foreach (var r in Feeds.Rows(24)) { int p = r.IntCell(2); positions[r.IntCell(0)] = p < 0 ? CourseLength : Mathf.Clamp(p, 0, CourseLength); }
            for (int i = 0; i < 8; i++)
            {
                var rt = _boatImgs[i];
                if (rt == null) continue;
                float target = positions.TryGetValue(i, out float pos) ? pos : 0f;
                if (_phase == 1) target = 0f;
                _boatShown[i] = Mathf.MoveTowards(_boatShown[i], target, Mathf.Max(8f, Mathf.Abs(target - _boatShown[i]) * 2f) * Time.unscaledDeltaTime);
                rt.anchoredPosition = _boatHome[i] + new Vector2(_boatShown[i] / CourseLength * CourseWidth, 0f);
                var img = rt.GetComponent<Image>();
                if (img == null) continue;
                int pic = pictures.TryGetValue(i, out int p2) ? p2 : i % 3 + 1;
                bool rowing = _phase == 2 && target < CourseLength;
                var sprite = VcoUi.Sprites.Draw("LongBoat_0" + pic + "_" + (rowing ? frame : 1).ToString("00"));
                if (sprite != null) img.sprite = sprite;
                img.color = sprite != null ? Color.white : new Color(0.6f, 0.4f, 0.2f, 1f);
            }
            // the winner's lane strip (LongBoat_WinnerWay) lies over lane 1 in the XML: shown on the winner's lane only
            var way = Window.Find("imgWinnerWay");
            bool won = _raceWinner >= 0 && _raceWinner < 8 && _boatImgs[_raceWinner] != null && _boatImgs[0] != null;
            if (way != null)
            {
                way.gameObject.SetActive(won);
                if (won) way.anchoredPosition = _wayHome + new Vector2(0f, _boatHome[_raceWinner].y - _boatHome[0].y);
            }
            var winner = Window.Find("imgWinner");
            if (winner != null)
            {
                bool show = _raceWinner >= 0 && _raceWinner < 8 && _boatImgs[_raceWinner] != null;
                winner.gameObject.SetActive(show);
                if (show)
                {
                    winner.anchoredPosition = _boatHome[_raceWinner] + new Vector2(CourseWidth + 60f, 0f);
                    var img = winner.GetComponent<Image>();
                    var s = VcoUi.Sprites.Draw((int)(Time.unscaledTime * 3f) % 2 == 0 ? "LongBoat_Winner_01" : "LongBoat_Winner_02");
                    if (img != null && s != null) img.sprite = s;
                }
            }
        }

        sealed class RaceAnimator : MonoBehaviour
        {
            public SailorBarPanel Panel;
            void Update() { try { Panel?.AnimateRace(); } catch (Exception e) { Debug.LogException(e); enabled = false; } }
        }

        void SwitchGame(int type)
        {
            if (type == _type) { Refresh(); return; }
            Client?.Command("csShowSailorBarWnd " + type + " " + Mathf.Max(0, _type));
            _type = type;
            Refresh();
        }

        void StartQuiz()
        {
            if (_type != 1) return;
            _hasPrev = false; _over = false; _gain = -1; _qno = 0; _picked = 0; _choice = -1;
            Client?.Command("csQuizSubject");
        }

        // the bar opens on its art with "Please choose the game you want to play!" until the combo picks a game
        protected override void OnShow() { _type = -1; Refresh(); }

        protected override void OnHide()
        {
            if (_type >= 0) Client?.Command("csHideSailorBarWnd " + _type);
            _deadline = 0;
        }

        public void OnVerb(ScriptCommand cmd)
        {
            if (!IsOpen) Show();
            switch (cmd.Verb)
            {
                case "scOpenQuizMatch":
                    _type = 1;
                    // 0 = the difficulty cards, 2 = the answer page of a running quiz
                    if (cmd.Int(0) == 0) { _qno = 0; _over = false; _hasPrev = false; _armed = false; }
                    _quizPage = cmd.Int(0);
                    break;
                case "scQuizText":
                {
                    _type = 1; _quizPage = 2;
                    _qno = cmd.Int(0);
                    _choice = -1; _picked = 0;
                    var w = cmd.Words;
                    string W(int i) => i < w.Length ? w[i] : "";
                    _question = _qno + ". " + Feeds.Text(W(1));
                    for (int i = 0; i < 4; i++) _texts[i] = Feeds.Text(W(2 + i));
                    _deadline = Time.unscaledTime + Mathf.Max(1, cmd.Int(6, QuizSeconds));
                    break;
                }
                case "scQuizResult":
                    // the answered question moves to the upper half with the right answer circled and your tick
                    _prevRight = cmd.Int(0); _prevYours = cmd.Int(1, -1);
                    _prevQuestion = _question;
                    for (int i = 0; i < 4; i++) _prevTexts[i] = _texts[i];
                    _hasPrev = true;
                    _deadline = 0;
                    break;
                case "scQuizOver":
                    _over = true; _quizPage = 2;
                    _gain = Mathf.Max(0, cmd.Int(0));
                    _deadline = 0;
                    break;
                case "scQuizExp":
                    // arms the welcome scroll [RE: riddle page]: it then counts 20 minus the last question number; without it
                    // (the day's quota spent) the scroll says 0. The argument is the experience bonus step (QuizExp cards).
                    _armed = true;
                    _exp = cmd.Int(0);
                    break;
                case "scShipMatchInfo":
                    _type = 0;
                    _phase = cmd.Int(0);
                    _raceEnd = Time.unscaledTime + cmd.Int(1);
                    _racePage = -1;
                    if (_phase == 1) { _raceWinner = -1; for (int i = 0; i < 8; i++) _boatShown[i] = 0f; }
                    break;
                case "scShipMatchStart": _type = 0; _phase = 2; _racePage = -1; break;
                case "scShipMatchArrive": _raceWinner = cmd.Int(0, -1); break;
            }
            Refresh();
        }

        int _quizPage, _exp;
        bool _armed;

        void Answer(int choice)
        {
            if (_choice >= 0 || _qno <= 0 || _over) return;
            if (choice < 1 || choice > 4) return;
            _choice = choice;
            int used = Mathf.Clamp(QuizSeconds - Mathf.CeilToInt(Mathf.Max(0, _deadline - Time.unscaledTime)), 0, QuizSeconds);
            Client?.Command("csQuizAnswer " + _qno + " " + choice + " " + used);
        }

        /// <summary>Digits drawn with the window's own number pictures (QUIZLEFTNUMn / QUIZFINISHNUMn), left to right.</summary>
        static void Digits(RectTransform page, string[] names, string prefix, int value)
        {
            string s = Mathf.Max(0, value).ToString(CultureInfo.InvariantCulture);
            float x = 0; Vector2 origin = Vector2.zero; bool first = true;
            for (int i = 0; i < names.Length; i++)
            {
                var rt = Deep(page, names[i]);
                if (rt == null) continue;
                if (first) { origin = rt.anchoredPosition; first = false; }
                bool on = i < s.Length;
                rt.gameObject.SetActive(on);
                if (!on) continue;
                SetSprite(rt, prefix + s[i]);
                rt.anchoredPosition = origin + new Vector2(x, 0);
                x += Mathf.Max(8f, rt.sizeDelta.x);
            }
        }

        void RefreshQuiz()
        {
            bool quiz = _type == 1;
            bool select = quiz && _quizPage == 0;
            bool answer = quiz && _quizPage == 2;
            if (_selectPage != null) _selectPage.gameObject.SetActive(select);
            if (_answerPage != null) _answerPage.gameObject.SetActive(answer);
            if (select)
            {
                for (int i = 1; i <= 6; i++)
                {
                    var card = Deep(_selectPage, "RiddleDiffcult" + i);
                    var img = card != null ? card.GetComponent<Image>() : null;
                    if (img != null) img.color = i == _difficulty ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1f);
                }
                for (int i = 0; i < 3; i++) { var e = Deep(_selectPage, "QuizExp" + i); if (e != null) e.gameObject.SetActive(_armed && _exp == i + 1); }
            }
            if (!answer || _answerPage == null) return;
            var welcome = Deep(_answerPage, "wndRiddleWelcome");
            var pre = Deep(_answerPage, "wndRiddlePre");
            var cur = Deep(_answerPage, "wndRiddleCur");
            var finish = Deep(_answerPage, "wndRiddleFinish");
            if (welcome != null) welcome.gameObject.SetActive(!_hasPrev);
            if (pre != null) pre.gameObject.SetActive(_hasPrev);
            if (cur != null) cur.gameObject.SetActive(!_over);
            if (finish != null) finish.gameObject.SetActive(_over);
            // questions left in this run on the welcome scroll
            if (!_hasPrev) Digits(_answerPage, new[] { "leftQuizNumH", "leftQuizNumL" }, "QUIZLEFTNUM", _armed ? QuizQuestions - Mathf.Max(0, _qno - 1) : 0);
            var ink = new Color32(60, 30, 8, 255);
            if (_hasPrev && pre != null)
            {
                var t = LabelIn(Deep(pre, "PreTitle"), 480, 60, 11, ink); if (t != null) t.text = _prevQuestion;
                for (int i = 0; i < 4; i++)
                {
                    var bt = LabelIn(Deep(pre, "PreAnswerBody" + i), 220, 18, 11, ink);
                    if (bt != null) bt.text = (char)('A' + i) + "." + _prevTexts[i];
                    SetSprite(Deep(pre, "PreAnswer" + i), _prevYours == i + 1 ? "RiddleCheckBtnYESNormale" : "RiddleCheckBtnNONormale");
                }
                var right = Deep(pre, "PreAnswer" + Mathf.Clamp(_prevRight - 1, 0, 3));
                var circle = Deep(pre, "PrevRightAnswer");
                var tag = Deep(pre, "PrevBackPic");
                if (right != null && circle != null)
                {
                    SetSprite(circle, "RiddleRightAnswer");
                    circle.anchoredPosition = right.anchoredPosition + new Vector2(-22f, 23f);
                    circle.gameObject.SetActive(_prevRight >= 1 && _prevRight <= 4);
                }
                if (right != null && tag != null)
                {
                    SetSprite(tag, "FontRiddleRightAnswer");
                    tag.anchoredPosition = right.anchoredPosition + new Vector2(14f, 17f);
                }
            }
            if (!_over && cur != null)
            {
                var t = LabelIn(Deep(cur, "CurTitle"), 480, 60, 11, ink); if (t != null) t.text = _qno > 0 ? _question : "";
                for (int i = 0; i < 4; i++)
                {
                    var bt = LabelIn(Deep(cur, "CurAnswerBody" + i), 220, 18, 11, ink);
                    if (bt != null) bt.text = _qno > 0 ? (char)('A' + i) + "." + _texts[i] : "";
                    int shown = _choice > 0 ? _choice : _picked;
                    SetSprite(Deep(cur, "CurAnswer" + i), shown == i + 1 ? "RiddleCheckBtnYESNormale" : "RiddleCheckBtnNONormale");
                }
            }
            if (_over && finish != null)
                Digits(finish, new[] { "QuizTotalGain0", "QuizTotalGain1", "QuizTotalGain2", "QuizTotalGain3", "QuizTotalGain4", "QuizTotalGain5", "QuizTotalGain6", "QuizTotalGain7" }, "QUIZFINISHNUM", _gain);
            var cd = LabelIn(Deep(_answerPage, "lblDJSHSecond"), 18, 16, 12, ink);
            if (cd != null)
            {
                int left = _deadline > 0 && !_over ? Mathf.Max(0, Mathf.CeilToInt(_deadline - Time.unscaledTime)) : 0;
                cd.text = left.ToString(CultureInfo.InvariantCulture);
            }
        }

        public override void Refresh()
        {
            if (Window == null) return;
            int s = UiText.Int(UiData.Self?.Properties, "TotalOnlineTime");
            _time.text = "Total online time: " + (s / 3600) + " h " + (s / 60 % 60) + " min";
            if (_gameText != null)
            {
                string g = Feeds.Text(UiText.Get(_type == 0 ? "SailorBarGame01" : _type == 1 ? "SailorBarGame02" : "SailorBarPrompt"));
                // the 0.70 box shows the end of the long prompt ("the game you want to play!")
                if (_type < 0 && g.StartsWith("Please choose ", StringComparison.OrdinalIgnoreCase)) g = g.Substring(14);
                _gameText.text = g;
            }
            if (_deadline > 0 && _choice < 0 && _qno > 0 && !_over && Time.unscaledTime >= _deadline)
            {
                // time is up: a ticked box still counts [assumed], else no answer
                _deadline = 0;
                if (_picked >= 1 && _picked <= 4) Answer(_picked);
                else { _choice = 0; Client?.Command("csQuizAnswer " + _qno + " -1"); }
            }
            UiKit.Clear(_winners);
            var rows = Feeds.Rows(_type == 1 ? 42 : 22);
            foreach (var r in rows) Feeds.CellsRow(_winners, new[] { Feeds.Text(r.Key), r.Cell(1) }, new[] { 120f }, null, null, 11);
            if (rows.Count == 0 && _type >= 0) UiKit.Row(_winners, "No winners yet.", null, UiStyle.TextDim, 11);
            UiKit.Clear(_boats);
            // the boat race page replaces the quiz pages (the original toggles them by cbxGameType); no game: the bar art
            bool race = _type == 0;
            Window.SetVisible("wndLongBoat", race);
            Window.SetVisible("btnStartGame", !race);
            Window.SetVisible("LongBoatPrompt0", race);
            Window.SetVisible("LongBoatPrompt1", race);
            Window.SetVisible("RiddleTotalPrompt", _type == 1);
            RefreshQuiz();
            if (race)
            {
                int page = _racePage > 0 ? _racePage : _phase == 1 ? 1 : 2;
                Window.SetVisible("wndLongChipIn", page == 1);
                Window.SetVisible("wndLongGame", page == 2);
                int left = Mathf.Max(0, Mathf.CeilToInt(_raceEnd - Time.unscaledTime));
                Window.SetText("lblDJSHMinute", (left / 60).ToString());
                Window.SetText("lblDJSHSecond", (left % 60).ToString("00"));
                var total = new Dictionary<int, string>();
                foreach (var r in Feeds.Rows(20)) total[r.IntCell(0)] = r.Cell(1);
                var own = new Dictionary<int, string>();
                int ownSum = 0;
                foreach (var r in Feeds.Rows(21)) { own[r.IntCell(0)] = r.Cell(1); ownSum += r.IntCell(1); }
                // the art's winner strip (imgWinnerWayChipIn) lies over the first row: hidden, the winner's row is gold
                Window.SetVisible("imgWinnerWayChipIn", false);
                foreach (var r in Feeds.Rows(19))
                {
                    int boat = r.IntCell(0);
                    var cells = Feeds.CellsRow(_boats, new[] { (boat + 1) + ". " + Feeds.Text(r.Cell(2)), Feeds.Text(r.Cell(3)), Feeds.Text(r.Cell(4)), Feeds.Text(r.Cell(5)),
                            own.TryGetValue(boat, out var o) ? o : "0", total.TryGetValue(boat, out var t) ? t : "0" }, new[] { 85f, 54f, 63f, 76f, 112f },
                        () => { _lane = boat; Refresh(); }, boat == _lane || boat == _raceWinner ? (Color?)(Color)UiStyle.Gold : null, 11);
                    // one row per sea-route of the art (gridChipIn steprow 36)
                    var rowRt = cells[0].transform.parent.gameObject;
                    var le = rowRt.GetComponent<LayoutElement>() ?? rowRt.AddComponent<LayoutElement>();
                    le.minHeight = le.preferredHeight = 36f;
                }
                if (_laneText != null) _laneText.text = "Route " + (_lane + 1);
                if (_pointsText != null) _pointsText.text = _points + " pts";
                Window.SetText("inputCurPoint", (1000 - ownSum).ToString());
                Window.SetInteractable("btnChipIn", _phase == 1);
            }
        }
    }

}

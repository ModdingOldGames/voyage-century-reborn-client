using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>Rows of settings (check boxes, spin boxes, combo boxes) stacked down a column of a page (OpenVCO windows), on
    /// the <see cref="ScriptUi"/> grid: caption left and vertically centred, the control in the right-hand column of fixed
    /// width so the values of a column line up. A caption that starts with spaces is a sub-option (indented).</summary>
    sealed class SettingsForm
    {
        readonly RectTransform _page;
        float _x, _w, _y;
        readonly List<Action> _refresh = new List<Action>();
        readonly Action _changed;

        public SettingsForm(RectTransform page, float width, Action changed)
        {
            _page = page;
            _w = width;
            _changed = changed;
        }

        public float Y => _y;

        /// <summary>Goes on in another column (x, width), from the top of the page.</summary>
        public void Column(float x, float width)
        {
            _x = x;
            _w = width;
            _y = 0;
        }

        public void Refresh() { foreach (var r in _refresh) r(); }

        static float Indent(ref string label)
        {
            if (!label.StartsWith("   ", StringComparison.Ordinal)) return 0f;
            label = label.Trim();
            return 16f;
        }

        public void Header(string text)
        {
            if (_y > 0) _y += 6;
            ScriptUi.Header(_page, _x, _y, _w, text);
            _y += 24;
        }

        public void Note(string text, float h = 16)
        {
            var t = ScriptUi.Paragraph(_page, _x, _y, _w, h, text, UiStyle.TextDim, "note");
            t.raycastTarget = false;
            _y += h + 4;
        }

        public void Toggle(string label, Func<bool> get, Action<bool> set, string tip = null)
        {
            float indent = Indent(ref label);
            _refresh.Add(ScriptUi.Check(_page, _x + indent, _y, _w - indent, label, get, v => { set(v); _changed(); }, tip));
            _y += ScriptUi.Pitch;
        }

        public void Stepper(string label, Func<int> get, Action<int> set, int min, int max, int step, string suffix = "", string tip = null)
        {
            float indent = Indent(ref label);
            ScriptUi.RowLabel(_page, _x + indent, _y, _w - indent - ScriptUi.ControlW - 6, label, tip);
            _refresh.Add(ScriptUi.Spin(_page, _x + _w - ScriptUi.ControlW, _y, get, v => { set(v); _changed(); }, min, max, step, suffix, "spin " + label));
            _y += ScriptUi.Pitch;
        }

        public void Choice<T>(string label, T[] values, string[] names, Func<T> get, Action<T> set, string tip = null, float boxWidth = ScriptUi.ControlW)
        {
            float indent = Indent(ref label);
            ScriptUi.RowLabel(_page, _x + indent, _y, _w - indent - boxWidth - 6, label, tip);
            _refresh.Add(ScriptUi.Combo(_page, _x + _w - boxWidth, _y, boxWidth, values, names, get, v => { set(v); _changed(); }, "combo " + label));
            _y += ScriptUi.Pitch;
        }
    }

    /// <summary>
    /// "Autopilot" (OpenVCO feature): settings and start / stop of the land auto farm and the sea auto battle, with the
    /// options of the 0.70 auto play window (dlgAutoPlay) in its wording: the Killing Monsters page (Active Attack with its
    /// Auto-Attack lock, Passive Attack), the Recovery page (one row per window/AutoRecover.ini section: Selection, Cordon,
    /// Medicine Selection, Time Interval(sec), and "Open HP Auto-recovery") and the Pick Up page (Weight Warning Line, Filter
    /// Looted Gear, "Open Autoloot"); see docs/autoplay-070.md in the server repo. Trade routes have their own window
    /// (<see cref="TradeRoutesPanel"/>). Hotkey Ctrl+P; "Settings..." in the HUD's Scripts menu. A 0.70 sheet
    /// (<see cref="ScriptUi"/>) widened to two columns of settings per tab, the status line over the bottom band and the
    /// start / stop buttons in it. Every control reads the profile of the character in play when it is used.
    /// </summary>
    public sealed class AutopilotPanel : UiPanel
    {
        const float W = 640, H = 520, Col = 290, M = ScriptUi.Margin, RightX = M + Col + 20, PageY = ScriptUi.BodyTop + 28;
        const int Tabs = 4;
        static float StatusY => ScriptUi.BodyBottom(H) - ScriptUi.RowH;
        readonly RectTransform[] _pages = new RectTransform[Tabs];
        readonly Button[] _tabs = new Button[Tabs];
        readonly List<SettingsForm> _forms = new List<SettingsForm>();
        readonly List<Action> _refresh = new List<Action>();
        Text _status, _supplyInfo;
        int _tab;
        float _nextStatus;

        static Captain Cap => Captain.Instance;
        static AutopilotProfile P => Cap.Profile ?? Spare;
        static readonly AutopilotProfile Spare = new AutopilotProfile();
        static FarmSettings Farm => P.Farm;
        static SeaBattleSettings Sea => P.Sea;
        static PickUpSettings Pick => P.PickUp;

        protected override VcoWindow Build()
        {
            var w = ScriptUi.Sheet("autopilot", "Autopilot", W, H, 192, 80);
            string[] tabNames = { "Killing Monsters", "Recovery", "Pick Up", "Sea battle" };
            float[] tabW = { 112, 80, 70, 80 };
            float tx = M;
            for (int i = 0; i < Tabs; i++)
            {
                int n = i;
                _tabs[i] = ScriptUi.Tab(w.transform, tx, ScriptUi.BodyTop, tabW[i], tabNames[i], () => ShowTab(n), "tab" + i);
                tx += tabW[i] + 2;
                w.Add("tab" + i, (RectTransform)_tabs[i].transform);
                _pages[i] = UiKit.Node(w.transform, "page" + i, 0, PageY, W, StatusY - PageY - 4);
            }
            UiKit.Image(w.transform, "tabRule", M, ScriptUi.BodyTop + 19, W - 2 * M, 1, UiStyle.White, ScriptUi.Rule);
            if (Cap.Profile == null) return w;
            BuildFarm(_pages[0]);
            BuildRecovery(_pages[1]);
            BuildPickUp(_pages[2]);
            BuildSea(_pages[3]);
            _status = ScriptUi.Label(w.transform, M, StatusY, W - 2 * M, "", new Color32(240, 220, 120, 255), TextAnchor.MiddleLeft, "lblStatus");
            float by = ScriptUi.BandY(H);
            foreach (var b in new[]
            {
                ScriptUi.Button(w.transform, M, by, 90, "Start farm", () => { if (Cap.StartFarm()) Hide(); }, "btnStartFarm",
                    "Fight the monsters around where you stand, by the Killing Monsters settings."),
                ScriptUi.Button(w.transform, M + 96, by, 110, "Start sea battle", () => { if (Cap.StartSeaBattle()) Hide(); }, "btnStartSea",
                    "At sea: hunt the ships the Sea battle settings allow."),
                ScriptUi.Button(w.transform, M + 212, by, 65, "Stop", () => Cap.Stop(), "btnStop", "Stop the running script."),
                ScriptUi.Button(w.transform, W - M - 100, by, 100, "Trade routes...", () => { Hide(); Ui.Panel<TradeRoutesPanel>().Show(); }, "btnRoutes",
                    "The trade route window (Ctrl+R)."),
            })
                w.Add(b.name, (RectTransform)b.transform);
            ShowTab(0);
            return w;
        }

        void Changed() => Cap.Touch();

        SettingsForm Form(RectTransform page)
        {
            var f = new SettingsForm(page, Col, Changed);
            f.Column(M, Col);
            _forms.Add(f);
            return f;
        }

        // ---- Killing Monsters (0.70 dlgAutoPlay page 1) + the farm's own settings -------------------------------------------

        void BuildFarm(RectTransform page)
        {
            var f = Form(page);
            f.Header("Active Attack");
            f.Toggle("Active Attack", () => Farm.ActiveAttack, v => Farm.ActiveAttack = v,
                "The farm looks for monsters to fight around the spot where it starts.\nOff: it only answers what attacks you (Passive Attack).");
            // 0.70's check box "Auto-Attack" [reborn-change: players took it for the auto play itself and wondered why only one kind was fought]
            f.Toggle("   Keep to one kind of monster", () => Farm.AttackLock, v => Farm.AttackLock = v,
                "0.70 calls this Auto-Attack. The farm fights only the kind selected when it starts, else the first kind it attacks, and leaves every other kind alone.\nOff: it fights every kind within its levels.");
            f.Stepper("Farming radius", () => Mathf.RoundToInt(Farm.Radius), v => Farm.Radius = v, 10, 200, 5, " m", "Only monsters within this distance of the spot where farming starts.");
            f.Stepper("Levels above yours", () => Farm.LevelsAbove, v => Farm.LevelsAbove = v, 0, 60, 1, "", "Highest monster level = your fighting level + this.");
            f.Stepper("Levels below yours (-1 = any)", () => Farm.LevelsBelow, v => Farm.LevelsBelow = v, -1, 60, 1);
            f.Choice("Attack first", new[] { TargetPriority.Nearest, TargetPriority.LowestLevel, TargetPriority.HighestLevel, TargetPriority.Weakest },
                new[] { "Nearest", "Lowest level", "Highest level", "Weakest" }, () => Farm.Priority, v => Farm.Priority = v);
            f.Stepper("Give up a target unhurt for", () => Farm.GiveUpSeconds, v => Farm.GiveUpSeconds = v, 0, 600, 10, " s",
                "A monster whose HP has not dropped for this long is left (out of reach, stuck); 0 = never. The 0.70 auto play used 60 s.");
            f.Toggle("Leave monsters other players fight", () => Farm.SkipTaken, v => Farm.SkipTaken = v);
            f.Toggle("Avoid packs (3 or more together)", () => Farm.AvoidGroups, v => Farm.AvoidGroups = v);
            f.Toggle("Use attack stunts and Heal", () => Farm.UseStunts, v => Farm.UseStunts = v);
            f.Toggle("Pick up loot (Pick Up tab)", () => Farm.Loot, v => Farm.Loot = v, "Take the spoils of the kills by the Pick Up filters, and goods lying around.");
            f.Column(RightX, Col);
            f.Header("Passive Attack");
            f.Toggle("Fight back when something attacks me", () => Farm.FightBack, v => Farm.FightBack = v,
                "Land targets only. While the farm runs: a monster that attacks you is fought, whatever its level.");
            f.Toggle("   also when no script runs", () => P.PassiveAttack, v => P.PassiveAttack = v,
                "While you play yourself: a monster that attacks you on land is fought back (as the 0.70 auto play's Passive Attack).");
            f.Header("Staying alive");
            f.Toggle("Drink medicine (Recovery tab)", () => Farm.UsePotions, v => Farm.UsePotions = v);
            f.Toggle("Rest between fights", () => Farm.Rest, v => Farm.Rest = v);
            f.Stepper("   rest below", () => Farm.RestBelow, v => Farm.RestBelow = v, 5, 95, 5, " % HP");
            f.Stepper("   rest until", () => Farm.RestUntil, v => Farm.RestUntil = v, 20, 100, 5, " % HP");
            f.Toggle("Run away when badly hurt", () => Farm.Flee, v => Farm.Flee = v);
            f.Stepper("   run below", () => Farm.FleeBelow, v => Farm.FleeBelow = v, 5, 80, 5, " % HP");
            f.Toggle("   run even with potions left", () => Farm.FleeWithPotions, v => Farm.FleeWithPotions = v);
            f.Toggle("Stop when knocked out", () => Farm.StopOnKnockOut, v => Farm.StopOnKnockOut = v);
            f.Stepper("Stop after kills (0 = never)", () => Farm.StopAfterKills, v => Farm.StopAfterKills = v, 0, 9999, 10);
            f.Stepper("Stop after minutes (0 = never)", () => Farm.StopAfterMinutes, v => Farm.StopAfterMinutes = v, 0, 600, 10);
        }

        // ---- Recovery (0.70 dlgAutoPlay page 2, the AutoRecover.ini rows) --------------------------------------------------

        const float SelX = M, SelW = 150, CordonX = M + 156, DrugX = CordonX + ScriptUi.ControlW + 4, DrugW = 156, IntervalX = W - M - ScriptUi.ControlW;

        void BuildRecovery(RectTransform page)
        {
            var gold = new Color32(240, 200, 90, 255);
            ScriptUi.Label(page, SelX, 0, SelW, "Selection", gold, TextAnchor.MiddleLeft, "hdrSelection");
            ScriptUi.Label(page, CordonX, 0, ScriptUi.ControlW, "Cordon", gold, TextAnchor.MiddleLeft, "hdrCordon");
            ScriptUi.Label(page, DrugX, 0, DrugW, "Medicine Selection", gold, TextAnchor.MiddleLeft, "hdrMedicine");
            ScriptUi.Label(page, IntervalX, 0, ScriptUi.ControlW, "Time Interval(sec)", gold, TextAnchor.MiddleLeft, "hdrInterval");
            UiKit.Image(page, "recRule", M, 21, W - 2 * M, 1, UiStyle.White, ScriptUi.Rule);
            (SupplyKind Kind, string Name, string Tip)[] rows =
            {
                (SupplyKind.Hp, "HP", "Medicine when HP falls below the cordon, at most once per interval (0.70 HP1)."),
                (SupplyKind.HpFirstAid, "HP FirstAid", "First-aid medicine below a lower cordon, with no interval (0.70 HP2)."),
                (SupplyKind.Sp, "SP", "Medicine when SP falls below the cordon, at most once per interval (0.70 MP1)."),
                (SupplyKind.SpFirstAid, "SP First Aid", "First-aid SP medicine below a lower cordon, with no interval (0.70 MP2)."),
                (SupplyKind.Special, "Special State", "A stimulant (special state) used once per interval, no cordon (0.70 BUFF)."),
                (SupplyKind.Other, "Other", "Another item used once per interval, no cordon (0.70 BUFF2)."),
                (SupplyKind.Hull, "Hull Durability", "At sea: a repair item when the hull falls below the cordon (0.70 SHIP)."),
                (SupplyKind.Sailors, "Wounded Sailor", "At sea: a sailor item when the fit crew falls below the cordon (0.70 SAILOR)."),
            };
            float y = 28;
            foreach (var row in rows)
            {
                var kind = row.Kind;
                SupplyRule R() => P.Rule(kind);
                _refresh.Add(ScriptUi.Check(page, SelX, y, SelW, row.Name, () => R().On, v => { R().On = v; Changed(); }, row.Tip, "chk " + row.Name));
                if (SupplyRule.HasCordon(kind))
                    _refresh.Add(ScriptUi.Spin(page, CordonX, y, () => R().BelowPercent, v => { R().BelowPercent = v; Changed(); }, 1, 100, 5, "%", "cordon " + row.Name));
                MedicineCombo(page, DrugX, y, DrugW, R, row.Name);
                if (!SupplyRule.IsFirstAid(kind))
                    _refresh.Add(ScriptUi.Spin(page, IntervalX, y, () => Mathf.RoundToInt((float)R().CooldownSeconds), v => { R().CooldownSeconds = v; Changed(); },
                        1, 36000, kind == SupplyKind.Special || kind == SupplyKind.Other ? 60 : 1, "s", "interval " + row.Name));
                y += 26;
            }
            y += 4;
            _refresh.Add(ScriptUi.Check(page, SelX, y, 300, "Open HP Auto-recovery", () => P.AutoRecover, v => { P.AutoRecover = v; Changed(); },
                "The rows above also run while you play yourself, during Harvest and on trade routes.\nThe farm uses them by \"Drink medicine\", the sea battle by \"Use repair and sailor items\".",
                "chkAutoRecover"));
            y += 28;
            ScriptUi.Paragraph(page, M, y, W - 2 * M, 30,
                "Cordon: the share of HP, SP, hull or fit crew below which the medicine is used (the 0.70 window took points). The medicines are the 0.70 auto play lists (window/Drug.ini); without the chosen one in the bag the others of its list are used.",
                UiStyle.TextDim, "note");
            _supplyInfo = ScriptUi.Label(page, M, y + 34, W - 2 * M, "", UiStyle.Text, TextAnchor.MiddleLeft, "lblSupplies");
        }

        /// <summary>The medicine of a row: "First in the bag" or one of the row's Drug.ini items, listed when it opens.</summary>
        void MedicineCombo(RectTransform page, float x, float y, float w, Func<SupplyRule> rule, string row)
        {
            Text caption = null;
            string[] Names(SupplyRule r)
            {
                var names = new List<string> { "First in the bag" };
                foreach (string key in r.Items) names.Add(ItemName(key));
                return names.ToArray();
            }
            void Show()
            {
                var r = rule();
                caption.text = string.IsNullOrEmpty(r.Selected) ? "First in the bag" : ItemName(r.Selected);
            }
            caption = ScriptUi.ComboFace(page, x, y, w, () =>
            {
                var r = rule();
                return (Names(r), string.IsNullOrEmpty(r.Selected) ? 0 : r.Items.IndexOf(r.Selected) + 1);
            }, i =>
            {
                var r = rule();
                r.Selected = i <= 0 || i > r.Items.Count ? "" : r.Items[i - 1];
                Changed();
                Show();
            }, "medicine " + row, out _);
            _refresh.Add(Show);
            Show();
        }

        static string ItemName(string key)
        {
            string s = UiText.Get(key);
            return string.IsNullOrEmpty(s) ? key : s;
        }

        // ---- Pick Up (0.70 dlgAutoPlay page 3) -----------------------------------------------------------------------------

        void BuildPickUp(RectTransform page)
        {
            var f = Form(page);
            f.Header("Pick Up");
            f.Toggle("Weight Warning Line", () => Pick.LoadCheck, v => Pick.LoadCheck = v,
                "Take nothing once the load reaches the line, except treasure map pieces.");
            f.Stepper("   alert at load", () => Pick.LoadLine, v => Pick.LoadLine = v, 10, 100, 5, " %", "Share of the most you can carry (the 0.70 window took a load value).");
            f.Header("Filter Looted Gear");
            f.Toggle("Loot Everything Except White Gear", () => Pick.SkipWhite, v => Pick.SkipWhite = v, "Leave equipment of the plain (white) quality.");
            f.Toggle("Loot Everything Except Green Gear", () => Pick.SkipGreen, v => Pick.SkipGreen = v, "Leave equipment of the green quality.");
            f.Toggle("Loot Everything Except Purple Gear", () => Pick.SkipPurple, v => Pick.SkipPurple = v, "Leave equipment of the purple quality.");
            f.Toggle("Leave heavy items", () => Pick.SkipHeavy, v => Pick.SkipHeavy = v, "Leave everything that has a weight (silver, weightless items and treasure map pieces are taken).");
            f.Toggle("Keep room in the bag", () => Pick.SafeMode, v => Pick.SafeMode = v,
                "Leave equipment when the equipment tab has 2 or fewer free slots, and usable goods and materials when the article tab has 4 or fewer (the 0.70 safe mode).");
            f.Header("Autoloot");
            f.Toggle("Open Autoloot", () => Pick.Always, v => Pick.Always = v,
                "Take the spoils of every kill also while you play yourself (no script running). The farm loots by its own \"Pick up loot\".");
            f.Column(RightX, Col);
            f.Header("How it works");
            f.Note("The spoils of a kill wait in the spoils window. The farm (and Open Autoloot) takes them by these filters; what a filter leaves stays in the window until the corpse is gone.", 64);
            f.Note("A full bag or the weight line leaves the item with the original notice in the status line.", 32);
        }

        // ---- Sea battle (OpenVCO) ------------------------------------------------------------------------------------------

        void BuildSea(RectTransform page)
        {
            var f = Form(page);
            f.Header("Tactics");
            f.Choice("Strategy", new[] { SeaStrategy.Broadside, SeaStrategy.Kite, SeaStrategy.Aggressive, SeaStrategy.Boarding, SeaStrategy.Defensive },
                new[] { "Broadside duel", "Kite at long range", "Aggressive / ram", "Boarding", "Defensive" }, () => Sea.Strategy, v => Sea.Strategy = v,
                "Broadside: circle at mid range, fire whenever a battery bears.\nKite: keep near the edge of gun range, open the distance when they close.\nAggressive: close in, ram with the Ram stunt.\nBoarding: close to grappling reach and board with the Grappling stunt (needs the stunt and a grappling hook); your crew fights theirs.\nDefensive: only answer ships that attack you.");
            f.Choice("Attack first", new[] { TargetPriority.Nearest, TargetPriority.LowestLevel, TargetPriority.HighestLevel, TargetPriority.Weakest },
                new[] { "Nearest", "Lowest level", "Highest level", "Most damaged" }, () => Sea.Priority, v => Sea.Priority = v);
            f.Stepper("Hunt radius (0 = only attackers)", () => Mathf.RoundToInt(Sea.HuntRadius), v => Sea.HuntRadius = v, 0, 800, 25, " m");
            f.Stepper("Levels above your Sea Battle", () => Sea.LevelsAbove, v => Sea.LevelsAbove = v, 0, 60, 1);
            f.Toggle("Ram when the Ram stunt is learned", () => Sea.Ram, v => Sea.Ram = v);
            f.Stepper("Board only with crew above", () => Sea.BoardMinCrew, v => Sea.BoardMinCrew = v, 0, 100, 5, " %");
            f.Toggle("Keep boarders at long range", () => Sea.AvoidBoarding, v => Sea.AvoidBoarding = v, "Raiding ships board: with a small crew every boarding is lost. They are fought from the edge of gun range (not with the Aggressive strategy).");
            f.Column(RightX, Col);
            f.Header("Staying afloat");
            f.Toggle("Avoid much stronger ships", () => Sea.AvoidStronger, v => Sea.AvoidStronger = v);
            f.Stepper("   stronger = levels above", () => Sea.AvoidAbove, v => Sea.AvoidAbove = v, 3, 60, 1);
            f.Stepper("Break off below hull", () => Sea.RetreatHull, v => Sea.RetreatHull = v, 0, 90, 5, " %");
            f.Stepper("Break off below sailors", () => Sea.RetreatSailors, v => Sea.RetreatSailors = v, 0, 90, 5, " %");
            f.Toggle("Use repair and sailor items (Recovery tab)", () => Sea.UseRepairItems, v => Sea.UseRepairItems = v);
            f.Header("Pirates' demands");
            f.Choice("Bribe", new[] { BribePolicy.Ask, BribePolicy.Fight, BribePolicy.Pay, BribePolicy.PayUpTo },
                new[] { "Ask me", "Always fight", "Always pay", "Pay up to the limit" }, () => Sea.Bribe, v => Sea.Bribe = v);
            f.Stepper("   bribe limit", () => Sea.MaxBribe, v => Sea.MaxBribe = v, 0, 1000000, 500, " silver");
            f.Stepper("Stop after ships sunk", () => Sea.StopAfterSinkings, v => Sea.StopAfterSinkings = v, 0, 999, 1, "", "Stop the sea battle after this many ships are sunk; 0 = never.");
        }

        void ShowTab(int n)
        {
            _tab = n;
            ScriptUi.CloseDropDown();
            foreach (var f in _forms) f.Refresh();
            foreach (var r in _refresh) r();
            for (int i = 0; i < _pages.Length; i++)
            {
                if (_pages[i] != null) _pages[i].gameObject.SetActive(i == n);
                if (_tabs[i] != null) ScriptUi.SelectTab(_tabs[i], i == n);
            }
        }

        protected override void OnShow()
        {
            foreach (var f in _forms) f.Refresh();
            foreach (var r in _refresh) r();
        }

        protected override void OnHide() => ScriptUi.CloseDropDown();

        public override void Tick()
        {
            if (Time.unscaledTime < _nextStatus) return;
            _nextStatus = Time.unscaledTime + 0.5f;
            if (_status != null)
            {
                string s = Cap.Status;
                var pilot = Cap.Pilot;
                string note = pilot == null ? "" : (pilot.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.Farm ? pilot.Farm.Looting : pilot.Helpers.Looting).LastNote ?? "";
                // the parts are translated one by one: no table knows the line as a whole
                _status.text = (s.Length == 0 && !Cap.Running ? "" : string.Format(Core.Loc.Tr(Cap.Running ? "Running: {0}" : "Last: {0}"), Core.Loc.Tr(s)))
                    + (_tab == 2 && note.Length > 0 ? "   " + string.Format(Core.Loc.Tr("Pick up: {0}"), Core.Loc.Tr(note)) : "");
            }
            if (_supplyInfo != null && _tab == 1 && Cap.Profile != null)
            {
                var pr = Cap.Profile;
                _supplyInfo.text = "In the bag:  HP " + Cap.InBag(pr.Rule(SupplyKind.Hp)) + ",  HP first aid " + Cap.InBag(pr.Rule(SupplyKind.HpFirstAid))
                    + ",  SP " + Cap.InBag(pr.Rule(SupplyKind.Sp)) + ",  SP first aid " + Cap.InBag(pr.Rule(SupplyKind.SpFirstAid))
                    + ",  repair " + Cap.InBag(pr.Rule(SupplyKind.Hull)) + ",  sailor " + Cap.InBag(pr.Rule(SupplyKind.Sailors));
            }
        }

        /// <summary>QA: switches the page (0 Killing Monsters, 1 Recovery, 2 Pick Up, 3 Sea battle).</summary>
        public void Tab(int n) => ShowTab(Mathf.Clamp(n, 0, Tabs - 1));
    }
}

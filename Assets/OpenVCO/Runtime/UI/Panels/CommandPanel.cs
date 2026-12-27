using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original Command Window (Ctrl+A, DlgCommand.xml at 675,114): tabs Interaction / On Land / At Sea show their
    /// page (CommPage 4 function rows, LandPage / SeaPage 2) with the action grid filled from the install's fun.ini with the original's enabled states (<see cref="CommandFunctions"/>), "Enable special Skills" shows active skills on their land or sea page, "Body Language"
    /// holds the 18 emotes of resource/ini/window/Action.ini (icons TEXTURES/interface/Action). Right-click an icon to use
    /// it (an emote sends "DoAction &lt;name&gt;" like the original client; the server's PlayAction animates it); drag a
    /// special skill onto the shortcut bar.
    /// </summary>
    public sealed class CommandPanel : UiPanel
    {
        public override bool RightSlot => true;
        const float Pitch = 37f;
        VcoWindow _w;
        /// <summary>DlgCommand.xml has one page per tab (CommPage / LandPage / SeaPage, all at 11,69) with its own grid rows:
        /// Interaction 4 function rows + 4 skill rows, On Land / At Sea 2 + 6, each with 2 emote rows. A tab shows its page.</summary>
        static readonly string[] PageNames = { "CommPage", "LandPage", "SeaPage" };
        readonly RectTransform[] _pages = new RectTransform[3];
        readonly List<ItemSlot>[] _pageActions = new List<ItemSlot>[3], _pageSkills = new List<ItemSlot>[3];
        List<ItemSlot> _actions = new List<ItemSlot>(), _skills = new List<ItemSlot>();
        int _tab = 1;

        public sealed class Emote { public string Name, Caption; public Sprite Icon; }
        static List<Emote> _emoteList;

        /// <summary>Action.ini: "n = 1 wave_1 Other_00000179 interface\Action\wave_1.tga 0,0,32,32 n".</summary>
        public static List<Emote> Emotes
        {
            get
            {
                if (_emoteList != null) return _emoteList;
                _emoteList = new List<Emote>();
                var ini = VcoIni.Load("ini/window/Action.ini");
                if (ini == null) return _emoteList;
                foreach (var s in ini.Sections)
                foreach (var e in s.Entries)
                {
                    if (e.Value == null || !int.TryParse(e.Key.Trim(), out _)) continue;
                    var parts = e.Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4) continue;
                    string file = parts[3].Replace('\\', '/');
                    while (file.Contains("//")) file = file.Replace("//", "/");
                    _emoteList.Add(new Emote
                    {
                        Name = parts[1],
                        Caption = EmoteCaption(parts[2]),
                        Icon = VcoUi.Sprites.File("TEXTURES/" + file),
                    });
                }
                // OpenVCO's own: the pipe (World/PlayerSmoke)
                _emoteList.Add(new Emote { Name = World.PlayerSmoke.Emote, Caption = OpenVCO.Core.Loc.Tr("Smoke"), Icon = SmokePicture() });
                return _emoteList;
            }
        }

        static Sprite SmokePicture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "emote smoke", wrapMode = TextureWrapMode.Clamp };
            var rows = OpenVCO.Formats.Actors.SmokeIcon.Draw(size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int o = ((size - 1 - y) * size + x) * 4;
                    px[y * size + x] = new Color32(rows[o], rows[o + 1], rows[o + 2], 255);
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
        }

        /// <summary>An emote's name: Action.ini gives only its key (Other_00000180); the English text is the key's section in
        /// Suspend.ini ("[Other_00000180] 0.item=Salute"), the hover box the 0.70 client shows. The text tables come next, and
        /// the key itself last (UI-05: the Body Language tooltips read "Other_00000180").</summary>
        internal static string EmoteCaption(string key)
        {
            string tip = SuspendTips.Render(key);
            if (!string.IsNullOrEmpty(tip)) return tip;
            string text = UiText.Get(key);
            return string.IsNullOrEmpty(text) ? key : text;
        }

        protected override VcoWindow Build()
        {
            _w = OpenXml("dlgCommand");
            if (_w == null) return null;
            _w.On("btRComm", () => SetTab(0));
            _w.On("btRLand", () => SetTab(1));
            _w.On("btRSea", () => SetTab(2));
            // the section titles are ImageBoxes 150 wide holding a smaller picture (subtitile_gamefun 86x19, _skill 80x12,
            // _act 80x14 in part002.tga): the original draws the picture at its own size from the box's top-left, so
            // stretching it to the box squashed the art and pushed "Game Features" under the Interaction tab
            NativeSize(_w.Find("gameFun"), _w.Definition, "gameFun");
            var list = Emotes;
            for (int p = 0; p < 3; p++)
            {
                var pageDef = Child(_w.Definition, PageNames[p]);
                var page = _w.Find(PageNames[p]);
                _pages[p] = page;
                _pageActions[p] = new List<ItemSlot>();
                _pageSkills[p] = new List<ItemSlot>();
                if (page == null || pageDef == null) continue;
                NativeSize(page.Find("gridSkill") as RectTransform, pageDef, "gridSkill");
                NativeSize(page.Find("gridAct") as RectTransform, pageDef, "gridAct");
                Grid(page, pageDef, "imggrid0", _pageActions[p]);
                // On Land: 0.70's two rows of gestures are full, ours take a third. The last of the six skill rows gives way, no
                // character has more than 45 skills for the land.
                bool third = p == 1 && list.Count > 18;
                Grid(page, pageDef, "imggrid1", _pageSkills[p], third ? 5 : 0);
                var emotes = new List<ItemSlot>();
                Grid(page, pageDef, "imggrid2", emotes, third ? 3 : 0);
                if (third)
                    foreach (string name in new[] { "gridAct", "imggrid2" })
                        if (page.Find(name) is RectTransform part) part.anchoredPosition += new Vector2(0f, Pitch);
                // the 0.70 client fills the Body Language grid of the On Land page only; Interaction and At Sea show it empty
                // (live 0.70 captures 2026-12-06, scratch-cmdwin070 o10-tab-int / o10-tab-sea)
                if (p != 1) continue;
                for (int i = 0; i < emotes.Count; i++)
                {
                    var slot = emotes[i];
                    if (i >= list.Count) { slot.Clear(); continue; }
                    var e = list[i];
                    slot.View = UiData.EmoteKind; // draggable onto the shortcut bar
                    slot.Set(e.Icon, 0, e.Name, e.Caption);
                    slot.ClickUses = true; // as the skills above: a click plays it, a drag puts it on the bar
                    slot.LeftClick = slot.RightClick = s => PlayEmote(e.Name);
                }
            }
            // the server's 3DCO function list (Force Attack) and a new pick change which icons are enabled
            Game.WorldController.SelectionFunctionsChanged += RefreshFunctions;
            Game.WorldController.Selected += _ => RefreshFunctions();
            // the sea toggles' state comes from the server (AutoCannon / AutoPickUp on the own object)
            Ui.Script += (cmd, _) => { if (ReadSeaToggles(cmd) && IsOpen) RefreshFunctions(); };
            return _w;
        }

        static OpenVCO.Formats.Ui.UiElement Child(OpenVCO.Formats.Ui.UiElement parent, string name)
        {
            if (parent == null) return null;
            foreach (var c in parent.Children)
                if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>An ImageBox at the size of its draw.ini picture (top-left kept).</summary>
        static void NativeSize(RectTransform rt, OpenVCO.Formats.Ui.UiElement parentDef, string name)
        {
            var def = Child(parentDef, name);
            var draw = def != null ? VcoUi.Library.Draws.Get(def.DrawDefault) : null;
            if (rt == null || draw == null || draw.Width <= 0 || draw.Height <= 0) return;
            rt.sizeDelta = new Vector2(draw.Width, draw.Height);
        }

        protected override void OnShow() => SetTab(UiData.AtSea ? 2 : 1);

        void RefreshFunctions()
        {
            if (_w != null && _w.gameObject.activeInHierarchy) SetTab(_tab);
        }

        /// <summary>Disabled functions are drawn red like the original's (UILogic_Main function states).</summary>
        static readonly Color DisabledTint = new Color(0.8f, 0.18f, 0.15f, 1f);

        /// <summary>The cells of one ImageGrid of a page: viewrow x viewcol at stepx / stepy (9 x 37 px in every grid).</summary>
        static void Grid(RectTransform page, OpenVCO.Formats.Ui.UiElement pageDef, string name, List<ItemSlot> into, int wanted = 0)
        {
            var g = page.Find(name);
            var def = Child(pageDef, name);
            if (g == null || def == null) return;
            int rows = wanted > 0 ? wanted : int.TryParse(def.Get("viewrow"), out int vr) ? vr : 2;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < 9; c++)
            {
                var slot = UiKit.Slot(g, c * Pitch, 2 + r * Pitch, 34, true, name + "_" + (r * 9 + c));
                slot.Index = r * 9 + c;
                into.Add(slot);
            }
        }

        public static void PlayEmote(string name)
        {
            var c = UiData.Client;
            if (c == null || string.IsNullOrEmpty(name)) return;
            c.DoAction(name);
            // play it at once on our own character; the server's PlayAction echo then finds it already running
            Game.WorldController.Instance?.ViewOf(c.World.Self.Id)?.PlayEmote(name);
        }

        void SetTab(int tab)
        {
            _tab = tab;
            for (int p = 0; p < 3; p++)
                if (_pages[p] != null) _pages[p].gameObject.SetActive(p == tab);
            if (_pageActions[tab] != null) { _actions = _pageActions[tab]; _skills = _pageSkills[tab]; }
            string[] tabs = { "btRComm", "btRLand", "btRSea" };
            for (int i = 0; i < 3; i++)
            {
                var img = _w.Find(tabs[i])?.GetComponent<Image>();
                if (img != null) img.color = i == tab ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            }
            var actions = new List<(Sprite, string, Action, string, bool)>();
            var disabled = new HashSet<int>();
            // the rows, icons, tooltips and enabled states of the original (fun.ini + UILogic_Main FunctionState RE, live 0.70
            // 2026-12-06, see CommandFunctions); a disabled icon is drawn red and says why (its tip, and when it is clicked)
            foreach (var f in CommandFunctions.All)
            {
                if (f.Row != tab || !CommandFunctions.Built(f)) continue;
                if (f.Compose && !CommandFunctions.ComposeLearned(f)) continue;
                bool on = CommandFunctions.Enabled(f);
                bool toggled = FunctionToggled(f.Name) || (f.Name == "AutoAim" && _autoAim);
                var icon = toggled && f.Photo2 != null ? CommandFunctions.Icon(f.Photo2, f.Rect2) : CommandFunctions.Icon(f.Photo, f.Rect);
                string tip = CommandFunctions.Tooltip(toggled && f.Suspend2 != null ? f.Suspend2 : f.Suspend, UiText.Get(f.Name));
                if (!on)
                {
                    disabled.Add(actions.Count);
                    tip += "\n<color=#ff8060>" + OpenVCO.Core.Loc.Tr(CommandFunctions.WhyNot(f)) + "</color>";
                }
                // every function can go onto the shortcut bar (Soldier96 rc6 UI-01); Discovery's left click used it already
                actions.Add((icon, tip, on ? ActionOf(f, icon) : () => (Ui.Screen as HudScreen)?.ShowPrompt(CommandFunctions.WhyNot(f)), f.Name, f.Name == CommandFunctions.Discovery));
            }
            if (tab == 0) actions.Add((VcoUi.Sprites.PetPortrait(3320205), "Pet management", () => Feeds.Send("PetWindow"), "PetWindow", true));
            if (tab == 1) actions.Add((Workshop.Icon(), Workshop.Tooltip(), () => Ui.Panel<WorkshopPanel>().Use(), Workshop.Function, true));
            // Swift Stride (ours, server ClientSession.SwiftStrideFunction): On Land row, draggable onto the land bar
            if (tab == 1) actions.Add((OpenVCO.Game.SwiftStride.Icon(), OpenVCO.Game.SwiftStride.Tooltip(false), OpenVCO.Game.SwiftStride.Toggle, OpenVCO.Game.SwiftStride.Function, false));
            // Lay mine (BBO-derived, server ClientSession.LayMineFunction): draggable onto the sea bar like the functions
            if (tab == 2)
            {
                if (World.MineAim.Unusable() != null) disabled.Add(actions.Count);
                actions.Add((World.MineAim.Icon(), World.MineAim.Tooltip(), World.MineAim.Toggle, World.MineAim.Function, false));
                // Throw (SHIP-14, server ClientSession.ThrowerFunction): the thrower of the second grappling cell
                if (World.ShipThrowerAction.Unusable() != null) disabled.Add(actions.Count);
                actions.Add((World.ShipThrowerAction.Icon(), World.ShipThrowerAction.Tooltip(), World.ShipThrowerAction.Use, World.ShipThrowerAction.Function, false));
                // Fish (ours, server ClientSession.FishHere): the offshore water's fishing, as the Harvest script's Gather step
                if (World.FishAction.Unusable() != null) disabled.Add(actions.Count);
                actions.Add((World.FishAction.Icon(), World.FishAction.Tooltip(), World.FishAction.Use, World.FishAction.Function, false));
            }
            for (int i = 0; i < _actions.Count; i++)
            {
                var slot = _actions[i];
                if (i >= actions.Count) { slot.Clear(); slot.LeftClick = null; slot.RightClick = null; continue; }
                var (icon, caption, act, shortcut, leftUses) = actions[i];
                // a drag puts the function on the shortcut bar (F1-F12); a left click does not pick it up, a right click uses it
                slot.View = UiData.CommandKind;
                slot.Draggable = true;
                slot.ClickUses = true;
                slot.Set(icon, 0, shortcut, caption + DragHint);
                slot.IconColor = disabled.Contains(i) ? DisabledTint : ToggleTint(shortcut);
                slot.LeftClick = leftUses ? _ => act() : null;
                slot.RightClick = s => act();
            }
            _signature = Signature();
            RefreshSkills();
        }

        bool _autoAim;

        /// <summary>The hover line under a function / skill / emote: how it gets onto the shortcut bar.</summary>
        static string DragHint => string.Format(OpenVCO.Core.Loc.Tr("\n<color={0}>Drag it onto the shortcut bar (F1-F12).</color>"), UiTooltip.Green);

        /// <summary>The function of that fun.ini name (the first row that has it), null when the install has none.</summary>
        public static CommandFunctions.Function FunctionNamed(string name)
        {
            foreach (var f in CommandFunctions.All) if (f.Name == name) return f;
            return null;
        }

        /// <summary>Icon and hover text of a function on the shortcut bar, as the Command window shows it.</summary>
        public static Sprite FunctionIcon(string name, out string tooltip)
        {
            var f = FunctionNamed(name);
            if (f == null) { tooltip = UiText.Get(name); return null; }
            bool toggled = FunctionToggled(f.Name);
            tooltip = CommandFunctions.Tooltip(toggled && f.Suspend2 != null ? f.Suspend2 : f.Suspend, UiText.Get(f.Name));
            return toggled && f.Photo2 != null ? CommandFunctions.Icon(f.Photo2, f.Rect2) : CommandFunctions.Icon(f.Photo, f.Rect);
        }

        /// <summary>The sea toggles' state (server ClientSession.SeaToggles): Auto fire (0.70 fun21 AutoCannon, its own "close"
        /// icon AutoCannonClose.tga while on; the client's auto battle fire counts too) and Pick Up (fun18, made a toggle).</summary>
        public static bool FunctionToggled(string name)
        {
            if (name == "AutoCannon") return Game.WorldController.AutoFire || _seaAutoFire;
            if (name == "Other_00000957") return _seaPickUp;
            return false;
        }

        static bool _seaAutoFire, _seaPickUp;

        /// <summary>Server script "SeaToggles &lt;autofire 0|1&gt; &lt;pickup 0|1&gt;"; true when it was one.</summary>
        public static bool ReadSeaToggles(ScriptCommand cmd)
        {
            if (cmd.Verb != "SeaToggles" || cmd.Words.Length < 2) return false;
            _seaAutoFire = cmd.Words[0] == "1";
            _seaPickUp = cmd.Words[1] == "1";
            return true;
        }

        /// <summary>Pick Up has one 0.70 icon only: while on it is drawn bright green-gold [OpenVCO].</summary>
        public static Color ToggleTint(string name)
            => name == "Other_00000957" && FunctionToggled(name) ? new Color(0.55f, 1f, 0.45f) : Color.white;

        /// <summary>Colour of a function's icon, the same in the Command window and on the shortcut bar: red while it can not be
        /// used (its production skill not learned included), else the toggle's own colour.</summary>
        public static Color FunctionTint(string name)
        {
            if (name == World.MineAim.Function) return World.MineAim.Unusable() == null ? Color.white : DisabledTint;
            // greyed while no thrower is fitted or it can not be thrown (TickCooldowns re-tints the bar every 0.25 s)
            if (name == World.FishAction.Function) return World.FishAction.Unusable() == null ? Color.white : DisabledTint;
            if (name == World.ShipThrowerAction.Function) return World.ShipThrowerAction.Unusable() == null ? Color.white : DisabledTint;
            var f = FunctionNamed(name);
            return f != null && (!CommandFunctions.Enabled(f) || f.Compose && !CommandFunctions.ComposeLearned(f)) ? DisabledTint : ToggleTint(name);
        }

        /// <summary>A function used from the shortcut bar (F key or click): the Command window's action, with its enabled
        /// state and the compose icons' production skill checked first.</summary>
        public static void UseFunction(GameUi ui, string name)
        {
            var f = FunctionNamed(name);
            var hud = ui.Screen as HudScreen;
            if (f == null) { hud?.ShowPrompt(UiText.Get(name) + ": not available."); return; }
            if (f.Compose && !CommandFunctions.ComposeLearned(f)) { hud?.ShowPrompt("You have not learned " + UiText.Skill(f.Command) + "."); return; }
            if (!CommandFunctions.Enabled(f)) { hud?.ShowPrompt(CommandFunctions.WhyNot(f)); return; }
            ui.Panel<CommandPanel>().ActionOf(f, CommandFunctions.Icon(f.Photo, f.Rect))();
        }

        static Func<Entity, bool> _repair;

        /// <summary>The Repair function is on the cursor: the next own article clicked, in the bag or worn, is mended.</summary>
        public static bool Repairing => _repair != null && Game.WorldController.ClickSwitch == _repair;

        /// <summary>"Repair view view index": the article's own view first means no shop and no stall [RE wn_3dwnd 1017d9b0].</summary>
        public static void RepairOwn(ItemSlot cell)
        {
            Game.WorldController.EndClickSwitch();
            UiData.Client?.RepairItem(cell.View, cell.View, cell.Index);
        }

        /// <summary>What a function icon does (funN.command; the client-side ones as the original handles them).</summary>
        Action ActionOf(CommandFunctions.Function f, Sprite icon)
        {
            var c = UiData.Client;
            var wc = Game.WorldController.Instance;
            Entity Target() => c != null && Ui.TargetId != 0 ? c.World.Find(Ui.TargetId) : null;
            void Prompt(string s) => (Ui.Screen as HudScreen)?.ShowPrompt(s);
            void Info(string s) => (Ui.Screen as HudScreen)?.AddLine("<color=#ffff00>[Prompt]" + s + "</color>");
            // the original sends the command word with the selected object at 0x16 (Team, Friend, Exchange ...)
            void Send(string word) { var t = Target(); c?.Command(word, t != null ? t.Id : 0); }
            if (f.Compose) return () => Ui.Panel<WorkshopPanel>().Open(f.Command);
            switch (f.Name)
            {
                case "IDName00006821":
                    return () =>
                    {
                        var t = Target();
                        if (t == null || t.Category != EntityCategory.Player) Prompt("Select a player first.");
                        else c?.RequestTrade(t.Id);
                    };
                case "IDName00006819": return () => c?.LeaveTeam();
                case "IDName00006823": return () => Ui.Panel<BoothPanel>().Show();
                case "IDName00006822":
                    // the icon becomes the cursor, the next click on an own article mends it, a right click on the world cancels
                    return () =>
                    {
                        if (Repairing) { Game.WorldController.EndClickSwitch(); return; }
                        _repair = e => false;
                        Game.WorldController.BeginClickSwitch(icon, _repair);
                        GameUi.ShowCharacter(Ui);
                        Prompt("Click an article you can make yourself, in your bag or on your character. Right-click the ground to cancel.");
                    };
                case "IDName00006817":
                    // fun.ini SetClickSwitch: the icon becomes the cursor, the next click on a target acts, a right click cancels
                    return () => Game.WorldController.BeginClickSwitch(icon, e => { if (e == null) return false; wc?.ForceAttack(e.Id); return true; });
                case "IDName00006825":
                    return () => { var t = Target(); if (t == null) Prompt("Please select an object first."); else wc?.ForceAttack(t.Id); };
                case CommandFunctions.Discovery: return () => AskExplore(Ui);
                case "scan":
                    // 0.70: the icon becomes the cursor and the next left click searches (Suspend.ini "Left-click to search")
                    return () =>
                    {
                        Game.WorldController.BeginClickSwitch(icon, e => { c?.SearchHere(); return true; });
                        Prompt("Now left-click the ground: you search the place where you stand. Right-click cancels.");
                    };
                case "AutoCannon":
                    // the auto-fire toggle (shortcut bar / Command window): the server fires each loaded battery at an enemy in
                    // its arc, no selection needed (server ClientSession.SeaToggles; it says "Open / Close automatically fire").
                    // Off also stops the client's own auto fire (auto battle), so one click always silences the guns.
                    return () =>
                    {
                        bool on = !FunctionToggled("AutoCannon");
                        if (!on && Game.WorldController.AutoFire) wc?.SetAutoFire(false, 0);
                        c?.Command(on ? "AutoCannon 1" : "AutoCannon 0");
                        RefreshFunctions();
                    };
                case "AutoAim": return () => { _autoAim = !_autoAim; c?.Command("AutoAim"); RefreshFunctions(); };
                case "AutoPath": return () => Ui.Panel<FindNpcPanel>().Show();
                default:
                    return () => Send(f.Command.Length > 0 ? f.Command : f.Name);
            }
        }

        // UniqueSkill.Value is the 0.70 command grid, not the skill level.
        // Only active skills go here. Keep the original table row for UseUniqueSkill
        // and the key for shortcuts, even if earlier rows are hidden or repeated.
        readonly HashSet<string> _shownSkills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void RefreshSkills()
        {
            var t = UiData.Table("UniqueSkill");
            int used = 0;
            _shownSkills.Clear();
            if (t != null && _tab != 0)
            {
                for (int i = 0; i < t.Rows.Count && used < _skills.Count; i++)
                {
                    int grid = UiData.CellInt(t.Rows[i], t, "Value");
                    if (grid == 0 || (grid == 1 ? 1 : 2) != _tab) continue;
                    string name = UiData.Cell(t.Rows[i], t, "Name");
                    if (string.IsNullOrEmpty(name) || !_shownSkills.Add(name)) continue;
                    int row = i;
                    var slot = _skills[used++];
                    slot.View = UiData.SkillKind;
                    slot.Set(UiData.SkillIcon(name), 0, name, SuspendTips.Special(name, UiData.CellInt(t.Rows[i], t, "Level")) + DragHint);
                    slot.ClickUses = true; // a plain click picked it up onto the cursor (Cod 2026-12-24); a drag still does
                    slot.LeftClick = slot.RightClick = s => GameUi.Instance?.CastSkill(row);
                }
            }
            for (int i = used; i < _skills.Count; i++)
            {
                _skills[i].Clear();
                _skills[i].LeftClick = _skills[i].RightClick = null;
            }
        }

        public static void AskExplore(GameUi ui)
        {
            var c = UiData.Client;
            if (c == null || c.World.SceneId / 1000 != 1000 || !UiData.AtSea) return;
            if (Game.WorldController.Instance != null && Game.WorldController.Instance.Exploring)
            {
                (ui.Screen as HudScreen)?.ShowPrompt("Your sailors are still exploring.");
                return;
            }
            int sailors = c.World.Self.Int("NumSailor");
            if (sailors <= 0)
            {
                (ui.Screen as HudScreen)?.ShowPrompt("You have no healthy sailors to send.");
                return;
            }
            int scene = c.World.SceneId;
            ui.Panel<QuantityPanel>().AskExplore(sailors, n =>
            {
                if (UiData.Client == c && c.World.SceneId == scene && UiData.AtSea)
                    c.Command(FormattableString.Invariant($"Explore {n}"));
            });
        }

        public override void Refresh()
        {
            if (_w == null) return;
            RefreshSkills();
            RefreshFunctions();
        }

        float _nextFunctions;

        /// <summary>The team table, AutoDrive, the scene (maptype) and skill levels change the function states as well:
        /// re-read twice a second while the window is open.</summary>
        public override void Tick()
        {
            if (_w == null || !_w.gameObject.activeInHierarchy || Time.unscaledTime < _nextFunctions) return;
            _nextFunctions = Time.unscaledTime + 0.5f;
            // rebuild only when a state changed (a rebuild drops the hover tooltip)
            string sig = Signature();
            if (sig != _signature) SetTab(_tab);
        }

        string _signature = "";

        string Signature()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(_tab).Append(Game.WorldController.AutoFire ? 'F' : 'f').Append(_autoAim ? 'A' : 'a');
            if (_tab == 2) sb.Append(World.MineAim.Unusable() ?? "+").Append(World.MineAim.MineCount);
            foreach (var f in CommandFunctions.All)
            {
                if (f.Row != _tab) continue;
                if (f.Compose && !CommandFunctions.ComposeLearned(f)) continue;
                sb.Append(f.Index).Append(CommandFunctions.Enabled(f) ? '+' : '-');
            }
            return sb.ToString();
        }
    }
}

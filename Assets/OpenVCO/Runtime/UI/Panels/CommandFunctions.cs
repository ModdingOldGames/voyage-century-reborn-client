using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The Command Window functions as the 0.70 client builds them (RE of UILogic_Main, checked live 2026-12-06 against the
    /// original, VCO/audit AUDIT 110): every funN of resource/ini/window/fun.ini in index order until a funN.photo is missing;
    /// funN.Sea puts it in the At Sea row, funN.All in the Interact row, neither in the On Land row; fun24 getrich, fun25
    /// getcons, fun33 fish, fun36 AutoRecover, fun37 AutoCollect are never added, fun38 Blog only without WebLink.ini
    /// [AgentMode] mode = aborad (the 0.70 install has it, so no Blog); funN.commandtype = 1 (the compose icons) only while
    /// the Skill table holds that production skill with a level above 0. Icon funN.photo (whole 32x32), tooltip the
    /// Suspend.ini section funN.Suspend, toggles (photo2 / Suspend2) for AutoCannon and AutoAim.
    /// Enabled states (UILogic_Main FunctionState, keyed by funN.name; anything not listed is enabled):
    /// Make Team = 3DCO function 9, Leave Team = the Team table has rows, Friend-making = 8, Exchange = 7,
    /// Set sail = state 1/2 and AutoDrive &lt;= 0, Cast anchor = state 1/2 and AutoDrive &gt; 0, the six compose icons and
    /// Set a Booth = state 0, Rest = state 0/4, Force Attack at Sea = 6 and state not 0/4, Force Attack on Land = 6 and
    /// state 0/4/6, Discovery = state 3, AutoCannon = state not 0/4, Extort (OceanRob) = state 3 + 6 + a skill above
    /// level 30 + a selected object of kind 105, disposal = (Type 1 or SceneKind 18) and S/SailColor 1; the state is the
    /// scene's map ini maptype (0 land, 1 offshore, 2 instance seas, 3 high seas, 6 1016014). AskAssistWar was disabled
    /// until a player was selected [observed live; its rule is outside the RE'd function].
    /// </summary>
    public static class CommandFunctions
    {
        public const string Discovery = "IDName00006828";
        public sealed class Function
        {
            public int Index;
            public int Row; // 0 Interact, 1 On Land, 2 At Sea
            public string Name, Command, Suspend, Suspend2, Photo, Photo2, Rect, Rect2;
            public bool Compose, ClickSwitch;
        }

        static List<Function> _all;

        static readonly HashSet<int> NeverAdded = new HashSet<int> { 0x18, 0x19, 0x21, 0x24, 0x25 };

        public static List<Function> All
        {
            get
            {
                if (_all != null) return _all;
                _all = new List<Function>();
                var ini = UiText.IniOf("fun.ini");
                if (ini == null) return _all;
                var g = ini.Global;
                bool aborad = AgentModeAborad();
                for (int i = 0; i < 128; i++)
                {
                    string p = "fun" + i.ToString(CultureInfo.InvariantCulture) + ".";
                    string photo = g.Get(p + "photo");
                    if (photo == null) break;
                    if (NeverAdded.Contains(i) || (i == 0x26 && aborad)) continue;
                    _all.Add(new Function
                    {
                        Index = i,
                        Row = g.HasFlag(p + "Sea") ? 2 : g.HasFlag(p + "All") ? 0 : 1,
                        Name = (g.Get(p + "name") ?? "").Trim(),
                        Command = (g.Get(p + "command") ?? "").Trim(),
                        Suspend = (g.Get(p + "Suspend") ?? "").Trim(),
                        Suspend2 = g.Get(p + "Suspend2")?.Trim(),
                        Photo = photo.Trim(),
                        Photo2 = g.Get(p + "photo2")?.Trim(),
                        Rect = g.Get(p + "rect")?.Trim(),
                        Rect2 = g.Get(p + "rect2")?.Trim(),
                        Compose = g.GetInt(p + "commandtype", 0) == 1,
                        ClickSwitch = g.HasFlag(p + "SetClickSwitch"),
                    });
                }
                return _all;
            }
        }

        static bool AgentModeAborad()
        {
            try
            {
                string path = System.IO.Path.Combine(Rendering.VcoAssets.Instance.Locator.ClientRoot, "WebLink.ini");
                if (!System.IO.File.Exists(path)) return false;
                string mode = IniFile.Load(path).Get("AgentMode", "mode");
                return string.Equals(mode?.Trim(), "aborad", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        /// <summary>funN.photo cut by funN.rect (interface\part31.tga is an atlas; the function pictures are 32x32 files).</summary>
        public static Sprite Icon(string photo, string rect)
        {
            if (string.IsNullOrEmpty(photo)) return null;
            string rel = photo.Replace('\\', '/');
            var r = (rect ?? "").Split(',');
            if (rel.StartsWith("interface/", StringComparison.OrdinalIgnoreCase) && rel.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) && r.Length == 4
                && int.TryParse(r[0].Trim(), out int l) && int.TryParse(r[1].Trim(), out int t) && int.TryParse(r[2].Trim(), out int w) && int.TryParse(r[3].Trim(), out int h))
            {
                var s = VcoUi.Sprites.Sub(rel.Substring(10, rel.Length - 14), l, t, l + w, t + h);
                if (s != null) return s;
            }
            return VcoUi.Sprites.File("TEXTURES/" + rel);
        }

        /// <summary>Scene state of the function rules: the map ini maptype of the current scene.</summary>
        public static int State
        {
            get
            {
                var c = UiData.Client;
                if (c == null) return 0;
                var ini = UiText.IniOf("map/" + c.World.SceneId + ".ini");
                return ini != null ? ini.Global.GetInt("maptype", 0) : (UiData.AtSea ? 1 : 0);
            }
        }

        static int Target => GameUi.Instance != null ? GameUi.Instance.TargetId : 0;

        static bool Fn(int f) => Game.WorldController.HasFunction(Target, f);

        /// <summary>Force Attack: allowed by the server's list for a clicked target; one chosen with TAB has no list yet, the server then answers
        /// the attack itself.</summary>
        static bool MayAttack
        {
            get
            {
                if (Fn(Game.WorldController.FunctionForceAttack)) return true;
                if (Target == 0 || Target == Game.WorldController.FunctionTarget) return false;
                var e = UiData.Client?.World.Find(Target);
                return e != null && e.Int("Dead") == 0 && e.Int("SelectState") != Game.WorldController.FriendlySelectState
                    && (World.Foes.IsFoe(e) || e.Category == EntityCategory.Ship || e.Category == EntityCategory.Player || e.IsCityGuard);
            }
        }

        static int Self(string key)
        {
            var c = UiData.Client;
            return c != null ? c.World.Self.Int(key) : 0;
        }

        static bool InTeam => (UiData.Table("Team")?.Rows.Count ?? 0) > 0;

        static bool SkillAbove30
        {
            get
            {
                var t = UiData.Table("Skill");
                if (t == null) return false;
                foreach (var row in t.Rows) if (UiData.CellInt(row, t, "Level") > 30) return true;
                return false;
            }
        }

        static bool PlayerSelected => SelectedPlayer != null;

        static Entity SelectedPlayer
        {
            get
            {
                var c = UiData.Client;
                var e = c != null && Target != 0 ? c.World.Find(Target) : null;
                return e != null && e.Category == EntityCategory.Player && e.Id != c.World.Self.Id ? e : null;
            }
        }

        /// <summary>Why the selected player cannot be invited, traded with or befriended (the server's rules, ClientSession.SelectionFunctionsFor).</summary>
        static string NotWith(Entity player, string function)
        {
            string Named(string template) => Core.Loc.Tr(template).Replace("{0}", player.Name);
            switch (function)
            {
                case "IDName00006520":
                    if (player.Int("TeamNum") != 0) return Named(player.Int("TeamNum") == Self("TeamNum") ? "{0} is in your team already." : "{0} is already in a team.");
                    if (!InTeam) return null;
                    var team = UiData.Table("Team");
                    return UiData.Cell(team.Rows[0], team, "Name") != UiData.Client.World.Self.Name ? "Only the team leader can invite players." : "The team is full.";
                case "IDName00006820": return Named("{0} is already your friend.");
                default: return Named("{0} is busy with a trade or a stall.");
            }
        }

        static bool SelfUnderWay
        {
            get
            {
                var self = UiData.Client?.World.Self;
                return self != null && self.IsMoving(OpenVCO.Client.GameClient.Now);
            }
        }

        public static bool Enabled(Function f)
        {
            int s = State;
            switch (f.Name)
            {
                case "IDName00006520": return Fn(9);
                case "IDName00006819": return InTeam;
                case "IDName00006820": return Fn(8);
                case "IDName00006821": return Fn(7);
                // ours: on the high seas (3) too, and the anchor also for a ship under way to a clicked point
                case "IDName00006826": return Self("AutoDrive") <= 0 && (s == 1 || s == 2 || s == 3);
                case "IDName00006827": return (Self("AutoDrive") > 0 || SelfUnderWay) && (s == 1 || s == 2 || s == 3);
                case "SKILL_FOUNDRY": case "SKILL_SHIPBUILDING": case "SKILL_ALCHEMY":
                case "SKILL_SEWING": case "SKILL_MINING": case "SKILL_LUMBER":
                case "IDName00006823":
                    return s == 0;
                case "IDName00006824": return s == 0 || s == 4;
                case "IDName00006822": return true;
                case "IDName00006825": return MayAttack && s != 0 && s != 4;
                case "IDName00006817": return MayAttack && (s == 0 || s == 4 || s == 6);
                case Discovery: return s == 3;
                case "AutoCannon": return s != 0 && s != 4;
                case "OceanRob": return s == 3 && Fn(6) && SkillAbove30 && SelectedKind == 105;
                case "disposal": return (Self("Type") == 1 || Self("SceneKind") == 18) && Self("S/SailColor") == 1;
                case "AskAssistWar": return PlayerSelected;
                case "PortBrowser": return false; // drawn disabled in the original 0.70 (no guild colony; its enabler is not in the RE'd function)
                default: return true;
            }
        }

        /// <summary>Functions of fun.ini whose feature this game does not have: masters and apprentices, the item mall, guild war
        /// assistance, the message book, the port list, the war report, automatic aiming, extortion and stolen goods. The
        /// server only answered "not available", so the window leaves them out (Cod 2026-12-24 UI-08: "half of it is not
        /// working"). A feature that gets built is taken off this list.</summary>
        static readonly HashSet<string> NotBuilt = new HashSet<string>
        {
            "Division", "Prentice", "getteacher", "StoreBuy", "AskAssistWar", "ListAssist", "Other_00000958", "PortBrowser", "War", "AutoAim", "OceanRob", "disposal",
        };

        public static bool Built(Function f) => !NotBuilt.Contains(f.Name);

        /// <summary>Why a red function does nothing now, in one line; null when it is enabled.</summary>
        public static string WhyNot(Function f)
        {
            if (Enabled(f)) return null;
            int s = State;
            switch (f.Name)
            {
                case "IDName00006520": case "IDName00006820": case "IDName00006821":
                    return SelectedPlayer is { } player && NotWith(player, f.Name) is string why ? why : "Select a player first.";
                case "IDName00006819": return "You are not in a team.";
                case "IDName00006826": return s == 1 || s == 2 || s == 3 ? "The ship is already sailing." : "This works at sea only.";
                case "IDName00006827": return s == 1 || s == 2 || s == 3 ? "The ship is already at anchor." : "This works at sea only.";
                case "IDName00006825": return s == 0 || s == 4 ? "This works at sea only." : "Choose a target first: press TAB or click it.";
                case "IDName00006817": return s == 0 || s == 4 || s == 6 ? "Choose a target first: press TAB or click it." : "This works on land only.";
                case Discovery: return "This works on the high seas only.";
                case "AutoCannon": return "This works at sea only.";
                default: return "This works on land only.";
            }
        }

        /// <summary>The selected object's kind as OceanRob tests it (0x69); the server sends none, so 0.</summary>
        static int SelectedKind
        {
            get
            {
                var c = UiData.Client;
                var e = c != null && Target != 0 ? c.World.Find(Target) : null;
                return e != null ? e.Int("ObjKind") : 0;
            }
        }

        /// <summary>Compose icons appear only for a production skill the Skill table holds above level 0.</summary>
        public static bool ComposeLearned(Function f)
        {
            var t = UiData.Table("Skill");
            if (t == null) return false;
            foreach (var row in t.Rows)
                if (UiData.Cell(row, t, "Name") == f.Command && UiData.CellInt(row, t, "Level") > 0) return true;
            return false;
        }

        public static string Tooltip(string suspend, string fallback)
        {
            string tip = SuspendTips.Render(suspend, SuspendTips.SelfProp);
            string how = How(fallback, suspend);
            if (!string.IsNullOrEmpty(tip)) return tip + how;
            return "<color=" + UiTooltip.Yellow + ">" + (UiText.Get(suspend) is var t && t != suspend ? t : fallback) + "</color>" + how;
        }

        /// <summary>What two functions of 0.70 do here in one click (0.70 wanted a second click, on the target or the ground).</summary>
        static string How(string name, string suspend)
        {
            if (suspend == "scan") return "\n" + Core.Loc.Tr("Searches at once where you stand: for treasure near a map's cross, else for what the district gives.");
            return name == UiText.Get("IDName00006817") || name == UiText.Get("IDName00006825") ? "\n" + Core.Loc.Tr("Attacks the chosen target. TAB chooses the nearest one, TAB again the next.") : "";
        }
    }
}

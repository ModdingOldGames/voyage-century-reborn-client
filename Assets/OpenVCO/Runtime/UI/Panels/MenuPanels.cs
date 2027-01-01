using OpenVCO.Client;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>System menu (the wheel's system button / Esc): settings, debug screens, log out (AskLogout), exit (dlgExit).</summary>
    public sealed class SystemMenuPanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("systemMenu", "System", 220, 250);
            float y = 40;
            void Add(string caption, System.Action a) { UiKit.Button(w.transform, 30, y, 160, 26, caption, a, caption); y += 34; }
            Add("Return to game", Hide);
            Add("Settings", () => { Hide(); Ui.Panel<SettingsPanel>().Show(); });
            Add("Debug screens (F12)", () => { GameFlow.DevGui = !GameFlow.DevGui; Hide(); });
            Add("Log out", () => { Hide(); Client?.AskLogout(); });
            Add("Exit game", () => { Hide(); Ui.Panel<ExitPanel>().Show(); });
            return w;
        }
    }

    /// <summary>The original exit question (DlgExit.xml).</summary>
    public sealed class ExitPanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgExit", centre: true);
            if (w == null) w = UiKit.Panel("dlgExit", "Exit the game?", 298, 151);
            w.On("btnOK", () => { Hide(); Ui.Flow.Quit(); });
            w.On("btnCancel", Hide);
            return w;
        }
    }

    /// <summary>Command menu (the wheel's command button): every game window in one place.</summary>
    public sealed class CommandMenuPanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            // captions name the original's real hotkeys (GameUi.Hotkeys); windows without one get none (the old single-letter
            // hints "(I)", "(N)"... named keys that never did anything)
            var w = UiKit.Panel("commandMenu", "Commands", 300, 330, 714, 270);
            int i = 0;
            void Add(string caption, System.Action a)
            {
                var b = UiKit.Button(w.transform, 14 + (i % 2) * 138, 40 + (i / 2) * 32, 132, 26, caption, () => { a(); }, caption);
                var t = b.GetComponentInChildren<Text>();
                if (t != null) { t.resizeTextForBestFit = true; t.resizeTextMinSize = 9; t.resizeTextMaxSize = t.fontSize; }
                i++;
            }
            Add("Character (Ctrl+C)", () => GameUi.ToggleCharacter(Ui));
            Add("Skills", () => Ui.Panel<SkillPanel>().Toggle());
            Add("Logbook (Ctrl+F)", () => Ui.Panel<QuestLogPanel>().Toggle());
            Add("Overall map (Ctrl+M)", () => SceneMapPanel.Toggle(Ui));
            Add("Sea chart", () => Ui.Panel<WorldMapPanel>().Toggle());
            Add("Ship (Ctrl+Z)", () => Ui.Panel<FleetPanel>().Toggle());
            Add("Friends", () => Ui.Panel<FriendsPanel>().Toggle());
            Add("Interact (Ctrl+X)", () => Ui.Panel<PartyPanel>().Toggle());
            Add("Guild", () => Ui.Panel<GuildPanel>().Toggle());
            Add("Mail", () => Ui.Panel<MailPanel>().Toggle());
            Add("Search here", () => Client?.SearchHere());
            Add("Sit / stand", () => Client?.Command("AskSit"));
            Add("Walk / run", () => { var c = Client; if (c != null) c.SetWalking(c.World.Self.Int("IsRun") != 0); });
            Add("Return home", () => Client?.Command("GoHome"));
            Add("Sail off / land", () => WorldController.Instance?.DevSail());
            Add("Close", Hide);
            return w;
        }
    }

    /// <summary>Online Help (Ctrl+G, DlgCS.xml): "Voyage Century Online Help" with GM instant help / Check Material Region /
    /// Players' community and Next / Cancel. The remake shows the controls under "Check Material Region".</summary>
    public sealed class HelpPanel : UiPanel
    {
        VcoWindow _w;

        protected override VcoWindow Build()
        {
            _w = OpenXml("dlgCS");
            if (_w == null) return UiKit.Panel("helpPanel", "Voyage Century Online Help", 360, 360);
            foreach (var n in new[] { "btnCancel", "btnClose", "btnQuit" }) _w.On(n, Hide);
            foreach (var n in new[] { "btnNext", "btnOk", "btnOK" }) _w.On(n, () => { Hide(); Ui.Panel<ControlsHelpPanel>().Show(); });
            return _w;
        }
    }

    /// <summary>Controls and hotkeys of this client (as the original: left select / drag camera, right move).</summary>
    public sealed class ControlsHelpPanel : UiPanel
    {
        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("controlsHelp", "Voyage Century Online Help", 360, 470);
            UiKit.Label(w.transform, 18, 38, 324, 410,
                Core.Loc.Page("<color=#ffd66e>Mouse</color>  left-click selects (talk to NPCs, attack monsters and ships), left-drag turns the camera, right-click walks or sails there; the wheel zooms. Control Panel > OPERATION remaps the buttons.\n" +
                "<color=#ffd66e>Camera keys</color>  Left/Right arrows turn, W/Up and S/Down move in and out, Shift + wheel tilts. On the world map Home brings the usual view back.\n" +
                "<color=#ffd66e>At sea</color>  Left/Right arrows steer the ship while held, also at anchor; Up/Down set the sails higher or lower; auto fire stays on; Shift + arrows move the camera. Right-click the sea chart to sail to any point.\n" +
                "<color=#ffd66e>Conversations</color>  1-9 choose an answer, or arrows and Enter; PageUp/PageDown scroll a long text, Esc goes back.\n" +
                "<color=#ffd66e>Chat</color>  Enter to type; Ctrl+2 private, Ctrl+3 cities, Ctrl+4 guild, Ctrl+5 team.\n" +
                (OpenVCO.World.WeaponsAway.Places ? "<color=#ffd66e>Weapons</color>  Z puts them away or takes them in hand.\n" : "") +
                "<color=#ffd66e>Shortcut bar</color>  F1..F12, PageUp/PageDown change the page.\n\n" +
                "<color=#ffd66e>Windows</color>  Ctrl+C character, Ctrl+A commands and emotes, Ctrl+Z ship, Ctrl+X interaction, Ctrl+F logbook, Ctrl+M overall map, Ctrl+G Codex, Ctrl+Q Control Panel, Alt+X exit, Esc closes the top window.\n" +
                "<color=#ffd66e>Screenshots</color>  F12 or PrintScreen.\n" +
                "<color=#ffd66e>Development</color>  Ctrl+Shift+F12 debug screens."),
                12, UiStyle.Text, TextAnchor.UpperLeft, "text", true);
            return w;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Ui;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The chat's faces and its input line (UI/ChatFaces).</summary>
    static class ChatChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            int Wide(char c) => c == ' ' ? 3 : 7;
            check(Enumerable.Range(0, ChatFaces.Count).All(i => ChatFaces.Has("a " + ChatFaces.Code(i) + " b")) && !ChatFaces.Has("at 10:1:30") && !ChatFaces.Has(":f0: :f34: :fx: :f") && !ChatFaces.Has(null), "chat faces: every code is known, nothing else is taken for one");
            check(ChatFaces.Words("Hello :f3: there:f12:") == "Hello  there" && ChatFaces.Words(":f1:") == "" && ChatFaces.Words("plain") == "plain", "chat faces: a balloon has the words alone");
            var random = new Random(1229);
            bool inside = true, all = true, apart = true, kept = true;
            for (int round = 0; round < 3000; round++)
            {
                var words = Enumerable.Range(0, random.Next(1, 25)).Select(_ => random.Next(3) == 0 ? ChatFaces.Code(random.Next(ChatFaces.Count)) : new string('m', random.Next(1, random.Next(8) == 0 ? 60 : 12))).ToList();
                string line = "<color=#fff1da>[Normal]Me:" + string.Join(random.Next(2) == 0 ? " " : "", words) + "</color>";
                var places = new List<ChatFaces.Placed>();
                string laid = ChatFaces.Lay(line, Wide, 262, places);
                string shown = laid.Replace("<color=#fff1da>", "").Replace("</color>", "");
                var rows = shown.Split('\n');
                inside &= rows.All(r => r.TrimEnd(' ').Sum(Wide) <= 262) && places.All(p => p.X >= 0 && p.X + 20 <= 262 + 2 && p.Line < rows.Length);
                all &= places.Count == words.Count(ChatFaces.Has);
                // under every face lie blanks only, and no two faces on one spot
                foreach (var p in places)
                {
                    int x = 0;
                    foreach (char c in rows[p.Line]) { int to = x + Wide(c); if (c != ' ' && to > p.X && x < p.X + 20) apart = false; x = to; }
                }
                apart &= places.GroupBy(p => p.Line).All(g => g.OrderBy(p => p.X).Zip(g.OrderBy(p => p.X).Skip(1), (a, b) => b.X - a.X >= 20).All(ok => ok));
                kept &= shown.Replace("\n", "").Replace(" ", "") == ChatFaces.Words(line.Replace("<color=#fff1da>", "").Replace("</color>", "")).Replace(" ", "");
            }
            check(inside, "chat faces: 3000 lines stay within the list");
            check(all, "chat faces: every face written is drawn");
            check(apart, "chat faces: no letter and no other face under a face");
            check(kept, "chat faces: no letter is lost");
            var rowsOf = new[] { 0f, 38f, 60f, 75f, 110f, 400f }.Select(w => (Caption: w, Row: ChatInputRow.Place(w))).ToList();
            check(rowsOf.All(r => ChatInputRow.Label + Math.Min(r.Caption, r.Row.LabelWidth) + ChatInputRow.Gap <= r.Row.FieldX && r.Row.FieldX + r.Row.FieldWidth == ChatInputRow.End && r.Row.FieldWidth >= 100),
                "chat input: what is typed begins behind the channel's name, whatever its length");
            string hud = File.ReadAllText(Path.Combine(runtime, "UI", "Screens", "HudScreen.cs")), ui = File.ReadAllText(Path.Combine(runtime, "UI", "GameUi.cs"));
            check(ui.IndexOf("hud.ChatMode(mode)", StringComparison.Ordinal) is > 0 and int keys && keys < ui.IndexOf("if (VcoUi.Typing || TimberKit.Entered) return;", StringComparison.Ordinal) && new[] { 1, 2, 3, 4, 5 }.All(n => hud.Contains("case " + n + ": SetChannel(Channel.")),
                "chat keys: Ctrl+1 to 5 work while a line is typed");
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            if (string.IsNullOrEmpty(client)) return;
            BesideTheBar(check, client, hud);
            var faces = IniFile.Load(Path.Combine(client, "resource", "ini", "window", "FACE.INI"));
            check(Enumerable.Range(0, ChatFaces.Count).All(i => faces.GetSection(i.ToString())?.Get("help")?.Trim() == "face" + (i + 1)) && faces.GetSection(ChatFaces.Count.ToString())?.Get("help") == null, "chat faces: these are the faces of 0.70's list, the jewels behind them are not");
        }

        /// <summary>0.70's own places at 1024x768: no part of the chat that takes a click lies under the part of the shortcut bar that takes clicks too.</summary>
        static void BesideTheBar(Action<bool, string> check, string client, string hud)
        {
            var screen = UiScreens.Build(UiLibrary.Load(new ResourceLocator(Path.Combine(client, "resource"))), "hud");
            UiElement chat = screen.Find("dlgChat"), bar = screen.Find("ControlPanel"), button = screen.Find("btnSelectFace"), faces = screen.Find("wndSelectFace");
            check(chat != null && bar != null && button != null && faces != null && bar.Width == (int)ChatCorner.BarWidth && chat.Width == (int)ChatCorner.ChatRight
                && button.AbsolutePosition.X + button.Width <= ChatCorner.ChatRight && button.AbsolutePosition.X + button.Width > bar.AbsolutePosition.X, "chat corner: the sizes are those of 0.70's files");
            // the canvas is 768 high whatever the window: 5:4, 1024x768, 16:10, 16:9 and 21:9
            var wrong = new[] { 960f, 1024f, 1229f, 1365f, 1792f }.SelectMany(w => chat.Descendants().Where(e => e.IsInteractive || e.Name == "inputword").Where(e => e.AbsolutePosition.X + e.Width > w - bar.Width + ChatCorner.BarGivesWay(w))
                .Select(e => w + ": " + e.Name)).ToList();
            check(wrong.Count == 0, "chat corner: the shortcut bar leaves every button of the chat free " + string.Join(", ", wrong));
            check(ChatCorner.BarGivesWay(1365f) == 0f && ChatCorner.BarGivesWay(960f) <= ChatCorner.BarFirstCell, "chat corner: the bar's cells keep their clicks");
            check(ChatCorner.FacesLeft(faces.X + 26, faces.Width) + faces.Width <= bar.AbsolutePosition.X && ChatCorner.FacesLeft(faces.X + 26, faces.Width) > 100, "chat corner: the window of the faces opens beside the bar");
            check(hud.Contains("raycastPadding = new Vector4(way,") && hud.Contains("ChatCorner.FacesLeft("), "chat corner: the window uses these places");
        }
    }
}

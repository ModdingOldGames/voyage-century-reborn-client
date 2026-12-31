using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats;
using OpenVCO.Formats.Ui;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>Every box for typing in every original window can be clicked (rc11: the bank's could not). Needs the player's
    /// install: VCO_CLIENT_PATH, the "voyage" folder; left out without it.</summary>
    static class InputChecks
    {
        /// <summary>Boxes that overlap in the original files, in windows where no player meets them so.</summary>
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["dlgBoothBuy"] = "not opened by the client",
            ["dlgBoothSell"] = "not opened by the client",
            ["dlgSellCardPoint"] = "not opened by the client",
            ["dlgSellGamePoint"] = "not opened by the client",
            ["dlgAccount"] = "not opened by the client",
            ["dlgSystem"] = "its yes/no boxes get a button of their own (ControlPanel.YesNo)",
        };

        public static void Run(Action<bool, string> check, string runtime)
        {
            string builder = File.ReadAllText(Path.Combine(runtime, "UI", "VcoUiBuilder.cs"));
            check(builder.Contains("!UiInputs.TakesMouse(e)") && builder.Contains("UiInputs.IsSplitMoney(e)"), "VcoUiBuilder follows UiInputs");

            string kit = File.ReadAllText(Path.Combine(runtime, "UI", "TimberKit.cs"));
            string Body(string head) { int i = kit.IndexOf(head, StringComparison.Ordinal); return i < 0 ? "" : kit.Substring(i, Math.Min(1400, kit.Length - i)); }
            check(Body("RawImage Picture(").Contains("img.raycastTarget = false") && Body("Text Write(").Contains("t.raycastTarget = false"), "the timber windows' pictures and words let the mouse through, in every language");
            check(MoneyRow.BoxX + MoneyRow.BoxW <= MoneyRow.AllX && MoneyRow.AllX + MoneyRow.AllW <= MoneyRow.GoX && MoneyRow.GoWidth(440) > 100 && MoneyRow.High < MoneyRow.Pitch, "the timber bank's box and its two boards lie side by side");
            string install = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            if (string.IsNullOrEmpty(install) || !Directory.Exists(Path.Combine(install, "resource")))
            {
                Console.WriteLine("  (input boxes of the original windows not checked: VCO_CLIENT_PATH is not set)");
                return;
            }
            var lib = UiLibrary.Load(new ResourceLocator(install));
            int windows = 0, boxes = 0;
            var bad = new List<string>();
            foreach (string name in lib.WindowNames().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var w = lib.Open(name);
                if (w == null) continue;
                windows++;
                boxes += w.Descendants().Count(UiInputs.IsTyped);
                if (!Known.ContainsKey(name)) bad.AddRange(UiInputs.Unreachable(w).Select(b => name + ": " + b));
            }
            check(boxes > 50, "the original windows have " + boxes + " boxes for typing in " + windows + " windows");
            check(bad.Count == 0, bad.Count == 0 ? "a click reaches every one of them" : "boxes a click does not reach: " + string.Join("; ", bad));
            // every size a player has: the middle of each box lies on the screen (dlgBank stands at the left, 0,185)
            var sizes = new[] { (1024, 768), (1280, 720), (1280, 1024), (1366, 768), (1600, 900), (1920, 1080), (1920, 1200), (2560, 1080), (2560, 1440), (3440, 1440), (3840, 2160) };
            var off = new List<string>();
            foreach (var (wide, high) in sizes)
                foreach (var e in lib.Open("dlgBank")!.Descendants().Where(UiInputs.IsTyped).Where(UiInputs.Shown))
                {
                    var (bx, by) = e.AbsolutePosition;
                    var at = UiInputs.OnScreen(bx + e.Width / 2f, 185 + by + e.Height / 2f, high);
                    if (at.X < 0 || at.X >= wide || at.Y < 0 || at.Y >= high || e.Width < 20 || e.Height < 12) off.Add(e.Name + " at " + wide + "x" + high);
                }
            check(off.Count == 0, off.Count == 0 ? "the bank's boxes lie on the screen at " + sizes.Length + " window sizes" : string.Join("; ", off));
            var bank = lib.Open("dlgBank");
            foreach (string box in new[] { "inputencashmoney", "inputsavemoney", "inputtransfermoney" })
                check(bank?.Find(box) is { } b && UiInputs.TakesMouse(b) && UiInputs.Shown(b), "the bank's " + box + " can be clicked");
            // (the 1.21 bank has no such parts)
            check(bank != null && !bank.Descendants().Any(e => UiInputs.IsInput(e) && UiInputs.Shown(e) && e.Name.EndsWith("money1", StringComparison.OrdinalIgnoreCase)),
                "the bank does not show the amount in three parts");
            if (lib.Open("dlgCreatePassword") is { } password)
                check(password.Find("inputdata2") is { } again && UiInputs.Shown(again), "the second password box stays");
        }
    }
}

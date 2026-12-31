using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ui;

namespace OpenVCO.UI
{
    /// <summary>
    /// What takes the mouse in the original windows (VcoUiBuilder), without Unity, so that tools/ClientChecks can go through
    /// every window: a box one types into must take the click itself, and nothing drawn after it may lie over it.
    /// </summary>
    /// <summary>One movement of silver on the timber bank: the box, "All of it" and the board that does it, from the window's inner edge.</summary>
    public static class MoneyRow
    {
        public const float Edge = 21, BoxX = 4, BoxW = 150, AllX = 162, AllW = 74, GoX = 240, High = 30, Pitch = 38;
        public static float GoWidth(float window) => window - 2 * Edge - GoX;
    }

    public static class UiInputs
    {
        /// <summary>Where a point of a window lies on a screen: the canvas is 768 high at every size and as wide as the screen's shape makes it
        /// (VcoUi: MatchWidthOrHeight 1), so a window keeps its place at the left and its size against the height.</summary>
        public static (float X, float Y) OnScreen(float x, float y, int screenHeight) => (x * screenHeight / 768f, y * screenHeight / 768f);

        public static bool IsInput(UiElement e) => e.Kind == UiControlKind.InputBox || e.Kind == UiControlKind.Edit;

        /// <summary>A box for typing, not one that only shows a text (readonly: a letter received, the guild's notice).</summary>
        public static bool IsTyped(UiElement e) => IsInput(e) && !string.Equals(e.Get("readonly"), "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether a control with a picture takes the mouse. Plain pictures and texts let it through; a box for typing does
        /// not, painted frame or not (rc11: the bank's boxes have one and could not be clicked).</summary>
        public static bool TakesMouse(UiElement e) => e.IsInteractive || IsTyped(e);

        /// <summary>A left-over of the Chinese edition: the amount in three boxes ("inputsavemoney0".."2") with
        /// the words for 10^8 and 10^4 between them, in a window that has the single box of the other editions as well. Both lie
        /// in the same place, and only the single one is read.</summary>
        public static bool IsSplitMoney(UiElement e)
        {
            if (e.Parent == null) return false;
            if (IsInput(e)) return Single(e) != null;
            if (e.Kind != UiControlKind.Label || (e.CaptionKey != "UITEXT254" && e.CaptionKey != "UITEXT255")) return false;
            foreach (var other in e.Parent.Children) if (Single(other) != null) return true;
            return false;
        }

        static UiElement Single(UiElement e)
        {
            string name = e.Name ?? "";
            if (!IsInput(e) || name.Length < 2 || name[name.Length - 1] < '0' || name[name.Length - 1] > '2') return null;
            // all three parts and the single box, or it is something else ("inputdata" and "inputdata2": a password typed twice)
            string stem = name.Substring(0, name.Length - 1);
            for (int i = 0; i < 3; i++) if (Named(e.Parent, stem + i) == null) return null;
            return Named(e.Parent, stem);
        }

        static UiElement Named(UiElement parent, string name)
        {
            foreach (var c in parent.Children) if (IsInput(c) && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>Shown when the window opens (a window's own Visible does not count: opening it shows it).</summary>
        public static bool Shown(UiElement e)
        {
            for (var p = e; p != null && p.Parent != null; p = p.Parent) if (!p.Visible || IsSplitMoney(p)) return false;
            return true;
        }

        /// <summary>Input boxes of a window that a click in their middle does not reach, with the control that takes it.</summary>
        public static IEnumerable<string> Unreachable(UiElement window)
        {
            var order = new List<UiElement>(window.Descendants()); // the order they are drawn in
            for (int i = 0; i < order.Count; i++)
            {
                var box = order[i];
                if (!IsTyped(box) || !Shown(box)) continue;
                if (!TakesMouse(box)) { yield return box.Name + " takes no clicks"; continue; }
                var (x, y) = box.AbsolutePosition;
                x += box.Width / 2; y += box.Height / 2;
                for (int k = i + 1; k < order.Count; k++)
                {
                    var over = order[k];
                    if (!Shown(over) || Below(over, box) || OtherPage(over, box)) continue;
                    // a caption takes the mouse too: its tooltip shows the full text (FitText)
                    bool takes = TakesMouse(over) || (over.Kind == UiControlKind.Label && over.Width > 8 && !string.IsNullOrEmpty(over.Caption));
                    var (ox, oy) = over.AbsolutePosition;
                    if (takes && x >= ox && x < ox + over.Width && y >= oy && y < oy + Math.Max(over.Height, 14))
                        yield return box.Name + " lies under " + (string.IsNullOrEmpty(over.Name) ? over.Kind + " '" + over.Caption + "'" : over.Name);
                }
            }
        }

        /// <summary>On two pages of one window (TabBank0 and TabBank1), of which only one shows.</summary>
        static bool OtherPage(UiElement a, UiElement b)
        {
            for (var p = a; p.Parent != null; p = p.Parent)
                for (var q = b; q.Parent != null; q = q.Parent)
                    if (p != q && p.Parent == q.Parent && p.Children.Count > 0 && q.Children.Count > 0 && Stem(p.Name).Length > 0 && Stem(p.Name) == Stem(q.Name)) return true;
            return false;
        }

        static string Stem(string name) => (name ?? "").TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').ToLowerInvariant();

        static bool Below(UiElement e, UiElement ancestor)
        {
            for (var p = e.Parent; p != null; p = p.Parent) if (p == ancestor) return true;
            return false;
        }
    }
}

using System;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>An article stands in the middle of its cell: the same number of screen pixels on all four sides, at every size of
    /// the game window and wherever its window stands (owner, 2027-01-01: "the equipped item icons are off center").</summary>
    static class SlotFitChecks
    {
        public static void Run(Action<bool, string> check)
        {
            // 768, 960 and 1152 lines are 100, 125 and 150 %; the owner's window has about 1024
            foreach (int lines in new[] { 768, 900, 960, 1024, 1080, 1152, 1200, 1440, 2160 })
            {
                float scale = lines / 768f;
                foreach (float size in new[] { 26f, 32f, 34f, 36f, 40f, 41f, 42f, 44f, 46f })
                {
                    bool equal = true, clear = true, fills = true;
                    for (int shift = 0; shift < 40; shift++)
                    {
                        float from = shift * 7.3f + shift / 40f, to = from + size * scale, inset = SlotFit.Inset(size);
                        var (a, b) = SlotFit.Edges(from, to, inset, scale);
                        int left = a - SlotFit.Pixel(from), right = SlotFit.Pixel(to) - b;
                        equal &= left == right && left > 0;
                        clear &= left + 0.5f >= inset * scale - 0.25f;
                        fills &= left < inset * scale + 1f;
                    }
                    check(equal && clear && fills, $"cell of {size} at {lines} lines: the picture has the same edge on every side");
                }
            }
            foreach (float size in new[] { 34f, 36f })
            {
                var (a, b) = SlotFit.Edges(100, 100 + size, SlotFit.Inset(size), 1f);
                check(b - a == SlotFit.Well, $"cell of {size} at 100 %: the picture is drawn at its own 32 pixels, not blurred");
            }
            var twice = SlotFit.Edges(50, 50 + 72, SlotFit.Inset(36), 2f);
            check(twice.To - twice.From == 64, "at 200 % every pixel of the picture is two of the screen");

            // the cuts of 0.70: weapon 37 x 38, ring 38 x 37, badge 37 x 36, suit 36 x 37, ship's armour 36 x 36
            foreach (var (w, h, x, y) in new[] { (37, 37, 1, 1), (37, 38, 1, 1), (38, 37, 1, 1), (37, 36, 1, 0), (36, 37, 0, 1), (36, 36, 0, 0) })
                check(SlotFit.RimIn(w, h) == (x, y, 36), $"a cell picture of {w} x {h} has its rim at {x},{y}");
            check(SlotFit.RimIn(110, 42) == (35, 4, 36), "the auction's sale box has its well between the two arrows");
            check(SlotFit.RimIn(32, 32) == (0, 0, 32), "other pictures are cells as they are");
            check(SlotFit.Bag(0, 0) == (18, 30) && SlotFit.Bag(8, 3) == (306, 141), "the bag's cells lie on the painted rims");
            check(SlotFit.Grid(0, 0) == (10, 31) && SlotFit.Grid(2, 1) == (99, 72) && SlotFit.Grid(5, 2) == (230, 114), "shop, warehouse, spoils and stall cells lie on the painted rims");
            check(SlotFit.Thick(SlotFit.Strip, 1f) == 3 && SlotFit.Thick(SlotFit.StripLine, 0.6f) == 1, "the durability strip keeps its dark line at every size");
            check(SlotFit.Square(32, 32) && SlotFit.Square(64, 63) && !SlotFit.Square(64, 32), "only square pictures fill the well");
        }
    }
}

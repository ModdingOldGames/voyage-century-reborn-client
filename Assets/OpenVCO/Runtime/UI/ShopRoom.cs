using System;
using System.Collections.Generic;

namespace OpenVCO.UI
{
    /// <summary>Which shelf a shop opens on, and where its window stands beside the character sheet (pure rules, no Unity: unit-testable).</summary>
    public static class ShopRoom
    {
        /// <summary>The shelf the answer promised (the server sends it first) if it holds anything, else the first one with goods; the place in
        /// the list of shelves.</summary>
        public static int Shelf(IList<int> views, int promised, Func<int, bool> holds)
        {
            int at = views.IndexOf(promised);
            if (at >= 0 && holds(promised)) return at;
            for (int i = 0; i < views.Count; i++) if (holds(views[i])) return i;
            return 0;
        }

        /// <summary>The left edge of a shop whose prices the sheet beside it would cover: as far left as it takes, no further than the
        /// screen; where the two do not touch, the shop stays.</summary>
        public static float Left(float shop, float shopWidth, float sheet, float sheetWidth, float screenLeft)
            => sheet + sheetWidth <= shop || shop + shopWidth <= sheet || sheet < shop ? shop : Math.Max(screenLeft, sheet - shopWidth);
    }
}

using System;

namespace OpenVCO.UI
{
    /// <summary>
    /// Where an article's picture stands in its cell: the same edge on all four sides, counted in whole screen pixels.
    /// The 0.70 cells are a rim of 36 x 36 round a well of 32 x 32, the size of the article pictures. Measured in part2, role,
    /// ship, part8, roleshipcommon and main (owner, 2027-01-01: "the equipped item icons are off center").
    /// </summary>
    internal static class SlotFit
    {
        internal const int Rim = 36, Well = 32;

        /// <summary>Height of the durability strip: a dark line and the colour under it, on the lower edge of the picture.</summary>
        internal const float Strip = 3, StripLine = 1;

        /// <summary>From the cell's edge to the picture. Cells of 34 to 36 show the picture at its own size.</summary>
        internal static float Inset(float size) => size >= 34 && size <= Rim ? (size - Well) / 2f : 2f;

        internal static int Pixel(float v) => (int)Math.Floor(v + 0.5f);

        /// <summary>First and last screen edge of the picture in a cell that reaches from <paramref name="from"/> to
        /// <paramref name="to"/>: as far from the one as from the other, and never on the rim.</summary>
        internal static (int From, int To) Edges(float from, float to, float inset, float scale)
        {
            int a = Pixel(from), b = Pixel(to), edge = Math.Max(1, (int)Math.Ceiling(inset * scale - 0.25f));
            return b - a > 2 * edge ? (a + edge, b - edge) : (a, b);
        }

        /// <summary>A strip of some units in whole pixels, never less than one.</summary>
        internal static int Thick(float units, float scale) => Math.Max(1, Pixel(units * scale));

        /// <summary>A square picture takes the whole well; only others (banners, figures) keep their shape inside it.</summary>
        internal static bool Square(float width, float height) => height > 0 && Math.Abs(width / height - 1f) <= 0.04f;

        /// <summary>The rim inside a 0.70 cell picture. They are cut 36 to 38 wide and high: one line of nothing stands before the
        /// rim where the cut is larger than it. The auction's pictures have their well further in.</summary>
        internal static (int X, int Y, int Size) RimIn(int width, int height)
        {
            if (width >= Rim && width <= Rim + 2 && height >= Rim && height <= Rim + 2) return (width > Rim ? 1 : 0, height > Rim ? 1 : 0, Rim);
            if (width == 39 && height == 39) return (2, 2, Rim);   // LeaveSell_bkSellTGPic, LeaveBuy_bkBuyTGPic
            if (width == 110 && height == 42) return (35, 4, Rim); // bkCurSellGoods: a well between two arrows
            return (0, 0, Math.Min(width, height));
        }

        // ---- cells painted into a window's picture: the corner of their rims --------------------------------------------

        /// <summary>The bag page (roleshipcommon 160,3): 9 x 4 rims of 34.</summary>
        internal const int BagCell = 34;
        internal static (int X, int Y) Bag(int column, int row) => (18 + 36 * column, 30 + 37 * row);

        static readonly int[] GridX = { 10, 54, 99, 142, 186, 230 }, GridY = { 31, 72, 114 };
        /// <summary>The 6 x 3 rims of shop, warehouse, spoils and another captain's stall (part8), in their grid at 35,40.</summary>
        internal static (int X, int Y) Grid(int column, int row) => (GridX[column], GridY[row]);

        /// <summary>The shortcut bar (main 298,113): rims at 82 + 39 i, 103; the cell of 34 lies inside.</summary>
        internal const int HotCell = 34;
        internal static (int X, int Y) Hot(int i) => (83 + 39 * i, 104);
    }
}

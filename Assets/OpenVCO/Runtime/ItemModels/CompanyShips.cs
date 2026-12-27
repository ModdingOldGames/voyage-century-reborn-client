using System.Collections.Generic;

namespace OpenVCO.ItemModels
{
    /// <summary>Where a company's figurehead sits on one 0.70 hull, from the hull's label "statuary".</summary>
    public readonly struct FigurePlace
    {
        /// <summary>The figure's height in metres.</summary>
        public readonly float Height;
        /// <summary>Metres above the label and towards the bow.</summary>
        public readonly float Up, Forward;
        /// <summary>Degrees the bow side is lifted.</summary>
        public readonly float Tilt;
        public FigurePlace(float height, float up, float forward, float tilt) { Height = height; Up = up; Forward = forward; Tilt = tilt; }
    }

    /// <summary>One sail of a ship, for the choice of the one with the badge.</summary>
    public readonly struct EmblemSail
    {
        public readonly bool Square;
        /// <summary>1 fore, 2 main, 3 mizzen mast; 0 unknown.</summary>
        public readonly int Step;
        public readonly float Area;
        public EmblemSail(bool square, int step, float area) { Square = square; Step = step; Area = area; }
    }

    /// <summary>
    /// The looks of the companies' ships (docs/item-models.md, "Company ships"). The server marks one with S/Company =
    /// company x 10 + grade; hull, masts and colour are 0.70's, the sail cloth, figurehead and pennant are ours. Every value
    /// here is ours, none is 0.70's.
    /// </summary>
    public static class CompanyShips
    {
        public const string Property = "S/Company";
        public const int EastIndia = 1, Astrolabe = 2, BlackPennant = 3, Grades = 5;

        /// <summary>1 East India, 2 Astrolabe, 3 Black Pennant; 0 for any other ship.</summary>
        public static int Company(int? mark) => mark is int m && m / 10 >= EastIndia && m / 10 <= BlackPennant && m % 10 >= 1 && m % 10 <= Grades ? m / 10 : 0;

        /// <summary>1 to 5; 0 for any other ship.</summary>
        public static int Grade(int? mark) => Company(mark) > 0 ? mark.Value % 10 : 0;

        /// <summary>The company's figurehead model: sea lion, lady with the astrolabe, hound.</summary>
        public static int Figurehead(int company) => company >= EastIndia && company <= BlackPennant ? 2980000 + company : 0;

        // Set by eye against each hull's stem and bowsprit, checked in the game.
        static readonly Dictionary<int, FigurePlace> Places = new Dictionary<int, FigurePlace>
        {
            { 2011018, new FigurePlace(2.70f, 0.30f, -0.02f, 3f) }, // East India I
            { 2011026, new FigurePlace(2.00f, 0.10f, -0.30f, 0f) }, // East India II
            { 2011014, new FigurePlace(2.70f, -1.20f, -0.97f, 0f) }, // East India III
            { 2011030, new FigurePlace(2.70f, 0.50f, -0.50f, 0f) }, // East India IV
            { 2011027, new FigurePlace(2.70f, 0.60f, -1.06f, 0f) }, // East India V
            { 2011006, new FigurePlace(2.70f, 0.30f, 0.05f, 0f) }, // Astrolabe I
            { 2011020, new FigurePlace(1.90f, -0.45f, -0.50f, -12f) }, // Astrolabe II
            { 2011015, new FigurePlace(2.70f, 0.20f, -0.40f, 0f) }, // Astrolabe III
            { 2011003, new FigurePlace(2.70f, 0.90f, -0.20f, 0f) }, // Astrolabe IV
            { 2011023, new FigurePlace(2.70f, 0.40f, -0.30f, 0f) }, // Astrolabe V
            { 2011034, new FigurePlace(1.60f, -0.10f, 0.02f, 16f) }, // Black Pennant I
            { 2011029, new FigurePlace(1.40f, -0.35f, -0.08f, 8f) }, // Black Pennant II
            { 2011005, new FigurePlace(1.60f, -0.15f, -0.35f, 5f) }, // Black Pennant III
            { 2011010, new FigurePlace(1.60f, 0.00f, 0.08f, 0f) }, // Black Pennant IV
            { 2011009, new FigurePlace(2.70f, 7.05f, 2.15f, 8f) }, // Black Pennant V
        };

        /// <summary>One factor for the figurehead on all our own hulls, on top of the size each hull's empty "statuary" gives it.</summary>
        public const float OwnFigureSize = 1f;

        /// <summary>False: no place was found for this hull, and the fitted 0.70 figurehead is drawn.</summary>
        public static bool TryPlace(int hull, out FigurePlace place) => Places.TryGetValue(hull, out place);

        /// <summary>One badge a ship (the owner's decision, 2026-12-26): the largest square sail of the main mast, else the largest
        /// square one, else the largest triangular one. -1 without sails.</summary>
        public static int EmblemSail(IReadOnlyList<EmblemSail> sails)
        {
            int best = -1;
            for (int i = 0; i < sails.Count; i++) if (best < 0 || Before(sails[i], sails[best])) best = i;
            return best;
        }

        static bool Before(EmblemSail a, EmblemSail b)
        {
            if (a.Square != b.Square) return a.Square;
            if (a.Square && a.Step == 2 != (b.Step == 2)) return a.Step == 2;
            return a.Area > b.Area;
        }

        /// <summary>The company with this sail cloth of ours, 2990001 to 2990003; 0 for any other cloth.</summary>
        public static int ClothOf(int sail) => sail >= 2990001 && sail <= 2990003 ? sail - 2990000 : 0;

        /// <summary>The part of a square sail's width (0 to 1) without side stripes, for the sails a ship brings as meshes: they
        /// wear the cloth's field only, as the triangular ones do. The East India cloth has blue stripes at both sides.</summary>
        public static (float From, float To) PlainField(int sail) => sail == 2990001 ? (0.28f, 0.72f) : (0f, 1f);

        /// <summary>The 0.70 hull whose small world-map ship stands for a company's own hull; 0: the one of its fallback. The
        /// Black Pennant's flagship has square sails, the small ship of its fallback 2011009 the fan sails of a junk.</summary>
        public static int WorldMapHull(int id) => id == 2019045 ? 2011010 : 0;

        /// <summary>The number of a company's own hull: 2019021 to 2019025 East India, 2019031 to 2019035 Astrolabe, 2019041 to 2019045
        /// Black Pennant, last digit = grade. Until a hull is delivered, fallbacks.json names the 0.70 one drawn for it.</summary>
        public static bool IsCompanyHull(int id) => id >= 2019021 && id <= 2019045 && id % 10 >= 1 && id % 10 <= Grades;
    }
}

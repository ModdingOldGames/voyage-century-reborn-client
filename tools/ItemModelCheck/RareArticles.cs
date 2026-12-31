namespace OpenVCO.ItemModelCheck
{
    /// <summary>Single, rare articles that are seen close and never in a crowd: finer than their kind, each group on the owner's or
    /// the coordinator's word (December 2026). A class of its own like the companies' hats and outfits, so no list of numbers per
    /// file. Rules asks it in Textures and Triangles, for every kind of model; shape, labels and all other rules stay those of the
    /// kind. Nothing above these limits without asking.</summary>
    static class RareArticles
    {
        /// <summary>The usual triangles (Lo-Hi, outside it a warning), the most allowed, the longest side of the dyed texture, and
        /// how many colours textures/ must hold at least.</summary>
        public sealed record Budget(string Name, int Lo, int Hi, int Max, int Texture, int Colours);

        static readonly Budget
            Hat = new Budget("rare hat", 600, 1600, 1600, 512, 1),
            Hood = new Budget("rare hood", 600, 1700, 1700, 512, 1), // the Silver Miner's Hood covers the whole head
            Blade = new Budget("rare left-hand blade", 150, 1100, 1100, 512, 1),
            Sheath = new Budget("sheath of a rare left-hand blade", 60, 600, 600, 512, 1),
            Weapon = new Budget("rare weapon", 150, 1200, 1200, 512, 1),
            Outfit = new Budget("rare outfit", 3000, 12000, 14000, 2048, 1); // as the companies' outfits

        /// <summary>The budget of a model id, or null for an ordinary model of its kind.</summary>
        public static Budget Of(int id) => id switch
        {
            4950033 or 4950533 => Hood,
            >= 4950030 and <= 4950038 or >= 4950530 and <= 4950538 => Hat, // the women's cuts are 500 higher
            >= 4900035 and <= 4900040 => Blade,
            >= 4900041 and <= 4900046 => Sheath,
            >= 4900047 and <= 4900064 => Weapon,
            >= 3490105 and <= 3490122 => Outfit,
            _ => null,
        };
    }
}

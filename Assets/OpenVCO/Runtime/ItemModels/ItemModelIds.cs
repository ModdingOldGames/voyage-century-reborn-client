namespace OpenVCO.ItemModels
{
    public enum ItemModelKind { None, Weapon, Hat, Body, Prop, Ship, Carried, Sail, Figurehead, Pack }

    /// <summary>
    /// The numbers of our own models (docs/item-models.md). They lie in blocks neither 0.70 nor BBO uses, so an id says by
    /// itself where its model comes from: these from ItemModels/, every other one from the 0.70 install.
    /// </summary>
    public static class ItemModelIds
    {
        /// <summary>Folders and texture names of our models start with this in the caches (never a path on disk).</summary>
        public const string Prefix = "itemmodel/";

        /// <summary>The last hundred of each block is for the procedural test models (tools/ItemModelCheck testmodels):
        /// never delivered, never shipped, never on an item.</summary>
        public static bool IsTest(int id) => Kind(id) != ItemModelKind.None && (id % 1000 >= 900) && (id / 1000 == 4949 || id / 1000 == 4989 || id / 1000 == 3499 || id / 1000 == 4994 || id / 1000 == 2019 || id / 1000 == 2990 || id / 1000 == 2980 || Kind(id) == ItemModelKind.Carried);

        public static ItemModelKind Kind(int id)
        {
            if (id >= 4900001 && id <= 4949999) return ItemModelKind.Weapon;
            if (id >= 4950001 && id <= 4989999) return ItemModelKind.Hat;
            if (id >= 4990001 && id <= 4994999) return ItemModelKind.Prop;
            if (id >= 4995001 && id <= 4997999) return ItemModelKind.Carried; // models to 4995999, their colours 1 and 2 after them
            if (id >= 4998001 && id <= 4998999) return ItemModelKind.Pack; // coats and packs of the pack animals (docs/design/packanimal.md)
            if (id >= 3490001 && id <= 3499999) return ItemModelKind.Body;
            if (id >= 2019001 && id <= 2019999) return ItemModelKind.Ship;
            if (id >= 2990001 && id <= 2990999) return ItemModelKind.Sail; // a cloth, S/SailTex: one picture and no mesh
            if (id >= 2980001 && id <= 2980999) return ItemModelKind.Figurehead; // of a company's ship (CompanyShips)
            return ItemModelKind.None;
        }

        /// <summary>A creature of our own that can stand somewhere by its number (an NPC's Model): the numbers the server knows too
        /// (OwnAnimals), the tame ones and the wild. The next one, a camel or a hyena, needs its files and no code.</summary>
        public static bool IsCreature(int id) => (id >= 4998191 && id <= 4998199) || IsWild(id);

        public static bool IsWild(int id) => id >= 4998901 && id <= 4998999;

        public static bool IsOurs(int id) => Kind(id) != ItemModelKind.None;

        /// <summary>A weapon has no dye property like clothes (TexColor) and hats (CapColor): its colour is part of the number
        /// the server sends. 4900010 is the model as delivered, 4910010 .. 4940010 its colours 1 to 4
        /// (textures/4900010_c1.png ...). So models take 4900001-4909999. A thing an NPC
        /// carries for looks has two colours more: 4995001 is the model, 4996001 and 4997001 its colours 1 and 2. Any other id
        /// is its own model, colour 0.</summary>
        public static int Model(int id, out int colour)
        {
            if (Kind(id) == ItemModelKind.Carried) { colour = (id - 4995000) / 1000; return id - colour * 1000; }
            colour = Kind(id) == ItemModelKind.Weapon && !IsTest(id) ? (id - 4900000) / 10000 : 0;
            return id - colour * 10000;
        }

        /// <summary>Female cut: bodies are odd / even pairs like the 0.70 ones.</summary>
        public static bool IsFemale(int body) => body % 2 == 0;
    }
}

using System.Collections.Generic;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Which original 0.70 NPC models the ambient townsfolk of a culture wear (OpenVCO addition, docs/city-life.md "Models").
    /// The ids are 0.70 objects/32xxxxx actor models, loaded from the install at runtime like every other actor: 3201xxx
    /// European townspeople, 3202xxx Levant / Ottoman / Arab / Persian, 3203xxx Sub-Saharan Africa, 3205xxx (and the
    /// 3206xxx / 3207xxx texture variants of the same meshes) India, South-East and East Asia. Picked by eye from the
    /// models' textures: no monsters, kings, admirals, court officials, named quest figures or head-only meshes, and armour
    /// only on guards. 3203010, 3203013 and 3203014 have an ini but no mesh in the 0.70 data (they would be invisible). The culture keys are the server's
    /// (data/game/town-chatter.json "Cities").
    /// </summary>
    public static class TownCultures
    {
        public sealed class Pool
        {
            public int[] Men = new int[0], Women = new int[0], Workers = new int[0], Gentry = new int[0], Guards = new int[0], Dancers = new int[0];
            int[] _children = new int[0];
            /// <summary>Only models of <see cref="DressedChildren"/> ever get in here.</summary>
            public int[] Children { get => _children; set => _children = System.Array.FindAll(value, DressedChildren.Contains); }
        }

        /// <summary>The 0.70 child models in full clothes, each looked at: the only children there are in the streets. The other
        /// two (3203005 and 3205015 with its variants) are barely dressed and are used nowhere (owner decision 2026-12-23).</summary>
        public static readonly HashSet<int> DressedChildren = new HashSet<int>
        {
            3201009, 3201010, 3201057, 3201058, 3201059, 3201060, 3201061, 3202007,
            3205032, 3206032, 3207032, 3205033, 3206033, 3207033,
        };

        static int[] A(params int[] ids) => ids;

        static int[] Join(params int[][] lists)
        {
            var all = new List<int>();
            foreach (var l in lists) all.AddRange(l);
            return all.ToArray();
        }

        // 3205xxx mesh ids with their 3206xxx / 3207xxx texture variants (same mesh, other clothes)
        static int[] Variants(params int[] ids)
        {
            var all = new List<int>();
            foreach (int id in ids) { all.Add(id); all.Add(id + 1000); all.Add(id + 2000); }
            return all.ToArray();
        }

        static readonly Pool European = new Pool
        {
            Men = A(3201003, 3201005, 3201006, 3201012, 3201013, 3201014, 3201016, 3201023, 3201053, 3201054),
            Women = A(3201004, 3201007, 3201008, 3201027, 3201030, 3201037, 3201038, 3201039, 3201040, 3201041, 3201042, 3201066, 3201075, 3201076),
            Workers = A(3201077, 3201078, 3201079, 3201080, 3201081, 3201082, 3201083, 3201084, 3201019, 3201020),
            Gentry = A(3201032, 3201062, 3201063, 3201064, 3201065, 3201069, 3201070, 3201071, 3201072, 3201073, 3201074),
            Guards = A(3201011),
            Children = A(3201009, 3201010, 3201057, 3201058, 3201059, 3201060, 3201061),
            Dancers = A(3201004, 3201027, 3201030, 3201037, 3201041),
        };

        static readonly Pool Levant = new Pool
        {
            Men = A(3202003, 3202005, 3202008, 3202011, 3202021, 3202023, 3202027, 3202028, 3202029, 3202030, 3202031, 3202038, 3202039, 3202043, 3202044),
            Women = A(3202004, 3202006, 3202024, 3202025, 3202026, 3202032, 3202033, 3202034, 3202040, 3202041),
            Workers = A(3202012, 3202020, 3202022, 3202042, 3203009, 3203011),
            Gentry = A(3202001, 3202009, 3202038, 3202039),
            Guards = A(3202010),
            Children = A(3202007),
            Dancers = A(3202019, 3202037, 3202013),
        };

        static readonly Pool African = new Pool
        {
            Men = A(3203001, 3203002, 3203003, 3203006, 3203008, 3203012, 3203015),
            Women = A(3203004, 3205013),
            Workers = A(3203009, 3203011, 3205010, 3205014),
            Gentry = A(3203007, 3202021),
            Guards = A(3205009),
            Children = A(3202007),
            Dancers = A(3203004, 3205013),
        };

        static readonly Pool Indian = new Pool
        {
            Men = Join(Variants(3205001, 3205007, 3205011), A(3202039)),
            Women = Variants(3205005, 3205012),
            Workers = Variants(3205009, 3205010, 3205014),
            Gentry = A(3202009, 3202001),
            Guards = A(3205130),
            Children = Variants(3205032),
            Dancers = Variants(3205005, 3205012),
        };

        static readonly Pool SouthEast = new Pool
        {
            Men = Variants(3205001, 3205002, 3205003),
            Women = Variants(3205005, 3205012, 3205106),
            Workers = Variants(3205009, 3205010, 3205003),
            Gentry = Variants(3205006),
            Guards = A(3206129),
            Children = Variants(3205032, 3205033),
            Dancers = Variants(3205012),
        };

        static readonly Pool Chinese = new Pool
        {
            Men = Variants(3205002, 3205018, 3205020, 3205022, 3205023),
            Women = Variants(3205106, 3205107, 3205030, 3205045),
            Workers = Variants(3205002, 3205020),
            Gentry = Variants(3205018, 3205020),
            Guards = A(3205024),
            Children = Variants(3205032, 3205033),
            Dancers = Variants(3205106, 3205107),
        };

        static readonly Pool Korean = new Pool
        {
            Men = Variants(3205017, 3205020, 3205029),
            Women = Variants(3205106, 3205107),
            Workers = Variants(3205017, 3205029),
            Gentry = Variants(3205020, 3205029),
            Guards = A(3205105),
            Children = Variants(3205032, 3205033),
            Dancers = Variants(3205106, 3205107),
        };

        static readonly Pool Japanese = new Pool
        {
            Men = Variants(3205035, 3205036, 3205037, 3205039, 3205043, 3205044),
            Women = Variants(3205031, 3205045, 3205106, 3205107),
            Workers = Variants(3205036, 3205039, 3205043),
            Gentry = Variants(3205037, 3205044),
            Guards = A(3205042),
            Children = Variants(3205032, 3205033),
            Dancers = Variants(3205031),
        };

        public static IEnumerable<Pool> AllPools() => new[] { European, Levant, African, Indian, SouthEast, Chinese, Korean, Japanese };

        /// <summary>The soldiers of the cities (server GuardLooks): what the watch can wear. The server names the one of the city
        /// ("TownWatch"); the Guards of a pool are only for a server that does not.</summary>
        public static readonly int[] Soldiers = { 3201011, 3201043, 3201044, 3201046, 3201047, 3202010, 3205009, 3205130, 3206129, 3205024, 3205105, 3205042 };

        /// <summary>Every model of every pool, once (QA: town.txt "posescan").</summary>
        public static IEnumerable<int> AllModels()
        {
            var seen = new HashSet<int>();
            foreach (var p in AllPools())
                foreach (var list in new[] { p.Men, p.Women, p.Workers, p.Gentry, p.Guards, p.Children, p.Dancers })
                    foreach (int id in list)
                        if (seen.Add(id)) yield return id;
            foreach (int id in Soldiers) if (seen.Add(id)) yield return id;
        }

        /// <summary>The pool of a culture key; European for unknown ones.</summary>
        public static Pool Of(string culture)
        {
            switch (culture)
            {
                case "ottoman": case "maghreb": case "arabia": return Levant;
                case "africa": return African;
                case "india": return Indian;
                case "southeast": return SouthEast;
                case "china": return Chinese;
                case "korea": return Korean;
                case "japan": return Japanese;
                default: return European;
            }
        }

        /// <summary>Tavern singers' lines (original text, era sea songs); shown now and then over the singer.</summary>
        public static readonly string[] Songs =
        {
            "~ Haul away, lads, the wind is fair, the girls of the port are waiting there ~",
            "~ Oh the sea is deep and the sea is wide, and my true love waits on the other side ~",
            "~ Fill my cup, the night is long, we sail at dawn, so sing the song ~",
            "~ Three ships came round the windward isle, with silk and spice and a captain's smile ~",
            "~ Pull, pull, the anchor's free, farewell to the town and hail to the sea ~",
            "~ The storm it blew from the west all night, and we came home by the harbour light ~",
            "~ A copper for the fiddler, a silver for the wine, and gold for the girl who will be mine ~",
            "~ Low lies the fog on the quay this morn, sad is the sailor who's never been born ~",
        };

        /// <summary>Lines the townsfolk fall back on when the server sends none (an older server).</summary>
        public static readonly string[] Fallback =
        {
            "Fair winds today. The fishing boats went out early.",
            "Bread went up again. A copper more for the same loaf.",
            "Mind the cart, stranger, the porters will not stop for you.",
            "My cousin sailed for the Indies last spring. Not a word since.",
            "The harbour master is in a foul mood. Some captain did not pay his dues.",
            "They say a pirate ship was seen off the cape.",
        };
    }
}

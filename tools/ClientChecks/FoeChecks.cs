using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>Whom TAB, Force Attack and the mark of the attack target take for an enemy (World/Foes): by the server's sign, never by the
    /// model. The objects are made as the server sends them.</summary>
    static class FoeChecks
    {
        const int People = 3205048, Creature = 3300001;

        static Entity Make(int id, ObjectKind kind, int model, params (string Name, object Value)[] properties)
        {
            var e = (Entity)Activator.CreateInstance(typeof(Entity), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { id }, null);
            typeof(Entity).GetProperty("Kind").SetValue(e, kind);
            typeof(Entity).GetProperty("Model").SetValue(e, model);
            foreach (var (name, value) in properties) e.Properties[name] = value;
            return e;
        }

        public static void Run(Action<bool, string> check, string runtime)
        {
            var cases = new (string What, Entity E, bool Foe, bool Tab)[]
            {
                ("a Viking Swordsman, who wears a people model", Make(100001, ObjectKind.Npc, People, ("SelectState", 1), ("RatioHP", 100)), true, true),
                ("a monster with a creature model", Make(100002, ObjectKind.Npc, Creature, ("SelectState", 1), ("RatioHP", 100)), true, true),
                ("a peaceful animal of the suburbs", Make(100003, ObjectKind.Npc, Creature, ("SelectState", 1)), true, true),
                ("a dead Viking", Make(100004, ObjectKind.Npc, People, ("SelectState", 1), ("Dead", 1)), true, false),
                ("a Viking without life left", Make(100005, ObjectKind.Npc, People, ("SelectState", 1), ("RatioHP", 0)), true, false),
                ("an enemy sailor on the deck", Make(100006, ObjectKind.Npc, People, ("SelectState", 1)), true, true),
                ("an own sailor on the deck", Make(100007, ObjectKind.Npc, People, ("SelectState", 28)), false, false),
                ("an own sailor with a creature model", Make(100008, ObjectKind.Npc, Creature, ("SelectState", 28)), false, false),
                ("a townsperson", Make(20614, ObjectKind.Npc, 3201071, ("SelectState", 23)), false, false),
                ("a city guard who is talked to", Make(890001, ObjectKind.Npc, People, ("SelectState", 23)), false, false),
                ("a city guard who fights the captain", Make(890002, ObjectKind.Npc, People, ("SelectState", 1)), false, true),
                ("an enemy in one of our rooms", Make(895001, ObjectKind.Npc, People, ("SelectState", 1)), true, true),
                ("a pet", Make(700001, ObjectKind.Npc, 3320205, ("PetLevel", 5), ("RatioHP", 100)), false, false),
                ("a pet with a sign", Make(700002, ObjectKind.Npc, 3320205, ("PetLevel", 5), ("SelectState", 1)), false, false),
                ("ore", Make(600001, ObjectKind.Npc, People, ("SelectState", 8)), false, false),
                ("a plant", Make(600002, ObjectKind.Npc, People, ("SelectState", 12)), false, false),
                ("a door", Make(500001, ObjectKind.Door, 0, ("SelectState", 5)), false, false),
                ("another captain", Make(300001, ObjectKind.Player, 3000001, ("SelectState", 1)), false, false),
                ("a creature of an older server without a sign", Make(100009, ObjectKind.Npc, Creature), true, true),
                ("a person of an older server without a sign", Make(100010, ObjectKind.Npc, People), false, false),
            };
            foreach (var c in cases)
                check(Foes.IsFoe(c.E) == c.Foe && Foes.TabMayChoose(c.E) == c.Tab, "enemies: " + c.What + (c.Tab ? " is chosen by TAB" : " is not chosen by TAB"));
            check(!Foes.IsFoe(null) && !Foes.Fights(null), "enemies: nobody is no enemy");

            // whom the auto fire may choose by itself at sea, as ClientSession.SendSeaNpc marks the ships
            var ships = new (string What, Entity E, bool Chosen)[]
            {
                ("a raider of the world map", Make(1, ObjectKind.OceanNpc, 0, ("SelectState", 3), ("Notoriety", 1)), true),
                ("a peaceful merchant of the world map", Make(2, ObjectKind.OceanNpc, 0, ("SelectState", 3), ("Notoriety", 0)), false),
                ("a patrol of an older server that hunts the captain", Make(3, ObjectKind.OceanNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("RatioHP", 40)), true),
                ("a raider already sunk", Make(4, ObjectKind.OceanNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("Dead", 1)), false),
                ("a drifter", Make(5, ObjectKind.OceanNpc, 0, ("SelectState", 12), ("Notoriety", 0)), false),
                ("a merchant he attacked himself, in their battle", Make(6, ObjectKind.SeaNpc, 0, ("SelectState", 3), ("Notoriety", 0)), true),
                ("an ally in a battle", Make(7, ObjectKind.SeaNpc, 0, ("SelectState", 28), ("Notoriety", 0)), false),
                ("a crate in a battle scene", Make(8, ObjectKind.SeaNpc, 0, ("SelectState", 12), ("Notoriety", 0)), false),
                ("a hostile nation's cruiser on the world map", Make(10, ObjectKind.OceanNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("GunsHold", 1)), false),
                ("a hostile nation's cruiser in a battle before her first volley", Make(11, ObjectKind.SeaNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("GunsHold", 1)), false),
                ("a cruiser that has struck him", Make(12, ObjectKind.SeaNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("GunsHold", 0)), true),
                ("a merchant he attacked by hand", Make(13, ObjectKind.SeaNpc, 0, ("SelectState", 3), ("Notoriety", 0), ("GunsHold", 0)), true),
                ("a raider beside the cruiser", Make(14, ObjectKind.SeaNpc, 0, ("SelectState", 3), ("Notoriety", 1), ("GunsHold", 0)), true),
                ("a monster on land", Make(9, ObjectKind.Npc, Creature, ("SelectState", 3)), false),
            };
            foreach (var s in ships)
                check(Foes.GunsMayChoose(s.E) == s.Chosen, "auto fire: " + s.What + (s.Chosen ? " is chosen" : " is left alone"));
            foreach (string file in new[] { "Game/WorldController.cs", "UI/Panels/AutoPanels070.cs" })
                check(File.ReadAllText(Path.Combine(runtime, file)).Contains("Foes.GunsMayChoose(e)"), "auto fire: " + Path.GetFileName(file) + " asks the same rule");
            string hud = File.ReadAllText(Path.Combine(runtime, "UI/Screens/HudScreen.cs"));
            check(Regex.IsMatch(hud, "void TickAmmo\\([\\s\\S]{0,400}UiData\\.Item\\(9, "), "guns: the number beside them is the magazine's, not the bag's");

            // the bots' and the autopilot's rule stands in the library; it comes with the branch of the following monsters
            var library = typeof(Entity).GetProperty("IsFoe");
            if (library == null) Console.WriteLine("  (the library has no Entity.IsFoe yet: its rule was not compared)");
            else
            {
                var other = cases.Where(c => c.E.Properties.ContainsKey("SelectState") && (bool)library.GetValue(c.E) != Foes.IsFoe(c.E)).Select(c => c.What).ToList();
                check(other.Count == 0, "enemies: the library and the client agree" + (other.Count > 0 ? ", not on " + string.Join(", ", other) : ""));
            }

            foreach (string file in new[] { "UI/Screens/HudScreen.cs", "UI/Panels/CommandFunctions.cs", "Game/WorldController.cs" })
            {
                string code = File.ReadAllText(Path.Combine(runtime, file));
                check(code.Contains("World.Foes.") && !Regex.IsMatch(code, "(?:bool foe|AttackTarget) = [^;]*EntityCategory\\.Monster") && !Regex.IsMatch(code, "\\(e\\.Category == EntityCategory\\.Monster \\|\\| e\\.Category"),
                    "enemies: " + Path.GetFileName(file) + " asks the server's sign, not the model");
            }
        }
    }
}

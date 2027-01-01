using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.World
{
    /// <summary>
    /// Whom the player fights on land: TAB, Force Attack and the mark of the attack target ask here. The server says it (SelectState 1,
    /// ClientSession.SendMonster), not the model: a Viking, a skeleton or a pirate wears a people model, and by the model he was a townsperson.
    /// The same rule as the library's Entity.IsFoe, which the bots and the autopilot use (ClientChecks FoeChecks compares the two).
    /// Entity.Category stays what it is: how a body looks and moves.
    /// </summary>
    public static class Foes
    {
        /// <summary>The server's sign of an enemy; 23 a person to talk to, 28 one's own sailor, 8, 9 and 12 ore, trees and plants.</summary>
        const int Hostile = 1;
        /// <summary>From here on the numbers behind the city guards belong to the enemies of our own rooms (server RoomCatalog).</summary>
        const int FirstRoomEnemy = 895_000;

        /// <summary>A monster, whatever it looks like; no guard of a city, no pet, no sailor of one's own.</summary>
        public static bool IsFoe(Entity e)
        {
            if (e == null || e.Kind != ObjectKind.Npc || e.IsCityGuard && e.Id < FirstRoomEnemy || e.Properties.ContainsKey("PetLevel")) return false;
            // an older server sends no sign: by the model then
            return e.Properties.ContainsKey("SelectState") ? e.Int("SelectState") == Hostile : e.Category == EntityCategory.Monster;
        }

        /// <summary>A foe, or a guard of a city who fights this captain; the guard an honest captain talks to is none.</summary>
        public static bool Fights(Entity e) => IsFoe(e) || e != null && e.IsCityGuard && e.Int("SelectState") == Hostile;

        /// <summary>Whom TAB may choose on land besides players.</summary>
        public static bool TabMayChoose(Entity e) => Fights(e) && e.Int("Dead") == 0 && e.Int("RatioHP", 100) > 0;

        /// <summary>The cannon crosshair over a ship (server ClientSession.SeaHostileSelectState); 28 an ally, 12 a drifter or a crate.</summary>
        const int Gunned = 3;

        /// <summary>Which ship the client's auto fire may choose by itself. On the world map only one the server marks as this captain's
        /// enemy (Notoriety 1, ClientSession.HostileToMe): peaceful merchants carry the same crosshair, and firing on them cost amity.
        /// In a battle scene everybody under the crosshair is in the captain's own fight, also a merchant he attacked himself.
        /// Never one with the server's GunsHold: a nation's ship or a peaceful one that he did not attack by hand and that has not struck
        /// him, however hostile she is (ClientSession.HoldsFire); an older server does not send it.
        /// The same rule as the autopilot's (SeaBattleBehaviour.Prey).</summary>
        public static bool GunsMayChoose(Entity e)
        {
            if (e == null || e.Kind != ObjectKind.SeaNpc && e.Kind != ObjectKind.OceanNpc) return false;
            if (e.Int("Dead") != 0 || e.Int("RatioHP", 100) <= 0 || e.Int("SelectState", Gunned) != Gunned) return false;
            if (e.Int("GunsHold") != 0) return false;
            return e.Kind == ObjectKind.SeaNpc || e.Int("Notoriety", 1) > 0;
        }
    }
}

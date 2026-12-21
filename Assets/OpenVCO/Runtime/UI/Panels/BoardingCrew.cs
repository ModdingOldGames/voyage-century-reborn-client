using System.Collections.Generic;
using OpenVCO.Client;

namespace OpenVCO.UI
{
    /// <summary>
    /// The crew panel's data on the boarding deck (vco-server-emulator BoardingDirectory.Crew, SeaEvent BoardingCrew):
    /// "BoardingCrew encounter ended row..." with a row "id,side,kind,hp,maxHp,sp,maxSp,photo" per unit, side 0 = the
    /// player's own side (himself, then his deck sailors), 1 = the enemy (the captain, then his sailors). The server sends it
    /// whenever an HP (or the captain's SP) changes and once more with ended = 1 when the fight is decided. Fallen units stay
    /// in the list with 0 HP: the HUD greys them out in place (HudScreen.TickCrew). Cleared on BoardingEnd and on any scene
    /// change, so the panel never outlives the deck.
    /// </summary>
    public static class BoardingCrew
    {
        public const int KindPlayer = 0, KindSailor = 1, KindCaptain = 2;

        public sealed class Unit
        {
            public int Id, Side, Kind, Hp, MaxHp, Sp, MaxSp, Photo;
            public bool Down => Hp <= 0;
            public bool Own => Side == 0;
        }

        static readonly List<Unit> _units = new List<Unit>();

        public static IReadOnlyList<Unit> Units => _units;

        /// <summary>A deck fight runs and its panel is to be shown.</summary>
        public static bool Active { get; private set; }

        /// <summary>The fight the panel belongs to (0 = none).</summary>
        public static int Encounter { get; private set; }

        public static void Read(ScriptCommand cmd)
        {
            if (!int.TryParse(cmd.Word(1), out int encounter)) return;
            bool ended = cmd.Word(2) == "1";
            _units.Clear();
            for (int i = 3; i < cmd.Words.Length; i++)
            {
                string[] f = cmd.Words[i].Split(',');
                if (f.Length < 8) continue;
                var v = new int[8];
                bool ok = true;
                for (int k = 0; k < 8 && ok; k++) ok = int.TryParse(f[k], out v[k]);
                if (!ok) continue;
                _units.Add(new Unit { Id = v[0], Side = v[1], Kind = v[2], Hp = v[3], MaxHp = v[4], Sp = v[5], MaxSp = v[6], Photo = v[7] });
            }
            Encounter = encounter;
            Active = !ended && _units.Count > 0;
            if (!Active) _units.Clear();
        }

        public static void Clear()
        {
            _units.Clear();
            Active = false;
            Encounter = 0;
        }

        public static Unit Find(int id)
        {
            if (!Active || id == 0) return null;
            foreach (var u in _units) if (u.Id == id) return u;
            return null;
        }

        /// <summary>A standing sailor of the player's own side: a patient for the support stunts, never an attack target.</summary>
        public static bool IsOwnSailor(int id) => Find(id) is Unit u && u.Own && u.Kind == KindSailor && !u.Down;
    }
}

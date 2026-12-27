using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Formats.Ui;
using OpenVCO.Protocol;

namespace OpenVCO.UI
{
    /// <summary>
    /// The gates of the scene as the server sends them, for the rings on the minimap and the town map (ExitRings): 0.70's map
    /// files leave some out and have others in the wrong place. A map asks once a frame and arranges its rings again only when
    /// the gates have changed (they arrive a moment after the scene).
    /// </summary>
    public sealed class MapGates
    {
        readonly List<(float X, float Z, string Name)> _gates = new List<(float X, float Z, string Name)>();
        int _key;

        /// <summary>Marks whose 0.70 name tells of another place than the way there leads to: (scene, key in the map file) and the
        /// key of the right name, which 0.70 has in every language. Alexandria Suburb's gate leads to the port; its map file
        /// says "Go to Alexander City", which is right in the city's tavern.</summary>
        static readonly Dictionary<(int Scene, string Key), string> Names = new Dictionary<(int Scene, string Key), string>
        {
            [(1032999, "IDName00010426")] = "IDName00006205", // To Alexander Port
        };

        /// <summary>The key of the name a map shows for a mark of the scene.</summary>
        public static string NameKey(int scene, string key)
            => key != null && Names.TryGetValue((scene, key.Trim()), out var right) ? right : key ?? "";

        /// <summary>A map has loaded its marks anew: the next Changed says yes when there are gates.</summary>
        public void Reset() => _key = 0;

        /// <summary>Reads the gates; true when they are not those of the last call.</summary>
        public bool Changed(GameClient c)
        {
            int key = 0;
            foreach (var e in c.World.Entities.Values)
                if (IsGate(e)) key = unchecked(key + e.Id * 397 + (int)(e.X * 10f) * 31 + (int)(e.Z * 10f) + 1);
            if (key == _key) return false;
            _key = key;
            _gates.Clear();
            foreach (var e in c.World.Entities.Values)
                if (IsGate(e)) _gates.Add((e.X, e.Z, Loc.English(e.Name ?? "")));
            return true;
        }

        /// <summary>A land exit: a door with the door cursor, not one of the battlefield marks at sea (939xxx).</summary>
        static bool IsGate(OpenVCO.Client.World.Entity e) => e.Kind == ObjectKind.Door && e.Int("SelectState", 0) == 5 && !(e.Id >= 939000 && e.Id < 940000);

        /// <summary>Which mark moves to which gate, and which gates need a ring of their own (mark -1).</summary>
        public List<(int Mark, float X, float Z, string Name)> Arrange(IReadOnlyList<(ExitRings.Icon Icon, float X, float Z, string Name)> marks)
        {
            var rings = new List<(int Mark, float X, float Z, string Name)>();
            foreach (var (mark, gate) in ExitRings.Arrange(marks, _gates)) rings.Add((mark, _gates[gate].X, _gates[gate].Z, Loc.Tr(_gates[gate].Name)));
            return rings;
        }
    }
}

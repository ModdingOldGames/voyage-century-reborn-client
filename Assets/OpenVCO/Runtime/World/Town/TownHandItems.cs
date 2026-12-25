using System;
using System.Collections.Generic;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// A few 0.70 people have something in the right hand that belongs to their body mesh: a walking stick, a drawn sword. No slot
    /// can take it off them, so it stayed in the fist beside a saw or a barrel. Townsfolk are drawn without it (the triangles are left
    /// out of a copy of the mesh); real NPCs keep theirs. Plain arithmetic, so that tools/ClientChecks goes through every model with it.
    /// </summary>
    public static class TownHandItems
    {
        /// <summary>The models of the town lists that hold something of their own; the check fails when one is missing here.</summary>
        public static readonly HashSet<int> Models = new HashSet<int> { 3202020, 3205022, 3206022, 3207022, 3205105 };

        /// <summary>A bare hand's skin never reaches this far (m) from the hand's point (measured: 0.19 at most).</summary>
        public const float Reach = .25f;

        /// <summary>Which triangles are held things: connected pieces that hang on the hand's bones alone (the hand itself runs on into
        /// the wrist), if one of them reaches out of the hand; its hilt or knob goes with it. position: vertex to x, y, z; weight: vertex
        /// to its weight on the hand's bones. reach 0 finds every loose piece.</summary>
        public static bool[] Held(int[] triangles, int vertices, Func<int, (float X, float Y, float Z)> position, Func<int, float> weight, (float X, float Y, float Z) hand, float reach = Reach)
        {
            var parent = new int[vertices];
            var first = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < vertices; v++)
            {
                // the seams of the texture split vertices: join those at one place again
                var p = position(v);
                var key = ((int)Math.Round(p.X * 2000f), (int)Math.Round(p.Y * 2000f), (int)Math.Round(p.Z * 2000f));
                if (first.TryGetValue(key, out int same)) parent[v] = same; else { first[key] = v; parent[v] = v; }
            }
            int Root(int v) { while (parent[v] != v) v = parent[v] = parent[parent[v]]; return v; }
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                parent[Root(triangles[i])] = Root(triangles[i + 1]);
                parent[Root(triangles[i + 1])] = Root(triangles[i + 2]);
            }
            var far = new Dictionary<int, float>();
            var loose = new HashSet<int>();
            foreach (int v in triangles)
            {
                int r = Root(v);
                if (weight(v) < .8f) loose.Add(r);
                var p = position(v);
                float x = p.X - hand.X, y = p.Y - hand.Y, z = p.Z - hand.Z, d = (float)Math.Sqrt(x * x + y * y + z * z);
                far[r] = far.TryGetValue(r, out float f) ? Math.Max(f, d) : d;
            }
            var held = new bool[triangles.Length / 3];
            bool any = false;
            foreach (var piece in far) if (!loose.Contains(piece.Key) && piece.Value > reach) any = true;
            for (int i = 0; any && i < held.Length; i++) held[i] = !loose.Contains(Root(triangles[i * 3]));
            return held;
        }
    }
}

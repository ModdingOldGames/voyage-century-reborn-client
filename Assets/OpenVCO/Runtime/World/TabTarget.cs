using System.Collections.Generic;

namespace OpenVCO.World
{
    /// <summary>
    /// TAB (0.70 dlgAutoPlay "Use TAB to locate monsters", system_set.ini TabPlayer): the nearest target first, then the next nearest that was not
    /// shown yet. All shown, or nothing pressed for a while: from the nearest again.
    /// </summary>
    public sealed class TabTarget
    {
        /// <summary>[RE] dlgAutoPlay takes a monster within 100 m; what is farther than this is a dot nobody can tell apart.</summary>
        public const float LandReach = 100f;
        public const double Forget = 6;

        readonly HashSet<int> _shown = new HashSet<int>();
        double _last = double.NegativeInfinity;

        /// <summary>The next target of <paramref name="nearestFirst"/>, 0 = none.</summary>
        public int Next(IReadOnlyList<int> nearestFirst, int current, double now)
        {
            if (now - _last > Forget) _shown.Clear();
            _last = now;
            if (current != 0) _shown.Add(current);
            foreach (int id in nearestFirst)
                if (_shown.Add(id)) return id;
            _shown.Clear();
            foreach (int id in nearestFirst)
                if (id != current || nearestFirst.Count == 1) { _shown.Add(id); return id; }
            return 0;
        }
    }
}

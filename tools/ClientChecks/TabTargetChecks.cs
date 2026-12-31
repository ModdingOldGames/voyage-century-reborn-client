using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>TAB (World/TabTarget): nearest first, everyone once, then from the nearest again.</summary>
    static class TabTargetChecks
    {
        public static void Run(Action<bool, string> check)
        {
            var near = new List<int> { 5, 9, 2, 7 };
            var tab = new TabTarget();
            var got = new List<int>();
            int now = 0;
            for (int i = 0; i < 9; i++) got.Add(now = tab.Next(near, now, i));
            check(got.Take(4).SequenceEqual(near) && got.Skip(4).Take(4).OrderBy(x => x).SequenceEqual(near.OrderBy(x => x)) && got.Zip(got.Skip(1), (a, b) => a != b).All(x => x), "TAB: " + string.Join(" ", got));
            check(tab.Next(near, 0, 100) == 5, "TAB: after a pause the nearest is the first");
            check(tab.Next(near, 5, 200) == 9, "TAB: the nearest is the target already: the next one");
            check(tab.Next(new List<int>(), 5, 201) == 0 && tab.Next(new List<int> { 5 }, 5, 202) == 5 && tab.Next(new List<int> { 5 }, 5, 203) == 5, "TAB: nobody near, and one alone");
        }
    }
}

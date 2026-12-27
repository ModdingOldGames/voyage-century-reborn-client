using System;
using System.Collections.Generic;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Which sail corner labels of a ship make one sail (ShipFactory.BuildSails). A label "st701_3" is corner 3 of sail "st701".
    /// The name alone is not unique across a ship's parts: the Caraoelle Sailboat's main and mizzen yards (2011070,
    /// 2211470_rey24_01 and 2211770_rey27_01) both call their lateen corners st701_1..3, and the Cruiser (2011010) repeats sf102
    /// and ss702 on two yards each; grouped by name, the second yard's corners overwrote the first's and one sail was never drawn
    /// (Soldier96, 2026-12-26: "a yard without a sail"). A name whose corners come from more than one part, with a corner number
    /// claimed twice, is split by part. A sail drawn across parts with distinct corners (a jib from the mast to the bowsprit)
    /// stays one.
    /// </summary>
    public static class SailGroups
    {
        /// <summary>The sail key of each label (by index), or null when the label is no corner ("name_N").</summary>
        public static string[] Keys(IReadOnlyList<(int Part, string Name)> labels)
        {
            var keys = new string[labels.Count];
            var corners = new int[labels.Count];
            var owners = new Dictionary<string, Dictionary<int, int>>(); // name -> corner -> part (-1: two parts)
            for (int i = 0; i < labels.Count; i++)
            {
                string name = labels[i].Name ?? "";
                int us = name.LastIndexOf('_');
                if (us < 2 || !int.TryParse(name.Substring(us + 1), out int corner)) continue;
                keys[i] = name.Substring(0, us);
                corners[i] = corner;
            }
            var split = new HashSet<string>();
            for (int i = 0; i < labels.Count; i++)
            {
                if (keys[i] == null) continue;
                if (!owners.TryGetValue(keys[i], out var byCorner)) owners[keys[i]] = byCorner = new Dictionary<int, int>();
                if (byCorner.TryGetValue(corners[i], out int part) && part != labels[i].Part) split.Add(keys[i]);
                else byCorner[corners[i]] = labels[i].Part;
            }
            for (int i = 0; i < labels.Count; i++)
                if (keys[i] != null && split.Contains(keys[i])) keys[i] = labels[i].Part + "/" + keys[i];
            return keys;
        }
    }
}

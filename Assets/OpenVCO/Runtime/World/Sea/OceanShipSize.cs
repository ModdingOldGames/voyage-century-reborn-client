using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Models;

namespace OpenVCO.World.Sea
{
    /// <summary>
    /// Drawn size of the small world-map ships (models/object/6011NNN.gm, about 1/22 of the hull). The owner (2026-12-24):
    /// high-tier ships grew too big on the sea map; none may be bigger than the biggest everyday ship of 0.70's own sea map.
    /// Ceiling: the longest and the tallest model of the launch block that scene 1000001.ini preloads first (premodel2-24,
    /// 6011001-6011034), both the Destroyer 6011029: 2.366 long, 1.73 high (GM header bounds). A model above it is drawn
    /// smaller by one even factor that fits it under both; everything else keeps its 0.70 size. Every ship on the world map
    /// (own, other players', bots, NPCs and pirates) is drawn through <see cref="Factor(int, string)"/>. Drawing only: speed,
    /// arrival distances and the server's collision stay. The same rule and its test over all 0.70 models are in the
    /// server repo (src/OpenVCO.Formats/Models/OceanShipScale.cs, tests OceanShipScaleTests).
    /// </summary>
    public static class OceanShipSize
    {
        /// <summary>Length (bounds z) of the longest launch-block world-map ship, the Destroyer 6011029.</summary>
        public const float MaxLength = 2.3663f;
        /// <summary>Height (bounds y, keel to masthead) of the tallest launch-block world-map ship, also 6011029.</summary>
        public const float MaxHeight = 1.7296f;

        static readonly Dictionary<int, float> Cache = new Dictionary<int, float>();

        /// <summary>World-map ship models: 6011001-6011998 except the battlefield marker 6011099.</summary>
        public static bool IsWorldMapShip(int model) => model > 6011000 && model < 6011999 && model != 6011099;

        /// <summary>The scale for header bounds (x beam, y height, z length): 1, or less.</summary>
        public static float Factor(float height, float length)
        {
            float f = 1f;
            if (length > MaxLength) f = Math.Min(f, MaxLength / length);
            if (height > MaxHeight) f = Math.Min(f, MaxHeight / height);
            return f;
        }

        /// <summary>The scale for a world-map ship model whose hull file is at <paramref name="gmPath"/> (1 when unreadable).</summary>
        public static float Factor(int model, string gmPath)
        {
            if (!IsWorldMapShip(model)) return 1f;
            if (Cache.TryGetValue(model, out float f)) return f;
            f = 1f;
            try
            {
                if (!string.IsNullOrEmpty(gmPath) && File.Exists(gmPath))
                {
                    var size = GmModel.Load(gmPath).BoundsSize;
                    f = Factor(size.Y, size.Z);
                }
            }
            catch (Exception) { f = 1f; }
            Cache[model] = f;
            return f;
        }
    }
}

using System;
using System.Collections.Generic;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// The day of a town by its clock (OpenVCO addition, server docs/city-life.md "Day and night"): how full streets and taverns
    /// are, who is out and when. One game hour is one real minute, so every change here is spread over minutes. Our own numbers;
    /// 0.70 has no townsfolk. Plain arithmetic, checked by tools/ClientChecks.
    /// </summary>
    public static class TownDay
    {
        // hour, share: joined smoothly, over midnight as well
        static readonly float[] StreetCurve = { 0f, .24f, 3f, .18f, 5f, .24f, 7f, .7f, 9f, 1f, 17f, 1f, 19f, .62f, 21f, .34f, 24f, .24f };
        static readonly float[] TavernCurve = { 0f, 1.1f, 2f, .7f, 5f, .5f, 10f, .6f, 15f, .75f, 18f, 1f, 20f, 1.35f, 23f, 1.35f, 24f, 1.1f };

        /// <summary>How many of its people a street shows, 0..1 of the busiest hour.</summary>
        public static float Streets(float hour) => At(StreetCurve, hour);

        /// <summary>The same for a tavern: 1 at six in the evening, fuller until midnight.</summary>
        public static float Taverns(float hour) => At(TavernCurve, hour);

        /// <summary>Children play from eight until half past five; then they go home.</summary>
        public static bool ChildrenOut(float hour) => hour >= 8f && hour < 17.5f;

        /// <summary>Good-natured drunks near the tavern: one from nine, two around midnight, none by five.</summary>
        public static int Drunks(float hour) => hour >= 22f || hour < 3f ? 2 : hour >= 20.75f || hour < 4.5f ? 1 : 0;

        /// <summary>The watch carries its lanterns lit.</summary>
        public static bool Lanterns(float hour) => hour >= 18.75f || hour < 5.5f;

        /// <summary>Pigeons, hens and gulls are about in daylight; stray dogs go to sleep late, cats never.</summary>
        public static bool BirdsOut(float hour) => hour >= 5.75f && hour < 18.75f;
        public static bool DogsOut(float hour) => hour >= 5.5f && hour < 22f;

        /// <summary>People on their way home rather look in at the tavern.</summary>
        public static bool TavernCalls(float hour) => hour >= 17.5f && hour < 23f;

        /// <summary>How much of the crowd stays out in the rain (vendors, porters and the watch are not counted out).</summary>
        public static float InRain(float amount) => amount <= .12f ? 1f : amount < .6f ? .6f : .42f;

        /// <summary>Small places with something of a village: only here hens scratch about (owner decision 2026-12-23).</summary>
        public static readonly HashSet<int> Villages = new HashSet<int>
        {
            1004002, 1036002, 1038002, 1039002, 1040002, 1042002, 1043002, 1049002, 1051002, 1052002, 1059001, 1060001,
            1504002, 1505002, 1508012, 1509002, 1509012, 1603001, 1603003, 1603004, 1603011, 1603012, 1701002, 1702002, 1703002,
        };

        static float At(float[] curve, float hour)
        {
            hour = (hour % 24f + 24f) % 24f;
            for (int i = 2; i < curve.Length; i += 2)
            {
                if (hour > curve[i]) continue;
                float t = (hour - curve[i - 2]) / (curve[i] - curve[i - 2]);
                t = t * t * (3f - 2f * t);
                return curve[i - 1] + (curve[i + 1] - curve[i - 1]) * t;
            }
            return curve[1];
        }
    }
}

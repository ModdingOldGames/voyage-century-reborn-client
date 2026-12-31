using System;

namespace OpenVCO.UI
{
    /// <summary>
    /// What can be gathered, on the minimap and the big map: plants and crops as round leaf-green dots, ore, stone and timber as
    /// light grey diamonds, each with a thin dark rim. 0.70 draws them as the white squares of the people, because the server
    /// sends them as such objects. The shapes differ as well, for eyes that cannot tell the green from the grey, and both differ
    /// from the captain's bright green arrow. No Unity types here: tools/ClientChecks looks at it.
    /// </summary>
    public static class GatherDots
    {
        public enum Kind { None, Plant, Resource }

        /// <summary>Object numbers of the server's gathering spots and planted crops (Crops070.FirstGatherSpotId up to its last crop).</summary>
        public const int FirstId = 900000, LastId = 939999;
        /// <summary>Width on the map; the squares of the people are 6.</summary>
        public const float Size = 11f;
        /// <summary>Pixels of the drawn picture's side.</summary>
        public const int Pixels = 44;

        /// <summary>By the object's number and its SelectState (MouseShape.ini: 8 ore heap, 9 tree, 12 can be picked up).</summary>
        public static Kind Of(int id, int selectState)
        {
            if (id < FirstId || id > LastId) return Kind.None;
            return selectState == 12 ? Kind.Plant : selectState == 8 || selectState == 9 ? Kind.Resource : Kind.None;
        }

        /// <summary>The second line of the dot's tooltip.</summary>
        public static string Words(Kind kind) => kind == Kind.Plant ? "Plants and crops" : "Ore, stone and timber";

        /// <summary>A pixel of the dot's picture.</summary>
        public static (byte R, byte G, byte B, byte A) Pixel(Kind kind, int x, int y)
        {
            const float unit = Pixels / Size, half = Size / 2f;
            float u = Math.Abs((x + 0.5f) / unit - half), v = Math.Abs((y + 0.5f) / unit - half);
            // distance from the middle: a circle's, or that of a square standing on its corner
            float d = kind == Kind.Plant ? (float)Math.Sqrt(u * u + v * v) : (u + v) * 0.70711f;
            float edge = kind == Kind.Plant ? 4.8f : 3.85f, fill = edge - 1.2f;
            float inside = Clamp((edge - d) * unit + 0.5f), body = Clamp((fill - d) * unit + 0.5f);
            var c = kind == Kind.Plant ? (R: 92, G: 150, B: 56) : (R: 158, G: 163, B: 170);
            return (Mix(20, c.R, body), Mix(24, c.G, body), Mix(16, c.B, body), (byte)(255 * inside));
        }

        static float Clamp(float t) => t < 0f ? 0f : t > 1f ? 1f : t;
        static byte Mix(int a, int b, float t) => (byte)(a + (b - a) * t);
    }
}

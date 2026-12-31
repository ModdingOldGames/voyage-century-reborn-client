using System;
using System.IO;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The dots of what can be gathered: which object gets which, and that they can be told apart.</summary>
    static class GatherDotChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            check(GatherDots.FirstId == Crops070.FirstGatherSpotId && GatherDots.LastId == Crops070.FirstCropId + Crops070.CropIdCount - 1, "gathering dots: the server's object numbers");
            check(GatherDots.Of(900001, 8) == GatherDots.Kind.Resource && GatherDots.Of(900001, 9) == GatherDots.Kind.Resource, "gathering dots: ore and timber are resources");
            check(GatherDots.Of(900001, 12) == GatherDots.Kind.Plant && GatherDots.Of(930000, 12) == GatherDots.Kind.Plant, "gathering dots: wild plants and crops are plants");
            check(GatherDots.Of(100, 23) == GatherDots.Kind.None && GatherDots.Of(100, 12) == GatherDots.Kind.None && GatherDots.Of(940000, 12) == GatherDots.Kind.None && GatherDots.Of(900001, 1) == GatherDots.Kind.None,
                "gathering dots: people, monsters and things on the ground keep their marks");

            int n = GatherDots.Pixels, mid = n / 2;
            (byte R, byte G, byte B, byte A) Plant(int x, int y) => GatherDots.Pixel(GatherDots.Kind.Plant, x, y);
            (byte R, byte G, byte B, byte A) Stone(int x, int y) => GatherDots.Pixel(GatherDots.Kind.Resource, x, y);
            var leaf = Plant(mid, mid); var grey = Stone(mid, mid);
            check(leaf.A == 255 && leaf.G > leaf.R + 40 && leaf.G > leaf.B + 40 && leaf.R > 80 && leaf.G <= 160, "a plant's dot is leaf green, clearly darker than the captain's bright green arrow");
            check(grey.A == 255 && Math.Abs(grey.R - grey.B) <= 12 && grey.R >= 150 && grey.R <= 200, "a resource's dot is a light grey, darker than the people's squares");
            // the picture ends in a dark rim in every direction, and the corners tell the shapes apart
            foreach (var (name, at) in new (string, Func<int, int, (byte R, byte G, byte B, byte A)>)[] { ("plant", Plant), ("resource", Stone) })
            {
                var row = Enumerable.Range(0, mid).Select(x => at(x, mid)).Where(p => p.A == 255).ToList();
                check(row.Count > 0 && row[0].R < 60 && row[0].G < 60 && Enumerable.Range(0, n).All(i => at(0, i).A < 128 || at(0, i).G < 60), "the " + name + "'s dot has a dark rim");
            }
            int corner = (int)(mid * 0.45f);
            check(Plant(corner, corner).A == 255 && Stone(corner, corner).A == 0, "round for plants, angular for ore and timber");

            foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
            {
                string table = File.ReadAllText(Path.Combine(runtime, "..", "..", "StreamingAssets", "OpenVCO", "i18n", language, "client-ui.json"));
                check(new[] { GatherDots.Kind.Plant, GatherDots.Kind.Resource }.All(k => table.Contains("\"" + GatherDots.Words(k) + "\": ")), language + ": the kinds of gathering dots are translated");
            }
        }
    }
}

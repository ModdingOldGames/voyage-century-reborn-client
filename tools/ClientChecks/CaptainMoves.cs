using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Animation;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// The movement file a captain really plays, found the way the game finds it: the figure's own ini (3001001 man, 3001002 woman)
    /// names it. man.ani and woman.ani belong to townsfolk; many of their clips have the same names, some even the same
    /// movements, but their blows are others and mark the hit in another way.
    /// </summary>
    sealed class CaptainMoves
    {
        public Skeleton Skeleton;
        public AniFile Clips;
        public string Sex, File;
        /// <summary>The newer set of the Control Panel (animation_new) instead of 0.70's default.</summary>
        public bool Modern;

        /// <summary>Both sets of both captains; empty, with a line that says so, where no 0.70 install is named.</summary>
        public static List<CaptainMoves> All(string what)
        {
            var found = new List<CaptainMoves>();
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string resource = client == null ? null : Path.Combine(client, "resource");
            if (resource == null || !Directory.Exists(resource)) { Console.WriteLine("skip  " + what + ": VCO_CLIENT_PATH names no 0.70 install"); return found; }
            foreach (bool modern in new[] { false, true })
            foreach (string sex in new[] { "man", "woman" })
            {
                string set = modern ? "animation_new" : "animation";
                string ini = Path.Combine(resource, "ini", "objects", (sex == "man" ? 3001001 : 3001002) + ".ini");
                string name = System.IO.File.ReadLines(ini).Select(l => l.Split('=')).Where(p => p.Length == 2 && p[0].Trim() == "ANIMATION").Select(p => p[1].Trim()).First(n => n.Length > 0);
                string file = Path.Combine(resource, set, name + ".ani");
                if (!System.IO.File.Exists(file)) { Console.WriteLine("skip  " + what + ": no " + set + "/" + name + ".ani"); continue; }
                found.Add(new CaptainMoves
                {
                    Sex = sex, Modern = modern, File = set + "/" + name + ".ani", Clips = AniFile.Load(file),
                    Skeleton = new Skeleton(AnFile.Load(Path.Combine(resource, set, sex + ".an")), BonFile.Load(Path.Combine(resource, "animation", sex + ".bon"))), // the newer set has no bones of its own
                });
            }
            return found;
        }
    }
}

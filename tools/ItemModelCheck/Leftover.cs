using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>
    /// "ItemModelCheck leftover &lt;folder&gt;": pictures a finished build still carries although their texture pack stands in for
    /// them (what <see cref="TexturePack.Slim"/> takes out). It changes nothing and fails when it finds one.
    /// </summary>
    static class Leftover
    {
        public static int Run(string root)
        {
            if (!Directory.Exists(root)) { Console.Error.WriteLine("no folder " + root); return 2; }
            var left = Find(root);
            foreach (var (what, bytes) in left.Take(20)) Console.WriteLine($"LEFT {what} ({bytes} bytes)");
            Console.WriteLine($"{left.Count} leftover picture(s), {left.Sum(l => l.Bytes) / 1e6:0.0} MB: {root}");
            return left.Count > 0 ? 1 : 0;
        }

        static List<(string What, long Bytes)> Find(string root)
        {
            var left = new List<(string What, long Bytes)>();
            string Rel(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
            foreach (var i in ItemModelInfo.Scan(root))
            {
                foreach (string glb in new[] { i.Glb, i.Side("m") })
                {
                    if (!File.Exists(glb)) continue;
                    var all = File.ReadAllBytes(glb);
                    var read = GlbFile.Read(all);
                    int less = read.WithoutImages(image => SharedPictures.Named(read, image) != null ? null : "x").Length;
                    if (Embedded(read)) left.Add((Rel(glb) + " holds its pictures", Math.Max(0, all.Length - less)));
                }
                var gloves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int d = 0; i.Glove(d) is string glove && File.Exists(glove); d++) gloves.Add(Path.GetFullPath(glove));
                for (int d = 0; File.Exists(i.Texture(d)); d++)
                    if (!gloves.Contains(Path.GetFullPath(i.Texture(d)))) left.Add((Rel(i.Texture(d)), new FileInfo(i.Texture(d)).Length));
            }
            string shared = Path.Combine(root, "pictures");
            if (Directory.Exists(shared))
                foreach (string png in Directory.GetFiles(shared, "*.png"))
                {
                    var (w, h) = PngImage.Size(File.ReadAllBytes(png));
                    if (TexturePack.CanPack(w, h)) left.Add((Rel(png), new FileInfo(png).Length));
                }
            return left;
        }

        static bool Embedded(GlbFile glb) =>
            Enumerable.Range(0, glb.Json["images"].Count).Any(i => SharedPictures.Named(glb, i) == null && glb.Json["images"][i]["bufferView"].Exists);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    static class Program
    {
        const string Usage = @"ItemModelCheck: checks original item, ship and prop models before delivery (docs/item-models.md).

  ItemModelCheck check <folder> [--client <voyage>] [--quiet]
      <folder> is one model folder or a whole delivery folder. Prints pass / WARN / FAIL / skip per rule.
      Exit code 0: no FAIL. 1: at least one FAIL. 2: nothing to check.
      --client: the 0.70 install's ""voyage"" folder; found by itself next to the repositories. Read only. Without it
      the rig, fist and copied-mesh rules are skipped.
  ItemModelCheck package <delivery> <ItemModels> [--only weapon,hat,body,prop,ship,carried]
      Copies what the game needs (.glb, .png, .json) of every model that passes, or of these kinds only, and writes
      fallbacks.json. LICENSE.txt is copied when the folder has none, CHANGELOG.md with a whole delivery.
      Previews, .blend files and logs are never copied.
  ItemModelCheck hats <folder> [--client <voyage>] [--all]
      Every hat of a delivery (or one hat's folder) on every 0.70 head it can meet: the hair that sticks out of the crown
      before and after the client tucks it in, in cm2 and cm. Needs the 0.70 install. --all prints every head, not only
      the bad ones. Exit code 1 when hair still comes through somewhere.
  ItemModelCheck packaged <ItemModels>
      Fails when a folder made by ""package"" holds anything else: a preview, a .blend, a log, a test model. The Unity
      build stops on the same problems.
  ItemModelCheck testmodels <out> [--client <voyage>]
      Writes procedural test models, one of each kind and damaged ones.
  ItemModelCheck compare <file.GM> <file.glb> [--ship]
      Loader test: a gm2gltf export read back against its original.";

        static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var words = new List<string>();
            string client = null, only = null;
            bool quiet = false, all = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--client" && i + 1 < args.Length) client = args[++i];
                else if (args[i] == "--only" && i + 1 < args.Length) only = args[++i];
                else if (args[i] == "--quiet") quiet = true;
                else if (args[i] == "--all") all = true;
                else words.Add(args[i]);
            }
            if (client != null && !IsClient(client)) { Console.Error.WriteLine("no 0.70 install at " + client); return 2; }
            client ??= FindClient();
            switch (words.Count > 0 ? words[0] : "")
            {
                case "check" when words.Count == 2: return Check(words[1], client, quiet);
                case "package" when words.Count == 3: return Package(words[1], words[2], client, only);
                case "hats" when words.Count == 2: return Hats.Run(words[1], client, all);
                case "packaged" when words.Count == 2: return Packaged(words[1]);
                case "testmodels" when words.Count == 2: TestModels.Write(words[1], client); return 0;
                case "compare" when words.Count >= 3: return Compare(words[1], words[2]);
                default: Console.WriteLine(Usage); return 2;
            }
        }

        static bool IsClient(string p) => File.Exists(Path.Combine(p, "resource/animation/man.an"));

        static string FindClient()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                foreach (string rel in new[] { "VCO/Voyage Century Online 0.70/voyage", "Voyage Century Online 0.70/voyage" })
                    if (IsClient(Path.Combine(d.FullName, rel))) return Path.Combine(d.FullName, rel);
            return null;
        }

        static int Check(string folder, string client, bool quiet)
        {
            var rules = new Rules(client) { Quiet = quiet };
            var one = ItemModelInfo.Read(Path.GetFullPath(folder));
            var infos = one != null ? new List<ItemModelInfo> { one } : ItemModelInfo.Scan(folder);
            if (infos.Count == 0) { Console.Error.WriteLine($"no model folder (<id>_<slug> with one of our ids) in {folder}"); return 2; }
            foreach (var info in infos) rules.Check(info);
            if (one == null) rules.Delivery(folder);
            Console.WriteLine($"{infos.Count} model(s): {rules.Passed} passed, {rules.Failed} failed, {rules.Warned} warnings, {rules.Skipped} skipped");
            return rules.Failed > 0 ? 1 : 0;
        }

        /// <summary>The check of the build guard, for any folder: a finished build or a publication as well.</summary>
        static int Packaged(string folder)
        {
            if (!Directory.Exists(folder)) { Console.Error.WriteLine("no folder " + folder); return 2; }
            var bad = ItemModelPackage.Problems(Path.GetFullPath(folder));
            foreach (string b in bad) Console.WriteLine("FAIL " + b);
            Console.WriteLine($"{ItemModelInfo.Scan(folder).Count} model(s): {(bad.Count == 0 ? "clean" : bad.Count + " problem(s)")}");
            return bad.Count > 0 ? 1 : 0;
        }

        static int Package(string from, string to, string client, string only)
        {
            var kinds = new List<ItemModelKind>();
            foreach (string k in (only ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse(k.Trim(), true, out ItemModelKind kind) || kind == ItemModelKind.None) { Console.Error.WriteLine($"--only: \"{k}\" is not a kind"); return 2; }
                kinds.Add(kind);
            }
            var fallbacks = ItemModelPackage.ReadFallbacks(Path.Combine(to, ItemModelPackage.FallbackFile));
            int refused = 0;
            Directory.CreateDirectory(to);
            foreach (var info in ItemModelInfo.Scan(from))
            {
                if (kinds.Count > 0 && !kinds.Contains(info.Kind)) continue;
                var rules = new Rules(client) { Quiet = true };
                rules.Check(info);
                if (rules.Failed > 0 || ItemModelIds.IsTest(info.Id)) { refused++; Console.WriteLine("  not copied"); continue; }
                string target = Path.Combine(to, info.Kind == ItemModelKind.Ship ? "ships" : info.Kind == ItemModelKind.Prop ? "props" : "", Path.GetFileName(info.Folder));
                Directory.CreateDirectory(Path.Combine(target, "textures"));
                foreach (string f in ItemModelPackage.GameFiles(info)) File.Copy(f, Path.Combine(target, Path.GetRelativePath(info.Folder, f)), true);
                if (info.Fallback > 0) fallbacks[info.Id] = info.Fallback;
                Console.WriteLine("  copied to " + target);
            }
            if (File.Exists(Path.Combine(from, "LICENSE.txt")) && !File.Exists(Path.Combine(to, "LICENSE.txt"))) File.Copy(Path.Combine(from, "LICENSE.txt"), Path.Combine(to, "LICENSE.txt"));
            if (kinds.Count == 0 && File.Exists(Path.Combine(from, "CHANGELOG.md"))) File.Copy(Path.Combine(from, "CHANGELOG.md"), Path.Combine(to, "CHANGELOG.md"), true);
            File.WriteAllText(Path.Combine(to, ItemModelPackage.FallbackFile), ItemModelPackage.WriteFallbacks(fallbacks));
            var bad = ItemModelPackage.Problems(to);
            foreach (string b in bad) Console.WriteLine("FAIL " + b);
            return refused > 0 || bad.Count > 0 ? 1 : 0;
        }

        /// <summary>The largest difference between a 0.70 model and its gm2gltf export read by the client's loader. The export
        /// comes from other code (OpenVCO.Dump), so this proves axes, winding, UVs, joints and weights.</summary>
        static int Compare(string gmPath, string glbPath)
        {
            var gm = GmModel.Load(gmPath);
            var glb = GlbFile.Read(File.ReadAllBytes(glbPath));
            var ours = GlbModels.Convert(glb, glb.Nodes.Where(n => n.InScene && n.Mesh >= 0), Array.Empty<GlbNode>(), i => "t" + i, glb.Json["skins"].Count > 0 ? n => GlbModels.BoneOf(n.Name) : (Func<GlbNode, int>)null);
            static List<(Vector3 P, Vector3 N, Vector2 T, string Bones)> Corners(GmModel m)
            {
                var l = new List<(Vector3, Vector3, Vector2, string)>();
                foreach (var o in m.Objects)
                {
                    var b = m.Buffers[o.BufferIndex];
                    foreach (var (x, y, z) in m.ObjectTriangles(o))
                        foreach (int v in new[] { x, y, z })
                        {
                            string w = "";
                            if (b.IsSkinned)
                            {
                                var s = new SortedDictionary<int, float>();
                                void Put(int bone, float k) { if (k > 0.002f) s[bone] = (s.TryGetValue(bone, out float q) ? q : 0) + k; }
                                Put(b.BoneIndices[v * 4], b.BlendWeights[v]); Put(b.BoneIndices[v * 4 + 1], 1 - b.BlendWeights[v]);
                                w = string.Join(" ", s.Select(p => p.Key + ":" + MathF.Round(p.Value, 2)));
                            }
                            l.Add((b.Positions[v], b.Normals[v], b.UVs[0][v], w));
                        }
                }
                return l;
            }
            var a = Corners(gm); var c = Corners(ours);
            Console.WriteLine($"{Path.GetFileName(gmPath)}: {gm.TriangleCount} triangles, read back {ours.TriangleCount}");
            if (a.Count != c.Count) return 1;
            float dp = 0, dn = 0, dt = 0; int bones = 0, wound = 0;
            for (int i = 0; i < a.Count; i += 3)
            {
                // the corner order may start elsewhere; the turn must be the same as in the file
                var best = Enumerable.Range(0, 3).Select(r => (R: r, D: Enumerable.Range(0, 3).Max(k => Vector3.Distance(a[i + k].P, c[i + (k + r) % 3].P)))).OrderBy(x => x.D).First();
                var back = Enumerable.Range(0, 3).Min(r => Enumerable.Range(0, 3).Max(k => Vector3.Distance(a[i + k].P, c[i + (3 - k + r) % 3].P)));
                if (back < best.D - 1e-5f) { wound++; dp = MathF.Max(dp, back); continue; }
                dp = MathF.Max(dp, best.D);
                for (int k = 0; k < 3; k++) { var p = a[i + k]; var q = c[i + (k + best.R) % 3]; dn = MathF.Max(dn, Vector3.Distance(Vector3.Normalize(p.N), q.N)); dt = MathF.Max(dt, Vector2.Distance(p.T, q.T)); if (p.Bones != q.Bones) bones++; }
            }
            Console.WriteLine($"  largest difference: position {dp * 1000:0.000} mm, normal {dn:0.0000}, uv {dt:0.00000}; {bones} corners with other bones or weights; {wound} triangles wound the other way");
            return dp < 1e-3f && dn < 0.01f && dt < 1e-3f ? 0 : 1;
        }
    }
}

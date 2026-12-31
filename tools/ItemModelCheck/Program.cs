using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
using OpenVCO.Rooms;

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
  ItemModelCheck package <delivery> <ItemModels> [--only weapon,hat,body,prop,ship,carried,<id>...]
      Copies what the game needs (.glb, .png, .json) of every model that passes, or of these kinds and ids only, and writes
      fallbacks.json. LICENSE.txt is copied when the folder has none, CHANGELOG.md with a whole delivery.
      Previews, .blend files and logs are never copied.
  ItemModelCheck textures <ItemModels> [--again] [--all]
      Writes <id>.textures beside every packaged model whose pictures are new or changed: the same pictures in BC7, ready
      for the graphics card. The Unity build stops without them. Prints the pictures that lost most (--all: every one);
      --again writes all of them anew. ""package"" does this too.
  ItemModelCheck roompictures <list.csv> <folder of rooms>...
      Measures how finely the pictures of all rooms are laid out and says which are released at half size.
  ItemModelCheck roomcompare <Rooms> <folder of rooms>...
      Packaged rooms against the delivery: the same but for the pictures the list halves.
  ItemModelCheck slim <ItemModels or Rooms of a finished build>
      Takes the PNGs out, as the Unity build does by itself: the game reads the .textures files. Not for the project.
  ItemModelCheck sail <sail_x.png> <id> <0.70 cloth> <out>
      Puts a delivered sail cloth (with its .json) into <out>/sails/<id>_x and checks it. Cloths are 2990001-2990899.
  ItemModelCheck room <folder> [--out <name.room>] [--items <ItemModels>] [--view <dir>]
      A room of ours (places.json and its .glb files) against PLACES-FORMAT.md: fields, ground, gates, ways in and out.
      A camp (camp.json) is put on its 0.70 map and checked on the ground there; that needs the install (--client).
      --out writes what the server needs to know of it. --items: where our own props are, for the size of ""item"" pieces.
      --view <dir> [--client <voyage>] [--camera ""x z yaw pitch distance;...""] draws it as the game would, without Unity: from its places, from above, by night,
      in every state, and the plan for the map. With 0.70 furniture in them, so for looking at here, never for delivery.
  ItemModelCheck roompackage <folder> <Rooms> [--items <ItemModels>]
      Checks a room and copies what the game needs of it to <Rooms>/<name>, nothing else.
  ItemModelCheck doors <delivery> <out>
      Makes wall props (4990021 ...) of the outside doors in the door/ folders of halls and places; then ""package"" <out>.
  ItemModelCheck testroom <out>
      Writes a plain grey hall and a plain grey dungeon, for tests only.
  ItemModelCheck testcamps <out>
      Writes a plain grey camp for each of three 0.70 maps, for tests only.
  ItemModelCheck hats <folder> [--client <voyage>] [--all]
      Every hat of a delivery (or one hat's folder) on every 0.70 head it can meet: the hair that sticks out of the crown
      before and after the client tucks it in, in cm2 and cm. Needs the 0.70 install. --all prints every head, not only
      the bad ones. Exit code 1 when hair still comes through somewhere.
  ItemModelCheck wrist [--client <voyage>]
      The open edge of the 0.70 hands: places, normals, weights and skin colours of its points. For looking at here.
  ItemModelCheck worn <folder> <out.glb> [--face <id>] [--client <voyage>]
      Clothes as the game puts them on, with the 0.70 head, hands and forearms: for looking at the wrist, the sleeve and the
      neck. Faces 3101001 ... 3102005 (odd) are men, 3101002 ... 3102006 (even) women. The file holds 0.70 meshes: never deliver it.
  ItemModelCheck packaged <ItemModels>
      Fails when a folder made by ""package"" holds anything else: a preview, a .blend, a log, a test model. The Unity
      build stops on the same problems.
  ItemModelCheck leftover <ItemModels or Rooms of a finished build>
      Fails when a picture is still there although its texture pack stands in for it. Packaging runs it on every package.
  ItemModelCheck testmodels <out> [--client <voyage>]
      Writes procedural test models, one of each kind and damaged ones.
  ItemModelCheck compare <file.GM> <file.glb> [--ship]
      Loader test: a gm2gltf export read back against its original.";

        static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var words = new List<string>();
            string client = null, only = null, output = null, items = null, view = null, camera = null;
            bool quiet = false, all = false, again = false;
            int face = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--client" && i + 1 < args.Length) client = args[++i];
                else if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
                else if (args[i] == "--items" && i + 1 < args.Length) items = args[++i];
                else if (args[i] == "--view" && i + 1 < args.Length) view = args[++i];
                else if (args[i] == "--camera" && i + 1 < args.Length) camera = args[++i];
                else if (args[i] == "--only" && i + 1 < args.Length) only = args[++i];
                else if (args[i] == "--face" && i + 1 < args.Length) face = int.Parse(args[++i]);
                else if (args[i] == "--quiet") quiet = true;
                else if (args[i] == "--all") all = true;
                else if (args[i] == "--again") again = true;
                else words.Add(args[i]);
            }
            if (client != null && !IsClient(client)) { Console.Error.WriteLine("no 0.70 install at " + client); return 2; }
            client ??= FindClient();
            switch (words.Count > 0 ? words[0] : "")
            {
                case "check" when words.Count == 2: return Check(words[1], client, quiet);
                case "package" when words.Count == 3: return Package(words[1], words[2], client, only);
                case "textures" when words.Count == 2: return Packs.Run(words[1], again, all);
                case "slim" when words.Count == 2 && ItemModelInfo.Scan(words[1]).Count == 0:
                {
                    Console.WriteLine($"{SharedPictures.Slim(Path.GetFullPath(words[1])) / 1e6:0.0} MB of PNGs taken out");
                    var bad = RoomPackage.Problems(Path.GetFullPath(words[1]));
                    foreach (string b in bad) Console.WriteLine("FAIL " + b);
                    return bad.Count > 0 ? 1 : 0;
                }
                case "slim" when words.Count == 2: Console.WriteLine($"{TexturePack.Slim(Path.GetFullPath(words[1])) / 1e6:0.0} MB of PNGs taken out"); return Packaged(words[1]);
                case "sail" when words.Count == 5: return Sail(words[1], words[2], words[3], words[4]);
                case "room" when words.Count == 2: { int bad = RoomCheck.Run(words[1], output, items, client); return bad == 0 && view != null ? RoomView.Run(words[1], view, client, items, camera) : bad; }
                case "roompackage" when words.Count == 3: return RoomCheck.Package(words[1], words[2], items, client);
                case "roompictures" when words.Count >= 3: return RoomPictures.Measure(words.Skip(2), words[1], client);
                case "roomcompare" when words.Count >= 3: return RoomPictures.Compare(words.Skip(2), words[1], client);
                case "testcamps" when words.Count == 2: CampCheck.WriteTests(words[1]); return 0;
                case "doors" when words.Count == 3: return Doors.Run(words[1], words[2]);
                case "testroom" when words.Count == 2: RoomCheck.WriteTests(words[1]); return 0;
                case "hats" when words.Count == 2: return Hats.Run(words[1], client, all);
                case "wrist": return Wrist.Run(client);
                case "worn" when words.Count == 3: return Worn.Run(words[1], words[2], client, face);
                case "packaged" when words.Count == 2: return Packaged(words[1]);
                case "leftover" when words.Count == 2: return Leftover.Run(Path.GetFullPath(words[1]));
                case "testmodels" when words.Count == 2: TestModels.Write(words[1], client); return 0;
                case "compare" when words.Count >= 3: return Compare(words[1], words[2]);
                default: Console.WriteLine(Usage); return 2;
            }
        }

        /// <summary>A cloth as it is delivered (sail_x.png and sail_x.json) as a model folder: sails/&lt;id&gt;_x.</summary>
        static int Sail(string png, string id, string cloth, string to)
        {
            string name = Path.GetFileNameWithoutExtension(png), slug = name.StartsWith("sail_") ? name.Substring(5) : name;
            var j = JsonValue.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
            string T(string v) => System.Text.Json.JsonSerializer.Serialize(v, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            string dir = Path.Combine(to, "sails", id + "_" + slug.ToLowerInvariant().Replace('_', '-'));
            Directory.CreateDirectory(Path.Combine(dir, "textures"));
            File.Copy(png, Path.Combine(dir, "textures", id + ".png"), true);
            File.WriteAllText(Path.Combine(dir, id + ".json"), $"{{\n \"id\": {id},\n \"kind\": \"sail\",\n \"name\": {T(name)},\n \"title\": {T(j["title"].Text(""))},\n \"licence\": {T(j["licence"].Text(""))},\n \"author\": {T(j["author"].Text(""))},\n \"provenance\": [{T(j["provenance"].Text(""))}],\n \"variants\": 1,\n \"fallback_070_model\": {cloth}\n}}\n");
            return Check(dir, null, false);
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
            var ids = new List<int>();
            foreach (string k in (only ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(k, out int id)) { ids.Add(id); continue; }
                if (!Enum.TryParse(k.Trim(), true, out ItemModelKind kind) || kind == ItemModelKind.None) { Console.Error.WriteLine($"--only: \"{k}\" is not a kind and no id"); return 2; }
                kinds.Add(kind);
            }
            var fallbacks = ItemModelPackage.ReadFallbacks(Path.Combine(to, ItemModelPackage.FallbackFile));
            int refused = 0;
            Directory.CreateDirectory(to);
            foreach (var info in ItemModelInfo.Scan(from))
            {
                if (!string.IsNullOrEmpty(only) && !kinds.Contains(info.Kind) && !ids.Remove(info.Id)) continue;
                var rules = new Rules(client) { Quiet = true };
                rules.Check(info);
                if (rules.Failed > 0 || ItemModelIds.IsTest(info.Id)) { refused++; Console.WriteLine("  not copied"); continue; }
                string target = Path.Combine(to, info.Kind == ItemModelKind.Ship ? "ships" : info.Kind == ItemModelKind.Prop ? "props" : info.Kind == ItemModelKind.Sail ? "sails" : info.Kind == ItemModelKind.Figurehead ? "figureheads" : info.Kind == ItemModelKind.Pack ? "packanimals" : "", info.Name);
                // a model that comes flat has no folder name of its own: it keeps the folder it already has here
                if (Path.GetFileName(info.Folder) != info.Name && Directory.Exists(Path.GetDirectoryName(target)))
                    target = Directory.GetDirectories(Path.GetDirectoryName(target), info.Id + "_*").FirstOrDefault() ?? target;
                Directory.CreateDirectory(Path.Combine(target, "textures"));
                foreach (string f in ItemModelPackage.GameFiles(info)) File.Copy(f, Path.Combine(target, Path.GetRelativePath(info.Folder, f)), true);
                if (Directory.GetFileSystemEntries(Path.Combine(target, "textures")).Length == 0) Directory.Delete(Path.Combine(target, "textures")); // a pack: its picture is a shared one
                OnePicture(ItemModelInfo.Read(target), to);
                if (info.Fallback > 0) fallbacks[info.Id] = info.Fallback;
                Console.WriteLine("  copied to " + target);
            }
            foreach (int id in ids) { refused++; Console.WriteLine($"FAIL {id}: no such model in {from}"); }
            if (File.Exists(Path.Combine(from, "LICENSE.txt")) && !File.Exists(Path.Combine(to, "LICENSE.txt"))) File.Copy(Path.Combine(from, "LICENSE.txt"), Path.Combine(to, "LICENSE.txt"));
            if (string.IsNullOrEmpty(only) && File.Exists(Path.Combine(from, "CHANGELOG.md"))) File.Copy(Path.Combine(from, "CHANGELOG.md"), Path.Combine(to, "CHANGELOG.md"), true);
            File.WriteAllText(Path.Combine(to, ItemModelPackage.FallbackFile), ItemModelPackage.WriteFallbacks(fallbacks));
            if (ItemModelInfo.Scan(to).Count > 0) Packs.Run(to, false, false);
            var bad = ItemModelPackage.Problems(to);
            foreach (string b in bad) Console.WriteLine("FAIL " + b);
            return refused > 0 || bad.Count > 0 ? 1 : 0;
        }

        /// <summary>Takes a packaged model's second copies of its pictures out of the .glb: the picture that also lies in textures/ is named
        /// there, and what a body has besides (hands, bare skin: most bodies have the same) goes to the shared pictures.</summary>
        static void OnePicture(ItemModelInfo info, string root)
        {
            if (!File.Exists(info.Glb)) return;
            var glb = GlbFile.Read(File.ReadAllBytes(info.Glb));
            var own = File.Exists(info.Texture(0)) ? File.ReadAllBytes(info.Texture(0)) : null;
            bool any = false;
            var less = glb.WithoutImages(i =>
            {
                var png = glb.Image(i);
                if (png == null) return null;
                string name = null;
                if (own != null && png.AsSpan().SequenceEqual(own)) name = info.OwnPicture;
                else if (info.Kind == ItemModelKind.Body || info.Kind == ItemModelKind.Pack) // the three packs of a grade have one picture
                {
                    name = SharedPictures.Folder + SharedPictures.Key(png) + ".png";
                    string to = Path.Combine(root, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (!File.Exists(to)) File.WriteAllBytes(to, png);
                    else if (!File.ReadAllBytes(to).AsSpan().SequenceEqual(png)) throw new FormatException(name + " is another picture");
                }
                any |= name != null;
                return name;
            });
            if (any) File.WriteAllBytes(info.Glb, less);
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

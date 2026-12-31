using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>One delivered model against NEW-ITEM-MODELS-PROMPT.md / NEW-SHIP-MODELS-PROMPT.md, a line per rule.
    /// Lengths and sides are measured on the model as the client loads it, in GM space: tip, bow and face at +Z.</summary>
    sealed class Rules
    {
        public int Failed, Warned, Passed, Skipped;
        readonly string _client;
        readonly List<string> _lines = new List<string>();
        public bool Quiet;

        public Rules(string client) => _client = client;

        void Line(string word, string rule, string detail) => _lines.Add($"  {word,-4}  {rule}{(string.IsNullOrEmpty(detail) ? "" : ": " + detail)}");
        bool Must(bool ok, string rule, FormattableString detail = null) { if (ok) { Passed++; } else Failed++; Line(ok ? "pass" : "FAIL", rule, Text(detail)); return ok; }
        void Should(bool ok, string rule, FormattableString detail = null) { if (ok) Passed++; else Warned++; Line(ok ? "pass" : "WARN", rule, Text(detail)); }
        void Skip(string rule, string why) { Skipped++; Line("skip", rule, why); }
        static string Text(FormattableString s) => s == null ? "" : FormattableString.Invariant(s);

        public void Check(ItemModelInfo info)
        {
            int failed = Failed;
            _lines.Clear();
            try { CheckInner(info); }
            catch (Exception e) when (e is FormatException || e is IOException || e is ArgumentException || e is InvalidOperationException || e is IndexOutOfRangeException) { Must(false, "the check could finish", $"{e.Message}"); }
            Console.WriteLine($"{info.Name} ({info.Kind.ToString().ToLowerInvariant()}): {(Failed == failed ? "PASS" : "FAIL")}");
            foreach (string l in _lines) if (!Quiet || !l.StartsWith("  pass")) Console.WriteLine(l);
        }

        void CheckInner(ItemModelInfo info)
        {
            string name = info.Name;
            Must(Regex.IsMatch(name, @"^\d{7}_[a-z0-9]+(-[a-z0-9]+)*$"), "folder name is <id>_<slug>, slug in lower-case ASCII with hyphens");
            string parent = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(info.Folder)));
            if (info.Kind == ItemModelKind.Ship) Must(parent == "ships", "a ship lies in ships/");
            else if (info.Kind == ItemModelKind.Prop) Must(parent == "props", "a prop lies in props/");
            else if (info.Kind == ItemModelKind.Sail) Must(parent == "sails", "a sail cloth lies in sails/");
            else if (info.Kind == ItemModelKind.Figurehead) Must(parent == "figureheads", "a figurehead lies in figureheads/"); // packs and coats come from single folders and go to packanimals/
            if (ItemModelIds.IsTest(info.Id)) Should(false, "the id is not a reserved test id", $"{info.Id} can never be released");
            Json(info);
            if (info.Kind == ItemModelKind.Sail) { Sail(info); return; }
            string blend = Path.ChangeExtension(info.Glb, ".blend");
            Should(File.Exists(blend), ".blend source beside the .glb");
            Should(Directory.Exists(Path.Combine(info.Folder, "preview")) && Directory.GetFiles(Path.Combine(info.Folder, "preview"), "*.png").Length > 0, "preview/ holds screenshots");

            if (!Must(File.Exists(info.Glb), "the .glb is there", $"{Path.GetFileName(info.Glb)}")) return;
            GlbFile glb;
            try { glb = GlbFile.Read(File.ReadAllBytes(info.Glb)); }
            catch (FormatException e) { Must(false, "the .glb can be read", $"{e.Message}"); return; }
            Must(true, "the .glb can be read");
            Must(glb.Generator.IndexOf(ItemModelPackage.DumpGenerator, StringComparison.OrdinalIgnoreCase) < 0, "original: not an OpenVCO.Dump export of a 0.70 model", $"generator \"{glb.Generator}\"");
            ItemModel model;
            try { model = ItemModel.Load(info); }
            catch (FormatException e) { Must(false, "the client can load it", $"{e.Message}"); return; }
            Must(true, "the client can load it");
            if (info.Kind != ItemModelKind.Ship)
            {
                if (model.Rig == null) Must(glb.Json["animations"].Count == 0, "no animation tracks");
                Should(glb.Nodes.Any(n => n.Mesh >= 0 && (n.Name == info.Id.ToString(CultureInfo.InvariantCulture) || GlbFile.CleanName(glb.Json["meshes"][n.Mesh]["name"].Text("")) == info.Id.ToString(CultureInfo.InvariantCulture))), "the mesh is named after the id");
            }
            for (int i = 0; i < glb.Json["materials"].Count; i++)
            {
                var m = glb.Json["materials"][i];
                Should(!m["normalTexture"].Exists && !m["occlusionTexture"].Exists && !m["emissiveTexture"].Exists && !m["pbrMetallicRoughness"]["metallicRoughnessTexture"].Exists, $"material {GlbModels.MaterialName(glb, i)}: base colour only", $"the client ignores the other maps");
            }
            var used = glb.Nodes.Where(n => n.InScene && n.Mesh >= 0).SelectMany(n => glb.Json["meshes"][n.Mesh]["primitives"].Items()).ToList();
            Must(used.All(p => p["attributes"]["TEXCOORD_0"].Exists), "every mesh has UVs");
            Should(used.All(p => p["attributes"]["NORMAL"].Exists), "every mesh has normals", $"missing ones are made up from the faces");
            NotACopy(info, model);
            int twins = model.Models().Where(g => g != model.Sails).Sum(Twins);
            Must(twins == 0, "no reversed faces on the same spot in a doubleSided material", $"{twins} triangles would flicker with their own back: leave doubleSided off, or drop the second face");

            int tris = model.Models().Where(g => g != model.Oars).Sum(g => g.TriangleCount);
            if (info.Kind == ItemModelKind.Ship) tris = model.Main.TriangleCount + model.Masts.Sum(m => m.Model.TriangleCount + m.Yards.Sum(y => y.Model.TriangleCount));
            string count = info.Kind == ItemModelKind.Pack ? "triangles" : "tris";
            if (info.JsonError == null) Must(info.Json[count].Int(-1) == tris, $"\"{count}\" in the .json is the triangle count", $"{info.Json[count].Int(-1)} written, {tris} in the .glb");
            switch (info.Kind)
            {
                case ItemModelKind.Weapon: Weapon(info, model, tris); break;
                case ItemModelKind.Hat: Hat(info, model, tris); break;
                case ItemModelKind.Body: Body(info, glb, model, tris); break;
                case ItemModelKind.Carried: Carried(info, model, tris); break;
                case ItemModelKind.Ship: Ship(info, model, tris); break;
                case ItemModelKind.Figurehead: Figurehead(info, model, tris); break;
                case ItemModelKind.Pack: if (model.Rig != null) Animal(info, glb, model, tris); else Pack(info, glb, tris); break;
                default: Prop(info, model, tris); break;
            }
        }

        /// <summary>Triangles of two-sided materials that lie on another one with the winding reversed.</summary>
        static int Twins(GmModel gm)
        {
            int found = 0;
            foreach (var o in gm.Objects.Where(o => !GlbModels.OneSided(gm.Materials[o.MaterialIndex])))
            {
                var pos = gm.Buffers[o.BufferIndex].Positions;
                var seen = new HashSet<(Vector3, Vector3, Vector3)>();
                (Vector3, Vector3, Vector3) Turned(Vector3 a, Vector3 b, Vector3 c)
                {
                    static bool Less(Vector3 p, Vector3 q) => p.X != q.X ? p.X < q.X : p.Y != q.Y ? p.Y < q.Y : p.Z < q.Z;
                    return Less(a, b) && Less(a, c) ? (a, b, c) : Less(b, a) && Less(b, c) ? (b, c, a) : (c, a, b);
                }
                static Vector3 Round(Vector3 p) => new(MathF.Round(p.X, 4) + 0f, MathF.Round(p.Y, 4) + 0f, MathF.Round(p.Z, 4) + 0f);
                for (int t = o.FirstTriangle; t < o.FirstTriangle + o.TriangleCount; t++)
                {
                    Vector3 a = Round(pos[gm.Indices[t * 3]]), b = Round(pos[gm.Indices[t * 3 + 1]]), c = Round(pos[gm.Indices[t * 3 + 2]]);
                    if (seen.Contains(Turned(a, c, b))) found++;
                    seen.Add(Turned(a, b, c));
                }
            }
            return found;
        }

        // ---- .json, licence, textures -----------------------------------------------------------------------------

        void Json(ItemModelInfo info)
        {
            if (!Must(info.JsonError == null, "the .json is there and valid", info.JsonError == null ? null : (FormattableString)$"{info.JsonError}")) return;
            var j = info.Json;
            Must(j["id"].Int() == info.Id, "\"id\" matches the folder", $"{j["id"].Int()}");
            string kind = info.Kind.ToString().ToLowerInvariant();
            if ((info.Kind != ItemModelKind.Ship && info.Kind != ItemModelKind.Pack) || j["kind"].Exists) Must(j["kind"].Text("") == kind, $"\"kind\" is \"{kind}\" for this id range", $"\"{j["kind"].Text("")}\"");
            Must(Array.IndexOf(ItemModelPackage.Licences, j["licence"].Text("")) >= 0, "\"licence\" is GPL-3.0, CC-BY-SA-4.0, CC-BY-4.0 or CC0-1.0", $"\"{j["licence"].Text("")}\"");
            Must(!string.IsNullOrWhiteSpace(j["author"].Text()) && j["author"].Text() != "...", "\"author\" is filled in");
            if (info.Kind == ItemModelKind.Pack && !j["provenance"].IsArray) Must(!string.IsNullOrWhiteSpace(j["provenance"].Text()), "\"provenance\" is filled in");
            else Must(j["provenance"].IsArray && j["provenance"].Count > 0 && j["provenance"].Items().All(p => !string.IsNullOrWhiteSpace(p.Text()) && !p.Text().Contains("<")), "\"provenance\" lists the references and tools");
            if (info.Kind == ItemModelKind.Pack && OwnRig.Is(info)) {
                if (OwnRig.Follows(info.Id)) Must(info.Fallback == 0, "an animal of our own names no \"fallback_070_model\"", $"{info.Fallback}");
                else Must(info.Fallback > 0 && !ItemModelIds.IsOurs(info.Fallback), "\"fallback_070_model\" names the 0.70 animal that stands in when the file is missing", $"{info.Fallback}");
            }
            else if (info.Kind == ItemModelKind.Pack) Must(info.Fallback == 0 && j["body"].Int() > 0, "\"body\" names the 0.70 body it is made for, without a \"fallback_070_model\"", $"{j["body"].Int()}");
            else if (info.Kind == ItemModelKind.Carried) Must(info.Fallback == 0, "\"fallback_070_model\" is null: without the file nothing is carried", $"{info.Fallback}");
            else if (info.Kind == ItemModelKind.Figurehead) Must(info.Fallback == 0, "\"fallback_070_model\" is null: the ship shows the figurehead fitted to it instead", $"{info.Fallback}");
            else if (info.IsSheath) Must(info.Fallback == 0, "\"fallback_070_model\" is left out: without the file no sheath is shown", $"{info.Fallback}");
            else Must(info.Fallback > 0 && !ItemModelIds.IsOurs(info.Fallback), "\"fallback_070_model\" names a 0.70 model", $"{info.Fallback}");
            if (_client != null && info.Fallback > 0) Must(FallbackIni(info) != null, "the fallback model exists in the 0.70 install", $"{info.Fallback}");
            if (_client != null && FallbackIni(info) is { } ini)
            {
                if (info.Kind == ItemModelKind.Prop) Must(!Regex.IsMatch(File.ReadAllText(ini), @"^\s*MODELTYPE\s*=\s*9\b", RegexOptions.Multiline | RegexOptions.IgnoreCase), "the fallback is drawn as an object (MODELTYPE 9 is not)", $"{info.Fallback}");
                if (info.Kind == ItemModelKind.Weapon) Should(ini.Replace('\\', '/').Contains("weapon/0/"), "the fallback is in ini/objects/weapon/0 (the plain weapons)", $"{info.Fallback}");
            }
        }

        string FallbackIni(ItemModelInfo info)
        {
            if (info.Kind == ItemModelKind.Sail) return new[] { Path.Combine(_client, $"resource/TEXTURES/object/sails/{info.Fallback}.tga.tx") }.FirstOrDefault(File.Exists);
            string ini = Path.Combine(_client, "resource/ini/objects");
            var at = info.Kind == ItemModelKind.Weapon ? new[] { "weapon/0/", "weapon/1/" } : info.Kind == ItemModelKind.Hat ? new[] { "hat/" } : new[] { "" };
            return at.Select(a => Path.Combine(ini, a + info.Fallback + ".ini")).FirstOrDefault(File.Exists);
        }

        /// <summary>A mesh traced from the fallback model shares its vertices.</summary>
        void NotACopy(ItemModelInfo info, ItemModel model)
        {
            const string rule = "original: vertices do not lie on the 0.70 fallback model's";
            string ini = _client != null && info.JsonError == null && info.Fallback > 0 ? FallbackIni(info) : null;
            if (ini == null) { Skip(rule, _client == null ? "no 0.70 install (--client)" : "no fallback model to compare with"); return; }
            var match = Regex.Match(File.ReadAllText(ini), @"^\s*MODEL\s*=\s*(object[^\r\n;]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            var all = Regex.Matches(File.ReadAllText(ini), @"^\s*MODEL\s*=\s*(object[^\r\n;]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value.Trim()).Where(m => !m.Contains("4999999")).ToList();
            string gmPath = all.Select(m => Path.Combine(_client, "resource/MODELS", m.Replace('\\', '/') + ".GM")).FirstOrDefault(File.Exists);
            if (gmPath == null) { Skip(rule, "the fallback has no model file"); return; }
            var theirs = new HashSet<(int, int, int)>();
            static (int, int, int) Cell(Vector3 p) => ((int)MathF.Round(p.X * 2000), (int)MathF.Round(p.Y * 2000), (int)MathF.Round(p.Z * 2000));
            foreach (var b in GmModel.Load(gmPath).Buffers) foreach (var p in b.Positions) theirs.Add(Cell(p));
            var ours = model.Main.Buffers.SelectMany(b => b.Positions).Select(Cell).Distinct().ToList();
            int same = ours.Count(theirs.Contains);
            Must(same < ours.Count * 0.15f, rule, $"{same} of {ours.Count} within 0.5 mm of {info.Fallback}");
        }

        void Textures(ItemModelInfo info, ItemModel m, int longSide, int shortSide, int warnSide, int minVariants, bool failVariants, int extraSide = 0)
        {
            if (RareArticles.Of(info.Id) is { } rare) { longSide = shortSide = warnSide = rare.Texture; minVariants = rare.Colours; }
            foreach (var p in m.Images)
            {
                int hi = Math.Max(p.Value.Width, p.Value.Height), lo = Math.Min(p.Value.Width, p.Value.Height);
                string t = p.Key == m.DyedTexture ? "texture" : "extra texture";
                int most = p.Key == m.DyedTexture || extraSide == 0 ? longSide : extraSide, least = Math.Min(shortSide, most);
                Must(hi <= most && lo <= least, $"{t} at most {most}x{least}", $"{p.Value.Width}x{p.Value.Height}");
                if (p.Key == m.DyedTexture && hi > warnSide) Should(false, $"{t} within the usual {warnSide}x{warnSide}", $"{p.Value.Width}x{p.Value.Height}");
                Should((hi & (hi - 1)) == 0 && (lo & (lo - 1)) == 0, $"{t} sizes are powers of two", $"{p.Value.Width}x{p.Value.Height}");
            }
            var main = m.Images[m.DyedTexture];
            if (info.JsonError == null && info.Json["texture"].Exists) Must(info.Json["texture"][0].Int() == main.Width && info.Json["texture"][1].Int() == main.Height, "\"texture\" in the .json is the size of the main texture", $"{main.Width}x{main.Height}");
            int variants = 0;
            for (int d = 0; d <= 9; d++)
            {
                if (!File.Exists(info.Texture(d))) break;
                variants++;
                PngImage img;
                try { img = PngImage.Decode(File.ReadAllBytes(info.Texture(d)), false); }
                catch (FormatException e) { Must(false, $"textures/{Path.GetFileName(info.Texture(d))} can be read", $"{e.Message}"); continue; }
                // a further colour may be smaller by a half or a quarter each way: the garb of a whole city in the grain of the 0.70 clothes, not of the large original
                bool Fits(int size, int whole) => size == whole || d > 0 && size >= 256 && (size * 2 == whole || size * 4 == whole);
                Must(Fits(img.Width, main.Width) && Fits(img.Height, main.Height) && img.Width * main.Height == img.Height * main.Width, $"textures/{Path.GetFileName(info.Texture(d))} has the size of the embedded one", $"{img.Width}x{img.Height}");
                if (d == 0) Should(img.Levels[0].AsSpan().SequenceEqual(main.Levels[0]), "the embedded texture is textures/<id>.png");
            }
            string rule = $"textures/ holds {minVariants} colour{(minVariants == 1 ? "" : "s")} or more (<id>.png, <id>_c1.png ...)";
            if (failVariants) Must(variants >= minVariants, rule, $"{variants}"); else Should(variants >= minVariants, rule, $"{variants}");
            if (info.JsonError == null && info.Json["variants"].Exists) Must(info.Json["variants"].Int() == variants, "\"variants\" in the .json is the number of colours", $"{info.Json["variants"].Int()} written, {variants} files");
        }

        /// <summary>Single models that may have more triangles than their kind, each on the owner's word. The limit of the kind stays.</summary>
        static readonly Dictionary<int, (int Max, string Why)> MoreTriangles = new Dictionary<int, (int, string)>
        {
            [3490055] = (6000, "owner wants more detail on the company coats"),
            [3490056] = (6000, "owner wants more detail on the company coats"),
            [3490009] = (2100, "repaired treasure fleet armour"),
            [3490010] = (2100, "repaired treasure fleet armour"),
        };

        void Triangles(int id, int tris, int lo, int hi, int max)
        {
            if (MoreTriangles.TryGetValue(id, out var more) && tris > max)
            {
                Must(tris <= more.Max, $"at most {more.Max} triangles (exception for {id}: {more.Why})", $"{tris}");
                return;
            }
            var rare = RareArticles.Of(id);
            if (rare != null) (lo, hi, max) = (rare.Lo, rare.Hi, rare.Max);
            Must(tris <= max, $"at most {max} triangles{(rare == null ? "" : $" ({rare.Name})")}", $"{tris}");
            Should(tris >= lo && tris <= hi, $"within the budget of {lo}-{hi} triangles", $"{tris}");
        }

        static List<Vector3> Points(GmModel m) => m.Buffers.SelectMany(b => b.Positions).ToList();
        static (Vector3 Lo, Vector3 Hi) Box(IEnumerable<Vector3> p) => p.Aggregate((new Vector3(float.MaxValue), new Vector3(float.MinValue)), (b, v) => (Vector3.Min(b.Item1, v), Vector3.Max(b.Item2, v)));
        static GmLabel Label(GmModel m, string name) => m.Labels.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        // ---- pack animals -----------------------------------------------------------------------------------------

        /// <summary>A pack or a coat of a pack animal: rigid parts, each on the bone its node is named after (docs/item-models.md).</summary>
        void Pack(ItemModelInfo info, GlbFile glb, int tris)
        {
            var parts = glb.Nodes.Where(n => n.InScene && n.Mesh >= 0).ToList();
            Must(parts.Count > 0 && parts.All(n => Regex.IsMatch(n.Name, @"^(bone_\d+|back|chest)$")), "every part is on a node named bone_<number>, or back or chest for an animal of our own", $"{string.Join(", ", parts.Select(n => n.Name))}");
            Must(tris <= 1500, "at most 1500 triangles", $"{tris}");
        }

        /// <summary>An animal with its own skeleton and clips in one file (ItemModels/OwnRig).</summary>
        void Animal(ItemModelInfo info, GlbFile glb, ItemModel m, int tris)
        {
            var rig = m.Rig;
            Must(tris <= 6000, "at most 6000 triangles", $"{tris}");
            bool follows = OwnRig.Follows(info.Id);
            string joints = string.Join(", ", rig.Joints);
            if (follows || info.Json["packs"].Exists) Must(rig.Bone("back") > 0 && rig.Bone("chest") > 0, "joints named back and chest carry the packs", $"{joints}");
            else Must(rig.Bone("chest") > 0 && rig.Bone("head") > 0, "joints named chest (where a hit is shown) and head", $"{joints}");
            if (info.Json["packs"].Exists) Must(PackSet.IsSet(info.Json["packs"].Int()), "\"packs\" names a set of packs: 4998100, 4998200 ... 4998800", $"{info.Json["packs"].Int()}");
            if (!follows)
            {
                Should(m.Main.Objects.Length <= 2, "one or two materials", $"{m.Main.Objects.Length}");
                foreach (var p in m.Images) Must(Math.Max(p.Value.Width, p.Value.Height) <= 1024, "texture at most 1024x1024", $"{p.Value.Width}x{p.Value.Height}");
            }
            float lost = OwnRig.Lost(glb);
            Must(lost < 0.005f, "the clips only turn joints and move the root (no scale, no stretched bones)", $"{lost * 100:0.0} cm are lost");
            var pts = Points(m.Main);
            var (lo, hi) = Box(pts);
            Must(Math.Abs(lo.Y) < 0.03f, "the hooves stand at height 0", $"lowest point {lo.Y * 100:0.0} cm");
            Must(Math.Abs(hi.Z + lo.Z) < 0.42f * (hi.Z - lo.Z), "the origin lies under the middle of the body (a camel's neck reaches far ahead of it)", $"{lo.Z:0.00} to {hi.Z:0.00} m");
            float Seconds(AnimationClip c) => (c.EndFrame - c.StartFrame) / rig.Skeleton.Animation.FramesPerSecond;
            float Top(float frame) => rig.Skeleton.Evaluate(frame).Max(j => j.Translation.Y);
            if (rig.Clips.Find("attack0_1") is { } blow) // it fights
            {
                foreach (string clip in new[] { "run", "wound", "death" }) Must(rig.Clips.Find(OwnRig.GameName(clip)) != null, $"{clip}: one that fights has it");
                foreach (var c in new[] { blow, rig.Clips.Find("attack0_2") }) if (c != null) Must(Seconds(c) is >= 0.6f and <= 1.9f, $"{c.Name}: a blow is over before the next (0.6 to 1.9 s)", $"{Seconds(c):0.00} s");
                foreach (string name in new[] { "attack", "attack_2" })
                    if (rig.Clips.Find(OwnRig.GameName(name)) is { } c && info.Json["clips"][name]["hit"].Float(OwnRig.UsualHit) is var hit)
                        Must(hit > 0f && hit <= 0.8f && hit < Seconds(c), $"{name}: \"hit\" lies within the clip, at most 0.8 s after its start", $"{hit:0.00} s");
                if (rig.Clips.Find("wound0") is { } wound) Should(Seconds(wound) <= 0.8f, "wound: at most 0.8 s", $"{Seconds(wound):0.00} s");
            }
            string[] rest = { "lie", "lie_down", "get_up" };
            if (rest.Skip(1).Any(r => rig.Clips.Find(OwnRig.GameName(r)) != null) && Must(rest.All(r => rig.Clips.Find(OwnRig.GameName(r)) != null), "lie, lie_down and get_up come together"))
            {
                float Apart(float a, float b) { var x = rig.Skeleton.Evaluate(a); var y = rig.Skeleton.Evaluate(b); return x.Select((j, i) => Vector3.Distance(j.Translation, y[i].Translation)).Max(); }
                AnimationClip stand = rig.Clips.Find("standing0"), lie = rig.Clips.Find("sitting0"), down = rig.Clips.Find("sitdown0"), up = rig.Clips.Find("standup0");
                float worst = Math.Max(Math.Max(Apart(down.StartFrame, stand.StartFrame), Apart(down.EndFrame, lie.StartFrame)), Math.Max(Apart(up.StartFrame, lie.StartFrame), Apart(up.EndFrame, stand.StartFrame)));
                Must(worst < 0.02f, "lie_down and get_up begin and end in the first key of stand and lie", $"{worst * 100:0.0} cm apart");
            }
            if (rig.Clips.Find("die0") is { } fall) Must(Top(fall.EndFrame) < 0.75f * Top(rig.Clips.Find("standing0").StartFrame), "death: it lies on the last key, which is held", $"highest joint {Top(fall.EndFrame):0.00} m");
            foreach (string clip in glb.Json["animations"].Items().Select(a => GlbFile.CleanName(a["name"].Text("")).ToLowerInvariant()).Where(n => OwnRig.IsLoop(n)))
            {
                var c = rig.Clips.Find(OwnRig.GameName(clip));
                var first = rig.Skeleton.Evaluate(c.StartFrame); var last = rig.Skeleton.Evaluate(c.EndFrame);
                float seam = 0f;
                for (int b = 0; b < first.Length; b++) seam = Math.Max(seam, Vector3.Distance(first[b].Translation, last[b].Translation));
                Must(seam < 0.01f, $"{clip}: the last key is the first again", $"{seam * 100:0.0} cm apart");
                if (clip != "stand" && clip != "lie") Must(rig.Speeds.ContainsKey(c.Name), $"{clip}: \"clips\" gives its \"speed\" in m/s");
            }
        }

        // ---- carried ----------------------------------------------------------------------------------------------

        /// <summary>A thing an NPC holds for looks (a parasol): the frame of a one-hand blade, nothing of a weapon.</summary>
        void Carried(ItemModelInfo info, ItemModel m, int tris)
        {
            var j = info.Json;
            Must(m.Main.Objects.Length == 1, "one material", $"{m.Main.Objects.Length}");
            Textures(info, m, 512, 512, 256, 3, true);
            Must(ItemModelIds.Model(info.Id, out _) == info.Id, "the id is a model id (4995001-4995899), not a colour of one", $"{info.Id}");
            Triangles(info.Id, tris, 200, 500, 700);
            Must(j["slot"].Text("") == "RightHand", "\"slot\" is RightHand", $"\"{j["slot"].Text("")}\"");
            Must(j["edge"].Text("") == "none", "\"edge\" is none", $"\"{j["edge"].Text("")}\"");
            Must(j["stance"].Int() == 0, "no \"stance\"", $"{j["stance"].Int()}");
            Must(m.Main.Labels.All(l => !l.Name.StartsWith("blade", StringComparison.OrdinalIgnoreCase) && !l.Name.StartsWith("s_attack", StringComparison.OrdinalIgnoreCase)), "no blade or attack empties");
            var pts = Points(m.Main);
            var (lo, hi) = Box(pts);
            float length = hi.Z - lo.Z, across = MathF.Max(hi.X - lo.X, hi.Y - lo.Y);
            Must(length >= 0.85f && length <= 1.1f, "0.90-1.05 m long", $"{length:0.00} m along Z, {across:0.00} m across");
            Must(across >= 0.8f && across <= 1.2f, "the canopy is 0.85-1.05 m across (1.15 m for the broad one)", $"{across:0.00} m");
            Must(hi.Z > -lo.Z, "the shaft runs along -Z of the .glb", $"z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
            Must(-lo.Z >= 0.06f && -lo.Z <= 0.15f, "8-12 cm of handle behind the fist", $"{-lo.Z * 100:0} cm");
            var grip = pts.Where(p => MathF.Abs(p.Z) < 0.12f).ToList();
            var (glo, ghi) = grip.Count > 0 ? Box(grip) : (new Vector3(9), new Vector3(9));
            Must(grip.Count > 0 && glo.X < 0 && ghi.X > 0 && glo.Y < 0 && ghi.Y > 0 && MathF.Max(ghi.X - glo.X, ghi.Y - glo.Y) <= 0.06f, "a handle that fits the fist passes through the origin", $"{(ghi.X - glo.X) * 100:0.0} x {(ghi.Y - glo.Y) * 100:0.0} cm thick");
            Must(MathF.Abs(lo.X + hi.X) <= 0.06f && MathF.Abs(lo.Y + hi.Y) <= 0.06f, "the canopy is centred on the shaft", $"{(lo.X + hi.X) * 50:0.0}, {(lo.Y + hi.Y) * 50:0.0} cm off");
            // seen from below: the canopy needs faces that look at the grip
            float up = 0, down = 0;
            foreach (var o in m.Main.Objects)
            {
                var pos = m.Main.Buffers[o.BufferIndex].Positions; var nor = m.Main.Buffers[o.BufferIndex].Normals;
                bool one = GlbModels.OneSided(m.Main.Materials[o.MaterialIndex]);
                foreach (var (a, b, c) in m.Main.ObjectTriangles(o))
                {
                    if ((pos[a].Z + pos[b].Z + pos[c].Z) / 3 < hi.Z * 0.5f) continue;
                    float area = MathF.Abs(Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).Z) / 2;
                    if (!one) { up += area; down += area; }
                    else if (nor[a].Z + nor[b].Z + nor[c].Z > 0) up += area; else down += area;
                }
            }
            Must(up > 0 && down >= up * 0.6f, "the canopy has an underside (inner faces, or doubleSided)", $"{down:0.00} m2 looking down, {up:0.00} m2 up");
        }

        // ---- weapon -----------------------------------------------------------------------------------------------

        void Weapon(ItemModelInfo info, ItemModel m, int tris)
        {
            var j = info.Json;
            Must(m.Main.Objects.Length == 1, "one material", $"{m.Main.Objects.Length}");
            if (info.IsSheath) { SheathAtTheBelt(info, m, tris); return; }
            Textures(info, m, 512, 512, 256, 1, true);
            if (j["slot"].Text("") == "LeftHand" && j["offHand"].Text("") == "s_weapon2" && j["stance"].Int() != 5) { OffHandBlade(info, m, tris); return; }
            int stance = j["stance"].Int();
            bool blade = stance == 2 || stance == 4 || stance == 9 || stance == 10 || stance == 11, axe = stance == 1 || stance == 8, longGun = stance == 6 || (stance == 5 && j["longGun"].Bool()), tool = stance == 3;
            Must(blade || axe || tool || stance == 5 || stance == 6, "\"stance\" is one of 1-6, 8-11", $"{stance}");
            if (axe || longGun) Triangles(info.Id, tris, 250, 600, 1100); else Triangles(info.Id, tris, 150, 900, 1100);
            var pts = Points(m.Main);
            var (lo, hi) = Box(pts);
            string hand = j["hand"].Text(""), want = axe || stance == 6 || tool ? "s_weapon2" : "s_weapon";
            Must(hand == want, $"\"hand\" is {want} for stance {stance}", $"\"{hand}\"");
            var grip = pts.Where(p => MathF.Abs(p.Z) < 0.06f).ToList();
            if (stance == 5)
            {
                Must(hi.X - lo.X >= 0.2f && hi.X > -lo.X, "the barrel runs along +X", $"x {lo.X:0.00}..{hi.X:0.00} m");
                float length = MathF.Max(hi.X - lo.X, hi.Z - lo.Z);
                Must(length >= 0.3f && length <= 0.78f, "a pistol is 0.30-0.78 m long", $"{length:0.00} m");
                Should(MathF.Max(-lo.Y, hi.Y) <= 0.06f, "it lies flat (Y within about 0.03 m)", $"y {lo.Y:0.000}..{hi.Y:0.000}");
                Must(lo.X < 0.05f && lo.Z < 0.05f && hi.Z > -0.05f, "the grip is at the origin");
            }
            else if (stance == 6)
            {
                Must(hi.Z - lo.Z >= 1.19f && hi.Z - lo.Z <= 1.5f, "a long gun is 1.19-1.50 m along Z", $"{hi.Z - lo.Z:0.00} m");
                Must(lo.Z < -0.35f && hi.Z > 0.35f, "the left-hand hold under the fore-end is at the origin", $"z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
                Must(hi.X > -lo.X + 0.02f, "the stock is on +X", $"x {lo.X:0.000}..{hi.X:0.000} m");
            }
            else
            {
                float tip = hi.Z, back = -lo.Z;
                if (Must(tip > back, axe || tool ? "the haft runs along -Z of the .glb" : "the blade runs along -Z of the .glb", $"z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF"))
                {
                    if (blade) { Must(tip >= 0.6f && tip <= 1.5f, "the tip is 0.6-1.5 m from the grip", $"{tip:0.00} m"); Should(back >= 0.03f && back <= 0.35f, "the pommel is 5-10 cm behind the grip", $"{back * 100:0} cm"); }
                    else Should(tip >= 0.5f && tip <= 2.2f, "the haft reaches 1.1-1.35 m", $"{tip:0.00} m");
                    if (axe) Should(back >= 0.25f && back <= 0.6f, "0.3-0.5 m of haft continues behind the grip", $"{back:0.00} m");
                }
                var (glo, ghi) = grip.Count > 0 ? Box(grip) : (new Vector3(9), new Vector3(9));
                var mid = (glo + ghi) / 2;
                Must(grip.Count > 0 && glo.X < 0.01f && ghi.X > -0.01f && glo.Y < 0.01f && ghi.Y > -0.01f, "the grip passes through the origin", grip.Count > 0 ? (FormattableString)$"middle {mid.X * 100:0.0}, {mid.Y * 100:0.0} cm off" : $"nothing within 6 cm of it");
                if (blade)
                {
                    int side = BladeEdge.Side(m.Main);
                    string edge = j["edge"].Text("");
                    if (edge == "none") Must(side == 0, "\"edge\": \"none\": the client sees no edge side", $"it sees {(side > 0 ? "+X" : "-X")}");
                    else Must(edge == "+X" && side > 0, "the cutting edge is on +X, by the client's own test", $"\"{edge}\" declared, {(side > 0 ? "+X" : side < 0 ? "-X" : "no side")} found");
                    Must(hi.X - lo.X > hi.Y - lo.Y, "it lies flat in X/Z", $"{hi.X - lo.X:0.00} x {hi.Y - lo.Y:0.00} m");
                }
                else Must(hi.X > -lo.X + 0.02f || MathF.Abs(hi.X + lo.X) <= 0.02f, "the head is on +X (or the axe is symmetric)", $"x {lo.X:0.00}..{hi.X:0.00} m");
            }
            var b = Label(m.Main, "blade1_b"); var e = Label(m.Main, "blade1_e");
            Must(b != null && e != null, "empties blade1_b and blade1_e");
            Must(Label(m.Main, "s_attack1") != null, "empty s_attack1");
            foreach (var l in new[] { b, e, Label(m.Main, "s_attack1") })
                if (l != null) Must(Near(l.Position, lo, hi, 0.1f), $"{l.Name} lies on the weapon", $"{l.Position.X:0.00}, {l.Position.Y:0.00}, {-l.Position.Z:0.00} in glTF");
        }

        /// <summary>A short blade for the off hand (dagger, main-gauche, hanger, short sabre): shorter than a one-hand blade, and its
        /// guard may be a shell or a bow, so edge and flatness count only beyond it.</summary>
        void OffHandBlade(ItemModelInfo info, ItemModel m, int tris)
        {
            var j = info.Json;
            int stance = j["stance"].Int();
            Must(stance == 2 || stance == 4, "\"stance\" is 4 (sword) or 2 (falchion)", $"{stance}");
            Must(j["move"].Text("") is "cut" or "thrust", "\"move\" is cut or thrust", $"\"{j["move"].Text("")}\"");
            Triangles(info.Id, tris, 150, 900, 1100);
            var pts = Points(m.Main);
            var (lo, hi) = Box(pts);
            float tip = hi.Z, back = -lo.Z;
            Must(tip >= 0.30f && tip <= 0.75f, "the tip is 0.30-0.75 m from the grip along -Z of the .glb", $"{tip:0.00} m");
            Must(back >= 0.05f && back <= 0.20f, "the pommel is 5-20 cm behind the grip", $"{back * 100:0} cm");
            var grip = pts.Where(p => MathF.Abs(p.Z) < 0.06f).ToList();
            var (glo, ghi) = grip.Count > 0 ? Box(grip) : (new Vector3(9), new Vector3(9));
            Must(grip.Count > 0 && glo.X < 0.01f && ghi.X > -0.01f && glo.Y < 0.01f && ghi.Y > -0.01f, "the grip passes through the origin");
            const float beyond = 0.14f;
            Must(MathF.Max(hi.X - lo.X, hi.Y - lo.Y) <= 0.32f, "the guard is at most 0.32 m across", $"{MathF.Max(hi.X - lo.X, hi.Y - lo.Y):0.00} m");
            var blade = pts.Where(p => p.Z > beyond).ToList();
            if (Must(blade.Count > 0, "there is a blade beyond the guard"))
            {
                var (blo, bhi) = Box(blade);
                Must(bhi.X - blo.X > bhi.Y - blo.Y, "the blade lies flat in X/Z beyond the guard", $"{bhi.X - blo.X:0.000} x {bhi.Y - blo.Y:0.000} m");
                Must(bhi.X - blo.X <= 0.12f, "the guard ends within 14 cm of the grip", $"{bhi.X - blo.X:0.00} m wide beyond it");
            }
            Must(j["edge"].Text("") is "+X" or "none", "\"edge\" is +X or none", $"\"{j["edge"].Text("")}\"");
            float turn = j["beltTurn"].Float();
            Must((!j["beltTurn"].Exists || j["beltTurn"].IsNumber) && turn >= -180f && turn <= 180f, "\"beltTurn\" is -180 to 180 degrees", $"{turn}");
            int sheath = j["sheath"].Int();
            Must(sheath == 0 || ItemModelIds.Kind(sheath) == ItemModelKind.Weapon, "\"sheath\" is one of our weapon ids", $"{sheath}");
            foreach (string name in new[] { "blade1_b", "blade1_e", "s_attack1" })
            {
                var l = Label(m.Main, name);
                Must(l != null, "empty " + name);
                if (l != null) Must(Near(l.Position, lo, hi, 0.1f), $"{name} lies on the weapon", $"{l.Position.X:0.00}, {l.Position.Y:0.00}, {-l.Position.Z:0.00} in glTF");
            }
        }

        /// <summary>The empty sheath of an off-hand blade: same origin and axes as the blade in it, hung on the belt by the client.</summary>
        void SheathAtTheBelt(ItemModelInfo info, ItemModel m, int tris)
        {
            var j = info.Json;
            Textures(info, m, 512, 512, 256, 1, true);
            Triangles(info.Id, tris, 60, 400, 700);
            var (lo, hi) = Box(Points(m.Main));
            Must(hi.Z - lo.Z >= 0.30f && hi.Z - lo.Z <= 0.75f, "the sheath is 0.30-0.75 m long along Z", $"{hi.Z - lo.Z:0.00} m");
            Must(hi.Z > MathF.Abs(lo.Z), "it runs along -Z of the .glb, as its blade", $"z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
            Must(ItemModelIds.Kind(j["pair"].Int()) == ItemModelKind.Weapon, "\"pair\" names its blade", $"{j["pair"].Int()}");
            Must(j["stance"].Int() == 0, "no \"stance\"", $"{j["stance"].Int()}");
            Must(Label(m.Main, "attach") != null && Label(m.Main, "belt") != null, "empties attach and belt");
        }

        static bool Near(Vector3 p, Vector3 lo, Vector3 hi, float by) => p.X > lo.X - by && p.Y > lo.Y - by && p.Z > lo.Z - by && p.X < hi.X + by && p.Y < hi.Y + by && p.Z < hi.Z + by;

        // ---- hat --------------------------------------------------------------------------------------------------

        /// <summary>The companies' hats for their finer outfits, sets 4 to 6, and those of the expeditions (from 4950030, in one colour): the men's cuts, the women's are 500 higher.</summary>
        static readonly (int First, int Last) CompanyHats = (4950024, 4950038);

        static bool FineHat(int id) => (id >= CompanyHats.First && id <= CompanyHats.Last) || (id >= CompanyHats.First + 500 && id <= CompanyHats.Last + 500);

        void Hat(ItemModelInfo info, ItemModel m, int tris)
        {
            Must(m.Main.Objects.Length == 1, "one material", $"{m.Main.Objects.Length}");
            bool fine = FineHat(info.Id);
            int most = fine ? 512 : 256;
            Textures(info, m, most, most, most, info.Id % 500 >= 30 ? 1 : 3, true);
            if (fine) Triangles(info.Id, tris, 600, 1200, 1500); else Triangles(info.Id, tris, 80, 350, 600);
            var (lo, hi) = Box(Points(m.Main));
            bool wraps = info.Json["wraps"].Bool();
            Must(wraps == lo.Y < -0.045f, wraps ? "a wrapping hat goes below -0.045 m" : "a brimmed hat stays above -0.045 m", $"lowest point {lo.Y:0.000} m, \"wraps\": {(wraps ? "true" : "false")}");
            Must(lo.X < 0 && hi.X > 0 && lo.Z < 0 && hi.Z > 0 && hi.Y > 0.03f, "the origin is s_cap: on the crown of the head, inside the hat", $"x {lo.X:0.00}..{hi.X:0.00}, y {lo.Y:0.00}..{hi.Y:0.00}, z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
            // The client tucks the hair into the crown (HairTuck), so the crown needs no room for it, only for the head. Measured
            // on the 15 creation faces: half as wide as 0.10 m (men) or 0.088 m (women) at the band, the skull ends about
            // 0.15 m or 0.11 m above s_cap, the brows are at 0.065 m or 0.025 m.
            string sex = info.Json["sex"].Text("");
            Must(sex == "unisex" || sex == "male" || sex == "female", "\"sex\" is unisex, male or female", $"\"{sex}\"");
            bool woman = sex == "female";
            var tuck = m.Tuck ?? new HairTuck(m.Main, info.Json["band"].IsNumber ? info.Json["band"].Float() : (float?)null);
            Should(tuck.Covers, "the crown is closed all round, so the client can tuck the hair in", tuck.Covers ? null : (FormattableString)$"no height with a wall all round; right for a ribbon or a hairpin only");
            Must(tuck.Covers || !info.Json["hide_hair"].Bool(), "\"hide_hair\" is for a hood that is closed all round", null);
            if (tuck.Covers)
            {
                float skull = woman ? 0.11f : 0.15f, half = woman ? 0.085f : 0.095f, roomy = woman ? 0.11f : 0.12f, brow = woman ? 0.03f : 0.065f;
                float side = tuck.Wall(tuck.Hides ? MathF.Max(tuck.Band + 0.01f, 0f) : tuck.Band + 0.01f, Math.PI / 2);
                Should(tuck.Top >= skull, "the head fits into the crown", $"inside top at {tuck.Top:0.000} m; the {(woman ? "women's" : "men's")} skull ends at about {skull:0.00} m");
                Should(side >= half && side <= roomy, "the band is as wide as the head, not wider", $"half width inside {side:0.000} m, wanted {half:0.000} to {roomy:0.000} m");
                float front = tuck.Z + tuck.Wall(tuck.Band + 0.01f, 0);
                if (tuck.Hides) Must(tuck.Band <= -0.08f, "a hood with \"hide_hair\" closes round the sides and the back of the neck", $"closed down to {tuck.Band:0.000} m, wanted -0.080 m or lower");
                else Should(tuck.Band >= brow, "the band is above the brows", $"band at {tuck.Band:0.000} m, brows at {brow:0.000} m, its front {front:0.000} m before s_cap");
                if (_client != null && m.Tuck != null) Hair(m, sex);
            }
            int pair = info.Json["pair"].Int();
            if (pair != 0)
            {
                var other = Directory.GetDirectories(Path.GetDirectoryName(Path.GetFullPath(info.Folder)), pair + "_*").Select(ItemModelInfo.Read).FirstOrDefault(i => i != null);
                Must(ItemModelIds.Kind(pair) == ItemModelKind.Hat && other != null, "the other hat of the pair is delivered too", $"{pair}");
                if (other != null)
                {
                    Must(other.Json["pair"].Int() == info.Id && ((sex == "male" && other.Json["sex"].Text("") == "female") || (woman && other.Json["sex"].Text("") == "male")), "a pair is one male and one female hat that name each other", $"{info.Id} {sex}, {pair} {other.Json["sex"].Text("")}, its pair {other.Json["pair"].Int()}");
                    Must(other.Json["variants"].Int() == info.Json["variants"].Int(), "both hats of the pair come in the same colours", $"{info.Json["variants"].Int()} and {other.Json["variants"].Int()} variants");
                }
            }
            else Should(sex == "unisex", "a male or female hat has a \"pair\"", $"\"sex\": \"{sex}\"");
            float width = MathF.Max(hi.X - lo.X, hi.Z - lo.Z);
            Must(width >= 0.17f && width <= 0.9f, "it is as wide as a head or wider", $"{width:0.00} m");
            Should(MathF.Abs(hi.X + lo.X) < 0.08f, "it sits in the middle of the head", $"{(hi.X + lo.X) * 50:0.0} cm to the side");
        }

        ActorResolver _resolver;
        readonly Dictionary<(int, int), HatHead> _heads = new Dictionary<(int, int), HatHead>();

        /// <summary>What "ItemModelCheck hats" lists, as one rule.</summary>
        void Hair(ItemModel m, string sex)
        {
            _resolver ??= new ActorResolver(new ResourceLocator(Path.Combine(_client, "resource")));
            var rows = Hats.Rows(_resolver, _heads, m, sex);
            var bad = rows.Where(r => Hats.Seen(r.After)).ToList();
            Must(bad.Count == 0, $"no hair comes through on any 0.70 head ({rows.Count} tried)", bad.Count == 0 ? null : (FormattableString)$"face {bad[0].Head.Face} head/{bad[0].Head.Hair}: {bad[0].After.Area:0.0} cm2{(bad.Count > 1 ? $" and {bad.Count - 1} more, see ItemModelCheck hats" : "")}");
        }

        /// <summary>"hands": which hands the clothes have, and whether the game draws the wearer's 0.70 hands instead (HandGraft).</summary>
        void Hands(ItemModelInfo info, GlbFile glb, ItemModel m)
        {
            var h = info.Json["hands"];
            if (!h.Exists) { Should(false, "\"hands\" says what the hands are", $"missing: our own hands are drawn"); return; }
            string kind = h["kind"].Text(""), material = h["material"].Text("");
            bool graft = h["graft_070"].Bool();
            Must(kind == "bare" || kind == "glove" || kind == "armour", "hands.kind is bare, glove or armour", $"\"{kind}\"");
            Must(graft == (kind != "armour"), "hands.graft_070 is true for bare and glove, false for armour", $"{graft} for {kind}");
            if (graft)
            {
                Must(m.Handless != null, "hands.material names the one material of the hands, and the garment has its own", $"\"{material}\" of {string.Join(", ", m.Main.Materials.Select(x => x.Name))}");
                bool forearm = h["forearm_070"].Bool();
                if (forearm) Must(kind == "bare", "hands.forearm_070 is for bare hands only", $"{kind}");
                if (m.Handless != null && m.ForearmTop > 0f) ShortSleeves(m);
                else if (m.Handless != null) Sleeves(glb, m.Handless);
            }
            string glove = info.Glove(0);
            Must((kind == "glove") == (glove != null), "hands.glove_texture names the leather of a glove, null otherwise", $"\"{h["glove_texture"].Text("")}\" for {kind}");
            if (glove == null) return;
            int dyes = 0;
            while (File.Exists(info.Texture(dyes + 1))) dyes++;
            for (int d = 0; d <= dyes; d++)
            {
                string file = info.Glove(d);
                PngImage img = null;
                try { if (File.Exists(file)) img = PngImage.Decode(File.ReadAllBytes(file), false); } catch (FormatException) { }
                Must(img != null && img.Width == 64 && img.Height == 64, $"the leather {Path.GetFileName(file)} is a 64 x 64 PNG in textures/", $"{(img == null ? "missing or damaged" : img.Width + " x " + img.Height)}");
            }
        }

        /// <summary>"forearm_070": the 0.70 arm ends level at the top of our hands' material. The sleeve has to reach below that and
        /// be wider than the arm, or the cut edge shows.</summary>
        void ShortSleeves(ItemModel m)
        {
            GmModel arms = null;
            if (_client != null)
            {
                _resolver ??= new ActorResolver(new ResourceLocator(Path.Combine(_client, "resource")));
                arms = Worn.Donor(_resolver, m, out _);
                Must(arms != null, "the 0.70 install gives the bare arms");
            }
            foreach (int side in new[] { 1, -1 })
            {
                string name = side > 0 ? "left" : "right";
                // the lower edge of what hangs on this arm
                float hem = float.MaxValue;
                foreach (var o in m.Handless.Objects)
                {
                    var b = m.Handless.Buffers[o.BufferIndex];
                    foreach (var (i, j, k) in m.Handless.ObjectTriangles(o))
                        foreach (int v in new[] { i, j, k })
                        {
                            int bone = b.BlendWeights[v] >= 0.5f ? b.BoneIndices[v * 4] : b.BoneIndices[v * 4 + 1];
                            if (b.Positions[v].X * side > 0f && (bone >= 17 && bone <= 20 || bone >= 22 && bone <= 25)) hem = MathF.Min(hem, b.Positions[v].Y);
                        }
                }
                Must(hem <= m.ForearmTop - 0.02f, $"the {name} sleeve reaches 2 cm or more below the top of the bare arm", $"hem at {hem:0.000} m, arm up to {m.ForearmTop:0.000} m");
                Should(hem <= m.ForearmTop - 0.035f, $"the {name} sleeve reaches 4 cm below it, where the client starts to draw the arm in", $"{(m.ForearmTop - hem) * 100f:0.0} cm");
                if (arms == null || hem > m.ForearmTop - 0.02f) continue;
                // the cloth goes all round the arm at the cut and lies outside it
                float worst = float.MaxValue, at = 0f; bool closed = true;
                for (float y = m.ForearmTop - 0.005f; y > hem; y -= 0.01f)
                {
                    var skin = Slice(arms, y, side); var cloth = Slice(m.Handless, y, side);
                    if (skin.Count == 0) continue;
                    var mid = Vector2.Zero; foreach (var (p, q) in skin) mid += (p + q) / 2f / skin.Count;
                    float least = float.MaxValue; bool round = true; // a slanting edge: only where the cloth goes all round
                    for (int a = 0; a < 24; a++)
                    {
                        var to = new Vector2(MathF.Cos(a * MathF.PI / 12f), MathF.Sin(a * MathF.PI / 12f));
                        float r = Reach(skin, mid, to), s = Reach(cloth, mid, to);
                        if (r <= 0f) continue;
                        if (s <= 0f) round = false; else least = MathF.Min(least, s - r);
                    }
                    if (!round) { if (y > m.ForearmTop - 0.02f) closed = false; }
                    else if (least < worst) { worst = least; at = y; }
                }
                Must(closed, $"the {name} sleeve goes all round the arm at the cut ({m.ForearmTop:0.000} m)");
                if (worst == float.MaxValue) { Must(false, $"the 0.70 arm stays inside the {name} sleeve", $"nothing measured: at no height does the cloth go all round the arm"); continue; }
                Must(worst >= 0f, $"the 0.70 arm stays inside the {name} sleeve", $"{worst * 1000f:0} mm between them at {at:0.000} m");
                Should(worst >= 0.004f, $"the {name} sleeve leaves the arm 4 mm of room", $"{worst * 1000f:0} mm at {at:0.000} m");
            }
        }

        /// <summary>How much of a vertex hangs on the bones of an arm, 0 to 1.</summary>
        static float OnArm(GmVertexBuffer b, int v)
        {
            static bool Arm(int bone) => bone >= 17 && bone <= 20 || bone >= 22 && bone <= 25;
            return (Arm(b.BoneIndices[v * 4]) ? b.BlendWeights[v] : 0f) + (Arm(b.BoneIndices[v * 4 + 1]) ? 1f - b.BlendWeights[v] : 0f);
        }

        /// <summary>What a level cut at a height goes through on one arm. The arm is told by its bones: a woman's hangs closer to the
        /// body than a man's, so a distance from the middle would lose the inner half of her sleeve.</summary>
        static List<(Vector2, Vector2)> Slice(GmModel gm, float y, int side)
        {
            var l = new List<(Vector2, Vector2)>();
            foreach (var o in gm.Objects)
            {
                var buffer = gm.Buffers[o.BufferIndex];
                var p = buffer.Positions;
                foreach (var (i, j, k) in gm.ObjectTriangles(o))
                {
                    if ((p[i].X + p[j].X + p[k].X) * side <= 0f || OnArm(buffer, i) + OnArm(buffer, j) + OnArm(buffer, k) < 1.5f) continue;
                    var at = new List<Vector2>();
                    foreach (var (a, b) in new[] { (p[i], p[j]), (p[j], p[k]), (p[k], p[i]) })
                        if (a.Y < y != b.Y < y) { var c = Vector3.Lerp(a, b, (y - a.Y) / (b.Y - a.Y)); at.Add(new Vector2(c.X, c.Z)); }
                    if (at.Count == 2) l.Add((at[0], at[1]));
                }
            }
            return l;
        }

        /// <summary>How far the outermost of the cut lines is from a point in a direction, 0 for none.</summary>
        static float Reach(List<(Vector2 P, Vector2 Q)> lines, Vector2 from, Vector2 to)
        {
            float far = 0f;
            foreach (var (p, q) in lines)
            {
                var e = q - p; var d = p - from;
                float det = to.X * e.Y - to.Y * e.X;
                if (MathF.Abs(det) < 1e-9f) continue;
                float t = (d.X * e.Y - d.Y * e.X) / det, s = (d.X * to.Y - d.Y * to.X) / det;
                if (t > far && s >= -0.001f && s <= 1.001f && t < 0.2f) far = t;
            }
            return far;
        }

        /// <summary>The 0.70 hand starts at the wrist joint. A sleeve that stops before it shows a gap, one that goes far past
        /// it covers the hand.</summary>
        void Sleeves(GlbFile glb, GmModel garment)
        {
            var joints = GlbModels.Joints(glb).Select(i => glb.Nodes[i]).GroupBy(n => GlbModels.BoneOf(n.Name)).ToDictionary(g => g.Key, g => { var t = g.First().World.Translation; return new Vector3(t.X, t.Y, -t.Z); });
            foreach (var (arm, side) in new[] { (18, "right"), (23, "left") })
            {
                if (!joints.TryGetValue(arm, out var elbow) || !joints.TryGetValue(arm + 1, out var wrist)) continue;
                var along = Vector3.Normalize(wrist - elbow);
                float length = (wrist - elbow).Length(), end = 0f;
                foreach (var o in garment.Objects)
                {
                    var b = garment.Buffers[o.BufferIndex];
                    if (b.BoneIndices == null) continue;
                    foreach (var (i, j, k) in garment.ObjectTriangles(o))
                        foreach (int v in new[] { i, j, k })
                        {
                            int bone = b.BlendWeights[v] >= 0.5f ? b.BoneIndices[v * 4] : b.BoneIndices[v * 4 + 1];
                            if (bone >= arm && bone <= arm + 2) end = MathF.Max(end, Vector3.Dot(b.Positions[v] - elbow, along) / length);
                        }
                }
                Must(end >= 1.02f, $"the {side} sleeve ends past the wrist (102 % of the forearm or more), over the edge of the 0.70 hand", $"{end * 100:0} %");
                Should(end <= 1.25f, $"the {side} sleeve leaves the hand free (125 % or less)", $"{end * 100:0} %");
            }
        }

        // ---- body -------------------------------------------------------------------------------------------------

        /// <summary>The outfits of the companies and of the expeditions (from 3490105): smoother and finer than the 0.70 bodies (owner, December 2026).</summary>
        static readonly (int First, int Last) CompanyBodies = (3490051, 3490122);

        void Body(ItemModelInfo info, GlbFile glb, ItemModel m, int tris)
        {
            bool female = ItemModelIds.IsFemale(info.Id);
            string sex = female ? "female" : "male";
            Must(info.Json["sex"].Text("") == sex, $"\"sex\" is \"{sex}\" (odd ids male, even ids female)", $"\"{info.Json["sex"].Text("")}\"");
            int pair = female ? info.Id - 1 : info.Id + 1;
            Must(info.Json["pair"].Int() == pair, $"\"pair\" is {pair}", $"{info.Json["pair"].Int()}");
            Must(Directory.GetDirectories(Path.GetDirectoryName(Path.GetFullPath(info.Folder)), pair + "_*").Length > 0, "the other half of the pair is delivered too");
            string fault = ItemModel.BodyMaterialFault(info.Json["hands"]["material"].Text(""), m.Main.Objects.Select(o =>
            {
                var mat = m.Main.Materials[o.MaterialIndex];
                string t = m.Main.Textures[mat.DiffuseTexture];
                return (mat.Name, t, Math.Max(m.Images[t].Width, m.Images[t].Height));
            }).ToList(), m.DyedTexture);
            Must(fault == null, "at most two materials (garment, hands), and one more for other bare skin", $"{fault}");
            if (m.Main.Objects.Length == 2) Must(m.Main.Materials.Count(x => ItemModel.IsSkin(x.Name)) == 1, "the hands' material has \"hand\" or \"skin\" in its name, so no dye colours it", $"{string.Join(", ", m.Main.Materials.Select(x => x.Name))}");
            bool fine = info.Id >= CompanyBodies.First && info.Id <= CompanyBodies.Last;
            Textures(info, m, fine ? 2048 : 512, fine ? 2048 : 512, fine ? 2048 : 512, 1, true, 512);
            if (fine) Triangles(info.Id, tris, 3000, 12000, 14000); else Triangles(info.Id, tris, 800, 1500, 2000);

            Hands(info, glb, m);

            var bones = GlbModels.Joints(glb).Select(i => glb.Nodes[i]).ToLookup(n => GlbModels.BoneOf(n.Name));
            var missing = Enumerable.Range(0, 26).Where(b => !bones[b].Any()).ToList();
            Must(missing.Count == 0, "26 joints named <id>_root and bone1 .. bone25", missing.Count == 0 ? null : (FormattableString)$"missing {string.Join(", ", missing)}");
            Must(!bones[-1].Any(), "no other joints", $"{string.Join(", ", bones[-1].Select(n => n.Name).Take(5))}");
            int over = 0, vertices = 0; float worst = 0;
            foreach (var p in glb.Nodes.Where(n => n.InScene && n.Mesh >= 0).SelectMany(n => glb.Json["meshes"][n.Mesh]["primitives"].Items()))
            {
                var w = glb.Floats(p["attributes"]["WEIGHTS_0"].Int(-1), 4);
                var w1 = p["attributes"]["WEIGHTS_1"].Exists ? glb.Floats(p["attributes"]["WEIGHTS_1"].Int(-1), 4) : null;
                for (int v = 0; v < w.Length / 4; v++)
                {
                    vertices++;
                    // the client reads the first set only
                    float lost = w1 != null ? Enumerable.Range(0, 4).Sum(k => w1[v * 4 + k]) : 0f;
                    if (lost > 0.004f) { over++; worst = MathF.Max(worst, lost); }
                }
            }
            Must(over == 0, "at most 4 bones per vertex, all in JOINTS_0 / WEIGHTS_0", $"{over} of {vertices} vertices have more, up to {worst * 100:0} % of the weight would be lost");

            var (lo, hi) = Box(Points(m.Main));
            Must(MathF.Abs(lo.Y) <= 0.03f, "the soles stand on y = 0", $"lowest point {lo.Y:0.000} m");
            Should(female ? hi.Y >= 1.5f && hi.Y <= 1.72f : hi.Y >= 1.6f && hi.Y <= 1.85f, female ? "height 1.57-1.63 m to the shoulders or collar" : "height 1.68-1.77 m to the shoulders or collar", $"{hi.Y:0.00} m");
            Must(hi.X - lo.X < 1.4f, "arms down in the bind pose (no T-pose)", $"{hi.X - lo.X:0.00} m wide");

            const string bindRule = "bind pose = frame 0 of the 0.70 rig: every joint within 1 cm", fistRule = "within 1 cm of the skeleton's fist";
            Skeleton rig = null; GmModel carrier = null;
            if (_client != null)
            {
                string r = female ? "woman" : "man";
                rig = new Skeleton(AnFile.Load(Path.Combine(_client, "resource/animation", r + ".an")), BonFile.Load(Path.Combine(_client, "resource/animation", r + ".bon")));
                carrier = GmModel.Load(Path.Combine(_client, "resource/MODELS/object/actor/main", r + ".GM"));
                float far = 0; int at = 0;
                foreach (var g in bones.Where(g => g.Key >= 0 && g.Key < 26)) { float d = Vector3.Distance(GlbModels.ToGm(g.First().World).Translation, rig.BindWorld[g.Key].Translation); if (d > far) { far = d; at = g.Key; } }
                Must(far <= 0.01f, bindRule, $"bone{at} is {far * 100:0.0} cm off");
                // the skin must rest where it was bound: joint rest pose = inverse bind matrices
                float slack = 0;
                foreach (var s in glb.Json["skins"].Items())
                {
                    var inverse = glb.Matrices(s["inverseBindMatrices"].Int(-1));
                    var mesh = glb.Nodes.First(n => n.Skin >= 0);
                    var first = inverse[0] * glb.Nodes[s["joints"][0].Int()].World;
                    for (int k = 1; k < inverse.Length; k++) slack = MathF.Max(slack, ((inverse[k] * glb.Nodes[s["joints"][k].Int()].World).Translation - first.Translation).Length());
                }
                Must(slack < 0.01f, "exported in the bind pose, not in a posed frame", $"joints moved up to {slack * 100:0.0} cm");
            }
            else Skip(bindRule, "no 0.70 install (--client)");
            foreach (var (bone, label) in new[] { (20, "Bip01 R Finger0Nub"), (25, "Bip01 L Finger0Nub") })
            {
                var l = Label(m.Main, label);
                if (!Must(l != null, $"empty {label}")) continue;
                Must(l.BoneIndex == bone, $"{label} is a child of bone{bone}", $"bone{l.BoneIndex}");
                var goal = carrier?.Labels.FirstOrDefault(x => x.BoneIndex == bone && x.Name.EndsWith("Finger0Nub", StringComparison.OrdinalIgnoreCase));
                if (goal != null) Must(Vector3.Distance(goal.Position, l.Position) <= 0.01f, $"{label} is {fistRule}", $"{Vector3.Distance(goal.Position, l.Position) * 100:0.0} cm");
                else Skip($"{label} is {fistRule}", "no 0.70 install (--client)");
                Should(Points(m.Main).Any(p => Vector3.Distance(p, l.Position) < 0.07f), $"the modelled fist is at {label}");
            }
        }

        // ---- ship -------------------------------------------------------------------------------------------------

        void Ship(ItemModelInfo info, ItemModel m, int tris)
        {
            var hull = m.Main;
            var (lo, hi) = Box(Points(hull));
            float length = hi.Z - lo.Z, beam = hi.X - lo.X;
            bool company = CompanyShips.IsCompanyHull(info.Id);
            bool flagship = company && info.Id % 10 >= 4; // the companies' grades IV and V: few in sight at once, seen close
            Textures(info, m, 1024, flagship ? 1024 : 512, length > 60 || flagship ? 1024 : 512, 3, false);
            if (flagship) Triangles(info.Id, tris, 3000, 8000, 8000);
            else if (company) Triangles(info.Id, tris, 1500, 5500, 5500);
            else if (length < 32) Triangles(info.Id, tris, 800, 2000, 2300);
            else if (length < 58) Triangles(info.Id, tris, 1500, 3200, 3500);
            else if (length < 78) Triangles(info.Id, tris, 2000, 3500, 3700);
            else Triangles(info.Id, tris, 2000, 6000, 6000);
            var j = info.Json;
            if (info.JsonError == null)
            {
                Must(MathF.Abs(j["length"].Float() - length) <= 0.02f * length + 0.1f, "\"length\" is the hull's length along Z", $"{j["length"].Float():0.0} written, {length:0.0} m measured");
                Should(j["beam"].Number() > 0 && j["height"].Number() > 0, "\"beam\" and \"height\" are given");
                Must(j["ShipSize"].Number() >= 0.8 && j["ShipSize"].Number() <= 1.6, "\"ShipSize\" is about 1.0-1.3", $"{j["ShipSize"].Number():0.##}");
            }
            Must(length > beam * 2, "the hull lies along Z", $"{length:0.0} x {beam:0.0} m");
            Must(lo.Y < -0.3f && hi.Y > 0.5f, "the waterline is y = 0: the keel below it, the deck above", $"y {lo.Y:0.0}..{hi.Y:0.0} m");
            Should(MathF.Abs(lo.X + hi.X) < 0.05f * beam + 0.05f, "the keel is on x = 0", $"{(lo.X + hi.X) / 2:0.00} m off");
            var (stern, stem) = Outline(hull);

            GmLabel[] In(string group) => hull.Labels.Where(l => l.NodeName.StartsWith(group, StringComparison.OrdinalIgnoreCase)).ToArray();
            var bow = In("langhua");
            if (Must(bow.Length > 0, "bow wave point: an empty under \"langhua\"")) // measured on the water line: beak, raked stem and bowsprit lie far ahead of it
                 Must(bow[0].Position.Z > (stern + stem) / 2 + 0.3f * (stem - stern), "the bow points to -Z of the .glb", $"langhua at z {-bow[0].Position.Z:0.0} in glTF, the water line from {-stem:0.0} to {-stern:0.0}");
            foreach (string side in new[] { "cannonl", "cannonr" })
            {
                var guns = In(side);
                Must(guns.Length >= 2, $"two or more gun ports under \"{side}*\"", $"{guns.Length}");
                if (guns.Length > 0) Must(guns.All(g => side == "cannonl" ? g.Position.X < 0 : g.Position.X > 0), $"{side} is the {(side == "cannonl" ? "port side, -X" : "starboard side, +X")}");
            }
            Must(Label(hull, "halo") != null || In("halo").Length > 0, "empty halo");
            Must(Label(hull, "bumping") != null, "empty bumping");
            string nn = (info.Id % 100).ToString("00", CultureInfo.InvariantCulture);
            Must(m.Masts.Count >= 1 && m.Masts.Count <= 3 && m.Masts.Select(x => x.Step).Distinct().Count() == m.Masts.Count, "1-3 masts, one per step (2211K<NN>: K 1-3 fore, 4-6 main, 7-9 mizzen)", $"{string.Join(", ", m.Masts.Select(x => x.Name))}");
            Must(m.Masts.All(x => x.Name.EndsWith(nn, StringComparison.Ordinal)), $"mast names end with the id's last two digits, {nn}");
            foreach (var mast in m.Masts) Must(Label(hull, "mast" + mast.Step) != null, $"empty mast{mast.Step} at the step of {mast.Name}");
            foreach (var mast in m.Masts)
                foreach (var y in mast.Yards) Should(Label(mast.Model, y.Label) != null, $"empty geometry/{y.Label} on {mast.Name} for its yard");
            var rig = m.Masts.SelectMany(x => x.Yards.Select(y => y.Model).Prepend(x.Model)).Append(hull).SelectMany(g => g.Labels).ToList();
            var sails = rig.Where(l => l.NodeName.StartsWith("sail", StringComparison.OrdinalIgnoreCase) && l.Name.LastIndexOf('_') > 1).GroupBy(l => l.Name.Substring(0, l.Name.LastIndexOf('_')), StringComparer.OrdinalIgnoreCase).ToList();
            Must(sails.Count > 0 || m.Sails != null, "sails: corner empties sfNNN_1..4 or stNNN_1..3, or a \"sail\" mesh");
            foreach (var s in sails)
            {
                int want = s.Key.StartsWith("st", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
                var c = s.Select(l => (N: l.Name.Substring(l.Name.LastIndexOf('_') + 1), l.Position)).ToDictionary(x => x.N, x => x.Position);
                if (!Must(c.Count == want && Enumerable.Range(1, want).All(i => c.ContainsKey(i.ToString(CultureInfo.InvariantCulture))), $"sail {s.Key} has corners 1..{want}", $"{string.Join(",", c.Keys)}")) continue;
                Must(want == 3 ? c["1"].Y > c["2"].Y && c["1"].Y > c["3"].Y : c["1"].Y > c["4"].Y && c["2"].Y > c["3"].Y, $"sail {s.Key}: {(want == 3 ? "1 is the head" : "1 and 2 are the top corners")}");
            }
            if (m.Sails != null)
            {
                var uv = m.Sails.Buffers.SelectMany(b => b.UVs[0]).ToList();
                Must(uv.All(t => t.X > -0.01f && t.X < 0.35f && t.Y > -0.01f && t.Y < 0.51f), "the modelled sails' UVs stay in the undamaged cell (top left of 3x2)");
            }
            if (company)
            {
                string badge = info.Json["emblem_sail"].Text("");
                int main = m.Masts.FindIndex(x => x.Step == 2);
                bool OnMain(string name) => main >= 0 && m.Masts[main].Yards.Select(y => y.Model).Prepend(m.Masts[main].Model).Append(hull).SelectMany(g => g.Labels).Any(l => l.Name.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase));
                var square = sails.Where(s => s.Count() == 4).Select(s => s.Key).ToList();
                Must(square.Contains(badge, StringComparer.OrdinalIgnoreCase) && (OnMain(badge) || !square.Any(OnMain)), "\"emblem_sail\" names one square sail, of the main mast if that has any", $"\"{badge}\"");
                Must(hull.Labels.Count(l => l.Name.Equals("statuary", StringComparison.OrdinalIgnoreCase)) == 1, "one empty statuary for the company's figurehead");
                double figure = hull.Labels.Where(l => l.Name.Equals("statuary", StringComparison.OrdinalIgnoreCase)).Select(l => Math.Sqrt(l.Matrix.M11 * l.Matrix.M11 + l.Matrix.M12 * l.Matrix.M12 + l.Matrix.M13 * l.Matrix.M13)).FirstOrDefault();
                Must(figure >= 1.2 && figure <= 4, "the statuary's scale sizes the figurehead: 1.2 to 4", $"{figure:0.00}");
                Must(In("cannonl").Length == In("cannonr").Length, "as many gun ports to port as to starboard", $"{In("cannonl").Length} and {In("cannonr").Length}");
                // World/Town/PortShipBerths: the largest class was cleared for 132 m over all and 77 m to the masthead; the broadest 0.70 hull is 30 m
                Must(length <= 132 && beam <= 30 && info.Json["height"].Number() <= 77, "every port has a berth for a ship of this size", $"{length:0.0} x {beam:0.0} m, {info.Json["height"].Number():0.0} m high");
            }
            var flags = rig.Where(l => l.NodeName.StartsWith("flag", StringComparison.OrdinalIgnoreCase)).ToList();
            Must(flags.GroupBy(l => l.Name.Substring(0, Math.Max(0, l.Name.LastIndexOf('_')))).Any(g => g.Count() == 4), "flag: empties fNNN_1..4 under \"flag\"");
            Must(rig.Any(l => l.Name.StartsWith("rb", StringComparison.OrdinalIgnoreCase)) && rig.Any(l => Regex.IsMatch(l.Name, "^re[^y]", RegexOptions.IgnoreCase)), "ropes: empties rbN and reN");
            foreach (string n in rig.Where(l => l.Name.StartsWith("rb", StringComparison.OrdinalIgnoreCase)).Select(l => l.Name.Substring(2)).Distinct())
                Should(rig.Any(l => l.Name.Equals("re" + n, StringComparison.OrdinalIgnoreCase)), $"rope rb{n} has its other end re{n}");
            var shrouds = rig.Where(l => l.NodeName.Equals("vant", StringComparison.OrdinalIgnoreCase)).GroupBy(l => l.Name.Substring(0, Math.Min(3, l.Name.Length))).ToList();
            Must(shrouds.Any(g => g.Count() == 3), "shrouds: empties vNNb, vNNf and vNNu under \"vant\"");

            if (Must(m.Seafoam != null, $"seafoam band {info.Id}f.glb"))
            {
                var (flo, fhi) = Box(Points(m.Seafoam));
                Must(flo.Y > -1f && fhi.Y < 1.5f && fhi.Z > 0 && fhi.X - flo.X > beam * 0.7f, "the seafoam lies round the bow at the waterline", $"y {flo.Y:0.0}..{fhi.Y:0.0}, bow end z {-fhi.Z:0.0} in glTF");
            }
            if (m.Oars != null)
            {
                Must(Label(hull, "oar") != null, "empty oar for the oar bank");
                var clips = m.OarClips.Clips.Select(c => c.Name).ToList();
                Must(clips.Contains("walking0"), $"{info.Id}m.glb holds the animation walking0 (the stroke)");
                var glb = GlbFile.Read(File.ReadAllBytes(info.Side("m")));
                var names = glb.Json["animations"].Items().Select(a => a["name"].Text("")).ToList();
                foreach (string c in new[] { "turning0_r", "turning0_l" }) Should(names.Any(n => GlbFile.CleanName(n).Equals(c, StringComparison.OrdinalIgnoreCase)), $"animation {c} (one bank pulls)");
                int over = 0;
                foreach (var p in glb.Json["meshes"].Items().SelectMany(x => x["primitives"].Items())) { var w = glb.Floats(p["attributes"]["WEIGHTS_0"].Int(-1), 4); for (int v = 0; v < w.Length; v += 4) if (w.Skip(v).Take(4).Count(x => x > 0.004f) > 2) over++; }
                Must(over == 0, "oars: at most 2 bones per vertex", $"{over} have more");
            }
            Should(File.Exists(Path.Combine(info.Folder, info.Id + ".ini")), $"draft {info.Id}.ini");
            Skip("length within 20 % of the level band's player hull", FormattableString.Invariant($"compare {length:0.0} m with the prompt's table by eye"));
        }

        /// <summary>The slice at y = 0.1 the bow wave, foam and wake follow must be one closed line. Its ends along Z.</summary>
        (float Stern, float Stem) Outline(GmModel hull)
        {
            const float cut = 0.1f;
            var ends = new Dictionary<(int, int), int>();
            var all = new List<Vector2>();
            foreach (var o in hull.Objects)
            {
                var p = hull.Buffers[o.BufferIndex].Positions;
                foreach (var (a, b, c) in hull.ObjectTriangles(o))
                {
                    var hit = new List<Vector2>();
                    foreach (var (u, v) in new[] { (p[a], p[b]), (p[b], p[c]), (p[c], p[a]) })
                        if ((u.Y > cut) != (v.Y > cut)) { float t = (cut - u.Y) / (v.Y - u.Y); hit.Add(new Vector2(u.X + (v.X - u.X) * t, u.Z + (v.Z - u.Z) * t)); }
                    if (hit.Count != 2 || Vector2.Distance(hit[0], hit[1]) < 1e-4f) continue;
                    foreach (var h in hit) { var key = ((int)MathF.Round(h.X * 200), (int)MathF.Round(h.Y * 200)); ends[key] = (ends.TryGetValue(key, out int n) ? n : 0) + 1; all.Add(h); }
                }
            }
            if (!Must(all.Count > 6, "the hull crosses y = 0.1")) return default;
            // a point on a rounding border falls into two cells: an odd one next to an odd one is the same point
            var odd = ends.Where(e => e.Value % 2 != 0).Select(e => e.Key).ToList();
            int open = odd.Count(k => !odd.Any(q => q != k && Math.Abs(q.Item1 - k.Item1) <= 1 && Math.Abs(q.Item2 - k.Item2) <= 1));
            Must(open == 0, "the outline at y = 0.1 is closed", $"{open} loose ends");
            return (all.Min(p => p.Y), all.Max(p => p.Y));
        }

        // ---- prop -------------------------------------------------------------------------------------------------

        void Prop(ItemModelInfo info, ItemModel m, int tris)
        {
            // a door is as large as a house front's ground floor and may have a step or sill below the ground
            bool door = info.Json["door"].Exists;
            // a door in a rock face brings the rock round it along: wider, and its edge runs into the slope behind the door
            float into = door ? Math.Clamp(info.Json["door"]["set_into"].Float(), 0f, 1.2f) : 0f;
            int side = !door ? 512 : into > 0 ? 2048 : 1024, texels = side * Math.Min(side, 1024);
            foreach (var p in m.Images) Must(Math.Max(p.Value.Width, p.Value.Height) <= side && p.Value.Width * p.Value.Height <= texels, !door ? "texture at most 512x512" : into > 0 ? "texture at most 2048x1024 (door in a rock face)" : "texture at most 1024x1024 (door)", $"{p.Value.Width}x{p.Value.Height}");
            Must(m.Main.Objects.Length <= 2, "at most two materials", $"{m.Main.Objects.Length}");
            Triangles(info.Id, tris, 40, 1000, 1500);
            var (lo, hi) = Box(Points(m.Main));
            string mount = info.Json["mount"].Text("");
            Must(mount == "" || mount == "wall" || mount == "ground", "\"mount\" is wall or ground (or left out)", $"\"{mount}\"");
            if (info.Json["partner"].Exists) Must(ItemModelIds.Kind(info.Json["partner"].Int()) == ItemModelKind.Prop && info.Json["partner"].Int() != info.Id, "\"partner\" is another prop of ours", $"{info.Json["partner"].Int()}");
            if (info.Wall)
            {
                Must(MathF.Abs(lo.Z + into) <= 0.02f && hi.Z > 0.02f, into > 0 ? $"the rock ends {into:0.00} m behind z = 0 (\"set_into\") and the front looks to -Z of the .glb" : "the back lies on z = 0 and the front looks to -Z of the .glb", $"z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
                Must(MathF.Abs(lo.Y) <= 0.02f || (door && lo.Y < 0 && lo.Y >= -0.35f), door ? "the lower edge is at y = 0 or at most 0.35 m in the ground" : "the lower edge is at y = 0", $"{lo.Y:0.00} m");
                Must(MathF.Abs(lo.X + hi.X) <= 0.1f, "the origin is the middle of the back", $"x {lo.X:0.00}..{hi.X:0.00} m");
                return;
            }
            Must(lo.Y <= 0.02f && lo.Y >= -0.6f, "it stands on y = 0 (posts may go into the ground)", $"lowest point {lo.Y:0.00} m");
            Must(lo.X < 0.05f && hi.X > -0.05f && lo.Z < 0.05f && hi.Z > -0.05f, "the origin is its foot", $"x {lo.X:0.00}..{hi.X:0.00}, z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
        }

        /// <summary>A company's figurehead: its origin on the stem, looking over the bow (0.70's have 200 to 1,500 triangles and stand
        /// 2.4 to 3.4 m high). Where it sits on each hull is the client's table (CompanyShips).</summary>
        void Figurehead(ItemModelInfo info, ItemModel m, int tris)
        {
            Must(m.Main.Objects.Length == 1, "one material", $"{m.Main.Objects.Length}");
            foreach (var p in m.Images) Must(Math.Max(p.Value.Width, p.Value.Height) <= 512, "texture at most 512x512", $"{p.Value.Width}x{p.Value.Height}");
            Triangles(info.Id, tris, 300, 1200, 1500);
            var (lo, hi) = Box(Points(m.Main));
            Must(hi.Y - lo.Y >= 1.5f && hi.Y - lo.Y <= 4f, "1.5 to 4 m high", $"{hi.Y - lo.Y:0.00} m");
            Must(MathF.Abs(lo.X + hi.X) <= 0.15f, "it stands in the middle of the ship", $"x {lo.X:0.00}..{hi.X:0.00} m");
            Must(hi.Z > -lo.Z && lo.Z < 0.05f && lo.Y < 0.05f && hi.Y > 0, "the origin is on the stem and the figure is before it (-Z of the .glb)", $"y {lo.Y:0.00}..{hi.Y:0.00}, z {-hi.Z:0.00}..{-lo.Z:0.00} m in glTF");
        }

        /// <summary>The cloth's other two pictures: with the company's badge (textures/&lt;id&gt;_c1.png, for one sail of the ship), and
        /// the same for the back of a triangular sail (_c2.png), the badge turned round. Cloth and holes are the plain picture's.</summary>
        void SailBadge(ItemModelInfo info, PngImage plain)
        {
            const string rule = "the cloth with the badge and its back are there";
            if (info.Json["variants"].Int(1) < 2 && !File.Exists(info.Texture(1))) { Should(false, rule, $"no textures/{info.Id}_c1.png and _c2.png: no sail shows a badge"); return; }
            if (!Must(info.Json["variants"].Int(1) == 3 && File.Exists(info.Texture(1)) && File.Exists(info.Texture(2)), rule, $"textures/{info.Id}_c1.png, _c2.png and \"variants\": 3")) return;
            PngImage badge, back;
            try { badge = PngImage.Decode(File.ReadAllBytes(info.Texture(1)), false); back = PngImage.Decode(File.ReadAllBytes(info.Texture(2)), false); }
            catch (FormatException e) { Must(false, "they can be read", $"{e.Message}"); return; }
            if (!Must(new[] { badge, back }.All(p => p.Width == plain.Width && p.Height == plain.Height), "they are as large as the plain one")) return;
            int width = plain.Width, squares = width * (plain.Height * 2 / 3);
            (int Holes, int Square, int Triangle) Compare(byte[] a, byte[] b)
            {
                int holes = 0, square = 0, triangle = 0;
                for (int i = 0; i < a.Length; i += 4)
                {
                    if (a[i + 3] >= 128 != b[i + 3] >= 128) holes++;
                    else if (a[i + 3] >= 128 && Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 60) { if (i / 4 < squares) square++; else triangle++; }
                }
                return (holes, square, triangle);
            }
            var on = Compare(plain.Levels[0], badge.Levels[0]); var turned = Compare(badge.Levels[0], back.Levels[0]);
            Must(on.Holes == 0 && turned.Holes == 0, "all three have the same holes", $"{on.Holes} and {turned.Holes} texels differ");
            Must(on.Square > 0 && on.Triangle > 0, "the badge is on square and triangular sails", $"{on.Square} and {on.Triangle} texels");
            Must(turned.Square == 0, "only the triangle cells of the back differ", $"{turned.Square} texels");
            if (turned.Triangle == 0) Skip("the badge is turned round on the back", "it looks the same both ways round");
        }

        /// <summary>A sail cloth is one picture: 3 x 2 square cells of a third of the height, below them 3 x 2 triangle cells of a
        /// sixth, damage 0 to 5 from left to right, the upper row first (ShipFactory.Square and Triangle).</summary>
        void Sail(ItemModelInfo info)
        {
            if (!Must(File.Exists(info.Texture(0)), "the picture is there", $"textures/{info.Id}.png")) return;
            PngImage img;
            try { img = PngImage.Decode(File.ReadAllBytes(info.Texture(0)), false); }
            catch (FormatException e) { Must(false, "the picture can be read", $"{e.Message}"); return; }
            int w = img.Width, h = img.Height;
            Must(w == h && (w == 512 || w == 1024), "512 x 512 or 1024 x 1024", $"{w}x{h}");
            var d = img.Levels[0];
            bool On(int x, int y) => d[(y * w + x) * 4 + 3] >= 128;
            int half = 0;
            for (int i = 3; i < d.Length; i += 4) if (d[i] > 8 && d[i] < 247) half++;
            Must(half <= w * h / 100, "alpha is cut out, not blended", $"{half} half transparent texels");
            // the share of the cloth that is there, inside the 3 pixels of each cell's edge the client leaves out
            var square = new double[6]; var triangle = new double[6]; double outside = 0;
            for (int c = 0; c < 6; c++)
            {
                double x0 = c % 3 * w / 3.0 + w / 160.0, x1 = (c % 3 + 1) * w / 3.0 - w / 160.0;
                double[] rows = { c / 3 * h / 3.0, h * 2 / 3.0 + c / 3 * h / 6.0 }, tall = { h / 3.0, h / 6.0 };
                int n = 0, on = 0, tn = 0, ton = 0, en = 0, eon = 0;
                for (int kind = 0; kind < 2; kind++)
                    for (int y = (int)(rows[kind] + h / 160.0) + 1; y < rows[kind] + tall[kind] - h / 160.0; y++)
                        for (int x = (int)x0 + 1; x < x1; x++)
                        {
                            bool there = On(x, y);
                            if (kind == 0) { n++; if (there) on++; continue; }
                            double u = (x - x0) / (x1 - x0), v = (y - rows[1]) / tall[1];
                            if (u + v > 1.08) { tn++; if (there) ton++; } else if (u + v < 0.85) { en++; if (there) eon++; }
                        }
                square[c] = on / (double)n; triangle[c] = ton / (double)tn;
                outside = Math.Max(outside, eon / (double)en);
            }
            Must(square[0] > 0.95 && triangle[0] > 0.9, "damage 0 is whole", $"square {square[0]:P0}, triangle {triangle[0]:P0} of the cell");
            Must(outside < 0.05, "the upper left half of every triangle cell is empty", $"up to {outside:P0} drawn");
            bool falls = true;
            for (int c = 1; c < 6; c++) falls &= square[c] <= square[c - 1] + 0.005 && triangle[c] <= triangle[c - 1] + 0.005;
            Must(falls, "every damage state has less cloth than the one before", $"square {string.Join(" ", square.Select(s => (s * 100).ToString("0", CultureInfo.InvariantCulture)))} %, triangle {string.Join(" ", triangle.Select(s => (s * 100).ToString("0", CultureInfo.InvariantCulture)))} %");
            SailBadge(info, img);
            Should(square[5] > 0.2 && triangle[5] > 0.15, "damage 5 still shows some cloth", $"square {square[5]:P0}, triangle {triangle[5]:P0}");
            Must(ItemModelIds.Kind(info.Fallback) == ItemModelKind.None && info.Fallback / 10000 >= 290 && info.Fallback / 10000 <= 292, "\"fallback_070_model\" is a 0.70 cloth (2900000 ...)", $"{info.Fallback}");
        }

        public void Delivery(string root)
        {
            _lines.Clear();
            int failed = Failed;
            Must(File.Exists(Path.Combine(root, "LICENSE.txt")) && new FileInfo(Path.Combine(root, "LICENSE.txt")).Length > 20, "LICENSE.txt in the delivery folder");
            Must(File.Exists(Path.Combine(root, "CHANGELOG.md")), "CHANGELOG.md in the delivery folder");
            var ids = ItemModelInfo.Scan(root).GroupBy(i => i.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Must(ids.Count == 0, "no id is used twice", $"{string.Join(", ", ids)}");
            Console.WriteLine($"delivery folder: {(Failed == failed ? "PASS" : "FAIL")}");
            foreach (string l in _lines) if (!Quiet || !l.StartsWith("  pass")) Console.WriteLine(l);
        }
    }
}

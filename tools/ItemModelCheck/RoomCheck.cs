using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Rooms;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>"room": a room's places.json and models against PLACES-FORMAT.md, and the .room file the server reads.</summary>
    static class RoomCheck
    {
        /// <summary>Estimates, until a real hall has been measured in the game.</summary>
        const int MaxTriangles = 60000, MaxLights = 12, MaxEnemies = 8;
        const float Headroom = 2.2f;

        public static int Run(string folder, string outFile, string items, string client = null)
        {
            int fails = 0;
            void Fail(string s) { fails++; Console.WriteLine("  FAIL  " + s); }
            void Warn(string s) => Console.WriteLine("  WARN  " + s);
            void Pass(string s) => Console.WriteLine("  pass  " + s);
            string json = RoomModel.PlacesPath(folder), called = Path.GetFileName(json);
            Console.WriteLine(Path.GetFileName(Path.GetFullPath(folder)));
            if (!File.Exists(json)) { Fail("no places.json or camp.json"); return 1; }
            PlacesFile f;
            try { f = PlacesFile.Parse(File.ReadAllText(json)); }
            catch (FormatException e) { Fail(called + ": " + e.Message); return 1; }
            foreach (string p in f.Problems.Concat(f.StoriesWithoutPlace())) Fail(p);
            if (f.IsCamp != (called == RoomModel.CampName)) Fail("a camp's file is called camp.json, every other room's places.json");
            if (fails == 0) Pass($"{called}: {f.Kind} {f.Room} \"{f.Name}\", {f.Pieces.Count} pieces, {f.Places.Count} places, {f.Lights.Count} lights, {f.States.Count} states, {f.Triggers.Count} triggers, {f.Enemies.Count} enemies");
            if (RoomPackage.Papers(folder, f) is string papers) Fail(papers); else Pass("licence and provenance");

            var open = new Dictionary<string, GlbFile>();
            GlbFile Glb(string name)
            {
                if (open.TryGetValue(name, out var g)) return g;
                return open[name] = GlbFile.Read(File.ReadAllBytes(Path.Combine(folder, name)));
            }
            foreach (string name in f.Pieces.Select(p => p.Glb).Append(f.Shell).Where(n => n.Length > 0).Distinct())
                try { Glb(name); }
                catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException) { Fail(name + ": " + (e is FileNotFoundException || e is DirectoryNotFoundException ? "there is no such file" : e.Message)); }
            foreach (var p in f.Pieces.Where(p => p.Game.Length > 0 && GamePiece.Of(p.Game) == null)) Fail($"piece {p.Id}: \"{p.Game}\" is not in game-pieces.csv");
            if (f.Pieces.Any(p => p.Item > 0 && ItemModelIds.Kind(p.Item) != ItemModelKind.Prop)) Fail("\"item\" must be one of our props: " + string.Join(", ", f.Pieces.Where(p => p.Item > 0 && ItemModelIds.Kind(p.Item) != ItemModelKind.Prop).Select(p => p.Id)));
            if (fails > 0) { Console.WriteLine("        the rest is checked when these are put right"); return 1; }

            if (f.IsCamp)
            {
                var camp = CampCheck.Run(f, Glb, p => Box(p, Glb, items), open.Values.Sum(Triangles), client, Fail, Warn, Pass);
                Loose(f, Warn);
                if (camp != null) Write(camp, outFile);
                return fails > 0 ? 1 : 0;
            }

            // the shell
            var shell = Glb(f.Shell);
            foreach (string must in new[] { "walk", "camera" }) if (PlacesFile.Helper(shell, must).Count == 0) Fail($"{f.Shell}: no node \"{must}\""); else Pass($"{f.Shell}: \"{must}\"");
            if (!shell.Nodes.Any(n => n.InScene && n.Mesh >= 0 && PlacesFile.IsHelper(n.Name, "shell"))) Fail(f.Shell + ": no node \"shell\"");
            foreach (var n in shell.Nodes.Where(n => n.InScene && n.Mesh >= 0 && shell.Up(n, m => new[] { "shell", "walk", "solid", "camera" }.Any(w => PlacesFile.IsHelper(m.Name, w))) == null)) Fail($"{f.Shell}: node \"{n.Name}\" starts with none of shell, walk, solid, camera");
            if (fails > 0) return 1;
            var bad = new List<string>();
            RoomFile room;
            try { room = f.Bake(Glb, p => Box(p, Glb, items), bad); }
            catch (FormatException e) { Fail(e.Message); return 1; }
            foreach (string b in bad) Fail(b);
            int triangles = open.Values.Sum(Triangles);
            if (triangles > MaxTriangles) Warn($"{triangles} triangles of our own (limit {MaxTriangles}, an estimate)"); else Pass($"{triangles} triangles of our own");
            int down = room.Walk.Count(t => Vector3.Cross(t.C - t.A, t.B - t.A).Y > 0 != true);
            if (down > 0) Fail($"walk: {down} of {room.Walk.Count} triangles do not face up");
            int steep = room.Walk.Count(t => Math.Abs(Vector3.Normalize(Vector3.Cross(t.C - t.A, t.B - t.A)).Y) < 0.75f);
            if (steep > 0) Fail($"walk: {steep} triangles steeper than about 40 degrees");
            if (f.Lights.Count > MaxLights) Warn($"{f.Lights.Count} lights (plan for {MaxLights}, an estimate)");
            if (f.Enemies.Count > MaxEnemies) Warn($"{f.Enemies.Count} enemies: at most {MaxEnemies} may be alive at a time");
            if (fails > 0) return 1;

            // the ground: every place in reach of the entrance, on foot or by a "go"
            var grid = room.Grid();
            if (grid.OpenCells == 0) { Fail("nobody can stand anywhere: walls and furniture close all the ground"); return 1; }
            foreach (var p in f.Places)
            {
                if (room.HeightAt(p.X, p.Z) is not float y) { if (Stands(p.Name)) Fail($"place {p.Name}: not on \"walk\""); continue; }
                if (Stands(p.Name) && Math.Abs(y - p.Y) > 0.25f) Fail($"place {p.Name}: y is {p.Y:0.##}, the ground there {y:0.##}");
                if (Stands(p.Name) && !Free(grid, p.X, p.Z)) Fail($"place {p.Name}: a wall or a piece stands there");
            }
            var entrance = room.Place("entrance");
            foreach (var e in f.Places.Where(p => p.IsExit)) if (Dist(e.X - entrance.X, e.Z - entrance.Z) <= e.Radius) Fail($"place {e.Name}: \"entrance\" is inside its radius; who comes in would go out at once");
            foreach (var t in f.Triggers.Where(t => t.On != "beaten"))
                if (!Free(grid, t.X, t.Z)) Fail($"trigger {t.Id}: one cannot stand at its place");
            foreach (var e in f.Enemies)
                foreach (var (x, z) in e.Path.Select(p => (p.X, p.Z)).Prepend((e.X, e.Z)))
                    if (!Free(grid, x, z)) Fail($"enemy {e.Id}: no free ground at {x:0.##}, {z:0.##}");
            foreach (var e in f.Enemies)
                for (int i = 0; i < e.Path.Count && e.Path.Count > 1; i++)
                {
                    var (p, q) = (e.Path[i], e.Path[(i + 1) % e.Path.Count]);
                    if (!grid.LineOfSight(p.X, p.Z, q.X, q.Z)) Fail($"enemy {e.Id}: something stands between {p.X:0.##}, {p.Z:0.##} and {q.X:0.##}, {q.Z:0.##} of its path; it walks straight from point to point");
                }
            // every way the gates can stand: can one still get out?
            var gates = room.Blocks.SelectMany(b => b.When.Terms.Select(t => t.State)).Distinct().Select(room.State).Where(s => s != null).ToList();
            var all = new List<Dictionary<string, string>> { new Dictionary<string, string>() };
            foreach (var g in gates) { all = all.SelectMany(a => g.Values.Select(v => new Dictionary<string, string>(a) { [g.Name] = v })).Take(257).ToList(); }
            if (all.Count > 256) Warn("more than 256 ways the gates can stand: only some are looked at");
            var reached = new HashSet<string>();
            foreach (var a in all)
            {
                string Of(string s) => a.TryGetValue(s, out string v) ? v : room.Start(s);
                var g = room.Grid(Of);
                var seen = Reach(room, f, g, entrance);
                reached.UnionWith(seen);
                if (!f.Places.Any(p => p.IsExit && seen.Contains(p.Name))) Fail("no way from \"entrance\" to an exit" + (a.Count > 0 ? " while " + string.Join(", ", a.Select(k => k.Key + " is " + k.Value)) : ""));
            }
            foreach (var p in f.Places.Where(p => Stands(p.Name) && !reached.Contains(p.Name))) Fail($"place {p.Name}: no way there from \"entrance\", however the gates stand");
            foreach (var t in f.Triggers.Where(t => t.On != "beaten" && !reached.Contains("trigger " + t.Id))) Fail($"trigger {t.Id}: no way there from \"entrance\", however the gates stand");
            Loose(f, Warn);
            if (f.Sky && !RoomLighting.AnyOpen(PlacesFile.Helper(shell, "camera").SelectMany(t => t).ToList(), room)) Fail("\"sky\": \"camera\" is closed above everywhere; leave the open part without a ceiling");
            // the camera: room above the heads
            var ceiling = PlacesFile.Helper(shell, "camera").SelectMany(t => t).ToList();
            float top = ceiling.Max(t => Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)));
            if (top < 4.5f) Warn($"\"camera\" ends {top:0.#} m above the floor; 4.5 m or more is better");
            if (fails == 0) Pass($"ground: {grid.OpenCells * grid.CellSize * grid.CellSize:0} m2 to walk on, all places in reach, {all.Count} way(s) the gates can stand");
            if (fails == 0) Write(room, outFile);
            return fails > 0 ? 1 : 0;
        }

        /// <summary>What only the server side can fill in or change.</summary>
        static void Loose(PlacesFile f, Action<string> Warn)
        {
            // states nobody can change
            foreach (var s in f.States.Where(s => !s.Values.All(v => int.TryParse(v, out _)) && !f.Triggers.Any(t => t.Set.Any(x => x.State == s.Name && x.Value == "+1"))))
                foreach (string v in s.Values.Skip(1).Where(v => !f.Triggers.Any(t => t.Set.Any(x => x.State == s.Name && x.Value == v)))) Warn($"state {s.Name}: no trigger ever sets it to \"{v}\" (only the server could)");
            foreach (string q in f.Enemies.Where(e => e.Monster == "?").Select(e => "enemy " + e.Id).Concat(f.Triggers.Where(t => t.Item == "?").Select(t => "trigger " + t.Id)).Concat(f.Sounds.Where(s => s.Sound == "?").Select(s => "sound " + s.Name))) Warn(q + ": \"?\" is still to be filled in by the server side");
        }

        static void Write(RoomFile room, string outFile)
        {
            if (outFile == null) return;
            string text = room.Write();
            RoomFile.Parse(text.Split('\n')); // what we write, the server reads
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            File.WriteAllText(outFile, text);
            Console.WriteLine($"        {outFile} ({text.Length / 1024} KB)");
        }

        public static int Package(string folder, string to, string items, string client)
        {
            if (Run(folder, null, items, client) != 0) { Console.WriteLine("  not copied"); return 1; }
            var f = PlacesFile.Parse(File.ReadAllText(RoomModel.PlacesPath(folder)));
            if (RoomPackage.IsTest(f.Room)) { Console.WriteLine("  FAIL  a test room is not released"); return 1; }
            string target = Path.Combine(to, f.Name);
            if (Directory.Exists(target)) foreach (string old in Directory.GetFiles(target, "*", SearchOption.AllDirectories)) if (!old.EndsWith(".meta")) File.Delete(old);
            RoomPackage.Copy(f, folder, target, RoomPictures.Read().Shrink);
            Console.WriteLine("  copied to " + target);
            // pictures no room uses any more
            var wanted = RoomPackage.Wanted(to);
            foreach (string png in Directory.GetFiles(Path.Combine(to, "pictures"), "*.png").Where(p => !wanted.Contains(SharedPictures.Folder + Path.GetFileName(p))).ToList())
                foreach (string gone in new[] { png, png + ".meta", Path.ChangeExtension(png, TexturePack.Extension) }) File.Delete(gone);
            Packs.Run(to, false, false);
            var bad = RoomPackage.Problems(to);
            foreach (string b in bad) Console.WriteLine("  FAIL  " + b);
            return bad.Count > 0 ? 1 : 0;
        }

        internal static bool Stands(string place) => place != "banner" && place != "book" && place != "fire";
        static float Dist(float x, float z) => (float)Math.Sqrt(x * x + z * z);
        static bool Free(NavGrid g, float x, float z) => g.IsWalkable(x, z) || g.NearestWalkable(x, z, 1) is (float, float) n && Dist(n.Item1 - x, n.Item2 - z) <= 0.5f;

        /// <summary>Places and triggers one gets to from the entrance: on foot, and by triggers that move one on.</summary>
        static HashSet<string> Reach(RoomFile room, PlacesFile f, NavGrid g, RoomPlace from)
        {
            var seen = new HashSet<string>();
            var starts = new Queue<RoomPlace>();
            var been = new HashSet<string> { from.Name };
            starts.Enqueue(from);
            while (starts.Count > 0)
            {
                var s = starts.Dequeue();
                seen.Add(s.Name);
                (float X, float Z) at = g.NearestWalkable(s.X, s.Z, 1) ?? (s.X, s.Z);
                bool Walks(float x, float z) => g.NearestWalkable(x, z, 1) is (float, float) to && g.FindPath(at.X, at.Z, to.Item1, to.Item2) != null;
                foreach (var p in f.Places) if (!seen.Contains(p.Name) && room.HeightAt(p.X, p.Z) != null && Walks(p.X, p.Z)) seen.Add(p.Name);
                foreach (var t in f.Triggers.Where(t => t.On != "beaten" && !seen.Contains("trigger " + t.Id)))
                {
                    if (!Walks(t.X, t.Z)) continue;
                    seen.Add("trigger " + t.Id);
                    if (t.Go.Length > 0 && been.Add(t.Go)) starts.Enqueue(room.Place(t.Go));
                }
            }
            return seen;
        }

        static int Triangles(GlbFile glb) => glb.Nodes.Where(n => n.InScene && n.Mesh >= 0 && glb.Up(n, m => new[] { "walk", "solid", "camera" }.Any(w => PlacesFile.IsHelper(m.Name, w))) == null)
            .Sum(n => glb.Json["meshes"][n.Mesh]["primitives"].Items().Sum(p => glb.Json["accessors"][(p["indices"].Exists ? p["indices"] : p["attributes"]["POSITION"]).Int(0)]["count"].Int() / 3));

        static (Vector3, Vector3)? Box(RoomPiece p, Func<string, GlbFile> glb, string items)
        {
            if (p.Game.Length > 0) return GamePiece.Of(p.Game)?.Box;
            if (p.Glb.Length > 0) return PlacesFile.Bounds(glb(p.Glb));
            string file = items == null || !Directory.Exists(items) ? null : Directory.GetFiles(items, p.Item + ".glb", SearchOption.AllDirectories).FirstOrDefault();
            return file == null ? null : PlacesFile.Bounds(GlbFile.Read(File.ReadAllBytes(file)));
        }

        // ---- a plain grey room for tests -------------------------------------------------------------------------

        public const int TestRoom = 1998999, TestHall = 1998998, TestCourt = 1998997;

        public static void WriteTests(string folder)
        {
            Write(Path.Combine(folder, "grey-dungeon"), "grey-dungeon", TestRoom, "dungeon");
            Write(Path.Combine(folder, "grey-hall"), "grey-hall", TestHall, "hall");
            Write(Path.Combine(folder, "grey-court"), "grey-court", TestCourt, "dungeon", court: true);
        }

        /// <summary>16 x 24 m, a wall across at z 12 with a gate of 2 m, a gallery one gets to by a ladder. The court is open to the sky up to the gate, and it is night in it once the gate is open.</summary>
        static void Write(string folder, string name, int room, string kind, bool court = false)
        {
            Directory.CreateDirectory(Path.Combine(folder, "pieces"));
            byte[] Grey(float g) => PngWriter.Rgba(64, 64, (u, v) => { float l = g + (((int)(u * 8) + (int)(v * 8)) % 2 == 0 ? 0.05f : -0.05f); return (l, l, l, 1f); });
            var w = new GlbWriter { Generator = "ItemModelCheck testroom" };
            int floor = w.Material("grey_floor", Grey(0.45f)), wall = w.Material("grey_wall", Grey(0.65f)), help = w.Material("helper", Grey(0.5f));
            Shape Boxes(params (Vector3, Vector3)[] b) { var s = new Shape(); foreach (var (lo, hi) in b) s.Box(lo, hi, 0, 0, Math.Max(hi.X - lo.X, hi.Z - lo.Z) / 2, Math.Max(1, (hi.Y - lo.Y) / 2)); return s; }
            var walls = new[]
            {
                (new Vector3(-8.3f, 0, -0.3f), new Vector3(-8, 5, 24.3f)), (new Vector3(8, 0, -0.3f), new Vector3(8.3f, 5, 24.3f)),
                (new Vector3(-8, 0, -0.3f), new Vector3(8, 5, 0)), (new Vector3(-8, 0, 24), new Vector3(8, 5, 24.3f)),
                (new Vector3(-8, 0, 11.85f), new Vector3(-1, 5, 12.15f)), (new Vector3(1, 0, 11.85f), new Vector3(8, 5, 12.15f)),
            };
            w.Node("shell_floor", mesh: w.Mesh("floor", (Boxes((new Vector3(-8, -0.2f, 0), new Vector3(8, 0, 24))), floor)));
            w.Node("shell_walls", mesh: w.Mesh("walls", (Boxes(walls), wall)));
            if (kind == "dungeon" && !court) w.Node("shell_ceiling", mesh: w.Mesh("ceiling", (Boxes((new Vector3(-8, 5, 0), new Vector3(8, 5.2f, 24))), wall)));
            w.Node("shell_gallery", mesh: w.Mesh("gallery", (Boxes((new Vector3(4, 2.3f, 20), new Vector3(8, 2.5f, 24))), floor)));
            // the ground: flat, less the space under the gallery, which has its own
            Shape Flat(params (float X0, float Z0, float X1, float Z1, float Y)[] r)
            {
                var s = new Shape();
                foreach (var q in r) { int i = s.Add(new Vector3(q.X0, q.Y, q.Z0), 0, 0); s.Add(new Vector3(q.X1, q.Y, q.Z0), 1, 0); s.Add(new Vector3(q.X1, q.Y, q.Z1), 1, 1); s.Add(new Vector3(q.X0, q.Y, q.Z1), 0, 1); s.Quad(i, i + 3, i + 2, i + 1); }
                return s;
            }
            w.Node("walk", mesh: w.Mesh("walk", (Flat((-8, 0, 8, 20, 0), (-8, 20, 3.9f, 24, 0), (4.1f, 20, 8, 24, 2.5f)), help)));
            foreach (var (b, i) in walls.Select((b, i) => (b, i))) w.Node("solid_" + i, mesh: w.Mesh("solid_" + i, (Boxes(b), help)));
            w.Node("camera", mesh: w.Mesh("camera", (Boxes(walls.Append((new Vector3(-8, 5, court ? 12 : 0), new Vector3(8, 5.2f, 24))).ToArray()), help)));
            File.WriteAllBytes(Path.Combine(folder, "hall.glb"), w.ToArray());
            void Piece(string file, Vector3 lo, Vector3 hi, float grey)
            {
                var g = new GlbWriter { Generator = "ItemModelCheck testroom" };
                g.Node(file, mesh: g.Mesh(file, (Boxes((lo, hi)), g.Material("grey_" + file, Grey(grey)))));
                g.Node("solid", mesh: g.Mesh("solid", (Boxes((lo, hi)), 0)));
                File.WriteAllBytes(Path.Combine(folder, "pieces", file + ".glb"), g.ToArray());
            }
            Piece("gate", new Vector3(-1, 0, -0.1f), new Vector3(1, 3, 0.1f), 0.25f);
            Piece("lever", new Vector3(-0.1f, 0, -0.1f), new Vector3(0.1f, 1.1f, 0.1f), 0.2f);
            Piece("plinth", new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0.9f, 0.5f), 0.8f);
            Piece("plate", new Vector3(-0.2f, 0, -0.2f), new Vector3(0.2f, 0.05f, 0.2f), 0.95f);
            Piece("ladder", new Vector3(-0.3f, 0, -0.05f), new Vector3(0.3f, 2.5f, 0.05f), 0.35f);
            bool hall = kind == "hall";
            string plates = string.Join(",", Enumerable.Range(1, 3).Select(i => "{\"step\":" + i + ",\"pieces\":[{\"id\":\"plate_" + i + "\",\"glb\":\"pieces/plate.glb\",\"x\":" + (i - 2) * 0.3f + ",\"y\":0.9,\"z\":6}]}")).Replace(",5", ".5");
            string S(string s) => s.Replace('\'', '"');
            string text = S($@"{{
 'format': 1, 'name': '{name}', 'title': '{(court ? "Grey Court" : kind == "hall" ? "Grey Hall" : "Grey Dungeon")}', 'room': {room}, 'kind': '{kind}', 'shell': 'hall.glb',
 'look': {{'ambient': [0.55, 0.53, 0.5], 'fog': false, 'music': ''{(court ? ", 'sky': true, 'hour': 12, 'states': [{'when': {'gate': 'open'}, 'ambient': [0.3, 0.32, 0.4], 'hour': 23}]" : "")}}},
 'pieces': [
  {{'id': 'lever', 'glb': 'pieces/lever.glb', 'x': -3, 'y': 0, 'z': 11.4, 'turn': 180, 'blocks': 'mesh'}},
  {{'id': 'plinth', 'glb': 'pieces/plinth.glb', 'x': 0, 'y': 0, 'z': 6, 'blocks': 'mesh'}},
  {{'id': 'desk', 'game': 'desk-panelled', 'x': -6, 'y': 0, 'z': 5, 'turn': 90, 'scale': 0.5}},
  {{'id': 'chest', 'game': 'chest-captain', 'x': -6.5, 'y': 0, 'z': 21, 'turn': 90}},
  {{'id': 'ladder', 'glb': 'pieces/ladder.glb', 'x': 3.9, 'y': 0, 'z': 22, 'turn': 270, 'blocks': 'none'}},
  {{'id': 'gate_shut', 'glb': 'pieces/gate.glb', 'x': 0, 'y': 0, 'z': 12, 'blocks': 'mesh', 'when': {{'gate': 'shut'}}}},
  {{'id': 'gate_open', 'glb': 'pieces/gate.glb', 'x': -2, 'y': 0, 'z': 12.3, 'blocks': 'none', 'when': {{'gate': 'open'}}}}
 ],
 'places': [
  {{'name': 'entrance', 'x': 0, 'y': 0, 'z': 3, 'facing': 0}},
  {{'name': 'exit', 'x': 0, 'y': 0, 'z': 1, 'facing': 180, 'radius': 1.2}},
  {(hall ? "{'name': 'keeper', 'x': -5, 'y': 0, 'z': 7, 'facing': 90}," : "{'name': 'exit_back', 'x': 0, 'y': 0, 'z': 23, 'facing': 0, 'radius': 1},")}
  {{'name': 'gallery', 'x': 5, 'y': 2.5, 'z': 22, 'facing': 90}},
  {{'name': 'below', 'x': 3, 'y': 0, 'z': 22, 'facing': 270}},
  {{'name': 'story_plates', 'x': 0, 'y': 0, 'z': 7.5, 'facing': 180}}
 ],
 'lights': [
  {{'name': 'front', 'kind': 'candle', 'x': 0, 'y': 3.5, 'z': 6, 'range': 9}},
  {{'name': 'back', 'kind': 'fire', 'x': 0, 'y': 2, 'z': 18, 'range': 8, 'when': {{'gate': 'open'}}}},
  {{'name': 'window', 'kind': 'window', 'x': -7.5, 'y': 2.5, 'z': 6, 'range': 6}}
 ],
 'states': [
  {{'name': 'gate', 'values': ['shut', 'open']}},
  {{'name': 'chest', 'values': ['full', 'empty'], 'of': 'player'}}{(hall ? "" : ",\n  {'name': 'hold', 'values': ['held', 'clear']}")}
 ],
 'triggers': [
  {{'id': 'lever', 'kind': 'lever', 'piece': 'lever', 'x': -3, 'y': 0, 'z': 10.5, 'when': {{'gate': 'shut'}}, 'set': {{'gate': 'open'}}}},
  {{'id': 'lever_back', 'kind': 'lever', 'piece': 'lever', 'x': -3, 'y': 0, 'z': 10.5, 'when': {{'gate': 'open'}}, 'set': {{'gate': 'shut'}}}},
  {{'id': 'chest', 'kind': 'chest', 'piece': 'chest', 'x': -5, 'y': 0, 'z': 21, 'when': {{'chest': 'full'}}, 'set': {{'chest': 'empty'}}}},
  {{'id': 'climb_up', 'kind': 'climb', 'piece': 'ladder', 'x': 3, 'y': 0, 'z': 22, 'go': 'gallery'}},
  {{'id': 'climb_down', 'kind': 'climb', 'x': 5, 'y': 2.5, 'z': 22, 'go': 'below'}},
  {{'id': 'at_plates', 'on': 'enter', 'x': 0, 'y': 0, 'z': 7.5, 'radius': 1, 'when': {{'plates': '0'}}, 'set': {{'plates': '+1'}}}}{(hall ? "" : ",\n  {'id': 'cleared', 'on': 'beaten', 'enemies': ['guard', 'walker'], 'set': {'hold': 'clear'}}")}
 ],{(hall ? "" : @"
 'enemies': [
  {'id': 'guard', 'monster': '?', 'x': 4, 'y': 0, 'z': 15, 'facing': 180" + (court ? ", 'sight': 6, 'view': 90, 'calm': {'hold': 'clear'}" : "") + @"},
  {'id': 'walker', 'monster': '?', 'x': -4, 'y': 0, 'z': 15, 'path': [{'x': -4, 'z': 15, 'wait': 2}, {'x': -4, 'z': 19}, {'x': 2, 'z': 19, 'wait': 1}]},
  {'id': 'late', 'monster': '?', 'x': 0, 'y': 0, 'z': 20, 'facing': 180, 'when': {'hold': 'clear'}}
 ],")}
 'stories': [
  {{'name': 'plates', 'place': 'story_plates', 'steps': [{{'step': 0, 'pieces': []}}, {S(plates)}]}}
 ]
}}
");
            File.WriteAllText(Path.Combine(folder, "places.json"), text);
            File.WriteAllText(Path.Combine(folder, "LICENSE.txt"), "Procedural test room, CC0. For tests only.\n");
            File.WriteAllText(Path.Combine(folder, name + ".json"), S("{'licence': 'CC0-1.0', 'provenance': {'made_with': 'ItemModelCheck testroom'}}\n"));
        }
    }
}

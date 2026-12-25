using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Rooms;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>The part of "room" that is only for camps: camp.json put on its 0.70 map, on that map's real ground.</summary>
    static class CampCheck
    {
        const int MaxTriangles = 9000;
        /// <summary>Pieces reach this far below their floor line, for ground that is not level.</summary>
        const float Below = 0.3f;

        /// <summary>The camp in the map's coordinates, or null after a FAIL.</summary>
        public static RoomFile Run(PlacesFile f, Func<string, GlbFile> glb, Func<RoomPiece, (Vector3 Lo, Vector3 Hi)?> box, int triangles, string client, Action<string> fail, Action<string> warn, Action<string> pass)
        {
            int fails = 0;
            void Fail(string s) { fails++; fail(s); }
            if (client == null) { Fail("a camp is checked on its 0.70 map: no install found (--client <voyage>)"); return null; }
            var game = new ResourceLocator(Path.Combine(client, "resource"));
            var raw = NavGridCache.Get(Path.Combine(client, "resource"), f.Map, camps: false);
            var ground = raw == null ? null : RoomModel.Ground(f, game);
            if (raw == null || ground.Count == 0) { Fail($"map {f.Map} has no ground at {f.MapX:0.#}, {f.MapZ:0.#}"); return null; }
            float? High(float x, float z) => RoomFile.HeightOn(ground, x, z);
            var bad = new List<string>();
            f.PutOnMap(High, bad);
            var room = f.Bake(glb, box, bad);
            foreach (string b in bad) Fail(b);
            if (triangles > MaxTriangles) warn($"{triangles} triangles of our own (plan for {MaxTriangles} a camp)"); else pass($"{triangles} triangles of our own");

            // the pieces on the slope and among the map's own things
            float worst = 0;
            foreach (var p in f.Pieces.Where(p => p.On.Length == 0 && box(p) != null))
            {
                var (lo, hi) = box(p).Value;
                float floor = p.At.Y - p.Lift;
                if (p.Lift + Math.Min(0, lo.Y) * p.Scale > 0.1f) continue; // hangs
                float down = 0, up = 0;
                foreach (var c in new[] { new Vector3(lo.X, 0, lo.Z), new Vector3(hi.X, 0, lo.Z), new Vector3(lo.X, 0, hi.Z), new Vector3(hi.X, 0, hi.Z) })
                {
                    var at = PlacesFile.Place(p, c);
                    if (High(at.X, at.Z) is not float y) { Fail($"piece {p.Id}: one corner stands where the map has no ground"); break; }
                    down = Math.Max(down, floor - y); up = Math.Max(up, y - floor);
                }
                worst = Math.Max(worst, Math.Max(down, up));
                if (down > Below) Fail($"piece {p.Id}: the ground falls {down:0.00} m under it, it would hang in the air (at most {Below} m); set it elsewhere or make it smaller");
                else if (down > 0.05f && -lo.Y * p.Scale < down) warn($"piece {p.Id}: the ground falls {down:0.00} m under it; let its feet reach {Below} m below the floor line");
                if (up > Below) warn($"piece {p.Id}: {up:0.00} m of it stand in the ground at one corner");
                if (!raw.IsWalkable(p.At.X, p.At.Z)) warn($"piece {p.Id}: stands where something of the map's own is; look at it in the game");
            }

            // the ground with the camp on it
            Camps.Add(room);
            var grid = Camps.Close(raw);
            bool Free(float x, float z) => grid.IsWalkable(x, z) || grid.NearestWalkable(x, z, 1) is (float, float) n && Near(n.Item1 - x, n.Item2 - z, 1f);
            var round = Enumerable.Range(0, 24).Select(i => i * Math.PI / 12).Select(a => (X: f.MapX + (f.Radius + 2) * (float)Math.Sin(a), Z: f.MapZ + (f.Radius + 2) * (float)Math.Cos(a)))
                .Where(p => raw.IsWalkable(p.X, p.Z) && grid.IsWalkable(p.X, p.Z)).ToList();
            if (round.Count == 0) { Fail("nobody can stand round the camp"); return null; }
            foreach (var p in round.Skip(1)) if (raw.FindPath(round[0].X, round[0].Z, p.X, p.Z) != null && grid.FindPath(round[0].X, round[0].Z, p.X, p.Z) == null) { Fail("the camp cuts the map in two: a way that was there is closed"); break; }
            bool Reached(float x, float z) => grid.NearestWalkable(x, z, 1) is (float, float) to && round.Any(p => grid.FindPath(p.X, p.Z, to.Item1, to.Item2) != null);
            foreach (var (name, x, z) in f.Places.Where(p => RoomCheck.Stands(p.Name)).Select(p => ("place " + p.Name, p.X, p.Z)).Concat(f.Triggers.Where(t => t.On != "beaten").Select(t => ("trigger " + t.Id, t.X, t.Z))))
                if (!Free(x, z)) Fail(name + ": one cannot stand there"); else if (!Reached(x, z)) Fail(name + ": no way there from outside the camp");
            if (!f.Places.Any(p => p.Name == "keeper" || p.Name == "quest")) warn("no place \"keeper\" or \"quest\": nobody will stand here");
            if (fails == 0) pass($"map {f.Map}: ground {High(f.MapX, f.MapZ) ?? 0:0.0} m high, at most {worst:0.00} m uneven under a piece, everything in reach, no way of the map cut");
            return fails == 0 ? room : null;
        }

        static bool Near(float x, float z, float within) => x * x + z * z <= within * within;

        // ---- plain grey camps for tests: the three spots measured for the first stage -------------------------------

        public static void WriteTests(string folder)
        {
            Write(folder, "grey-istanbul", 1997999, 1026999, 156.5f, -67.5f, 30, 8);
            Write(folder, "grey-alexandria", 1997998, 1032999, 108.8f, 3.4f, 225, 8);
            Write(folder, "grey-corsica", 1997997, 1504999, 38.1f, 99.4f, 200, 10);
        }

        static void Write(string root, string name, int number, int scene, float x, float z, float turn, float radius)
        {
            string folder = Path.Combine(root, name);
            Directory.CreateDirectory(Path.Combine(folder, "pieces"));
            void Piece(string file, float grey, bool solid, params (Vector3 Lo, Vector3 Hi)[] boxes)
            {
                Shape Boxes() { var s = new Shape(); foreach (var (lo, hi) in boxes) s.Box(lo, hi, 0, 0, 1, 1); return s; }
                var g = new GlbWriter { Generator = "ItemModelCheck testcamps" };
                g.Node(file, mesh: g.Mesh(file, (Boxes(), g.Material("grey_" + file, PngWriter.Rgba(64, 64, (u, v) => { float l = grey + (((int)(u * 8) + (int)(v * 8)) % 2 == 0 ? 0.05f : -0.05f); return (l, l, l, 1f); })))));
                if (solid) for (int i = 0; i < boxes.Length; i++) { var s = new Shape(); s.Box(boxes[i].Lo, boxes[i].Hi, 0, 0, 1, 1); g.Node("solid_" + i, mesh: g.Mesh("solid_" + i, (s, 0))); }
                File.WriteAllBytes(Path.Combine(folder, "pieces", file + ".glb"), g.ToArray());
            }
            Vector3 V(float a, float b, float c) => new Vector3(a, b, c);
            // open to the front, one walks in
            Piece("tent", 0.75f, true, (V(-1.5f, -Below, -1.5f), V(-1.4f, 2.2f, 1.5f)), (V(1.4f, -Below, -1.5f), V(1.5f, 2.2f, 1.5f)), (V(-1.5f, -Below, -1.5f), V(1.5f, 2.2f, -1.4f)), (V(-1.6f, 2.2f, -1.6f), V(1.6f, 2.3f, 1.6f)));
            Piece("table", 0.5f, true, (V(-0.8f, -Below, -0.4f), V(0.8f, 0.8f, 0.4f)));
            Piece("pot", 0.3f, false, (V(-0.12f, 0, -0.12f), V(0.12f, 0.25f, 0.12f)));
            Piece("banner", 0.9f, true, (V(-0.06f, -Below, -0.06f), V(0.06f, 4, 0.06f)), (V(0.06f, 2.6f, -0.02f), V(1.2f, 3.8f, 0.02f)));
            Piece("chest", 0.35f, true, (V(-0.4f, -Below, -0.25f), V(0.4f, 0.6f, 0.25f)));
            Piece("hearth", 0.2f, false, (V(-0.45f, -Below, -0.45f), V(0.45f, 0.15f, 0.45f)));
            Piece("load", 0.6f, false, (V(-0.4f, -Below, -0.4f), V(0.4f, 0.8f, 0.4f)));
            string P(string id, string glb, float px, float py, float pz, float t = 0, string more = "") => FormattableString.Invariant($"{{'id': '{id}', 'glb': 'pieces/{glb}.glb', 'x': {px}, 'y': {py}, 'z': {pz}, 'turn': {t}{more}}}");
            string text = FormattableString.Invariant($@"{{
 'format': 1, 'name': '{name}', 'title': 'Grey Camp', 'room': {number}, 'kind': 'camp',
 'map': {{'scene': {scene}, 'x': {x}, 'z': {z}, 'turn': {turn}, 'radius': {radius}}},
 'pieces': [
  {P("tent", "tent", -4, 0, 3.5f, 160, ", 'blocks': 'mesh'")},
  {P("table", "table", 3.5f, 0, 3.5f, 20, ", 'blocks': 'mesh'")},
  {P("pot", "pot", 3.5f, 0.8f, 3.5f, 0, ", 'on': 'table', 'blocks': 'none'")},
  {P("banner", "banner", 0, 0, 5, 0, ", 'blocks': 'mesh'")},
  {P("hearth", "hearth", 0, 0, 0, 0, ", 'blocks': 'none'")},
  {P("chest", "chest", 5, 0, -1, 270, ", 'blocks': 'mesh'")}
 ],
 'places': [
  {{'name': 'keeper', 'x': 1.6, 'y': 0, 'z': 2, 'facing': 200}},
  {{'name': 'quest', 'x': -2, 'y': 0, 'z': -1.5, 'facing': 90}},
  {{'name': 'banner', 'x': 0, 'y': 4, 'z': 5, 'facing': 0}},
  {{'name': 'fire', 'x': 0, 'y': 0, 'z': 0, 'facing': 0}},
  {{'name': 'story_loads', 'x': -3, 'y': 0, 'z': -4.5, 'facing': 270}}
 ],
 'closed': [{{'x': 0, 'z': 0, 'width': 0.9, 'depth': 0.9}}, {{'x': -4.7, 'z': -4.5, 'width': 1.8, 'depth': 1}}],
 'lights': [
  {{'name': 'fire', 'kind': 'fire', 'x': 0, 'y': 0.15, 'z': 0, 'range': 8, 'when': {{'fire': 'burning'}}}},
  {{'name': 'lamp', 'kind': 'lamp', 'x': 3.5, 'y': 1.2, 'z': 3.5, 'range': 4, 'on': 'table'}}
 ],
 'states': [
  {{'name': 'fire', 'values': ['burning', 'cold']}},
  {{'name': 'chest', 'values': ['full', 'empty'], 'of': 'player'}}
 ],
 'triggers': [
  {{'id': 'chest', 'kind': 'chest', 'piece': 'chest', 'x': 3.8, 'y': 0, 'z': -1, 'when': {{'chest': 'full'}}, 'set': {{'chest': 'empty'}}}},
  {{'id': 'load', 'kind': 'dig', 'x': -3, 'y': 0, 'z': -4.5, 'when': {{'chest': 'empty', 'loads': ['0', '1']}}, 'set': {{'loads': '+1'}}}},
  {{'id': 'douse', 'kind': 'look', 'piece': 'hearth', 'x': 0, 'y': 0, 'z': -1.3, 'when': {{'fire': 'burning'}}, 'set': {{'fire': 'cold'}}}},
  {{'id': 'kindle', 'kind': 'look', 'piece': 'hearth', 'x': 0, 'y': 0, 'z': -1.3, 'when': {{'fire': 'cold'}}, 'set': {{'fire': 'burning'}}}}
 ],
 'stories': [
  {{'name': 'loads', 'place': 'story_loads', 'steps': [{{'step': 0, 'pieces': []}},
   {{'step': 1, 'pieces': [{P("load_1", "load", -4.3f, 0, -4.5f)}]}}, {{'step': 2, 'pieces': [{P("load_2", "load", -5.2f, 0, -4.5f, 15)}]}}]}}
 ]
}}
");
            File.WriteAllText(Path.Combine(folder, RoomModel.CampName), text.Replace('\'', '"'));
            File.WriteAllText(Path.Combine(folder, RoomPackage.Licence), "Procedural test camp, CC0. For tests only.\n");
            File.WriteAllText(Path.Combine(folder, name + ".json"), "{\"licence\": \"CC0-1.0\", \"provenance\": {\"made_with\": \"ItemModelCheck testcamps\"}}\n");
        }
    }
}

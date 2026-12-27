using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using OpenVCO.Formats;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Rooms;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>room-pictures.csv: how finely each picture of our rooms is laid out, and which are released at half size. "roompictures"
    /// measures and writes it, "roompackage" follows it, "roomcompare" proves that nothing else changed.</summary>
    sealed class RoomPictures
    {
        public const string Name = "room-pictures.csv";
        /// <summary>Pixels a metre (the median by area) from which half of them is enough; the longest side that is never halved; square
        /// metres of ground from which one walks on a picture.</summary>
        const float Fine = 256, Underfoot = 1;
        const int Small = 512;
        const string Header = "key,sha256,width,height,rooms,pixels_per_metre,ground_m2,size,reason";

        sealed class Row { public string Key = "", Sha = "", Rooms = "", Size = "full", Reason = ""; public int Width, Height; public float Density, Ground; }
        readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>();

        public static RoomPictures Read(string file = null)
        {
            var list = new RoomPictures();
            file ??= Path.Combine(AppContext.BaseDirectory, Name);
            if (File.Exists(file))
                foreach (string line in File.ReadLines(file).Skip(1).Where(l => l.Length > 0))
                {
                    var c = line.Split(',', 9);
                    list._rows[c[0]] = new Row { Key = c[0], Sha = c[1], Width = int.Parse(c[2]), Height = int.Parse(c[3]), Rooms = c[4], Density = float.Parse(c[5], CultureInfo.InvariantCulture), Ground = float.Parse(c[6], CultureInfo.InvariantCulture), Size = c[7], Reason = c[8] };
                }
            return list;
        }

        static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        /// <summary>The half-size picture where the list says so, else null. The half is the second mip level, which the graphics card draws
        /// from a little further away anyway.</summary>
        public byte[] Shrink(string key, byte[] png)
        {
            if (!_rows.TryGetValue(key, out var row)) { Console.WriteLine($"  WARN  picture {key} is not in {Name}: it stays at full size (\"roompictures\" measures it)"); return null; }
            if (row.Sha != Sha(png)) throw new FormatException($"picture {key}: another picture of that name is in {Name}");
            if (row.Size != "half") return null;
            var img = PngImage.Decode(png);
            return PngWriter.Encode(img.Width / 2, img.Height / 2, img.Levels[1]);
        }

        static IEnumerable<byte[]> Pictures(string folder, PlacesFile f) =>
            f.Pieces.Select(p => p.Glb).Append(f.Shell).Where(n => n.Length > 0).Distinct().Select(n => GlbFile.Read(File.ReadAllBytes(Path.Combine(folder, n))))
                .SelectMany(g => Enumerable.Range(0, g.Json["images"].Count).Select(g.Image)).Where(b => b != null);

        static IEnumerable<string> Folders(string root) =>
            (File.Exists(RoomModel.PlacesPath(root)) ? new[] { root } : Directory.GetDirectories(root).Where(d => File.Exists(RoomModel.PlacesPath(d))).OrderBy(d => d, StringComparer.Ordinal).ToArray());

        /// <summary>Measures the pictures of all rooms in these folders. A size decided by hand (a reason not of ours) is kept.</summary>
        public static int Measure(IEnumerable<string> roots, string outFile, string client)
        {
            var game = client == null ? null : new ResourceLocator(Path.Combine(client, "resource"));
            var before = Read(outFile);
            var after = new RoomPictures();
            var seen = new Dictionary<string, List<(float Density, float Area)>>();
            foreach (string folder in roots.SelectMany(Folders))
            {
                var room = RoomModel.Load(folder, game, null);
                foreach (var png in Pictures(folder, room.File))
                {
                    string key = SharedPictures.Key(png), sha = Sha(png);
                    if (after._rows.TryGetValue(key, out var r)) { if (r.Sha != sha) throw new FormatException("two pictures have the key " + key); }
                    else { var (w, h) = PngImage.Size(png); r = after._rows[key] = new Row { Key = key, Sha = sha, Width = w, Height = h }; seen[key] = new List<(float, float)>(); }
                    if (!r.Rooms.Split(' ').Contains(room.File.Name)) r.Rooms = (r.Rooms + " " + room.File.Name).Trim();
                }
                foreach (var part in room.Parts)
                    foreach (var s in part.Surfaces)
                    {
                        if (s.Texture == null || !s.Texture.StartsWith(RoomModel.Prefix, StringComparison.Ordinal) || !after._rows.TryGetValue(s.Texture.Substring(RoomModel.Prefix.Length), out var row)) continue;
                        for (int i = 0; i + 2 < s.Index.Count; i += 3)
                        {
                            int a = s.Index[i], b = s.Index[i + 1], c = s.Index[i + 2];
                            var cross = Vector3.Cross(part.Pos[b] - part.Pos[a], part.Pos[c] - part.Pos[a]);
                            float area = cross.Length() / 2;
                            Vector2 u = part.Uv[b] - part.Uv[a], v = part.Uv[c] - part.Uv[a];
                            float texels = Math.Abs(u.X * v.Y - u.Y * v.X) / 2 * row.Width * row.Height;
                            if (area < 1e-7f || texels <= 0) continue;
                            seen[row.Key].Add(((float)Math.Sqrt(texels / area), area));
                            var mid = (part.Pos[a] + part.Pos[b] + part.Pos[c]) / 3;
                            if (Math.Abs(cross.Y) > 1.4f * area && RoomFile.HeightOn(room.Walk, mid.X, mid.Z) is float y && Math.Abs(mid.Y - y) < 0.25f) row.Ground += area;
                        }
                    }
            }
            foreach (var row in after._rows.Values)
            {
                var all = seen[row.Key].OrderBy(x => x.Density).ToList();
                float half = all.Sum(x => x.Area) / 2, sum = 0;
                foreach (var x in all) { sum += x.Area; row.Density = x.Density; if (sum >= half) break; }
                bool fine = row.Density >= Fine && Math.Max(row.Width, row.Height) > Small;
                if (before._rows.TryGetValue(row.Key, out var old) && old.Reason.StartsWith("by hand", StringComparison.Ordinal)) { row.Size = old.Size; row.Reason = old.Reason; }
                else if (fine && row.Ground >= Underfoot) row.Reason = "one walks on it";
                else if (fine) { row.Size = "half"; row.Reason = "laid out finely"; }
            }
            var lines = after._rows.Values.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => FormattableString.Invariant($"{r.Key},{r.Sha},{r.Width},{r.Height},{r.Rooms},{r.Density:0},{r.Ground:0.0},{r.Size},{r.Reason}"));
            File.WriteAllText(outFile, Header + "\n" + string.Join("\n", lines) + "\n");
            Console.WriteLine($"{after._rows.Count} pictures, {after._rows.Values.Count(r => r.Size == "half")} at half size: {outFile}");
            return 0;
        }

        /// <summary>Every room as delivered against the packaged one, both through the game's loader: the same parts, corners and pictures,
        /// but for the pictures the list halves, which must be exactly the second level of the artist's.</summary>
        public static int Compare(IEnumerable<string> roots, string packaged, string client)
        {
            var game = client == null ? null : new ResourceLocator(Path.Combine(client, "resource"));
            var list = Read();
            int bad = 0, rooms = 0;
            foreach (string folder in roots.SelectMany(Folders))
            {
                var a = RoomModel.Load(folder, game, null);
                string to = Path.Combine(packaged, a.File.Name);
                var why = new List<string>();
                int same = 0, half = 0;
                if (!Directory.Exists(to)) why.Add("not packaged");
                else
                {
                    var b = RoomModel.Load(to, game, null);
                    if (!File.ReadAllBytes(RoomModel.PlacesPath(folder)).SequenceEqual(File.ReadAllBytes(RoomModel.PlacesPath(to)))) why.Add(Path.GetFileName(RoomModel.PlacesPath(to)) + " differs");
                    if (a.Parts.Count != b.Parts.Count) why.Add($"{a.Parts.Count} and {b.Parts.Count} parts");
                    else for (int i = 0; i < a.Parts.Count; i++)
                    {
                        var (p, o) = (a.Parts[i], b.Parts[i]);
                        if (p.Id != o.Id || !p.Pos.SequenceEqual(o.Pos) || !p.Nrm.SequenceEqual(o.Nrm) || !p.Uv.SequenceEqual(o.Uv) || p.Surfaces.Count != o.Surfaces.Count
                            || p.Surfaces.Zip(o.Surfaces, (x, y) => x.Texture == y.Texture && x.Cutout == y.Cutout && x.Soft == y.Soft && x.TwoSided == y.TwoSided && x.Glow == y.Glow && x.Tint == y.Tint && x.Index.SequenceEqual(y.Index)).Contains(false)) why.Add("part " + p.Id + " differs");
                    }
                    if (!a.Images.Keys.ToHashSet().SetEquals(b.Images.Keys)) why.Add("other pictures");
                    else foreach (var (key, img) in a.Images)
                    {
                        if (!key.StartsWith(RoomModel.Prefix, StringComparison.Ordinal)) continue;
                        bool small = list._rows.TryGetValue(key.Substring(RoomModel.Prefix.Length), out var row) && row.Size == "half";
                        var now = b.Images[key];
                        if (now.Width != img.Width >> (small ? 1 : 0) || now.Height != img.Height >> (small ? 1 : 0) || !now.Levels[0].AsSpan().SequenceEqual(img.Levels[small ? 1 : 0])) why.Add("picture " + key + " differs");
                        else if (small) half++; else same++;
                    }
                }
                rooms++;
                if (why.Count > 0) bad++;
                Console.WriteLine($"{(why.Count > 0 ? "FAIL" : "same")}  {a.File.Name}: " + (why.Count > 0 ? string.Join("; ", why.Take(5)) : $"{a.Parts.Count} parts, {same} pictures as delivered, {half} halved by the list"));
            }
            Console.WriteLine($"{rooms} rooms, {bad} differ");
            return bad > 0 || rooms == 0 ? 1 : 0;
        }
    }
}

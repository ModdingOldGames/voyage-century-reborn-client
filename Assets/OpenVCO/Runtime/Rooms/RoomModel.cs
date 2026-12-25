using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;

namespace OpenVCO.Rooms
{
    /// <summary>The triangles of one part that share a picture.</summary>
    public sealed class RoomSurface
    {
        /// <summary>Path of a 0.70 texture, a key of ours ("room/...", "itemmodel/..."), or null.</summary>
        public string Texture;
        public bool Cutout, TwoSided;
        /// <summary>Laid over what is behind it by the picture's alpha: stains.</summary>
        public bool Soft;
        public float Glow;
        /// <summary>The glow goes with the day outside (window panes).</summary>
        public bool Daylight;
        public Vector3 Tint = Vector3.One;
        public readonly List<int> Index = new List<int>();
    }

    /// <summary>One drawn thing of a room, already where it stands (x east, y up, z north): a node of the shell or a piece.</summary>
    public sealed class RoomPart
    {
        public string Id = "";
        public RoomWhen When = RoomWhen.Always;
        public readonly List<Vector3> Pos = new List<Vector3>(), Nrm = new List<Vector3>();
        /// <summary>v = 0 at the bottom, as Unity has it.</summary>
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<RoomSurface> Surfaces = new List<RoomSurface>();
        public int Triangles => Surfaces.Sum(s => s.Index.Count) / 3;
    }

    /// <summary>
    /// A room of our own read from its folder, without Unity: every drawn part in place, what one walks on, what stops the camera,
    /// the pictures, the light (baked into vertex colours like that of the 0.70 scenes, RoomLighting) and the plan for the map.
    /// The game (RoomBuilder) and the check tool's "room --view" share it. Slow; call it off the main thread.
    /// </summary>
    public sealed class RoomModel
    {
        public const string Prefix = "room/", PlacesName = "places.json";
        public const string CampName = "camp.json";

        /// <summary>The description in a folder: camp.json for a camp, else places.json.</summary>
        public static string PlacesPath(string folder)
        {
            string camp = Path.Combine(folder, CampName);
            return System.IO.File.Exists(camp) ? camp : Path.Combine(folder, PlacesName);
        }

        /// <summary>The ground of a camp's map round the camp: what its heights are counted from.</summary>
        public static List<(Vector3 A, Vector3 B, Vector3 C)> Ground(PlacesFile f, ResourceLocator game)
        {
            if (game == null) throw new FormatException("a camp needs the 0.70 map it stands on");
            float reach = f.Radius + 6;
            bool Off(float a, float b, float c, float mid) => Math.Min(a, Math.Min(b, c)) > mid + reach || Math.Max(a, Math.Max(b, c)) < mid - reach;
            return NavGrid.WalkSurface(game, f.Map).Where(t => !Off(t.A.X, t.B.X, t.C.X, f.MapX) && !Off(t.A.Z, t.B.Z, t.C.Z, f.MapZ)).ToList();
        }

        /// <summary>Longest edge of a drawn triangle (m): the light is one colour a corner.</summary>
        public const float Edge = 0.9f;
        const int MostVertices = 400000;

        public PlacesFile File;
        public RoomFile Room;
        public string Folder = "";
        public readonly List<RoomPart> Parts = new List<RoomPart>();
        public List<(Vector3 A, Vector3 B, Vector3 C)> Walk, Camera;
        public readonly Dictionary<string, PngImage> Images = new Dictionary<string, PngImage>();
        /// <summary>What could not be drawn as written; the rest of the room is there.</summary>
        public readonly List<string> Notes = new List<string>();

        public static RoomModel Load(string folder, ResourceLocator game, Func<int, ItemModel> item, int maxTexture = int.MaxValue)
        {
            var m = new RoomModel { Folder = folder, File = PlacesFile.Parse(System.IO.File.ReadAllText(PlacesPath(folder))) };
            var f = m.File;
            if (f.Problems.Count > 0) throw new FormatException(Path.GetFileName(PlacesPath(folder)) + ": " + f.Problems[0] + (f.Problems.Count > 1 ? $" (and {f.Problems.Count - 1} more)" : ""));
            var files = new Dictionary<string, GlbFile>();
            GlbFile Glb(string name)
            {
                if (files.TryGetValue(name, out var g)) return g;
                try { return files[name] = GlbFile.Read(System.IO.File.ReadAllBytes(Path.Combine(folder, name))); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { throw new FormatException(name + ": " + e.Message); }
            }
            if (f.IsCamp)
            {
                m.Walk = Ground(f, game);
                m.Camera = new List<(Vector3, Vector3, Vector3)>();
                f.PutOnMap((x, z) => RoomFile.HeightOn(m.Walk, x, z), m.Notes);
            }
            else
            {
                var hall = Glb(f.Shell);
                m.Walk = PlacesFile.Helper(hall, "walk").SelectMany(t => t).ToList();
                m.Camera = PlacesFile.Helper(hall, "camera").SelectMany(t => t).ToList();
                if (m.Walk.Count == 0) throw new FormatException(f.Shell + ": no node \"walk\"");
            }
            if (!f.IsCamp && Glb(f.Shell) is GlbFile shell) foreach (var n in shell.Nodes.Where(n => n.InScene && n.Mesh >= 0 && shell.Up(n, a => PlacesFile.IsHelper(a.Name, "shell")) != null))
                m.Add(n.Name, RoomWhen.Always, m.Read(shell, f.Shell, new[] { n }, maxTexture), v => v, v => v, game);
            foreach (var p in f.Pieces)
            {
                Vector3 At(Vector3 v) => PlacesFile.Place(p, v);
                Vector3 Turn(Vector3 v) => At(v) - At(Vector3.Zero);
                if (p.Glb.Length > 0)
                {
                    var glb = Glb(p.Glb);
                    m.Add(p.Id, p.When, m.Read(glb, p.Glb, glb.Nodes.Where(n => n.InScene && n.Mesh >= 0 && glb.Up(n, a => PlacesFile.IsHelper(a.Name, "solid")) == null), maxTexture), At, Turn, game);
                }
                else if (p.Item > 0)
                {
                    var model = item?.Invoke(p.Item);
                    if (model?.Main == null) m.Notes.Add($"piece {p.Id}: no item model {p.Item}, left out");
                    else
                    {
                        // the model of the library is shared, its pictures too
                        lock (model.Images) foreach (var i in model.Images) m.Images[i.Key] = i.Value;
                        m.Add(p.Id, p.When, model.Main, At, Turn, null);
                    }
                }
                else if (Cut(p.Game, game) is GmModel cut) m.Add(p.Id, p.When, cut, At, Turn, game, GamePiece.Of(p.Game));
                else m.Notes.Add($"piece {p.Id}: \"{p.Game}\" is not in this install, left out");
            }
            var bad = new List<string>();
            m.Room = f.Bake(Glb, p =>
            {
                if (p.Game.Length > 0) return GamePiece.Of(p.Game)?.Box;
                var part = m.Parts.Find(x => x.Id == p.Id);
                if (part == null || part.Pos.Count == 0) return null;
                // back into the piece's own frame
                var own = new RoomPiece { Turn = -p.Turn, Scale = 1 / p.Scale };
                Vector3 lo = new Vector3(float.MaxValue), hi = new Vector3(float.MinValue);
                foreach (var v in part.Pos) { var o = PlacesFile.Place(own, v - p.At); lo = Vector3.Min(lo, o); hi = Vector3.Max(hi, o); }
                return (lo, hi);
            }, bad);
            m.Notes.AddRange(bad);
            // a camp has the one light of its place, no lamps in its corners
            if (!f.IsCamp) foreach (var part in m.Parts) Subdivide(part);
            int all = m.Parts.Sum(p => p.Pos.Count);
            if (all > MostVertices) throw new FormatException($"{all} vertices, more than a room may have ({MostVertices})");
            return m;
        }

        /// <summary>Where a released room keeps its pictures, one file for each: most pieces share them.</summary>
        public const string Pictures = "pictures/";

        /// <summary>The name of a picture by what is in it.</summary>
        public static string PictureKey(byte[] bytes)
        {
            uint h = 2166136261, k = 5381;
            foreach (byte b in bytes) { h = (h ^ b) * 16777619; k = k * 33 + b; }
            return h.ToString("x8") + k.ToString("x8");
        }

        /// <summary>The file of a picture the .glb only names ("pictures/&lt;key&gt;.png"), or null.</summary>
        public static string PictureFile(GlbFile glb, int image)
        {
            string uri = glb.Json["images"][image]["uri"].Text("");
            return uri.Length == Pictures.Length + 20 && uri.StartsWith(Pictures, StringComparison.Ordinal) && uri.EndsWith(".png", StringComparison.Ordinal)
                && uri.Skip(Pictures.Length).Take(16).All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f') ? uri : null;
        }

        /// <summary>The bytes of a picture, out of the .glb or out of the room's own folder of pictures.</summary>
        static byte[] Picture(string folder, GlbFile glb, int image)
        {
            if (glb.Image(image) is byte[] inside) return inside;
            string file = PictureFile(glb, image) ?? throw new FormatException("a picture is neither in the file nor in " + Pictures);
            try { return System.IO.File.ReadAllBytes(Path.Combine(folder, file)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new FormatException(file + ": " + e.Message); }
        }

        GmModel Read(GlbFile glb, string file, IEnumerable<GlbNode> nodes, int maxTexture) => GlbModels.Convert(glb, nodes, Array.Empty<GlbNode>(), image =>
        {
            byte[] bytes;
            // the same picture in several files is held once
            string key;
            if (PictureFile(glb, image) is string named && Images.ContainsKey(key = Prefix + File.Name + "/" + named.Substring(Pictures.Length, 16))) return key;
            try { bytes = Picture(Folder, glb, image); }
            catch (FormatException e) { throw new FormatException(file + ": " + e.Message); }
            key = Prefix + File.Name + "/" + PictureKey(bytes);
            if (!Images.ContainsKey(key))
                try { Images[key] = PngImage.Decode(bytes).Fit(maxTexture); }
                catch (FormatException e) { throw new FormatException(file + ": " + e.Message); }
            return key;
        });

        /// <summary>A 0.70 piece out of the player's own files, or null.</summary>
        static GmModel Cut(string id, ResourceLocator game)
        {
            var g = GamePiece.Of(id);
            string path = g == null ? null : game?.FindModel(g.Model);
            return path == null ? null : SeatProps.Cut(GmModel.Load(path), new SeatProp(g.Id, "piece", g.Model, string.Join(";", g.Textures), g.Center, g.Size, g.Turn, 1f, 0f, 0f));
        }

        void Add(string id, RoomWhen when, GmModel gm, Func<Vector3, Vector3> at, Func<Vector3, Vector3> turn, ResourceLocator game, GamePiece cut = null)
        {
            var part = new RoomPart { Id = id, When = when };
            foreach (var obj in gm.Objects)
            {
                if (obj.TriangleCount == 0 || !obj.IsVisible) continue;
                var b = gm.Buffers[obj.BufferIndex];
                var gmat = obj.MaterialIndex >= 0 && obj.MaterialIndex < gm.Materials.Length ? gm.Materials[obj.MaterialIndex] : null;
                int t = gmat?.DiffuseTexture ?? -1;
                string picture = t >= 0 && t < gm.Textures.Length ? gm.Textures[t] : null;
                var s = new RoomSurface();
                if (cut != null)
                {
                    s.Texture = picture == null ? null : game.FindTexture(picture, cut.Textures, cut.Model.Substring(0, cut.Model.LastIndexOf('/')));
                    s.Cutout = s.TwoSided = true; // as 0.70 draws its scenery
                }
                else
                {
                    string name = gmat == null ? "" : GlbModels.PlainName(gmat);
                    s.TwoSided = gmat == null || !GlbModels.OneSided(gmat);
                    s.Texture = picture;
                    s.Soft = gmat != null && GlbModels.Soft(gmat);
                    s.Cutout = picture != null && Images.TryGetValue(picture, out var img) && img.HasCutout;
                    File.Materials.TryGetValue(name, out var own);
                    if (own != null) { s.Tint = own.Tint; s.Glow = own.Glow; s.Daylight = own.Daylight; }
                    if (game != null && own != null && own.Texture.Length > 0)
                    {
                        string file = own.Texture.Replace('\\', '/');
                        int cutAt = file.LastIndexOf('/');
                        string found = game.FindTexture(file.Substring(cutAt + 1), new[] { cutAt > 0 ? file.Substring(0, cutAt) : "" });
                        if (found != null) { s.Texture = found; s.Cutout = own.Cutout; }
                        else Notes.Add($"material {name}: no {own.Texture} in this install, its own picture is shown");
                    }
                }
                int first = part.Pos.Count;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    part.Pos.Add(at(b.Positions[v]));
                    var n = turn(b.Normals.Length > v ? b.Normals[v] : Vector3.UnitY);
                    part.Nrm.Add(n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : Vector3.UnitY);
                    var uv = b.UVs.Length > 0 && b.UVs[0].Length > v ? b.UVs[0][v] : Vector2.Zero;
                    part.Uv.Add(new Vector2(uv.X, 1 - uv.Y));
                }
                for (int i = obj.FirstTriangle * 3; i < (obj.FirstTriangle + obj.TriangleCount) * 3; i++) s.Index.Add(first + gm.Indices[i]);
                part.Surfaces.Add(s);
            }
            Parts.Add(part);
        }

        /// <summary>Cuts long edges in halves until none is longer than <see cref="Edge"/>. An edge is cut by its length alone, so the
        /// triangles on both sides of it stay together, also those of different parts.</summary>
        public static void Subdivide(RoomPart part, float edge = Edge)
        {
            for (int round = 0; round < 8; round++)
            {
                bool any = false;
                var middle = new Dictionary<(int, int), int>();
                bool Long(int a, int b) => Vector3.DistanceSquared(part.Pos[a], part.Pos[b]) > edge * edge * 1.0001f;
                int Mid(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (middle.TryGetValue(key, out int m)) return m;
                    part.Pos.Add((part.Pos[a] + part.Pos[b]) / 2);
                    var n = part.Nrm[a] + part.Nrm[b];
                    part.Nrm.Add(n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : part.Nrm[a]);
                    part.Uv.Add((part.Uv[a] + part.Uv[b]) / 2);
                    return middle[key] = part.Pos.Count - 1;
                }
                foreach (var s in part.Surfaces)
                {
                    var old = s.Index.ToArray();
                    s.Index.Clear();
                    void Tri(int a, int b, int c) { s.Index.Add(a); s.Index.Add(b); s.Index.Add(c); }
                    for (int i = 0; i + 2 < old.Length; i += 3)
                    {
                        int a = old[i], b = old[i + 1], c = old[i + 2];
                        bool ab = Long(a, b), bc = Long(b, c), ca = Long(c, a);
                        if (!ab && !bc && !ca) { Tri(a, b, c); continue; }
                        any = true;
                        if (ab && bc && ca) { int x = Mid(a, b), y = Mid(b, c), z = Mid(c, a); Tri(a, x, z); Tri(x, b, y); Tri(z, y, c); Tri(x, y, z); continue; }
                        // turn it until the first edge is long and the last is not
                        while (!(ab && !ca)) { (a, b, c) = (b, c, a); (ab, bc, ca) = (bc, ca, ab); }
                        int m = Mid(a, b);
                        if (!bc) { Tri(a, m, c); Tri(m, b, c); }
                        else { int y = Mid(b, c); Tri(a, m, y); Tri(m, b, y); Tri(a, y, c); }
                    }
                }
                if (!any || part.Pos.Count > MostVertices) return;
            }
        }
    }
}

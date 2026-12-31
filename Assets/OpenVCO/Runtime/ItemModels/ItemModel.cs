using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;

namespace OpenVCO.ItemModels
{
    /// <summary>One delivered model folder, "&lt;id&gt;_&lt;slug&gt;", and what its .json says. Nothing of the mesh is read yet.</summary>
    public sealed class ItemModelInfo
    {
        public int Id;
        public ItemModelKind Kind;
        public string Folder, Glb, JsonFile;
        public JsonValue Json;
        /// <summary>Why the .json could not be read (null: fine).</summary>
        public string JsonError;
        /// <summary>The 0.70 model drawn when this one cannot be ("fallback_070_model"), 0 when the .json names none.</summary>
        public int Fallback;
        /// <summary>The empty sheath of an off-hand blade: it hangs at the belt, only beside its blade, and has no 0.70 stand-in.</summary>
        public bool IsSheath => Kind == ItemModelKind.Weapon && Json["slot"].Text("") == "Belt";
        /// <summary>A prop that hangs on a wall ("mount": "wall"): its origin is the middle of its back at the lower edge, and it
        /// stays at the height the server gives instead of standing on the ground.</summary>
        public bool Wall => Kind == ItemModelKind.Prop && Json["mount"].Text("") == "wall";

        static readonly Regex FolderName = new Regex(@"^(\d{7})(_.*)?$");

        /// <summary>The model folders of a delivery or of StreamingAssets/ItemModels: directly inside, in ships/, props/, sails/, figureheads/ and packanimals/.
        /// Animals may also come as a delivery sorts them, in animals/ or packanimals/: one folder per model there or one level deeper
        /// (animals/packs/&lt;id&gt;_&lt;slug&gt;/), or the files of several models flat in one folder (packanimals/packs/&lt;id&gt;.glb).</summary>
        public static List<ItemModelInfo> Scan(string root)
        {
            var list = new List<ItemModelInfo>();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return list;
            foreach (string parent in new[] { root, Path.Combine(root, "ships"), Path.Combine(root, "props"), Path.Combine(root, "sails"), Path.Combine(root, "figureheads"), Path.Combine(root, "packanimals") })
                if (Directory.Exists(parent))
                    foreach (string dir in Directory.GetDirectories(parent).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                        if (Read(dir) is ItemModelInfo info) list.Add(info);
            foreach (string parent in new[] { Path.Combine(root, "animals"), Path.Combine(root, "packanimals") })
                if (Directory.Exists(parent))
                    foreach (string dir in Directory.GetDirectories(parent).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                        if (Read(dir) is ItemModelInfo own) { if (Path.GetFileName(parent) == "animals") list.Add(own); }
                        else
                        {
                            foreach (string deeper in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                                if (Read(deeper) is ItemModelInfo info) list.Add(info);
                            foreach (string glb in Directory.GetFiles(dir, "*.glb").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                                if (Read(dir, Path.GetFileNameWithoutExtension(glb)) is ItemModelInfo info) list.Add(info);
                        }
            return list;
        }

        /// <summary>One folder, or null when its name does not start with one of our ids.</summary>
        public static ItemModelInfo Read(string dir)
        {
            return Read(dir, Path.GetFileName(dir.TrimEnd('/', '\\')));
        }

        static ItemModelInfo Read(string dir, string name)
        {
            var match = FolderName.Match(name);
            if (!match.Success) return null;
            int id = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var info = new ItemModelInfo { Id = id, Kind = ItemModelIds.Kind(id), Folder = dir };
            if (info.Kind == ItemModelKind.None) return null;
            info.Glb = First(dir, name + ".glb", id + ".glb");
            info.JsonFile = First(dir, name + ".json", id + ".json");
            try { if (File.Exists(info.JsonFile)) info.Json = JsonValue.Parse(File.ReadAllText(info.JsonFile)); else info.JsonError = Path.GetFileName(info.JsonFile) + " is missing"; }
            catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { info.JsonError = Path.GetFileName(info.JsonFile) + ": " + e.Message; }
            info.Fallback = info.Json["fallback_070_model"].Int();
            return info;
        }

        /// <summary>"&lt;id&gt;_&lt;slug&gt;": the folder's name, or for a model that lies flat beside others one made from its .json's name.</summary>
        public string Name
        {
            get
            {
                string name = Path.GetFileName(Folder.TrimEnd('/', '\\'));
                if (FolderName.IsMatch(name)) return name;
                var words = Regex.Matches(Json["name"].Text("").ToLowerInvariant(), "[a-z0-9]+").Cast<Match>().Select(m => m.Value).Take(5).ToArray();
                return Id + "_" + (words.Length > 0 ? string.Join("-", words) : "model");
            }
        }

        static string First(string dir, string a, string b)
        {
            string p = Path.Combine(dir, a), q = Path.Combine(dir, b);
            return !File.Exists(p) && File.Exists(q) ? q : p;
        }

        public string Texture(int dye) => Path.Combine(Folder, "textures", Id + (dye > 0 ? "_c" + dye : "") + ".png");
        /// <summary>How a .glb names the picture of <see cref="Texture"/>(0) instead of holding a second copy.</summary>
        public string OwnPicture => "textures/" + Id + ".png";
        /// <summary>The pictures ready for the graphics card, see <see cref="TexturePack"/>.</summary>
        public string Pack => Path.Combine(Folder, Id + TexturePack.Extension);
        public string Side(string suffix) => Path.Combine(Folder, Id + suffix + ".glb");
        /// <summary>The leather swatch laid over the grafted hands ("hands": {"glove_texture"}), in textures/ or beside the
        /// .glb, its _c1.png ... for the dyes; null when the .json names none.</summary>
        public string Glove(int dye)
        {
            string name = Path.GetFileName(Json["hands"]["glove_texture"].Text(""));
            if (string.IsNullOrEmpty(name)) return null;
            if (dye > 0) name = Path.GetFileNameWithoutExtension(name) + "_c" + dye + Path.GetExtension(name);
            string inside = Path.Combine(Folder, "textures", name), beside = Path.Combine(Folder, name);
            return File.Exists(inside) || !File.Exists(beside) ? inside : beside;
        }
    }

    /// <summary>A mast of one of our ships with the yards on it.</summary>
    public sealed class ShipMast
    {
        public string Name;
        /// <summary>1 fore, 2 main, 3 mizzen (the K digit of 2211KNN).</summary>
        public int Step;
        public GmModel Model;
        public readonly List<(string Label, GmModel Model)> Yards = new List<(string, GmModel)>();
    }

    /// <summary>A model read into the 0.70 form. Built on a worker thread; no Unity types.</summary>
    public sealed class ItemModel
    {
        public ItemModelInfo Info;
        public int Id => Info.Id;
        /// <summary>Weapon, hat, body or prop mesh, or the ship's hull.</summary>
        public GmModel Main;
        /// <summary>A hat's crown, for the hair under it; null for anything else and for a hat that wants the hair left alone
        /// ("tuck_hair": false). With "hide_hair": true no hair comes out of it at all, for a closed hood.</summary>
        public HairTuck Tuck;
        /// <summary>A body without its own hands, when the wearer's 0.70 hands are to be drawn instead ("graft_070", see
        /// <see cref="HandGraft"/>); null when it keeps its own. <see cref="Main"/> always has them.</summary>
        public GmModel Handless;
        /// <summary>With "forearm_070" the wearer's 0.70 arm is drawn from the finger tips up to this height (the upper end of our
        /// own hands' material, inside the sleeve); 0: the hand alone.</summary>
        public float ForearmTop;
        /// <summary>A weapon's separate additive glow mesh (node "effect"), or null.</summary>
        public GmModel Effect;
        /// <summary>A pack animal's things by the bone each part hangs on (nodes "bone_33" ...), in the bind space of its 0.70 body;
        /// Joint is the name of the node where it is no number ("back", "chest"): a joint of an animal of our own.</summary>
        public readonly List<(int Bone, string Joint, GmModel Model)> Pieces = new List<(int, string, GmModel)>();
        /// <summary>The skeleton and clips of an animal of our own, else null.</summary>
        public OwnRig Rig;
        public readonly List<ShipMast> Masts = new List<ShipMast>();
        /// <summary>Sails the modeller built as meshes (nodes "sail..."), drawn with the ship's sail cloth, or null.</summary>
        public GmModel Sails;
        public GmModel Oars, Seafoam;
        public Skeleton OarSkeleton;
        public AniFile OarClips;
        /// <summary>Decoded pictures by texture name (<see cref="Key"/>).</summary>
        public readonly Dictionary<string, PngImage> Images = new Dictionary<string, PngImage>();
        /// <summary>Pictures larger than this are read at half size ("HD textures: No"); <see cref="UsePacks"/>: read from
        /// <see cref="TexturePack"/>s (the game; the check tool wants the PNGs). <see cref="Unpack"/>: the graphics card cannot
        /// read BC7, so the processor decodes it. Set by the library on the main thread.</summary>
        public static volatile int MaxTexture = int.MaxValue;
        public static volatile bool UsePacks, Unpack;
        /// <summary>The texture the dye variants replace; the others (hands, railings) keep their own.</summary>
        public string DyedTexture;

        public string Key(string file, int image) => ItemModelIds.Prefix + Id + "/" + file + image;

        /// <summary>The texture name of a part in a dye: the variant's when it exists, else the undyed one.</summary>
        public string Dyed(string texture, int dye) => dye > 0 && texture == DyedTexture && Images.ContainsKey(texture + "@" + dye) ? texture + "@" + dye : texture;

        public IEnumerable<GmModel> Models()
        {
            if (Main != null) yield return Main;
            if (Effect != null) yield return Effect;
            foreach (var m in Masts) { if (m.Model != null) yield return m.Model; foreach (var y in m.Yards) yield return y.Model; }
            if (Sails != null) yield return Sails;
            if (Oars != null) yield return Oars;
        }

        public static readonly Regex MastName = new Regex(@"^2211([1-9])(\d\d)$"), YardName = new Regex(@"^(2211[1-9]\d\d)_(rey\d+_\d+)$", RegexOptions.IgnoreCase);

        /// <summary>Reads the model; throws with a reason a modeller understands when it cannot be drawn as it should.</summary>
        public static ItemModel Load(ItemModelInfo info)
        {
            var m = new ItemModel { Info = info };
            if (info.Kind == ItemModelKind.Sail)
            {
                var png = File.Exists(info.Texture(0)) ? File.ReadAllBytes(info.Texture(0)) : null;
                m.Images[m.Key("", 0)] = m.Picture("0", png?.Length ?? -1, () => png);
                m.DyedTexture = m.Key("", 0); // "dyes" 1 and 2 are the cloth with the badge, front and back (ShipFactory)
                return m;
            }
            if (!File.Exists(info.Glb)) throw new FormatException(Path.GetFileName(info.Glb) + " is missing");
            var glb = GlbFile.Read(File.ReadAllBytes(info.Glb));
            var joints = GlbModels.Joints(glb);
            var meshes = glb.Nodes.Where(n => n.InScene && n.Mesh >= 0).ToList();
            var labels = glb.Nodes.Where(n => GlbModels.IsLabel(glb, n, joints)).ToList();
            if (meshes.Count == 0) throw new FormatException("no mesh in the file");
            Func<int, string> name = image => m.Key("", image);
            if (info.Kind == ItemModelKind.Ship) m.LoadShip(glb, meshes, labels, name);
            else
            {
                bool body = info.Kind == ItemModelKind.Body;
                var glow = info.Kind == ItemModelKind.Weapon ? meshes.Where(n => glb.Up(n, a => a.Name.Equals("effect", StringComparison.OrdinalIgnoreCase)) != null).ToList() : new List<GlbNode>();
                if (body && meshes.Any(n => n.Skin < 0)) throw new FormatException("mesh " + meshes.First(n => n.Skin < 0).Name + " is not skinned to the rig");
                if (info.Kind == ItemModelKind.Pack && OwnRig.Is(info))
                {
                    if (meshes.Any(n => n.Skin < 0)) throw new FormatException("mesh " + meshes.First(n => n.Skin < 0).Name + " is not skinned to the skeleton");
                    m.Rig = OwnRig.Read(glb, info.Json);
                    var bones = OwnRig.JointsOf(glb);
                    m.Main = GlbModels.Convert(glb, meshes, labels, name, n => bones.IndexOf(n));
                }
                else m.Main = GlbModels.Convert(glb, meshes.Except(glow), labels, name, body ? n => { int b = GlbModels.BoneOf(n.Name); return b < 26 ? b : -1; } : (Func<GlbNode, int>)null);
                if (info.Kind == ItemModelKind.Pack && m.Rig == null)
                    foreach (var part in meshes.GroupBy(n => GlbModels.BoneOf(n.Name.Replace("_", "")) is int b && b >= 0 ? (b, "") : info.Json["bone"].IsNumber ? (info.Json["bone"].Int(), "") : (0, n.Name)))
                        m.Pieces.Add((part.Key.Item1, part.Key.Item2, GlbModels.Convert(glb, part, Array.Empty<GlbNode>(), name)));
                if (glow.Count > 0) m.Effect = GlbModels.Convert(glb, glow, Array.Empty<GlbNode>(), name);
            }
            m.CheckSize();
            if (info.Kind == ItemModelKind.Hat && (info.Json["tuck_hair"].Bool(true) || info.Json["hide_hair"].Bool())) m.Tuck = new HairTuck(m.Main, info.Json["band"].IsNumber ? info.Json["band"].Float() : (float?)null, info.Json["hide_hair"].Bool());
            if (info.Kind == ItemModelKind.Body && info.Json["hands"]["graft_070"].Bool()) m.Handless = WithoutHands(m.Main, info.Json["hands"]["material"].Text(""));
            if (m.Handless != null && info.Json["hands"]["forearm_070"].Bool() && info.Glove(0) == null)
                m.ForearmTop = Math.Min(HandGraft.ArmTop(info.Id), m.Main.Objects.Except(m.Handless.Objects).Max(o => m.Main.ObjectTriangles(o).Max(t => { var p = m.Main.Buffers[o.BufferIndex].Positions; return Math.Max(p[t.Item1].Y, Math.Max(p[t.Item2].Y, p[t.Item3].Y)); })));
            m.ReadImages(glb, "");
            m.DyedTexture = MainTexture(m.Main);
            return m;
        }

        /// <summary>The body without the objects of the hands' material; null when there are none, or nothing else.</summary>
        static GmModel WithoutHands(GmModel gm, string material)
        {
            bool Hand(GmObject o) => material.Length > 0 ? gm.Materials[o.MaterialIndex].Name.StartsWith(material, StringComparison.OrdinalIgnoreCase) : IsSkin(gm.Materials[o.MaterialIndex].Name);
            var rest = gm.Objects.Where(o => !Hand(o)).ToArray();
            if (rest.Length == 0 || rest.Length == gm.Objects.Length) return null;
            return new GmModel { Textures = gm.Textures, Materials = gm.Materials, Buffers = gm.Buffers, Indices = gm.Indices, Labels = gm.Labels, Objects = rest, BoundsCenter = gm.BoundsCenter, BoundsSize = gm.BoundsSize, BoundsRadius = gm.BoundsRadius };
        }

        void LoadShip(GlbFile glb, List<GlbNode> meshes, List<GlbNode> labels, Func<int, string> name)
        {
            // the part a node belongs to: the nearest yard, mast or sail above it, else the hull
            GlbNode Owner(GlbNode n) => glb.Up(n, a => YardName.IsMatch(a.Name) || MastName.IsMatch(a.Name) || (a.Mesh >= 0 && a.Name.StartsWith("sail", StringComparison.OrdinalIgnoreCase)));
            var byOwner = meshes.ToLookup(Owner);
            var labelsOf = labels.ToLookup(l => { var o = Owner(l); return o != null && o.Name.StartsWith("sail", StringComparison.OrdinalIgnoreCase) ? null : o; });
            var hull = byOwner[null].ToList();
            if (hull.Count == 0) throw new FormatException("no hull mesh in the file");
            Main = GlbModels.Convert(glb, hull, labelsOf[null].Where(l => !MastName.IsMatch(l.Name) && !YardName.IsMatch(l.Name)), name);
            var owners = glb.Nodes.Where(n => n.InScene).ToList();
            foreach (var node in owners.Where(n => MastName.IsMatch(n.Name)))
            {
                int k = MastName.Match(node.Name).Groups[1].Value[0] - '0';
                Masts.Add(new ShipMast { Name = node.Name, Step = k <= 3 ? 1 : k <= 6 ? 2 : 3, Model = GlbModels.Convert(glb, byOwner[node], labelsOf[node].Where(l => l != node), name) });
            }
            foreach (var node in owners.Where(n => YardName.IsMatch(n.Name)))
            {
                var match = YardName.Match(node.Name);
                var mast = Masts.Find(x => x.Name == match.Groups[1].Value) ?? throw new FormatException($"yard {node.Name} has no mast {match.Groups[1].Value}");
                mast.Yards.Add((match.Groups[2].Value, GlbModels.Convert(glb, byOwner[node], labelsOf[node].Where(l => l != node), name)));
            }
            var sails = meshes.Where(n => Owner(n) is GlbNode o && o.Mesh >= 0 && o.Name.StartsWith("sail", StringComparison.OrdinalIgnoreCase)).ToList();
            if (sails.Count > 0) Sails = GlbModels.Convert(glb, sails, Array.Empty<GlbNode>(), name);
            string oars = Info.Side("m"), foam = Info.Side("f");
            if (File.Exists(oars))
            {
                var g = GlbFile.Read(File.ReadAllBytes(oars));
                if (g.Json["skins"].Count == 0) throw new FormatException(Path.GetFileName(oars) + ": the oars are not skinned");
                var bones = GlbModels.SkinJoints(g);
                Oars = GlbModels.Convert(g, g.Nodes.Where(n => n.InScene && n.Mesh >= 0), Array.Empty<GlbNode>(), i => Key("m", i), n => bones.IndexOf(n));
                (OarSkeleton, OarClips) = GlbModels.Oars(g);
                ReadImages(g, "m");
            }
            if (File.Exists(foam))
            {
                var g = GlbFile.Read(File.ReadAllBytes(foam));
                Seafoam = GlbModels.Convert(g, g.Nodes.Where(n => n.InScene && n.Mesh >= 0), Array.Empty<GlbNode>(), i => Key("f", i));
            }
        }

        /// <summary>A model of the wrong unit (centimetres, inches) is refused: the 0.70 model is right, a 90 m sword is not.</summary>
        void CheckSize()
        {
            var s = Main.BoundsSize;
            float size = Math.Max(s.X, Math.Max(s.Y, s.Z));
            var (lo, hi) = Info.Kind == ItemModelKind.Weapon ? (0.15f, 4f) : Info.Kind == ItemModelKind.Hat ? (0.08f, 1.5f) : Info.Kind == ItemModelKind.Carried ? (0.3f, 2.5f)
                : Info.Kind == ItemModelKind.Body ? (1.2f, 2.6f) : Info.Kind == ItemModelKind.Ship ? (4f, 150f) : Info.Kind == ItemModelKind.Figurehead ? (0.8f, 5f) : Info.Kind == ItemModelKind.Pack ? (0.1f, 3f) : (0.1f, 40f);
            if (size < lo || size > hi) throw new FormatException(FormattableString.Invariant($"it is {size:0.###} m long, which cannot be a {Info.Kind.ToString().ToLowerInvariant()}: check the export scale"));
        }

        /// <summary>The texture with the most garment on it: the one a dye replaces. Skin counts for nothing.</summary>
        public static string MainTexture(GmModel gm)
        {
            var tris = new Dictionary<string, int>();
            foreach (var o in gm.Objects)
            {
                var mat = gm.Materials[o.MaterialIndex];
                if (mat.DiffuseTexture < 0) continue;
                bool skin = IsSkin(mat.Name);
                string t = gm.Textures[mat.DiffuseTexture];
                tris[t] = (tris.TryGetValue(t, out int n) ? n : 0) + (skin ? 0 : o.TriangleCount);
            }
            return tris.Count == 0 ? null : tris.OrderByDescending(p => p.Value).First().Key;
        }

        /// <summary>Bare skin of a body besides the hands (the chest in an open shirt) may be a material of its own at this size.</summary>
        public const int SkinTexture = 512;

        /// <summary>What is wrong with the materials of a body, or null: a garment, the hands, and with a third one bare skin that
        /// is not the hands. <paramref name="hands"/> is hands.material of the .json: when it is empty, every skin counts as hands
        /// (<see cref="WithoutHands"/>), and the chest would be left out with them.</summary>
        public static string BodyMaterialFault(string hands, IReadOnlyList<(string Name, string Texture, int Size)> materials, string dyed)
        {
            if (materials.Count <= 2) return null;
            if (materials.Count > 3) return materials.Count + " materials";
            if (string.IsNullOrEmpty(hands)) return "hands.material is empty: with a third material it has to name the hands";
            if (materials.Count(m => m.Name.StartsWith(hands, StringComparison.OrdinalIgnoreCase)) != 1) return $"hands.material \"{hands}\" is not exactly one of the three";
            var rest = materials.Where(m => !m.Name.StartsWith(hands, StringComparison.OrdinalIgnoreCase)).ToList();
            var skin = rest.Where(m => m.Name.IndexOf("skin", StringComparison.OrdinalIgnoreCase) >= 0 && m.Name.IndexOf("hand", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (skin.Count != 1 || rest.Count(m => IsSkin(m.Name)) != 1) return "besides the garment and the hands only one more is allowed, with \"skin\" in its name";
            if (skin[0].Texture == dyed) return $"\"{skin[0].Name}\" shares the garment's texture, so a dye would colour it";
            return skin[0].Size > SkinTexture ? $"the texture of \"{skin[0].Name}\" is {skin[0].Size} px, at most {SkinTexture}" : null;
        }

        /// <summary>A material that keeps its colour in every dye: the hands and other bare skin.</summary>
        public static bool IsSkin(string material) => material.IndexOf("skin", StringComparison.OrdinalIgnoreCase) >= 0 || material.IndexOf("hand", StringComparison.OrdinalIgnoreCase) >= 0;

        void ReadImages(GlbFile glb, string file)
        {
            foreach (var gm in Models())
            {
                foreach (var o in gm.Objects)
                {
                    if (gm == Sails) continue; // drawn with the ship's cloth
                    var mat = gm.Materials[o.MaterialIndex];
                    if (mat.DiffuseTexture < 0) throw new FormatException($"material \"{mat.Name}\" has no base colour texture");
                }
                foreach (string t in gm.Textures)
                {
                    if (Images.ContainsKey(t) || !t.StartsWith(Key(file, 0).TrimEnd('0'), StringComparison.Ordinal)) continue;
                    if (!int.TryParse(t.Substring(t.LastIndexOf('/') + 1 + file.Length), out int image)) continue;
                    if (SharedPictures.Named(glb, image) is string shared) { Images[t] = SharedPictures.Read(Shared(shared), MaxTexture); continue; }
                    var bytes = TexturePack.Own(Info, glb, image);
                    if (bytes == null && glb.Json["images"][image]["uri"].Text("").IndexOf(TexturePack.Extension + "#", StringComparison.Ordinal) < 0) throw new FormatException("a texture is not embedded in the .glb");
                    Images[t] = Picture(file + image, bytes?.Length ?? -1, () => bytes);
                }
            }
        }

        /// <summary>The pictures lie beside the model folders; a pack of an animal lies one folder deeper (packanimals/).</summary>
        string Shared(string name)
        {
            string root = Path.GetDirectoryName(Path.GetFullPath(Info.Folder).TrimEnd('/', '\\'));
            return Path.Combine(Info.Kind == ItemModelKind.Pack && Path.GetFileName(root) == "packanimals" ? Path.GetDirectoryName(root) : root, name);
        }

        /// <summary>A picture from the pack when that was made from this PNG, else from the PNG. Throws a FormatException that
        /// names the file when neither can be read (a finished build has no PNGs).</summary>
        PngImage Picture(string name, int length, Func<byte[]> png)
        {
            string why = null;
            if (UsePacks)
            {
                try
                {
                    if (TexturePack.Open(Info.Pack)?.Read(name, length, MaxTexture) is PngImage img) return Unpack ? img.Unpacked() : img;
                    why = File.Exists(Info.Pack) ? "no picture " + name : "the file is missing";
                }
                catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { why = e.Message; }
            }
            var bytes = png();
            if (bytes == null) throw new FormatException($"{Path.GetFileName(Info.Pack)}: {why ?? "the picture is only in this file"} (Repair in the launcher brings the file back)");
            var full = PngImage.Decode(bytes);
            return full.Fit(PngImage.Most(full.FullSize, MaxTexture));
        }

        /// <summary>Reads a picture of a loaded model once more, after <see cref="MaxTexture"/> changed. Null when it cannot be
        /// read, and for a glove, which is put together from two pictures and never larger than 0.70's.</summary>
        public PngImage ReadAgain(string key)
        {
            string name = key.Substring(key.LastIndexOf('/') + 1);
            if (name.StartsWith("glove", StringComparison.Ordinal)) return null;
            try
            {
                PngImage img;
                int at = name.IndexOf('@');
                if (at >= 0) img = Picture(name.Substring(at), -1, () => File.Exists(Info.Texture(int.Parse(name.Substring(at + 1)))) ? File.ReadAllBytes(Info.Texture(int.Parse(name.Substring(at + 1)))) : null);
                else
                {
                    bool oars = name[0] == 'm';
                    if (Info.Kind == ItemModelKind.Sail) img = Picture(name, -1, () => File.Exists(Info.Texture(0)) ? File.ReadAllBytes(Info.Texture(0)) : null);
                    else
                    {
                        var glb = GlbFile.Read(File.ReadAllBytes(oars ? Info.Side("m") : Info.Glb));
                        int image = int.Parse(oars ? name.Substring(1) : name);
                        img = SharedPictures.Named(glb, image) is string shared ? SharedPictures.Read(Shared(shared), MaxTexture) : Picture(name, -1, () => TexturePack.Own(Info, glb, image));
                    }
                }
                lock (Images) Images[key] = img;
                return img;
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        /// <summary>Decodes a dye variant (textures/&lt;id&gt;_c&lt;n&gt;.png) unless it is there already. False: the file does not
        /// exist or is damaged, and the model keeps its own colour.</summary>
        public bool LoadDye(int dye, out string error)
        {
            error = null;
            if (dye <= 0 || DyedTexture == null) return true;
            string key = DyedTexture + "@" + dye;
            lock (Images) if (Images.ContainsKey(key)) return true;
            string path = Info.Texture(dye);
            bool loose = File.Exists(path);
            if (!loose && !File.Exists(Info.Pack)) { error = Path.GetFileName(path) + " is missing"; return false; }
            try
            {
                var img = Picture("@" + dye, loose ? (int)new FileInfo(path).Length : -1, () => loose ? File.ReadAllBytes(path) : null);
                lock (Images) Images[key] = img;
                return true;
            }
            catch (Exception e) when (e is FormatException || e is IOException) { error = Path.GetFileName(path) + ": " + e.Message; return false; }
        }
    }
}

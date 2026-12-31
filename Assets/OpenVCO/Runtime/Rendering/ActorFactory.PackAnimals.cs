using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
using UnityEngine;
using SN = System.Numerics;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// The pack animals (docs/design/packanimal.md in the server repository). Donkey and mule are the body of 0.70's zebra with a
    /// coat, ears and a tail of ours; the horse (4998193) is all our own, with its own
    /// skeleton and clips (ItemModels/OwnRig). Only where that model is missing it is the horse of 0.70's carriage without the
    /// carriage, moved by the zebra's clips, carried over bone by bone. Saddle, side packs and roll are models of ours, hung
    /// on the bones of the back and the chest. Everything of 0.70 is read from the player's own install.
    /// </summary>
    public sealed partial class ActorFactory
    {
        const int ZebraBody = 3205096, CarriageHorse = 3300023, HorseObject = 1;

        readonly HashSet<int> _noPacks = new HashSet<int>();
        readonly Dictionary<string, Task<ActorData>> _packAnimals = new Dictionary<string, Task<ActorData>>();

        /// <summary>How large the zebra's body is drawn for a donkey and a mule (87 % of it); an animal of our own has its size from its file.</summary>
        public static float PackAnimalScale(string kind) => kind == "mule" ? 1.08f : kind == "donkey" ? 0.94f : 1f;

        /// <summary>Metres the middle of the horse lies before its origin: that one is the carriage's, behind its tail.</summary>
        public const float PackHorseAhead = 1.7f;

        /// <summary>The shape of an animal: what the .json of its coat gives under "walk", else the numbers here.</summary>
        public async Task<World.PackBody> PackBodyAsync(string kind)
        {
            var coat = System.Linq.Enumerable.Contains(ItemModelLibrary.Known, CoatOf(kind)) ? await ItemModelLibrary.LoadAsync(CoatOf(kind)) : null;
            return World.PackBody.Of(coat, PackAnimalScale(kind), kind == "horse" ? PackHorseAhead : 0f);
        }

        /// <summary>The model of a coat (4998191 donkey, 4998192 mule, 4998193 horse).</summary>
        static int CoatOf(string kind) => kind == "horse" ? 4998193 : kind == "mule" ? 4998192 : 4998191;

        /// <summary>4998 F P G: F the set (PackSet: 1 donkey and mule, 2 horse, or what the coat names); P 1 saddle, 2 side packs, 3 roll; G the grade 1 to 4.</summary>
        public static int PackModel(int set, int place, int grade) => set + place * 10 + grade;

        /// <summary>grades: saddle, side packs, roll; 0 for a place without a pack.</summary>
        public Task<ActorData> GetPackAnimalAsync(string kind, IReadOnlyList<int> grades)
        {
            string key = kind + "|" + string.Join(",", grades);
            if (_packAnimals.TryGetValue(key, out var task) && !task.IsFaulted) return task;
            return _packAnimals[key] = LoadPackAnimal(kind, new List<int>(grades));
        }

        /// <summary>The property of an NPC that is a creature of ours: 0 bare, 1 to 4 saddle, side packs and roll of that grade.</summary>
        public const string PackLoad = "PackLoad";

        /// <summary>A creature of our own that stands somewhere by its number, without an owner (ItemModelIds.IsCreature). Without
        /// usable files it is the 0.70 animal of ItemModelLibrary.Fallback; the library says so once in the log.</summary>
        public Task<ActorData> GetCreatureAsync(int id, int load)
        {
            load = ItemModelIds.IsWild(id) ? 0 : Math.Max(0, Math.Min(4, load));
            _ = ItemModelLibrary.LoadAsync(id); // marks it used in this scene
            string key = id + "|" + load;
            if (_packAnimals.TryGetValue(key, out var task) && !task.IsFaulted) return task;
            return _packAnimals[key] = LoadCreature(id, load);
        }

        async Task<ActorData> LoadCreature(int id, int load)
        {
            var own = await ItemModelLibrary.LoadAsync(id);
            var data = own == null ? null : await LoadPackAnimal(own, id == CoatOf("horse"), new List<int> { load, load, load });
            if (data == null || !data.Drawable) return StandIn(await GetStock(ItemModelLibrary.Fallback(id), new Dictionary<string, int>()), id);
            Measure(data, own);
            data.Fit = World.PackBody.Of(own, PackAnimalScale(id == CoatOf("mule") ? "mule" : id == CoatOf("donkey") ? "donkey" : ""), 0f);
            return data;
        }

        /// <summary>The 0.70 animal in the size of the creature it stands in for. A copy: the 0.70 animal itself is shared.</summary>
        static ActorData StandIn(ActorData stock, int id)
        {
            var (height, scale) = ItemModelLibrary.StandInSize(id);
            if (height <= 0f || stock == null || !stock.Drawable) return stock;
            var r = stock.Recipe;
            var recipe = new ActorRecipe { ObjectId = r.ObjectId, AniPath = r.AniPath, AnPath = r.AnPath, BonPath = r.BonPath, IsShip = r.IsShip, Height = height, Radius = Mathf.Max(0.12f, r.Radius * scale) };
            recipe.Parts.AddRange(r.Parts);
            recipe.Notes.AddRange(r.Notes);
            var data = new ActorData { Recipe = recipe, Skeleton = stock.Skeleton, Fit = new World.PackBody { Scale = scale } };
            data.Parts.AddRange(stock.Parts);
            data.Points.AddRange(stock.Points);
            return data;
        }

        /// <summary>What a 0.70 creature has in its ini and as labels, for one of ours: the height its name stands at ("label"), the
        /// radius of its shadow ("shadow"), and the points a hit is shown at (s_body) and the head is found by (s_head).</summary>
        static void Measure(ActorData data, ItemModel own)
        {
            if (own.Rig == null) return;
            data.Recipe.Height = own.Info.Json["label"].Float(data.Recipe.Height);
            data.Recipe.Radius = own.Info.Json["shadow"].Float(Mathf.Clamp(0.28f * own.Main.BoundsSize.Z, 0.2f, 1f));
            void Point(string name, string joint)
            {
                int bone = own.Rig.Bone(joint);
                if (bone < 0 || data.Points.Exists(p => p.Name == name)) return;
                System.Numerics.Matrix4x4.Invert(own.Rig.Skeleton.InverseBind[bone], out var at);
                data.Points.Add(new ActorPoint { Group = "", Name = name, Section = "body", Bone = bone, Position = new Vector3(at.Translation.X, at.Translation.Y, at.Translation.Z) });
            }
            Point("s_body", "chest");
            Point("s_head", "head");
        }

        async Task<ActorData> LoadPackAnimal(string kind, List<int> grades)
        {
            var coat = System.Linq.Enumerable.Contains(ItemModelLibrary.Known, CoatOf(kind)) ? await ItemModelLibrary.LoadAsync(CoatOf(kind)) : null;
            return await LoadPackAnimal(coat, kind == "horse", grades);
        }

        async Task<ActorData> LoadPackAnimal(ItemModel coat, bool horse, List<int> grades)
        {
            var packs = new List<ItemModel>();
            int set = PackSet.Of(coat?.Info, horse);
            for (int place = 0; place < grades.Count; place++)
            {
                if (grades[place] <= 0) continue;
                // a grade without a model of its own is drawn as the next lower one
                ItemModel found = null;
                for (int g = grades[place]; g > 0 && found == null; g--)
                    if (System.Linq.Enumerable.Contains(ItemModelLibrary.Known, PackModel(set, place + 1, g))) found = await ItemModelLibrary.LoadAsync(PackModel(set, place + 1, g));
                if (found != null) packs.Add(found);
                else if (_noPacks.Add(PackModel(set, place + 1, grades[place]))) Debug.LogWarning($"[OpenVCO] item model {PackModel(set, place + 1, grades[place])}: no such pack and no lower grade; the animal goes without it");
            }
            var loaded = await Task.Run(() => PackAnimalFiles(horse, coat, packs));
            return loaded == null ? null : Build(loaded);
        }

        Loaded PackAnimalFiles(bool horse, ItemModel coat, List<ItemModel> packs)
        {
            if (coat?.Rig != null) return OwnAnimal(coat, packs);
            var none = new Dictionary<string, int>();
            var zebra = LoadFiles(ZebraBody, none);
            if (zebra?.Skeleton == null) return null;
            var animal = horse ? LoadFiles(CarriageHorse, none) : zebra;
            if (animal?.Skeleton == null) return null;
            var loaded = new Loaded { Recipe = new ActorRecipe { ObjectId = horse ? CarriageHorse : ZebraBody, Height = horse ? 2.2f : zebra.Recipe.Height, Radius = 0.7f }, Skeleton = animal.Skeleton };
            string file = horse ? CarriageHorse.ToString() : ZebraBody.ToString();
            foreach (var (part, gm) in animal.Models)
            {
                if (!string.Equals(System.IO.Path.GetFileNameWithoutExtension(part.ModelPath), file, StringComparison.OrdinalIgnoreCase))
                {
                    if (horse || coat != null) continue; // the zebra's own head piece has its ears, the carriage its extras
                    Add(loaded, part, gm);
                    continue;
                }
                var body = gm;
                if (horse)
                {
                    if (gm.Objects.Length <= HorseObject) return null;
                    body = With(gm, new[] { gm.Objects[HorseObject] }, gm.Indices, gm.Materials, gm.Textures);
                }
                if (coat != null) Add(loaded, OwnPart(coat, "body"), Coated(body, coat));
                else Add(loaded, horse ? PackPart(part.Section, part.Source, part.ModelPath + "#horse", part) : part, body);
            }
            if (loaded.Models.Count == 0) return null;
            if (coat != null)
                foreach (var (bone, _, gm) in coat.Pieces) Add(loaded, OwnPart(coat, "bone" + bone), OnBone(gm, bone));
            foreach (var pack in packs) // a saddle has two pieces: the breast strap goes with the chest
                foreach (var (bone, joint, gm) in pack.Pieces) if (joint.Length == 0) Add(loaded, OwnPart(pack, "bone" + bone), OnBone(gm, bone));
            lock (_lock)
            {
                if (!_skeletons.TryGetValue("packzebra", out var trotting))
                    _skeletons["packzebra"] = trotting = new SkeletonData
                    {
                        Key = "packzebra", Bindposes = zebra.Skeleton.Bindposes,
                        Skeleton = World.PackGait.WithTrot(zebra.Skeleton.Skeleton, zebra.Skeleton.Clips, World.PackGait.Zebra, out var clips), Clips = clips,
                    };
                if (horse && !_skeletons.TryGetValue("packhorse", out _)) _skeletons["packhorse"] = WalkingHorse(trotting, animal.Skeleton);
                loaded.Skeleton = horse ? _skeletons["packhorse"] : trotting;
            }
            return loaded;
        }

        /// <summary>An animal with a body, a skeleton and clips of our own; packs hang on its joints by name.</summary>
        Loaded OwnAnimal(ItemModel animal, List<ItemModel> packs)
        {
            var rig = animal.Rig;
            string key = "own" + animal.Id;
            var loaded = new Loaded { Recipe = new ActorRecipe { ObjectId = animal.Id, Height = animal.Main.BoundsCenter.Y + animal.Main.BoundsSize.Y / 2f, Radius = 0.7f } };
            Add(loaded, OwnPart(animal, "body"), animal.Main);
            foreach (var pack in packs)
                foreach (var (_, joint, gm) in pack.Pieces) // one made for another body does not fit
                    if (joint.Length > 0 && PackSet.Fits(animal.Info, pack.Info) && rig.Bone(joint) is int bone && bone >= 0) Add(loaded, OwnPart(pack, joint), OnBone(gm, bone));
            lock (_lock)
            {
                if (!_skeletons.TryGetValue(key, out loaded.Skeleton))
                {
                    foreach (var pair in rig.Speeds) World.StrideSpeed.Set(rig.Skeleton, pair.Key, pair.Value);
                    var data = new SkeletonData { Key = key, Skeleton = rig.Skeleton, Clips = rig.Clips, Bindposes = new Matrix4x4[rig.Skeleton.BoneCount] };
                    for (int b = 0; b < data.Bindposes.Length; b++) data.Bindposes[b] = ToUnity(rig.Skeleton.InverseBind[b]);
                    _skeletons[key] = loaded.Skeleton = data;
                }
            }
            return loaded;
        }

        static void Add(Loaded loaded, ActorPart part, GmModel gm)
        {
            loaded.Recipe.Parts.Add(part);
            loaded.Models.Add((part, gm));
        }

        static ActorPart PackPart(string section, string source, string path, ActorPart like)
        {
            var part = new ActorPart { Section = section, Source = source, ModelPath = path, ModelFolder = like?.ModelFolder ?? "", Kind = ActorPartKind.Skinned, Technique = like?.Technique ?? 0 };
            if (like != null) part.TextureFolders.AddRange(like.TextureFolders); else part.TextureFolders.Add("0");
            return part;
        }

        static ActorPart OwnPart(ItemModel model, string piece)
            => PackPart(piece, "itemmodels/" + model.Id + ".ini", ItemModelIds.Prefix + model.Id + "_" + piece + ".glb", null);

        static GmModel With(GmModel gm, GmObject[] objects, ushort[] indices, GmMaterial[] materials, string[] textures)
            => new GmModel { Textures = textures, Materials = materials, Buffers = gm.Buffers, Indices = indices, Labels = gm.Labels, Objects = objects, BoundsCenter = gm.BoundsCenter, BoundsSize = gm.BoundsSize, BoundsRadius = gm.BoundsRadius };

        /// <summary>The 0.70 body in our coat, without the pieces the coat's .json hides: triangles by number ("hide_triangles")
        /// and those with two corners or more on a bone ("hide_bones").</summary>
        static GmModel Coated(GmModel gm, ItemModel coat)
        {
            var bones = new HashSet<int>();
            foreach (var b in coat.Info.Json["hide_bones"].Items()) bones.Add(b.Int(-1));
            var hidden = new HashSet<int>();
            foreach (var t in coat.Info.Json["hide_triangles"].Items()) hidden.Add(t.Int(-1));
            var indices = (ushort[])gm.Indices.Clone();
            int number = 0;
            foreach (var o in gm.Objects)
            {
                var buffer = gm.Buffers[o.BufferIndex];
                int Bone(int corner)
                {
                    int v = o.FirstVertex + corner;
                    return buffer.BoneIndices == null ? 0 : buffer.BlendWeights[v] >= 0.5f ? buffer.BoneIndices[v * 4] : buffer.BoneIndices[v * 4 + 1];
                }
                for (int t = 0; t < o.TriangleCount; t++, number++)
                {
                    int at = (o.FirstTriangle + t) * 3, on = 0;
                    for (int k = 0; k < 3; k++) if (bones.Contains(Bone(indices[at + k]))) on++;
                    if (on >= 2 || hidden.Contains(number)) indices[at + 1] = indices[at + 2] = indices[at]; // no area: not drawn
                }
            }
            var materials = new GmMaterial[gm.Materials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = new GmMaterial { Name = "coat" + GlbModels.TwoSidedMark, Parameters = gm.Materials[i].Parameters, LayerTextures = new[] { 0, -1, -1, -1 } };
                materials[i].LayerKinds[0] = 1;
            }
            return With(gm, gm.Objects, indices, materials, new[] { coat.DyedTexture });
        }

        /// <summary>A piece that follows one bone, in the bind space of the body.</summary>
        static GmModel OnBone(GmModel gm, int bone)
        {
            var buffers = new GmVertexBuffer[gm.Buffers.Length];
            for (int i = 0; i < buffers.Length; i++)
            {
                var from = gm.Buffers[i];
                var to = buffers[i] = new GmVertexBuffer
                {
                    Type = 4, Stride = GmVertexBuffer.StrideOf(4), VertexCount = from.VertexCount, Positions = from.Positions, Normals = from.Normals,
                    Colors = from.Colors, UVs = from.UVs, BlendWeights = new float[from.VertexCount], BoneIndices = new byte[from.VertexCount * 4],
                };
                for (int v = 0; v < to.VertexCount; v++)
                {
                    to.BlendWeights[v] = 1f;
                    to.BoneIndices[v * 4] = to.BoneIndices[v * 4 + 1] = (byte)bone;
                }
            }
            var moved = With(gm, gm.Objects, gm.Indices, gm.Materials, gm.Textures);
            moved.Buffers = buffers;
            return moved;
        }

        /// <summary>The zebra's clips on the horse's rig: each bone takes the turn its counterpart has made from its bind pose.</summary>
        static SkeletonData WalkingHorse(SkeletonData zebra, SkeletonData horse)
        {
            var from = zebra.Skeleton;
            var to = horse.Skeleton;
            int bones = to.BoneCount, frames = from.Animation.FrameCount;
            float size = 1.544f / 1.087f; // the height of the two backs
            var an = new AnFile { FrameCount = frames, BoneCount = bones, FramesPerSecond = from.Animation.FramesPerSecond, Parents = to.Parents, RootPositions = new SN.Vector3[frames], Rotations = new SN.Quaternion[bones][] };
            for (int b = 0; b < bones; b++) an.Rotations[b] = new SN.Quaternion[frames];
            SN.Quaternion Turn(SN.Matrix4x4 m) => SN.Quaternion.Normalize(SN.Quaternion.CreateFromRotationMatrix(m));
            var bindFrom = Array.ConvertAll(from.BindWorld, Turn);
            var bindTo = Array.ConvertAll(to.BindWorld, Turn);
            var world = new SN.Quaternion[bones];
            for (int f = 0; f < frames; f++)
            {
                var pose = from.Evaluate(f);
                for (int b = 0; b < bones; b++)
                {
                    int source = ZebraBone(b);
                    // row vectors: bind of the horse, then the turn since the zebra's bind pose
                    var turned = SN.Quaternion.Concatenate(SN.Quaternion.Conjugate(bindFrom[source]), Turn(pose[source]));
                    world[b] = SN.Quaternion.Concatenate(bindTo[b], turned);
                }
                for (int b = 0; b < bones; b++)
                {
                    int p = to.Parents[b];
                    var local = p >= 0 && p != b ? SN.Quaternion.Concatenate(world[b], SN.Quaternion.Conjugate(world[p])) : world[b];
                    if (f > 0 && SN.Quaternion.Dot(local, an.Rotations[b][f - 1]) < 0f) local = SN.Quaternion.Negate(local);
                    an.Rotations[b][f] = SN.Quaternion.Normalize(local);
                }
                an.RootPositions[f] = to.BindWorld[0].Translation + (pose[0].Translation - from.BindWorld[0].Translation) * size;
            }
            var skeleton = new Skeleton(an, new BonFile { Offsets = to.Offsets, RootScale = SN.Vector3.One });
            World.PackGait.Ground(skeleton, zebra.Clips, World.PackGait.Horse);
            var data = new SkeletonData { Key = "packhorse", Skeleton = skeleton, Clips = zebra.Clips, Bindposes = new Matrix4x4[bones] };
            for (int b = 0; b < bones; b++) data.Bindposes[b] = ToUnity(skeleton.InverseBind[b]);
            return data;
        }

        /// <summary>The zebra's bone a bone of the carriage horse follows; the carriage and its harness follow the root.</summary>
        static int ZebraBone(int bone) => bone switch
        {
            >= 5 and <= 9 => bone - 3,
            >= 10 and <= 14 => bone - 2,
            >= 19 and <= 23 => bone + 19,
            24 => 13,
            >= 25 and <= 33 => 14,
            34 or 35 or 41 => 18,
            >= 36 and <= 40 => bone - 16,
            >= 42 and <= 50 => bone - 16,
            _ => 0,
        };
    }
}

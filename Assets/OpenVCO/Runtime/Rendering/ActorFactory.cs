using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.Rendering;
using SN = System.Numerics;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Builds animated characters, NPCs and creatures from the original client's files at runtime:
    /// ini/objects recipe (ActorResolver) -> skeleton (.an + .BON + .ani clips) -> one SkinnedMeshRenderer per GM part.
    /// Skinned GM vertices are stored in the skeleton's bind pose (frame 0 of the .an, root at its BON offset), so each
    /// bindpose is the inverse of that bone's bind world matrix. Rigid parts (MODELTYPE 8) are skinned 100% to the bone of
    /// the label named by POINT, after moving them into model space with the label matrix.
    /// Parsed files, skeletons and meshes are cached and shared between entities.
    /// </summary>
    public sealed partial class ActorFactory
    {
        public sealed class SkeletonData
        {
            public string Key = "";
            public Skeleton Skeleton;
            public AniFile Clips;
            public Matrix4x4[] Bindposes;
        }

        public sealed class PartData
        {
            public ActorPart Part;
            public Mesh Mesh;
            public Material[] Materials;
            public bool Skinned;
            /// <summary>A body of ours with more than the two bones a vertex of a 0.70 file.</summary>
            public bool FourBones;
            public bool UsesAttachmentSocket;
            public bool EdgeTurn;
            /// <summary>A rigid part's place in the bind space of the rig: its own space to the mesh's.</summary>
            public SN.Matrix4x4 Mount = SN.Matrix4x4.Identity;
            /// <summary>The bone a rigid part goes with, -1 for a skinned one; and the metres of its model from end to end (its own Z).</summary>
            public int Bone = -1;
            public float Length;
            // [0.70] Positive model Z runs from the grip towards the tip. Exclude the pommel.
            public float Reach;
            /// <summary>A one-handed axe's build; its own space begins where the hand holds it, not at the model's origin.</summary>
            public HandAxe.Shape Axe;
            // Pistol barrels run along model X. Sword tips run along Z.
            public Vector3 Axis = Vector3.forward;
            public bool IsHandItem => (Part.Source ?? "").Replace('\\', '/').IndexOf("/weapon/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public sealed class ActorData
        {
            public ActorRecipe Recipe;
            public SkeletonData Skeleton;
            public readonly List<PartData> Parts = new List<PartData>();
            /// <summary>Labels of the drawn parts in mesh space (see <see cref="ActorPoint"/>).</summary>
            public readonly List<ActorPoint> Points = new List<ActorPoint>();
            /// <summary>Size and place of a creature of our own (<see cref="GetCreatureAsync"/>); null for everything else.</summary>
            public World.PackBody Fit;
            /// <summary>What the off hand holds, null when nothing.</summary>
            public OffhandArm.Weapon Second;
            /// <summary>The shaft for the supporting right hand (World/ShaftHand), null for every other figure and weapon.</summary>
            public ShaftHand Shaft;
            // Measured in the left hand's space, only for the two-handed gun.
            public ShaftHand Stock;
            public bool Drawable => Parts.Count > 0;
        }

        /// <summary>A GM label of a drawn part where that part's vertices are: rigid parts moved by their mount matrix and
        /// bound to the mount bone (Bone), skinned parts at the label's bone, static models in model space (Bone -1).
        /// Weapons carry their SaberArc blade points here (group "paticles_equip", names blade&lt;n&gt;_b / blade&lt;n&gt;_e),
        /// bodies their s_body / s_head points. World position: bone matrix x bindpose x Position (World/ActorPoints).</summary>
        public sealed class ActorPoint
        {
            public string Group, Name, Section;
            public int Bone = -1;
            public Vector3 Position;
        }

        sealed class Loaded
        {
            public ActorRecipe Recipe;
            public SkeletonData Skeleton;
            public List<(ActorPart Part, GmModel Model)> Models = new List<(ActorPart, GmModel)>();
            /// <summary>The wearer's ActionSet (0 when it has none): picks the hand of a carried weapon.</summary>
            public int ActionSet;
            public OffhandArm.Weapon Second;
            /// <summary>Head models with the hair tucked into one of our hats: the hat, and the 0.70 model they were made from.</summary>
            public Dictionary<GmModel, (int Hat, GmModel Stock)> Tucked;
            /// <summary>Under a hat: the figure's 0.70 parts without it, which say where the fist is (<see cref="FistPoint"/>); else null.</summary>
            public List<(ActorPart Part, GmModel Model)> Bare;
        }

        /// <summary>ActionSets whose clips hold the weapon in the other hand, s_weapon2 (Bip01 L Hand): the two-handed axe (1)
        /// and the long gun (6). Their clips are posed for that grip: axe set 1 shares its clips
        /// with the tool set 3, whose tools are LeftHand items on s_weapon2, and long-gun set 6 lays the barrel along the left
        /// arm when aiming, the right hand on the stock. The short gun (set 5) is fired from the right hand: its shot clips
        /// (attack5_1, skill5_1, Sniping skill5_3) put the muzzle flash on s_weapon ("t, 19, s_weapon") and stretch that arm at
        /// the target while the left hand drops to the hip, so it stays on the slot's own point like the blades
        /// (2 / 9 falchion, 4 / 10 / 11 sword and cutlass) and the one-handed axe (8, <see cref="HandAxe"/>), see <see cref="CarriedTurn"/>.</summary>
        static bool OffHandSet(int actionSet) => actionSet == 1 || actionSet == 6;

        /// <summary>The turn a carried weapon gets in its hand, applied in the model's own frame (Identity: none).
        /// Half turn round its length (the model's Z), like the tools on s_weapon2:
        /// - short gun (set 5) on s_weapon: the barrel runs along the model's +X, which the bare hand label points back up the
        ///   forearm; turned, it leads from the fist: at the target in the shot frames (attack5_1 / skill5_1 frame 6425,
        ///   skill5_3 frame 18034), at the ground in the idle hand (standing5), as BBO 1.9 shows it on its own clips;
        /// - one-handed blades (falchion sets 2 / 9, sword and cutlass sets 4 / 10 / 11) on s_weapon whose cutting edge lies
        ///   on the model's +X (see <see cref="BladeEdge.Side"/>): on the bare label that edge faces up at rest (standing2 /
        ///   standing4, running2) and trails the cut in attack2_1 / attack4_1 (the fist sweeps down to the actor's left at
        ///   "asuba2_1"); turned, it is down at rest and leads the cut. Measured on the s_weapon label through every frame of
        ///   mainman.ani and mainwoman.ani (bare +X edge against world down; against the tip's path where the tip moves
        ///   fastest): standing / walking / running 2 and 4 -0.74 to -0.96 (up), attack2_1 -0.42, attack4_1 -0.25, attack4_6
        ///   -0.70 (trailing); the same clips serve both sexes and both stances. A blade with its edge on -X, or with no
        ///   edge side (straight double-edged swords, no knuckle bow), stays bare.
        /// - the one-handed axe (8) on s_weapon: its edge lies on the model's +X too, on every one of the fourteen models;
        /// Mirror across X for the two-handed weapons on s_weapon2 (axe 1, long gun 6) whose bulk (axe blade, gun stock)
        /// lies on +X: the left-hand label is the right-hand one mirrored (Bip01 L Hand's X axis flipped), and these models
        /// are built for the right. Mirrored, the other fist sits on the haft or stock: 1 cm on average over stand / walk /
        /// run / combat stance / attack / skill clips for the axes 4001220-4001290 (6-9 cm bare, up to 16 cm in standing1),
        /// 2 cm for the long gun 4001350 (9 cm bare), whose stock then hangs below the barrel when aiming instead of lying on
        /// its side. 4001310 (blade on -X) and the double axe 4001300 fit bare (1-3 cm).</summary>
        static SN.Matrix4x4 CarriedTurn(int actionSet, GmModel model)
        {
            if (actionSet == 5 || actionSet == HandAxe.Set) return SN.Matrix4x4.CreateRotationZ(MathF.PI);
            if (BladeSet(actionSet)) return BladeEdge.Side(model) > 0 ? SN.Matrix4x4.CreateRotationZ(MathF.PI) : SN.Matrix4x4.Identity;
            if (actionSet != 1 && actionSet != 6) return SN.Matrix4x4.Identity;
            return ShaftHand.MirrorModel(model) ? SN.Matrix4x4.CreateScale(-1f, 1f, 1f) : SN.Matrix4x4.Identity;
        }

        /// <summary>The one-handed blade stances: falchion 2 / 9, sword and cutlass 4 / 10 / 11 (ActGroup.ini).</summary>
        static bool BladeSet(int actionSet) => actionSet == 2 || actionSet == 4 || actionSet == 9 || actionSet == 10 || actionSet == 11;

        /// <summary>How far the visible body's fist lies from the skeleton's hand point, in the bind pose: the body model's
        /// own "Bip01 R/L Finger0Nub" label against the skeleton model's (man.GM / woman.GM). The male bodies match their
        /// skeleton within 1 cm; the female bodies (3403001 ...) have the fist 3 cm further in, 2 cm lower and 4 cm further
        /// forward than woman.GM's labels, so a weapon on s_weapon hung below and behind the visible fist (the pistol's
        /// barrel through the fingers). The hand-mounted model moves by that much.</summary>
        static SN.Vector3 FistShift(Loaded loaded, int handBone) => FistPoint.Shift(loaded.Bare ?? loaded.Models, handBone);

        static ActorFactory _instance;
        public static ActorFactory Instance => _instance ??= new ActorFactory(VcoAssets.Instance);

        readonly VcoAssets _assets;
        readonly ActorResolver _resolver;
        readonly object _lock = new object();
        readonly Dictionary<string, GmModel> _models = new Dictionary<string, GmModel>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, SkeletonData> _skeletons = new Dictionary<string, SkeletonData>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Task<ActorData>> _actors = new Dictionary<string, Task<ActorData>>();
        readonly Dictionary<(GmModel, GmModel), bool> _headMirrors = new Dictionary<(GmModel, GmModel), bool>();
        readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);

        public ActorFactory(VcoAssets assets, ActorResolver resolver = null)
        {
            _assets = assets;
            _resolver = resolver ?? new ActorResolver(assets.Locator);
        }

        /// <summary>Resolves and loads a model (cached by id + appearance). Must be called on the main thread.
        /// Completes with null when ini/objects/&lt;id&gt;.ini does not exist.</summary>
        /// <summary>Extra turn of weapons mounted through a carrier, in the weapon's own space: 0 none, 1 about Y, 2 about Z,
        /// 3 about X (QA: AgentBridge "weaponturn"; entity views rebuild when it changes).</summary>
        public static int WeaponTurn = 0;

        // In 0.70 Hair selects the directory for the whole head, including the face.
        // Look up the creation slots in the installed face recipe. HairColor only selects textures.
        readonly Dictionary<int, List<int>> _hairStyles = new Dictionary<int, List<int>>();

        public int HairStyle(int face, int current, int direction = 0, bool wearingHat = false)
        {
            if (face <= 0) return current;
            // Login.ini uses HairType 0 for all four 0.70 archetypes. The stock head/1
            // and head/2 meshes are cut down for headgear (open crown or missing back).
            // Leave them available under hats, but never offer them as bare hairstyles.
            if (!wearingHat && ((face >= 3101001 && face <= 3101009) || (face >= 3102001 && face <= 3102006))
                && Core.ClientConfig.Current.Is070) return 0;
            if (!_hairStyles.TryGetValue(face, out var styles))
            {
                styles = new List<int>();
                lock (_lock)
                {
                    for (int slot = 0; slot < 5; slot++)
                    {
                        var head = _resolver.Resolve(face, name => name == "Hair" ? slot : 0);
                        if (head != null && head.Parts.Exists(p => p.Visible && p.Kind == ActorPartKind.Skinned))
                            styles.Add(slot);
                    }
                }
                _hairStyles.Add(face, styles);
            }
            if (styles.Count == 0) return 0;
            int index = styles.IndexOf(current);
            return index < 0 ? styles[0] : styles[(index + direction + styles.Count) % styles.Count];
        }

        static bool StockFace(int face) => (face >= 3101001 && face <= 3101009) || (face >= 3102001 && face <= 3102006);

        // Hair under hats. Each stock face ships three heads: head/0 with the full hair, head/1 with the crown cut away and
        // head/2 with the crown and the back hair cut. No 0.70 table says which goes under which hat (Login.ini HairType 0,
        // the hat recipes carry no hair key), so it comes from the hat: one whose mesh reaches more than WrapDepth below the
        // cap point covers the back of the head (helmets, deep hats, wrapped headdresses), the others sit on the crown.
        // Compared in the ItemCapture pictures of 13 hat models on the 15 creation faces (rc10 hair-under-hats audit):
        // the men's full hair pokes through almost every hat; head/1 clears the crown hats, head/2 the helmets. The women's
        // hair fits under a crown hat either way and head/2 drops their ponytails and leaves stray strands under helmets, so
        // they keep head/1 under both. What still comes through one of our own hats is tucked in (TuckHair).
        public const float WrapDepth = -0.045f;
        readonly Dictionary<int, bool> _hatWraps = new Dictionary<int, bool>();

        int HatCut(int face, int hat)
        {
            bool female = face % 2 == 0;
            return !female && HatWraps(hat) ? 2 : 1;
        }

        bool HatWraps(int hat)
        {
            if (ItemModelLibrary.Ready(hat) is { } ours) return ours.Main.BoundsCenter.Y - ours.Main.BoundsSize.Y / 2f < WrapDepth;
            if (_hatWraps.TryGetValue(hat, out bool wraps)) return wraps;
            try
            {
                ActorRecipe recipe;
                lock (_lock) recipe = _resolver.Resolve(3001001, name => name == "Hat" ? hat : 0);
                var part = recipe?.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath)
                    && (p.Source ?? "").Replace('\\', '/').IndexOf("/hat/", StringComparison.OrdinalIgnoreCase) >= 0);
                if (part != null)
                {
                    if (!_models.TryGetValue(part.ModelPath, out var gm)) gm = GmModel.Load(part.ModelPath);
                    float low = float.MaxValue;
                    foreach (var buffer in gm.Buffers)
                        foreach (var p in buffer.Positions) low = Mathf.Min(low, p.Y);
                    wraps = low < WrapDepth;
                }
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] hat " + hat + " depth: " + e.Message); }
            _hatWraps[hat] = wraps;
            return wraps;
        }

        public Task<ActorData> GetAsync(int modelId, IReadOnlyDictionary<string, int> properties)
        {
            if (ItemModelIds.IsCreature(modelId)) return GetCreatureAsync(modelId, properties != null && properties.TryGetValue(PackLoad, out int load) ? load : 0);
            if (modelId == 3001001 || modelId == 3001002) properties = HeadCloth.WithoutHiddenHat(properties);
            properties = OffhandArm.Paired(modelId, properties);
            if (!UsesItemModels(modelId, properties)) return GetStock(modelId, properties);
            // one of our own models (docs/item-models.md): read it first, then build with it, or with the 0.70 model it
            // falls back to. The caller shows nothing until the task ends, so neither pops in.
            string key = modelId + "|" + AppearanceKey(properties) + "|w" + WeaponTurn;
            foreach (var (_, id, dye) in ItemModelsOf(modelId, properties)) _ = ItemModelLibrary.LoadAsync(id, dye); // marks them used in this scene
            if (_ourActors.TryGetValue(key, out var task)) return task;
            return _ourActors[key] = LoadOurs(modelId, new Dictionary<string, int>(properties));
        }

        readonly Dictionary<string, Task<ActorData>> _ourActors = new Dictionary<string, Task<ActorData>>();
        static readonly (string Slot, string Dye, ItemModelKind Kind)[] ItemModelSlots =
            { ("BodyType", "TexColor", ItemModelKind.Body), ("Hat", "CapColor", ItemModelKind.Hat), ("RightHand", null, ItemModelKind.Weapon), ("LeftHand", null, ItemModelKind.Weapon), (OffhandArm.Slot, null, ItemModelKind.Weapon) };

        static bool UsesItemModels(int modelId, IReadOnlyDictionary<string, int> properties)
        {
            if (ItemModelIds.IsOurs(modelId)) return true;
            foreach (var s in ItemModelSlots) if (properties.TryGetValue(s.Slot, out int id) && ItemModelIds.IsOurs(id)) return true;
            return false;
        }

        /// <summary>Our models in an actor's look; slot null is the actor itself (a scenery prop).</summary>
        static IEnumerable<(string Slot, int Id, int Dye)> ItemModelsOf(int modelId, IReadOnlyDictionary<string, int> properties)
        {
            if (ItemModelIds.IsOurs(modelId))
            {
                // a weapon or hat that stands by itself lies on the ground (World/GroundItemLook)
                int own = ItemModelIds.Model(modelId, out int colour);
                yield return (null, own, ItemModelIds.Kind(own) == ItemModelKind.Hat && properties.TryGetValue("CapColor", out int cap) ? cap : colour);
            }
            foreach (var s in ItemModelSlots)
                if (properties.TryGetValue(s.Slot, out int id) && ItemModelIds.IsOurs(id))
                {
                    int model = ItemModelIds.Model(id, out int colour);
                    yield return (s.Slot, model, s.Dye != null && properties.TryGetValue(s.Dye, out int dye) ? dye : colour);
                }
        }

        async Task<ActorData> LoadOurs(int modelId, Dictionary<string, int> properties)
        {
            foreach (var (slot, id, dye) in new List<(string, int, int)>(ItemModelsOf(modelId, properties)))
            {
                var model = await ItemModelLibrary.LoadAsync(id, dye);
                if (model == null || !FitsSlot(slot, id)) modelId = UseFallback(modelId, properties, slot, id);
                else if (slot == OffhandArm.Slot && model.Info.Json["sheath"].Int() is int sheath && ItemModelIds.Kind(sheath) == ItemModelKind.Weapon) await ItemModelLibrary.LoadAsync(sheath);
            }
            return await GetStock(modelId, properties);
        }

        static bool FitsSlot(string slot, int id)
        {
            var kind = ItemModelIds.Kind(id);
            if (slot == null) return kind == ItemModelKind.Prop || kind == ItemModelKind.Weapon || kind == ItemModelKind.Hat;
            foreach (var s in ItemModelSlots) if (s.Slot == slot) return s.Kind == kind || (kind == ItemModelKind.Carried && slot == "RightHand");
            return false;
        }

        static int UseFallback(int modelId, Dictionary<string, int> properties, string slot, int id)
        {
            int fallback = ItemModelLibrary.Fallback(id);
            if (slot == null) return fallback;
            properties[slot] = fallback;
            if (fallback <= 0 || slot == OffhandArm.Slot) return modelId; // a carried thing: the hand stays empty; the wear of the main weapon stays
            // the dye numbers of the 0.70 model are its own; undyed it always has a texture
            if (slot == "BodyType") properties["TexColor"] = 0;
            else if (slot == "Hat") properties["CapColor"] = 0;
            else if (ItemModelLibrary.WeaponFolder(fallback, properties.TryGetValue("ArmToxicLevel", out int f) ? f : -1) is int folder && folder >= 0) properties["ArmToxicLevel"] = folder;
            return modelId;
        }

        /// <summary>The parts of our models in the shape the 0.70 inis give theirs, so <see cref="Build"/> mounts them by the
        /// same rules: a weapon on a hidden carrier's label "02" at the hand point, a tool on s_weapon2 directly, a hat on
        /// s_cap, a body on the skeleton.</summary>
        void AddItemModels(Loaded loaded, List<(string Slot, int Id, int Dye)> ours)
        {
            foreach (var (slot, id, dye) in ours)
            {
                var model = ItemModelLibrary.Ready(id);
                if (model == null) continue;
                string name = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                ActorPart Part(string section, string folder, ActorPartKind kind, string point, GmModel gm)
                {
                    var part = new ActorPart { Section = section, Source = "itemmodels/" + folder + name + ".ini", ModelPath = ItemModelIds.Prefix + name + ".glb", ModelFolder = "", Kind = kind, Point = point };
                    part.TextureFolders.Add(dye.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    loaded.Recipe.Parts.Add(part);
                    loaded.Models.Add((part, gm));
                    return part;
                }
                if (slot == null) Part("", "", ActorPartKind.Skinned, null, model.Main);
                else if (slot == "BodyType")
                {
                    var hands = model.Handless != null ? Hands(id, model.ForearmTop) : null;
                    if (hands == null) { Part("body", "", ActorPartKind.Skinned, null, model.Main); continue; }
                    Part("body", "", ActorPartKind.Skinned, null, model.Handless).ModelPath = ItemModelIds.Prefix + name + "_handless.glb";
                    string glove = Glove(model, hands, dye);
                    if (glove != null) { Part("hands", "", ActorPartKind.Skinned, null, HandGraft.Gloved(hands.Value.Model, glove)).ModelPath = ItemModelIds.Prefix + name + "_glove.glb"; continue; }
                    var (skin, bare) = hands.Value;
                    string painted = null, arm = model.ForearmTop > 0f ? Forearm(model, skin, bare, out painted) : null;
                    if (arm != null)
                    {
                        Part("hands", "", ActorPartKind.Skinned, null, HandGraft.Pieces(bare, painted, false, arm)).ModelPath = ItemModelIds.Prefix + name + "_arm.glb";
                        bare = HandGraft.Pieces(bare, painted, true);
                        var hand = new ActorPart { Section = "hands", Source = skin.Source, ModelPath = skin.ModelPath + "#hand", ModelFolder = skin.ModelFolder, Kind = ActorPartKind.Skinned, Technique = skin.Technique };
                        hand.TextureFolders.AddRange(skin.TextureFolders);
                        skin = hand;
                    }
                    loaded.Recipe.Parts.Add(skin);
                    loaded.Models.Add((skin, bare));
                }
                else if (slot == "Hat") Part("cap", "hat/", ActorPartKind.Rigid, "s_cap", model.Main);
                else if (slot == OffhandArm.Slot)
                {
                    Part(OffhandArm.Slot, "weapon/", ActorPartKind.Rigid, "s_weapon2", model.Main);
                    loaded.Second = OffhandArm.Weapon.Of(model.Info.Json);
                    int sheath = model.Info.Json["sheath"].Int();
                    if (sheath > 0 && ItemModelLibrary.Ready(sheath)?.Main is GmModel empty)
                    {
                        name = sheath.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        Part(OffhandArm.Sheath, "belt/", ActorPartKind.Rigid, null, empty);
                    }
                }
                else if (slot == "LeftHand") Part("LeftWeapon", "weapon/", ActorPartKind.Rigid, "s_weapon2", model.Main);
                else
                {
                    Part("RightWeapon", "weapon/", ActorPartKind.Rigid, "s_weapon", WeaponCarrier).Visible = false;
                    Part("Weapon", "weapon/", ActorPartKind.Rigid, "02", model.Main);
                    if (model.Effect != null) { var glow = Part("effect", "weapon/", ActorPartKind.Rigid, "02", model.Effect); glow.Technique = 8; glow.ModelPath = ItemModelIds.Prefix + name + "_effect.glb"; }
                }
            }
        }

        readonly Dictionary<(int Donor, int Top), (ActorPart Part, GmModel Model)?> _hands = new Dictionary<(int, int), (ActorPart, GmModel)?>();

        /// <summary>The 0.70 hands for one of our bodies, or the arms up to a height (metres, 0 for hands alone), cut once for
        /// each sex and height (see <see cref="HandGraft"/>); null when the install's body is not there or has none of its own:
        /// ours are drawn then. On the loading thread.</summary>
        (ActorPart Part, GmModel Model)? Hands(int body, float top)
        {
            int donor = top > 0f ? HandGraft.ArmDonor(body) : HandGraft.Donor(body);
            var key = (donor, (int)Math.Round(top * 1000f));
            lock (_lock)
            {
                if (_hands.TryGetValue(key, out var known)) return known;
                (ActorPart, GmModel)? hands = null;
                string why = top > 0f ? "it has no bare arms" : "it has no hand that is a piece of its own";
                try
                {
                    var worn = _resolver.Resolve(donor, name => (int?)0)?.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath));
                    var cut = worn == null ? null : top > 0f ? HandGraft.Arms(GmModel.Load(worn.ModelPath), top) : HandGraft.Cut(GmModel.Load(worn.ModelPath));
                    if (cut != null)
                    {
                        var part = new ActorPart { Section = "hands", Source = worn.Source, ModelPath = worn.ModelPath + (top > 0f ? "#arms" + key.Item2.ToString(System.Globalization.CultureInfo.InvariantCulture) : "#hands"), ModelFolder = worn.ModelFolder, Kind = ActorPartKind.Skinned, Technique = worn.Technique };
                        part.TextureFolders.AddRange(worn.TextureFolders);
                        hands = (part, cut);
                    }
                }
                catch (Exception e) { why = e.Message; }
                if (hands == null) Debug.LogWarning($"[OpenVCO] no hands from the 0.70 body {donor} ({why}): our clothes keep their own");
                return _hands[key] = hands;
            }
        }

        /// <summary>The forearm's picture in the colour of a changed hand (see <see cref="HandGraft.Tint"/>), made once for each
        /// model; null when the two match, as in the original game. painted: the picture it was made from.</summary>
        string Forearm(ItemModel model, ActorPart part, GmModel arms, out string painted)
        {
            painted = null;
            try
            {
                (int, int, byte[]) Picture(string texture)
                {
                    string file = _assets.Locator.FindTexture(texture, part.TextureFolders, part.ModelFolder);
                    if (file == null) return (0, 0, null);
                    var tx = OpenVCO.Formats.Textures.TxTexture.Load(file);
                    return (tx.Width, tx.Height, tx.DecodeRgba32(0, 0));
                }
                (SN.Vector3? By, string Of) tint;
                lock (_lock) if (!_tints.TryGetValue(part.ModelPath, out tint)) { var by = HandGraft.Tint(arms, Picture, out string of); _tints[part.ModelPath] = tint = (by, of); }
                if (tint.By == null) return null;
                painted = tint.Of;
                string key = model.Key("glovearm", 0); // "glove": not read again from a file
                lock (model.Images) if (model.Images.ContainsKey(key)) return key;
                var (w, h, rgba) = Picture(painted);
                var img = HandGraft.Tinted(rgba, w, h, tint.By.Value);
                lock (model.Images) model.Images[key] = img;
                return key;
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] item model {model.Id}: the forearm keeps its own colour: {e.Message}"); return null; }
        }

        readonly Dictionary<string, (SN.Vector3? By, string Of)> _tints = new Dictionary<string, (SN.Vector3?, string)>();

        /// <summary>The picture of the grafted hands in this model's glove, made once for each dye; null for bare hands or
        /// when a file is missing.</summary>
        string Glove(ItemModel model, (ActorPart Part, GmModel Model)? hands, int dye)
        {
            string path = model.Info.Glove(dye);
            if (path == null) return null;
            if (dye > 0 && !System.IO.File.Exists(path)) { dye = 0; path = model.Info.Glove(0); }
            string key = model.Key("glove", dye);
            lock (model.Images) if (model.Images.ContainsKey(key)) return key;
            try
            {
                var (part, gm) = hands.Value;
                string skin = _assets.Locator.FindTexture(gm.Textures[gm.Materials[gm.Objects[0].MaterialIndex].DiffuseTexture], part.TextureFolders, part.ModelFolder);
                var tx = OpenVCO.Formats.Textures.TxTexture.Load(skin);
                var img = HandGraft.GloveImage(gm, tx.DecodeRgba32(0, 0), tx.Width, tx.Height, PngImage.Decode(System.IO.File.ReadAllBytes(path), false));
                lock (model.Images) model.Images[key] = img;
                return key;
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] item model {model.Id}: glove {System.IO.Path.GetFileName(path)}: {e.Message}; bare hands"); return null; }
        }

        /// <summary>What object\4999999.gm is to the 0.70 weapons: nothing drawn, one label "02" a centimetre behind the
        /// origin.</summary>
        static readonly GmModel WeaponCarrier = new GmModel { Labels = new[] { new GmLabel { NodeName = "1", Name = "02", Matrix = SN.Matrix4x4.CreateTranslation(0f, 0f, -0.01f) } } };

        static string ItemModelTexture(ActorPart part, string texture)
        {
            int dye = part.TextureFolders.Count > 0 && int.TryParse(part.TextureFolders[0], out int d) ? d : 0;
            return ItemModelLibrary.Ready(int.Parse(System.IO.Path.GetFileNameWithoutExtension(part.Source)))?.Dyed(texture, dye) ?? texture;
        }

        const string TuckedMark = "|hat";

        /// <summary>Drops the cached actors and meshes made with one of our models (ItemModelLibrary, at a scene change).</summary>
        internal void Forget(int itemModel)
        {
            string id = itemModel.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var cache in new[] { _actors, _ourActors })
                foreach (string k in new List<string>(cache.Keys))
                    if (cache[k].IsCompleted && Array.Exists(k.Split('|', ','), t => t == id || (int.TryParse(t, out int n) && ItemModelIds.Model(n, out _) == itemModel))) cache.Remove(k);
            if (ItemModelIds.Kind(itemModel) == ItemModelKind.Pack)
                foreach (string k in new List<string>(_packAnimals.Keys)) if (_packAnimals[k].IsCompleted) _packAnimals.Remove(k);
            foreach (string k in new List<string>(_meshes.Keys))
                if (k.StartsWith(ItemModelIds.Prefix + id, StringComparison.Ordinal) || k.EndsWith(TuckedMark + id, StringComparison.Ordinal)) _meshes.Remove(k);
            if (ItemModelIds.Kind(itemModel) == ItemModelKind.Hat) lock (_lock) _tucks.Clear(); // made again in milliseconds
        }

        Task<ActorData> GetStock(int modelId, IReadOnlyDictionary<string, int> properties)
        {
            string grip = "";
            // Old saves can contain a style with no head mesh. Repair the render input only.
            if ((modelId == 3001001 || modelId == 3001002) && properties.TryGetValue("Face", out int face)
                && properties.TryGetValue("Hair", out int hair))
            {
                bool hatOn = properties.TryGetValue("Hat", out int hat) && hat > 0;
                int style = HairStyle(face, hair, wearingHat: hatOn);
                if (hatOn && hair == 0 && StockFace(face) && Core.ClientConfig.Current.Is070)
                {
                    int cut = HatCut(face, hat);
                    if (_hairStyles.TryGetValue(face, out var styles) && styles.Contains(cut)) style = cut;
                }
                if (hatOn && ItemModelLibrary.Ready(hat) is { } own) style = HairTuck.HeadUnder(face, style, own.Tuck != null && own.Tuck.Hides);
                int bare = hatOn ? HairStyle(face, hair) : style;
                if (bare != style) grip = "|g" + bare.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (style != hair || bare != style) properties = new Dictionary<string, int>(properties) { ["Hair"] = style, [BareHair] = bare };
            }
            // A worn body the install cannot draw (no ini/objects recipe, no model) would leave the player rig's invisible
            // base: a floating head and hands. It is drawn in the starter clothes of its archetype instead, and logged.
            if ((modelId == 3001001 || modelId == 3001002) && properties.TryGetValue("BodyType", out int worn) && worn > 0)
            {
                int body = DrawableBody(modelId, worn);
                if (body != worn) properties = new Dictionary<string, int>(properties) { ["BodyType"] = body, ["TexColor"] = 0 };
            }
            string key = modelId + "|" + AppearanceKey(properties) + grip + "|w" + WeaponTurn;
            if (_actors.TryGetValue(key, out var task)) return task;
            task = LoadAsync(modelId, new Dictionary<string, int>(properties));
            _actors[key] = task;
            return task;
        }

        readonly Dictionary<int, bool> _drawableBodies = new Dictionary<int, bool>();

        /// <summary>True when ini/objects/&lt;body&gt;.ini resolves to a visible model.</summary>
        bool BodyDrawable(int body)
        {
            if (_drawableBodies.TryGetValue(body, out bool drawable)) return drawable;
            try
            {
                ActorRecipe recipe;
                lock (_lock) recipe = _resolver.Resolve(body, name => (int?)0);
                drawable = recipe != null && recipe.Parts.Exists(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath));
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] body " + body + ": " + e.Message); }
            _drawableBodies[body] = drawable;
            return drawable;
        }

        /// <summary>The worn body, or when it cannot be drawn the starter clothes of the rig's archetype (Login.ini [Role0..3]
        /// BodyType: 3401001 / 3401002 for the 3401xxx group, 3402001 / 3402002 for 3402xxx), logged once per body.</summary>
        int DrawableBody(int rig, int body)
        {
            if (ItemModelLibrary.Ready(body) != null || BodyDrawable(body)) return body;
            int starter = (body / 1000 == 3402 ? 3402000 : 3401000) + (rig == 3001002 ? 2 : 1);
            if (!BodyDrawable(starter)) return body;
            if (_missingBodies.Add(body)) Debug.LogWarning($"[OpenVCO] body {body} has no model in this install: drawn in the starter clothes {starter}");
            return starter;
        }

        readonly HashSet<int> _missingBodies = new HashSet<int>();
        /// <summary>The head the figure has without its hat, when that is another one (GetStock to LoadFiles only).</summary>
        const string BareHair = "BareHair";

        public static readonly string[] AppearanceProperties =
            { "Face", "BodyType", "Hair", "HairColor", "TexColor", "Hat", "CapColor", "LeftHand", "RightHand", "ArmToxicLevel", "S/Flag", "S/SailTex", "ActionSet", "OffHandActionSet", OffhandArm.Slot, PackLoad };

        public static string AppearanceKey(IReadOnlyDictionary<string, int> p)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string n in AppearanceProperties) { sb.Append(p.TryGetValue(n, out int v) ? v.ToString() : "-"); sb.Append(','); }
            if (VcoAssets.Instance.Locator.NewActions) sb.Append("new,"); // a figure belongs to its movement set: the Control Panel's switch makes all anew
            return sb.ToString();
        }

        async Task<ActorData> LoadAsync(int modelId, Dictionary<string, int> properties)
        {
            var loaded = await Task.Run(() => LoadFiles(modelId, properties));
            if (loaded == null) return null;
            return Build(loaded);
        }

        // A bag cell needs its sprite in the same frame. Only used on the first request
        // for one of the shared-icon quest outfits. Never block on a Unity async continuation.
        internal ActorData LoadApparel(int role, int model)
        {
            string slot = model >= 4000000 ? "Hat" : "BodyType";
            var props = new Dictionary<string, int> { [slot] = model };
            if (ItemModelIds.IsOurs(model) && ItemModelLibrary.LoadNow(model) == null) UseFallback(role, props, slot, model);
            var loaded = LoadFiles(role, props);
            return loaded == null ? null : Build(loaded);
        }

        Loaded LoadFiles(int modelId, Dictionary<string, int> properties)
        {
            ActorRecipe recipe;
            Func<string, int?> look = null;
            var ours = new List<(string Slot, int Id, int Dye)>(ItemModelsOf(modelId, properties));
            if (ours.Count > 0 && ours[0].Slot == null)
            {
                // a prop stands by itself, like a 0.70 object ini with one MODEL and no skeleton
                var size = ItemModelLibrary.Ready(ours[0].Id)?.Main;
                if (size == null) return null;
                recipe = new ActorRecipe { ObjectId = modelId, Height = size.BoundsCenter.Y + size.BoundsSize.Y / 2f, Radius = Math.Max(size.BoundsSize.X, size.BoundsSize.Z) / 2f };
            }
            else
            {
                // the slots with one of our models are empty for the resolver, which knows the install only
                look = name => ours.Exists(o => o.Slot == name) ? 0 : properties.TryGetValue(name, out int v) ? v : (int?)null;
                lock (_lock) recipe = _resolver.Resolve(modelId, look);
            }
            if (recipe == null) return null;
            var loaded = new Loaded { Recipe = recipe };
            if (properties.TryGetValue("ActionSet", out int actionSet)) loaded.ActionSet = actionSet;
            if (recipe.HasSkeleton)
            {
                string key = recipe.AnPath + "|" + recipe.BonPath + "|" + recipe.AniPath;
                lock (_lock) _skeletons.TryGetValue(key, out loaded.Skeleton);
                if (loaded.Skeleton == null)
                {
                    try
                    {
                        var an = LoadAn(recipe.AnPath);
                        var bon = recipe.BonPath != null ? BonFile.Load(recipe.BonPath) : null;
                        if (bon != null && bon.BoneCount != an.BoneCount) bon = null;
                        var sk = new Skeleton(an, bon);
                        var data = new SkeletonData
                        {
                            Key = key,
                            Skeleton = sk,
                            Clips = recipe.AniPath != null ? AniFile.Load(recipe.AniPath) : new AniFile(),
                            Bindposes = new Matrix4x4[sk.BoneCount],
                        };
                        for (int i = 0; i < sk.BoneCount; i++) data.Bindposes[i] = ToUnity(sk.InverseBind[i]);
                        lock (_lock) _skeletons[key] = data;
                        loaded.Skeleton = data;
                    }
                    catch (Exception e)
                    {
                        recipe.Notes.Add("skeleton: " + e.Message);
                    }
                }
            }
            AddModels(recipe, loaded.Models);
            if (properties.TryGetValue(BareHair, out int bareHair) && look != null)
            {
                ActorRecipe bare;
                lock (_lock) bare = _resolver.Resolve(modelId, FistPoint.Bare(look, bareHair));
                if (bare != null) AddModels(bare, loaded.Bare = new List<(ActorPart, GmModel)>());
            }
            int stock = loaded.Models.Count;
            AddItemModels(loaded, ours);
            loaded.Bare?.AddRange(loaded.Models.GetRange(stock, loaded.Models.Count - stock)); // clothes of our own have a fist too
            if (properties.TryGetValue(OffhandArm.Slot, out int second) && second > 0 && !ours.Exists(o => o.Slot == OffhandArm.Slot)) AddSecondWeapon(loaded, modelId, second);
            if (loaded.Second != null)
            {
                if (properties.TryGetValue("BodyType", out int outfit)) loaded.Second.Outfit = outfit;
                if (loaded.ActionSet is 2 or 4 or 5 or HandAxe.Set && second > 0 &&
                    properties.TryGetValue("OffHandActionSet", out int stance) && stance is 2 or 4 or 8)
                {
                    loaded.Second.PairedBlades = true;
                    loaded.Second.Stance = stance;
                    loaded.Second.Cuts = stance is 2 or 8;
                }
            }
            int hat = ours.FindIndex(o => o.Slot == "Hat");
            if (hat >= 0 && properties.TryGetValue("Face", out int face)) TuckHair(loaded, ours[hat].Id, face);
            return loaded;
        }

        void AddModels(ActorRecipe recipe, List<(ActorPart, GmModel)> models)
        {
            foreach (var part in recipe.Parts)
            {
                GmModel gm;
                lock (_lock) _models.TryGetValue(part.ModelPath, out gm);
                if (gm == null)
                {
                    try
                    {
                        gm = GmModel.Load(part.ModelPath);
                        HeadRepairs.Apply(part.ModelPath, gm); // two 0.70 heads with a hole in the cheek
                    }
                    catch (Exception e) { recipe.Notes.Add(part.ModelPath + ": " + e.Message); continue; }
                    lock (_lock) _models[part.ModelPath] = gm;
                }
                models.Add((part, gm));
            }
        }

        /// <summary>A 0.70 pistol in the off hand. Its recipe (weapon\0\&lt;id&gt;.ini) hangs the mesh on a hidden carrier, whose label
        /// bears the same name as the one of the main weapon; here it goes to the hand directly, like our own models.</summary>
        void AddSecondWeapon(Loaded loaded, int modelId, int weapon)
        {
            ActorRecipe worn;
            lock (_lock) worn = _resolver.Resolve(modelId, name => name == "LeftHand" ? weapon : name == "ArmToxicLevel" ? 0 : (int?)null);
            var from = worn?.Parts.Find(p => p.Visible && p.Kind == ActorPartKind.Rigid && p.Section.Equals("Weapon", StringComparison.OrdinalIgnoreCase)
                && p.Source.Replace('\\', '/').IndexOf("/weapon/", StringComparison.OrdinalIgnoreCase) >= 0);
            if (from == null) { loaded.Recipe.Notes.Add("no second weapon " + weapon); return; }
            GmModel gm;
            lock (_lock) _models.TryGetValue(from.ModelPath, out gm);
            if (gm == null)
            {
                try { gm = GmModel.Load(from.ModelPath); }
                catch (Exception e) { loaded.Recipe.Notes.Add(from.ModelPath + ": " + e.Message); return; }
                lock (_lock) _models[from.ModelPath] = gm;
            }
            loaded.Second = new OffhandArm.Weapon { Stance = Array.Exists(gm.Labels, l => l.Name.Equals("gun1", StringComparison.OrdinalIgnoreCase)) ? OffhandArm.PistolStance : 4 };
            var part = new ActorPart { Section = OffhandArm.Slot, Source = from.Source, ModelPath = from.ModelPath, ModelFolder = from.ModelFolder, Kind = ActorPartKind.Rigid, Point = "s_weapon2", Technique = from.Technique };
            part.TextureFolders.AddRange(from.TextureFolders);
            loaded.Recipe.Parts.Add(part);
            loaded.Models.Add((part, gm));
        }

        readonly Dictionary<(GmModel Head, GmModel Hat, bool Mirrored), GmModel> _tucks = new Dictionary<(GmModel, GmModel, bool), GmModel>();

        /// <summary>The hair that would stick out of one of our hats goes inside it (see <see cref="HairTuck"/>), once for
        /// every head and hat. The 0.70 hats keep the 0.70 heads (HatCut). On the loading thread.</summary>
        void TuckHair(Loaded loaded, int hat, int face)
        {
            var model = ItemModelLibrary.Ready(hat);
            var tuck = model?.Tuck;
            var cap = FindLabel(loaded, "s_cap");
            if (tuck == null || !tuck.Covers || cap == null || !SN.Matrix4x4.Invert(cap.Matrix, out var toHat)) return;
            string source = "/" + face.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".ini";
            var heads = new List<(int At, SN.Matrix4x4 ToHat, bool Mirrored)>();
            var points = new List<SN.Vector3>();
            for (int i = 0; i < loaded.Models.Count; i++)
            {
                var (part, gm) = loaded.Models[i];
                if (!part.Visible || !("/" + part.Source.Replace('\\', '/')).EndsWith(source, StringComparison.OrdinalIgnoreCase)) continue;
                var to = toHat;
                bool mirrored = false;
                if (part.Kind == ActorPartKind.Rigid)
                {
                    var label = FindLabel(loaded, part.Point, out var neck);
                    // the mount Build gives it; without its label it stays in bind space (SkinnedHead)
                    mirrored = label != null && label.Matrix.IsIdentity && string.Equals(label.Group, "RigidBone", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(part.Section, "HeadT", StringComparison.OrdinalIgnoreCase) && HeadFitsBetterMirrored(neck, gm);
                    to = (mirrored ? SN.Matrix4x4.CreateScale(-1f, 1f, 1f) : label?.Matrix ?? SN.Matrix4x4.Identity) * toHat;
                }
                heads.Add((i, to, mirrored));
                foreach (var b in gm.Buffers) foreach (var p in b.Positions) points.Add(SN.Vector3.Transform(p, to));
            }
            float brows = HairTuck.Brows(points);
            foreach (var (i, to, mirrored) in heads)
            {
                var (part, gm) = loaded.Models[i];
                var key = (gm, model.Main, mirrored);
                GmModel tucked;
                lock (_lock) _tucks.TryGetValue(key, out tucked);
                if (tucked == null)
                {
                    tucked = tuck.Apply(gm, to, cap.BoneIndex, brows);
                    lock (_lock) _tucks[key] = tucked;
                }
                if (tucked == gm) continue;
                loaded.Models[i] = (part, tucked);
                (loaded.Tucked ??= new Dictionary<GmModel, (int, GmModel)>())[tucked] = (hat, gm);
            }
        }

        static GmModel Stock(Loaded loaded, GmModel gm) => gm != null && loaded.Tucked != null && loaded.Tucked.TryGetValue(gm, out var t) ? t.Stock : gm;

        readonly Dictionary<string, AnFile> _anFiles = new Dictionary<string, AnFile>(StringComparer.OrdinalIgnoreCase);

        AnFile LoadAn(string path)
        {
            lock (_lock) if (_anFiles.TryGetValue(path, out var a)) return a;
            var an = AnFile.Load(path);
            lock (_lock) _anFiles[path] = an;
            return an;
        }

        ActorData Build(Loaded loaded)
        {
            var data = new ActorData { Recipe = loaded.Recipe, Skeleton = loaded.Skeleton, Second = loaded.Second };
            var loc = _assets.Locator;
            var sk = loaded.Skeleton?.Skeleton;
            foreach (var (part, gm) in loaded.Models)
            {
                if (!part.Visible) continue;
                bool glow = part.Technique == 8 && part.Section.Equals("effect", StringComparison.OrdinalIgnoreCase)
                    && part.Source.Replace('\\', '/').IndexOf("/weapon/", StringComparison.OrdinalIgnoreCase) >= 0;
                if (glow && PlainWeapons.NoGlow(part.Source)) continue;
                int rigidBone = -1;
                bool edgeTurn = false;
                HandAxe.Shape axe = default;
                SN.Matrix4x4 rigidMatrix = SN.Matrix4x4.Identity;
                bool skinned = sk != null;
                string turned = "";
                if (sk != null && (part.Kind == ActorPartKind.Rigid || !gm.IsSkinned) && !SkinnedHead(loaded, part, gm))
                {
                    rigidBone = 0;
                    var label = FindLabel(loaded, part.Point, out var labelModel);
                    if (part.Section == OffhandArm.Sheath)
                    {
                        // its origin on the belt's bone; OffhandArm puts it where it belongs
                        rigidBone = Mathf.Clamp(OffhandArm.BeltBone, 0, sk.BoneCount - 1);
                        rigidMatrix = sk.BindWorld[rigidBone];
                    }
                    else if (label != null)
                    {
                        rigidBone = Mathf.Clamp(label.BoneIndex, 0, sk.BoneCount - 1);
                        rigidMatrix = label.Matrix;
                        // 0.70 exports separate RigidBone armour meshes in bind space with X reversed.
                        // E.g. 340205917 sits at +0.237 while bone 17 and its sleeve are on -X. Keep
                        // the named bone (the two arms have different bind heights and depths), and
                        // reflect only a piece on the wrong side. Ignore centreline bone roundoff.
                        if (rigidMatrix.IsIdentity && string.Equals(label.Group, "RigidBone", StringComparison.OrdinalIgnoreCase))
                        {
                            float bindX = sk.BindWorld[rigidBone].M41;
                            bool mirror = MathF.Abs(bindX) > 0.001f && bindX * gm.BoundsCenter.X < 0f;
                            if (string.Equals(part.Section, "HeadT", StringComparison.OrdinalIgnoreCase))
                                mirror = HeadFitsBetterMirrored(Stock(loaded, labelModel), Stock(loaded, gm));
                            if (mirror)
                            {
                                rigidMatrix = SN.Matrix4x4.CreateScale(-1f, 1f, 1f);
                                turned = "|rigidMirrorX";
                            }
                        }
                        bool carried = false;
                        // A weapon recipe can mount its visible mesh on a hidden carrier's
                        // local label ("02"). The carrier itself attaches at the hand socket.
                        foreach (var (carrier, carrierMesh) in loaded.Models)
                        {
                            if (carrier.Visible || carrier.Source != part.Source ||
                                Array.IndexOf(carrierMesh.Labels,label)<0) continue;
                            // The carried weapon sits on the carrier's slot point ([RightWeapon] s_weapon for every weapon
                            // item), except for the axe and long-gun ActionSets, whose clips hold it in the other hand, s_weapon2
                            // (see OffHandSet). A model that mounts on a slot label directly (tools, weapon\0\4001070.ini)
                            // stays on that label.
                            var socket = (OffHandSet(loaded.ActionSet) ? FindLabel(loaded, "s_weapon2") : null) ?? FindLabel(loaded, carrier.Point);
                            if (socket == null) continue;
                            rigidBone = Mathf.Clamp(socket.BoneIndex, 0, sk.BoneCount - 1);
                            rigidMatrix *= socket.Matrix;
                            // That is the whole original mount: the carrier (object\4999999) has its label "02" at identity (0, 0,
                            // -0.01), so the weapon sits on the hand label at the same angle as a tool that mounts there directly
                            // (weapon\0\4001070.ini). The per-model turns of 930172c / 9d78c9f ("half turn round the length",
                            // "gun grip turn") made up for the actor being drawn mirrored (Instantiate) and are gone.
                            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-auditSocketTrace") >= 0)
                            {
                                foreach (var (owner, model) in loaded.Models)
                                    if (Array.IndexOf(model.Labels,socket)>=0)
                                        Debug.Log($"[SocketTrace] {part.ModelPath} -> {carrier.ModelPath}/{part.Point} -> {owner.ModelPath}/{carrier.Point}, bone {rigidBone}, child {label.Matrix}, socket {socket.Matrix}");
                            }
                            // Determine handedness from the blade. A flat effect plane has no cutting edge.
                            var blade = gm;
                            if (glow)
                                foreach (var (other, meshModel) in loaded.Models)
                                    if (other.Source == part.Source && other.Section.Equals("Weapon", StringComparison.OrdinalIgnoreCase))
                                    { blade = meshModel; break; }
                            var carriedTurn = CarriedTurn(loaded.ActionSet, blade);
                            edgeTurn = (BladeSet(loaded.ActionSet) || loaded.ActionSet == HandAxe.Set) && !carriedTurn.IsIdentity;
                            // A tool worn in the left hand on a carrier (the hoes: weapon\0\4000050.ini, object\4000050 on
                            // object\4999999's label "02" at [LeftWeapon] s_weapon2) mounts as the tools on s_weapon2 directly
                            // (below), so it gets their half turn round its length. Bare, the hoe's one-sided blade pointed at the
                            // sky in standing3 / walking3; turned, it hangs down at the right shoulder in both action sets, as a
                            // BBO planter holds it (same model and mount as 0.70, animation_new clips), and in plant3 it strikes
                            // edge first into the soil.
                            if (carriedTurn.IsIdentity && !OffHandSet(loaded.ActionSet) && string.Equals(carrier.Point, "s_weapon2", StringComparison.OrdinalIgnoreCase))
                                carriedTurn = SN.Matrix4x4.CreateRotationZ(MathF.PI);
                            if (!carriedTurn.IsIdentity) { rigidMatrix = carriedTurn * rigidMatrix; turned = carriedTurn.M11 < 0 && carriedTurn.M22 > 0 ? "|m" : "|t"; }
                            // an NPC rig's long gun (the city guards' musket) slides and tilts in the left fist until the stock's
                            // wrist lies in the right fist (see NpcLongGunFit)
                            if (loaded.ActionSet == 6 && !HasSkeletonModel(loaded))
                            {
                                var fit = NpcLongGunFit(loaded, sk, gm, part.ModelPath, rigidMatrix, socket);
                                if (!fit.IsIdentity) { rigidMatrix = fit * rigidMatrix; turned += "|g"; }
                            }
                            carried = true;
                            break;
                        }
                        // A tool that mounts on the left-hand label directly ([LeftWeapon] weapon\0\<id>.ini with POINT s_weapon2:
                        // felling axes, picks, hoes) turns half round its length (the model's Z). The tool clips (stand/walk 1 and
                        // 3, gather, plant3) hold it in both fists; on the bare label matrix the shaft of every such model
                        // (4001040-4001210, 4000120) passes 14-15 cm from the other fist's centre, with the turn 1-4 cm
                        // (male and female rigs), and in plant3 the hoe blade then strikes edge down into the soil.
                        // The second weapon hangs there as it is: the mirror image of a pistol with its half turn on s_weapon.
                        if (part.Section == OffhandArm.Slot) turned += "|o";
                        else if (!carried && string.Equals(part.Point, "s_weapon2", StringComparison.OrdinalIgnoreCase))
                            rigidMatrix = SN.Matrix4x4.CreateRotationZ(MathF.PI) * rigidMatrix;
                        // a hand-mounted model follows the visible fist (see FistShift)
                        var mount = FindLabel(loaded, "s_weapon2") is { } lh && lh.BoneIndex == rigidBone ? lh : FindLabel(loaded, "s_weapon") is { } rh && rh.BoneIndex == rigidBone ? rh : null;
                        if (mount != null)
                        {
                            var shift = FistShift(loaded, rigidBone);
                            if (shift.LengthSquared() > 1e-8f)
                            {
                                rigidMatrix.Translation += shift;
                                turned += "|f" + Mathf.RoundToInt(shift.X * 1000) + "," + Mathf.RoundToInt(shift.Y * 1000) + "," + Mathf.RoundToInt(shift.Z * 1000);
                            }
                        }
                        // The supporting hand follows the measured shaft after a back draw (World/ShaftHand).
                        if ((loaded.ActionSet == ShaftHand.Stance || loaded.ActionSet == 6) && !glow && data.Shaft == null && data.Stock == null && rigidBone == ShaftHand.Holding && sk.BoneCount == OtherSide.Bones && part.Section != OffhandArm.Slot
                            && System.IO.Path.GetFileNameWithoutExtension(loaded.Recipe.AnPath ?? "").ToLowerInvariant() is "woman" or "man"
                            && FindLabel(loaded, "s_weapon") is { } palm && palm.BoneIndex == ShaftHand.Hand)
                        {
                            var fist = palm.Matrix;
                            fist.Translation += FistShift(loaded, ShaftHand.Hand);
                            var toHand = rigidMatrix * sk.InverseBind[rigidBone];
                            var toPalm = fist * sk.InverseBind[ShaftHand.Hand];
                            if (loaded.ActionSet == 6) data.Stock = ShaftHand.Stock(gm, toHand, toPalm);
                            else data.Shaft = ShaftHand.Of(gm, toHand, toPalm);
                        }
                        // a one-handed axe, taken lower on the shaft when too much of it is left below the hand
                        bool second = part.Section == OffhandArm.Slot;
                        if (second ? loaded.Second?.Stance == HandAxe.Set : carried && loaded.ActionSet == HandAxe.Set)
                        {
                            var whole = gm;
                            if (glow)
                                foreach (var (other, meshModel) in loaded.Models)
                                    if (other.Source == part.Source && other.Section.Equals("Weapon", StringComparison.OrdinalIgnoreCase)) { whole = meshModel; break; }
                            axe = HandAxe.Of(whole);
                            if (axe.Slide > 0f) turned += "|s" + Mathf.RoundToInt(axe.Slide * 1000);
                        }
                        // QA only (AgentBridge "weaponturn N"): an extra half turn of every hand-mounted model, default none
                        if (WeaponTurn == 1) rigidMatrix = SN.Matrix4x4.CreateRotationY(MathF.PI) * rigidMatrix;
                        else if (WeaponTurn == 2) rigidMatrix = SN.Matrix4x4.CreateRotationZ(MathF.PI) * rigidMatrix;
                        else if (WeaponTurn == 3) rigidMatrix = SN.Matrix4x4.CreateRotationX(MathF.PI) * rigidMatrix;
                    }
                    else if (part.Point != null) loaded.Recipe.Notes.Add($"{part.Section}: label {part.Point} not found, attached to the root");
                }
                var drawn = axe.Slide > 0f ? SN.Matrix4x4.CreateTranslation(0f, 0f, axe.Slide) * rigidMatrix : rigidMatrix;
                string meshKey = part.ModelPath + "|" + (loaded.Skeleton?.Key ?? "static") + "|" + rigidBone + "|" + part.Point + turned + "|w" + WeaponTurn;
                if (loaded.Tucked != null && loaded.Tucked.TryGetValue(gm, out var tuckedIn)) meshKey += TuckedMark + tuckedIn.Hat;
                if (!_meshes.TryGetValue(meshKey, out var mesh))
                {
                    string meshName = System.IO.Path.GetFileNameWithoutExtension(part.ModelPath);
                    var planes = !glow ? null : ItemModelLibrary.IsKey(part.ModelPath) ? StillPlanes(gm.Objects.Length)
                        : ObjectEffects.WeaponPlanes(loc.Find("motive/" + meshName + ".tsx"), gm.Objects.Length);
                    if (glow && planes == null) { loaded.Recipe.Notes.Add("Missing weapon glow track " + meshName); continue; }
                    // the oars of the world map's small galleys (6011023+, 24+, 39+, 42+) are modelled 40 times too large: the
                    // rest matrix of their motive makes them fit [approx: they stand still, the stroke is not played]
                    if (loaded.Recipe.ObjectId / 1000 == 6011 && meshName.EndsWith("+", StringComparison.Ordinal))
                    {
                        planes = ObjectEffects.WeaponPlanes(loc.Find("motive/" + meshName + ".tsx"), gm.Objects.Length);
                        if (planes == null) { loaded.Recipe.Notes.Add("Missing oar track " + meshName); continue; }
                    }
                    mesh = BuildMesh(gm, meshName, sk, rigidBone, drawn, planes, out _);
                    if (mesh == null) continue;
                    if (skinned) mesh.bindposes = loaded.Skeleton.Bindposes;
                    _meshes[meshKey] = mesh;
                }
                var objMats = ObjectMaterials(gm);
                var mats = new Material[objMats.Count];
                for (int i = 0; i < objMats.Count; i++)
                {
                    string texPath = null;
                    int mi = objMats[i];
                    if (mi >= 0 && mi < gm.Materials.Length)
                    {
                        int ti = gm.Materials[mi].DiffuseTexture;
                        if (ti >= 0 && ti < gm.Textures.Length && ItemModelLibrary.IsKey(part.ModelPath)) texPath = ItemModelTexture(part, gm.Textures[ti]);
                        else if (ti >= 0 && ti < gm.Textures.Length)
                        {
                            texPath = loc.FindTexture(gm.Textures[ti], part.TextureFolders, part.ModelFolder);
                            if (texPath == null)
                            {
                                string near = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(part.ModelPath) ?? "", gm.Textures[ti] + ".tx");
                                if (System.IO.File.Exists(near)) texPath = near;
                            }
                            if (texPath == null) texPath = DefaultFolderTexture(loc, gm.Textures[ti], part.TextureFolders);
                            if (texPath == null) texPath = EquipmentTextures.FindMissing(loc, part, gm.Textures[ti]);
                        }
                    }
                    // world-map toy ships (60110nn, technicexp [2] island_obj): lit modulate2x look; the mirrored reflection
                    // part (6011NNNa, object\sails\reflection\) faces away from the sun and only gets the ambient share
                    float gamma = 0f;
                    if (loaded.Recipe.ObjectId / 1000 == 6011)
                        // reflection 1.35 (was 1.05): audit 3 183-ocean-sailing-62 shows it at ~1.5x the water's green, ours read ~1.15x
                        gamma = part.TextureFolders.Exists(f => f.IndexOf("reflection", StringComparison.OrdinalIgnoreCase) >= 0) ? 1.35f : 1.1f;
                    // the part's TECHNIC decides whether the texture alpha is coverage at all (see TechniqueAlpha)
                    var alpha = ItemModelLibrary.IsKey(texPath) ? (Opaque: ItemModelLibrary.Opaque(texPath), Cutoff: -1f) : TechniqueAlpha(part.Technique);
                    mats[i] = glow ? _assets.WeaponGlow(texPath) : _assets.ActorMaterial(texPath, gamma, alpha.Opaque, alpha.Cutoff, ItemModelLibrary.IsKey(texPath) && GlbModels.OneSided(gm.Materials[mi]));
                }
                float reach = 0f;
                bool pistol = part.Section == OffhandArm.Slot ? loaded.Second?.Blade == false :
                    loaded.ActionSet == 5 && part.Section == "Weapon";
                data.Parts.Add(new PartData { Part = part, Mesh = mesh, Materials = mats, Skinned = skinned, FourBones = skinned && rigidBone < 0 && Array.Exists(gm.Buffers, b => b.FourWeights != null), UsesAttachmentSocket = rigidBone >= 0, EdgeTurn = edgeTurn, Mount = rigidMatrix, Bone = rigidBone, Length = rigidBone >= 0 ? LengthOf(gm, pistol, out reach) : 0f, Reach = reach + axe.Slide, Axe = axe, Axis = pistol ? Vector3.right : Vector3.forward });
                foreach (var l in gm.Labels)
                {
                    var lp = l.Position;
                    int lb = -1;
                    if (rigidBone >= 0) { lp = SN.Vector3.Transform(lp, drawn); lb = rigidBone; }
                    else if (skinned) lb = Mathf.Clamp(l.BoneIndex, 0, sk.BoneCount - 1);
                    data.Points.Add(new ActorPoint { Group = l.NodeName, Name = part.Section == OffhandArm.Slot ? OffhandArm.Slot + l.Name : l.Name, Section = part.Section, Bone = lb, Position = new Vector3(lp.X, lp.Y, lp.Z) });
                }
            }
            return data;
        }

        /// <summary>The glow planes of our own weapons: where they were modelled, without a pulse.</summary>
        static (Matrix4x4 Placement, Vector3 Pulse)[] StillPlanes(int count)
        {
            var planes = new (Matrix4x4, Vector3)[count];
            for (int i = 0; i < count; i++) planes[i] = (Matrix4x4.identity, Vector3.zero);
            return planes;
        }

        /// <summary>QA (MonsterAudit "before" pass): the rule before TechniqueAlpha, alpha-cut at 0.5 unless TECHNIC 4.</summary>
        public static bool LegacyAlpha;

        static readonly Dictionary<int, (bool Opaque, float Cutoff)> TechniqueAlphaCache = new Dictionary<int, (bool, float)>();

        /// <summary>
        /// How an actor part's TECHNIC treats the texture alpha, from the install's own data: resource\ini\technicexp.ini
        /// [TECHNIC] names the technique block (SYTN: lit, not faded; every creature and NPC ini has SUNTRACE 1), and that
        /// block's first pass in DLL\Techniques (ShaMaterials.Library) sets the alpha states the engine draws with:
        /// - [0] Animation / AnimationNoLight: AlphaTestEnable = false, AlphaBlendEnable = false, AlphaOp disable. The
        ///   texture alpha is ignored: opaque. 0.70 creatures with TECHNIC 0 keep a gloss mask there, near 0 over most of
        ///   the skin (3324074 / 3324075 cannibal crocodiles: 99.6 % of 3324074b00.tga below 128, 53 such textures on
        ///   TECHNIC 0 creature parts), so the old 0.5 cut-out left the crocodiles all but invisible (04-guns.mp4).
        /// - [1] tgaAnimation: AlphaTestEnable = true (+ srcalpha blending): a real cut-out (fur fringes, wings).
        /// - [3] etga: alpha test greater 0x10; [5] etga_colorkey: alpha test greater 0x40 (cut-out at that reference).
        /// - [2] island_obj and [4] doubletex set no alpha state: the actor draw has no alpha test then. TECHNIC 4 parts
        ///   (436 gloss-masked textures on 322 garments and creature bodies, next to an env.tga layer) are solid in 0.70.
        /// Effect techniques (6..13: alpha7, motive*, particles) are skipped by ActorResolver.SkipEffects.
        /// Without technicexp.ini or the .sha library: the earlier rule (opaque only for TECHNIC 4).
        /// Cutoff -1 = the shader's default 0.5 (no AlphaRef in the block).
        /// </summary>
        public (bool Opaque, float Cutoff) TechniqueAlpha(int technic)
        {
            if (LegacyAlpha) return (technic == 4, -1f);
            lock (TechniqueAlphaCache)
                if (TechniqueAlphaCache.TryGetValue(technic, out var hit)) return hit;
            (bool, float) result = (technic == 4, -1f);
            try
            {
                string path = _assets.Locator.Find("ini/technicexp.ini");
                var section = path != null ? OpenVCO.Formats.Ini.IniFile.Load(path).GetSection(technic.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
                string block = section?.Get("SYTN")?.Trim();
                var states = !string.IsNullOrEmpty(block) ? ShaMaterials.Library?.Find(block)?.FirstPass?.States : null;
                if (states != null)
                    result = states.AlphaTestEnable == true
                        ? (false, states.AlphaRef.HasValue ? Mathf.Clamp01(states.AlphaRef.Value / 255f) : -1f)
                        : (true, -1f);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] technicexp " + technic + ": " + e.Message); }
            lock (TechniqueAlphaCache) TechniqueAlphaCache[technic] = result;
            return result;
        }

        // The head bone is on the centreline. Compare the shared seam with the skinned hair
        // instead of using the bone's X. In 0.70, face 3101008 styles 0 and 1 have 12 matching
        // seam positions reflected and only 5 as exported. Symmetric cuts keep their original UVs.
        bool HeadFitsBetterMirrored(GmModel hair, GmModel head)
        {
            lock (_headMirrors) if (_headMirrors.TryGetValue((hair, head), out bool cached)) return cached;
            var seen = new HashSet<SN.Vector3>();
            const float toleranceSq = 0.001f * 0.001f; // ignore sub-millimetre export differences
            int gain = 0;
            foreach (var source in hair.Buffers)
            foreach (var p in source.Positions)
            {
                if (!seen.Add(p)) continue; // UV splits duplicate vertices
                var reflected = new SN.Vector3(-p.X, p.Y, p.Z);
                bool direct = false, flipped = false;
                foreach (var target in head.Buffers)
                foreach (var q in target.Positions)
                {
                    direct |= SN.Vector3.DistanceSquared(p, q) <= toleranceSq;
                    flipped |= SN.Vector3.DistanceSquared(reflected, q) <= toleranceSq;
                    if (direct && flipped) break;
                }
                if (direct != flipped) gain += flipped ? 1 : -1;
            }
            lock (_headMirrors) _headMirrors[(hair, head)] = gain > 0; // asked on the loading threads too (TuckHair)
            return gain > 0;
        }

        /// <summary>Whether the actor is a player rig: a hidden skinned skeleton model (man.GM / woman.GM) under the visible
        /// body parts. NPC rigs are one visible skinned model that carries the labels itself.</summary>
        static bool HasSkeletonModel(Loaded loaded)
        {
            foreach (var (part, model) in loaded.Models)
                if (!part.Visible && part.Kind == ActorPartKind.Skinned) return true;
            return false;
        }

        static readonly Dictionary<string, SN.Matrix4x4> _gunFits = new Dictionary<string, SN.Matrix4x4>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The long gun of an NPC rig (ActionSet 6 on man.ani: the city guards, 3201047 / 3205009 / 3205127 with the
        /// musket 4000191) in its left fist, s_weapon2. The rig's standing6 / walking6 put the right fist (s_weapon) on the gun
        /// about 0.5 m behind the left one, but each NPC model has its own bone lengths (its .BON), and the musket is longer in
        /// the butt than the players' long gun 4001350 the stance was fitted to (1473692): the right fist sat on the butt's
        /// thick end (8-10 cm across, wider than the fist, so the stock covered the hand) and missed the stock's line by 2 cm
        /// (3205127), 10 cm (3201047) or 20 cm (3205009). This turn, in the gun's own frame, first slides the gun along its
        /// length so the slimmest section of the stock behind the lock (the wrist, 4.5 cm across on the musket) comes to the
        /// right fist's depth, then tilts it about the left fist (which stays on the fore-stock) until the stock passes through
        /// the right fist: the fist closes round the wrist, as the BBO Dungeon Guards hold it. The fist is averaged over the
        /// standing6 and walking6 clips. Identity when the rig lacks those clips or the labels.</summary>
        static SN.Matrix4x4 NpcLongGunFit(Loaded loaded, Skeleton sk, GmModel gun, string gunPath, SN.Matrix4x4 mount, GmLabel left)
        {
            var right = FindLabel(loaded, "s_weapon");
            var clips = loaded.Skeleton?.Clips;
            if (sk == null || right == null || left == null || clips == null) return SN.Matrix4x4.Identity;
            string key = loaded.Skeleton.Key + "|" + gunPath + "|" + mount.GetHashCode();
            lock (_gunFits) if (_gunFits.TryGetValue(key, out var cached)) return cached;
            var fit = SN.Matrix4x4.Identity;
            var grip = SN.Vector3.Zero;
            int samples = 0;
            foreach (string name in new[] { "standing6", "walking6" })
            {
                var clip = clips.Find(name);
                if (clip == null) continue;
                for (int k = 0; k < 4; k++)
                {
                    var world = sk.Evaluate(clip.StartFrame + (k + 0.5f) / 4f * (clip.EndFrame - clip.StartFrame));
                    if (!SN.Matrix4x4.Invert(mount * sk.InverseBind[left.BoneIndex] * world[left.BoneIndex], out var toGun)) continue;
                    var fist = SN.Vector3.Transform(right.Matrix.Translation, sk.InverseBind[right.BoneIndex] * world[right.BoneIndex]);
                    grip += SN.Vector3.Transform(fist, toGun);
                    samples++;
                }
            }
            if (samples > 0)
            {
                grip /= samples;
                float zMin = float.MaxValue;
                foreach (var obj in gun.Objects)
                {
                    if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                    var b = gun.Buffers[obj.BufferIndex];
                    for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++) zMin = Math.Min(zMin, b.Positions[v].Z);
                }
                // the wrist: the slimmest cross-section between 10 cm in from the butt and half way to the left fist
                float wristZ = 0f, best = float.MaxValue;
                SN.Vector2 centre = default;
                for (float z = zMin + 0.1f; z < 0.5f * zMin; z += 0.01f)
                {
                    if (!GunSection(gun, z, out var lo, out var hi)) continue;
                    float area = (hi.X - lo.X) * (hi.Y - lo.Y);
                    if (area < best - 1e-6f) { best = area; wristZ = z; centre = (lo + hi) * 0.5f; }
                }
                // only a fist well behind the left one, on the rear half of the gun
                if (best < float.MaxValue && grip.Z < -0.1f && grip.Z > zMin)
                {
                    float slide = grip.Z - wristZ;
                    var from = SN.Vector3.Normalize(new SN.Vector3(centre.X, centre.Y, grip.Z));
                    var to = SN.Vector3.Normalize(grip);
                    var axis = SN.Vector3.Cross(from, to);
                    float angle = MathF.Acos(Math.Clamp(SN.Vector3.Dot(from, to), -1f, 1f));
                    var tilt = axis.LengthSquared() > 1e-10f && angle < 0.6f ? SN.Matrix4x4.CreateFromAxisAngle(SN.Vector3.Normalize(axis), angle) : SN.Matrix4x4.Identity;
                    if (MathF.Abs(slide) < 0.3f) fit = SN.Matrix4x4.CreateTranslation(0f, 0f, slide) * tilt;
                }
            }
            lock (_gunFits) _gunFits[key] = fit;
            return fit;
        }

        /// <summary>The extent in X / Y of a model's surface where the plane at depth z cuts it (false: it does not).</summary>
        static bool GunSection(GmModel model, float z, out SN.Vector2 lo, out SN.Vector2 hi)
        {
            lo = new SN.Vector2(float.MaxValue);
            hi = new SN.Vector2(float.MinValue);
            bool any = false;
            var corner = new SN.Vector3[3];
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                for (int t = 0; t < obj.TriangleCount; t++)
                {
                    int at = (obj.FirstTriangle + t) * 3;
                    for (int c = 0; c < 3; c++) corner[c] = b.Positions[obj.FirstVertex + model.Indices[at + c]];
                    for (int e = 0; e < 3; e++)
                    {
                        var p = corner[e];
                        var q = corner[(e + 1) % 3];
                        if ((p.Z - z) * (q.Z - z) >= 0f) continue;
                        var cut = p + (q - p) * ((z - p.Z) / (q.Z - p.Z));
                        lo = SN.Vector2.Min(lo, new SN.Vector2(cut.X, cut.Y));
                        hi = SN.Vector2.Max(hi, new SN.Vector2(cut.X, cut.Y));
                        any = true;
                    }
                }
            }
            return any;
        }

        static GmLabel FindLabel(Loaded loaded, string point) => FindLabel(loaded, point, out _);

        static GmLabel FindLabel(Loaded loaded, string point, out GmModel mount)
        {
            mount = null;
            if (string.IsNullOrEmpty(point)) return null;
            foreach (var (_, gm) in loaded.Models)
                foreach (var l in gm.Labels)
                    if (string.Equals(l.Name, point, StringComparison.OrdinalIgnoreCase))
                    {
                        mount = gm;
                        return l;
                    }
            return null;
        }

        /// <summary>The [HeadT] of faces 3101023-3101030 is the whole skinned head once more and names a mount label no model has.
        /// It follows its own bones: fixed to the root it would stay behind when the head moves.</summary>
        static bool SkinnedHead(Loaded loaded, ActorPart part, GmModel gm) =>
            gm.IsSkinned && string.Equals(part.Section, "HeadT", StringComparison.OrdinalIgnoreCase) && FindLabel(loaded, part.Point) == null;

        static List<int> ObjectMaterials(GmModel model)
        {
            var mats = new List<int>();
            foreach (var obj in model.Objects)
                if (obj.TriangleCount > 0 && obj.VertexCount > 0) mats.Add(obj.MaterialIndex);
            return mats;
        }

        /// <summary>
        /// A texture the item folder lacks, from the folder's default "0" sibling (a %d folder filled by TPnADJUST, e.g.
        /// object\sails\2900000\ -> object\sails\0\): the world-map junks (6011009, 6011024, 6011031, 6011040..44,
        /// 6011046) name fan.tga, which the plain sail item 2900000 does not ship, and drew their sails white.
        /// </summary>
        static string DefaultFolderTexture(OpenVCO.Formats.ResourceLocator loc, string texture, List<string> folders)
        {
            foreach (string f in folders)
            {
                string t = f.TrimEnd('\\', '/');
                int cut = t.Length;
                while (cut > 0 && char.IsDigit(t[cut - 1])) cut--;
                if (cut == t.Length || cut == 0 || (t[cut - 1] != '\\' && t[cut - 1] != '/') || t.Substring(cut) == "0") continue;
                string hit = loc.FindTexture(texture, new[] { t.Substring(0, cut) + "0" });
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>D3D row-vector matrix -> Unity column-vector matrix (transpose; same handedness).</summary>
        public static Matrix4x4 ToUnity(SN.Matrix4x4 m)
        {
            var u = new Matrix4x4();
            u.m00 = m.M11; u.m01 = m.M21; u.m02 = m.M31; u.m03 = m.M41;
            u.m10 = m.M12; u.m11 = m.M22; u.m12 = m.M32; u.m13 = m.M42;
            u.m20 = m.M13; u.m21 = m.M23; u.m22 = m.M33; u.m23 = m.M43;
            u.m30 = m.M14; u.m31 = m.M24; u.m32 = m.M34; u.m33 = m.M44;
            return u;
        }

        /// <summary>One mesh per GM, one submesh per object. With a skeleton every vertex gets bone weights: skinned buffers use
        /// their two bones (A with weight w, B with 1 - w), our own models up to four; rigid parts are moved by rigidMatrix and bound to rigidBone.</summary>
        static float LengthOf(GmModel model, bool pistol, out float reach)
        {
            float least = float.MaxValue, most = float.MinValue;
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0) continue;
                var at = model.Buffers[obj.BufferIndex].Positions;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    float d = pistol ? at[v].X : at[v].Z;
                    least = Mathf.Min(least, d);
                    most = Mathf.Max(most, d);
                }
            }
            reach = Mathf.Max(0f, most);
            return Mathf.Max(0f, most - least);
        }

        static Mesh BuildMesh(GmModel model, string name, Skeleton sk, int rigidBone, SN.Matrix4x4 rigidMatrix,
            (Matrix4x4 Placement, Vector3 Pulse)[] planes, out int[] objectMaterials)
        {
            var pos = new List<Vector3>(model.VertexCount);
            var nrm = new List<Vector3>(model.VertexCount);
            var uv = new List<Vector2>(model.VertexCount);
            var weights = sk != null ? new List<BoneWeight>(model.VertexCount) : null;
            var subs = new List<int[]>();
            var mats = new List<int>();
            int boneCount = sk?.BoneCount ?? 0;
            bool rigid = rigidBone >= 0;
            var glowDelta = planes != null ? new List<Vector3>() : null;
            int objectIndex = -1;
            foreach (var obj in model.Objects)
            {
                objectIndex++;
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                int baseIndex = pos.Count;
                bool bufferSkinned = b.IsSkinned && b.BoneIndices != null && b.BlendWeights != null;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    var p = b.Positions[v];
                    var n = b.Normals.Length > v ? b.Normals[v] : SN.Vector3.UnitY;
                    if (planes != null)
                    {
                        var (rest, pulse) = planes[objectIndex];
                        Vector3 local = new Vector3(p.X, p.Y, p.Z);
                        var delta = rest.MultiplyVector(Vector3.Scale(local, pulse));
                        var d = SN.Vector3.TransformNormal(new SN.Vector3(delta.x, delta.y, delta.z), rigidMatrix);
                        glowDelta.Add(new Vector3(d.X, d.Y, d.Z));
                        var placed = rest.MultiplyPoint3x4(local);
                        p = new SN.Vector3(placed.x, placed.y, placed.z);
                    }
                    if (rigid)
                    {
                        p = SN.Vector3.Transform(p, rigidMatrix);
                        n = SN.Vector3.TransformNormal(n, rigidMatrix);
                    }
                    pos.Add(new Vector3(p.X, p.Y, p.Z));
                    nrm.Add(new Vector3(n.X, n.Y, n.Z));
                    if (b.UVs.Length > 0 && b.UVs[0].Length > v) { var t = b.UVs[0][v]; uv.Add(float.IsFinite(t.X) && float.IsFinite(t.Y) ? new Vector2(t.X, 1f - t.Y) : Vector2.zero); } else uv.Add(Vector2.zero);
                    if (weights == null) continue;
                    var bw = new BoneWeight();
                    if (!rigid && bufferSkinned && b.FourWeights != null)
                    {
                        int Bone(int k) => b.BoneIndices[v * 4 + k] < boneCount ? b.BoneIndices[v * 4 + k] : 0;
                        bw.boneIndex0 = Bone(0); bw.weight0 = b.FourWeights[v * 4];
                        bw.boneIndex1 = Bone(1); bw.weight1 = b.FourWeights[v * 4 + 1];
                        bw.boneIndex2 = Bone(2); bw.weight2 = b.FourWeights[v * 4 + 2];
                        bw.boneIndex3 = Bone(3); bw.weight3 = b.FourWeights[v * 4 + 3];
                    }
                    else if (!rigid && bufferSkinned)
                    {
                        int a = b.BoneIndices[v * 4], c = b.BoneIndices[v * 4 + 1];
                        float w = Mathf.Clamp01(b.BlendWeights[v]);
                        if (a >= boneCount) a = 0;
                        if (c >= boneCount) c = 0;
                        if (a == c) { bw.boneIndex0 = a; bw.weight0 = 1f; }
                        else if (w >= 0.5f) { bw.boneIndex0 = a; bw.weight0 = w; bw.boneIndex1 = c; bw.weight1 = 1f - w; }
                        else { bw.boneIndex0 = c; bw.weight0 = 1f - w; bw.boneIndex1 = a; bw.weight1 = w; }
                    }
                    else
                    {
                        bw.boneIndex0 = rigid ? rigidBone : 0;
                        bw.weight0 = 1f;
                    }
                    weights.Add(bw);
                }
                var tris = new int[obj.TriangleCount * 3];
                int i = 0;
                // a mirrored rigid part (armour or CarriedTurn) turns its triangles inside out: wind them the other way
                bool flip = rigid && rigidMatrix.GetDeterminant() < 0f;
                for (int t = 0; t < obj.TriangleCount; t++)
                {
                    int at = (obj.FirstTriangle + t) * 3;
                    tris[i++] = baseIndex + model.Indices[at];
                    tris[i++] = baseIndex + model.Indices[flip ? at + 2 : at + 1];
                    tris[i++] = baseIndex + model.Indices[flip ? at + 1 : at + 2];
                }
                subs.Add(tris);
                mats.Add(obj.MaterialIndex);
            }
            objectMaterials = mats.ToArray();
            if (pos.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            if (glowDelta != null) mesh.AddBlendShapeFrame("Weapon glow", 100, glowDelta.ToArray(), null, null);
            if (weights != null) mesh.boneWeights = weights.ToArray();
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Creates the visual hierarchy under parent: "Model" with the bone transforms and one renderer per part.
        /// Returns the model root; its ActorAnimator (if the actor has a skeleton) plays the .ani clips.</summary>
        public GameObject Instantiate(ActorData data, Transform parent)
        {
            var root = new GameObject("Model " + data.Recipe.ObjectId);
            root.transform.SetParent(parent, false);
            Transform[] bones = null;
            ActorAnimator animator = null;
            var sk = data.Skeleton?.Skeleton;
            if (sk != null)
            {
                // The engine draws a skinned actor mirrored left-right against the raw .GM / .ani data: the [RightWeapon]
                // label s_weapon (Bip01 R Hand, bone 19) lies at -X, which is the actor's left when it faces +Z as here.
                // Bounty Bay Online 1.9 (same engine, same data) next to this client on one server: the weapon and the
                // wave (216) are in the actor's right hand there and were in its left here. Mirroring the root puts both
                // in the right hand and the hand-mounted models at their original angle (forward from the fist).
                root.transform.localScale = new Vector3(-1f, 1f, 1f);
                bones = new Transform[sk.BoneCount];
                for (int i = 0; i < bones.Length; i++) bones[i] = new GameObject("bone" + i).transform;
                for (int i = 0; i < bones.Length; i++)
                {
                    int p = sk.Parents[i];
                    bones[i].SetParent(p >= 0 && p < bones.Length && p != i ? bones[p] : root.transform, false);
                }
                animator = root.AddComponent<ActorAnimator>();
                animator.Init(data.Skeleton, bones);
                animator.Shaft = data.Shaft;
            }
            foreach (var part in data.Parts)
            {
                var obj = InstantiatePart(part, root.transform, bones);
                if (animator != null && part.IsHandItem) animator.RegisterHandItem(obj);
                if (animator != null && part.Part.Section == OffhandArm.Slot) animator.OffHandItem = obj;
                if (animator != null && part.Part.Section == OffhandArm.Sheath) { animator.OffHandSheath = obj; obj.SetActive(false); }
            }
            return root;
        }

        // The player recipe has a StallID slot, but the emulator sends only the title and
        // open state. Use the compact goods display (0.70 objects/4002033.ini, TECHNIC 2)
        // as a default. MODELTYPE 9 is scenery, not part of the seller's animated skeleton.
        PartData _stall;
        bool _stallLoaded;

        public void AttachStall(Transform owner)
        {
            if (!_stallLoaded)
            {
                _stallLoaded = true;
                try
                {
                    const int id = 4002033;
                    var path = _assets.Locator.FindModel("object/4002033.gm");
                    if (path == null) return;
                    var part = new ActorPart { Section = "Stall", ModelPath = path, ModelFolder = "object", Technique = 2 };
                    part.TextureFolders.Add("object");
                    var loaded = new Loaded { Recipe = new ActorRecipe { ObjectId = id } };
                    loaded.Models.Add((part, GmModel.Load(path)));
                    var display = Build(loaded);
                    if (display.Drawable) _stall = display.Parts[0];
                }
                catch (Exception ex) { Debug.LogWarning("[OpenVCO] stall display: " + ex.Message); }
            }
            if (_stall == null) return;
            // The GM origin is at the seller's feet. Its counter already sits forward of
            // the origin. Picking the counter resolves to its parent EntityView.
            var stall = InstantiatePart(_stall, owner, null);
            var hit = stall.AddComponent<BoxCollider>();
            hit.center = _stall.Mesh.bounds.center;
            hit.size = _stall.Mesh.bounds.size;
        }

        public static GameObject InstantiatePart(PartData part, Transform root, Transform[] bones)
        {
            var go = new GameObject(part.Part.Section.Length > 0 ? part.Part.Section : System.IO.Path.GetFileNameWithoutExtension(part.Part.ModelPath));
            go.transform.SetParent(root, false);
            if (part.Skinned && bones != null)
            {
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = part.Mesh;
                smr.bones = bones;
                smr.rootBone = root;
                var b = part.Mesh.bounds;
                b.Expand(1.0f);
                // down to the ground: the head of someone who sits or lies was cut away when the camera came close
                b.Encapsulate(new Vector3(b.min.x, 0, b.min.z));
                smr.localBounds = b;
                smr.sharedMaterials = part.Materials;
                smr.quality = part.FourBones ? SkinQuality.Bone4 : SkinQuality.Bone2;
                if (part.Mesh.blendShapeCount > 0)
                {
                    smr.shadowCastingMode = ShadowCastingMode.Off;
                    smr.receiveShadows = false;
                    go.AddComponent<WeaponGlowPulse>().Target = smr;
                }
                else OpenVCO.World.LitShadows.Register(smr);
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = part.Materials;
                OpenVCO.World.LitShadows.Register(mr);
            }
            return go;
        }
    }
}



using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OpenVCO.Game;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.World
{
    /// <summary>
    /// Draws a character with a character pack model instead of its native head, hair and body: the pack model follows the
    /// native skeleton (PlayerRigRetarget), the worn garment is the pack's fitted copy of the stock outfit (FIT1, skinned to
    /// the pack joints), body under the cloth is cut by the outfit's exposure data, hats and weapons stay the native parts
    /// (weapons follow the pack's hands). Without a fit for the worn garment the character keeps its native look.
    /// </summary>
    [DefaultExecutionOrder(200)]   // after ActorAnimator.LateUpdate has posed the native bones
    public sealed class PackAvatar : MonoBehaviour
    {
        /// <summary>Pack avatars alive (capped by ClientConfig.MaxPackAvatars; the rest keep the native look).</summary>
        public static int Live { get; private set; }
        public CharacterPack Pack { get; private set; }
        public GameObject Model { get; private set; }

        /// <summary>The pack has taken over the pose of this frame.</summary>
        internal event Action Posed;
        internal Transform Head { get; private set; }
        /// <summary>The hand that holds weapon and pipe (native bone 19).</summary>
        internal Transform Hand => _retarget.Hand(0);
        /// <summary>Moves that hand, the arm follows and the hand keeps its turn.</summary>
        internal void MoveHand(Vector3 by) => _retarget.MoveHand(0, by);

        PlayerRigRetarget _retarget;
        readonly List<(Transform socket, Transform driver, Transform wrist, Transform nativeWrist)> _sockets =
            new List<(Transform, Transform, Transform, Transform)>();
        bool _counted;

        // These five 0.70 body recipes store gloss in alpha despite TECHNIC 0 (stock data, not pack data).
        static readonly int[] GlossAlphaOutfits = { 3403064, 3403066, 3403070, 3403301, 3403305 };
        static readonly Dictionary<string, byte[]> ModelHashes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Character pack id of an entity (server property CharModel), or null.</summary>
        public static string PackIdOf(IReadOnlyDictionary<string, object> properties)
            => properties != null && properties.TryGetValue("CharModel", out object v) && v is string s && CharacterPacks.ValidId(s) ? s : null;

        /// <summary>
        /// Puts the pack model on a freshly instantiated native actor (its bones still in the bind pose). Null when the pack is
        /// not loaded, the actor is not a player rig of the pack's sex, the avatar cap is reached, or the worn garment has no
        /// fit in the pack: the actor then stays native.
        /// </summary>
        public static PackAvatar Attach(GameObject actor, ActorFactory.ActorData data, CharacterPack pack, IReadOnlyDictionary<string, int> props)
        {
            if (actor == null || data == null || pack?.Template == null) return null;
            var anim = actor.GetComponent<ActorAnimator>();
            if (anim == null || anim.Bones == null || anim.Bones.Count != 26) return null;
            if (Live >= Mathf.Max(0, Core.ClientConfig.Current.MaxPackAvatars)) return null;
            int outfit = props != null && props.TryGetValue("BodyType", out int bt) ? bt : 0;
            // the sex of the look (server CharacterSex): an even Face is a female head, without a Face an even garment
            int face = props != null && props.TryGetValue("Face", out int fc) ? fc : 0;
            bool female = face != 0 ? face % 2 == 0 : outfit != 0 && outfit % 2 == 0;
            if (female != pack.Female) return null;
            if (!pack.HasOutfit(outfit))
            {
                Debug.Log($"[OpenVCO] character pack {pack.Id}: no fit for outfit {outfit}, native look");
                return null;
            }
            var avatar = actor.AddComponent<PackAvatar>();
            // The fit's bind poses, the retarget's rest offsets and the hat socket come from world matrices. Under a parent
            // scaled to zero (the character preview hides a stand that way while it loads) those matrices are singular: the
            // pack bones went NaN (an invisible character at character select) and the fit was cached with broken bind
            // poses for every later wearer (a spiky garment in the world). Built at the actor's own transform instead.
            var parent = actor.transform.parent;
            var s = parent ? parent.lossyScale : Vector3.one;
            bool detach = Mathf.Abs(s.x * s.y * s.z) < 1e-9f;
            if (detach) actor.transform.SetParent(null, false);
            try
            {
                if (avatar.Build(actor, data, pack, anim, outfit)) return avatar;
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] character pack {pack.Id}: {e.Message}, native look"); }
            finally { if (detach && actor) actor.transform.SetParent(parent, false); }
            avatar.Undo(actor);
            return null;
        }

        readonly List<Renderer> _hidden = new List<Renderer>();
        readonly List<GameObject> _added = new List<GameObject>();

        void Undo(GameObject actor)
        {
            foreach (var r in _hidden) if (r) r.enabled = true;
            foreach (var go in _added) if (go) Destroy(go);
            if (Model) Destroy(Model);
            Destroy(this);
        }

        bool Build(GameObject actor, ActorFactory.ActorData data, CharacterPack pack, ActorAnimator anim, int outfit)
        {
            Pack = pack;
            var root = actor.transform;
            var model = Instantiate(pack.Template, root, false);
            model.name = "character pack " + pack.Id;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * pack.Manifest.scale;
            model.SetActive(true);
            Model = model;
            var joints = model.GetComponentsInChildren<Transform>(true);
            Transform Joint(string name) => Array.Find(joints, t => t.name == name)
                ?? throw new InvalidDataException("missing joint " + name);

            // FIT1 outfits are skinned to the 26 slots + the pack's extra joints, bound at rest relative to the model root.
            var costumeBones = pack.Manifest.slotJoints.Select(Joint).Concat(pack.ExtraJoints.Select(Joint)).ToArray();
            var costumeBind = Array.ConvertAll(costumeBones, t => t.worldToLocalMatrix * model.transform.localToWorldMatrix);
            var parts = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            // Appended joints take the body's own bind matrices (helper bones rest away from their skin bind pose).
            // The body meshes decide first, then the other exposure meshes (head), then the rest; the first mesh that
            // binds a joint wins: hair, brows or eyes can be skinned in another space (Skyrim hair is bound 1.7 m off
            // for Spine2 / Head), and taking their bind pulled every cloth vertex on that joint up into a spike.
            var bound = new bool[costumeBones.Length];
            var sources = parts.OrderBy(p => pack.BodyMeshes != null && pack.BodyMeshes.IsMatch(p.name) ? 0
                : pack.ExposureMeshes != null && pack.ExposureMeshes.IsMatch(p.name) ? 1 : 2);
            foreach (var part in sources)
            {
                var poses = part.sharedMesh ? part.sharedMesh.bindposes : null;
                if (poses == null || poses.Length != part.bones.Length) continue;
                var toPart = part.transform.worldToLocalMatrix * model.transform.localToWorldMatrix;
                for (int b = 26; b < costumeBones.Length; b++)
                {
                    if (bound[b]) continue;
                    int k = Array.IndexOf(part.bones, costumeBones[b]);
                    if (k >= 0) { costumeBind[b] = poses[k] * toPart; bound[b] = true; }
                }
            }
            _retarget = new PlayerRigRetarget(root, model, anim.Bones);
            Head = Joint(pack.Manifest.slotJoints[15]);
            foreach (var r in parts)
            {
                r.quality = SkinQuality.Bone4;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.updateWhenOffscreen = false;
                var b = r.localBounds; b.Expand(0.6f); r.localBounds = b;
            }

            // native parts: the worn garment becomes the pack fit, hats and weapons stay, head / hair / base body go
            var bones = anim.Bones.ToArray();
            var hats = new List<SkinnedMeshRenderer>();
            ItemModel ownHat = null; ActorFactory.PartData hatPart = null;
            int fitted = 0;
            foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.transform.IsChildOf(model.transform)) continue;
                var mesh = renderer is SkinnedMeshRenderer s ? s.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                var part = data.Parts.Find(p => p.Mesh == mesh);
                if (part == null) continue;
                string source = (part.Part.Source ?? "").Replace('\\', '/');
                bool hat = source.IndexOf("/hat/", StringComparison.OrdinalIgnoreCase) >= 0;
                if (part.IsHandItem) { Socket(renderer, part, model, bones); continue; }
                if (part.Part.Section == OffhandArm.Sheath) continue; // hangs on the belt of whatever figure
                if (hat)
                {
                    if (renderer is SkinnedMeshRenderer h) hats.Add(h);
                    if (int.TryParse(Path.GetFileNameWithoutExtension(source), out int hatId) && ItemModelIds.Kind(hatId) == ItemModelKind.Hat) { ownHat = ItemModelLibrary.Ready(hatId); hatPart = part; }
                    continue;
                }
                bool garment = int.TryParse(Path.GetFileNameWithoutExtension(source), out int id) && id == outfit;
                if (garment && part.Skinned && !part.UsesAttachmentSocket)
                {
                    var fit = Fit(pack, part, outfit, costumeBind);
                    if (fit == null) return false;
                    AddFitted(pack, part, fit, outfit, costumeBones, model.transform, root);
                    fitted++;
                }
                renderer.enabled = false;
                _hidden.Add(renderer);
            }
            if (fitted == 0) return false;
            Dress(pack, parts, outfit);
            Live++;
            _counted = true;
            LateUpdate();
            var offset = pack.Manifest.hatOffset;
            bool tuck = ownHat?.Tuck != null && ownHat.Tuck.Covers;
            // the pack's lift makes room for its hair; under a hat the hair goes into, the hat sits down on the head
            if (tuck && offset != null && offset.Length == 3) offset = new[] { offset[0], Mathf.Min(offset[1], HeadRise(parts, pack.Manifest.scale)), offset[2] };
            var packHead = Joint(pack.Manifest.slotJoints[15]);
            var socket = HatSocket(hats, bones[15], packHead, root, offset);
            if (tuck && socket && data.Skeleton != null)
                TuckHair(pack, parts, ownHat, socket.localToWorldMatrix * data.Skeleton.Bindposes[15] * ActorFactory.ToUnity(hatPart.Mount), packHead);
            return true;
        }

        /// <summary>How much higher the pack's bare head ends than the usual one (1.787 m, all but a few packs).</summary>
        static float HeadRise(SkinnedMeshRenderer[] parts, float scale)
        {
            var head = Array.Find(parts, p => p.sharedMesh && p.name.EndsWith(" head", StringComparison.OrdinalIgnoreCase));
            return head ? Mathf.Clamp(head.sharedMesh.bounds.max.y * scale - 1.787f, -0.05f, 0.12f) : 0f;
        }

        /// <summary>The pack's hair, and whatever else of its head the hat covers, drawn in to the inside of one of our hats
        /// (<see cref="HairTuck"/>). The meshes are made once for every hat and kept with the pack.</summary>
        static void TuckHair(CharacterPack pack, SkinnedMeshRenderer[] parts, ItemModel hat, Matrix4x4 hatToWorld, Transform head)
        {
            var toHat = hatToWorld.inverse;
            float? brows = null;
            foreach (var renderer in parts)
            {
                var full = renderer.sharedMesh;
                if (!full || !renderer.enabled || (pack.BodyMeshes != null && pack.BodyMeshes.IsMatch(renderer.name))) continue;
                string key = "hat " + hat.Id + "/" + full.GetInstanceID() + "/" + renderer.name;
                if (!pack.Cuts.TryGetValue(key, out var tucked))
                {
                    if (brows == null)
                    {
                        var face = Array.Find(parts, p => p.sharedMesh && p.name.EndsWith(" head", StringComparison.OrdinalIgnoreCase)) ?? renderer;
                        brows = HairTuck.Brows(HatSpace(face, face.sharedMesh, toHat) ?? Array.Empty<System.Numerics.Vector3>());
                    }
                    pack.Cuts[key] = tucked = Tucked(renderer, full, hat, toHat, head, brows.Value);
                }
                renderer.sharedMesh = tucked;
            }
        }

        /// <summary>The hair of a pack by the names of its meshes or materials, as the pack audit knows it.</summary>
        static readonly System.Text.RegularExpressions.Regex HairNames = new System.Text.RegularExpressions.Regex("(?i)hair|crown|swept|curtain|posterior");

        static Mesh Tucked(SkinnedMeshRenderer renderer, Mesh full, ItemModel hat, Matrix4x4 toHat, Transform head, float brows)
        {
            int at = Array.IndexOf(renderer.bones, head);
            var points = at < 0 ? null : HatSpace(renderer, full, toHat);
            if (points == null) return full;
            var moved = new bool[points.Length];
            bool tucked = hat.Tuck.Apply(points, moved, brows);
            // a closed hood: the hair outside it is left out, the hair inside goes with the head alone, like the hood
            var materials = renderer.sharedMaterials;
            var kept = new List<int>[full.subMeshCount];
            bool cut = false;
            for (int s = 0; hat.Tuck.Hides && s < kept.Length; s++)
            {
                if (!HairNames.IsMatch(renderer.name) && !(s < materials.Length && materials[s] && HairNames.IsMatch(materials[s].name))) continue;
                if (full.GetTopology(s) != MeshTopology.Triangles) continue;
                var all = full.GetTriangles(s);
                kept[s] = new List<int>(all.Length);
                for (int t = 0; t < all.Length; t += 3)
                {
                    if (hat.Tuck.LeftOut(points[all[t]], points[all[t + 1]], points[all[t + 2]], false)) continue;
                    for (int c = 0; c < 3; c++) { kept[s].Add(all[t + c]); moved[all[t + c]] = true; }
                }
                cut = true;
            }
            if (!tucked && !cut) return full;
            var vertices = full.vertices;
            var weights = full.boneWeights;
            var back = (toHat * head.localToWorldMatrix * full.bindposes[at]).inverse;
            for (int i = 0; i < points.Length; i++)
            {
                if (!moved[i]) continue;
                // on the head joint alone, like the hat, so it stays inside in every pose
                vertices[i] = back.MultiplyPoint3x4(new Vector3(points[i].X, points[i].Y, points[i].Z));
                weights[i] = new BoneWeight { boneIndex0 = at, weight0 = 1f };
            }
            var mesh = Instantiate(full);
            mesh.name = full.name + " under " + hat.Id;
            mesh.vertices = vertices;
            mesh.boneWeights = weights;
            for (int s = 0; s < kept.Length; s++) if (kept[s] != null) mesh.SetTriangles(kept[s], s, false);
            return mesh;
        }

        /// <summary>A skinned mesh's points where its bones hold them now, in the hat's space; null when it cannot be read.</summary>
        static System.Numerics.Vector3[] HatSpace(SkinnedMeshRenderer renderer, Mesh full, Matrix4x4 toHat)
        {
            var bones = renderer.bones;
            var poses = full.bindposes;
            var weights = full.boneWeights;
            if (weights.Length != full.vertexCount || poses.Length != bones.Length) return null;
            var skin = new Matrix4x4[bones.Length];
            for (int i = 0; i < skin.Length; i++) skin[i] = bones[i] ? toHat * bones[i].localToWorldMatrix * poses[i] : Matrix4x4.zero;
            var vertices = full.vertices;
            var points = new System.Numerics.Vector3[vertices.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var w = weights[i];
                var p = skin[w.boneIndex0].MultiplyPoint3x4(vertices[i]) * w.weight0;
                if (w.weight1 > 0) p += skin[w.boneIndex1].MultiplyPoint3x4(vertices[i]) * w.weight1;
                if (w.weight2 > 0) p += skin[w.boneIndex2].MultiplyPoint3x4(vertices[i]) * w.weight2;
                if (w.weight3 > 0) p += skin[w.boneIndex3].MultiplyPoint3x4(vertices[i]) * w.weight3;
                points[i] = new System.Numerics.Vector3(p.x, p.y, p.z);
            }
            return points;
        }

        /// <summary>Native hats are skinned to the stock Head bone, which the pack's retargeted head leaves behind in motion
        /// (running leans the pack head forward of it): they get a socket on the pack's Head joint, placed where the stock
        /// head is in the bind pose (plus the pack's hatOffset), so they ride on the drawn head.</summary>
        Transform HatSocket(List<SkinnedMeshRenderer> hats, Transform nativeHead, Transform packHead, Transform root, float[] offset)
        {
            if (hats.Count == 0 || !nativeHead || !packHead) return null;
            var socket = new GameObject("pack hat socket").transform;
            socket.SetParent(packHead, false);
            var lift = offset != null && offset.Length == 3 ? root.TransformVector(new Vector3(offset[0], offset[1], offset[2])) : Vector3.zero;
            socket.SetPositionAndRotation(nativeHead.position + lift, nativeHead.rotation);
            Vector3 n = nativeHead.lossyScale, p = packHead.lossyScale;
            socket.localScale = new Vector3(n.x / p.x, n.y / p.y, n.z / p.z);
            _added.Add(socket.gameObject);
            foreach (var hat in hats)
            {
                var b = hat.bones;
                for (int i = 0; i < b.Length; i++) if (b[i] == nativeHead) b[i] = socket;
                hat.bones = b;
            }
            return socket;
        }

        /// <summary>A weapon on the native hand gets its own socket that follows the pack's wrist.</summary>
        void Socket(Renderer renderer, ActorFactory.PartData part, GameObject model, Transform[] bones)
        {
            if (!part.UsesAttachmentSocket || !(renderer is SkinnedMeshRenderer weapon) || part.Mesh.boneWeights.Length == 0) return;
            int joint = part.Mesh.boneWeights[0].boneIndex0;
            if (joint != 19 && joint != 20 && joint != 24 && joint != 25) return;
            int hand = joint <= 20 ? 19 : 24;
            var wrist = Array.Find(model.GetComponentsInChildren<Transform>(true), t => t.name == (hand == 19 ? "LeftHand" : "RightHand"));
            if (!wrist) return;
            var socket = new GameObject("pack weapon socket").transform;
            socket.SetParent(transform, false);
            _added.Add(socket.gameObject);
            var b = weapon.bones;
            b[joint] = socket;
            weapon.bones = b;
            _sockets.Add((socket, bones[joint], wrist, bones[hand]));
        }

        /// <summary>The pack's fitted copy of a stock garment part (cached per pack), or null when the fit is missing or
        /// was made from other game data (FIT1 header: sha256 of the stock model file).</summary>
        static Mesh Fit(CharacterPack pack, ActorFactory.PartData part, int outfit, Matrix4x4[] bind)
        {
            string key = Path.GetFileNameWithoutExtension(part.Part.ModelPath);
            string cacheKey = outfit + "/" + key;
            if (pack.Fits.TryGetValue(cacheKey, out var cached)) return cached;
            Mesh mesh = null;
            string file = pack.Path("Outfits", outfit.ToString(), key + ".bytes");
            if (File.Exists(file))
            {
                using var r = new BinaryReader(File.OpenRead(file));
                string format = new string(r.ReadChars(4));
                if (format != "FIT1") Debug.LogWarning($"[OpenVCO] character pack {pack.Id}: {outfit}/{key} is {format}, this client reads FIT1");
                else if (!r.ReadBytes(32).SequenceEqual(ModelHash(part.Part.ModelPath)))
                    Debug.LogWarning($"[OpenVCO] character pack {pack.Id}: {outfit}/{key} was fitted to other game data");
                else
                {
                    int count = r.ReadInt32();
                    if (count == part.Mesh.subMeshCount) mesh = ReadFit(r, count, key, bind);
                }
            }
            pack.Fits[cacheKey] = mesh;
            return mesh;
        }

        /// <summary>sha256 of the file a part comes from. A part of one of our own models has a made-up path (its hands are cut
        /// off, its gloves put on); there it is the shape in the .glb (GlbFile.ShapeHash). Remembered with the file's time, for a model that is worked on.</summary>
        static byte[] ModelHash(string path)
        {
            string key = path;
            if (ItemModelLibrary.IsKey(path))
            {
                path = ItemModelLibrary.SourceFile(path);
                if (path == null) return Array.Empty<byte>();
                key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            }
            if (ModelHashes.TryGetValue(key, out var hash)) return hash;
            if (key != path) hash = GlbFile.Read(File.ReadAllBytes(path)).ShapeHash();
            else using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) hash = sha.ComputeHash(f);
            return ModelHashes[key] = hash;
        }

        static Mesh ReadFit(BinaryReader r, int count, string key, Matrix4x4[] bind)
        {
            var pos = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>();
            var weights = new List<BoneWeight>(); var faces = new List<int[]>(count);
            for (int s = 0; s < count; s++)
            {
                int n = r.ReadInt32(), nt = r.ReadInt32(), offset = pos.Count;
                for (int i = 0; i < n; i++)
                {
                    pos.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    normals.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    uv.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
                }
                var indices = r.ReadBytes(4 * n);
                for (int i = 0; i < n; i++)
                    weights.Add(new BoneWeight
                    {
                        boneIndex0 = indices[4 * i], boneIndex1 = indices[4 * i + 1], boneIndex2 = indices[4 * i + 2], boneIndex3 = indices[4 * i + 3],
                        weight0 = r.ReadSingle(), weight1 = r.ReadSingle(), weight2 = r.ReadSingle(), weight3 = r.ReadSingle(),
                    });
                var tris = new int[3 * nt];
                for (int i = 0; i < tris.Length; i++) tris[i] = offset + r.ReadInt32();
                faces.Add(tris);
            }
            var mesh = new Mesh { name = "fitted " + key, indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bind;
            mesh.subMeshCount = count;
            for (int s = 0; s < count; s++) mesh.SetTriangles(faces[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        void AddFitted(CharacterPack pack, ActorFactory.PartData part, Mesh mesh, int outfit, Transform[] bones, Transform modelRoot, Transform parent)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            _added.Add(go);
            var fitted = go.AddComponent<SkinnedMeshRenderer>();
            fitted.sharedMesh = mesh;
            fitted.rootBone = modelRoot;
            fitted.bones = bones;
            fitted.sharedMaterials = part.Materials;
            fitted.quality = SkinQuality.Bone4;
            fitted.shadowCastingMode = ShadowCastingMode.Off;
            fitted.receiveShadows = false;
            fitted.updateWhenOffscreen = false;
            var bounds = mesh.bounds; bounds.Expand(1f); fitted.localBounds = bounds;
            bool gloss = Array.IndexOf(GlossAlphaOutfits, outfit) >= 0;
            bool exposed = pack.Exposed(outfit) != null;
            for (int s = 0; s < mesh.subMeshCount && s < part.Materials.Length; s++)
            {
                var stock = part.Materials[s] ? part.Materials[s].GetTexture("_BaseMap") : null;
                string stem = stock ? stock.name.Split('.')[0].ToLowerInvariant() : "";
                var tone = stem.Length > 0 ? pack.Texture(Path.Combine("SkinTones", stem + ".png")) : null;
                var mask = tone == null && stem.Length > 0 ? pack.SkinMask(outfit, stem) : null;
                if (!gloss && tone == null && mask == null) continue;
                var block = new MaterialPropertyBlock();
                if (gloss) block.SetFloat("_Cutoff", 0f);
                if (tone != null) block.SetTexture("_BaseMap", tone);
                if (mask != null)
                {
                    block.SetTexture("_SkinMask", mask);
                    var gain = pack.SkinGain;
                    // the wearer's own body is drawn under the painted skin: clip it (SceneUnlit _SkinGain.w = 2)
                    if (exposed) gain.w = 2;
                    block.SetVector("_SkinGain", gain);
                }
                fitted.SetPropertyBlock(block, s);
            }
        }

        /// <summary>Bare body under the outfit: cut by the exposure data, or hidden when the outfit has none.</summary>
        void Dress(CharacterPack pack, SkinnedMeshRenderer[] parts, int outfit)
        {
            var data = pack.Exposed(outfit);
            Texture2D dressedSkin = string.IsNullOrEmpty(pack.Manifest.dressedSkin) ? null : pack.Texture(pack.Manifest.dressedSkin);
            foreach (var renderer in parts)
            {
                var full = renderer.sharedMesh;
                if (!full) continue;
                if (data == null)
                {
                    if (pack.BodyMeshes != null && pack.BodyMeshes.IsMatch(renderer.name)) renderer.enabled = false;
                    continue;
                }
                if (pack.ExposureMeshes == null || !pack.ExposureMeshes.IsMatch(renderer.name)) continue;
                int vc = full.vertexCount;
                if (!data.TryGetValue(renderer.name + "#" + vc, out var entry) && !data.TryGetValue(full.name + "#" + vc, out entry)
                    && !data.TryGetValue(renderer.name, out entry) && !data.TryGetValue(full.name, out entry)) continue;
                if (entry.count != vc) { Debug.LogWarning($"[OpenVCO] character pack {pack.Id}: exposure {outfit} {renderer.name} has {vc} vertices, data {entry.count}"); continue; }
                string key = outfit + "/" + full.name + "#" + vc + "/" + renderer.name;
                if (!pack.Cuts.TryGetValue(key, out var cut))
                {
                    cut = Instantiate(full);
                    cut.name = full.name + " exposed " + outfit;
                    for (int s = 0; s < full.subMeshCount; s++)
                    {
                        var all = full.GetTriangles(s);
                        var keep = new List<int>(all.Length);
                        for (int i = 0; i < all.Length; i += 3)
                            if (!(Hidden(entry.hidden, all[i]) && Hidden(entry.hidden, all[i + 1]) && Hidden(entry.hidden, all[i + 2])))
                            { keep.Add(all[i]); keep.Add(all[i + 1]); keep.Add(all[i + 2]); }
                        cut.SetTriangles(keep, s, false);
                    }
                    pack.Cuts[key] = cut;
                }
                renderer.sharedMesh = cut;
                if (dressedSkin != null) DressedSkin(renderer, dressedSkin, pack.Manifest.dressedSkinTexture);
            }
        }

        static bool Hidden(byte[] bits, int i) => (bits[i >> 3] & (1 << (i & 7))) != 0;

        /// <summary>The pack's dressed-skin texture replaces the named body texture (or, without a name, every texture of
        /// the same size) while an outfit is worn.</summary>
        static void DressedSkin(SkinnedMeshRenderer renderer, Texture2D skin, string textureName)
        {
            var mats = renderer.sharedMaterials;
            for (int s = 0; s < mats.Length; s++)
            {
                var current = mats[s] ? mats[s].GetTexture("_BaseMap") : null;
                if (!current) continue;
                if (!string.IsNullOrEmpty(textureName) ? current.name != textureName
                    : current.width != skin.width || current.height != skin.height) continue;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block, s);
                block.SetTexture("_BaseMap", skin);
                renderer.SetPropertyBlock(block, s);
            }
        }

        void LateUpdate()
        {
            if (_retarget == null || !Model) return;
            _retarget.Apply();
            Posed?.Invoke();
            foreach (var g in _sockets)
                if (g.socket) g.socket.SetPositionAndRotation(g.driver.position + (g.wrist.position - g.nativeWrist.position), g.driver.rotation);
        }

        void OnDestroy()
        {
            if (_counted) Live--;
            _counted = false;
        }
    }
}

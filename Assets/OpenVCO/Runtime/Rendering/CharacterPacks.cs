using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Logging;
using GLTFast.Materials;
using MaterialBase = GLTFast.Schema.MaterialBase;
using Material = UnityEngine.Material;
using Mesh = UnityEngine.Mesh;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// model.json of a character pack: an alternative player model that is not part of the game. A pack is a folder
    /// <c>&lt;game&gt;/Models/&lt;pack&gt;/</c> (or under <see cref="Core.ClientConfig.CharacterPacksPath"/>) holding this manifest, a rigged
    /// glTF-Binary model and its outfit fits. Everything that is particular to one model lives here, never in code.
    /// </summary>
    [Serializable]
    public sealed class CharacterPackManifest
    {
        /// <summary>Pack format version this client reads (1).</summary>
        public int format = 1;
        /// <summary>Id stored on characters (server property CharModel): lowercase letters, digits, '-' and '_'.</summary>
        public string id;
        public string name;
        /// <summary>"female" or "male": the player rig (woman / man skeleton) the pack is driven by.</summary>
        public string sex = "female";
        public int version = 1;
        /// <summary>glTF-Binary model, relative to the pack folder. Skeleton joints follow the humanoid names of
        /// PlayerRigRetarget (Hips, Spine, Spine1, Spine2, Neck, Head, Left/RightUpLeg, Leg, Foot, ToeBase, Shoulder, Arm,
        /// ForeArm, Hand and the finger joints).</summary>
        public string model = "Base.glb";
        /// <summary>Uniform scale of the model under the player root (brings it to the VCO player height).</summary>
        public float scale = 1f;
        /// <summary>RGB gain for the skin painted on stock outfits so it matches the model's skin (1,1,1 = none).</summary>
        public float[] outfitSkinGain = { 1f, 1f, 1f };
        /// <summary>The joints the 26 skeleton slots of the outfit fits (FIT1 bone indices 0..25) are bound to.</summary>
        public string[] slotJoints;
        /// <summary>Optional text file of further joints (one per line) appended after the 26 slots; tight cloth is skinned
        /// to them with the body's own weights.</summary>
        public string costumeJoints;
        /// <summary>Regex of renderer names that are bare body: hidden while dressed when an outfit has no exposure data.</summary>
        public string bodyMeshes = "";
        /// <summary>Regex of renderer names cut by an outfit's Exposed.bytes (body under the cloth is not drawn).</summary>
        public string exposureMeshes = ".*";
        /// <summary>Appearance rows the model brings itself, locked at character creation: "face", "hairColor", "hair".</summary>
        public string[] locks = { "face", "hairColor", "hair" };
        /// <summary>Optional body texture used while dressed (painted-on underwear removed, nipples filled with skin: stock
        /// outfits paint skin on necklines and sheer tops, and the body shows through those texels).</summary>
        public string dressedSkin;
        /// <summary>Name of the model texture dressedSkin replaces (e.g. "Sara body albedo"); empty = every texture of
        /// dressedSkin's size on the exposure meshes.</summary>
        public string dressedSkinTexture;
        /// <summary>Alpha-blended glTF materials (alphaMode BLEND: feathered skin, hair and lace layers) are drawn blended,
        /// without depth writes, in the transparent queue. Optional regexes of material names giving their draw order:
        /// a material matching entry k is drawn after every material matching an earlier entry (unmatched BLEND first).
        /// Without this list BLEND materials are alpha-tested like MASK (cutoff 0.3), the format-1 behaviour.</summary>
        public string[] blendOrder;
        /// <summary>Hats follow the model's Head joint, placed where the stock head carries them in the bind pose. Optional
        /// extra offset (metres, player root space: x right, y up, z forward) that lifts them onto this model's crown and
        /// hair.</summary>
        public float[] hatOffset;
    }

    /// <summary>One installed character pack; the model is loaded on first use and shared by every character wearing it.</summary>
    public sealed class CharacterPack
    {
        public CharacterPackManifest Manifest { get; internal set; }
        public string Folder { get; internal set; }
        public string Id => Manifest.id;
        public string Name => string.IsNullOrEmpty(Manifest.name) ? Manifest.id : Manifest.name;
        public bool Female => !string.Equals(Manifest.sex, "male", StringComparison.OrdinalIgnoreCase);
        public bool Locks(string row) => Manifest.locks != null && Array.IndexOf(Manifest.locks, row) >= 0;

        internal GameObject Template;
        internal GltfImport Gltf;
        internal string[] ExtraJoints = Array.Empty<string>();
        internal Regex BodyMeshes, ExposureMeshes;
        internal Vector4 SkinGain = new Vector4(1, 1, 1, 1);
        internal readonly Dictionary<string, Mesh> Fits = new Dictionary<string, Mesh>();
        internal readonly Dictionary<string, Mesh> Cuts = new Dictionary<string, Mesh>();
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, Dictionary<string, (int count, byte[] hidden)>> _exposed = new Dictionary<int, Dictionary<string, (int, byte[])>>();

        public string Path(params string[] parts) => System.IO.Path.Combine(new[] { Folder }.Concat(parts).ToArray());
        public bool HasOutfit(int outfit) => outfit != 0 && Directory.Exists(Path("Outfits", outfit.ToString()));

        /// <summary>A PNG / JPG of the pack (relative path), or null.</summary>
        public Texture2D Texture(string relative)
        {
            if (_textures.TryGetValue(relative, out var cached)) return cached;
            Texture2D tex = null;
            string file = Path(relative);
            if (File.Exists(file))
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = System.IO.Path.GetFileNameWithoutExtension(file), wrapMode = TextureWrapMode.Repeat };
                if (!tex.LoadImage(File.ReadAllBytes(file), true)) { UnityEngine.Object.Destroy(tex); tex = null; }
            }
            _textures[relative] = tex;
            return tex;
        }

        /// <summary>Hidden-vertex masks of an outfit (Outfits/&lt;id&gt;/Exposed.bytes, EXP1) by renderer or mesh name, keyed
        /// "name" and "name#vertexCount" (glTFast can split one glTF mesh into several Unity meshes); null without data.</summary>
        internal Dictionary<string, (int count, byte[] hidden)> Exposed(int outfit)
        {
            if (_exposed.TryGetValue(outfit, out var cached)) return cached;
            Dictionary<string, (int, byte[])> result = null;
            string file = Path("Outfits", outfit.ToString(), "Exposed.bytes");
            if (outfit != 0 && File.Exists(file))
            {
                using var r = new BinaryReader(File.OpenRead(file));
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) == "EXP1")
                {
                    result = new Dictionary<string, (int, byte[])>();
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                        int count = r.ReadInt32();
                        var entry = (count, r.ReadBytes((count + 7) / 8));
                        result.TryAdd(name, entry);
                        result[name + "#" + count] = entry;
                    }
                }
            }
            _exposed[outfit] = result;
            return result;
        }

        HashSet<string> _masks;
        /// <summary>Exposed-skin mask of a stock outfit texture (SkinMasks/&lt;outfit&gt;-&lt;texture&gt;.png), or null.</summary>
        internal Texture2D SkinMask(int outfit, string textureStem)
        {
            if (_masks == null)
            {
                _masks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string dir = Path("SkinMasks");
                if (Directory.Exists(dir))
                    foreach (string f in Directory.EnumerateFiles(dir, "*.png")) _masks.Add(System.IO.Path.GetFileNameWithoutExtension(f));
            }
            string key = outfit + "-" + textureStem;
            return _masks.Contains(key) ? Texture(System.IO.Path.Combine("SkinMasks", key + ".png")) : null;
        }
    }

    /// <summary>
    /// Character packs installed next to the game (Models/&lt;pack&gt;/model.json) or under
    /// <see cref="Core.ClientConfig.CharacterPacksPath"/>. They are separate downloads, not part of the game: a character
    /// whose pack is missing keeps the native look.
    /// </summary>
    public static class CharacterPacks
    {
        public const int Format = 1;
        static Dictionary<string, CharacterPack> _packs;
        static readonly Dictionary<string, Task<CharacterPack>> Loads = new Dictionary<string, Task<CharacterPack>>();
        static readonly Regex IdPattern = new Regex("^[a-z0-9_-]{1,32}$");

        public static bool ValidId(string id) => id != null && IdPattern.IsMatch(id);

        /// <summary>Folders scanned for packs: Models next to the game, then the configured paths (';'-separated).</summary>
        public static IEnumerable<string> Roots()
        {
            string game = System.IO.Path.GetDirectoryName(Application.dataPath);
            if (!string.IsNullOrEmpty(game)) yield return System.IO.Path.Combine(game, "Models");
            string extra = Core.ClientConfig.Current.CharacterPacksPath;
            if (!string.IsNullOrWhiteSpace(extra))
                foreach (string p in extra.Split(';'))
                    if (p.Trim().Length > 0) yield return p.Trim();
        }

        /// <summary>Installed packs, by display name.</summary>
        public static IReadOnlyList<CharacterPack> All
        {
            get
            {
                Scan();
                return _packs.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        public static CharacterPack Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Scan();
            return _packs.TryGetValue(id, out var pack) ? pack : null;
        }

        public static void Rescan() => _packs = null;

        static void Scan()
        {
            if (_packs != null) return;
            _packs = new Dictionary<string, CharacterPack>(StringComparer.Ordinal);
            foreach (string root in Roots())
            {
                if (!Directory.Exists(root)) continue;
                foreach (string dir in Directory.EnumerateDirectories(root))
                {
                    string file = System.IO.Path.Combine(dir, "model.json");
                    if (!File.Exists(file)) continue;
                    try
                    {
                        var m = JsonUtility.FromJson<CharacterPackManifest>(File.ReadAllText(file));
                        if (m == null || !ValidId(m.id)) { Debug.LogWarning("[OpenVCO] character pack " + dir + ": missing or invalid id"); continue; }
                        if (m.format > Format) { Debug.LogWarning($"[OpenVCO] character pack {m.id}: format {m.format} needs a newer client"); continue; }
                        if (m.slotJoints == null || m.slotJoints.Length != 26) { Debug.LogWarning($"[OpenVCO] character pack {m.id}: slotJoints must name 26 joints"); continue; }
                        if (!File.Exists(System.IO.Path.Combine(dir, m.model ?? ""))) { Debug.LogWarning($"[OpenVCO] character pack {m.id}: model {m.model} missing"); continue; }
                        if (_packs.ContainsKey(m.id)) continue;   // the first root wins
                        _packs[m.id] = new CharacterPack { Manifest = m, Folder = dir };
                    }
                    catch (Exception e) { Debug.LogWarning("[OpenVCO] character pack " + dir + ": " + e.Message); }
                }
            }
            if (_packs.Count > 0) Debug.Log($"[OpenVCO] character packs: {string.Join(", ", _packs.Keys)}");
        }

        /// <summary>The pack with its model loaded (main thread; cached), or null when it is not installed or fails to load.</summary>
        public static Task<CharacterPack> LoadAsync(string id)
        {
            var pack = Find(id);
            if (pack == null) return Task.FromResult<CharacterPack>(null);
            if (!Loads.TryGetValue(id, out var task)) Loads[id] = task = Load(pack);
            return task;
        }

        /// <summary>The loaded pack when its model is ready, else null (no load is started).</summary>
        public static CharacterPack Loaded(string id)
            => id != null && Loads.TryGetValue(id, out var t) && t.IsCompleted && !t.IsFaulted ? t.Result : null;

        static async Task<CharacterPack> Load(CharacterPack pack)
        {
            var m = pack.Manifest;
            try
            {
                var gltf = new GltfImport(materialGenerator: new PackMaterials(m.blendOrder), logger: new ConsoleLogger());
                var settings = new ImportSettings
                {
                    NodeNameMethod = NameImportMethod.OriginalUnique,
                    AnimationMethod = AnimationMethod.None,
                    GenerateMipMaps = true,
                };
                if (!await gltf.LoadFile(pack.Path(m.model), null, settings)) throw new IOException("the model could not be read");
                var holder = new GameObject("[character pack " + m.id + "]");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
                if (!await gltf.InstantiateMainSceneAsync(holder.transform)) { UnityEngine.Object.Destroy(holder); throw new IOException("the model has no scene"); }
                pack.Template = holder;
                pack.Gltf = gltf;
                if (!string.IsNullOrEmpty(m.costumeJoints) && File.Exists(pack.Path(m.costumeJoints)))
                    pack.ExtraJoints = File.ReadAllLines(pack.Path(m.costumeJoints)).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                pack.BodyMeshes = string.IsNullOrEmpty(m.bodyMeshes) ? null : new Regex(m.bodyMeshes);
                pack.ExposureMeshes = string.IsNullOrEmpty(m.exposureMeshes) ? null : new Regex(m.exposureMeshes);
                if (m.outfitSkinGain != null && m.outfitSkinGain.Length >= 3)
                    pack.SkinGain = new Vector4(m.outfitSkinGain[0], m.outfitSkinGain[1], m.outfitSkinGain[2], 1);
                Debug.Log($"[OpenVCO] character pack {m.id} loaded: {holder.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length} meshes");
                return pack;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OpenVCO] character pack {m.id} not loaded: {e.Message}");
                return null;
            }
        }

        /// <summary>glTF materials as the game's actor material (OpenVCO/SceneUnlit, which every build contains): base colour
        /// texture, alpha test for MASK / BLEND, so packs are lit like the native characters by the time-of-day tint.</summary>
        sealed class PackMaterials : IMaterialGenerator
        {
            Material _default;
            readonly Regex[] _blendOrder;
            public PackMaterials(string[] blendOrder)
                => _blendOrder = blendOrder == null ? null : Array.ConvertAll(blendOrder, p => new Regex(p, RegexOptions.CultureInvariant));
            public void SetLogger(ICodeLogger logger) { }

            public Material GetDefaultMaterial(bool pointsSupport = false)
                => _default ??= new Material(VcoAssets.Instance.ActorMaterial(null)) { name = "pack default" };

            public Material GenerateMaterial(MaterialBase gltfMaterial, IGltfReadable gltf, bool pointsSupport = false)
            {
                var m = new Material(VcoAssets.Instance.ActorMaterial(null)) { name = gltfMaterial.name ?? "pack material" };
                var info = gltfMaterial.PbrMetallicRoughness?.BaseColorTexture;
                if (info != null && info.index >= 0 && gltf.GetSourceTexture(info.index) != null && gltf.GetTexture(info.index) is Texture2D tex)
                    m.SetTexture("_BaseMap", tex);
                switch (gltfMaterial.GetAlphaMode())
                {
                    case MaterialBase.AlphaMode.Mask: m.SetFloat("_Cutoff", Mathf.Clamp01(gltfMaterial.alphaCutoff)); break;
                    case MaterialBase.AlphaMode.Blend when _blendOrder != null:
                        int layer = Array.FindIndex(_blendOrder, r => r.IsMatch(m.name)) + 1;
                        m.SetFloat("_Cutoff", 0.004f);
                        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_ZWrite", 0f);
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.renderQueue = (int)RenderQueue.Transparent + layer;
                        break;
                    case MaterialBase.AlphaMode.Blend: m.SetFloat("_Cutoff", 0.3f); break;
                    default: m.SetFloat("_Cutoff", 0f); break;
                }
                return m;
            }
        }
    }
}

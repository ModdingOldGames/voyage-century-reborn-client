using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// Our own models at run time: finds the folders, reads them on worker threads, hands them to ActorFactory and
    /// ShipFactory in the 0.70 form, and names the 0.70 model to draw when one cannot be used (docs/item-models.md).
    /// Shipped models lie in StreamingAssets/ItemModels; openvco.json ItemModelsPath adds folders for development, whose
    /// models win over the shipped ones of the same id. Everything but <see cref="LoadAsync"/>'s reading runs on the main
    /// thread.
    /// </summary>
    public static class ItemModelLibrary
    {
        static Dictionary<int, ItemModelInfo> _infos;
        static readonly Dictionary<int, int> Fallbacks = new Dictionary<int, int>();
        static readonly Dictionary<int, Task<ItemModel>> Loads = new Dictionary<int, Task<ItemModel>>();
        static readonly Dictionary<(int, int), Task<ItemModel>> DyedLoads = new Dictionary<(int, int), Task<ItemModel>>();
        static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<int, int> LastUse = new Dictionary<int, int>();
        static readonly HashSet<string> Said = new HashSet<string>();
        static readonly char[] IdEnds = { '/', '_', '.' };
        static int _scene;

        public static bool IsKey(string path) => path != null && path.StartsWith(ItemModelIds.Prefix, StringComparison.Ordinal);
        /// <summary>Models held now, and the pictures on the graphics card (QA).</summary>
        public static int Held => Loads.Count;
        public static int HeldTextures => Textures.Count;

        public static IEnumerable<string> Roots()
        {
            string extra = Core.ClientConfig.Current.ItemModelsPath;
            if (!string.IsNullOrWhiteSpace(extra))
                foreach (string p in extra.Split(';')) if (p.Trim().Length > 0) yield return p.Trim();
            yield return Path.Combine(Application.streamingAssetsPath, "ItemModels");
        }

        /// <summary>Every model id there is a folder for.</summary>
        public static IReadOnlyCollection<int> Known { get { Scan(); return _infos.Keys; } }

        static void Scan()
        {
            if (_infos != null) return;
            _infos = new Dictionary<int, ItemModelInfo>();
            Fallbacks.Clear();
            foreach (string root in Roots())
            {
                try
                {
                    foreach (var i in ItemModelInfo.Scan(root)) if (!_infos.ContainsKey(i.Id)) _infos[i.Id] = i;
                    foreach (var p in ItemModelPackage.ReadFallbacks(Path.Combine(root, ItemModelPackage.FallbackFile))) if (!Fallbacks.ContainsKey(p.Key)) Fallbacks[p.Key] = p.Value;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { Say("scan " + root, $"item models in {root}: {e.Message}"); }
            }
            if (_infos.Count > 0) Debug.Log($"[OpenVCO] item models: {_infos.Count} found");
        }

        /// <summary>Looks at the folders again and drops what is loaded (after ItemModelsPath changed).</summary>
        public static void Rescan()
        {
            foreach (int id in Loads.Keys.ToList()) Forget(id);
            _infos = null;
            Said.Clear();
        }

        static void Say(string key, string line) { if (Said.Add(key)) Debug.LogWarning("[OpenVCO] " + line); }

        // ---- loading ----------------------------------------------------------------------------------------------

        /// <summary>The model with the pictures of this dye read, or null when it cannot be used (logged once; draw
        /// <see cref="Fallback"/> then). Shared by all who ask.</summary>
        public static Task<ItemModel> LoadAsync(int id, int dye = 0)
        {
            id = ItemModelIds.Model(id, out int colour);
            if (dye == 0) dye = colour;
            LastUse[id] = _scene;
            Settings();
            if (DyedLoads.TryGetValue((id, dye), out var task)) return task;
            Scan();
            if (!Loads.TryGetValue(id, out var load))
            {
                if (_infos.TryGetValue(id, out var info)) load = Task.Run(() => Read(info));
                else { Say("load " + id, $"item model {id}: no folder {id}_* in {string.Join(" or ", Roots())}; {Instead(id)}"); load = Task.FromResult<ItemModel>(null); }
                Loads[id] = load;
            }
            return DyedLoads[(id, dye)] = WithDye(id, load, dye);
        }

        sealed class Failure : Exception { public Failure(string why) : base(why) { } }

        static ItemModel Read(ItemModelInfo info)
        {
            try { return ItemModel.Load(info); }
            // whatever is wrong with a file someone delivered, the game goes on with the 0.70 model
            catch (Exception e) { throw new Failure(e is FormatException ? e.Message : e.GetType().Name + ": " + e.Message); }
        }

        static async Task<ItemModel> Report(int id, Task<ItemModel> load)
        {
            try { return await load; }
            catch (Failure e)
            {
                Say("load " + id, $"item model {id} ({Path.GetFileName(_infos != null && _infos.TryGetValue(id, out var i) ? i.Folder : id.ToString())}): {e.Message}; {Instead(id)}");
                return null;
            }
        }

        static async Task<ItemModel> WithDye(int id, Task<ItemModel> load, int dye)
        {
            var m = await Report(id, load);
            if (m == null || dye <= 0) return m;
            string why = null;
            if (!await Task.Run(() => m.LoadDye(dye, out why))) Say($"dye {m.Id} {dye}", $"item model {m.Id}: {why}; drawn undyed");
            return m;
        }

        /// <summary>The model when it is read already, else null.</summary>
        public static ItemModel Ready(int id) => Loads.TryGetValue(ItemModelIds.Model(id, out _), out var t) && t.Status == TaskStatus.RanToCompletion ? t.Result : null;

        /// <summary>For the few callers that need a picture in the same frame (tools, the shared-icon bag cells): reads the
        /// model here and now. Never waits for a continuation on the main thread.</summary>
        public static ItemModel LoadNow(int id, int dye = 0)
        {
            id = ItemModelIds.Model(id, out int colour);
            if (dye == 0) dye = colour;
            var report = LoadAsync(id, dye);
            if (report.IsCompleted) return report.Result;
            ItemModel m = null;
            try { m = Loads[id].GetAwaiter().GetResult(); } catch (Failure) { }
            if (m != null && dye > 0) m.LoadDye(dye, out _);
            return m;
        }

        /// <summary>The 0.70 model for one of our ids: the .json's fallback_070_model, else the shipped fallbacks.json
        /// (a model this client has no folder for), else a plain one of its kind. 0 for a carried thing (0.70 has none, so
        /// the hand stays empty) and for a figurehead (the ship shows the 0.70 one fitted to it).</summary>
        public static int Fallback(int id)
        {
            Scan();
            if (ItemModelIds.Kind(id) is ItemModelKind.Carried or ItemModelKind.Figurehead) return 0;
            id = ItemModelIds.Model(id, out _);
            int f = _infos.TryGetValue(id, out var i) ? i.Fallback : 0;
            if (f <= 0) Fallbacks.TryGetValue(id, out f);
            return f > 0 && !ItemModelIds.IsOurs(f) && InInstall(ItemModelIds.Kind(id), f) ? f : Plain(id);
        }

        static string Instead(int id) => Fallback(id) is var f && f > 0 ? $"drawn as the 0.70 model {f}" : "nothing is drawn";

        /// <summary>This id is drawn as a prop hanging on a wall. Not when its file cannot be used: the 0.70 stand-in is a thing
        /// that stands on the ground.</summary>
        public static bool OnWall(int id)
        {
            if (ItemModelIds.Kind(id) != ItemModelKind.Prop) return false;
            Scan();
            return _infos.TryGetValue(id, out var i) && i.Wall && !(Loads.TryGetValue(id, out var t) && t.IsCompleted && (t.IsFaulted || t.Result == null));
        }

        static bool InInstall(ItemModelKind kind, int id)
        {
            var loc = VcoAssets.Instance.Locator;
            if (kind == ItemModelKind.Weapon) return WeaponFolder(id, -1) >= 0;
            if (kind == ItemModelKind.Sail) return loc.Find($"TEXTURES/object/sails/{id}.tga.tx") != null;
            return loc.Find($"ini/objects/{(kind == ItemModelKind.Hat ? "hat/" : "")}{id}.ini") != null;
        }

        /// <summary>The ini folder (ArmToxicLevel) a 0.70 weapon is in: the asked one when it has it, -1 when none has.</summary>
        public static int WeaponFolder(int weapon, int asked)
        {
            var loc = VcoAssets.Instance.Locator;
            if (asked >= 0 && loc.Find($"ini/objects/weapon/{asked}/{weapon}.ini") != null) return asked;
            for (int f = 0; f < 2; f++) if (loc.Find($"ini/objects/weapon/{f}/{weapon}.ini") != null) return f;
            return -1;
        }

        /// <summary>The 0.70 gorilla stands in for the three apes of ours when their file is missing, made as small as they are.</summary>
        const int Gorilla = 3205098;
        /// <summary>Metres: the gorilla of 0.70 on all fours, and our apes as high as their names stand.</summary>
        const float GorillaHeight = 1.23f;
        const float MacaqueHeight = 0.57f;
        const float BarbaryApeHeight = 0.64f;
        const float BaboonHeight = 0.79f;

        static float ApeHeight(int id) => id switch { 4998903 => MacaqueHeight, 4998904 => BarbaryApeHeight, 4998905 => BaboonHeight, _ => 0f };

        /// <summary>The height and the scale of the 0.70 model that stands in for this creature; (0, 1) when it keeps its own size.</summary>
        public static (float Height, float Scale) StandInSize(int id)
        {
            float height = ApeHeight(id);
            return height > 0f && Fallback(id) == Gorilla ? (height, height / GorillaHeight) : (0f, 1f);
        }

        static int Plain(int id)
        {
            switch (ItemModelIds.Kind(id))
            {
                case ItemModelKind.Weapon: return 4000039;                                       // cross-guard sword
                case ItemModelKind.Hat: return 4000192;                                          // shop hat
                case ItemModelKind.Body: return ItemModelIds.IsFemale(id) ? 3401002 : 3401001;   // starter clothes
                case ItemModelKind.Ship: return 2011001;                                         // starter ship
                case ItemModelKind.Prop: return 4000254;                                         // wooden training post
                case ItemModelKind.Sail: return 2900000;                                         // plain cloth
                case ItemModelKind.Pack: return ApeHeight(id) > 0f ? Gorilla : ItemModelIds.IsWild(id) ? 3300028 : ItemModelIds.IsCreature(id) ? 3205096 : 0; // wolf, zebra; a pack is left off
                default: return 0;
            }
        }

        // ---- pictures ---------------------------------------------------------------------------------------------

        /// <summary>The longest side of our pictures with "HD textures: No"; larger than twice this they lose one level only
        /// (PngImage.Most).</summary>
        public const int SmallTexture = 512;
        /// <summary>Full size whatever the setting (pictures for the handbook, ItemCapture).</summary>
        public static bool AlwaysFull;
        /// <summary>"-nobc7": as on a graphics card that cannot read BC7 (QA).</summary>
        static readonly bool NoBc7 = Array.IndexOf(Environment.GetCommandLineArgs(), "-nobc7") >= 0;

        internal static void Settings()
        {
            ItemModel.MaxTexture = AlwaysFull || Core.ClientConfig.Current.HdTextures ? int.MaxValue : SmallTexture;
            ItemModel.UsePacks = true;
            ItemModel.Unpack = NoBc7 || !SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
        }

        /// <summary>Bytes of our pictures on the graphics card (QA).</summary>
        public static long TextureBytes => Textures.Values.Where(t => t != null).Sum(t =>
        {
            long n = 0;
            for (int i = 0; i < t.mipmapCount; i++) { int w = Math.Max(1, t.width >> i), h = Math.Max(1, t.height >> i); n += t.format == TextureFormat.BC7 ? TexturePack.LevelBytes(w, h) : w * h * 4; }
            return n;
        });

        /// <summary>After "HD textures" changed: the pictures whose size differs are read again; old and new go to swap, and
        /// VcoAssets puts the new ones into the materials.</summary>
        public static void ReloadTextures(Dictionary<Texture, Texture2D> swap)
        {
            Settings();
            foreach (string key in Textures.Keys.ToList())
            {
                var old = Textures[key];
                var m = Ready(IdOf(key));
                PngImage img = null;
                if (m != null) lock (m.Images) m.Images.TryGetValue(key, out img);
                if (old == null || img == null || img.SizeWithin(ItemModel.MaxTexture) == Math.Max(old.width, old.height)) continue;
                Textures.Remove(key);
                var fresh = Texture(key);
                if (fresh == null) Textures[key] = old; else swap[old] = fresh;
            }
        }

        /// <summary>The texture of a key ("itemmodel/&lt;id&gt;/&lt;image&gt;[@dye]"), uploaded on first use; VcoAssets asks here for
        /// them, so the materials are shared like the 0.70 ones.</summary>
        public static Texture2D Texture(string key)
        {
            if (Textures.TryGetValue(key, out var t) && t != null) return t;
            int id = IdOf(key);
            var m = Ready(id);
            PngImage img = null;
            if (m != null) lock (m.Images) m.Images.TryGetValue(key, out img);
            if (img == null) return null;
            // read under the other setting, or handed to the card already
            if (img.SizeWithin(ItemModel.MaxTexture) != Math.Max(img.Width, img.Height) || (img.Blocks == null && img.Levels.Count == 0)) img = m.ReadAgain(key) ?? img;
            t = Upload(img, key.Substring(ItemModelIds.Prefix.Length));
            if (t != null) Textures[key] = t;
            return t;
        }

        /// <summary>A picture on the graphics card; its bytes in memory are dropped.</summary>
        internal static Texture2D Upload(PngImage img, string name)
        {
            Texture2D t;
            if (img.Blocks != null)
            {
                t = new Texture2D(img.Width, img.Height, TextureFormat.BC7, img.BlockLevels, false) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                t.LoadRawTextureData(img.Blocks);
                t.Apply(false, true);
                img.Blocks = null;
                return t;
            }
            if (img.Levels.Count == 0) return null;
            t = new Texture2D(img.Width, img.Height, TextureFormat.RGBA32, img.Levels.Count, false) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            for (int level = 0; level < img.Levels.Count; level++)
            {
                // image top at v = 1, as VcoAssets.Upload
                var src = img.Levels[level];
                int row = Math.Max(1, img.Width >> level) * 4, rows = src.Length / row;
                var flipped = new byte[src.Length];
                for (int y = 0; y < rows; y++) Buffer.BlockCopy(src, y * row, flipped, (rows - 1 - y) * row, row);
                t.SetPixelData(flipped, level);
            }
            t.Apply(false, true);
            img.Levels.Clear();
            return t;
        }

        /// <summary>No texel of the picture is cut out: its material needs no alpha test.</summary>
        public static bool Opaque(string key)
        {
            var m = Ready(IdOf(key));
            if (m == null) return false;
            lock (m.Images) return m.Images.TryGetValue(key, out var img) && !img.HasCutout;
        }

        /// <summary>The .glb behind a part's model path ("itemmodel/&lt;id&gt;.glb", "itemmodel/&lt;id&gt;_handless.glb"), or null.</summary>
        public static string SourceFile(string modelPath)
        {
            Scan();
            return _infos.TryGetValue(IdOf(modelPath), out var info) && File.Exists(info.Glb) ? info.Glb : null;
        }

        static int IdOf(string key)
        {
            int at = ItemModelIds.Prefix.Length, end = key.IndexOfAny(IdEnds, at);
            return end > at && int.TryParse(key.Substring(at, end - at), out int id) ? id : 0;
        }

        // ---- scene ------------------------------------------------------------------------------------------------

        /// <summary>A scene is about to be built: what is not asked for again until <see cref="SceneReady"/> goes with the old
        /// one.</summary>
        public static void SceneEntered() => _scene++;

        public static void SceneReady()
        {
            var old = Loads.Where(p => p.Value.IsCompleted && (!LastUse.TryGetValue(p.Key, out int s) || s < _scene)).Select(p => p.Key).ToList();
            if (old.Count == 0) return;
            foreach (int id in old) Forget(id);
            // the caches let go; Unity destroys the meshes and textures nothing in the scene or the windows still shows
            Resources.UnloadUnusedAssets();
            Debug.Log($"[OpenVCO] item models: {old.Count} released, {Loads.Count} kept");
        }

        static void Forget(int id)
        {
            Loads.Remove(id);
            LastUse.Remove(id);
            foreach (var k in DyedLoads.Keys.Where(k => k.Item1 == id).ToList()) DyedLoads.Remove(k);
            string prefix = ItemModelIds.Prefix + id + "/";
            foreach (string k in Textures.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) Textures.Remove(k);
            VcoAssets.Instance.Forget(prefix);
            ActorFactory.Instance.Forget(id);
            ShipFactory.Forget(id);
        }
    }
}

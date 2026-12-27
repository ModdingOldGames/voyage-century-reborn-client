using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// Pictures several models use, one file each: pictures/&lt;key&gt;.png beside the rooms (StreamingAssets/Rooms) and beside the item
    /// models, named by what the artist's picture holds. A .glb names them "pictures/&lt;key&gt;.png", counted from that folder's parent.
    /// Beside each lies its pack (&lt;key&gt;.textures, <see cref="TexturePack"/>, one picture "0"); a finished build has the packs only.
    /// </summary>
    public static class SharedPictures
    {
        public const string Folder = "pictures/";

        /// <summary>The name of a picture by what is in it.</summary>
        public static string Key(byte[] bytes)
        {
            uint h = 2166136261, k = 5381;
            foreach (byte b in bytes) { h = (h ^ b) * 16777619; k = k * 33 + b; }
            return h.ToString("x8") + k.ToString("x8");
        }

        /// <summary>The key in a name like "pictures/0123456789abcdef.png", or null.</summary>
        public static string KeyOf(string name) =>
            name != null && name.Length == Folder.Length + 20 && name.StartsWith(Folder, StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.Ordinal)
            && name.Skip(Folder.Length).Take(16).All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f') ? name.Substring(Folder.Length, 16) : null;

        /// <summary>"pictures/&lt;key&gt;.png" when the .glb names a shared picture there, else null.</summary>
        public static string Named(GlbFile glb, int image)
        {
            string uri = glb.Json["images"][image]["uri"].Text("");
            return KeyOf(uri) != null ? uri : null;
        }

        public static IEnumerable<string> Named(GlbFile glb) => Enumerable.Range(0, glb.Json["images"].Count).Select(i => Named(glb, i)).Where(p => p != null);

        static string PackOf(string png) => Path.ChangeExtension(png, TexturePack.Extension);

        /// <summary>From the pack in the game, else from the PNG. Throws a FormatException that names the file.</summary>
        public static PngImage Read(string png, int maxSize)
        {
            int length = File.Exists(png) ? (int)new FileInfo(png).Length : -1;
            string why = "the file is missing";
            if (ItemModel.UsePacks || length < 0)
                try
                {
                    var pack = TexturePack.Open(PackOf(png));
                    if (pack?.Read("0", length, maxSize) is PngImage img) return ItemModel.Unpack || !ItemModel.UsePacks ? img.Unpacked() : img;
                    if (pack != null) why = "its pack was made from another picture";
                }
                catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { why = e.Message; }
            if (length < 0) throw new FormatException($"{Folder}{Path.GetFileName(png)}: {why} (Repair in the launcher brings the file back)");
            try
            {
                var full = PngImage.Decode(File.ReadAllBytes(png));
                return full.Fit(PngImage.Most(full.FullSize, maxSize));
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { throw new FormatException($"{Folder}{Path.GetFileName(png)}: {e.Message}"); }
        }

        /// <summary>Why the pack of this PNG cannot stand in for it, or null.</summary>
        public static string PackProblem(string png)
        {
            try
            {
                var pack = TexturePack.Open(PackOf(png));
                if (pack == null) return "has no pack";
                var e = pack.Find("0");
                if (e == null) return "has an empty pack";
                if (File.Exists(png))
                {
                    var bytes = File.ReadAllBytes(png);
                    if (e.SourceLength != bytes.Length || e.SourceHash != TexturePack.Hash(bytes)) return "has the pack of another picture";
                }
                pack.Read("0", -1, int.MaxValue);
                return null;
            }
            catch (Exception e) when (e is FormatException || e is IOException) { return "has a damaged pack: " + e.Message; }
        }

        /// <summary>What must not be released in root/pictures: files nothing names, missing ones, and pictures without their pack.</summary>
        public static void Problems(string root, HashSet<string> wanted, List<string> bad)
        {
            string dir = Path.Combine(root, "pictures");
            if (Directory.Exists(dir))
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    string rel = file.Substring(root.Length).TrimStart('/', '\\').Replace('\\', '/'), png = rel.EndsWith(TexturePack.Extension, StringComparison.Ordinal) ? Path.ChangeExtension(rel, ".png") : rel;
                    if (!wanted.Contains(png)) bad.Add(rel + ": nothing uses it");
                }
            foreach (string rel in wanted.OrderBy(w => w, StringComparer.Ordinal))
            {
                string png = Path.Combine(root, rel);
                bool there = File.Exists(png);
                if (!there && !File.Exists(PackOf(png))) { bad.Add(rel + ": missing"); continue; }
                if (there)
                {
                    var (w, h) = PngImage.Size(File.ReadAllBytes(png));
                    if (w == 0) { bad.Add(rel + ": not a PNG"); continue; }
                    if (!TexturePack.CanPack(w, h)) continue; // stays a PNG
                }
                if (PackProblem(png) is string why) bad.Add($"{rel}: {why}; run \"ItemModelCheck textures\" on this folder");
            }
        }

        /// <summary>Takes the PNGs out of a finished build's copy where a pack stands in for them. Returns the bytes saved.</summary>
        public static long Slim(string root)
        {
            string dir = Path.Combine(root, "pictures");
            if (!Directory.Exists(dir)) return 0;
            if (Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories).Length > 0) throw new InvalidOperationException(root + " is a project folder (it has .meta files), not a finished build");
            var pngs = Directory.GetFiles(dir, "*.png").Where(p => { var (w, h) = PngImage.Size(File.ReadAllBytes(p)); return TexturePack.CanPack(w, h); }).ToList();
            foreach (string p in pngs) if (PackProblem(p) is string why) throw new FormatException($"{Folder}{Path.GetFileName(p)} {why}");
            long saved = 0;
            foreach (string p in pngs) { saved += new FileInfo(p).Length; File.Delete(p); }
            return saved;
        }
    }
}

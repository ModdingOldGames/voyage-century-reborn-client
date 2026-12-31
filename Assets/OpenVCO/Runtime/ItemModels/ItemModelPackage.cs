using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace OpenVCO.ItemModels
{
    /// <summary>What may lie in Assets/StreamingAssets/ItemModels, the folder a release ships. Used by the build (it stops
    /// on a problem) and by the check tool's "package" command.</summary>
    public static class ItemModelPackage
    {
        public static readonly string[] Licences = { "GPL-3.0", "CC-BY-SA-4.0", "CC-BY-4.0", "CC0-1.0" };
        /// <summary>model id -> 0.70 fallback id, for a model whose folder is not there.</summary>
        public const string FallbackFile = "fallbacks.json";
        /// <summary>The bag pictures of our articles (tools/item-icons), and the list of which article shows which.</summary>
        public const string IconFolder = "icons", IconFile = "icons.json";
        public const string DrawnIcon = "drawn_";
        public const int IconSize = 32;
        /// <summary>The generator OpenVCO.Dump writes into its exports of 0.70 models.</summary>
        public const string DumpGenerator = "OpenVCO.Dump";

        /// <summary>The files of a model the game reads, and so the only ones that are packaged and released. Everything
        /// else in a delivery stays there: .blend files, logs, and the preview pictures, which show the 0.70 reference
        /// figure.</summary>
        public static List<string> GameFiles(ItemModelInfo info)
        {
            var files = new List<string>();
            foreach (string f in new[] { info.Glb, info.JsonFile, info.Side("m"), info.Side("f") })
                if (File.Exists(f) && !files.Contains(f)) files.Add(f);
            for (int d = 0; File.Exists(info.Texture(d)); d++) files.Add(info.Texture(d));
            if (info.Glove(0) != null)
                for (int d = 0; File.Exists(info.Glove(d)); d++) files.Add(info.Glove(d));
            if (File.Exists(info.Pack)) files.Add(info.Pack);
            return files;
        }

        /// <summary>Everything that must not be released, one line each; empty when the folder is clean (or has no model).</summary>
        public static List<string> Problems(string root)
        {
            var bad = new List<string>();
            if (!Directory.Exists(root)) return bad;
            var infos = ItemModelInfo.Scan(root);
            var folders = new HashSet<string>(infos.Select(i => Path.GetFullPath(i.Folder)), StringComparer.OrdinalIgnoreCase);
            var wanted = new HashSet<string>(infos.SelectMany(GameFiles).Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
            var icons = Icons(root, infos, bad);
            var shared = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length).TrimStart('/', '\\').Replace('\\', '/');
                if (rel.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(SharedPictures.Folder, StringComparison.Ordinal)) continue;
                if (icons.Contains(rel)) continue;
                string dir = Path.GetDirectoryName(file);
                if (string.Equals(Path.GetFileName(dir), "textures", StringComparison.OrdinalIgnoreCase)) dir = Path.GetDirectoryName(dir);
                string ext = Path.GetExtension(rel).ToLowerInvariant();
                if (!folders.Contains(Path.GetFullPath(dir)))
                {
                    if (rel != "LICENSE.txt" && rel != "CHANGELOG.md" && rel != "README.md" && rel != FallbackFile) bad.Add(rel + ": not part of a model folder");
                }
                else if (!wanted.Contains(Path.GetFullPath(file))) bad.Add(rel + ": the game does not read it (only the .glb, .json and textures/<id>.png, _c1.png ... belong here)");
                else if (ext == ".png") { if (!PngImage.IsPng(Head(file))) bad.Add(rel + ": not a PNG"); }
                else if (ext == ".glb")
                {
                    try
                    {
                        var glb = GlbFile.Read(File.ReadAllBytes(file));
                        shared.UnionWith(SharedPictures.Named(glb));
                        if (glb.Generator.IndexOf(DumpGenerator, StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(rel + ": an OpenVCO.Dump export of a 0.70 model");
                    }
                    catch (Exception e) when (e is FormatException || e is IOException) { bad.Add(rel + ": " + e.Message); }
                }            }
            foreach (var i in infos)
            {
                string name = Path.GetFileName(i.Folder);
                if (ItemModelIds.IsTest(i.Id)) bad.Add(name + ": a test model");
                if (File.Exists(i.Glb) || i.Kind == ItemModelKind.Sail)
                {
                    try { if (TexturePack.Problem(i) is string pack) bad.Add($"{name}: {Path.GetFileName(i.Pack)} {pack}; run \"ItemModelCheck textures\" on this folder"); }
                    catch (Exception e) when (e is FormatException || e is IOException) { bad.Add(name + ": " + e.Message); }
                }
                if (i.JsonError != null) bad.Add(name + ": " + i.JsonError);
                else
                {
                    if (Array.IndexOf(Licences, i.Json["licence"].Text("")) < 0) bad.Add(name + ": licence \"" + i.Json["licence"].Text("") + "\" is not one we can ship");
                    if (i.Kind == ItemModelKind.Pack ? string.IsNullOrWhiteSpace(i.Json["provenance"].Text(i.Json["provenance"][0].Text(""))) : i.Json["provenance"].Count == 0) bad.Add(name + ": no provenance");
                    if (i.Kind != ItemModelKind.Carried && i.Kind != ItemModelKind.Figurehead && i.Kind != ItemModelKind.Pack && !i.IsSheath && (i.Fallback <= 0 || ItemModelIds.IsOurs(i.Fallback))) bad.Add(name + ": no 0.70 fallback model");
                }
            }
            SharedPictures.Problems(root, shared, bad);
            if (infos.Count > 0 && !File.Exists(Path.Combine(root, "LICENSE.txt"))) bad.Add("LICENSE.txt is missing");
            return bad;
        }

        /// <summary>The files the icon list names (those that are right); what is wrong with the others goes to bad.</summary>
        static HashSet<string> Icons(string root, List<ItemModelInfo> infos, List<string> bad)
        {
            var good = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string folder = Path.Combine(root, IconFolder), list = Path.Combine(folder, IconFile);
            if (!File.Exists(list)) return good;
            Dictionary<string, string[]> articles;
            try { articles = ReadIcons(list); }
            catch (Exception e) when (e is FormatException || e is IOException) { bad.Add(IconFolder + "/" + IconFile + ": " + e.Message); return good; }
            good.Add(IconFolder + "/" + IconFile);
            var ids = new HashSet<int>(infos.Select(i => i.Id));
            foreach (string name in articles.Values.SelectMany(f => f).Distinct())
            {
                string rel = IconFolder + "/" + name + ".png", file = Path.Combine(folder, name + ".png");
                bool drawn = name.StartsWith(DrawnIcon, StringComparison.Ordinal); // of an article without a model (tools/item-icons/draw_icons.py)
                if (!drawn && (name.Length < 7 || !int.TryParse(name.Substring(0, 7), NumberStyles.None, CultureInfo.InvariantCulture, out int id) || !ids.Contains(id))) { bad.Add(rel + ": not the icon of a model in this folder"); continue; }
                if (!File.Exists(file)) { bad.Add(rel + ": missing"); continue; }
                byte[] head = Head(file);
                if (!PngImage.IsPng(head) || head.Length < 24 || head[18] != 0 || head[19] != IconSize || head[22] != 0 || head[23] != IconSize) { bad.Add(rel + ": not a 32 x 32 PNG"); continue; }
                good.Add(rel);
            }
            return good;
        }

        /// <summary>Article -> its icon, or a man's and a woman's (file names without .png).</summary>
        public static Dictionary<string, string[]> ReadIcons(string file)
        {
            var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!File.Exists(file)) return map;
            var json = JsonValue.Parse(File.ReadAllText(file));
            foreach (string k in json.Names)
            {
                var v = json[k];
                var names = v.Count > 0 ? Enumerable.Range(0, v.Count).Select(i => v[i].Text("")).ToArray() : new[] { v.Text("") };
                if (names.All(n => n.Length > 0 && n.IndexOfAny(new[] { '/', '\\', '.' }) < 0)) map[k] = names;
            }
            return map;
        }

        static byte[] Head(string file)
        {
            using var s = File.OpenRead(file);
            var b = new byte[64];
            int n = s.Read(b, 0, b.Length);
            Array.Resize(ref b, n);
            return b;
        }

        public static Dictionary<int, int> ReadFallbacks(string file)
        {
            var map = new Dictionary<int, int>();
            if (!File.Exists(file)) return map;
            var json = JsonValue.Parse(File.ReadAllText(file));
            foreach (string k in json.Names)
                if (int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && ItemModelIds.IsOurs(id)) map[id] = json[k].Int();
            return map;
        }

        public static string WriteFallbacks(IEnumerable<KeyValuePair<int, int>> map) =>
            "{\n" + string.Join(",\n", map.OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"  \"{p.Key}\": {p.Value}"))) + "\n}\n";
    }
}

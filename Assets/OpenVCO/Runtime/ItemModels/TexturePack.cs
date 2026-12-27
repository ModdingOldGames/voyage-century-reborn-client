using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// The pictures of one model ready for the graphics card: BC7 with every mip level, rows bottom up as Unity wants them
    /// (&lt;model folder&gt;/&lt;id&gt;.textures). Made by "ItemModelCheck textures" from the pictures in the .glb and the dye
    /// variants, never edited. A model without one, or whose picture is newer, is read from its PNGs. A finished build has the
    /// packs only: its PNGs are taken out (<see cref="Slim"/>).
    /// Layout: "OVTX", version, count; per picture its name, the length and hash of the PNG it was made from, width, height,
    /// levels, flags (1 = has cut-out texels), where its blocks start and a hash of each level; then the blocks.
    /// </summary>
    public sealed class TexturePack
    {
        public const string Extension = ".textures";
        const uint Magic = 0x5854564F;
        const int Version = 2;

        public sealed class Entry
        {
            /// <summary>"0", "1": image of the .glb, "m0" of the oars' .glb, "@1": the picture of dye 1.</summary>
            public string Name;
            public int SourceLength, Width, Height, Levels;
            public ulong SourceHash;
            public bool HasCutout;
            /// <summary>In the file; the blocks themselves only while writing.</summary>
            public long Offset;
            public byte[] Blocks;
            public ulong[] LevelHash;
        }

        public string File;
        public readonly List<Entry> Entries = new List<Entry>();

        public Entry Find(string name) => Entries.Find(e => e.Name == name);

        public static int LevelBytes(int width, int height) => Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * 16;

        static long Bytes(Entry e)
        {
            long n = 0;
            for (int i = 0; i < e.Levels; i++) n += LevelBytes(Math.Max(1, e.Width >> i), Math.Max(1, e.Height >> i));
            return n;
        }

        /// <summary>A hash of one level's blocks, eight bytes at a time.</summary>
        static ulong Hash(byte[] d, int at, int length)
        {
            ulong h = 14695981039346656037;
            for (int i = at; i + 8 <= at + length; i += 8) { h = unchecked((h ^ BitConverter.ToUInt64(d, i)) * 1099511628211); h ^= h >> 32; }
            return h;
        }

        static ulong[] LevelHashes(Entry e)
        {
            var h = new ulong[e.Levels];
            for (int i = 0, at = 0; i < e.Levels; i++) { int n = LevelBytes(Math.Max(1, e.Width >> i), Math.Max(1, e.Height >> i)); h[i] = Hash(e.Blocks, at, n); at += n; }
            return h;
        }

        /// <summary>FNV-1a over the PNG, to tell a pack made from another picture.</summary>
        public static ulong Hash(byte[] d)
        {
            ulong h = 14695981039346656037;
            foreach (byte b in d) h = unchecked((h ^ b) * 1099511628211);
            return h;
        }

        /// <summary>The list of pictures; null when there is no pack. Throws FormatException on a damaged one.</summary>
        public static TexturePack Open(string file)
        {
            if (!System.IO.File.Exists(file)) return null;
            using var s = System.IO.File.OpenRead(file);
            using var r = new BinaryReader(s, Encoding.UTF8);
            try
            {
                if (r.ReadUInt32() != Magic || r.ReadInt32() != Version) throw new FormatException("not a texture pack of this version");
                var pack = new TexturePack { File = file };
                int count = r.ReadInt32();
                if (count < 0 || count > 256) throw new FormatException("texture pack: damaged list");
                for (int i = 0; i < count; i++)
                {
                    var e = new Entry { Name = r.ReadString(), SourceLength = r.ReadInt32(), SourceHash = r.ReadUInt64(), Width = r.ReadInt32(), Height = r.ReadInt32(), Levels = r.ReadInt32(), HasCutout = (r.ReadInt32() & 1) != 0, Offset = r.ReadInt64() };
                    if (e.Width <= 0 || e.Height <= 0 || e.Width > PngImage.MaxSize || e.Height > PngImage.MaxSize || e.Levels < 1 || e.Levels > 13 || e.Offset < 0 || e.Offset + Bytes(e) > s.Length) throw new FormatException("texture pack: damaged entry " + e.Name);
                    e.LevelHash = new ulong[e.Levels];
                    for (int k = 0; k < e.Levels; k++) e.LevelHash[k] = r.ReadUInt64();
                    pack.Entries.Add(e);
                }
                return pack;
            }
            catch (EndOfStreamException) { throw new FormatException("texture pack: ends early"); }
        }

        /// <summary>The picture, without the levels above this size; null when the pack has none made from a PNG of this length
        /// (-1: any). Throws FormatException when its bytes are not the ones that were written.</summary>
        public PngImage Read(string name, int sourceLength, int maxSize)
        {
            var e = Find(name);
            if (e == null || (sourceLength >= 0 && sourceLength != e.SourceLength)) return null;
            var img = new PngImage { Width = e.Width, Height = e.Height, FullSize = Math.Max(e.Width, e.Height), HasCutout = e.HasCutout, BlockLevels = e.Levels };
            long at = e.Offset, left = Bytes(e);
            maxSize = PngImage.Most(img.FullSize, maxSize);
            while (Math.Max(img.Width, img.Height) > maxSize && img.BlockLevels > 1)
            {
                int skip = LevelBytes(img.Width, img.Height);
                at += skip; left -= skip;
                img.Width = Math.Max(1, img.Width >> 1); img.Height = Math.Max(1, img.Height >> 1); img.BlockLevels--;
            }
            img.Blocks = new byte[left];
            using var s = System.IO.File.OpenRead(File);
            s.Position = at;
            for (int got = 0; got < img.Blocks.Length;)
            {
                int n = s.Read(img.Blocks, got, img.Blocks.Length - got);
                if (n <= 0) throw new FormatException("texture pack: ends early");
                got += n;
            }
            for (int level = e.Levels - img.BlockLevels, from = 0; level < e.Levels; level++)
            {
                int n = LevelBytes(Math.Max(1, e.Width >> level), Math.Max(1, e.Height >> level));
                if (Hash(img.Blocks, from, n) != e.LevelHash[level]) throw new FormatException("picture " + name + " is damaged");
                from += n;
            }
            return img;
        }

        /// <summary>Writes the pack; pictures made from the same PNG share their blocks.</summary>
        public static void Write(string file, List<Entry> entries)
        {
            var kept = new List<Entry>();
            for (int pass = 0; pass < 2; pass++)
            {
                using var m = new MemoryStream();
                using var w = new BinaryWriter(m, Encoding.UTF8);
                w.Write(Magic); w.Write(Version); w.Write(entries.Count);
                foreach (var e in entries)
                {
                    w.Write(e.Name); w.Write(e.SourceLength); w.Write(e.SourceHash); w.Write(e.Width); w.Write(e.Height); w.Write(e.Levels); w.Write(e.HasCutout ? 1 : 0); w.Write(e.Offset);
                    e.LevelHash ??= LevelHashes(e);
                    foreach (ulong h in e.LevelHash) w.Write(h);
                }
                w.Flush();
                if (pass == 0)
                {
                    long at = m.Length;
                    foreach (var e in entries)
                    {
                        var same = kept.Find(k => k.SourceHash == e.SourceHash && k.SourceLength == e.SourceLength);
                        if (same != null) { e.Offset = same.Offset; continue; }
                        e.Offset = at; at += e.Blocks.Length; kept.Add(e);
                    }
                    continue;
                }
                foreach (var e in kept) w.Write(e.Blocks);
                w.Flush();
                System.IO.File.WriteAllBytes(file, m.ToArray());
            }
        }

        /// <summary>A picture of the model's own: inside the .glb, or its textures/&lt;id&gt;.png when the .glb only names that one. Null for
        /// a shared one (<see cref="SharedPictures"/>) and when the PNG was taken out.</summary>
        public static byte[] Own(ItemModelInfo info, GlbFile glb, int image) =>
            glb.Image(image) ?? (glb.Json["images"][image]["uri"].Text("") == info.OwnPicture && System.IO.File.Exists(info.Texture(0)) ? System.IO.File.ReadAllBytes(info.Texture(0)) : null);

        /// <summary>The pictures a pack is made of, by name.</summary>
        public static List<(string Name, byte[] Png)> Sources(ItemModelInfo info)
        {
            var list = new List<(string, byte[])>();
            foreach (string side in new[] { "", "m" })
            {
                string path = side == "" ? info.Glb : info.Side(side);
                if (!System.IO.File.Exists(path)) continue;
                var glb = GlbFile.Read(System.IO.File.ReadAllBytes(path));
                for (int i = 0; i < glb.Json["images"].Count; i++) if (Own(info, glb, i) is byte[] png) list.Add((side + i, png));
            }
            if (info.Kind == ItemModelKind.Sail && System.IO.File.Exists(info.Texture(0))) list.Add(("0", System.IO.File.ReadAllBytes(info.Texture(0))));
            for (int d = 1; System.IO.File.Exists(info.Texture(d)); d++) list.Add(("@" + d, System.IO.File.ReadAllBytes(info.Texture(d))));
            return list;
        }

        /// <summary>A side that is no multiple of 4 cannot be BC7: such a picture stays a PNG.</summary>
        public static bool CanPack(int width, int height) => width % 4 == 0 && height % 4 == 0;

        /// <summary>The names a pack must have when the PNGs are gone: the .glb's images that point into it, and the dyes the
        /// .json counts.</summary>
        static IEnumerable<string> Missing(ItemModelInfo info)
        {
            foreach (string side in new[] { "", "m" })
            {
                string path = side == "" ? info.Glb : info.Side(side);
                if (!System.IO.File.Exists(path)) continue;
                foreach (var i in GlbFile.Read(System.IO.File.ReadAllBytes(path)).Json["images"].Items())
                    if (i["uri"].Text("") is string uri && uri.IndexOf('#') is int at && at >= 0) yield return uri.Substring(at + 1);
            }
            if (info.Kind == ItemModelKind.Sail && !System.IO.File.Exists(info.Texture(0))) yield return "0";
            for (int d = 1; d < info.Json["variants"].Int(1); d++) if (!System.IO.File.Exists(info.Texture(d))) yield return "@" + d;
        }

        /// <summary>Takes the PNGs out of the models of a finished build (never of the project): the pictures in the .glb files
        /// and textures/&lt;id&gt;*.png go, the packs stay. Bag pictures and the leather of gloves stay PNG. Returns the bytes
        /// saved; throws, before anything is changed, when a pack is not right.</summary>
        public static long Slim(string root)
        {
            var infos = ItemModelInfo.Scan(root);
            if (Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories).Length > 0) throw new InvalidOperationException(root + " is a project folder (it has .meta files), not a finished build");
            foreach (var i in infos)
            {
                if (Problem(i) is string why) throw new FormatException(Path.GetFileName(i.Pack) + " " + why);
                var pack = Open(i.Pack);
                foreach (var (name, _) in Sources(i)) if (pack.Find(name) == null) throw new FormatException(Path.GetFileName(i.Pack) + " has no picture " + name + " (its sides are no multiples of 4)");
            }
            long saved = 0;
            foreach (var i in infos)
            {
                foreach (string side in new[] { "", "m" })
                {
                    string path = side == "" ? i.Glb : i.Side(side);
                    if (!System.IO.File.Exists(path)) continue;
                    var all = System.IO.File.ReadAllBytes(path);
                    var glb = GlbFile.Read(all);
                    var less = glb.WithoutImages(image => SharedPictures.Named(glb, image) != null ? null : Path.GetFileName(i.Pack) + "#" + side + image);
                    saved += all.Length - less.Length;
                    System.IO.File.WriteAllBytes(path, less);
                }
                var gloves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int d = 0; i.Glove(d) is string glove && System.IO.File.Exists(glove); d++) gloves.Add(Path.GetFullPath(glove));
                var pngs = new List<string>();
                for (int d = 0; System.IO.File.Exists(i.Texture(d)); d++) if (!gloves.Contains(Path.GetFullPath(i.Texture(d)))) pngs.Add(i.Texture(d));
                foreach (string png in pngs) { saved += new FileInfo(png).Length; System.IO.File.Delete(png); }
                string folder = Path.Combine(i.Folder, "textures");
                if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            }
            return saved + SharedPictures.Slim(root);
        }

        /// <summary>Why the model's pack is not the one of its pictures, or null when it is.</summary>
        public static string Problem(ItemModelInfo info)
        {
            TexturePack pack;
            try { pack = Open(info.Pack); }
            catch (Exception e) when (e is FormatException || e is IOException) { return e.Message; }
            if (pack == null) return "is missing";
            foreach (string name in Missing(info))
            {
                try { if (pack.Read(name, -1, int.MaxValue) == null) return "lacks picture " + name; }
                catch (FormatException e) { return "is damaged: " + e.Message; }
            }
            var sources = Sources(info);
            if (sources.Count > 0 && pack.Entries.Find(e => !sources.Exists(s => s.Name == e.Name)) is Entry extra) return "holds picture " + extra.Name + ", which the model does not have";
            foreach (var (name, png) in sources)
            {
                var e = pack.Find(name);
                if (e == null)
                {
                    if (PngImage.Size(png) is var (w, h) && CanPack(w, h)) return "lacks picture " + name;
                }
                else if (e.SourceLength != png.Length || e.SourceHash != Hash(png)) return "was made from another picture " + name;
                else
                {
                    try { pack.Read(name, -1, int.MaxValue); }
                    catch (FormatException x) { return "is damaged: " + x.Message; }
                }
            }
            return null;
        }
    }
}

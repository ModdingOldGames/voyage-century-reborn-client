using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>"textures": the BC7 pack beside every model of a packaged folder, and how far it is from the PNGs.</summary>
    static class Packs
    {
        public static int Run(string folder, bool again, bool all)
        {
            var one = ItemModelInfo.Read(Path.GetFullPath(folder));
            var infos = (one != null ? new List<ItemModelInfo> { one } : ItemModelInfo.Scan(folder)).Where(i => File.Exists(i.Glb) || i.Kind == ItemModelKind.Sail).ToList();
            bool shared = Directory.Exists(Path.Combine(folder, "pictures"));
            if (infos.Count == 0 && !shared) { Console.Error.WriteLine("no model folder in " + folder); return 2; }
            var notes = new List<(double Db, string Line)>();
            var failed = new List<string>();
            if (shared) Shared(folder, again, infos.Count == 0, notes, failed);
            int made = 0;
            foreach (var info in infos)
            {
                try
                {
                    if (!again && TexturePack.Problem(info) == null) continue;
                    var entries = new List<TexturePack.Entry>();
                    TexturePack before = null;
                    if (!again) try { before = TexturePack.Open(info.Pack); } catch (FormatException) { }
                    foreach (var (name, png) in TexturePack.Sources(info))
                    {
                        ulong hash = TexturePack.Hash(png);
                        var twin = entries.Find(x => x.SourceHash == hash && x.SourceLength == png.Length);
                        if (twin != null) { entries.Add(new TexturePack.Entry { Name = name, SourceLength = twin.SourceLength, SourceHash = hash, Width = twin.Width, Height = twin.Height, Levels = twin.Levels, HasCutout = twin.HasCutout, Blocks = twin.Blocks }); continue; }
                        // the same picture as last time: its blocks are kept
                        var old = before?.Entries.Find(x => x.SourceHash == hash && x.SourceLength == png.Length);
                        if (old != null) { entries.Add(new TexturePack.Entry { Name = name, SourceLength = old.SourceLength, SourceHash = hash, Width = old.Width, Height = old.Height, Levels = old.Levels, HasCutout = old.HasCutout, Blocks = before.Read(old.Name, -1, int.MaxValue).Blocks }); continue; }
                        var img = PngImage.Decode(png);
                        if (!TexturePack.CanPack(img.Width, img.Height)) continue;
                        var (blocks, db, worst, flips) = Encode(img);
                        entries.Add(new TexturePack.Entry { Name = name, SourceLength = png.Length, SourceHash = hash, Width = img.Width, Height = img.Height, Levels = img.Levels.Count, HasCutout = img.HasCutout, Blocks = blocks });
                        notes.Add((db, $"{Path.GetFileName(info.Folder)} {name}: {img.Width}x{img.Height}, {db:0.0} dB, worst block {worst:0.0} levels off, {flips} texels change between drawn and cut out"));
                    }
                    TexturePack.Write(info.Pack, entries);
                    made++;
                }
                catch (Exception e) when (e is FormatException || e is IOException) { failed.Add(Path.GetFileName(info.Folder) + ": " + e.Message); }
            }
            foreach (var n in notes.OrderBy(n => n.Db).Take(all ? int.MaxValue : 5)) Console.WriteLine("  " + n.Line);
            foreach (string f in failed) Console.WriteLine("FAIL " + f);
            Console.WriteLine($"{infos.Count} model(s): {made} pack(s) written, {infos.Count - made - failed.Count} up to date, {infos.Sum(i => File.Exists(i.Pack) ? new FileInfo(i.Pack).Length : 0) / 1e6:0.0} MB");
            return failed.Count == 0 ? 0 : 1;
        }

        /// <summary>A pack beside every shared picture. In rooms, one that lies softly over the wall (glTF alphaMode BLEND) keeps its
        /// alpha as it is.</summary>
        static void Shared(string folder, bool again, bool rooms, List<(double Db, string Line)> notes, List<string> failed)
        {
            var soft = new HashSet<string>();
            if (rooms)
                foreach (string file in Directory.GetFiles(folder, "*.glb", SearchOption.AllDirectories))
                {
                    var glb = GlbFile.Read(File.ReadAllBytes(file));
                    for (int m = 0; m < glb.Json["materials"].Count; m++)
                        if (glb.Json["materials"][m]["alphaMode"].Text("") == "BLEND" && glb.BaseImage(m) is int i && i >= 0 && SharedPictures.Named(glb, i) is string name) soft.Add(name);
                }
            int made = 0, all = 0; long bytes = 0;
            foreach (string png in Directory.GetFiles(Path.Combine(folder, "pictures"), "*.png"))
            {
                string pack = Path.ChangeExtension(png, TexturePack.Extension), called = SharedPictures.Folder + Path.GetFileName(png);
                all++;
                try
                {
                    if (again || SharedPictures.PackProblem(png) != null)
                    {
                        var source = File.ReadAllBytes(png);
                        var img = PngImage.Decode(source);
                        if (!TexturePack.CanPack(img.Width, img.Height)) continue;
                        bool cutout = img.HasCutout;
                        if (soft.Contains(called)) img.HasCutout = false; // for the encoder: no texel is all or nothing
                        var (blocks, db, worst, flips) = Encode(img);
                        TexturePack.Write(pack, new List<TexturePack.Entry> { new TexturePack.Entry { Name = "0", SourceLength = source.Length, SourceHash = TexturePack.Hash(source), Width = img.Width, Height = img.Height, Levels = img.Levels.Count, HasCutout = cutout, Blocks = blocks } });
                        notes.Add((db, $"{called}: {img.Width}x{img.Height}, {db:0.0} dB, worst block {worst:0.0} levels off, {flips} texels change between drawn and cut out"));
                        made++;
                    }
                    bytes += new FileInfo(pack).Length;
                }
                catch (Exception e) when (e is FormatException || e is IOException) { failed.Add(called + ": " + e.Message); }
            }
            Console.WriteLine($"{all} shared picture(s), {soft.Count} soft: {made} pack(s) written, {bytes / 1e6:0.0} MB");
        }

        /// <summary>Texels that are never drawn take the mean colour of the drawn ones of their block, so the block spends
        /// nothing on them.</summary>
        static void FillHidden(byte[] d, int w, int h)
        {
            for (int by = 0; by < h; by += 4)
                for (int bx = 0; bx < w; bx += 4)
                {
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int y = by; y < Math.Min(h, by + 4); y++)
                        for (int x = bx; x < Math.Min(w, bx + 4); x++) { int o = (y * w + x) * 4; if (d[o + 3] >= 128) { r += d[o]; g += d[o + 1]; b += d[o + 2]; n++; } }
                    if (n == 0) continue;
                    for (int y = by; y < Math.Min(h, by + 4); y++)
                        for (int x = bx; x < Math.Min(w, bx + 4); x++) { int o = (y * w + x) * 4; if (d[o + 3] < 128) { d[o] = (byte)(r / n); d[o + 1] = (byte)(g / n); d[o + 2] = (byte)(b / n); } }
                }
        }

        /// <summary>In blocks where a texel would change between drawn and cut out, alpha becomes all or nothing. False: there
        /// are none.</summary>
        static bool Harden(byte[] d, ColorRgba32[] back, int w, int h)
        {
            var blocks = new HashSet<(int, int)>();
            for (int i = 0; i < back.Length; i++) if (d[i * 4 + 3] >= 128 != back[i].a >= 128) blocks.Add((i % w / 4, i / w / 4));
            foreach (var (bx, by) in blocks)
                for (int y = by * 4; y < Math.Min(h, by * 4 + 4); y++)
                    for (int x = bx * 4; x < Math.Min(w, bx * 4 + 4); x++) { int o = (y * w + x) * 4 + 3; d[o] = d[o] >= 128 ? (byte)255 : (byte)0; }
            return blocks.Count > 0;
        }

        /// <summary>Every level in BC7, rows bottom up; with the difference of the full-size level to the PNG: PSNR of the colour
        /// that is seen, the mean difference of the worst 4x4 block, and the texels that cross half alpha.</summary>
        static (byte[] Blocks, double Db, double Worst, int Flips) Encode(PngImage img)
        {
            var enc = new BcEncoder(CompressionFormat.Bc7);
            enc.OutputOptions.GenerateMipMaps = false;
            enc.OutputOptions.Quality = CompressionQuality.Balanced;
            enc.Options.IsParallel = true;
            using var all = new MemoryStream();
            double sum = 0, worst = 0; long seen = 0; int flips = 0;
            for (int level = 0; level < img.Levels.Count; level++)
            {
                int w = Math.Max(1, img.Width >> level), h = Math.Max(1, img.Height >> level);
                var src = img.Levels[level];
                var flipped = new byte[src.Length];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(src, y * w * 4, flipped, (h - 1 - y) * w * 4, w * 4);
                if (img.HasCutout) FillHidden(flipped, w, h);
                var blocks = enc.EncodeToRawBytes(flipped, w, h, PixelFormat.Rgba32, 0, out _, out _);
                if (img.HasCutout && w >= 4 && h >= 4 && Harden(flipped, new BcDecoder().DecodeRaw(blocks, w, h, CompressionFormat.Bc7), w, h)) blocks = enc.EncodeToRawBytes(flipped, w, h, PixelFormat.Rgba32, 0, out _, out _);
                if (blocks.Length != TexturePack.LevelBytes(w, h)) throw new FormatException($"level {w}x{h} became {blocks.Length} bytes");
                all.Write(blocks);
                if (level > 0) continue;
                var back = new BcDecoder().DecodeRaw(blocks, w, h, CompressionFormat.Bc7);
                for (int by = 0; by < h; by += 4)
                    for (int bx = 0; bx < w; bx += 4)
                    {
                        double block = 0; int texels = 0;
                        for (int y = by; y < by + 4; y++)
                            for (int x = bx; x < bx + 4; x++)
                            {
                                int o = (y * w + x) * 4;
                                var c = back[y * w + x];
                                if (flipped[o + 3] >= 128 != c.a >= 128) flips++;
                                if (flipped[o + 3] < 128) continue;
                                int r = flipped[o] - c.r, g = flipped[o + 1] - c.g, b = flipped[o + 2] - c.b;
                                sum += r * r + g * g + b * b; seen++;
                                block += Math.Abs(r) + Math.Abs(g) + Math.Abs(b); texels++;
                            }
                        if (texels > 0) worst = Math.Max(worst, block / texels / 3);
                    }
            }
            double mse = seen > 0 ? sum / seen / 3 : 0;
            return (all.ToArray(), mse > 0 ? 10 * Math.Log10(255 * 255 / mse) : 99, worst, flips);
        }
    }
}

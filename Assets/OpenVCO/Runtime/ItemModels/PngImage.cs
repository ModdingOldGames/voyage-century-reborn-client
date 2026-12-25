using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// A PNG decoded to RGBA32 with its mip chain, off the main thread and without Unity (the model check tool uses it too).
    /// Every colour type at 8 or 16 bits and palettes of 1-8 bits; interlaced files are refused.
    /// Rows run top to bottom, as in the file.
    /// </summary>
    public sealed class PngImage
    {
        public const int MaxSize = 4096;
        public int Width, Height;
        /// <summary>RGBA32 levels, full size first; dropped once the texture is on the graphics card.</summary>
        public List<byte[]> Levels = new List<byte[]>();
        /// <summary>Instead of <see cref="Levels"/>: BC7 blocks of every level, rows bottom up (<see cref="TexturePack"/>).</summary>
        public byte[] Blocks;
        public int BlockLevels;
        /// <summary>The longer side in the file; Width and Height are smaller when the top levels were left out.</summary>
        public int FullSize;
        /// <summary>Some texel is below half alpha: it is cut out when drawn.</summary>
        public bool HasCutout;

        static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        public static bool IsPng(byte[] d)
        {
            if (d == null || d.Length < 33) return false;
            for (int i = 0; i < 8; i++) if (d[i] != Signature[i]) return false;
            return true;
        }

        /// <summary>Width and height from the header.</summary>
        public static (int Width, int Height) Size(byte[] d) => IsPng(d) ? (Be(d, 16), Be(d, 20)) : (0, 0);

        /// <summary>The longest side drawn of a picture that is this large in full: maxSize, but never less than half of it, so a
        /// player without HD textures sees 2048 at 1024 and 1024 at 512.</summary>
        public static int Most(int full, int maxSize) => Math.Max(maxSize, full / 2);

        /// <summary>The longer side once it is halved until it fits.</summary>
        public int SizeWithin(int maxSize) { int s = FullSize, most = Most(FullSize, maxSize); while (s > most) s >>= 1; return s; }

        /// <summary>Drops the levels above this size.</summary>
        public PngImage Fit(int maxSize)
        {
            while (Math.Max(Width, Height) > maxSize && Levels.Count > 1)
            {
                Levels.RemoveAt(0);
                Width = Math.Max(1, Width >> 1); Height = Math.Max(1, Height >> 1);
            }
            return this;
        }

        /// <summary><see cref="Blocks"/> decoded into <see cref="Levels"/>, rows top to bottom.</summary>
        public PngImage Unpacked()
        {
            if (Blocks == null) return this;
            for (int level = 0, at = 0; level < BlockLevels; level++)
            {
                int w = Math.Max(1, Width >> level), h = Math.Max(1, Height >> level);
                var up = Bc7Decoder.Decode(Blocks, at, w, h);
                var down = new byte[up.Length];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(up, y * w * 4, down, (h - 1 - y) * w * 4, w * 4);
                Levels.Add(down);
                at += TexturePack.LevelBytes(w, h);
            }
            Blocks = null;
            return this;
        }

        static int Be(byte[] d, int at) => d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3];

        public static PngImage Decode(byte[] d, bool mips = true)
        {
            if (!IsPng(d)) throw new FormatException("not a PNG image");
            int w = 0, h = 0, depth = 0, type = 0;
            byte[] palette = null, trns = null;
            using var idat = new MemoryStream();
            bool ended = false;
            for (int at = 8; at + 12 <= d.Length && !ended;)
            {
                int len = Be(d, at);
                if (len < 0 || len > d.Length - at - 12) throw new FormatException("PNG: truncated");
                string id = "" + (char)d[at + 4] + (char)d[at + 5] + (char)d[at + 6] + (char)d[at + 7];
                int body = at + 8;
                switch (id)
                {
                    case "IHDR":
                        if (len < 13) throw new FormatException("PNG: bad header");
                        w = Be(d, body); h = Be(d, body + 4); depth = d[body + 8]; type = d[body + 9];
                        if (d[body + 12] != 0) throw new FormatException("PNG: interlaced; save it without interlacing");
                        break;
                    case "PLTE": palette = Sub(d, body, len); break;
                    case "tRNS": trns = Sub(d, body, len); break;
                    case "IDAT": idat.Write(d, body, len); break;
                    case "IEND": ended = true; break;
                }
                at += len + 12;
            }
            if (w <= 0 || h <= 0 || w > MaxSize || h > MaxSize) throw new FormatException($"PNG: size {w}x{h}");
            int channels = type == 0 || type == 3 ? 1 : type == 2 ? 3 : type == 4 ? 2 : type == 6 ? 4 : 0;
            bool depthOk = depth == 8 || (depth == 16 && type != 3) || ((depth == 1 || depth == 2 || depth == 4) && (type == 0 || type == 3));
            if (channels == 0 || !depthOk) throw new FormatException($"PNG: colour type {type} at {depth} bits");
            if (type == 3 && palette == null) throw new FormatException("PNG: no palette");
            if (idat.Length < 6) throw new FormatException("PNG: no image data");
            int bits = channels * depth, bpp = Math.Max(1, bits / 8), stride = (w * bits + 7) / 8;
            var raw = new byte[(stride + 1) * h];
            idat.Position = 2; // zlib header
            using (var z = new DeflateStream(idat, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < raw.Length)
                {
                    int n;
                    try { n = z.Read(raw, got, raw.Length - got); }
                    catch (InvalidDataException) { throw new FormatException("PNG: damaged image data"); }
                    if (n <= 0) throw new FormatException("PNG: image data ends early");
                    got += n;
                }
            }
            var prev = new byte[stride];
            var row = new byte[stride];
            var img = new PngImage { Width = w, Height = h, FullSize = Math.Max(w, h) };
            var rgba = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int o = y * (stride + 1);
                Buffer.BlockCopy(raw, o + 1, row, 0, stride);
                Unfilter(raw[o], row, prev, bpp);
                for (int x = 0; x < w; x++)
                {
                    int p = (y * w + x) * 4;
                    byte r, g, b, a = 255;
                    int step = depth == 16 ? 2 : 1;
                    if (type == 3)
                    {
                        int i = Sample(row, x, depth);
                        if (i * 3 + 2 >= palette.Length) throw new FormatException("PNG: palette index out of range");
                        r = palette[i * 3]; g = palette[i * 3 + 1]; b = palette[i * 3 + 2];
                        if (trns != null && i < trns.Length) a = trns[i];
                    }
                    else if (type == 0)
                    {
                        int v = depth >= 8 ? row[x * step] : Sample(row, x, depth);
                        if (trns != null && trns.Length >= 2 && depth <= 8 && v == trns[1]) a = 0;
                        r = g = b = (byte)(depth >= 8 ? v : v * 255 / ((1 << depth) - 1));
                    }
                    else
                    {
                        int s = x * channels * step;
                        if (type == 4) { r = g = b = row[s]; a = row[s + step]; }
                        else
                        {
                            r = row[s]; g = row[s + step]; b = row[s + 2 * step];
                            if (type == 6) a = row[s + 3 * step];
                            else if (trns != null && trns.Length >= 6 && depth == 8 && r == trns[1] && g == trns[3] && b == trns[5]) a = 0;
                        }
                    }
                    if (a < 128) img.HasCutout = true;
                    rgba[p] = r; rgba[p + 1] = g; rgba[p + 2] = b; rgba[p + 3] = a;
                }
                var t = prev; prev = row; row = t;
            }
            img.Levels.Add(rgba);
            if (mips) img.BuildMips();
            return img;
        }

        public static PngImage FromRgba(byte[] rgba, int width, int height)
        {
            var img = new PngImage { Width = width, Height = height, FullSize = Math.Max(width, height) };
            img.Levels.Add(rgba);
            img.BuildMips();
            return img;
        }

        static byte[] Sub(byte[] d, int at, int len) { var r = new byte[len]; Buffer.BlockCopy(d, at, r, 0, len); return r; }

        static int Sample(byte[] row, int x, int depth)
        {
            if (depth == 8) return row[x];
            int bit = x * depth;
            return row[bit >> 3] >> (8 - depth - (bit & 7)) & ((1 << depth) - 1);
        }

        static void Unfilter(int filter, byte[] row, byte[] prev, int bpp)
        {
            if (filter < 0 || filter > 4) throw new FormatException("PNG: bad row filter");
            if (filter == 0) return;
            for (int i = 0; i < row.Length; i++)
            {
                int a = i >= bpp ? row[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                int add;
                if (filter == 1) add = a;
                else if (filter == 2) add = b;
                else if (filter == 3) add = (a + b) >> 1;
                else
                {
                    int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                    add = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                }
                row[i] = (byte)(row[i] + add);
            }
        }

        /// <summary>Box-filtered mips; colour is averaged by alpha, so cut-out edges do not pick up the hidden colour.</summary>
        void BuildMips()
        {
            int w = Width, h = Height;
            var src = Levels[0];
            while (w > 1 || h > 1)
            {
                int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1);
                var dst = new byte[nw * nh * 4];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = Math.Min(w - 1, x * 2), x1 = Math.Min(w - 1, x * 2 + 1), y0 = Math.Min(h - 1, y * 2), y1 = Math.Min(h - 1, y * 2 + 1);
                    int i0 = (y0 * w + x0) * 4, i1 = (y0 * w + x1) * 4, i2 = (y1 * w + x0) * 4, i3 = (y1 * w + x1) * 4, o = (y * nw + x) * 4;
                    int a0 = src[i0 + 3], a1 = src[i1 + 3], a2 = src[i2 + 3], a3 = src[i3 + 3], sum = a0 + a1 + a2 + a3;
                    for (int k = 0; k < 3; k++)
                        dst[o + k] = sum == 0 ? (byte)((src[i0 + k] + src[i1 + k] + src[i2 + k] + src[i3 + k] + 2) >> 2)
                            : (byte)((src[i0 + k] * a0 + src[i1 + k] * a1 + src[i2 + k] * a2 + src[i3 + k] * a3 + sum / 2) / sum);
                    dst[o + 3] = (byte)((sum + 2) >> 2);
                }
                Levels.Add(dst);
                src = dst; w = nw; h = nh;
            }
        }
    }
}

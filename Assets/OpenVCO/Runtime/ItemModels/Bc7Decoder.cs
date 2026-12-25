using System;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// BC7 blocks to RGBA32 on the processor, for a graphics card that cannot read them. Written from the format's public
    /// description (Khronos Data Format, BPTC); compared with BCnEncoder's decoder on every pack (ItemModelCheck textures).
    /// </summary>
    public static class Bc7Decoder
    {
        // per mode: subsets, partition bits, rotation bits, index selection bits, colour bits, alpha bits, p-bits per endpoint,
        // shared p-bits, index bits, second index bits
        static readonly byte[][] Modes =
        {
            new byte[] { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 },
            new byte[] { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
            new byte[] { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 },
            new byte[] { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
            new byte[] { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 },
            new byte[] { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
            new byte[] { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 },
            new byte[] { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
        };
        static readonly byte[][] Weights = { null, null, new byte[] { 0, 21, 43, 64 }, new byte[] { 0, 9, 18, 27, 37, 46, 55, 64 }, new byte[] { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 } };

        // which subset a texel belongs to: one bit a texel for two subsets, two bits for three
        static readonly ushort[] Two =
        {
            0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec, 0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000,
            0xf710, 0x8e, 0x7100, 0x8ce, 0x8c, 0x7310, 0x3100, 0x8cce, 0x88c, 0x3110, 0x6666, 0x366c, 0x17e8, 0xff0, 0x718e, 0x399c,
            0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a, 0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x660,
            0x272, 0x4e4, 0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718, 0xccf0, 0xfcc, 0x7744, 0xee22,
        };
        static readonly uint[] Three =
        {
            0xaa685050u, 0x6a5a5040u, 0x5a5a4200u, 0x5450a0a8u, 0xa5a50000u, 0xa0a05050u, 0x5555a0a0u, 0x5a5a5050u,
            0xaa550000u, 0xaa555500u, 0xaaaa5500u, 0x90909090u, 0x94949494u, 0xa4a4a4a4u, 0xa9a59450u, 0x2a0a4250u,
            0xa5945040u, 0xa425054u, 0xa5a5a500u, 0x55a0a0a0u, 0xa8a85454u, 0x6a6a4040u, 0xa4a45000u, 0x1a1a0500u,
            0x50a4a4u, 0xaaa59090u, 0x14696914u, 0x69691400u, 0xa08585a0u, 0xaa821414u, 0x50a4a450u, 0x6a5a0200u,
            0xa9a58000u, 0x5090a0a8u, 0xa8a09050u, 0x24242424u, 0xaa5500u, 0x24924924u, 0x24499224u, 0x50a50a50u,
            0x500aa550u, 0xaaaa4444u, 0x66660000u, 0xa5a0a5a0u, 0x50a050a0u, 0x69286928u, 0x44aaaa44u, 0x66666600u,
            0xaa444444u, 0x54a854a8u, 0x95809580u, 0x96969600u, 0xa85454a8u, 0x80959580u, 0xaa141414u, 0x96960000u,
            0xaaaa1414u, 0xa05050a0u, 0xa0a5a5a0u, 0x96000000u, 0x40804080u, 0xa9a8a9a8u, 0xaaaaaa44u, 0x2a4a5254u,
        };
        // the texel of the second and third subset whose index has one bit less
        static readonly byte[] Anchor2 =
        {
            15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
            15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
        };
        static readonly byte[] Anchor3A =
        {
            3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
            8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
        };
        static readonly byte[] Anchor3B =
        {
            15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
            15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
        };

        struct Bits
        {
            ulong _lo, _hi;
            public Bits(byte[] d, int at) { _lo = BitConverter.ToUInt64(d, at); _hi = BitConverter.ToUInt64(d, at + 8); }
            public int Read(int n)
            {
                if (n == 0) return 0;
                int v = (int)(_lo & ((1UL << n) - 1));
                _lo = _lo >> n | _hi << (64 - n);
                _hi >>= n;
                return v;
            }
        }

        /// <summary>One level of width x height texels, rows in the order of the blocks.</summary>
        public static byte[] Decode(byte[] blocks, int at, int width, int height)
        {
            var o = new byte[width * height * 4];
            var texels = new byte[64];
            int across = Math.Max(1, (width + 3) / 4), down = Math.Max(1, (height + 3) / 4);
            var ends = new int[24]; // subset, end, channel
            var first = new int[16];
            for (int by = 0; by < down; by++)
                for (int bx = 0; bx < across; bx++, at += 16)
                {
                    Block(blocks, at, texels, ends, first);
                    int w = Math.Min(4, width - bx * 4), h = Math.Min(4, height - by * 4);
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(texels, y * 16, o, ((by * 4 + y) * width + bx * 4) * 4, w * 4);
                }
            return o;
        }

        static void Block(byte[] d, int at, byte[] texels, int[] ends, int[] first)
        {
            int mode = 0;
            while (mode < 8 && (d[at] >> mode & 1) == 0) mode++;
            if (mode == 8) { Array.Clear(texels, 0, 64); return; } // reserved: transparent black
            var m = Modes[mode];
            var bits = new Bits(d, at);
            bits.Read(mode + 1);
            int subsets = m[0], partition = bits.Read(m[1]), rotation = bits.Read(m[2]), swap = bits.Read(m[3]);
            int colour = m[4], alpha = m[5], count = subsets * 2;
            for (int c = 0; c < 3; c++) for (int e = 0; e < count; e++) ends[e * 4 + c] = bits.Read(colour);
            for (int e = 0; e < count; e++) ends[e * 4 + 3] = alpha > 0 ? bits.Read(alpha) : 255;
            if (m[6] + m[7] > 0)
            {
                int shared = 0;
                for (int e = 0; e < count; e++)
                {
                    int p = m[7] == 0 || (e & 1) == 0 ? shared = bits.Read(1) : shared;
                    for (int c = 0; c < (alpha > 0 ? 4 : 3); c++) ends[e * 4 + c] = ends[e * 4 + c] << 1 | p;
                }
                colour++;
                if (alpha > 0) alpha++;
            }
            for (int e = 0; e < count; e++)
                for (int c = 0; c < (alpha > 0 ? 4 : 3); c++)
                {
                    int n = c < 3 ? colour : alpha, v = ends[e * 4 + c] << (8 - n);
                    ends[e * 4 + c] = v | v >> n;
                }
            int Subset(int t) => subsets == 1 ? 0 : subsets == 2 ? Two[partition] >> t & 1 : (int)(Three[partition] >> (2 * t) & 3);
            bool Anchor(int t) => t == 0 || (subsets == 2 && t == Anchor2[partition]) || (subsets == 3 && (t == Anchor3A[partition] || t == Anchor3B[partition]));
            for (int t = 0; t < 16; t++) first[t] = bits.Read(m[8] - (Anchor(t) ? 1 : 0));
            for (int t = 0; t < 16; t++)
            {
                int s = Subset(t) * 8, one = Weights[m[8]][first[t]], a = one, col = one;
                if (m[9] > 0)
                {
                    int two = Weights[m[9]][bits.Read(m[9] - (t == 0 ? 1 : 0))];
                    if (swap == 0) a = two; else col = two;
                }
                for (int c = 0; c < 4; c++)
                {
                    int w = c < 3 ? col : a;
                    texels[t * 4 + c] = (byte)((ends[s + c] * (64 - w) + ends[s + 4 + c] * w + 32) >> 6);
                }
                if (rotation > 0) (texels[t * 4 + 3], texels[t * 4 + rotation - 1]) = (texels[t * 4 + rotation - 1], texels[t * 4 + 3]);
            }
        }
    }
}

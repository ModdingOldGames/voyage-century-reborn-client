using System;
using UnityEngine;

namespace OpenVCO.Rendering
{
    public enum VcoTextureFormat { Dxt1, Dxt3, Dxt5, Rgba32, Bgra32 }

    /// <summary>Uploads decoded .tx payloads to the GPU. Unity has no BC2 (DXT3) format,
    /// so DXT3 is transcoded block-by-block to DXT5 (colour block copied, explicit 4-bit alpha
    /// re-fit to DXT5's interpolated alpha).</summary>
    public static class DxtTextures
    {
        public static Texture2D Create(int width, int height, VcoTextureFormat fmt, byte[] data, int mipCount, bool linear = false, string name = null)
        {
            TextureFormat uf;
            byte[] payload = data;
            switch (fmt)
            {
                case VcoTextureFormat.Dxt1: uf = TextureFormat.DXT1; break;
                case VcoTextureFormat.Dxt5: uf = TextureFormat.DXT5; break;
                case VcoTextureFormat.Dxt3: uf = TextureFormat.DXT5; payload = Dxt3ToDxt5(data); break;
                case VcoTextureFormat.Bgra32: uf = TextureFormat.BGRA32; break;
                default: uf = TextureFormat.RGBA32; break;
            }
            // The source chain may stop early: the .tx files (like the D3DX DDS the client converted them from) end at the
            // 4x4 level (a 256x256 texture has 7 levels, not 9). Unity takes an explicit level count, so the partial chain
            // is uploaded as it is (a full-chain request would not match the payload and lose every mip).
            mipCount = Math.Max(1, mipCount);
            var tex = new Texture2D(width, height, uf, mipCount, linear) { name = name ?? "vco_tx", wrapMode = TextureWrapMode.Repeat, filterMode = mipCount > 1 ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = 4 };
            int expected = ExpectedSize(width, height, uf, tex.mipmapCount);
            if (payload.Length < expected)
            {
                // Source has fewer mips than Unity expects: rebuild with a single level.
                UnityEngine.Object.Destroy(tex);
                tex = new Texture2D(width, height, uf, false, linear) { name = name ?? "vco_tx", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                int one = ExpectedSize(width, height, uf, 1);
                if (payload.Length > one) Array.Resize(ref payload, one);
            }
            else if (payload.Length > expected) Array.Resize(ref payload, expected);
            tex.LoadRawTextureData(payload);
            tex.Apply(false, true);
            return tex;
        }

        static int ExpectedSize(int w, int h, TextureFormat f, int mips)
        {
            int total = 0;
            for (int i = 0; i < mips; i++)
            {
                int mw = Math.Max(1, w >> i), mh = Math.Max(1, h >> i);
                if (f == TextureFormat.DXT1) total += ((mw + 3) / 4) * ((mh + 3) / 4) * 8;
                else if (f == TextureFormat.DXT5) total += ((mw + 3) / 4) * ((mh + 3) / 4) * 16;
                else total += mw * mh * 4;
            }
            return total;
        }

        public static byte[] Dxt3ToDxt5(byte[] src)
        {
            var dst = new byte[src.Length];
            Span<byte> alpha = stackalloc byte[16];
            for (int b = 0; b + 16 <= src.Length; b += 16)
            {
                byte min = 255, max = 0;
                for (int i = 0; i < 8; i++)
                {
                    int v = src[b + i];
                    byte lo = (byte)((v & 0x0F) * 17), hi = (byte)((v >> 4) * 17);
                    alpha[i * 2] = lo; alpha[i * 2 + 1] = hi;
                }
                for (int i = 0; i < 16; i++) { if (alpha[i] < min) min = alpha[i]; if (alpha[i] > max) max = alpha[i]; }
                ulong indices = 0;
                if (max == min)
                {
                    dst[b] = max; dst[b + 1] = min; // all index 0 -> a0
                }
                else
                {
                    // 8-alpha mode (a0 > a1): palette a0, a1, then 6 interpolants.
                    dst[b] = max; dst[b + 1] = min;
                    Span<int> pal = stackalloc int[8];
                    pal[0] = max; pal[1] = min;
                    for (int k = 1; k <= 6; k++) pal[k + 1] = ((7 - k) * max + k * min) / 7;
                    for (int i = 0; i < 16; i++)
                    {
                        int best = 0, bestErr = int.MaxValue;
                        for (int k = 0; k < 8; k++) { int e = Math.Abs(pal[k] - alpha[i]); if (e < bestErr) { bestErr = e; best = k; } }
                        indices |= (ulong)best << (3 * i);
                    }
                }
                for (int i = 0; i < 6; i++) dst[b + 2 + i] = (byte)(indices >> (8 * i));
                Buffer.BlockCopy(src, b + 8, dst, b + 8, 8);
            }
            return dst;
        }
    }
}

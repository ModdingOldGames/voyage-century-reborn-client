using System;
using System.IO;
using UnityEngine;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// The 0.70 pictures whose papers we cover, because they are letters or forms of the Nazi era with eagle stamps: the notice
    /// board of Seward (1603001), the sheets on a plank wall in the guild colonies, and a notice board (4002546, 4002547).
    /// When such a picture is loaded, from the install or from the HD folder, our own papers (StreamingAssets/OpenVCO/*.png,
    /// drawn by tools/BoardPapers/make_papers.py) are laid over them; everything else on it stays the original. No file of the
    /// player is changed, and there is no setting for it.
    /// </summary>
    public static class BoardPapers
    {
        static readonly (string Picture, string Papers)[] Covered =
        {
            ("/qingbfao8.bmp.tx", "board-papers.png"),
            ("/scene/701/000045.bmp.tx", "wall-papers.png"),
            ("/scene/702/000045.bmp.tx", "wall-papers.png"),
            ("/scene/703/000045.bmp.tx", "wall-papers.png"),
            ("/object/ztgao.tga.tx", "notice-papers.png"),
        };

        const string FlagIcon = "/prop/200213.tga.tx";

        /// <summary>The file with our papers for this picture, null for every other picture.</summary>
        public static string For(string txPath)
        {
            foreach (var c in Covered)
                if (txPath.Length >= c.Picture.Length - 1 && ("/" + txPath.Replace('\\', '/')).EndsWith(c.Picture, StringComparison.OrdinalIgnoreCase))
                    return c.Papers;
            return null;
        }

        /// <summary>The picture with our papers on it. The given texture is destroyed; when anything fails it is
        /// plain brown wood, never the original.</summary>
        public static Texture2D Cover(Texture2D original, string txPath, string file)
        {
            string name = Path.GetFileName(txPath);
            Texture2D result = null, papers = null;
            try
            {
                papers = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!papers.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "OpenVCO", file))))
                    throw new InvalidDataException(file);
                papers.wrapMode = TextureWrapMode.Clamp;
                int w = original.width, h = original.height;
                var under = Pixels(original, w, h);
                var over = Pixels(papers, w, h);
                for (int i = 0; i < under.Length; i++)
                {
                    int a = over[i].a;
                    under[i] = new Color32(Mix(under[i].r, over[i].r, a), Mix(under[i].g, over[i].g, a), Mix(under[i].b, over[i].b, a), 255);
                }
                result = New(w, h, name);
                result.SetPixels32(under);
                result.Apply(true, false);
                if (w % 4 == 0 && h % 4 == 0) result.Compress(true);
                result.Apply(false, true);
                Debug.Log($"[OpenVCO] {name}: our own papers cover the original ones ({w} x {h})");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OpenVCO] {name}: plain wood instead of the papers: {e.Message}");
                if (result != null) UnityEngine.Object.Destroy(result);
                result = New(4, 4, name);
                var wood = new Color32[16];
                for (int i = 0; i < wood.Length; i++) wood[i] = new Color32(92, 74, 56, 255);
                result.SetPixels32(wood);
                result.Apply(true, true);
            }
            if (papers != null) UnityEngine.Object.Destroy(papers);
            if (original != null) UnityEngine.Object.Destroy(original);
            return result;
        }

        /// <summary>
        /// Our own picture instead of the 0.70 icon 200213, a flag with the rising sun: a plain flag with an anchor
        /// (icon-200213.png, drawn by tools/BoardPapers/make_flag.py). RGBA rows from the bottom up; false for every
        /// other icon. When our file fails it is plain cloth, never the original.
        /// </summary>
        public static bool Icon(string txPath, out byte[] rgba, out int width, out int height)
        {
            rgba = null; width = height = 32;
            if (!txPath.Replace('\\', '/').EndsWith(FlagIcon, StringComparison.OrdinalIgnoreCase)) return false;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color32[] px = null;
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "OpenVCO", "icon-200213.png"))))
                    throw new InvalidDataException("icon-200213.png");
                px = tex.GetPixels32();
                width = tex.width; height = tex.height;
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] icon 200213: plain cloth instead of our flag: " + e.Message); }
            UnityEngine.Object.Destroy(tex);
            rgba = new byte[width * height * 4];
            for (int i = 0; i < width * height; i++)
            {
                var c = px != null ? px[i] : new Color32(226, 212, 178, 255);
                rgba[i * 4] = c.r; rgba[i * 4 + 1] = c.g; rgba[i * 4 + 2] = c.b; rgba[i * 4 + 3] = c.a;
            }
            return true;
        }

        static byte Mix(int under, int over, int a) => (byte)((under * (255 - a) + over * a + 127) / 255);

        static Texture2D New(int w, int h, string name) =>
            new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name + " (our papers)", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };

        /// <summary>The pixels at this size, through the GPU: the original is compressed and not readable.</summary>
        static Color32[] Pixels(Texture source, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }
    }
}

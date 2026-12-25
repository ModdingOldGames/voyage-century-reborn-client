using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.ItemModels;

namespace OpenVCO.ClientChecks
{
    /// <summary>"HD textures: No" (ItemModelLibrary.SmallTexture): how large a packed picture of ours is read then.</summary>
    static class TextureSizeChecks
    {
        public static void Run(Action<bool, string> check, string root)
        {
            const int small = 512, all = int.MaxValue; // ItemModelLibrary needs Unity
            string file = Path.Combine(root, "sizes.textures");
            var entries = new List<TexturePack.Entry>();
            foreach (int size in new[] { 2048, 1024, 512 })
            {
                int levels = 0, bytes = 0;
                for (int s = size; s > 0; s >>= 1) { levels++; bytes += TexturePack.LevelBytes(s, s); }
                entries.Add(new TexturePack.Entry { Name = size.ToString(), Width = size, Height = size, Levels = levels, Blocks = new byte[bytes] });
            }
            TexturePack.Write(file, entries);
            var pack = TexturePack.Open(file);
            foreach (var (size, low) in new[] { (2048, 1024), (1024, 512), (512, 512) })
            {
                check(pack.Read(size.ToString(), -1, all).Width == size, $"a packed picture of {size} is read whole with HD textures");
                var img = pack.Read(size.ToString(), -1, small);
                check(img.Width == low && img.Height == low, $"and at {low} without them");
            }
        }
    }
}

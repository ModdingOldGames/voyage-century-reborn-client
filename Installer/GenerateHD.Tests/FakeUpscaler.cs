using StbImageSharp;
using StbImageWriteSharp;

/// <summary>Stands in for realesrgan-ncnn-vulkan: same arguments, same kind of output, behaviour from FAKE_UPSCALER.</summary>
static class FakeUpscaler
{
    static int Main(string[] args)
    {
        string At(string key) => args[Array.IndexOf(args, key) + 1];
        string mode = Environment.GetEnvironmentVariable("FAKE_UPSCALER") ?? "ok";
        string[] files = Directory.GetFiles(At("-i"), "*.png");
        // "later-": the start check passes, the first real batch goes wrong.
        if (mode.StartsWith("later-")) mode = Path.GetFileName(files[0]) == "check.png" ? "ok" : mode["later-".Length..];
        Console.Error.WriteLine("[0 Fake card]  queueC=2[8]  queueG=0[16]  queueT=1[2]");
        if (mode == "hang") Thread.Sleep(60000);
        if (mode == "crash") { Console.Error.WriteLine("vkCreateDevice failed -3"); return 3; }
        if (mode == "slow")
            for (int i = 0; i < 12; i++) { Console.Error.WriteLine($"{i * 8}.00%"); Thread.Sleep(300); }
        if (mode == "nothing") return 0;
        foreach (string file in files)
        {
            ImageResult src;
            using (var s = File.OpenRead(file)) src = ImageResult.FromStream(s, StbImageSharp.ColorComponents.RedGreenBlue);
            int w = src.Width * 4, h = src.Height * 4;
            var big = new byte[w * h * 3];
            if (mode != "black")
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    Array.Copy(src.Data, 3 * (y / 4 * src.Width + x / 4), big, 3 * (y * w + x), 3);
            using var o = File.Create(Path.Combine(At("-o"), Path.GetFileName(file)));
            new ImageWriter().WritePng(big, w, h, StbImageWriteSharp.ColorComponents.RedGreenBlue, o);
        }
        return 0;
    }
}

using System.Diagnostics;
using System.Text;
using StbImageSharp;
using StbImageWriteSharp;

/// <summary>Runs the packaged Real-ESRGAN program. With some cards and drivers it hangs without a word or fails to start, so
/// every wait here ends: a tiny picture first (<see cref="Check"/>), then no batch may stay silent for long.</summary>
sealed class Upscaler(string program, Func<bool> proceed)
{
    /// <summary>The tiny picture needs a second or so once the driver has compiled the model; the rest is reserve for slow cards.</summary>
    public TimeSpan CheckLimit = TimeSpan.FromSeconds(45);
    /// <summary>Silence that counts as a hang. The program reports every tile (at most 200 x 200 pixels), so a slow card that
    /// still works is not cut off.</summary>
    public TimeSpan QuietLimit = TimeSpan.FromMinutes(2);
    public TimeSpan BatchLimit = TimeSpan.FromMinutes(12);

    const int Side = 64;

    /// <summary>Enlarges a small colour gradient and looks at the result. Throws if the card can't do it.</summary>
    public void Check(string folder)
    {
        string input = Directory.CreateDirectory(Path.Combine(folder, "check-in")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(folder, "check-out")).FullName;
        var pixels = new byte[Side * Side * 3];
        for (int i = 0; i < Side * Side; i++)
        {
            pixels[3 * i] = (byte)(40 + 2 * (i % Side));
            pixels[3 * i + 1] = (byte)(40 + 2 * (i / Side));
            pixels[3 * i + 2] = 120;
        }
        using (var s = File.Create(Path.Combine(input, "check.png")))
            new ImageWriter().WritePng(pixels, Side, Side, StbImageWriteSharp.ColorComponents.RedGreenBlue, s);
        Run(input, output, ["check.png"], CheckLimit, CheckLimit);
        using var result = File.OpenRead(Path.Combine(output, "check.png"));
        var image = ImageResult.FromStream(result, StbImageSharp.ColorComponents.RedGreenBlue);
        if (image.Width != 4 * Side || image.Height != 4 * Side) throw new IOException("GPU check: wrong picture size.");
        long off = 0;
        for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
        for (int c = 0; c < 3; c++)
            off += Math.Abs(image.Data[3 * (y * image.Width + x) + c] - pixels[3 * (y / 4 * Side + x / 4) + c]);
        // Some cards return black or noise without an error.
        if (off / image.Data.Length > 24) throw new IOException("GPU check: the picture came back wrong.");
    }

    public void Batch(string input, string output, IEnumerable<string> names) => Run(input, output, names, QuietLimit, BatchLimit);

    void Run(string input, string output, IEnumerable<string> names, TimeSpan quietLimit, TimeSpan limit)
    {
        var info = new ProcessStartInfo(program)
        {
            WorkingDirectory = Path.GetDirectoryName(program)!, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (string arg in new[] { "-i", input, "-o", output, "-n", "realesrgan-x4plus", "-s", "4", "-t", "0", "-f", "png", "-j", "1:1:1" })
            info.ArgumentList.Add(arg);
        using var p = new Process { StartInfo = info };
        var report = new StringBuilder();
        int lines = 0;
        void Line(object _, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            Interlocked.Increment(ref lines);
            // Percentages only show that it is alive. The device list comes first, the reason of a failure last.
            if (!e.Data.EndsWith('%')) lock (report) report.Append(e.Data.Trim()).Append(' ');
        }
        p.ErrorDataReceived += Line;
        p.OutputDataReceived += Line;
        if (!p.Start()) throw new IOException("Cannot start upscaler.");
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        string Report() { lock (report) { string s = report.ToString().Trim(); return s.Length <= 420 ? s : s[^420..]; } }

        // Neither clock runs while the job is paused.
        Stopwatch total = Stopwatch.StartNew(), quiet = Stopwatch.StartNew();
        int seen = 0;
        while (!p.WaitForExit(250))
        {
            total.Stop(); quiet.Stop();
            bool go = proceed();
            total.Start(); quiet.Start();
            int now = Volatile.Read(ref lines) + Directory.GetFiles(output).Length;
            if (now != seen) { seen = now; quiet.Restart(); }
            if (go && quiet.Elapsed <= quietLimit && total.Elapsed <= limit) continue;
            // A program stuck in the driver may not die at once. Don't wait for it forever.
            try { p.Kill(true); p.WaitForExit(10000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw new IOException(!go ? "GPU job cancelled." : $"GPU gave no result within {(quiet.Elapsed > quietLimit ? quietLimit : limit).TotalSeconds:0} s. {Report()}");
        }
        p.WaitForExit(); // the rest of the output
        if (p.ExitCode != 0 || !names.All(n => File.Exists(Path.Combine(output, n))))
            throw new IOException($"GPU exit {p.ExitCode}: {Report()}");
    }
}

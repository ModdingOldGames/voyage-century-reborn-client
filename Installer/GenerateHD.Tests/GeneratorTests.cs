using System.Diagnostics;
using Xunit;

/// <summary>The HD texture maker with a fake upscaler. No graphics card is used.</summary>
public sealed class GeneratorTests : IDisposable
{
    readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("reborn hd test ");

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("FAKE_UPSCALER", null);
        try { _temp.Delete(true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static readonly string Exe = OperatingSystem.IsWindows() ? ".exe" : "";
    static string Fake => Path.Combine(AppContext.BaseDirectory, "GenerateHD.Tests" + Exe);

    static Upscaler Make(string mode, Func<bool>? proceed = null)
    {
        Environment.SetEnvironmentVariable("FAKE_UPSCALER", mode);
        return new Upscaler(Fake, proceed ?? (() => true));
    }

    [Fact]
    public void A_working_card_passes_the_check() => Make("ok").Check(_temp.FullName);

    [Theory]
    [InlineData("crash", "vkCreateDevice failed -3")]
    [InlineData("nothing", "GPU exit 0")]
    [InlineData("black", "came back wrong")]
    public void The_check_finds_a_card_that_fails(string mode, string reason)
    {
        var e = Assert.Throws<IOException>(() => Make(mode).Check(_temp.FullName));
        Assert.Contains(reason, e.Message);
    }

    [Fact]
    public void A_hang_in_the_check_ends_after_its_limit()
    {
        var upscaler = Make("hang");
        upscaler.CheckLimit = TimeSpan.FromSeconds(2);
        var watch = Stopwatch.StartNew();
        var e = Assert.Throws<IOException>(() => upscaler.Check(_temp.FullName));
        Assert.Contains("no result within 2 s", e.Message);
        Assert.Contains("Fake card", e.Message); // the log keeps what the program said
        Assert.InRange(watch.Elapsed.TotalSeconds, 2, 15);
    }

    string BatchInput()
    {
        Directory.CreateDirectory(Path.Combine(_temp.FullName, "out"));
        string input = Directory.CreateDirectory(Path.Combine(_temp.FullName, "in")).FullName;
        Texture.Png(Path.Combine(input, "000.png"), new byte[4 * 32 * 32], 32, 32);
        return input;
    }

    [Fact]
    public void A_slow_card_that_reports_progress_is_not_cut_off()
    {
        var upscaler = Make("slow");
        upscaler.QuietLimit = TimeSpan.FromSeconds(2); // the fake works for 3.6 s and reports every 0.3 s
        string input = BatchInput();
        upscaler.Batch(input, Path.Combine(_temp.FullName, "out"), ["000.png"]);
        Assert.True(File.Exists(Path.Combine(_temp.FullName, "out", "000.png")));
    }

    [Fact]
    public void A_silent_batch_is_stopped_long_before_the_batch_limit()
    {
        var upscaler = Make("hang");
        upscaler.QuietLimit = TimeSpan.FromSeconds(2);
        string input = BatchInput();
        var watch = Stopwatch.StartNew();
        Assert.Throws<IOException>(() => upscaler.Batch(input, Path.Combine(_temp.FullName, "out"), ["000.png"]));
        Assert.InRange(watch.Elapsed.TotalSeconds, 2, 15);
    }

    [Fact]
    public void A_pause_does_not_count_as_silence()
    {
        bool paused = false;
        var upscaler = Make("slow", () => { if (!paused) { paused = true; Thread.Sleep(3000); } return true; });
        upscaler.QuietLimit = TimeSpan.FromSeconds(2);
        upscaler.Batch(BatchInput(), Path.Combine(_temp.FullName, "out"), ["000.png"]);
    }

    [Fact]
    public void Stop_ends_the_upscaler_at_once()
    {
        var watch = Stopwatch.StartNew();
        var e = Assert.Throws<IOException>(() => Make("hang", () => false).Check(_temp.FullName));
        Assert.Contains("cancelled", e.Message);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 15);
    }

    // ---- the whole program in a small installation ----

    string Job(string file) => Path.Combine(_temp.FullName, "GameData", "HD-job", file);
    string Dds => Path.Combine(_temp.FullName, "GameData", "HD", "resource", "textures", "scene", "wall.tga.dds");

    Process Generate(string mode, string more = "")
    {
        string tools = Path.Combine(_temp.FullName, "Tools"), upscale = Path.Combine(tools, "Upscale");
        Directory.CreateDirectory(upscale);
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory).Where(f => !f.EndsWith(".pdb")))
        {
            string name = Path.GetFileName(file);
            File.Copy(file, Path.Combine(tools, name));
            File.Copy(file, Path.Combine(upscale, name == "GenerateHD.Tests" + Exe ? "realesrgan-ncnn-vulkan" + Exe : name));
        }
        File.WriteAllText(Path.Combine(_temp.FullName, "installed.local"), "");
        string scene = Directory.CreateDirectory(Path.Combine(_temp.FullName, "GameData", "voyage", "resource", "textures", "scene")).FullName;
        using (var w = new BinaryWriter(File.Create(Path.Combine(scene, "wall.tga.tx"))))
        {
            foreach (int head in new[] { 0, 32, 32, 1, 21, 4 * 32 * 32 }) w.Write(head); // one level of A8R8G8B8
            for (int i = 0; i < 32 * 32; i++) w.Write(0xFF3060A0u);
        }
        var info = new ProcessStartInfo("dotnet", $"\"{Path.Combine(tools, "GenerateHD.dll")}\" --background --group ports {more}") { UseShellExecute = false, CreateNoWindow = true };
        info.Environment["FAKE_UPSCALER"] = mode;
        return Process.Start(info)!;
    }

    [Theory]
    [InlineData("ok", "Real-ESRGAN (GPU)", null)]
    [InlineData("crash", "Lanczos (CPU)", "vkCreateDevice failed -3")]
    [InlineData("later-crash", "Lanczos (CPU)", "vkCreateDevice failed -3")]
    public void Textures_are_made_with_and_without_a_working_card(string mode, string engine, string? logged)
    {
        using var p = Generate(mode);
        Assert.True(p.WaitForExit(60000));
        string log = File.ReadAllText(Job("generator.log"));
        Assert.Equal(0, p.ExitCode);
        Assert.Contains($"Finished - {engine}. 1 written, 0 failed.", File.ReadAllText(Job("status.txt")));
        Assert.True(File.Exists(Dds));
        if (logged == null) Assert.DoesNotContain("GPU unavailable", log); else Assert.Contains(logged, log);
    }

    [Fact]
    public void Stop_during_the_check_ends_the_job_without_switching_to_the_cpu()
    {
        using var p = Generate("hang");
        var watch = Stopwatch.StartNew();
        while (!(File.Exists(Job("status.txt")) && File.ReadAllText(Job("status.txt")).Contains("checking the graphics card")))
        {
            Assert.True(watch.Elapsed.TotalSeconds < 30);
            Thread.Sleep(100);
        }
        File.WriteAllText(Job("command"), "stop");
        Assert.True(p.WaitForExit(20000));
        Assert.Equal(2, p.ExitCode);
        Assert.StartsWith("Stopped - Real-ESRGAN (GPU). 0 written", File.ReadAllText(Job("status.txt")));
        Assert.False(File.Exists(Dds));
    }

    [Fact]
    public void The_cpu_option_skips_the_card()
    {
        using var p = Generate("hang", "--cpu");
        Assert.True(p.WaitForExit(30000));
        Assert.Equal(0, p.ExitCode);
        Assert.True(File.Exists(Dds));
    }
}

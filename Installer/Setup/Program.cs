using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

// Runs in the writable install directory. No original executable or DLL is needed.
string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
string server = Path.Combine(root, "Server");
string marker = Path.Combine(root, "installed.local");
string profile = Path.Combine(root, "openvco.json");
string game = Path.Combine(root, "GameData");
string generated = Path.Combine(server, "data", "game", "generated");
string logPath = Path.Combine(root, "import.log");
string stage = Path.Combine(root, ".import-" + Guid.NewGuid().ToString("N"));
string? Arg(string key) => Array.IndexOf(args, key) is int i && i >= 0 && i+1 < args.Length ? args[i+1] : null;
// Used by Installer/release.py: the updater's own rule against a finished package, for any platform on any computer
if (Arg("--check-package") is string package)
{
    var problems = InstallUpdate.Problems(Path.GetFullPath(package), Arg("--platform") ?? "win");
    foreach (string problem in problems) Console.WriteLine(problem);
    Console.WriteLine(problems.Count == 0 ? "The updater accepts every file of this package." : problems.Count + " problem(s)");
    return problems.Count == 0 ? 0 : 1;
}
string Ask(string name, string question)
{
    if (Arg(name) is string s) return s;
    Console.Write(question + " ");
    return (Console.ReadLine() ?? throw new IOException("Missing " + name)).Trim().Trim('"');
}
void Log(string message)
{
    Console.WriteLine(message);
    File.AppendAllText(logPath, message + Environment.NewLine);
}
static void Check(bool ok, string error)
{
    if (!ok) throw new InvalidDataException(error);
}
void CheckInput(string path)
{
    Check(Directory.Exists(path), "Input directory missing: " + path);
    static bool Within(string a, string b) => Path.GetRelativePath(a,b).Split(Path.DirectorySeparatorChar)[0] != ".."
        && !Path.IsPathRooted(Path.GetRelativePath(a,b));
    Check(!Within(root,path) && !Within(path,root), "Keep source folders and installation separate.");
}
static void CopyData(string source, string destination, params string[] types)
{
    var extensions = types.ToHashSet(StringComparer.OrdinalIgnoreCase);
    var opts = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
    foreach (string file in Directory.EnumerateFiles(source,"*",opts))
    {
        if (!extensions.Contains(Path.GetExtension(file))) continue;
        var target = Path.Combine(destination,Path.GetRelativePath(source,file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file,target);
    }
}
string tool = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "OpenVCO.ContentGen.exe" : "OpenVCO.ContentGen");
async Task Generate(string voyage, string tables)
{
    var info = new ProcessStartInfo(tool) { WorkingDirectory=server, UseShellExecute=false, CreateNoWindow=true,
        RedirectStandardOutput=true, RedirectStandardError=true };
    foreach (string arg in new[]{"generate","--client",voyage,"--repo",server,"--out",tables,"--version","0.70"}) info.ArgumentList.Add(arg);
    using var process = Process.Start(info) ?? throw new IOException("Cannot run content generator.");
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    Log(await output);
    if (process.ExitCode != 0) throw new InvalidDataException("World generation failed. " + await errors);
    var counts = JsonNode.Parse(File.ReadAllText(Path.Combine(tables,"summary.json")))!["Counts"]!;
    foreach(string field in new[]{"Scenes","Quests","Npcs","MonsterSpawns","Recipes","Shipyards"})
        Check(counts[field]?.GetValue<int>() > 0, "No " + field + " were generated. Check your 0.70 data.");
}
try
{
    Check(File.Exists(tool) && File.Exists(Path.Combine(server,"config","emulator.json")), "Incomplete setup package.");
    if (args.Contains("--update"))
    {
        string dest = Path.GetFullPath(Arg("--update") ?? throw new IOException("Missing existing installation path."));
        CheckInput(dest);
        if (!File.Exists(Path.Combine(dest,"installed.local"))) throw new IOException("Missing Reborn installation.");
        logPath = Path.Combine(dest,"update.log");
        await InstallUpdate.Run(dest,root,Generate,Log);
        return 0;
    }
    var source = Path.GetFullPath(Ask("--source","Path to your Voyage Century Online 0.70 voyage folder:"));
    if (Directory.Exists(Path.Combine(source,"voyage","resource"))) source = Path.Combine(source,"voyage");
    var hd = Ask("--hd","Path to unpacked OpenVCO-HD (Enter to skip):");
    if (hd == "-") hd = "";
    CheckInput(source);
    foreach (string dir in new[]{"ini","UI","MODELS","TEXTURES","animation_new","sound"})
        Check(Directory.Exists(Path.Combine(source,"resource",dir)), "Incomplete 0.70 installation. Missing resource/" + dir);
    if (hd.Length > 0)
    {
        hd = Path.GetFullPath(hd);
        CheckInput(hd);
        Check(File.Exists(Path.Combine(hd,"hd-manifest.tsv")) && Directory.Exists(Path.Combine(hd,"resource","TEXTURES")),
            "Select the unpacked HD folder containing hd-manifest.tsv and resource/TEXTURES.");
    }
    Check(!File.Exists(marker) && !File.Exists(profile) && !Directory.Exists(game) && !Directory.Exists(generated),
        "Choose a fresh install directory. Existing data and saves are never replaced.");
    if (args.Contains("--check")) return 0;
    string data = Path.Combine(stage,"GameData");
    string voyage = Path.Combine(data,"voyage");
    string tables = Path.Combine(stage,"generated");
    Directory.CreateDirectory(voyage);
    Log("Copying 0.70 game resources...");
    CopyData(Path.Combine(source,"resource"),Path.Combine(voyage,"resource"),
        ".tx",".gm",".ini",".col",".dat",".bon",".wav",".ani",".tsx",".path",".an",".xml",".drm",".grs",
        ".ogg",".tga",".idres",".txt",".ifl",".ow",".bmp",".scc",".pathx",".xsd",".mp3",".zap");
    foreach (var name in new[]{"Core.INI","system_set.ini","WebLink.ini"})
        if (File.Exists(Path.Combine(source,name))) File.Copy(Path.Combine(source,name),Path.Combine(voyage,name));
    string shaders = Path.Combine(source,"DLL","Techniques");
    if (Directory.Exists(shaders)) CopyData(shaders,Path.Combine(voyage,"DLL","Techniques"),".sha");
    Log("Building the server world. This can take several minutes...");
    await Generate(voyage,tables);
    if (hd.Length > 0)
    {
        Log("Importing HD textures...");
        string target = Path.Combine(data,"HD");
        CopyData(Path.Combine(hd,"resource"),Path.Combine(target,"resource"),".dds",".png");
        File.Copy(Path.Combine(hd,"hd-manifest.tsv"),Path.Combine(target,"hd-manifest.tsv"));
        Check(Directory.EnumerateFiles(Path.Combine(target,"resource","TEXTURES"),"*",SearchOption.AllDirectories).Any(),
            "No HD textures were imported.");
    }
    var configPath = Path.Combine(server,"config","emulator.json");
    var config = JsonNode.Parse(File.ReadAllText(configPath))!;
    string path = Path.Combine(game,"voyage");
    config["ClientPath"] = path;
    config["BindAddress"] = "127.0.0.1";
    config["PublicAddress"] = "127.0.0.1";
    var pretty = new JsonSerializerOptions { WriteIndented=true };
    var settings = new { ClientPath=path, ConfigVersion=1, HdTextures=hd.Length>0, HdTexturePath=hd.Length>0 ? Path.Combine(game,"HD") : "",
        OfflineMode=true, AutoStartLocalServer=true, Population=200, FullBots=20, BotCount=3, ListPort=3000, GamePort=3001 };
    File.WriteAllText(Path.Combine(stage,"settings"),JsonSerializer.Serialize(settings,pretty));
    File.WriteAllText(Path.Combine(stage,"config"),config.ToJsonString(pretty));
    Directory.Move(data,game);
    Directory.Move(tables,generated);
    File.Move(Path.Combine(stage,"config"),configPath,true);
    File.Move(Path.Combine(stage,"settings"),profile);
    File.WriteAllText(marker,"0.70\n");
    Log("Ready. Start OpenVCO2007 and log in to start the local server.");
    return 0;
}
catch (Exception error)
{
    Log("Installation failed. " + error.Message);
    return 1;
}
finally
{
    if (Directory.Exists(stage)) Directory.Delete(stage,true);
}

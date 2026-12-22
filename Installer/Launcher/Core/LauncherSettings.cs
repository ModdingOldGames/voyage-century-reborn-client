using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reborn.Launcher.Core;

/// <summary>launcher.json in the installation folder. Kept by updates.</summary>
public sealed class LauncherSettings
{
    /// <summary>Check GitHub for a new release when the launcher starts (the launcher's only network access).</summary>
    public bool CheckForUpdates { get; set; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter<UpdateChannel>))]
    public UpdateChannel Channel { get; set; } = UpdateChannel.Stable;
    /// <summary>The player's own Voyage Century Online 0.70 folder (for the launcher art; setup records it).</summary>
    public string OriginalClientPath { get; set; } = "";

    public const string FileName = "launcher.json";
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static LauncherSettings Load(string root)
    {
        try
        {
            string path = Path.Combine(root, FileName);
            if (File.Exists(path)) return JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save(string root)
    {
        string path = Path.Combine(root, FileName);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(path + ".tmp", path, true);
    }
}

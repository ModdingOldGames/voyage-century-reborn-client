using System.Globalization;
using System.Text;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

/// <summary>
/// The handbook's Items section and the capture manifest for its pictures. Every named article of the server's item
/// catalogue gets a row; Wiki/capture-items.ps1 runs the release player's item capture (OpenVCO.Game.ItemCapture) on the
/// manifest and Wiki/capture/package.py writes images.js, which wiki.js reads to show the bag cell and the worn look of
/// each row. Without a capture the section shows the table alone.
/// </summary>
public static class HandbookItems
{
    public static readonly string[] Fields = ["Icon", "Item", "Type", "Level", "Worn on", "For", "Worn", "ID"];

    /// <summary>Picture columns: "bag" (the inventory cell) and "wear" (the player model wearing it), keyed by the ID column.</summary>
    public static readonly Dictionary<string, string> Media = new() { ["Icon"] = "bag", ["Worn"] = "wear" };

    static readonly Dictionary<string, string> Slots = new()
    {
        ["BodyType"] = "Body", ["Hat"] = "Head", ["RightHand"] = "Right hand", ["LeftHand"] = "Left hand",
        ["Badge"] = "Amulet", ["Necklace"] = "Necklace", ["Ring"] = "Ring",
    };

    /// <summary>The appearance properties the server shows the model with (Data/WornLook.cs); the rest of a look is the
    /// character's own.</summary>
    static readonly HashSet<string> Drawn = ["BodyType", "Hat", "LeftHand", "RightHand"];

    /// <summary>Named articles, less the cash-shop / timed articles the server keeps out of the game
    /// (data/game/no-cash-shop.json, read directly so the export also runs against a server without that list).</summary>
    public static IEnumerable<string> Keys(EmulatorSettings settings, Func<string, string> name)
    {
        var blocked = Blocked(settings);
        return ItemCatalog.Names.Where(key => !blocked.Contains(key) && name(key) is { Length: > 0 } text && text != key)
            .OrderBy(key => ItemCatalog.Text(key, "GoodsType"), StringComparer.Ordinal).ThenBy(name, StringComparer.Ordinal).ThenBy(k => k, StringComparer.Ordinal);
    }

    static HashSet<string> Blocked(EmulatorSettings settings)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        string path = settings.Resolve("data\\game\\no-cash-shop.json");
        if (!File.Exists(path)) return keys;
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path), new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (document.RootElement.TryGetProperty("Items", out var items) && items.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var item in items.EnumerateArray())
                if (item.TryGetProperty("Key", out var key) && key.GetString() is { Length: > 0 } k) keys.Add(k);
        return keys;
    }

    public static object[] Row(string key, Func<string, string> name)
    {
        string prop = ItemCatalog.Text(key, "WearProp");
        int? sex = ItemCatalog.NeedSex(key);
        return ["", name(key), ItemCatalog.Text(key, "GoodsType"), ItemCatalog.Number(key, "Level"),
            Slots.TryGetValue(prop, out string? slot) ? slot : "", sex == ItemSex.Male ? "Men" : sex == ItemSex.Female ? "Women" : "", "", key];
    }

    /// <summary>
    /// One line per item: key, the property bag the server sends for it in a bag cell (ClientSession.ItemProperties of a new
    /// copy: icon, amount, full durability), and its looks on the player model ("sex:role:slot:Prop=v,...", '|' between
    /// looks). Integers only, plus the name.
    /// </summary>
    public static void WriteManifest(string path, GameData data, IEnumerable<string> keys)
    {
        var male = Base(data, 0);
        var female = Base(data, 1);
        var text = new StringBuilder("key\tbag\twear\n");
        foreach (string key in keys)
        {
            var bag = ClientSession.ItemProperties(new ItemStack { Name = key, Photo = data.PhotoOf(key), Amount = 1 }, 1);
            var cells = new List<string> { "Name=" + Clean(key) };
            foreach ((string name, object value) in bag)
                if (name != "Name" && Integer(value) is long n) cells.Add(name + "=" + n.ToString(CultureInfo.InvariantCulture));
            var looks = new List<string>();
            foreach ((string sex, Dictionary<string, int> look) in Looks(key, male, female))
                looks.Add(sex + ":" + look["Role"] + ":" + ItemCatalog.Text(key, "WearProp") + ":" +
                    string.Join(",", look.Where(p => p.Key != "Role").Select(p => p.Key + "=" + p.Value.ToString(CultureInfo.InvariantCulture))));
            text.Append(key).Append('\t').Append(string.Join(";", cells)).Append('\t').Append(string.Join("|", looks)).Append('\n');
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    static string Clean(string s) => s.Replace("\t", " ").Replace(";", " ").Replace("\n", " ");

    static long? Integer(object value) => value switch
    {
        int i => i, long l => l, short s => s, byte b => b, uint u => u,
        float f when f == Math.Floor(f) && Math.Abs(f) < int.MaxValue => (long)f,
        double d when d == Math.Floor(d) && Math.Abs(d) < int.MaxValue => (long)d,
        _ => null,
    };

    /// <summary>
    /// A new character of the first role group (data/game/creation.json): that sex's role, first face and first body, hair 1,
    /// nothing worn. The handbook pictures use one plain character per sex.
    /// </summary>
    static Dictionary<string, int> Base(GameData data, int sex)
    {
        int First(List<CreationChoice> list, int fallback) => list.FirstOrDefault(c => c.Sex == sex)?.Id ?? fallback;
        return new Dictionary<string, int>
        {
            ["Role"] = First(data.Creation.Roles, sex == 0 ? 3001001 : 3001002),
            ["Face"] = First(data.Creation.Faces, 0), ["BodyType"] = First(data.Creation.Bodies, 0),
            ["Hair"] = 1, ["HairColor"] = 1, ["TexColor"] = 0, ["Hat"] = 0, ["CapColor"] = 0,
            ["LeftHand"] = 0, ["RightHand"] = 0, ["ArmToxicLevel"] = 0, ["ActionSet"] = 0,
        };
    }

    /// <summary>
    /// The looks to picture: the sex the article is cut for (NeedSex); an article for both sexes with a separate female
    /// model (WearModelF) on both; one model for both on the man (a held item or tool looks the same in either hand).
    /// The worn properties follow WornLook.Of, the stance follows ClientSession.CurrentActionSet / FightingSkill.
    /// </summary>
    static IEnumerable<(string Sex, Dictionary<string, int> Look)> Looks(string key, Dictionary<string, int> male, Dictionary<string, int> female)
    {
        string prop = ItemCatalog.Text(key, "WearProp");
        if (!Drawn.Contains(prop)) yield break;
        int m = ItemCatalog.Number(key, "WearModel"), f = ItemCatalog.Number(key, "WearModelF");
        int? need = ItemCatalog.NeedSex(key);
        var sexes = need == ItemSex.Male ? new[] { "m" } : need == ItemSex.Female ? new[] { "f" } : f != 0 && f != m ? new[] { "m", "f" } : new[] { "m" };
        foreach (string sex in sexes)
        {
            int model = sex == "f" ? (f != 0 ? f : m) : (m != 0 ? m : f);
            if (model == 0) continue;
            var look = new Dictionary<string, int>(sex == "f" ? female : male);
            int color = ItemCatalog.Number(key, "WearColor");
            switch (prop)
            {
                case "BodyType": look["BodyType"] = model; look["TexColor"] = color; break;
                case "Hat": look["Hat"] = model; look["CapColor"] = color; break;
                case "LeftHand": look["LeftHand"] = model; break;
                case "RightHand": look["RightHand"] = model; break;
            }
            look["ActionSet"] = Stance(key);
            yield return (sex, look);
        }
    }

    /// <summary>ClientSession.CurrentActionSet for a character wearing only this article: a gathering tool 1 (felling axe)
    /// or 3, a fishing net none; else by the weapon kind: axe 1, falchion 2, sword 4, gun 5 (long gun 6).</summary>
    static int Stance(string key)
    {
        if (ClientSession.GatheringTool(key))
            return ClientSession.FishingNet(key) ? 0 : ItemCatalog.Text(key, "GatherSkill") == "SKILL_LUMBER" ? 1 : 3;
        return ItemCatalog.Number(key, "Kind") switch
        {
            5 => 4,
            6 => 2,
            7 => 1,
            8 => ClientSession.LongGunModels.Contains(ItemCatalog.Number(key, "WearModel")) ? 6 : 5,
            _ => 0,
        };
    }
}

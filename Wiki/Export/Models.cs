using System.Globalization;
using System.Text;
using VoyageCentury.Core.Data;

/// <summary>
/// Ship and creature pictures of the handbook: one capture-manifest line per picture (key, then the model column the
/// release player's item capture reads: "ship" / "seaship" / "actor", the model and the properties the server sends
/// for it, see ClientSession.Fleet / SeaCombat). A table row's picture is images.js[pic + key]: "ship/" + the ship type's
/// name, "sea/" + the roster entry's key, "monster/" + model.
/// </summary>
public static class HandbookModels
{
    public static string ShipKey(ShipDefinition ship) => ship.Name;
    public static string SeaKey(SeaNpcDefinition ship) => ship.Model.ToString(CultureInfo.InvariantCulture) + "-" + ship.SailCloth.ToString(CultureInfo.InvariantCulture);
    public static string MonsterKey(int model) => model.ToString(CultureInfo.InvariantCulture);

    /// <summary>A player's ship of this type as the fleet window and the sea show it: its tier's hull texture, no dye,
    /// the plain sail cloth, sails whole.</summary>
    static Dictionary<string, int> Ship(ShipDefinition type, FleetRules rules) => new()
    {
        ["Model"] = type.Model, ["ShipModel"] = type.Model, ["S/Level"] = type.Tier, ["S/Color"] = 0,
        ["S/MastFront"] = type.MastFront, ["S/MastMiddle"] = type.MastMiddle, ["S/MastBack"] = type.MastBack,
        ["S/SailTex"] = rules.PlainSailCloth, ["S/Flag"] = 0, ["RatioSailHP"] = 100, ["HaveConsTask"] = 0,
    };

    /// <summary>An NPC ship as ClientSession.SeaCombat sends it.</summary>
    static Dictionary<string, int> Sea(SeaNpcDefinition ship) => new()
    {
        ["Model"] = ship.Model, ["ShipModel"] = ship.Model, ["S/Level"] = 0, ["S/SailTex"] = ship.SailCloth, ["S/Flag"] = 0,
        ["S/MastFront"] = 2211101, ["S/MastMiddle"] = 2211401, ["S/MastBack"] = 2211101, ["RatioSailHP"] = 100, ["HaveConsTask"] = 0,
    };

    public static IEnumerable<string> Lines(IEnumerable<ShipDefinition> ships, FleetRules rules, IEnumerable<(string Key, SeaNpcDefinition Ship)> sea, IEnumerable<int> monsters)
    {
        static string Line(string key, string kind, int model, Dictionary<string, int>? props) =>
            key + "\t\t\t" + kind + ":" + model.ToString(CultureInfo.InvariantCulture) + ":" +
            (props == null ? "" : string.Join(",", props.Select(p => p.Key + "=" + p.Value.ToString(CultureInfo.InvariantCulture))));
        foreach (var ship in ships) yield return Line("ship/" + ShipKey(ship), "ship", ship.Model, Ship(ship, rules));
        foreach (var (key, ship) in sea) yield return Line("sea/" + key, "seaship", ship.Model, Sea(ship));
        foreach (int model in monsters.Distinct().Where(m => m > 0)) yield return Line("monster/" + MonsterKey(model), "actor", model, null);
    }

    public static void Append(string manifest, IEnumerable<string> lines)
        => File.AppendAllText(manifest, string.Join("", lines.Select(l => l + "\n")), new UTF8Encoding(false));
}

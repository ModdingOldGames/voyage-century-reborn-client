using System.Globalization;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;

/// <summary>
/// "Trade Goods" and "Gathering": the server's market and gathering data as the in-game Codex reads it (GameplayData: the
/// ports' trader stock and local prices, the market rules, the gathering places). A good's best markets are the ports that pay
/// most for it by the server's own rule (ClientSession.MarketSellPrice: base price plus the premium of the distance from the
/// nearest producer), before market saturation, fashion, amity, eloquence and tax.
/// </summary>
public static class HandbookTrade
{
    public const int BestMarkets = 4;

    static string N(long v) => v.ToString("#,0", CultureInfo.InvariantCulture);

    public static IEnumerable<object[]> Goods(EmulatorSettings settings, GameData data, Func<string, string> name, Func<string, bool> itemPage, Func<string, string?> portPage)
    {
        GameplayData gameplay = GameplayData.For(settings);
        MarketRules rules = gameplay.Market;
        object Port(MarketPort p, string text) => portPage(p.Place) is { } h ? new Cell(text, h) : text;
        var goods = data.Items.Goods.Keys.Where(k => ItemCatalog.Number(k, "ItemType") == VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods && gameplay.ProducersOf(k).Count > 0);
        foreach (string key in goods.OrderBy(k => ItemCatalog.Number(k, "Level", 1)).ThenBy(name, StringComparer.Ordinal))
        {
            int basePrice = data.PriceOf(key);
            var producers = gameplay.ProducersOf(key).OrderBy(p => p.Place, StringComparer.Ordinal).ToList();
            var markets = gameplay.Ports.Where(p => !p.Produces.ContainsKey(key))
                .Select(p => (Port: p, Price: (long)basePrice * (100 + rules.PremiumPercent(gameplay.DistanceFromProducer(key, p))) / 100))
                .OrderByDescending(m => m.Price).ThenBy(m => m.Port.Place, StringComparer.Ordinal).ToList();
            // most ports pay the capped premium; the ports close to a producer pay less and are named
            long top = markets.Count > 0 ? markets[0].Price : 0;
            var topPorts = markets.Where(m => m.Price == top).ToList();
            var less = markets.Where(m => m.Price < top).OrderBy(m => m.Price).ToList();
            string bestText = topPorts.Count <= BestMarkets
                ? string.Join(", ", topPorts.Select(m => $"{m.Port.Place} ({N(m.Price)})"))
                : $"{N(top)} at {topPorts.Count} ports";
            if (less.Count > 0)
                bestText += "; less near the producers: " + string.Join(", ", less.Take(BestMarkets).Select(m => $"{m.Port.Place} ({N(m.Price)})"))
                    + (less.Count > BestMarkets ? $" and {less.Count - BestMarkets} more" : "");
            yield return
            [
                itemPage(key) ? new Cell(name(key), "#item/" + Uri.EscapeDataString(key)) : name(key),
                ItemCatalog.Number(key, "Level", 1),
                basePrice,
                string.Join(", ", producers.Select(p => $"{p.Place} ({N(p.Produces.TryGetValue(key, out int price) && price > 0 ? price : basePrice)})")),
                N(producers.Count == 0 ? 0 : (long)producers.Min(p => p.Produces.GetValueOrDefault(key) is > 0 and var x ? x : basePrice) * rules.SellBackPercent / 100),
                bestText,
                key,
            ];
        }
    }

    public static readonly string[] GoodsFields = ["Good", "Level", "Base price", "Produced at (buy price)", "Sold where produced", "Sell price elsewhere", "ID"];

    static readonly Dictionary<string, string> Skills = new()
    {
        ["SKILL_MINING"] = "Mining", ["SKILL_LUMBER"] = "Lumbering", ["SKILL_HALIEUTICS"] = "Fishing",
    };

    public static readonly string[] GatheringFields = ["Skill", "Place", "Spots", "Materials (material level)", "Tool"];

    /// <summary>Mining, lumbering and fishing places by scene (the farmland's wild plants are the "Wild Plants" table).</summary>
    public static IEnumerable<object[]> Gathering(EmulatorSettings settings, Func<string, string> name, Func<string, bool> itemPage, Func<int, string> scene, Func<int, string?> placePage)
    {
        GameplayData gameplay = GameplayData.For(settings);
        int per = Math.Max(1, gameplay.Gathering.LevelsPerMaterialLevel);
        object Item(string k) => itemPage(k) ? new Cell(name(k), "#item/" + Uri.EscapeDataString(k)) : name(k);
        foreach (var group in gameplay.GatherPlaces().Where(n => Skills.ContainsKey(n.Skill)).GroupBy(n => (n.Skill, n.Scene))
                     .OrderBy(g => g.Key.Skill).ThenBy(g => g.Key.Scene))
        {
            var yields = group.SelectMany(n => n.Gives).GroupBy(y => y.Item).Select(g => (Item: g.Key, Level: g.Min(y => y.Level)))
                .OrderBy(y => y.Level).ThenBy(y => name(y.Item), StringComparer.Ordinal).ToList();
            var tools = group.SelectMany(n => n.Tools).Distinct().Where(t => ItemCatalog.Find(t) != null).Select(name).Where(t => t.Length > 0).Distinct().ToList();
            yield return
            [
                Skills[group.Key.Skill],
                placePage(group.Key.Scene) is { } h ? new Cell(scene(group.Key.Scene), h) : scene(group.Key.Scene),
                group.Count(),
                string.Join(", ", yields.Select(y => $"{name(y.Item)} ({y.Level}, skill {1 + (y.Level - 1) * per})")),
                tools.Count == 0 ? "-" : string.Join(" or ", tools),
            ];
        }
    }
}

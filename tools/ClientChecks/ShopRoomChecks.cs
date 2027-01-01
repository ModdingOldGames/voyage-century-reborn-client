using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>A new captain at the shop and the bank (Codex, round 8): the promised shelf, prices beside the character sheet, a click that
    /// stores, and names without the 0.70 colour code.</summary>
    static class ShopRoomChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            var shelves = new List<int> { 15, 23, 17 };
            check(ShopRoom.Shelf(shelves, 17, v => true) == 2, "shop: \"Buy potions\" opens the shelf of the potions, not the empty vessels");
            check(ShopRoom.Shelf(shelves, 17, v => v != 17) == 0, "shop: a promised shelf without goods gives way to the first with goods");
            check(ShopRoom.Shelf(shelves, 15, v => v == 17) == 2, "shop: provisions are found behind two empty shelves");
            check(ShopRoom.Shelf(shelves, 0, v => false) == 0, "shop: empty shelves open the first");

            check(ShopRoom.Left(180, 520, 639, 384, 1) == 119, "shop: at 1024 the prices stand beside the character sheet");
            check(ShopRoom.Left(180, 520, 895, 384, 1) == 180, "shop: at 1280 the shop stays where it was");
            check(ShopRoom.Left(180, 520, 400, 384, 1) == 1, "shop: it does not leave the screen");
            check(ShopRoom.Left(500, 520, 100, 384, 1) == 500, "shop: a sheet on its left leaves it alone");

            string bag = Body(File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "InventoryPanel.cs")), "bool ClickActs(ItemSlot cell)");
            check(Regex.IsMatch(bag, "WarehousePanel>\\(\\)\\.IsOpen\\) \\{ Client\\?\\.ClickItem\\("), "bank: a click in the bag stores the article, as the banker says");
            check(File.ReadAllText(Path.Combine(runtime, "UI", "Panels", "WarehousePanel.cs")).Contains("cell.ClickFirst = c =>"), "bank: a click in the box takes the article out");

            // sections of numtostring.ini whose texts begin with a colour code: only ItemTips, which reads the code, may use them raw
            var coded = new Regex("GetSection\\(\"(NeedWork|QualityLevel|SkillState|ArmType|PostSell|Hole_\\d)\"\\)");
            var raw = Directory.GetFiles(runtime, "*.cs", SearchOption.AllDirectories).Where(f => coded.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
            check(raw.Count == 0, "no text shows a 0.70 colour code" + (raw.Count > 0 ? ": " + string.Join(", ", raw) : ""));
        }

        static string Body(string code, string head)
        {
            int at = code.IndexOf(head, StringComparison.Ordinal);
            return at < 0 ? "" : code.Substring(at, code.IndexOf("\n        }", at, StringComparison.Ordinal) - at);
        }
    }
}

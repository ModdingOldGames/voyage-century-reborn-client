using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Core;
using OpenVCO.Formats.Ini;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// Text lookups for the UI: the install's text tables (control captions, IDName item/NPC/place names), the English data
    /// INIs (city.ini, task.ini ... whose English build lost its spaces: "TaskofGuildCommercialization"), item tooltips and
    /// typed reads of server property dictionaries.
    /// </summary>
    public static class UiText
    {
        static readonly Dictionary<string, IniFile> Inis = new Dictionary<string, IniFile>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Small = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "of", "the", "and", "to", "in", "on", "a", "for", "with", "at", "by" };

        static Dictionary<string, string> _serverArticles;

        /// <summary>Names of the server's own articles (quest items, Reborn gear: OVR/OVS/OVQ keys) that the install's namelist
        /// lacks: StreamingAssets/OpenVCO/server-articles.json, copied by the server repo's tools/sync-unity.sh.</summary>
        static Dictionary<string, string> ServerArticles
        {
            get
            {
                if (_serverArticles != null) return _serverArticles;
                _serverArticles = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    string path = System.IO.Path.Combine(Application.streamingAssetsPath, "OpenVCO", "server-articles.json");
                    if (System.IO.File.Exists(path)) _serverArticles = OpenVCO.Formats.I18n.FlatJson.Parse(System.IO.File.ReadAllText(path));
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UiText] server-articles.json: " + e.Message); }
                return _serverArticles;
            }
        }

        /// <summary>Text for a key of the install's tables (IDName..., CtrlT..., Other_...), the server's own article names, or
        /// the argument itself.</summary>
        public static string Get(string keyOrText)
        {
            if (string.IsNullOrEmpty(keyOrText)) return "";
            if (keyOrText == "Seawhistle001") return "7-Sea Shark Whistle";
            if (keyOrText == "Seawhistle002") return "Lively Dolphin Whistle";
            if (keyOrText == "PetRosterSlot") return "Pet roster expansion (+1)";
            if (ServerArticles.TryGetValue(keyOrText, out string article)) return Loc.Tr(article);
            // a good whose English name also means something else: "Date" is the day of a letter, Linen and Ivory are people
            if (Loc.Goods(keyOrText + ".name") is string good) return good;
            try { return VcoUi.Library.Text.Resolve(keyOrText); }
            catch (Exception) { return keyOrText; }
        }

        /// <summary>A MIRes material token: the server sends the display name with 0x03 for its spaces ("\u0003Cold\u0003Iron",
        /// formatstring.ini compose_condition1 shows it verbatim); an older server sent the item key.</summary>
        public static string Material(string token)
        {
            if (string.IsNullOrEmpty(token)) return "";
            if (token.IndexOf('\u0003') >= 0) return Loc.Tr(token.Replace('\u0003', ' ').Trim());
            return Loc.Tr(Get(token));
        }

        /// <summary>A line under a recipe's materials ("" for most): sage grows in one suburb only.</summary>
        public static string MaterialNote(string token)
        {
            string name = Material(token), sage = Get("IDName00000255");
            return name == sage || name == "Sage (Affine Cudweed)" || Loc.Tr(name) == sage ? Loc.Tr("Sage grows wild in the suburb of Beirut.") : "";
        }

        /// <summary>Puts back the spaces the English data INIs lost at word boundaries visible in the casing.</summary>
        public static string Spaced(string s) => Spaced(s, true);

        /// <param name="smallWords">also split a trailing "of"/"the"/"on"... before a capital (off for <see cref="Readable"/>,
        /// whose word segmentation handles them without cutting "Navigation Skill" into "Navigati on").</param>
        static string Spaced(string s, bool smallWords)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf(' ') >= 0) return s ?? "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (i > 0)
                {
                    char p = s[i - 1];
                    bool boundary = (char.IsUpper(c) && char.IsLower(p)) || (char.IsDigit(c) && char.IsLetter(p)) || (char.IsLetter(c) && char.IsDigit(p))
                                    || (p == ',' || p == '.' || p == ';' || p == ':' || p == '!' || p == '?') && char.IsLetterOrDigit(c);
                    if (boundary) sb.Append(' ');
                }
                sb.Append(c);
            }
            // "TaskofGuild" -> "Task of Guild": split a lower-case run that ends with a known small word before a capital
            string text = sb.ToString();
            if (!smallWords) return text;
            var words = text.Split(' ');
            for (int w = 0; w < words.Length; w++)
            {
                string word = words[w];
                foreach (string small in Small)
                {
                    if (word.Length > small.Length + 2 && word.EndsWith(small, StringComparison.Ordinal) && w + 1 < words.Length
                        && words[w + 1].Length > 0 && char.IsUpper(words[w + 1][0]))
                    {
                        words[w] = word.Substring(0, word.Length - small.Length) + " " + small;
                        break;
                    }
                }
            }
            return string.Join(" ", words);
        }

        /// <summary>Value of a key in an ini/window data file (global section unless a section is named), spaces restored.</summary>
        public static string Ini(string file, string key, string section = null)
        {
            var ini = IniOf(file);
            if (ini == null) return null;
            string v = section != null ? ini.Get(section, key) : ini.Global.Get(key);
            if (v == null)
            {
                foreach (var s in ini.Sections)
                {
                    v = s.Get(key);
                    if (v != null) break;
                }
            }
            return v == null ? null : OpenVCO.Formats.I18n.TextFixes.Apply(Readable(v.Replace('\u0003', ' ').Trim()));
        }

        /// <summary>English data text with its lost spaces restored: case/digit boundaries (<see cref="Spaced"/>), then the
        /// lower-case runs split into words (<see cref="TextSegmenter"/>; "Inthe17Century" -> "In the 17 Century").</summary>
        public static string Readable(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            // 0x03 is the English build's own word separator ("1.\u0003Getting\u0003Started")
            s = s.Replace('\u0003', ' ');
            s = OpenVCO.Formats.I18n.HoverText.Clean(s);
            var sb = new StringBuilder(s.Length + 16);
            foreach (string line in s.Replace("\\n", "\n").Split('\n'))
            {
                if (sb.Length > 0) sb.Append('\n');
                int spaces = 0;
                foreach (char ch in line) if (ch == ' ') spaces++;
                // a line that kept its spaces only needs the case boundaries; segmentation is for the space-less ones
                string spaced = SpacedLong(line.Trim());
                sb.Append(spaces * 14 >= line.Length ? spaced : TextSegmenter.Split(spaced));
            }
            return sb.ToString();
        }

        /// <summary><see cref="Spaced"/> for long texts that may already hold a few spaces (split each space-free piece).</summary>
        static string SpacedLong(string s)
        {
            if (s.IndexOf(' ') < 0) return Spaced(s, false);
            var parts = s.Split(' ');
            for (int i = 0; i < parts.Length; i++) parts[i] = Spaced(parts[i], false);
            return string.Join(" ", parts);
        }

        public static IniFile IniOf(string file)
        {
            // the map square of a room of our own
            if (file.StartsWith("map/199", StringComparison.Ordinal) && file.Length == 15 && int.TryParse(file.Substring(4, 7), out int room) && OpenVCO.Formats.Scenes.RoomFile.IsRoom(room)) return Rooms.RoomLibrary.MapIni(room);
            if (Inis.TryGetValue(file, out var cached)) return cached;
            IniFile ini = null;
            try
            {
                string path = Rendering.VcoAssets.Instance.Locator.Find("ini/window/" + file);
                if (path != null) ini = IniFile.Load(path);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] " + file + ": " + e.Message); }
            Inis[file] = ini;
            return ini;
        }

        /// <summary>"SKILL_NAVIGATE" -> the text table entry, else "Navigate".</summary>
        public static string Skill(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string t = Get(key);
            if (t != key) return t;
            string k = key;
            foreach (string prefix in new[] { "SKILL_", "US_", "USKILL_" })
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { k = k.Substring(prefix.Length); break; }
            k = k.Replace('_', ' ').ToLowerInvariant();
            return k.Length > 0 ? char.ToUpperInvariant(k[0]) + k.Substring(1) : key;
        }

        /// <summary>The names of a comma list of skills of which any will do ("Foundry / Ship-building").</summary>
        public static string AnySkill(string keys) => string.Join(" / ", Array.ConvertAll(keys.Split(','), key => Core.Loc.Tr(Skill(key.Trim()))));

        // ---- property dictionaries ---------------------------------------------------------------------------------

        public static int Int(IDictionary<string, object> d, string key, int fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return fallback; }
        }

        public static float Float(IDictionary<string, object> d, string key, float fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            try { return Convert.ToSingle(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return fallback; }
        }

        public static string Str(IDictionary<string, object> d, string key, string fallback = "")
            => d != null && d.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : fallback;

        public static string ItemName(IDictionary<string, object> item) => Get(Str(item, "Name"));

        public static string Money(long amount) => amount.ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>A load with its decimal (a treasure map piece weighs 0.1, a found trade good 0.5).</summary>
        public static string Load(float load) => load.ToString("#,0.#", CultureInfo.InvariantCulture);

        /// <summary>Tooltip for an item slot: name, type, level, stats, durability, weight, price, requirement.</summary>
        /// <summary>Gear the character can wear: equipment (item type 10), a tool (the Inferior pickaxe, axe, hoe, hammer, vessel and
        /// sewing kit are item type 12 and could not be dropped on the paperdoll), or a wear slot.</summary>
        public static bool Wearable(IDictionary<string, object> item)
            => item != null && !IsShipGear(item) && (Int(item, "ItemType") == 10 || Str(item, "GoodsType") == "Tool" || Str(item, "WearProp").Length > 0);

        /// <summary>The three 0.70 fishing nets (suspend_goods.ini "Necessity for fishing").</summary>
        static readonly HashSet<string> FishingNets = new HashSet<string> { "IDName00003395", "S/Fishnet", "IDName00003396" };

        /// <summary>The four kinds of treasure map pieces (server: treasures.json PieceItems).</summary>
        static readonly HashSet<string> MapPieces = new HashSet<string> { "cbtsp1", "cbtsp2", "cbtsp3", "cbtsp4" };

        /// <summary>Ship equipment (SHIP-06): rams, grappling hooks, fishing nets and other ship articles (item type 13) fit
        /// into the Ship Property cells, never onto the character's paperdoll.</summary>
        public static bool IsShipGear(IDictionary<string, object> item)
        {
            // the story's articles (treasure map pieces, letters) are type 13 as well: nothing to fit
            if (SeaMermaid(item)) return true;
            if (item == null || Str(item, "GoodsType") == "Task") return false;
            if (Int(item, "ItemType") == 13 || Int(item, "ShipArmType") > 0) return true;
            string type = Str(item, "GoodsType");
            return type == "Ram" || type == "Hook" || FishingNets.Contains(Str(item, "Name")) || Str(item, "GatherSkill") == "SKILL_HALIEUTICS";
        }

        /// <summary>The Sea Mermaid is a quest article by her type and yet belongs into an auxiliary cell of the ship, in port and at sea.</summary>
        public static bool SeaMermaid(IDictionary<string, object> item) => item != null && (Str(item, "Name") == "DJ006717" || Str(item, "Name") == "DJ007074");

        /// <summary>A ship's level as the yards call it: the three ships between 10 and 11 (server ShipDefinition.Half) are sent as 10.</summary>
        public static string ShipLevel(IDictionary<string, object> ship, string model = "ShipModel") => Int(ship, "Level") + (HalfLevel(Int(ship, model)) ? ".5" : "");

        public static bool HalfLevel(int shipModel) => shipModel >= 2011047 && shipModel <= 2011049;

        public static bool IsProvision(IDictionary<string, object> item)
            => Str(item, "Name") == "IDName00004590";

        /// <summary>Right-click hint of a bag article: equip for gear, use for consumables, none for materials, quest
        /// articles, trade goods and logbooks (item types 11, 13, 14, 15: the server keeps them on a right-click).</summary>
        public static string RightClickHint(IDictionary<string, object> item)
        {
            if (item == null) return "";
            if (IsProvision(item)) return "\n<color=#ffda86>" + Loc.Tr("The crew eats these automatically at sea.") + "</color>";
            if (PetPanel.Whistle(item)) return "\n<color=#ffda86>" + Loc.Tr("Right-click to add to your pet roster") + "</color>";
            if (Str(item, "PetGear").Length > 0) return TipText.Hint("Right-click: put it on the pet at your side");
            if (MapPieces.Contains(Str(item, "Name"))) return TipText.Hint("The Treasure Hunter in Barcelona puts pieces of one kind together into a treasure map.");
            // the maps share the ship articles' item type 13
            if (Str(item, "Name").StartsWith("TreasureMap", StringComparison.Ordinal)) return TipText.Hint("Right-click: use");
            if (SeaMermaid(item)) return TipText.Hint("Right-click: fit to your ship (in port or at sea)");
            if (IsShipGear(item)) return TipText.Hint("Right-click: fit to your ship (in port)");
            if (Wearable(item)) return TipText.Hint("Right-click: equip");
            if (SlotUnlocks.Of(item) is SlotUnlocks.Entry unlock) return SlotUnlocks.Hint(unlock);
            // the server says which articles a right-click does nothing with (property NoUse, ItemUse.cs)
            if (Int(item, "NoUse") != 0 || RebornTips.NotUsed(Str(item, "Name"))) return "";
            int type = Int(item, "ItemType");
            return type == 11 || type == 13 || type == 14 || type == 15 ? "" : TipText.Hint("Right-click: use");
        }

        /// <summary>Ship armour wears by the hull damage the ship takes and is lost at 0 (server ClientSession.ShipFittings,
        /// owner's decision 2026-12-25): every armour tip says so.</summary>
        static string ArmourNote => "\n<color=#ff7a3c>" + Loc.Tr("Ship armour breaks apart and is lost at 0 durability. Have it repaired at a shipyard in time.") + "</color>";

        /// <summary>Two 0.70 articles are called Linen (in Turkish both "Keten"): the plant and the woven trade good. The tip says
        /// which one this is, for task 746 asks for the plant and the Athens trader sells the other. The herb sage, wanted for
        /// the first potion of Alchemy, grows in one suburb only: the tip says which.</summary>
        static string NamesakeNote(IDictionary<string, object> item)
        {
            if (Str(item, "GoodsType") == "Ship Armor") return ArmourNote;
            string note = Str(item, "Name") == "IDName00000245" ? "The plant: it grows wild in some suburbs, or from Linen seed."
                : Str(item, "Name") == "IDName00003456" ? "A trade good: woven cloth, not the plant."
                : Str(item, "Name") == "IDName00000255" || Str(item, "Name") == "IDName00004422" ? "Sage grows wild in the suburb of Beirut." : null;
            return note == null ? "" : "\n<color=#b2ad8a>" + Loc.Tr(note) + "</color>";
        }

        /// <summary>What a Trader pays for goods that also drop from animals (the server's CostIn; IsOk 1: a piece without the
        /// found mark, whose price follows the market), or any shop for high-level gear that dropped (IsOk 2), else nothing. Everybody sees it before a deal.</summary>
        public static string TraderPays(IDictionary<string, object> item)
        {
            int price = item != null ? Int(item, "CostIn") : 0;
            // at a Trader the port's own price counts: where the goods are made it is far below the list price
            if (price > 0 && Int(item, "IsOk") == 1 && Int(item, "ShowPrice") > 0 && GameUi.Instance != null && GameUi.Instance.Panel<ShopPanel>().IsOpen)
                return string.Format(Loc.Tr("This Trader pays {0} silver."), Money(Int(item, "ShowPrice")));
            return price <= 0 ? "" : string.Format(Loc.Tr(Int(item, "IsOk") == 1 ? "A Trader pays the full price, about {0} silver." : Int(item, "IsOk") == 2 ? FoundGearPays : FoundPays), Money(price));
        }

        /// <summary>The line for a found piece; the booth's price box writes it too.</summary>
        public const string FoundPays = "Found: a Trader pays {0} silver.", FoundGearPays = "Found: a shop pays {0} silver.";

        static string TraderNote(IDictionary<string, object> item)
        {
            string pays = TraderPays(item);
            return pays.Length == 0 ? "" : "\n<color=#ffe08a>" + pays + "</color>";
        }

        /// <summary>"Rex, level 40" for a whistle with a pet in it, else nothing.</summary>
        public static string PetInside(IDictionary<string, object> item)
        {
            string pet = item != null ? Str(item, "WhistlePet") : "";
            return pet.Length == 0 ? "" : Loc.Tr(pet).Replace('<', '(').Replace('>', ')') + ", " + string.Format(Loc.Tr("level {0}"), Int(item, "WhistlePetLevel", 1));
        }

        /// <summary>The percent effects of worn gear, one line each (docs/buffs.md "Effects of worn gear"); 0.70's layout has no line for them.</summary>
        static string EffectNote(IDictionary<string, object> item)
        {
            if (item == null) return "";
            var sb = new StringBuilder();
            foreach (string line in Formats.I18n.GearPoints.EffectLines(stat => Int(item, stat), Loc.Tr))
                sb.Append("\n<color=#a8d890>").Append(char.ToUpper(line[0], CultureInfo.CurrentCulture)).Append(line, 1, line.Length - 1).Append("</color>");
            return sb.ToString();
        }

        /// <summary>A copy from a long expedition is better than the article itself; its points are already in the values above.</summary>
        static string ExpeditionNote(IDictionary<string, object> item)
            => item == null || Int(item, "ExpeditionStops") <= 0 ? ""
                : "\n<color=#a8d890>" + string.Format(Loc.Tr("From an expedition of {0} stops: better made, all included above."), Int(item, "ExpeditionStops")) + "</color>";

        /// <summary>The 0.70 table calls every ring a "Wedding Ring"; those of our own expeditions are plain rings.</summary>
        public static bool IsPlainRing(IDictionary<string, object> item, object kind)
            => kind is string s && s == "Ring" && Str(item, "Name").StartsWith("OVR", StringComparison.Ordinal);

        static string PetNote(IDictionary<string, object> item)
        {
            string gear = item != null ? PetPanel.GearText(Str(item, "PetGear")) : "";
            if (gear.Length > 0) return "\n" + gear;
            string pet = PetInside(item);
            return pet.Length == 0 ? "" : "\n<color=#ffe08a>" + string.Format(Loc.Tr("Pet in this whistle: {0}"), pet) + "</color>";
        }

        public static string ItemTooltip(IDictionary<string, object> item, bool showPrice = false)
        {
            if (item == null) return null;
            // the 0.70 layout from suspend_goods.ini (ItemTips); the code below is the fallback without that file
            string original = ItemTips.Render(item, showPrice);
            if (original != null) return StarterClothes.Note(SlotUnlocks.Mark(original + FindingCatalog.Note(item) + ItemUsability.ShipNeeds(item) + EffectNote(item) + OffHand.Note(item) + NamesakeNote(item) + TraderNote(item) + PetNote(item) + ExpeditionNote(item), item), item);
            var sb = new StringBuilder();
            sb.Append("<color=#ffd66e><b>").Append(ItemName(item)).Append("</b></color>");
            string type = Str(item, "GoodsType");
            int amount = Int(item, "Amount", 1);
            if (type.Length > 0) sb.Append("\n<color=#b2ad8a>").Append(Spaced(type)).Append("</color>");
            if (Int(item, "Level") > 0) sb.Append("   Lv ").Append(Int(item, "Level"));
            void Stat(string key, string label)
            {
                if (!item.ContainsKey(key)) return;
                float v = Float(item, key);
                if (Math.Abs(v) < 1e-4) return;
                sb.Append("\n").Append(label).Append(' ').Append(v.ToString(v == Math.Floor(v) ? "0" : "0.##", CultureInfo.InvariantCulture));
            }
            Stat("AT", "Attack");
            Stat("AddAT", "Attack +");
            Stat("DF", "Defence");
            Stat("AddDF", "Defence +");
            Stat("Flight", "Range");
            Stat("DamageShip", "Hull damage");
            Stat("DamageSail", "Sail damage");
            Stat("DamageSailor", "Crew damage");
            if (item.ContainsKey("DFGMax")) sb.Append("\nDurability ").Append(Int(item, "DFG")).Append('/').Append(Int(item, "DFGMax"));
            if (type == "Ship Armor") sb.Append(ArmourNote);
            if (item.ContainsKey("S/MaxHP")) sb.Append("\nHull ").Append(Int(item, "S/HP")).Append('/').Append(Int(item, "S/MaxHP"))
                .Append("\nSail ").Append(Int(item, "S/SailHP")).Append('/').Append(Int(item, "S/MaxSailHP"))
                .Append("\nSailors ").Append(Int(item, "NumSailor")).Append('/').Append(Int(item, "NumSailorMax"))
                .Append("\nCargo ").Append(Int(item, "S/Load")).Append('/').Append(Int(item, "S/LoadMax"));
            if (amount > 1) sb.Append("\nAmount ").Append(amount);
            if (Float(item, "Weight") > 0) sb.Append("\nWeight ").Append(Float(item, "Weight").ToString("0.00", CultureInfo.InvariantCulture));
            string need = Str(item, "NeedSkill");
            if (need.Length > 0) sb.Append("\n<color=#c8a060>Needs ").Append(Skill(need)).Append(' ').Append(Int(item, "NeedSkillLevel")).Append("</color>");
            sb.Append(SkillChoice.Line(item));
            if (Int(item, "NeedShipLevel") > 0 && Int(item, "NeedShipMove") <= 0) sb.Append("\n<color=#c8a060>Needs ship level ").Append(Int(item, "NeedShipLevel")).Append("</color>");
            int price = Int(item, "ShowPrice", Int(item, "Cost"));
            if (showPrice && price > 0) sb.Append("\n<color=#ffe08a>Price ").Append(Money(price)).Append("</color>");
            return StarterClothes.Note(SlotUnlocks.Mark(sb + ItemUsability.ShipNeeds(item) + EffectNote(item) + OffHand.Note(item) + TraderNote(item) + PetNote(item) + ExpeditionNote(item), item), item);
        }
    }
}

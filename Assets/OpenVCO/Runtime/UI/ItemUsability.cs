using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The red "cannot use" mask on item cells. The 0.70 grid (wn_3dwnd grid.cpp [RE]) reads two keys from each grid's ini
    /// section: "DrawDisable", default draw.ini [Other_00000865_Other_00000909] (interface/part14.tga 384,23-418,58: a 32 x 32
    /// soft-edged red square at 384,24, RGB 201,7,7 at about 47 % opacity inside), and "disable_color", default 0x88FF0000; BBO 1.9
    /// shop screenshots (BBO-Wiki assistant panels, Blacksmith "Bargains" Equipment tab) show the same square over the whole
    /// cell, the icon visible through it, next to usable items without it. A cell carries the mask while the character (skill
    /// level, sex, noble rank) or the active ship (ship level) does not meet the item's requirement; the rules mirror the
    /// server's ClientSession.MayWear / FitShipFitting / ShipArmRefusal. The mask follows the player: skills, look, rank and
    /// ship are polled and every cell is re-evaluated when they change.
    /// </summary>
    public static class ItemUsability
    {
        /// <summary>A snapshot of what the requirements are checked against.</summary>
        public sealed class State
        {
            public readonly Dictionary<string, int> Skills = new Dictionary<string, int>(StringComparer.Ordinal);
            /// <summary>Null while unknown (no Face / BodyType yet): the sex rule is skipped.</summary>
            public bool? Female;
            public int Rank;
            /// <summary>Profession (WorkType 1-5, 0 none) and its level (WorkLevel).</summary>
            public int Work, WorkLevel;
            /// <summary>Level (tier) of the active ship, -1 while unknown: the ship-level rule is skipped.</summary>
            public int ShipLevel = -1;
            /// <summary>Maneuverability of the active ship, -1 while unknown.</summary>
            public int ShipMove = -1;

            public int SkillLevel(string key) => key != null && Skills.TryGetValue(key, out int level) ? level : 0;
        }

        static State _state = new State();
        static string _signature = "";
        static float _nextPoll;

        /// <summary>The player state the cells are drawn for.</summary>
        public static State Current => _state;

        /// <summary>
        /// True when the item has a requirement that <paramref name="s"/> does not meet. Requirement properties (sent by the
        /// server from its item catalogue): NeedWork + NeedWorkLevel (profession), NeedSkill + NeedSkillLevel (at least level 1), NeedAnySkill (comma list) +
        /// NeedAnySkillLevel, NeedSex (0 male, 1 female), NeedRank (noble title), NeedShipLevel (level of the active ship; for
        /// a cannon its grade, which also needs the Cannon Fight stunt), NeedShipMove (its Maneuverability: telescopes).
        /// </summary>
        public static bool Unusable(IDictionary<string, object> item, State s)
        {
            if (item == null || s == null) return false;
            // a bag or ship chest this character cannot use (used before, not in port): the server says so
            if (SlotUnlocks.Unusable(item)) return true;
            string skill = UiText.Str(item, "NeedSkill");
            if (skill.Length > 0 && s.SkillLevel(skill) < Math.Max(1, UiText.Int(item, "NeedSkillLevel"))) return true;
            string any = UiText.Str(item, "NeedAnySkill");
            if (any.Length > 0)
            {
                int need = Math.Max(1, UiText.Int(item, "NeedAnySkillLevel"));
                bool met = false;
                foreach (string key in any.Split(','))
                    if (s.SkillLevel(key.Trim()) >= need) { met = true; break; }
                if (!met) return true;
            }
            if (s.Female.HasValue && item.TryGetValue("NeedSex", out object sex) && sex != null && !(sex is string))
            {
                int need = Convert.ToInt32(sex, CultureInfo.InvariantCulture);
                if (need != (s.Female.Value ? 1 : 0)) return true;
            }
            int rank = UiText.Int(item, "NeedRank");
            if (rank > 0 && s.Rank < rank) return true;
            // a Medicine Cabinet: "Requires Level N Armed Businessman" (server ClientSession.MeetsProfession)
            int work = UiText.Int(item, "NeedWork");
            if (work > 0 && (s.Work != work || s.WorkLevel < UiText.Int(item, "NeedWorkLevel"))) return true;
            int shipLevel = UiText.Int(item, "NeedShipLevel");
            if (shipLevel > 0 && IsCannon(item))
            {
                // ClientSession.Shipyard: a cannon of grade N needs a ship of level N and the Cannon Fight stunt (US_CANNON)
                // at level N, both counted as at least 1 (a level-0 starter ship carries grade-1 guns)
                if (s.ShipLevel >= 0 && Math.Max(1, s.ShipLevel) < shipLevel) return true;
                if (Math.Max(1, s.SkillLevel("US_CANNON")) < shipLevel) return true;
            }
            // the level-0 starter ship carries level-1 mines, armour and figureheads (MineRefusal, FitShipFitting)
            else if (shipLevel > 0 && s.ShipLevel >= 0 && Math.Max(1, s.ShipLevel) < shipLevel) return true;
            if (s.ShipMove >= 0 && s.ShipMove < UiText.Int(item, "NeedShipMove")) return true;
            return false;
        }

        public static bool Unusable(IDictionary<string, object> item) => Unusable(item, _state);

        /// <summary>The article is for a profession, and it is not the player's.</summary>
        public static bool WrongProfession(IDictionary<string, object> item)
            => item != null && UiText.Int(item, "NeedWork") is int work && work > 0 && _state != null && _state.Work != work;

        /// <summary>The requirement that <see cref="Unusable(IDictionary{string, object})"/> found missing, in a few words; "" when
        /// the item can be used.</summary>
        public static string Reason(IDictionary<string, object> item)
        {
            var s = _state;
            if (!Unusable(item, s)) return "";
            string Needs(string what, int level) => string.Format(Core.Loc.Tr("needs {0} {1}"), Core.Loc.Tr(what), level);
            string skill = UiText.Str(item, "NeedSkill");
            int level = Math.Max(1, UiText.Int(item, "NeedSkillLevel"));
            if (skill.Length > 0 && s.SkillLevel(skill) < level) return Needs(UiText.Skill(skill), level);
            string any = UiText.Str(item, "NeedAnySkill");
            level = Math.Max(1, UiText.Int(item, "NeedAnySkillLevel"));
            if (any.Length > 0 && Array.TrueForAll(any.Split(','), key => s.SkillLevel(key.Trim()) < level)) return SkillChoice.Missing(any, level);
            if (s.Female.HasValue && item.TryGetValue("NeedSex", out object sex) && sex != null && !(sex is string))
            {
                int need = Convert.ToInt32(sex, CultureInfo.InvariantCulture);
                if (need != (s.Female.Value ? 1 : 0)) return Core.Loc.Tr(need == 1 ? "for women only" : "for men only");
            }
            if (WrongProfession(item)) return string.Format(Core.Loc.Tr("only for the profession {0}"), Core.Loc.Tr(UiText.IniOf("numtostring.ini")?.GetSection("NeedWork")?.Get(UiText.Str(item, "NeedWork")) ?? ""));
            int rank = UiText.Int(item, "NeedRank");
            if (rank > 0 && s.Rank < rank) return Core.Loc.Tr("needs a higher title");
            int ship = UiText.Int(item, "NeedShipLevel");
            if (ship > 0 && IsCannon(item) && !(s.ShipLevel >= 0 && Math.Max(1, s.ShipLevel) < ship)) return Needs(UiText.Skill("US_CANNON"), ship);
            int move = UiText.Int(item, "NeedShipMove");
            if (move > 0 && !(ship > 0 && s.ShipLevel < ship)) return string.Format(Core.Loc.Tr("needs ship Maneuverability {0}"), move);
            if (ship > 0) return string.Format(Core.Loc.Tr("needs ship level {0}"), ship);
            return Core.Loc.Tr("cannot be used now");
        }

        /// <summary>Trade goods (ItemType 14) of a level the player may not buy yet: the server sells goods up to the level of
        /// the Trade stunt (US_TRADE, at least 1; ClientSession.MayTrade, "Purchasing Skill Level insufficient, cannot Purchase
        /// the Goods!" on suspend_goods.ini [Other_00001053]). Marked on the market shelf (dlgBourse) as any item the player
        /// cannot use (tester rc8: "Trade goods above the player's level should show red").</summary>
        public static bool GoodsAboveTrade(IDictionary<string, object> item, State s)
            => item != null && s != null && UiText.Int(item, "ItemType") == MarketQuotes.TradeGoodsType
               && Math.Max(1, UiText.Int(item, "Level")) > Math.Max(1, s.SkillLevel("US_TRADE"));

        // two shades nothing else uses: by them the lines are found again when the ship changes
        const string Met = "#0af805", Missing = "#ff4a3b";
        static readonly System.Text.RegularExpressions.Regex ShipLines = new System.Text.RegularExpressions.Regex("(\n<color=(" + Met + "|" + Missing + ")>[^\n]*</color>)+");

        /// <summary>What a telescope asks of the ship, a line each: green when his ship has it, red with her own value when not
        /// (bag, shop, auction, mail, warehouse: every tip of an article).</summary>
        public static string ShipNeeds(IDictionary<string, object> item)
        {
            int move = UiText.Int(item, "NeedShipMove"), level = UiText.Int(item, "NeedShipLevel");
            if (move <= 0) return "";
            string Row(string met, string missing, int need, int has)
                => "\n<color=" + (has < 0 || has >= need ? Met + ">" + string.Format(met, need) : Missing + ">" + string.Format(missing, need, has)) + "</color>";
            return (level > 0 ? Row(Core.Loc.Tr("Needs ship level {0}"), Core.Loc.Tr("Needs ship level {0} (yours: {1})"), level, _state.ShipLevel) : "")
                + Row(Core.Loc.Tr("Needs ship Maneuverability {0}"), Core.Loc.Tr("Needs ship Maneuverability {0} (yours: {1})"), move, _state.ShipMove);
        }

        /// <summary>The same tip after a change of ship.</summary>
        public static string Renewed(string tip, IDictionary<string, object> item)
        {
            if (string.IsNullOrEmpty(tip) || UiText.Int(item, "NeedShipMove") <= 0) return tip;
            string now = ShipNeeds(item);
            return ShipLines.Replace(tip, m => now, 1);
        }

        static bool IsCannon(IDictionary<string, object> item) => UiText.Str(item, "GoodsType") == "Cannon" || UiText.Int(item, "ShipArmType") == 6;

        /// <summary>Per frame (ItemUsabilityRunner): at most four times a second, reads the player state; when it changed,
        /// every live cell redraws its mask (a level-up, a learnt skill, another ship, a new title).</summary>
        public static void Poll()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.25f;
            var next = Read();
            string signature = Signature(next);
            if (signature == _signature) return;
            _signature = signature;
            _state = next;
            ItemSlot.RefreshUnusableAll();
        }

        static State Read()
        {
            var s = new State();
            // skills (SKILL_*) and special skills / stunts (US_*, the UniqueSkill table) share one map: the keys differ
            foreach (var table in new[] { UiData.Table("Skill"), UiData.Table("UniqueSkill") })
            {
                if (table == null) continue;
                int name = table.ColumnIndex("Name"), level = table.ColumnIndex("Level");
                if (name >= 0 && level >= 0)
                    foreach (object[] row in table.Rows)
                    {
                        if (row == null || name >= row.Length || level >= row.Length || row[name] == null) continue;
                        string key = Convert.ToString(row[name], CultureInfo.InvariantCulture);
                        int lv = 0;
                        try { lv = Convert.ToInt32(row[level], CultureInfo.InvariantCulture); } catch (Exception) { }
                        if (!string.IsNullOrEmpty(key)) s.Skills[key] = Math.Max(lv, s.SkillLevel(key));
                    }
            }
            var self = UiData.Self;
            if (self != null)
            {
                // the server's CharacterSex.IsFemale: an even Face is a female head; without a Face an even BodyType
                int face = self.Int("Face"), body = self.Int("BodyType");
                if (face != 0) s.Female = face % 2 == 0;
                else if (body != 0) s.Female = body % 2 == 0;
                s.Rank = self.Int("Rank");
                s.Work = self.Int("WorkType");
                s.WorkLevel = self.Int("WorkLevel");
            }
            var ship = UiData.Item(ViewId.Ship, 1);
            if (ship != null && ship.ContainsKey("S/Level")) s.ShipLevel = UiText.Int(ship, "S/Level");
            if (ship != null && ship.ContainsKey("LevelMove")) s.ShipMove = UiText.Int(ship, "LevelMove");
            return s;
        }

        static string Signature(State s)
        {
            var sb = new StringBuilder();
            sb.Append(s.Female.HasValue ? (s.Female.Value ? "F" : "M") : "?").Append('|').Append(s.Rank).Append('|').Append(s.ShipLevel).Append('|').Append(s.ShipMove).Append('|').Append(s.Work).Append('|').Append(s.WorkLevel);
            var keys = new List<string>(s.Skills.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys) sb.Append('|').Append(k).Append('=').Append(s.Skills[k]);
            return sb.ToString();
        }

        static Sprite _mask;
        static bool _maskTried;

        /// <summary>The 0.70 grid's DrawDisable picture, read from the install; a drawn stand-in of the same look without it.</summary>
        public static Sprite Mask
        {
            get
            {
                if (_mask != null) return _mask;
                if (!_maskTried)
                {
                    _maskTried = true;
                    try
                    {
                        // draw.ini's rect (384,23)-(418,58) runs past the red square, which is 32 x 32 at (384,24), into the
                        // soft edge of the green square beside it: keep only the red square
                        var draw = VcoUi.Sprites.Draw("Other_00000865_Other_00000909");
                        if (draw != null && draw.texture != null)
                        {
                            var r = draw.rect;
                            var red = r.width >= 34 && r.height >= 35 ? new Rect(r.x, r.y + r.height - 33, 32, 32) : r;
                            _mask = Sprite.Create(draw.texture, red, new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                            _mask.name = "unusable-mask";
                        }
                    }
                    catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] unusable mask: " + e.Message); }
                    if (_mask != null) return _mask;
                }
                return _mask = Drawn();
            }
        }

        /// <summary>32 x 32 red square (201,7,7), about 47 % opaque inside, fading over the outer three pixels (the look
        /// of part14.tga's mask).</summary>
        static Sprite Drawn()
        {
            const int w = 32, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "vco-unusable", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int edge = Math.Min(Math.Min(x, w - 1 - x), Math.Min(y, h - 1 - y));
                    float a = 120f * Mathf.Clamp01((edge + 1) / 4f);
                    px[y * w + x] = new Color32(201, 7, 7, (byte)a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
        }

        static ItemUsabilityRunner _runner;

        /// <summary>Starts the per-frame poll (once, on the first item cell).</summary>
        public static void EnsureRunner()
        {
            if (_runner != null || !Application.isPlaying) return;
            var go = new GameObject("item-usability");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            _runner = go.AddComponent<ItemUsabilityRunner>();
        }
    }

    /// <summary>Drives <see cref="ItemUsability.Poll"/>.</summary>
    public sealed class ItemUsabilityRunner : MonoBehaviour
    {
        void Update() => ItemUsability.Poll();
    }
}

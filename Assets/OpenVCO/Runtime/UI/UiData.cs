using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Net;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>Reads of the headless client's world state shared by the HUD and the windows.</summary>
    public static class UiData
    {
        /// <summary>Shortcut kind used by the UI for special (unique) skills: the UniqueSkill table id.</summary>
        public const int SkillKind = 18;
        /// <summary>Shortcut kind for Command-window body-language emotes dragged onto the bar (kept by the server as given).</summary>
        public const int EmoteKind = 100;
        public const int CommandKind = 101;

        public static GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;
        public static Entity Self => Client?.World.Self;

        public static ItemView View(int id) => Client?.World.View(id);

        /// <summary>Items of a view ordered by slot index.</summary>
        public static List<KeyValuePair<int, Dictionary<string, object>>> Items(int view)
        {
            var list = new List<KeyValuePair<int, Dictionary<string, object>>>();
            var v = View(view);
            if (v == null) return list;
            list.AddRange(v.Items);
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        public static Dictionary<string, object> Item(int view, int index)
        {
            var v = View(view);
            return v != null && v.Items.TryGetValue(index, out var item) ? item : null;
        }

        public static int FindItem(int view, string name)
        {
            var v = View(view);
            if (v == null || string.IsNullOrEmpty(name)) return -1;
            foreach (var pair in v.Items)
                if (string.Equals(UiText.Str(pair.Value, "Name"), name, StringComparison.Ordinal)) return pair.Key;
            return -1;
        }

        public static ClientTable Table(string name) => Client?.World.Table(name);

        public static string Cell(object[] row, ClientTable table, string column)
        {
            int i = table.ColumnIndex(column);
            return i >= 0 && i < row.Length && row[i] != null ? Convert.ToString(row[i], System.Globalization.CultureInfo.InvariantCulture) : "";
        }

        public static int CellInt(object[] row, ClientTable table, string column)
        {
            int i = table.ColumnIndex(column);
            if (i < 0 || i >= row.Length || row[i] == null) return 0;
            try { return Convert.ToInt32(row[i], System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception) { return 0; }
        }

        /// <summary>The player's sex as the server tells it (CharacterSex.IsFemale): an even Face, without one an even BodyType.</summary>
        public static bool IsFemale
        {
            get
            {
                var self = Self;
                int id = self == null ? 0 : self.Int("Face") is var face && face != 0 ? face : self.Int("BodyType");
                return id != 0 && id % 2 == 0;
            }
        }

        public static Sprite ItemIcon(IDictionary<string, object> item)
        {
            var own = ItemModels.OwnItemIcons.Get(UiText.Str(item, "Name"), IsFemale);
            if (own != null) return own;
            if (StarterClothes.Icon(UiText.Str(item, "Name")) is Sprite cutForHer) return cutForHer;
            int photo = UiText.Int(item, "Photo", UiText.Int(item, "S/Photo"));
            int cut = ApparelIcons.Cut(item, photo);
            return (cut == 0 ? null : ApparelIcons.Get(cut)) ?? VcoUi.Sprites.Icon(photo);
        }

        /// <summary>Special-skill picture: skilllphoto.ini maps US_* keys to TEXTURES/interface/unique_skill pictures.</summary>
        public static Sprite SkillIcon(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            // a skill itself: window/skill.ini names its picture SKILL_..._icon (draw.ini)
            if (key.StartsWith("SKILL_", StringComparison.Ordinal)) return VcoUi.Sprites.Draw(key + "_icon");
            string file = UiText.IniOf("skilllphoto.ini")?.Global.Get(key)?.Trim();
            if (string.IsNullOrEmpty(file))
            {
                foreach (var s in UiText.IniOf("skilllphoto.ini")?.Sections ?? new List<Formats.Ini.IniSection>())
                {
                    file = s.Get(key)?.Trim();
                    if (!string.IsNullOrEmpty(file)) break;
                }
            }
            if (string.IsNullOrEmpty(file)) return ItemSkillIcon(key);
            if (SkillMarks.Sewing(key) && VcoUi.Sprites.WithNeedle("TEXTURES/interface/unique_skill/" + file + ".tga") is Sprite marked) return marked;
            if (SkillMarks.Corner(key) is string skill && (VcoUi.Sprites.WithCorner("TEXTURES/interface/unique_skill/" + file + ".tga", skill + "_icon")
                ?? VcoUi.Sprites.WithCorner("TEXTURES/interface/skillitem/" + file + ".tga", skill + "_icon")) is Sprite own) return own;
            return VcoUi.Sprites.File("TEXTURES/interface/unique_skill/" + file + ".tga") ?? VcoUi.Sprites.File("TEXTURES/interface/skillitem/" + file + ".tga");
        }

        /// <summary>An equipment skill (server ClientSession.ItemSkills: a UniqueSkill row whose Skill column is the worn article
        /// that gives it, its Name the buff key): the picture of that worn piece, as 0.70 has no picture of its own for it.</summary>
        static Sprite ItemSkillIcon(string key)
        {
            var t = Table("UniqueSkill");
            if (t == null) return null;
            foreach (var row in t.Rows)
            {
                if (Cell(row, t, "Name") != key) continue;
                string article = Cell(row, t, "Skill");
                if (string.IsNullOrEmpty(article)) return null;
                foreach (var pair in Items(ViewId.Equipped))
                    if (UiText.Str(pair.Value, "Name") == article) return ItemIcon(pair.Value);
                return null;
            }
            return null;
        }

        /// <summary>
        /// Map texture coordinates (Unity uv, origin bottom-left) of a world position on a scene map: the map ini's
        /// centerx/centerz are the corner of the covered square and both axes run mirrored (larger x = further west/left,
        /// larger z = further south/down), as the world-map marks of ini/window/map/1000001.ini (which the server also uses
        /// as high-seas coordinates) line up with the chart that way.
        /// </summary>
        public static Vector2 MapUv(float x, float z, float cx, float cz, float w, float h) => new Vector2(1f - (x - cx) / w, 1f - (z - cz) / h);

        /// <summary>Scene name: the scene map's name (map ini "name"), else derived from the city and the scene kind.</summary>
        public static string SceneName(int sceneId)
        {
            if (OpenVCO.Formats.Scenes.RoomFile.IsRoom(sceneId)) return Rooms.RoomLibrary.Title(sceneId) is var title && title.Length > 0 ? title : Core.Loc.Tr("Inside");
            // 0.70's map file of Tortue City names Athens City (IDName00003353); trd001 is Tortue's own name
            string mapName = sceneId == 1521001 ? "trd001" : UiText.IniOf("map/" + sceneId + ".ini")?.Global.Get("name")?.Trim();
            if (!string.IsNullOrEmpty(mapName)) return UiText.Spaced(UiText.Get(mapName));
            if (sceneId % 1000 == 3)
            {
                string port = UiText.IniOf("map/" + (sceneId - 1) + ".ini")?.Global.Get("name")?.Trim();
                if (!string.IsNullOrEmpty(port)) return "Off " + UiText.Spaced(UiText.Get(port));
            }
            var c = Client;
            string city = c != null ? UiText.Get(c.World.SceneText("CityName")) : "";
            int group = sceneId / 1000, sub = sceneId % 1000;
            if (group == 1000) return "High Seas";
            // an unfounded colony site (1701-1704, no map ini, no CityName yet): the 0.70 client kept the previous scene's
            // name there (audit 74.6); name the site instead of "Scene 1701001"
            if (city.Length == 0 && group >= 1701 && group <= 1704) return "Colony";
            if (city.Length == 0) city = "Scene " + sceneId;
            switch (sub)
            {
                case 1: return city;
                case 2: return city + " Port";
                case 3: return city + " Waters";
                case 999: return city + " Coast";
                default: return city;
            }
        }

        public static bool AtSea
        {
            get
            {
                var self = Self;
                if (self == null) return false;
                var k = self.Kind;
                return k == ObjectKind.SeaSelf || k == ObjectKind.OceanSelf;
            }
        }
    }
}

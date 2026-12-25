using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using OpenVCO.World;

namespace OpenVCO.Audio
{
    /// <summary>resource/ini/window/viewsound.ini: the sound of picking up / putting down an item, by its small kind
    /// ([KIND]: 1 medicine SE3023, 3 coat SE3007, 5 sword SE3013, 6 falchion SE3026, 7 axe SE3025, 8 gun SE3015,
    /// 10 money SE3006 ...) else its big class ([IT]: 13 ship equipment SE3008, 16 ammunition SE3022 ...), else SE3012.</summary>
    public static class ItemSounds
    {
        static IniFile _ini;

        public static string For(IDictionary<string, object> item)
        {
            _ini ??= VcoIni.Load("ini/window/viewsound.ini") ?? IniFile.Parse("");
            if (item == null) return "SE3012";
            int kind = UI.UiText.Int(item, "Kind", 0);
            string id = kind > 0 ? _ini.GetSection("KIND")?.Get(kind.ToString())?.Trim() : null;
            if (string.IsNullOrEmpty(id))
            {
                int it = UI.UiText.Int(item, "ItemType", UI.UiText.Int(item, "IT", 0));
                id = it > 0 ? _ini.GetSection("IT")?.Get(it.ToString())?.Trim() : null;
            }
            return string.IsNullOrEmpty(id) ? "SE3012" : id;
        }

        /// <summary>Picking up a skill, function or gesture: 0.70 plays its ordinary button sound when a shortcut leaves the bar
        /// (SE3018 [RE wn_3dwnd ToolsBar 1009db80]) and nothing when it is put down.</summary>
        public static void PickUp(object payload)
        {
            if (payload is string name && name.Length > 0) VcoAudio.Click("SE3018");
            else Play(payload);
        }

        public static void Play(object payload)
        {
            if (payload is IDictionary<string, object> item) VcoAudio.Ui(For(item));
        }
    }
}

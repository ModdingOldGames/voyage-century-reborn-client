using System.Collections.Generic;
using OpenVCO.Core;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The clothes a new character starts in, as articles (server Data.StarterClothes). The server sends the picture of the
    /// men's cut; a woman sees her own cut, also a 0.70 picture.
    /// </summary>
    internal static class StarterClothes
    {
        const string European = "OVR321", Arabian = "OVR322";
        const int EuropeanWoman = 210312, ArabianWoman = 210304;

        internal static bool Is(string key) => key == European || key == Arabian;

        /// <summary>The woman's picture for a female player, null for everything else.</summary>
        internal static Sprite Icon(string key)
            => !Is(key) || !UiData.IsFemale ? null : VcoUi.Sprites.Icon(key == European ? EuropeanWoman : ArabianWoman);

        /// <summary>An item tip with what these clothes are under it; other articles pass unchanged.</summary>
        internal static string Note(string tooltip, IDictionary<string, object> item)
            => string.IsNullOrEmpty(tooltip) || !Is(UiText.Str(item, "Name")) ? tooltip
                : tooltip + "\n" + UiTooltip.Left + "<color=" + SlotUnlocks.Dim + ">" + Loc.Tr("The clothes you started in, without any bonus. No shop pays for them; if you lose them, any tailor sells them.") + "</color>";
    }
}

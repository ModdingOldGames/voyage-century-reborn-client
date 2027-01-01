using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The three equal auxiliary cells of the ship window (view 10 cells 7-9): the Sea Mermaid, a fishing net and sea mines, one of
    /// each, in any of them (server ClientSession.AuxiliaryCells). What lies where is found by the article, never by the cell:
    /// its FitCells property ends with the kind ("S7,8,9:MINE"). A thrower lies in the grappling hook's cell, one of the two ("S6:THROWER"). An older server names one cell and no kind.
    /// </summary>
    public static class ShipCells
    {
        public const int View = 10, First = 7, Last = 9, Hook = 6;
        public const string Mine = "MINE", Thrower = "THROWER", Mermaid = "MERMAID";

        public static bool Auxiliary(int cell) => cell >= First && cell <= Last;

        /// <summary>"MINE", "NET", "MERMAID" or "THROWER", "" for any other article.</summary>
        public static string Kind(IDictionary<string, object> item)
        {
            string fits = item != null ? UiText.Str(item, "FitCells") : "";
            int colon = fits.IndexOf(':');
            return fits.StartsWith("S", StringComparison.Ordinal) && colon > 0 ? fits.Substring(colon + 1) : "";
        }

        /// <summary>The fitted article of a kind, null without one; <paramref name="olderCell"/>: its cell on a server that names no kinds.</summary>
        public static Dictionary<string, object> Find(string kind, int olderCell)
        {
            for (int cell = Hook; cell <= Last; cell++)
                if (UiData.Item(View, cell) is { } item && (Kind(item) is { Length: > 0 } named ? named == kind : cell == olderCell)) return item;
            return null;
        }

        /// <summary>The cell the mines lie in: a shop buys them straight from it.</summary>
        public static bool HoldsMines(ItemSlot cell) => cell.View == View && cell.HasItem
            && (Kind(cell.Payload as IDictionary<string, object>) is { Length: > 0 } kind ? kind == Mine : cell.Index == Last);

        /// <summary>True when a fitted auxiliary article may go to another auxiliary cell.</summary>
        public static bool Moves(ItemSlot target, ItemSlot source) =>
            source.View == View && source.Index != target.Index && Auxiliary(source.Index) && Auxiliary(target.Index) && Kind(source.Payload as IDictionary<string, object>).Length > 0;

        public static void Send(ItemSlot target, ItemSlot source)
        {
            string key = UiText.Str(source.Payload as IDictionary<string, object>, "Name");
            if (key.Length > 0) Feeds.Send("FitShipCell " + source.View + " " + source.Index + " " + target.Index + " " + key);
        }

        static Sprite _shield;
        static bool _tried;

        /// <summary>Our own drawing of a round wooden shield; null when the file is missing (the empty frame stays).</summary>
        public static Sprite Shield
        {
            get
            {
                if (_tried) return _shield;
                _tried = true;
                try
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "ship-auxiliary", wrapMode = TextureWrapMode.Clamp };
                    if (tex.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "OpenVCO", "ship-auxiliary.png")), true))
                        _shield = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] ship-auxiliary.png: " + e.Message); }
                return _shield;
            }
        }
    }
}

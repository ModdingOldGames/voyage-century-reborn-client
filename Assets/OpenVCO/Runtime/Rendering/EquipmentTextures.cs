#nullable enable
using System;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;

namespace OpenVCO.Rendering
{
    internal static class EquipmentTextures
    {
        // Only after normal lookups fail. These two GM references are inconsistent with the
        // names on disk in both 0.70 and BBO. Do not substitute other weapon or effect skins.
        internal static string? FindMissing(ResourceLocator loc, ActorPart part, string texture)
        {
            string mesh = System.IO.Path.GetFileName(part.ModelPath) ?? "";
            if (mesh.Equals("4003085.gm", StringComparison.OrdinalIgnoreCase) &&
                texture.Equals("hang1ztqiang09.bmp", StringComparison.OrdinalIgnoreCase))
                return loc.Find("TEXTURES/object/xinwuqi/hang1ztqiang09.tga.tx");
            if (mesh.Equals("2412_newgun5.gm", StringComparison.OrdinalIgnoreCase) &&
                texture.Equals("qingnewjian.tga", StringComparison.OrdinalIgnoreCase))
                return loc.Find("TEXTURES/object/qingnewjian.tga.tx");
            return null;
        }
    }
}

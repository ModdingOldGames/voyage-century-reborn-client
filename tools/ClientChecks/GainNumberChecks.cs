using System;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The blue SP gain rises over the player's own captain only; every other number stays over everybody (owner, 2027-01-01).</summary>
    static class GainNumberChecks
    {
        public static void Run(Action<bool, string> check)
        {
            check(GainNumbers.Drawn("+6", GainNumbers.SpColour, true), "the player sees his own SP gain");
            check(!GainNumbers.Drawn("+6", GainNumbers.SpColour, false), "nobody else's SP gain is drawn");
            foreach (var (info, rgb) in new[] { ("+25", 0x00ff00), ("-40", 0xff0000), ("-40", 0xff8000), ("Miss", 0xffffff), ("Stunned", 0xffff00), ("+12 EXP", 0xfdfd66), ("", 0xff0000), (null, 0xff0000) })
                foreach (bool own in new[] { true, false })
                    check(GainNumbers.Drawn(info, rgb, own), $"\"{info}\" {rgb:x6} is drawn over {(own ? "the player" : "others")} as before");
        }
    }
}

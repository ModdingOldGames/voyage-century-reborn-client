using System;

namespace OpenVCO.World
{
    /// <summary>
    /// What of the weapons put away is shown while their owner sits on the ground: nothing. At the hip a blade would go into the ground, and on the
    /// back the lower end of an axe, a gun or a pole does (docs of the server: design/sheathing.md). On a chair both stay.
    /// </summary>
    public static class GroundSeat
    {
        /// <summary>The clip of the seat on the ground; a chair has "sitting7", laid over the standing one.</summary>
        public const string Clip = "sitting0";

        /// <param name="hip">it hangs at the hip, else on the back</param>
        /// <param name="clip">what the body plays</param>
        /// <param name="phase">how far that clip is, 0 to 1</param>
        /// <param name="overlaid">another pose lies over the clip: he sits on a chair</param>
        public static bool Hides(bool hip, string clip, float phase, bool overlaid)
        {
            if (clip == null || overlaid) return false;
            if (clip.Equals(Clip, StringComparison.OrdinalIgnoreCase)) return true;
            // a long one reaches the ground on the way down already, and leaves it late on the way up
            return !hip && (clip.StartsWith("sitdown", StringComparison.OrdinalIgnoreCase) && phase > .4f
                || clip.StartsWith("standup", StringComparison.OrdinalIgnoreCase) && phase < .6f);
        }
    }
}

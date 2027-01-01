namespace OpenVCO.World
{
    /// <summary>
    /// Which rising numbers are drawn over whom. The server tells everybody around of a drinker's SP gains; the blue "+6" over
    /// bots and other captains is of no use (owner, 2027-01-01), so it is drawn over the player's own captain only. Damage,
    /// misses, EXP and the green HP gains stay over everybody: a medic's or a potion's healing is worth seeing.
    /// </summary>
    internal static class GainNumbers
    {
        /// <summary>The colour of an SP gain: ClientSession.SpColour of the server.</summary>
        internal const int SpColour = 0x3399ff;

        internal static bool Drawn(string info, int rgb, bool own)
            => own || rgb != SpColour || string.IsNullOrEmpty(info) || info[0] != '+';
    }
}

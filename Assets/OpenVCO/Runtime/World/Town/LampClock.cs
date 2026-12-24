namespace OpenVCO.World.Town
{
    /// <summary>
    /// When a street lamp burns (server docs/city-life.md "Street lamps"): lamps come on one after another at dusk, go out the same way
    /// at dawn, and are lit in a thunderstorm by day. Each lamp has its own place in the row (0..1); one game hour is one real
    /// minute, so dusk takes about two minutes. Plain arithmetic, checked by tools/ClientChecks.
    /// </summary>
    public static class LampClock
    {
        public const float DuskFrom = 18f, DuskUntil = 20f, DawnFrom = 4.1f, DawnUntil = 5.8f;
        /// <summary>Real seconds a thunderstorm needs until its darkness lights every lamp, and back.</summary>
        public const float StormSeconds = 60f;

        /// <summary>Lit by the clock or by the dark of a storm (0..1)?</summary>
        public static bool Lit(float place, float hour, float storm)
        {
            hour = (hour % 24f + 24f) % 24f;
            if (hour >= DuskFrom + (DuskUntil - DuskFrom) * place || hour < DawnFrom + (DawnUntil - DawnFrom) * place) return true;
            return storm > .1f + .8f * place;
        }

        /// <summary>A lamp's place in the row, from where it stands: the same for every player and every visit.</summary>
        public static float Place(float x, float z)
        {
            unchecked
            {
                uint h = (uint)(int)(x * 7f) * 374761393u + (uint)(int)(z * 7f) * 668265263u;
                h = (h ^ h >> 13) * 1274126177u;
                return ((h ^ h >> 16) & 0xffff) / 65535f;
            }
        }
    }
}

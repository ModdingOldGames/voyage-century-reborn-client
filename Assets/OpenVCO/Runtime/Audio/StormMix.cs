namespace OpenVCO.Audio
{
    /// <summary>
    /// How loud a storm at sea is, and its music (player report, 2027-01-01: the music can hardly be heard in a storm at any volume).
    /// All peaceful music plays at -28 LUFS (MusicLevel); the recorded rain (SE2005, -22.8), the storm wind (SE2007, -26.9) and the
    /// ship's own rush together came to -21, seven dB above it, and the slider cannot lift the music over its level. So in a storm
    /// the music comes up to the level of a fight, and rain and wind step back a little: the music then lies as far over the sea
    /// as it does in fair weather. Thunder is as loud as in the cities (CityWeatherSound.ThunderGain). Measured with ffmpeg ebur128.
    /// </summary>
    public static class StormMix
    {
        /// <summary>LUFS of the music in a storm, at full slider.</summary>
        public const float Music = -23f;
        /// <summary>Loudness of rain and storm wind, and of the thunder, against their files.</summary>
        public const float Weather = 0.67f, Thunder = 0.65f;
    }
}

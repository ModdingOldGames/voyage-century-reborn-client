using System;
using OpenVCO.Audio;
using OpenVCO.Formats.Audio;

namespace OpenVCO.ClientChecks
{
    /// <summary>The music of the sea is heard in a storm as well (player report, 2027-01-01). Loudness of the 0.70 files: ffmpeg ebur128.</summary>
    static class StormMixChecks
    {
        static double Power(double lufs, double volume) => Math.Pow(10, lufs / 10) * volume * volume;

        public static void Run(Action<bool, string> check)
        {
            const double rain = -22.8, wind = -26.9, rush = -24.3, air = -37.3;
            double fair = 10 * Math.Log10(Power(rush, 0.55) + Power(air, 0.9));
            double storm = 10 * Math.Log10(Power(rain, StormMix.Weather) + Power(wind, StormMix.Weather) + Power(rush, 0.55) + Power(air, 0.9));
            double over = MusicLevel.Peace - fair, now = StormMix.Music - storm;
            check(Math.Abs(now - over) < 1.5, $"storm: the music lies as far over the sea as in fair weather ({now:0.0} dB, {over:0.0})");
            check(storm > fair + 3, $"storm: it is still louder than a fair sea ({storm:0.0} and {fair:0.0} LUFS)");
            foreach (string track in new[] { "1011_1.ogg", "1027_1.ogg", "1040_1.ogg" })
                check(MusicLevel.Gain(track, StormMix.Music) < 1f && MusicLevel.Gain(track, StormMix.Music) > MusicLevel.Gain(track, MusicLevel.Peace), "storm: the sea's music " + track + " can be raised");
        }
    }
}

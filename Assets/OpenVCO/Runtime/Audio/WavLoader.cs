using System;
using System.IO;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>Reads the install's RIFF/WAVE files (all 482 are Microsoft PCM, 8 or 16 bit, mono or stereo, 11-44 kHz)
    /// straight into an AudioClip. Works in player builds without importing anything.</summary>
    public static class WavLoader
    {
        public static AudioClip Load(string path)
        {
            byte[] d;
            try { d = File.ReadAllBytes(path); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] sound " + path + ": " + e.Message); return null; }
            var samples = Decode(d, out int channels, out int rate);
            if (samples == null || samples.Length == 0) return null;
            var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(path), samples.Length / channels, channels, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>PCM samples as floats (interleaved), or null for anything that is not PCM WAVE.</summary>
        public static float[] Decode(byte[] d, out int channels, out int rate)
        {
            channels = 1; rate = 22050;
            if (d == null || d.Length < 12 || Tag(d, 0) != "RIFF" || Tag(d, 8) != "WAVE") return null;
            int format = 1, bits = 16, dataOff = -1, dataLen = 0, pos = 12;
            while (pos + 8 <= d.Length)
            {
                string id = Tag(d, pos);
                int len = BitConverter.ToInt32(d, pos + 4);
                int body = pos + 8;
                if (len < 0) break;
                if (id == "fmt " && body + 16 <= d.Length)
                {
                    format = BitConverter.ToInt16(d, body);
                    channels = Math.Max(1, (int)BitConverter.ToInt16(d, body + 2));
                    rate = BitConverter.ToInt32(d, body + 4);
                    bits = BitConverter.ToInt16(d, body + 14);
                }
                else if (id == "data") { dataOff = body; dataLen = Math.Min(len, d.Length - body); break; }
                pos = body + len + (len & 1);
            }
            if (format != 1 || dataOff < 0 || rate <= 0) return null;
            int bytes = Math.Max(1, bits / 8);
            int frames = dataLen / (bytes * channels);
            var s = new float[frames * channels];
            for (int i = 0, o = dataOff; i < s.Length; i++, o += bytes)
            {
                switch (bytes)
                {
                    case 1: s[i] = (d[o] - 128) / 128f; break;
                    case 2: s[i] = BitConverter.ToInt16(d, o) / 32768f; break;
                    case 3: s[i] = ((d[o] << 8 | d[o + 1] << 16 | d[o + 2] << 24) >> 8) / 8388608f; break;
                    default: s[i] = BitConverter.ToInt32(d, o) / 2147483648f; break;
                }
            }
            return s;
        }

        static string Tag(byte[] d, int at) => at + 4 <= d.Length ? new string(new[] { (char)d[at], (char)d[at + 1], (char)d[at + 2], (char)d[at + 3] }) : "";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>
    /// Taps the final mix on the game's AudioListener (OnAudioFilterRead on the listener's GameObject receives everything the
    /// listener hears, music and effects, after the SET SOUND volumes) and can write it to a 16-bit WAV. This is the game's
    /// own sound before Windows touches it, so it records even when the Windows volume mixer mutes the app (the editor and
    /// the player were both muted there when the skill videos recorded silence). It also keeps the level of the last second
    /// (RMS and peak, dBFS) for checks. Start with "-recordAudio file.wav" on the command line or the agent bridge command
    /// "audio rec file.wav"; "audio stop" closes the file.
    /// </summary>
    public sealed class AudioCapture : MonoBehaviour
    {
        public static AudioCapture Instance { get; private set; }

        readonly object _lock = new object();
        List<float> _pending = new List<float>(96000), _spare = new List<float>(96000);
        int _channels = 2, _rate;
        bool _recording;
        FileStream _file;
        BinaryWriter _writer;
        string _path;
        long _frames;
        double _recSumSq;
        float _recPeak;
        // last-second meter (audio thread accumulates, main thread reads)
        double _winSumSq;
        float _winPeak;
        long _winCount;
        float _nextMeter;
        public float LastRmsDb { get; private set; } = -120f;
        public float LastPeakDb { get; private set; } = -120f;

        void Awake()
        {
            Instance = this;
            _rate = AudioSettings.outputSampleRate;
        }

        /// <summary>Starts writing the mix to path (a .wav); a running recording is closed first.</summary>
        public string Begin(string path)
        {
            End();
            try
            {
                path = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                _writer = new BinaryWriter(_file);
                _writer.Write(new byte[44]); // header, filled in on End
                _path = path;
                _frames = 0;
                _recSumSq = 0;
                _recPeak = 0;
                lock (_lock) { _pending.Clear(); _recording = true; }
                return "recording " + path + " at " + _rate + " Hz";
            }
            catch (Exception e)
            {
                _writer = null; _file = null;
                return "audio capture failed: " + e.Message;
            }
        }

        /// <summary>Closes the WAV; returns its length and level.</summary>
        public string End()
        {
            if (_writer == null) return "not recording";
            lock (_lock) _recording = false;
            Flush();
            int ch = Math.Max(1, _channels);
            long dataBytes = _frames * ch * 2;
            _writer.Seek(0, SeekOrigin.Begin);
            _writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            _writer.Write((int)Math.Min(int.MaxValue, 36 + dataBytes));
            _writer.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            _writer.Write(16);
            _writer.Write((short)1);
            _writer.Write((short)ch);
            _writer.Write(_rate);
            _writer.Write(_rate * ch * 2);
            _writer.Write((short)(ch * 2));
            _writer.Write((short)16);
            _writer.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            _writer.Write((int)Math.Min(int.MaxValue, dataBytes));
            _writer.Close();
            _writer = null; _file = null;
            string s = "wrote " + _path + ": " + (_frames / (float)_rate).ToString("0.0") + " s, " + Describe(_recSumSq, _frames * ch, _recPeak);
            Debug.Log("[OpenVCO] audio capture " + s);
            return s;
        }

        public bool Recording => _writer != null;

        static string Describe(double sumSq, long n, float peak) =>
            "rms " + Db(n > 0 ? Math.Sqrt(sumSq / n) : 0).ToString("0.0") + " dBFS peak " + Db(peak).ToString("0.0") + " dBFS";

        static float Db(double v) => v > 1e-6 ? (float)(20.0 * Math.Log10(v)) : -120f;

        public string Describe() =>
            "mix last 1 s: rms " + LastRmsDb.ToString("0.0") + " dBFS peak " + LastPeakDb.ToString("0.0") + " dBFS" +
            (Recording ? " | recording " + _path + " " + (_frames / (float)_rate).ToString("0.0") + " s" : "");

        void OnAudioFilterRead(float[] data, int channels)
        {
            double sum = 0;
            float peak = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float v = data[i];
                sum += v * v;
                float a = v < 0 ? -v : v;
                if (a > peak) peak = a;
            }
            lock (_lock)
            {
                _channels = channels;
                _winSumSq += sum;
                _winCount += data.Length;
                if (peak > _winPeak) _winPeak = peak;
                if (_recording) _pending.AddRange(data);
            }
        }

        void Update()
        {
            if (Time.unscaledTime >= _nextMeter)
            {
                _nextMeter = Time.unscaledTime + 1f;
                lock (_lock)
                {
                    LastRmsDb = Db(_winCount > 0 ? Math.Sqrt(_winSumSq / _winCount) : 0);
                    LastPeakDb = Db(_winPeak);
                    _winSumSq = 0; _winCount = 0; _winPeak = 0;
                }
            }
            if (_writer != null) Flush();
        }

        void Flush()
        {
            List<float> chunk;
            lock (_lock) { chunk = _pending; _pending = _spare; _spare = chunk; }
            if (_writer == null) { chunk.Clear(); return; }
            int ch = Math.Max(1, _channels);
            var bytes = new byte[chunk.Count * 2];
            for (int i = 0; i < chunk.Count; i++)
            {
                float v = Mathf.Clamp(chunk[i], -1f, 1f);
                _recSumSq += v * v;
                float a = v < 0 ? -v : v;
                if (a > _recPeak) _recPeak = a;
                short s = (short)Mathf.RoundToInt(v * 32767f);
                bytes[i * 2] = (byte)s;
                bytes[i * 2 + 1] = (byte)(s >> 8);
            }
            _writer.Write(bytes);
            _frames += chunk.Count / ch;
            chunk.Clear();
        }

        void OnApplicationQuit() => End();

        void OnDestroy()
        {
            End();
            if (Instance == this) Instance = null;
        }
    }
}

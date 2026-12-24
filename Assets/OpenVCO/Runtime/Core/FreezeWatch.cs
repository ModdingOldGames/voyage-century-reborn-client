using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// Names a freeze: the UI notes the text or window it works on, and when a frame takes longer than ten seconds a
    /// background thread writes the last notes to freeze.log in the game's data folder (Application.persistentDataPath). The
    /// file stays on this computer; nothing is sent anywhere. Long loads of a scene are noted too, which does no harm.
    /// </summary>
    public sealed class FreezeWatch : MonoBehaviour
    {
        const int Keep = 16;            // notes
        const double Limit = 10;        // seconds
        const long LargestLog = 256 * 1024;

        static readonly string[] Steps = new string[Keep], Texts = new string[Keep];
        static int _at;
        static long _frame;
        static volatile bool _running;
        static string _file;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("OpenVCO.FreezeWatch");
            DontDestroyOnLoad(go);
            go.AddComponent<FreezeWatch>();
        }

        /// <summary>Remembers what the main thread does next (no copy, no allocation).</summary>
        public static void Note(string step, string text)
        {
            int i = _at;
            Steps[i] = step;
            Texts[i] = text;
            _at = (i + 1) % Keep;
        }

        void OnEnable()
        {
            _file = Path.Combine(Application.persistentDataPath, "freeze.log");
            Volatile.Write(ref _frame, Stopwatch.GetTimestamp());
            if (_running) return;
            _running = true;
            new Thread(Watch) { IsBackground = true, Name = "OpenVCO.FreezeWatch", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        void OnDisable() => _running = false;

        void OnApplicationPause(bool paused) => Volatile.Write(ref _frame, paused ? long.MaxValue : Stopwatch.GetTimestamp());

        void Update() => Volatile.Write(ref _frame, Stopwatch.GetTimestamp());

        static void Watch()
        {
            long told = 0;
            while (_running)
            {
                Thread.Sleep(1000);
                long frame = Volatile.Read(ref _frame);
                if (frame == told || frame == long.MaxValue || (Stopwatch.GetTimestamp() - frame) / (double)Stopwatch.Frequency < Limit) continue;
                told = frame;
                try
                {
                    var info = new FileInfo(_file);
                    if (info.Exists && info.Length > LargestLog) info.Delete();
                    File.AppendAllText(_file, Report(), new UTF8Encoding(false));
                }
                catch (Exception) { /* no log, then */ }
            }
        }

        static string Report()
        {
            var sb = new StringBuilder(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(" no new frame for ").Append(Limit).Append(" s, language ")
                .Append(Loc.Language).Append(". Last steps, newest first:\n");
            for (int n = 0, i = _at; n < Keep; n++)
            {
                i = (i + Keep - 1) % Keep;
                string text = Texts[i];
                if (Steps[i] == null) continue;
                if (text != null && text.Length > 300) text = text.Substring(0, 300) + "...";
                sb.Append("  ").Append(Steps[i]).Append(": ").Append(text?.Replace("\n", "\\n")).Append('\n');
            }
            return sb.ToString();
        }
    }
}

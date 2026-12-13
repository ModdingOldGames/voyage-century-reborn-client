using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>Queue work from network/loader threads onto Unity's main thread.</summary>
    public sealed class MainThread : MonoBehaviour
    {
        static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();
        static MainThread _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("[OpenVCO MainThread]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MainThread>();
        }

        public static void Post(Action a) => Queue.Enqueue(a);

        void Update()
        {
            int budget = 512;
            while (budget-- > 0 && Queue.TryDequeue(out var a))
            {
                try { a(); } catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}

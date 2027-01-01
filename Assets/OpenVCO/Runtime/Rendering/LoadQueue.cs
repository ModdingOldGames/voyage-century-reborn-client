using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Loads big things one after the other, the nearest first, each once. Started all together they shared the time and the
    /// nearest was ready no sooner than the farthest. One whom nobody waits for any more (the place was left) is left out.
    /// </summary>
    public sealed class LoadQueue<T> where T : class
    {
        sealed class Job
        {
            public string Id;
            public readonly List<Func<float>> Asked = new List<Func<float>>();
            public readonly TaskCompletionSource<T> Done = new TaskCompletionSource<T>();
        }

        readonly Func<string, Task<T>> _load;
        readonly Func<int> _atOnce;
        readonly Dictionary<string, Task<T>> _all = new Dictionary<string, Task<T>>();
        readonly List<Job> _waiting = new List<Job>();
        int _running;

        public LoadQueue(Func<string, Task<T>> load, Func<int> atOnce) { _load = load; _atOnce = atOnce; }

        public int Waiting => _waiting.Count + _running;

        /// <summary>far: how far the one who asks stands from the player now, infinity when it is gone; null: wanted at once.</summary>
        public Task<T> Get(string id, Func<float> far = null)
        {
            if (!_all.TryGetValue(id, out var task))
            {
                var job = new Job { Id = id };
                job.Asked.Add(far);
                _waiting.Add(job);
                _all[id] = task = job.Done.Task;
                Pump();
                return task;
            }
            _waiting.Find(j => j.Id == id)?.Asked.Add(far);
            return task;
        }

        /// <summary>The loaded one, null while it is not there.</summary>
        public T Ready(string id) => id != null && _all.TryGetValue(id, out var t) && t.Status == TaskStatus.RanToCompletion ? t.Result : null;

        static float Nearest(Job job)
        {
            float near = float.PositiveInfinity;
            foreach (var far in job.Asked) near = Math.Min(near, far == null ? -1f : far());
            return near;
        }

        void Pump()
        {
            while (_running < Math.Max(1, _atOnce()) && _waiting.Count > 0)
            {
                Job next = null;
                float best = float.PositiveInfinity;
                for (int i = _waiting.Count - 1; i >= 0; i--)
                {
                    var job = _waiting[i];
                    float near = Nearest(job);
                    if (float.IsPositiveInfinity(near))
                    {
                        _waiting.RemoveAt(i);
                        _all.Remove(job.Id); // asked for again, it is loaded after all
                        job.Done.TrySetResult(null);
                    }
                    else if (near <= best) { best = near; next = job; }
                }
                if (next == null || !_waiting.Remove(next)) continue;
                _running++;
                Run(next);
            }
        }

        async void Run(Job job)
        {
            T made = null;
            try { made = await _load(job.Id); }
            catch (Exception) { } // the loader has told it
            _running--;
            job.Done.TrySetResult(made);
            Pump();
        }
    }
}

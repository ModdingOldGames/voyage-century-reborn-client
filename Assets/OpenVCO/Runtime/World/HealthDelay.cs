using System;
using System.Collections.Generic;

namespace OpenVCO.World
{
    /// <summary>
    /// The health bar over a foe waits for the blade as well (owner, 2027-01-01): a blow's number is kept back until it lands (SkillHits),
    /// and until then the bar shows the health that blow has not visibly taken yet. Nothing is remembered but the blows under way: the bar
    /// is the true value plus what each of them took, so it is right again with the last of them, whatever came in between (several
    /// attackers, healing, death). The server sends a blow before the health after it; so a blow took the difference between the health
    /// when it came and the health when the next one came, or now.
    /// </summary>
    internal sealed class HealthDelay
    {
        /// <summary>No movement strikes later than this; whatever is older no longer counts (seconds).</summary>
        internal const float Longest = 3f;

        internal sealed class Taken { public object Foe; public float Before, After = float.NaN, At; }
        readonly List<Taken> _under = new List<Taken>();

        /// <summary>A blow on him is kept back; health: his own now (0 to 1).</summary>
        public Taken Hold(object foe, float health, float time)
        {
            foreach (var t in _under) if (t.Foe == foe && float.IsNaN(t.After)) t.After = health;
            var taken = new Taken { Foe = foe, Before = health, At = time };
            _under.Add(taken);
            return taken;
        }

        /// <summary>It has landed.</summary>
        public void Land(Taken taken) => _under.Remove(taken);

        /// <summary>How much more than his true health the bar shows (0 to 1).</summary>
        public float More(object foe, float health, float time)
        {
            float more = 0f;
            for (int i = _under.Count - 1; i >= 0; i--)
            {
                var t = _under[i];
                if (time - t.At > Longest || time < t.At) { _under.RemoveAt(i); continue; }
                if (t.Foe == foe) more += Math.Max(0f, t.Before - (float.IsNaN(t.After) ? health : t.After));
            }
            return Math.Max(0f, Math.Min(more, 1f - health));
        }
    }
}

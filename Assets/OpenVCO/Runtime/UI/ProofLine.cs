using System;

namespace OpenVCO.UI
{
    /// <summary>Whether an identifier still takes a proof (server DiscoveryBook.Pending). Without Unity, for tools/ClientChecks.</summary>
    public static class ProofLine
    {
        /// <summary>True when one of the discoveries behind the article is authenticated and none is found but still open.
        /// <paramref name="state"/>: 1 authenticated, 0 found and open, -1 not found.</summary>
        public static bool Done(string keys, Func<string, int> state)
        {
            bool done = false;
            foreach (string key in (keys ?? "").Split('|'))
            {
                int s = state(key);
                if (s == 0) return false;
                done |= s > 0;
            }
            return done;
        }
    }
}

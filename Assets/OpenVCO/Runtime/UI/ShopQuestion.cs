namespace OpenVCO.UI
{
    /// <summary>
    /// The article a click on a shop's shelf asks about (pure rules, no Unity: unit-testable). The server answers the click with
    /// "BuyInfo view index price most", which names a place, not an article, and may come late: the answer to a click on the Violin
    /// took the place of the question how much Wool to sell, in the same box (Trader, 2026-12-26). So the article is kept from the
    /// click on, and an answer counts only while its own question is the one being asked.
    /// </summary>
    public sealed class ShopQuestion
    {
        /// <summary>Seconds without an answer after which the client asks by itself, with the price on the shelf.</summary>
        public const float Patience = 0.6f;

        public int View { get; private set; }
        public int Index { get; private set; }
        public string Name { get; private set; } = "";
        bool _open, _asked;
        float _since;

        public void Click(int view, int index, string name, float now)
        {
            View = view;
            Index = index;
            Name = name ?? "";
            _open = true;
            _asked = false;
            _since = now;
        }

        /// <summary>Something else is asked now, or the shop is closed: a late answer means nothing.</summary>
        public void Forget() => _open = false;

        /// <summary>The server refused in words: no question of our own.</summary>
        public void Refused() => _since = -1;

        /// <summary>True once when the answer is overdue and the same article still stands there.</summary>
        public bool Overdue(float now, string standsThere)
        {
            if (!_open || _since < 0 || now - _since <= Patience) return false;
            _since = -1;
            return _asked = standsThere == Name;
        }

        /// <summary>Whether the server's answer may be asked. While a box is open, only over our own question about the same
        /// article with nothing typed yet (then it brings the right limit).</summary>
        public bool Answers(int view, int index, string standsThere, bool boxOpen, bool untouched)
        {
            if (!_open || view != View || index != Index || standsThere != Name) return false;
            if (_asked ? !(boxOpen && untouched) : boxOpen) return false;
            _open = false;
            return true;
        }

        /// <summary>The command with the article's key behind it: the server refuses when another one lies in that place.</summary>
        public static string Named(string command, string name) => string.IsNullOrEmpty(name) || name.IndexOf(' ') >= 0 ? command : command + " " + name;
    }
}

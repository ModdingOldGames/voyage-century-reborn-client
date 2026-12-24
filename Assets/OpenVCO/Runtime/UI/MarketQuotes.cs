using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The "Market price" line at the bottom of every item tooltip (OpenVCO addition, server docs/market-prices.md). An item
    /// cell's tip carries a marker line (<see cref="Decorate"/>); <see cref="UiTooltip"/> expands it when it draws the tip
    /// (<see cref="Expand"/>): the cached quote at once, "..." while none is known. Missing quotes are asked for in one
    /// batch ("MarketPrices Quote key..." 0x10 command, at most 24 keys) a moment after the hover; the reply
    /// ("MarketQuote (key price trades24 seen markup quality)...") bumps <see cref="Version"/> and the open tip is drawn again.
    /// A piece of gear is asked for as the copy its tip shows ("item~AddAT.AddDF.DFG.DFGMax"): the server answers the
    /// article's market price plus the copy's markup for a crafted bonus or wear ("Market price: 1,300 + 558 (Fine work, +1
    /// attack) = 1,858"); a plain copy keeps "Market price: N". Quotes
    /// live <see cref="Lifetime"/> seconds. Control Panel GAME FUNCTIONS "Market price in tooltips" (openvco.json
    /// MarketPriceInTooltips, default Yes) hides the line.
    /// </summary>
    public static class MarketQuotes
    {
        /// <summary>Start of a marker line: Marker + item key.</summary>
        public const char Marker = '\u0005';
        /// <summary>Seconds a quote is shown before it is asked for again.</summary>
        public const float Lifetime = 60f;
        const float Retry = 8f, BatchDelay = 0.15f;
        const int MostPerRequest = 24;

        struct Quote { public long Price, Markup; public int Trades; public bool Seen; public string Label; public float At; }

        static readonly Dictionary<string, Quote> Cache = new Dictionary<string, Quote>(StringComparer.Ordinal);
        static readonly Dictionary<string, float> Asked = new Dictionary<string, float>(StringComparer.Ordinal);
        static readonly List<string> Wanted = new List<string>();
        static float _due = -1f;
        static GameUi _hooked;

        /// <summary>Bumped when quotes arrive (an open tip redraws).</summary>
        public static int Version { get; private set; }

        public static bool Enabled => Core.ClientConfig.Current.MarketPriceInTooltips;

        /// <summary>Item type of trade goods (the server's SeaPackets.ItemTypeGoods).</summary>
        public const int TradeGoodsType = 14;

        /// <summary>The tip of an item cell with the marker line for its article; other payloads pass unchanged.</summary>
        public static string Decorate(string tooltip, object payload)
        {
            if (string.IsNullOrEmpty(tooltip) || tooltip.IndexOf(Marker) >= 0) return tooltip;
            string key = KeyOf(payload);
            return key == null ? tooltip : tooltip + "\n" + UiTooltip.Left + Marker + key;
        }

        /// <summary>The article key of an item payload (a server item: Name plus an item property), else null.</summary>
        public static string KeyOf(object payload)
        {
            if (!(payload is IDictionary<string, object> item)) return null;
            string key = UiText.Str(item, "Name");
            if (key.Length == 0 || key.IndexOf(' ') >= 0) return null;
            if (!item.ContainsKey("ItemType") && !item.ContainsKey("GoodsType") && !item.ContainsKey("Weight")) return null;
            // trade goods (item type 14: the port traders' cargo) never change hands between players: no market line
            if (UiText.Int(item, "ItemType") == TradeGoodsType) return null;
            // gear: the copy as its tip shows it (attack / defence with any crafted bonus, its own durability); the server tells
            // the bonus and the wear from the catalogue's values
            if (!item.ContainsKey("AddAT") && !item.ContainsKey("AddDF") && !item.ContainsKey("DFGMax")) return key;
            return key + "~" + Num(item, "AddAT") + "." + Num(item, "AddDF") + "." + Num(item, "DFG") + "." + Num(item, "DFGMax");
        }

        static string Num(IDictionary<string, object> item, string name)
        {
            if (!item.TryGetValue(name, out object v) || v == null) return "-1";
            try { return Convert.ToInt64(Convert.ToDouble(v, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture); }
            catch (Exception) { return "-1"; }
        }

        /// <summary>The tip with its marker lines replaced by the market line, moved to the bottom (dropped when the option
        /// is off).</summary>
        public static string Expand(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Marker) < 0) return text;
            var lines = text.Split('\n');
            var sb = new StringBuilder(text.Length + 40);
            string key = null;
            foreach (string line in lines)
            {
                int m = line.IndexOf(Marker);
                if (m >= 0) { key = line.Substring(m + 1).Trim(); continue; }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            if (key != null && key.Length > 0 && Enabled)
            {
                bool left = lines.Length > 0 && lines[0].StartsWith(UiTooltip.Left, StringComparison.Ordinal);
                sb.Append('\n').Append(left ? UiTooltip.Left : "").Append(Line(key));
            }
            return sb.ToString();
        }

        /// <summary>"Market price: 1,234", "(no recent trades)" or "..." while asking.</summary>
        public static string Line(string key)
        {
            string head = "<color=#dfb943>" + Core.Loc.Tr("Market price: ") + "</color>";
            if (Cache.TryGetValue(key, out var q))
            {
                if (Time.unscaledTime - q.At > Lifetime) Want(key);
                if (q.Markup != 0 && !string.IsNullOrEmpty(q.Label))
                    return head + "<color=#ffff00>" + N(q.Price) + "</color> " + (q.Markup > 0 ? "+ " : "- ") + "<color=#ffff00>" + N(Math.Abs(q.Markup)) +
                           "</color> <color=#a09680>(" + TipText.Quality(q.Label) + ")</color> = <color=#ffff00>" + N(q.Price + q.Markup) + "</color>";
                if (q.Seen || q.Trades > 0)
                    return head + "<color=#ffff00>" + N(q.Price) + "</color>";
                return head + "<color=#a09680>(" + Core.Loc.Tr("No recent trades") + ")</color>";
            }
            Want(key);
            return head + "<color=#a09680>...</color>";
        }

        static string N(long v) => v.ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>The cached quote (the Market Prices window seeds it too).</summary>
        public static void Put(string key, long price, int trades, bool seen, long markup = 0, string label = null)
        {
            Cache[key] = new Quote { Price = price, Trades = trades, Seen = seen, Markup = markup, Label = label, At = Time.unscaledTime };
            Asked.Remove(key);
            Version++;
        }

        static void Want(string key)
        {
            if (Asked.TryGetValue(key, out float at) && Time.unscaledTime - at < Retry) return;
            if (!Wanted.Contains(key)) Wanted.Add(key);
            if (_due < 0f) _due = Time.unscaledTime + BatchDelay;
        }

        /// <summary>Sends the batch when due and hooks the reply (called every frame by the tooltip).</summary>
        public static void Pump()
        {
            var ui = GameUi.Instance;
            if (ui != null && ui != _hooked)
            {
                _hooked = ui;
                ui.Script += (cmd, m) => { if (cmd.Verb == "MarketQuote") OnQuote(cmd.Raw); };
            }
            if (_due < 0f || Time.unscaledTime < _due) return;
            _due = -1f;
            var client = ui != null ? ui.Client : null;
            if (client == null || Wanted.Count == 0) { Wanted.Clear(); return; }
            for (int start = 0; start < Wanted.Count; start += MostPerRequest)
            {
                var sb = new StringBuilder("MarketPrices Quote");
                for (int i = start; i < Wanted.Count && i < start + MostPerRequest; i++)
                {
                    sb.Append(' ').Append(Wanted[i]);
                    Asked[Wanted[i]] = Time.unscaledTime;
                }
                client.Command(sb.ToString());
            }
            Wanted.Clear();
        }

        static void OnQuote(string raw)
        {
            var w = raw.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i + 5 < w.Length; i += 6)
            {
                long.TryParse(w[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long price);
                int.TryParse(w[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int trades);
                long.TryParse(w[i + 4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long markup);
                string label = ScriptText.Untoken(w[i + 5]);
                Put(ScriptText.Untoken(w[i]), price, trades, w[i + 3] == "1", markup, label == "-" ? null : label);
            }
        }
    }
}
